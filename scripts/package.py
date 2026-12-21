#!/usr/bin/env python3
"""Build the plugin zip (DLL + meta.json) and print its MD5 (design D14).

Usage: package.py --version 1.2.3.0 --bin <publish dir> --out <dir> [--changelog TEXT] [--timestamp ISO]
"""

from __future__ import annotations

import argparse
import hashlib
import json
import sys
import zipfile
from datetime import datetime, timezone
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parent))
from plugin_meta import read_build_yaml, version_key  # noqa: E402

FORBIDDEN = ("skiasharp",)


def build_meta(meta: dict, version: str, changelog: str, timestamp: str) -> dict:
    return {
        "category": meta["category"],
        "changelog": changelog,
        "description": meta["description"],
        "guid": meta["guid"],
        "name": meta["name"],
        "overview": meta["overview"],
        "owner": meta["owner"],
        "targetAbi": meta["targetAbi"],
        "timestamp": timestamp,
        "version": version,
        "status": "Active",
        "autoUpdate": True,
        "imagePath": "",
        "assemblies": [],
    }


def package(build_yaml: Path, bin_dir: Path, out_dir: Path, version: str, changelog: str, timestamp: str) -> tuple[Path, str]:
    version_key(version)
    meta = read_build_yaml(build_yaml)
    artifacts = meta.get("artifacts") or []
    if not artifacts:
        raise ValueError("build.yaml: no artifacts listed")
    for name in artifacts:
        if any(f in name.lower() for f in FORBIDDEN):
            raise ValueError(f"refusing to ship {name}: Jellyfin provides it")
        if not (bin_dir / name).is_file():
            raise FileNotFoundError(bin_dir / name)
    out_dir.mkdir(parents=True, exist_ok=True)
    zip_path = out_dir / f"{meta['name'].lower()}_{version}.zip"
    fixed_time = (2000, 1, 1, 0, 0, 0)  # reproducible zip
    with zipfile.ZipFile(zip_path, "w", zipfile.ZIP_DEFLATED) as zf:
        for name in artifacts:
            info = zipfile.ZipInfo(name, fixed_time)
            info.compress_type = zipfile.ZIP_DEFLATED
            zf.writestr(info, (bin_dir / name).read_bytes())
        info = zipfile.ZipInfo("meta.json", fixed_time)
        info.compress_type = zipfile.ZIP_DEFLATED
        zf.writestr(info, json.dumps(build_meta(meta, version, changelog, timestamp), indent=2))
    md5 = hashlib.md5(zip_path.read_bytes()).hexdigest()  # noqa: S324 - Jellyfin's checksum format
    return zip_path, md5


def main(argv: list[str] | None = None) -> int:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--version", required=True)
    parser.add_argument("--bin", required=True, type=Path)
    parser.add_argument("--out", required=True, type=Path)
    parser.add_argument("--build-yaml", default=Path(__file__).resolve().parent.parent / "build.yaml", type=Path)
    parser.add_argument("--changelog", default="")
    parser.add_argument("--timestamp", default=datetime.now(timezone.utc).strftime("%Y-%m-%dT%H:%M:%SZ"))
    args = parser.parse_args(argv)
    zip_path, md5 = package(args.build_yaml, args.bin, args.out, args.version, args.changelog, args.timestamp)
    print(f"zip={zip_path}")
    print(f"md5={md5}")
    return 0


if __name__ == "__main__":
    sys.exit(main())
