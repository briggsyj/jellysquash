"""Tests for package.py, update_manifest.py and plugin_meta.py (stdlib unittest)."""

from __future__ import annotations

import hashlib
import json
import sys
import tempfile
import unittest
import zipfile
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(ROOT / "scripts"))

import package  # noqa: E402
import update_manifest  # noqa: E402
from plugin_meta import read_build_yaml, version_from_tag  # noqa: E402

BUILD_YAML = ROOT / "build.yaml"
MD5_A = "0123456789abcdef0123456789abcdef"
MD5_B = "fedcba9876543210fedcba9876543210"


class PluginMetaTests(unittest.TestCase):
    def test_reads_repo_build_yaml(self):
        meta = read_build_yaml(BUILD_YAML)
        self.assertEqual(meta["name"], "Jellysquash")
        self.assertEqual(meta["targetAbi"], "12.4.0.0")
        self.assertEqual(meta["artifacts"], ["Jellyfin.Plugin.Jellysquash.dll"])
        self.assertTrue(meta["overview"].startswith("Resizes posters, backdrops"))
        self.assertNotIn("\n", meta["overview"])

    def test_guid_matches_plugin_source(self):
        source = (ROOT / "Jellyfin.Plugin.Jellysquash" / "Plugin.cs").read_text(encoding="utf-8")
        self.assertIn(read_build_yaml(BUILD_YAML)["guid"], source)

    def test_version_from_tag(self):
        self.assertEqual(version_from_tag("v1.2.3"), "1.2.3.0")
        self.assertEqual(version_from_tag("1.2.3"), "1.2.3.0")
        self.assertEqual(version_from_tag("0.3.0.0"), "0.3.0.0")
        self.assertEqual(version_from_tag("v0.3.0-rc.2"), "0.3.0.0")
        self.assertEqual(version_from_tag("0.3.0.1-rc.1"), "0.3.0.1")
        for bad in ("v1.2", "v1.2.3-rc1", "1.2.3.4.5", "vx.y.z", "release"):
            with self.assertRaises(ValueError):
                version_from_tag(bad)


class PackageTests(unittest.TestCase):
    def test_zip_contents_meta_and_md5(self):
        with tempfile.TemporaryDirectory() as tmp:
            bin_dir = Path(tmp) / "bin"
            bin_dir.mkdir()
            (bin_dir / "Jellyfin.Plugin.Jellysquash.dll").write_bytes(b"dll")
            (bin_dir / "SkiaSharp.dll").write_bytes(b"not shipped")

            zip_path, md5 = package.package(BUILD_YAML, bin_dir, Path(tmp) / "out", "1.2.3.0", "Fixes", "2026-12-21T00:00:00Z")

            self.assertEqual(zip_path.name, "jellysquash_1.2.3.0.zip")
            self.assertEqual(md5, hashlib.md5(zip_path.read_bytes()).hexdigest())
            with zipfile.ZipFile(zip_path) as zf:
                self.assertEqual(sorted(zf.namelist()), ["Jellyfin.Plugin.Jellysquash.dll", "meta.json"])
                meta = json.loads(zf.read("meta.json"))
            self.assertEqual(meta["version"], "1.2.3.0")
            self.assertEqual(meta["targetAbi"], "12.4.0.0")
            self.assertEqual(meta["guid"], "ff586bfe-f7f9-4a48-abf1-047d16fa0f11")
            self.assertEqual(meta["changelog"], "Fixes")

            # Reproducible: same inputs, same checksum.
            _, md5_again = package.package(BUILD_YAML, bin_dir, Path(tmp) / "out2", "1.2.3.0", "Fixes", "2026-12-21T00:00:00Z")
            self.assertEqual(md5, md5_again)

    def test_missing_dll_fails(self):
        with tempfile.TemporaryDirectory() as tmp:
            with self.assertRaises(FileNotFoundError):
                package.package(BUILD_YAML, Path(tmp), Path(tmp) / "out", "1.0.0.0", "", "t")

    def test_bad_version_fails(self):
        with tempfile.TemporaryDirectory() as tmp:
            with self.assertRaises(ValueError):
                package.package(BUILD_YAML, Path(tmp), Path(tmp), "1.0.0", "", "t")


class ManifestTests(unittest.TestCase):
    def setUp(self):
        self.meta = read_build_yaml(BUILD_YAML)

    def add(self, manifest, version, checksum=MD5_A):
        url = f"https://github.com/briggsyj/jellysquash/releases/download/v{version[:-2]}/jellysquash_{version}.zip"
        return update_manifest.update(manifest, self.meta, version, url, checksum, f"v{version}", "2026-12-21T00:00:00Z")

    def test_first_release_creates_plugin_entry(self):
        manifest = self.add(None, "1.0.0.0")
        self.assertEqual(len(manifest), 1)
        plugin = manifest[0]
        self.assertEqual(plugin["guid"], self.meta["guid"])
        self.assertEqual(plugin["name"], "Jellysquash")
        self.assertEqual(plugin["imageUrl"], self.meta["imageUrl"])
        self.assertEqual([v["version"] for v in plugin["versions"]], ["1.0.0.0"])
        self.assertEqual(plugin["versions"][0]["targetAbi"], "12.4.0.0")

    def test_second_release_newest_first_and_keeps_old(self):
        manifest = self.add(None, "1.0.0.0")
        manifest = self.add(manifest, "1.10.0.0")
        manifest = self.add(manifest, "1.2.0.0")
        self.assertEqual([v["version"] for v in manifest[0]["versions"]], ["1.10.0.0", "1.2.0.0", "1.0.0.0"])

    def test_rerun_replaces_same_version(self):
        manifest = self.add(None, "1.0.0.0", MD5_A)
        manifest = self.add(manifest, "1.0.0.0", MD5_B)
        versions = manifest[0]["versions"]
        self.assertEqual(len(versions), 1)
        self.assertEqual(versions[0]["checksum"], MD5_B)

    def test_other_plugins_are_kept(self):
        other = {"guid": "other", "name": "Other", "description": "d", "overview": "o", "owner": "x", "category": "General", "versions": []}
        manifest = self.add([other], "1.0.0.0")
        self.assertEqual([p["guid"] for p in manifest], ["other", self.meta["guid"]])

    def test_invalid_input_rejected(self):
        with self.assertRaises(ValueError):
            self.add(None, "1.0.0")
        with self.assertRaises(ValueError):
            self.add(None, "1.0.0.0", checksum="not-md5")
        with self.assertRaises(ValueError):
            update_manifest.update(None, self.meta, "1.0.0.0", "http://insecure/x.zip", MD5_A, "", "t")

    def test_cli_writes_valid_json(self):
        with tempfile.TemporaryDirectory() as tmp:
            path = Path(tmp) / "manifest.json"
            args = ["--manifest", str(path), "--source-url", "https://example.org/a.zip", "--checksum", MD5_A, "--timestamp", "t"]
            update_manifest.main(args + ["--version", "1.0.0.0"])
            update_manifest.main(args + ["--version", "1.1.0.0"])
            data = json.loads(path.read_text(encoding="utf-8"))
            self.assertEqual([v["version"] for v in data[0]["versions"]], ["1.1.0.0", "1.0.0.0"])


if __name__ == "__main__":
    unittest.main()
