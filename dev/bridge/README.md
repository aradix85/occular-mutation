# Bridge

A mod and a script that test Occular Mutation in the running game. The game starts without a window and without sound, takes keys through its own input as from a keyboard, and gives back what it shows and what the mod says.

Windows only. Tried on game version 2.0.213; it compiles for 2.0.211 as well, but has not been run there. It needs Python 3.12 or later; the game is found through Steam, or where the environment variable `QUD_DIR` says it is.

## Use

```sh
python bridge.py build              # puts the bridge and the mod in the game's own Mods folder
python bridge.py launch             # starts a test game, ten seconds
python bridge.py begin occular      # into a new game; the same seed gives the same world
python bridge.py press "F6 ctrl+pageDown"
python bridge.py quit               # waits until it is gone; `kill` for one that no longer answers
```

`press` prints what came of the keys, a line each: number, milliseconds, kind, text.

```
125 38618 say: Joppa. Column 38, row 23. HP 21 of 21.
127 39804 message: You pass by a torch.
128 39812 queue: You pass by a torch.
```

`say` cuts off what is being read, `queue` waits its turn: those are the mod's words, at the place where they go to the screen reader. `message`, `popup`, `float` (words over the map) and `view` are what the game shows. What is a message and never said is a find.

Without arguments the script lists all it can do: read the texts of a window, look around, run C# in the game, start with the Workshop mods, wait for a line.

- `build` puts the mods in the game's own folder, `CoQ_Data/StreamingAssets/Mods`. That folder goes before the one in your profile: the game you start yourself then uses this copy too. A `Native` folder with Prism stays there, or comes along from your profile, so it speaks. To go back, delete `QudBridge` and `OccularMutation` from that folder.
- A test game has saves and settings of its own in `play` and does not touch yours. It does write to the game's usual log files, and Unity to its own small ones. Achievements are off.
- `bridge.toml` says which mods go in the game and where they come from. With `settings` it can name a file with options and keys for every test game: `{"options": {"OptionAutogetBooks": "Yes"}, "keys": {}}`.
- `python bridge.py on` lets the bridge read along in the game that you start yourself, from its next start until `off`. It speaks as usual then. `own` before a command sends it there: `python bridge.py own state`. Reading changes nothing; `own press` and the like do act in your game.

## How it works

`QudBridge` patches the game at the places where a message, a window or a floating word appears, and Occular Mutation where it hands its text to the screen reader. It listens on a port of this computer only and answers only who sends the word that the script made up. In your own game it opens no port and patches nothing without the switch of `on`. The game does count it as a mod: once you delete it, a save that was made with it asks whether you want to load it without.

- What reads or changes the world runs between two turns, on the game's own thread. With `eval` that is up to you: put a change in `GameManager.Instance.gameQueue.queueTask(() => { ... })`, or a window that it opens can block the game.
- After `begin` and after a key, wait for what you expect (`wait`) and do not count seconds.

`python -m pytest` tests the script without starting the game.
