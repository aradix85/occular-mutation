"""What would go wrong in the bridge without anybody noticing, above all a call that asks the wrong game."""

import json
import os
import subprocess
import threading
from collections.abc import Iterator
from http.server import BaseHTTPRequestHandler, HTTPServer
from pathlib import Path
from types import SimpleNamespace
from typing import Any

import pytest

import bridge


class Game(BaseHTTPRequestHandler):
    """A bridge that answers from a log which grows by one sentence with every key."""

    def do_POST(self) -> None:
        argument = self.rfile.read(int(self.headers["Content-Length"])).decode()
        server: Any = self.server
        server.asked.append((self.path, argument, self.headers["X-Intervene"]))
        cursor = len(server.log)  # what comes of the request comes after its answer
        if self.path == "/press":
            server.log += [[len(server.log) + 1, 0, "say", f"{server.name} {argument}"], [len(server.log) + 2, 0, "keys", "done"]]
        if self.path == "/begin":
            for kind, text in (("view", "WorldCreationProgress"), ("message", "You embark"), ("message", "you arrive")):
                server.log.append([len(server.log) + 1, 0, kind, text])
        result: Any = {"view": "Stage"} if self.path == "/state" else None
        if self.path == "/after":
            result = [entry for entry in server.log if entry[0] > int(argument)]
        body = json.dumps({"result": result, "error": None, "cursor": cursor}).encode()
        self.send_response(200)
        self.end_headers()
        self.wfile.write(body)

    def log_message(self, *_: object) -> None:
        pass


@pytest.fixture
def games(tmp_path: Path, monkeypatch: pytest.MonkeyPatch) -> Iterator[dict[str, Any]]:
    """A test game and the player's own, both running."""
    running: dict[str, Any] = {}
    for name, setting in (("test", "SETTING"), ("own", "SWITCH")):
        server: Any = HTTPServer(("127.0.0.1", 0), Game)
        server.name, server.log, server.asked = name, [], []
        threading.Thread(target=server.serve_forever, daemon=True).start()
        (tmp_path / name).write_text(f"{server.server_port} word")
        monkeypatch.setattr(bridge, setting, tmp_path / name)
        running[name] = server
    yield running
    for server in running.values():
        server.shutdown()


def test_a_key_in_the_players_own_game_is_answered_by_that_only(games: dict[str, Any]) -> None:
    assert [entry[3] for entry in bridge.act("press", "F6", quiet=0, own=True)] == ["own F6"]
    assert games["test"].asked == []
    assert ("/press", "F6", "yes") in games["own"].asked


def test_a_key_in_a_test_game_brings_only_what_came_of_it(games: dict[str, Any]) -> None:
    bridge.act("press", "F6", quiet=0)
    assert [entry[3] for entry in bridge.act("press", "F8", quiet=0)] == ["test F8"]
    assert games["own"].asked == []


def test_waiting_gives_up(games: dict[str, Any]) -> None:
    with pytest.raises(TimeoutError):
        bridge.wait("say", "never", 0.1, 0)


def test_what_the_player_chose_stays_beside_what_is_set(tmp_path: Path, monkeypatch: pytest.MonkeyPatch) -> None:
    monkeypatch.setattr(bridge, "CHOSEN", {"options": {"OptionBooks": "Yes"}, "keys": {"Drink": ["<Keyboard>/b"]}})
    bridge.save(tmp_path / "PlayerOptions.json", {"OptionMasterVolume": "40", "OptionBooks": "No"})
    bridge.settle(tmp_path, tmp_path)
    keymap = next(tmp_path.glob("*.Keymap2.json"))
    bridge.save(keymap, {bridge.KEYS: {"CmdHelp": ["<Keyboard>/f2"], "Drink": ["<Keyboard>/p"]}, "GamepadAltBind": "x"})
    bridge.settle(tmp_path, tmp_path)
    assert bridge.read(tmp_path / "PlayerOptions.json") == {"OptionMasterVolume": "40", "OptionBooks": "Yes"}
    assert bridge.read(keymap) == {bridge.KEYS: {"CmdHelp": ["<Keyboard>/f2"], "Drink": ["<Keyboard>/b"]}, "GamepadAltBind": "x"}


def test_the_game_is_found_where_it_is_named(monkeypatch: pytest.MonkeyPatch, tmp_path: Path) -> None:
    monkeypatch.setenv("QUD_DIR", str(tmp_path))
    assert bridge.find_game() == tmp_path


def test_only_what_changes_something_says_that_the_player_asked_for_it(games: dict[str, Any]) -> None:
    bridge.main(["own", "state"])
    bridge.main(["own", "press", "F6"])
    asked = {(path, header) for path, _, header in games["own"].asked}
    assert {("/state", None), ("/after", None), ("/press", "yes")} == asked


def test_a_game_is_begun_where_it_is_asked(games: dict[str, Any]) -> None:
    bridge.main(["own", "begin", "seed"])
    assert games["test"].asked == []


def test_a_game_that_does_not_answer_still_runs(tmp_path: Path, monkeypatch: pytest.MonkeyPatch) -> None:
    monkeypatch.setattr(bridge, "PROCESS", tmp_path / "game.pid")
    assert bridge.running() == 0
    (tmp_path / "game.pid").write_text(str(os.getpid()))
    assert bridge.running() == 0  # the number went to another program
    monkeypatch.setattr(subprocess, "run", lambda *_, **__: SimpleNamespace(stdout=f"CoQ.exe    {os.getpid()} Console"))
    assert bridge.running() == os.getpid()


def test_what_a_mod_needs_to_speak_outlives_a_build(tmp_path: Path, monkeypatch: pytest.MonkeyPatch) -> None:
    for path in ("source/Speech.cs", "game/Kept/Native/prism.dll", "game/Kept/Old.cs", "own/Mods/New/Native/prism.dll"):
        (tmp_path / path).parent.mkdir(parents=True, exist_ok=True)
        (tmp_path / path).write_text(path)
    monkeypatch.setattr(bridge, "MODS", tmp_path / "game")
    monkeypatch.setattr(bridge, "OWN_DATA", tmp_path / "own")
    monkeypatch.setitem(bridge.CONFIG, "mods", {"Kept": tmp_path / "source", "New": tmp_path / "source"})
    bridge.build()
    found = sorted(path.relative_to(tmp_path / "game").as_posix() for path in (tmp_path / "game").rglob("*.*"))
    assert found == ["Kept/Native/prism.dll", "Kept/Speech.cs", "New/Native/prism.dll", "New/Speech.cs"]
