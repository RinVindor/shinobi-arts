#!/usr/bin/env python3
"""Starts a real dedicated server with the built mod, twice, and fails on anything the mod gets wrong.

    python3 tools/server_check.py <game folder> <mod zip>

Checks that the server reaches its running state, that the mod is loaded, that no error or warning in the logs names
the mod, that every asset patch applies, and that the second start leaves the mod's config files as the first wrote them.
"""
import os
import re
import shutil
import socket
import subprocess
import sys
import tempfile
import threading

START_SECONDS = 240
STOP_SECONDS = 60
RUNNING = "Dedicated Server now running"
MOD = re.compile(r"shinobi", re.I)
PROBLEM = re.compile(r"\[(Error|Warning|Fatal)\]")


def run_server(game, data):
    """One start and stop. Returns True when the server came up."""
    with socket.socket() as probe:
        probe.bind(("", 0))
        port = probe.getsockname()[1]
    server = subprocess.Popen(["dotnet", "VintagestoryServer.dll", "--dataPath", data, "--port", str(port)], cwd=game, text=True, errors="replace",
                              stdin=subprocess.PIPE, stdout=subprocess.PIPE, stderr=subprocess.STDOUT)
    timer = threading.Timer(START_SECONDS, server.kill)
    timer.start()
    running = False
    output = []
    for line in server.stdout:
        output.append(line)
        if RUNNING in line and not running:
            running = True
            timer.cancel()
            timer = threading.Timer(STOP_SECONDS, server.kill)
            timer.start()
            server.stdin.write("/stop\n")
            server.stdin.flush()
    server.wait()
    timer.cancel()
    if not running:
        print("".join(output[-60:]))
    return running


def problems(data):
    """Log entries that name the mod and are not plain notes. A stack trace counts as part of the entry above it."""
    found = []
    logs = os.path.join(data, "Logs")
    for name in sorted(n for n in os.listdir(logs) if n.endswith(".log")):
        with open(os.path.join(logs, name), encoding="utf-8", errors="replace") as fh:
            entries = re.split(r"\n(?=\d+\.\d+\.\d+ \d+:\d+:\d+ \[)", fh.read())
        found += [name + ": " + entry.strip() for entry in entries if PROBLEM.search(entry) and MOD.search(entry)]
        for entry in entries:
            if "JsonPatch Loader" in entry and "no errors" not in entry:
                found.append(name + ": " + entry.strip())
    return found


def configs(data):
    folder = os.path.join(data, "ModConfig")
    found = {}
    for name in sorted(os.listdir(folder)):
        with open(os.path.join(folder, name), encoding="utf-8") as fh:
            found[name] = fh.read()
    return found


def main():
    if len(sys.argv) != 3:
        sys.exit(__doc__)
    game, mod = os.path.abspath(sys.argv[1]), os.path.abspath(sys.argv[2])
    failures = []
    with tempfile.TemporaryDirectory() as data:
        os.mkdir(os.path.join(data, "Mods"))
        shutil.copy(mod, os.path.join(data, "Mods"))
        before = None
        for start in (1, 2):
            if not run_server(game, data):
                failures.append("start %d: the server did not come up" % start)
                failures += problems(data)
                break
            with open(os.path.join(data, "Logs", "server-main.log"), encoding="utf-8", errors="replace") as fh:
                if "ShinobiArts.ChakraSystem" not in fh.read():
                    failures.append("start %d: the mod was not loaded" % start)
            failures += ["start %d: %s" % (start, p) for p in problems(data)]
            after = configs(data)
            if before is not None:
                failures += ["start 2 changed " + name for name in after if after[name] != before.get(name)]
            before = after
    for failure in failures:
        print("FAIL", failure)
    if failures:
        sys.exit(1)
    print("Server check passed:", os.path.basename(mod), "with", len(before), "config files")


if __name__ == "__main__":
    main()
