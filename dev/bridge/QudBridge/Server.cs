// The bridge's side of the talk with tools/bridge.py: one request at a time over HTTP, on this computer only.
// POST /<name> with the argument as body; the answer is JSON. Without the word from tools/bridge.py in the header nothing is
// answered: a page in a browser can reach this port too, but cannot send that header.
//
// In a test game everything goes. In the player's own game (Own) the bridge reads along, and an action is
// refused unless it is asked for as an intervention.
using System;
using System.Collections.Concurrent;
using System.IO;
using System.Net;
using System.Text;
using System.Threading;
using Newtonsoft.Json;
using XRL;
using XRL.Core;
using XRL.World.Capabilities;

namespace QudBridge
{
    internal static class Server
    {
        private sealed class Call
        {
            public string Name, Argument, Answer;
            public bool Intervenes;
            public volatile bool Abandoned;
            public int Taken;
            public readonly ManualResetEventSlim Done = new ManualResetEventSlim();
        }

        private const int Patience = 30000; // milliseconds; tools/bridge.py waits longer
        private static readonly ConcurrentQueue<Call> waiting = new ConcurrentQueue<Call>();
        private static Call world; // the last one that reads the world

        public static bool Own { get; private set; }
        public static bool Silent { get; private set; } // the words go to the log only

        // "<port> <word>": from the program that started a test game, or from the file that switches the bridge on in the player's own.
        // With neither there is no bridge. QUD_SILENT is for a rehearsal of that.
        public static bool Start()
        {
            string setting = Environment.GetEnvironmentVariable("QUD_BRIDGE"), file = Path.Combine(ModManager.GetMod("QudBridge").Path, "bridge.on");
            Own = setting == null;
            if (Own && !File.Exists(file)) return false;
            string[] words = (setting ?? File.ReadAllText(file)).Trim().Split(' ');
            Silent = !Own || Environment.GetEnvironmentVariable("QUD_SILENT") != null;
            var listener = new HttpListener();
            listener.Prefixes.Add("http://127.0.0.1:" + words[0] + "/");
            listener.Start();
            new Thread(() =>
            {
                while (true)
                {
                    var context = listener.GetContext();
                    try { Serve(context, words[1]); }
                    catch (Exception trouble) { Log.Note("error", trouble.Message); } // the asker left before the answer came
                }
            })
            { IsBackground = true, Name = "QudBridge" }.Start();
            return true;
        }

        private static void Serve(HttpListenerContext context, string word)
        {
            using (var response = context.Response)
            {
                if (context.Request.Headers["X-Bridge"] != word)
                {
                    response.StatusCode = 403;
                    return;
                }
                var call = new Call { Name = context.Request.Url.AbsolutePath.Trim('/'), Intervenes = context.Request.Headers["X-Intervene"] != null };
                using (var reader = new StreamReader(context.Request.InputStream, Encoding.UTF8)) call.Argument = reader.ReadToEnd();
                waiting.Enqueue(call);
                if (!call.Done.Wait(Patience))
                {
                    call.Abandoned = true; // it must not be carried out when nobody expects it any more
                    response.StatusCode = 504;
                    return;
                }
                byte[] body = Encoding.UTF8.GetBytes(call.Answer);
                response.OutputStream.Write(body, 0, body.Length);
            }
        }

        // Once per frame, on Unity's thread; what reads the world goes on to the game's own thread, between two of its turns.
        // With a window open that thread carries out nothing, and without the foreground neither, once a walk or the like is over:
        // then the world stands still and can be read here.
        public static void Tick()
        {
            while (waiting.TryDequeue(out var call))
            {
                if (call.Name != "around") CarryOut(call);
                else
                {
                    world = call;
                    GameManager.Instance.gameQueue.queueTask(() => CarryOut(call));
                }
            }
            bool onMap = GameManager.Instance.CurrentGameView == XRL.UI.Options.StageViewID;
            if (world != null && !(onMap && (GameManager.focused || AutoAct.IsActive()))) CarryOut(world);
        }

        // What goes wrong in a handler is the answer: it must not stop the game.
        private static void CarryOut(Call call)
        {
            if (call.Abandoned || Interlocked.Exchange(ref call.Taken, 1) == 1) return;
            object result = null;
            string error = null;
            try
            {
                if (!Table.Queries.TryGetValue(call.Name, out var handler))
                {
                    if (Own && !call.Intervenes) throw new InvalidOperationException("refused: this is the player's own game");
                    handler = Table.Actions[call.Name];
                    // Without the foreground the game takes no keys and no turns. The player asks for help from another window, so from here
                    // until the player comes back it has to go on: what the game itself sets when it is in front.
                    XRLCore.bThreadFocus = GameManager.focused = true;
                }
                result = handler(call.Argument);
            }
            catch (Exception trouble) { error = trouble.ToString(); }
            call.Answer = JsonConvert.SerializeObject(new { result, error, cursor = Log.Cursor });
            call.Done.Set();
        }
    }
}
