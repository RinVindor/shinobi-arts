#!/usr/bin/env python3
"""Downloads the game libraries the mod is built against, for machines without the game (the pull request check).

    python3 tools/get_game_files.py <version> <folder>

Fetches the official dedicated server from the Vintage Story download site and checks its checksum. The folder can
then be used as VintageStoryDir, and tools/server_check.py can start the server in it.
"""
import hashlib
import io
import os
import sys
import tarfile
import urllib.request
import zipfile

# Version: (release channel on the download site, accepted SHA-256 sums of the Linux server archive).
SERVERS = {
    "1.22.7": ("stable", ("a7d4a520604590a96de812ee6c6baf4404d43d86cf1ec4fbac1b3a580b52c847",)),
    "1.23.0-rc.1": ("unstable", ("00082394e9b6d899becfe4636e4a8911f628cf63548c256787e1bab375d8c361",)),
    "1.23.0-pre.5": ("pre", ("f1ac9946d2458f98e1c6456d6b68228f448decebee096e8ffd070b11d9578a9a",)),
    # Uploaded twice on 14 December 2026 under the same name; the download site serves either one.
    "1.23.0-pre.4": ("pre", ("d5f05cffaf28e0d8ea50ece527117b9d1dc374a1408b265db5b023f7f7131665",
                             "aa56fe47467d53635b3a7d9a970eec73fb6ada3ee714d31053afbc93cddf685a")),
}
SERVER_URL = "https://cdn.vintagestory.at/gamefiles/%s/vs_server_linux-x64_%s.tar.gz"
# The mod references OpenTK.Core, which the client ships and the server does not.
OPENTK_URL = "https://api.nuget.org/v3-flatcontainer/opentk.core/4.9.4/opentk.core.4.9.4.nupkg"


def fetch(url):
    print("Downloading", url)
    with urllib.request.urlopen(url, timeout=120) as reply:
        return reply.read()


def main():
    if len(sys.argv) != 3 or sys.argv[1] not in SERVERS:
        sys.exit("Usage: get_game_files.py <%s> <folder>" % "|".join(SERVERS))
    version, folder = sys.argv[1], sys.argv[2]
    channel, expected = SERVERS[version]
    archive = fetch(SERVER_URL % (channel, version))
    actual = hashlib.sha256(archive).hexdigest()
    if actual not in expected:
        sys.exit("Checksum of the %s server is %s, expected %s" % (version, actual, " or ".join(expected)))
    os.makedirs(folder, exist_ok=True)
    with tarfile.open(fileobj=io.BytesIO(archive), mode="r:gz") as tar:
        tar.extractall(folder, filter="data")
    with zipfile.ZipFile(io.BytesIO(fetch(OPENTK_URL))) as package:
        library = next(n for n in sorted(package.namelist(), reverse=True) if n.startswith("lib/net") and n.endswith("/OpenTK.Core.dll"))
        with open(os.path.join(folder, "Lib", "OpenTK.Core.dll"), "wb") as out:
            out.write(package.read(library))
    print("Game files for", version, "are in", folder)


if __name__ == "__main__":
    main()
