"""Shared helpers: read build.yaml (stdlib only) and validate versions."""

from __future__ import annotations

import re
from pathlib import Path

VERSION_RE = re.compile(r"^\d+\.\d+\.\d+\.\d+$")
TAG_RE = re.compile(r"^v?(\d+)\.(\d+)\.(\d+)(?:\.(\d+))?(?:-rc\.\d+)?$")


def read_build_yaml(path: str | Path) -> dict:
    """Parse the small subset of YAML build.yaml uses: scalars, `>-` folded text and lists."""
    data: dict = {}
    key = None
    mode = None  # "fold" or "list"
    folded: list[str] = []
    for raw in Path(path).read_text(encoding="utf-8").splitlines():
        line = raw.rstrip()
        if not line or line.lstrip().startswith("#"):
            continue
        if raw.startswith((" ", "\t")) and key is not None:
            item = line.strip()
            if mode == "list" and item.startswith("- "):
                data[key].append(item[2:].strip())
            elif mode == "fold":
                folded.append(item)
            continue
        if mode == "fold" and key is not None:
            data[key] = " ".join(folded)
        key, _, value = line.partition(":")
        key, value = key.strip(), value.strip()
        mode, folded = None, []
        if value in (">-", ">", "|"):
            mode = "fold"
        elif value == "":
            mode = "list"
            data[key] = []
        else:
            data[key] = value.strip("'\"")
    if mode == "fold" and key is not None:
        data[key] = " ".join(folded)
    for required in ("name", "guid", "targetAbi", "owner", "category", "description", "overview"):
        if not data.get(required):
            raise ValueError(f"build.yaml: missing {required}")
    return data


def version_from_tag(tag: str) -> str:
    """Release tag -> plugin version: v1.2.3 or 1.2.3 -> 1.2.3.0, 1.2.3.4 -> 1.2.3.4.

    A leading v and an -rc.N suffix are dropped. Anything else is an error.
    """
    match = TAG_RE.match(tag)
    if not match:
        raise ValueError(f"tag must look like X.Y.Z or X.Y.Z.W (optional v, optional -rc.N), got {tag!r}")
    major, minor, patch, build = match.groups()
    return f"{major}.{minor}.{patch}.{build or 0}"


def version_key(version: str) -> tuple[int, ...]:
    if not VERSION_RE.match(version):
        raise ValueError(f"version must be X.Y.Z.W, got {version!r}")
    return tuple(int(p) for p in version.split("."))
