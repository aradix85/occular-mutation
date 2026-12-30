r"""Start Caves of Qud out of sight, operate it with keys, and read what it shows and what the accessibility mod says.

    python bridge.py build                       put the bridge and the mods of bridge.toml in the game
    python bridge.py launch [mods]               start a test game: unseen, unheard, saves of its own; with `mods` also the
                                                 mods from the Steam Workshop
    python bridge.py begin [SEED[,MODE[,PRESET]]]    from the main menu into a game; the same seed, the same world
    python bridge.py quit                        and wait until it is gone
    python bridge.py kill                        the same for one that no longer answers

    python bridge.py state                       where the game stands
    python bridge.py texts [WINDOW]              every text of the window in front, or of another, such as PlayerStatusBar
    python bridge.py rows                        how many rows the window in front has; `focus 3` goes to one, past the arrows
    python bridge.py around 10                   everything within ten squares, seen or not
    python bridge.py after 120                   the log after number 120
    python bridge.py wait KIND TEXT 60           until the log says that from now on, or 60 seconds

    python bridge.py press "F6 ctrl+pageDown"    keys as in the game's Commands.xml; prints what came of them
    python bridge.py old "Escape"                the same for a screen that a mod draws itself; names of Unity's KeyCode
    python bridge.py wish "item:Torch"           a test command of the makers
    python bridge.py eval "The.Player.hitpoints"     C# in the game; @file reads it from a file

    python bridge.py on | off                    whether the bridge also reads along in the game that the player starts
    python bridge.py own state                   `own` before a command goes to that game; what only reads is always allowed there,
    python bridge.py own press "F6"              the rest only when the player asks for it
    python bridge.py settle                      the options and keys of bridge.toml in the player's own game, while it is closed

A line of the log: number, milliseconds, kind, text. Kinds: say (cuts off what is being read) and queue (waits its turn) are
the mod's words; message, popup, float (words over the map), view and error are the game's; keys: the last key came up.
"""

import getpass
import json
import os
import re
import secrets
import shutil
import signal
import subprocess
import sys
import time
import tomllib
import urllib.error
import urllib.request
import winreg
from pathlib import Path
from typing import Any

HERE = Path(__file__).resolve().parent
CONFIG = tomllib.loads((HERE / "bridge.toml").read_text(encoding="utf-8"))


def find_game() -> Path:
    """The folder that QUD_DIR names, else the Steam library that has the game."""
    if named := os.environ.get("QUD_DIR"):
        return Path(named)
    with winreg.OpenKey(winreg.HKEY_CURRENT_USER, r"Software\Valve\Steam") as steam:
        libraries = Path(winreg.QueryValueEx(steam, "SteamPath")[0]) / "steamapps" / "libraryfolders.vdf"
    for library in re.findall(r'"path"\s+"([^"]+)"', libraries.read_text(encoding="utf-8")):
        if (found := Path(library.replace("\\\\", "\\")) / "steamapps" / "common" / "Caves of Qud" / "CoQ.exe").exists():
            return found.parent
    sys.exit("Caves of Qud is in no Steam library: set QUD_DIR to its folder")


GAME = find_game()
MODS = GAME / "CoQ_Data" / "StreamingAssets" / "Mods"
PLAY = (HERE / CONFIG["play"]).with_name(os.environ.get("QUD_PLAY", Path(CONFIG["play"]).name)).resolve()  # a second game at the same time gets its own
SETTING = PLAY / "bridge.txt"  # "<port> <word>" of the test game that runs
PROCESS = PLAY / "game.pid"  # and its number in Windows
SWITCH = MODS / "QudBridge" / "bridge.on"  # the same for the player's own game
PATIENCE = 600  # seconds until the main menu: ten are enough without mods, seventy mods after a restart of Windows take many minutes
READING = {"state", "after", "texts", "rows", "around"}  # what changes nothing
OWN_DATA = Path.home() / "AppData" / "LocalLow" / "Freehold Games" / "CavesOfQud"
KEYS = "CommandToSerializedInputBindings"  # the game's name for the keys that differ from its own
CHOSEN: dict[str, Any] = json.loads((HERE / CONFIG["settings"]).read_text(encoding="utf-8")) if "settings" in CONFIG else {"options": {}, "keys": {}}
OPTIONS = {
    "OptionEnableMods": "Yes",
    "OptionAllowCSMods": "Yes",
    "OptionSound": "No",
    "OptionMusic": "No",
    "OptionAmbient": "No",
    "OptionDisableAchievements": "Yes",
}

Entry = list[Any]


def ask(name: str, argument: str = "", own: bool = False) -> dict[str, Any]:
    """The answer to one request; an error in the game is one here."""
    port, word = (SWITCH if own else SETTING).read_text().split()
    headers = {"X-Bridge": word} | ({"X-Intervene": "yes"} if own and name not in READING else {})
    request = urllib.request.Request(f"http://127.0.0.1:{port}/{name}", argument.encode(), headers)
    with urllib.request.urlopen(request, timeout=60) as reply:
        answer: dict[str, Any] = json.load(reply)
    if answer["error"]:
        raise RuntimeError(answer["error"])
    return answer


def now(own: bool = False) -> int:
    """The number the log stands at."""
    return int(ask("after", "999999999", own)["cursor"])


def wait(kind: str, text: str, seconds: float, since: int, own: bool = False) -> Entry:
    """The first line of that kind after `since` that holds the text."""
    end = time.time() + seconds
    while time.time() < end:
        for entry in ask("after", str(since), own)["result"]:
            since = entry[0]
            if entry[2] == kind and text in entry[3]:
                return list(entry)
        time.sleep(0.03)
    raise TimeoutError(f"no {kind} with {text!r} in {seconds} s")


def act(name: str, argument: str, quiet: float = 0.7, own: bool = False) -> list[Entry]:
    """Do something and return what came of it: everything until the log has been still for a moment."""
    since = now(own)
    ask(name, argument, own)
    if name == "press":
        wait("keys", "done", 60, since, own)
    seen, still = since, time.time()
    while time.time() - still < quiet:
        if (number := now(own)) != seen:
            seen, still = number, time.time()
        time.sleep(0.04)
    return [entry for entry in ask("after", str(since), own)["result"] if entry[2] != "keys"]


def build() -> None:
    """The mods into the game's own folder, which goes before the player's; what a mod needs and its source lacks comes along."""
    for name, source in CONFIG["mods"].items():
        kept = [path for path in (MODS / name / "Native", MODS / name / "bridge.on") if path.exists()]
        for path in (MODS / name).glob("*"):
            if path not in kept:
                shutil.rmtree(path) if path.is_dir() else path.unlink()
        shutil.copytree(HERE / source, MODS / name, dirs_exist_ok=True)
        native = OWN_DATA / "Mods" / name / "Native"
        if native.exists() and not (MODS / name / "Native").exists():
            shutil.copytree(native, MODS / name / "Native")


def read(path: Path) -> dict[str, Any]:
    found: dict[str, Any] = json.loads(path.read_text(encoding="utf-8")) if path.exists() else {}
    return found


def save(path: Path, content: dict[str, Any]) -> None:
    path.parent.mkdir(parents=True, exist_ok=True)
    path.write_text(json.dumps(content, indent=1), encoding="utf-8")


def settle(local: Path, synced: Path, more: dict[str, str] | None = None) -> None:
    """The chosen options and keys into the two folders where the game looks, added to what stands there."""
    options, keymap = local / "PlayerOptions.json", synced / f"{getpass.getuser()}.Keymap2.json"
    save(options, read(options) | CHOSEN["options"] | (more or {}))
    keys = read(keymap)
    save(keymap, keys | {KEYS: (keys.get(KEYS) or {}) | CHOSEN["keys"]})


def running() -> int:
    """The number of the test game's process, 0 if there is none. A second one would share its saves, whether it answers or not."""
    if not PROCESS.exists():
        return 0
    number = PROCESS.read_text()
    listed = subprocess.run(["tasklist", "/NH", "/FI", f"PID eq {number}", "/FI", "IMAGENAME eq CoQ.exe"], capture_output=True, text=True).stdout
    return int(number) if "CoQ.exe" in listed else 0  # Windows gives a number out again


def gone(seconds: float) -> str:
    end = time.time() + seconds
    while running():
        if time.time() > end:
            raise TimeoutError("the test game still runs: `kill` ends it")
        time.sleep(0.2)
    return "gone"


def launch(workshop: bool) -> dict[str, Any]:
    if running():
        sys.exit("a test game runs already: `quit` it, or `kill` it when it no longer answers")
    for part in ("save", "shared", "synced"):
        (PLAY / part).mkdir(parents=True, exist_ok=True)
    settle(PLAY / "shared", PLAY / "synced", OPTIONS)
    SETTING.write_text(f"{20000 + secrets.randbelow(20000)} {secrets.token_hex(16)}")
    folders = [word for part, flag in (("save", "-SAVEPATH"), ("shared", "-SHAREDPATH"), ("synced", "-SYNCEDPATH")) for word in (flag, PLAY / part)]
    steam = [] if workshop else ["STEAM:NO"]
    game = subprocess.Popen(
        [GAME / "CoQ.exe", "-batchmode", "-nographics", "-logFile", PLAY / "player.log", *folders, "NOMETRICS", *steam, "-end"],
        cwd=GAME,
        env=os.environ | {"QUD_BRIDGE": SETTING.read_text(), "SteamAppId": "333640", "SteamGameId": "333640"},
        creationflags=subprocess.DETACHED_PROCESS | subprocess.BELOW_NORMAL_PRIORITY_CLASS,
    )
    PROCESS.write_text(str(game.pid))
    end = time.time() + PATIENCE
    while time.time() < end and game.poll() is None:
        try:
            wait("view", "MainMenu", end - time.time(), 0)
            if (state := ask("state")["result"])["window"] == "MainMenu":  # with many mods it takes keys later than its view is there
                return dict(state)
            time.sleep(0.5)
        except (urllib.error.URLError, TimeoutError):
            time.sleep(0.5)
    game.kill()
    raise TimeoutError(f"no main menu; see {PLAY / 'player.log'}")


def begin(argument: str, own: bool = False) -> dict[str, Any]:
    """Into a game, past the windows that open it."""
    since = ask("begin", argument, own)["cursor"]
    wait("view", "WorldCreationProgress", 60, since, own)
    wait("message", "embark", 240, since, own)
    return past_opening(since, own)


def past_opening(since: int, own: bool = False) -> dict[str, Any]:
    """Past the windows that open a game: two, the second a moment after the first; mods can bring more."""
    for _ in range(20):
        state = ask("state", own=own)["result"]
        if state["view"] == "Stage" and any("arrive" in entry[3] for entry in ask("after", str(since), own)["result"]):
            return dict(state)
        act("press", "space", own=own)
    raise TimeoutError("the windows that open the game do not go away: " + show(ask("after", str(since), own)["result"][-3:]))


def show(entries: list[Entry]) -> str:
    return "\n".join(f"{number} {ms} {kind}: {text}" for number, ms, kind, text in entries)


def main(words: list[str]) -> str:
    own = words[:1] == ["own"]
    name, argument = (words[own:] + ["", ""])[:2]
    if argument.startswith("@"):
        argument = Path(argument[1:]).read_text(encoding="utf-8")
    match name:
        case "build":
            build()
            return "in the game"
        case "launch":
            return json.dumps(launch(argument == "mods"), indent=1)
        case "begin":
            return json.dumps(begin(argument or "occular", own), indent=1)
        case "wait":
            text, seconds = words[own + 2 :]
            return show([wait(argument, text, float(seconds), now(own), own)])
        case "on":
            SWITCH.write_text(f"{20000 + secrets.randbelow(20000)} {secrets.token_hex(16)}")
            return "on from the next start"
        case "settle":
            settle(OWN_DATA / "Local", OWN_DATA / "Synced")
            return "in the game: " + ", ".join([*CHOSEN["options"], *CHOSEN["keys"]])
        case "off":
            SWITCH.unlink(missing_ok=True)
            return "off from the next start"
        case "press" | "old" | "wish" | "focus":
            return show(act(name, argument, own=own))
        case "after":
            return show(ask(name, argument, own)["result"])
        case "quit":
            ask(name, own=own)
            return "asked" if own else gone(30)
        case "kill":
            if number := running():
                os.kill(number, signal.SIGTERM)
            return gone(10)
        case "state" | "texts" | "rows" | "around" | "eval":
            result = ask(name, argument, own)["result"]
            return result if isinstance(result, str) else json.dumps(result, indent=1, ensure_ascii=False)
    return __doc__ or ""


if __name__ == "__main__":
    sys.stdout.reconfigure(encoding="utf-8", errors="replace")  # type: ignore[union-attr]
    print(main(sys.argv[1:]))
