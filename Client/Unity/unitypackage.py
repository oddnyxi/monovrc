#!/usr/bin/env python3
# SPDX-License-Identifier: GPL-3.0-only
import gzip
import io
import pathlib
import re
import sys
import tarfile


def pack(folder, out, change=lambda text: text):
    count = 0
    with open(out, "wb") as raw, gzip.GzipFile("", "wb", 9, raw, 0) as zipped:
        with tarfile.open(fileobj=zipped, mode="w", format=tarfile.USTAR_FORMAT) as tar:

            def add(name, data):
                info = tarfile.TarInfo(name)
                info.size = len(data)
                tar.addfile(info, io.BytesIO(data))

            for meta in sorted(folder.rglob("*.meta")):
                asset = meta.with_suffix("")
                if not asset.exists():
                    raise ValueError(f"{meta} belongs to nothing")
                text = meta.read_text("utf-8")
                guid = re.search(r"^guid: ([0-9a-f]{32})$", text, re.M)
                if not guid:
                    raise ValueError(f"{meta} has no guid")
                if asset.is_file():
                    data = asset.read_bytes()
                    if asset.suffix == ".cs":
                        data = change(data.decode("utf-8")).encode()
                    add(f"{guid[1]}/asset", data)
                add(f"{guid[1]}/asset.meta", text.encode())
                path = pathlib.PurePosixPath("Assets", folder.name, asset.relative_to(folder).as_posix())
                add(f"{guid[1]}/pathname", str(path).encode())
                count += 1
    return count


if __name__ == "__main__":
    here = pathlib.Path(__file__).resolve().parent
    source = pathlib.Path(sys.argv[1] if len(sys.argv) > 1 else here / "space.nebulaware.uploader").resolve()
    target = pathlib.Path(sys.argv[2] if len(sys.argv) > 2 else here / "nebulaware-uploader.unitypackage")
    print(f"{target}: {pack(source, target)} assets")
