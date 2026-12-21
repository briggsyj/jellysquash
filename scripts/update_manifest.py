#!/usr/bin/env python3
"""Add a release to the Jellyfin plugin repository manifest (design D16).

Usage: update_manifest.py --manifest manifest.json --version 1.2.3.0 --source-url URL --checksum MD5
                          [--changelog TEXT] [--timestamp ISO] [--build-yaml build.yaml]
"""

from __future__ import annotations

import argparse
import json
import re
import sys
from datetime import datetime, timezone
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parent))
from plugin_meta import read_build_yaml, version_key  # noqa: E402

MD5_RE = re.compile(r"^[0-9a-f]{32}$")
VERSION_FIELDS = ("version", "changelog", "targetAbi", "sourceUrl", "checksum", "timestamp")


def validate(manifest: list) -> None:
    if not isinstance(manifest, list) or not manifest:
        raise ValueError("manifest must be a non-empty list of plugins")
    for plugin in manifest:
        for field in ("guid", "name", "description", "overview", "owner", "category", "versions"):
            if field not in plugin:
                raise ValueError(f"plugin entry missing {field}")
        for v in plugin["versions"]:
            missing = [f for f in VERSION_FIELDS if not v.get(f) and f != "changelog"]
            if missing:
                raise ValueError(f"version {v.get('version')} missing {missing}")
            version_key(v["version"])
            if not MD5_RE.match(v["checksum"]):
                raise ValueError(f"version {v['version']}: checksum must be an MD5 hex string")
            if not v["sourceUrl"].startswith("https://"):
                raise ValueError(f"version {v['version']}: sourceUrl must be https")


def update(manifest: list | None, meta: dict, version: str, source_url: str, checksum: str, changelog: str, timestamp: str) -> list:
    version_key(version)
    checksum = checksum.lower()
    entry = {
        "version": version,
        "changelog": changelog,
        "targetAbi": meta["targetAbi"],
        "sourceUrl": source_url,
        "checksum": checksum,
        "timestamp": timestamp,
    }
    manifest = manifest or []
    plugin = next((p for p in manifest if p.get("guid") == meta["guid"]), None)
    if plugin is None:
        plugin = {"versions": []}
        manifest.append(plugin)
    plugin.update(
        {
            "guid": meta["guid"],
            "name": meta["name"],
            "description": meta["description"],
            "overview": meta["overview"],
            "owner": meta["owner"],
            "category": meta["category"],
        }
    )
    if meta.get("imageUrl"):
        plugin["imageUrl"] = meta["imageUrl"]
    versions = [v for v in plugin.get("versions", []) if v.get("version") != version]
    versions.append(entry)
    versions.sort(key=lambda v: version_key(v["version"]), reverse=True)
    ordered = {k: v for k, v in plugin.items() if k != "versions"}
    ordered["versions"] = versions
    plugin.clear()
    plugin.update(ordered)
    validate(manifest)
    return manifest


def main(argv: list[str] | None = None) -> int:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--manifest", required=True, type=Path)
    parser.add_argument("--version", required=True)
    parser.add_argument("--source-url", required=True)
    parser.add_argument("--checksum", required=True)
    parser.add_argument("--changelog", default="")
    parser.add_argument("--timestamp", default=datetime.now(timezone.utc).strftime("%Y-%m-%dT%H:%M:%SZ"))
    parser.add_argument("--build-yaml", default=Path(__file__).resolve().parent.parent / "build.yaml", type=Path)
    args = parser.parse_args(argv)

    existing = json.loads(args.manifest.read_text(encoding="utf-8")) if args.manifest.exists() else None
    result = update(existing, read_build_yaml(args.build_yaml), args.version, args.source_url, args.checksum, args.changelog, args.timestamp)
    tmp = args.manifest.with_suffix(".tmp")
    tmp.write_text(json.dumps(result, indent=2) + "\n", encoding="utf-8")
    tmp.replace(args.manifest)
    print(f"manifest updated: {args.version}")
    return 0


if __name__ == "__main__":
    sys.exit(main())
