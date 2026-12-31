#!/usr/bin/env python3
# SPDX-License-Identifier: GPL-3.0-only
"""Builds the website's downloads, preconfigured for this server.

usage: package-downloads.py <release folder> <output folder> <web host> <photon host:port>
"""
import sys
import zipfile
from pathlib import Path

SOURCE = {".cs", ".csproj", ".txt", ".md", ".json", ".asmdef", ".meta"}

CLIENT_README = """Nebula Loader, for VRChat 2022.2.1 with MelonLoader 0.5.4.

1. Copy the Mods and UserData folders into the game folder, next to VRChat.exe.
2. Start the game and sign in with your account from https://{web}

If Mods has a LegacyEndpoint.dll, delete it: it is built in now.
The source is in the source folder. It is under the GPL, version 3.
"""


def add_tree(archive, folder, into, change=lambda text: text):
    for path in sorted(folder.rglob("*")):
        if path.is_file() and path.suffix in SOURCE and not {"bin", "obj"} & set(path.parts):
            text = change(path.read_text(encoding="utf-8-sig"))
            archive.writestr(f"{into}/{path.relative_to(folder).as_posix()}", text)


def client(release, output, web, photon):
    mod = release / "client/mod"
    with zipfile.ZipFile(output / "nebula-client.zip", "w", zipfile.ZIP_DEFLATED) as archive:
        archive.write(mod / "prebuilt/NebulaLoader.dll", "Mods/NebulaLoader.dll")
        archive.writestr("UserData/LegacyEndpoint.txt", f"api=https://{web}\r\nphoton={photon}\r\n")
        archive.writestr("README.txt", CLIENT_README.format(web=web).replace("\n", "\r\n"))
        archive.write(release / "LICENSE", "LICENSE.txt")
        archive.write(mod / "NOTICE.md", "NOTICE.txt")
        archive.write(mod / "ODIUM-LICENSE.txt", "ODIUM-LICENSE.txt")
        add_tree(archive, mod, "source/mod")
        for part in ("Core", "Protocol", "Photon", "Types", "Config", "Compat", "Vendor"):
            add_tree(archive, release / "client/bots" / part, f"source/bots/{part}")
        archive.write(release / "client/bots/Vendor/Concentus/LICENSE", "source/bots/Vendor/Concentus/LICENSE")


def unity(release, output, web):
    sys.dont_write_bytecode = True
    sys.path.insert(0, str(release / "unity"))
    from unitypackage import pack
    pack(release / "unity/space.nebulaware.uploader", output / "nebulaware-uploader.unitypackage",
         lambda text: text.replace("https://vrc.nebulaware.space", f"https://{web}"))
    (output / "nebulaware-unity.zip").unlink(missing_ok=True)  # name used by earlier versions


def main():
    release, output, web, photon = Path(sys.argv[1]), Path(sys.argv[2]), sys.argv[3], sys.argv[4]
    output.mkdir(parents=True, exist_ok=True)
    client(release, output, web, photon)
    unity(release, output, web)


if __name__ == "__main__":
    main()
