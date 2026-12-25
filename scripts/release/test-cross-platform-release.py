"""Exercise release sealing with real files; no builds, network or publication."""
import importlib.util
import json
from pathlib import Path
import shutil
import tarfile
import unittest
import uuid
import zipfile

spec = importlib.util.spec_from_file_location("release", Path(__file__).with_name("cross-platform-release.py"))
release = importlib.util.module_from_spec(spec)
spec.loader.exec_module(release)
media_spec = importlib.util.spec_from_file_location("media", Path(__file__).with_name("prepare-linux-media.py"))
media = importlib.util.module_from_spec(media_spec)
media_spec.loader.exec_module(media)


class ReleaseMatrixTests(unittest.TestCase):
    def test_apt_plan_accepts_direct_and_mirror_transport_uris(self):
        rows = media.download_plan("Reading package lists...\n"
            "'http://archive.ubuntu.com/ubuntu/pool/a.deb' a_1_amd64.deb 123 MD5Sum:abc\n"
            "'mirror+file:/etc/apt/mirrors/ubuntu.list/pool/b.deb' b_2_amd64.deb 456 MD5Sum:def\n")
        self.assertEqual([row[1] for row in rows], ["a_1_amd64.deb", "b_2_amd64.deb"])

    def test_linux_editor_archive_deduplicates_only_media_libraries(self):
        root = self.work / "editor"
        media_dir = root / "lib/native/vlc-bundle"
        media_dir.mkdir(parents=True)
        for name, content in (("libexample.so.1", b"same library"),
                              ("libexample.so.1.2", b"same library"),
                              ("libdifferent.so", b"different"),
                              ("notice.txt", b"same library")):
            (media_dir / name).write_bytes(content)
        (root / "other.so").write_bytes(b"same library")
        archive_path = self.work / "editor.tar.gz"
        release.archive(root, archive_path, linux=True, deduplicate_media=True)
        with tarfile.open(archive_path) as archive:
            members = {member.name: member for member in archive.getmembers()}
            prefix = "editor/lib/native/vlc-bundle/"
            original, duplicate = members[prefix + "libexample.so.1"], members[prefix + "libexample.so.1.2"]
            self.assertTrue(original.isfile())
            self.assertTrue(duplicate.islnk())
            self.assertEqual(duplicate.linkname, original.name)
            self.assertEqual(archive.extractfile(duplicate).read(), b"same library")
            for name in (prefix + "libdifferent.so", prefix + "notice.txt", "editor/other.so"):
                self.assertTrue(members[name].isfile())
            archive.extractall(self.work / "extracted", filter="data")
        extracted = self.work / "extracted" / prefix
        self.assertEqual((extracted / "libexample.so.1").read_bytes(), b"same library")
        self.assertEqual((extracted / "libexample.so.1.2").read_bytes(), b"same library")
        release.archive(root, archive_path, linux=True)
        with tarfile.open(archive_path) as archive:
            self.assertTrue(archive.getmember(prefix + "libexample.so.1.2").isfile())

    def test_editor_installs_pinned_extended_payload_on_both_platforms(self):
        for rid, native, marker in (
                ("win-x64", "libvlc/win-x64", "libvlc.dll"),
                ("linux-x64", "native/vlc-bundle", "libvlc.so.5")):
            library = self.work / rid / "lib"
            destination = library / native
            destination.mkdir(parents=True)
            (destination / "old-full-payload").write_text("remove me")
            release.install_editor_extended(library, rid)
            self.assertTrue((destination / marker).is_file())
            self.assertFalse((destination / "old-full-payload").exists())

    def test_full_linux_asset_keeps_native_files_and_licenses(self):
        media = self.work / "media"
        (media / "native/vlc/plugins").mkdir(parents=True)
        (media / "native/libvlc.so.5").write_bytes(b"library")
        (media / "native/libvlc.so.5.0").write_bytes(b"library")
        (media / "native/vlc/plugins/plugin.so").write_bytes(b"plugin")
        (media / "licenses").mkdir()
        (media / "licenses/license.txt").write_text("license")
        (media / "media-manifest.json").write_text("{}")
        assets = self.work / "assets"
        assets.mkdir()
        info = release.full_vlc_asset(self.work, media, assets, self.version, "linux-x64")
        path = assets / info["asset"]
        self.assertEqual(info["sha256"], release.digest(path))
        with zipfile.ZipFile(path) as zipped:
            self.assertEqual(zipped.read("native/libvlc.so.5"), b"library")
            self.assertNotIn("native/libvlc.so.5.0", zipped.namelist())
            self.assertEqual(json.loads(zipped.read("vlc-aliases.json")),
                             {"native/libvlc.so.5.0": "native/libvlc.so.5"})
            self.assertEqual(zipped.read("licenses/license.txt"), b"license")

    def setUp(self):
        self.work = release.REPO / "output" / (".release-matrix-" + uuid.uuid4().hex)
        self.root, self.inputs = self.work / "release", self.work / "inputs"
        self.version, self.commit = "1.2.3-preview.1", "fixture-commit"
        self.root.mkdir(parents=True)
        release.write(self.root / "release-index.json", {"schemaVersion": 1, "version": self.version,
                      "tag": "v" + self.version, "sourceCommit": self.commit,
                      "packageValidation": {"passed": True}, "files": []})
        self.names = release.expected_assets(self.version)
        for rid in ("win-x64", "linux-x64", "android-arm64"):
            for deployment in (("AOT",) if rid == "android-arm64" else ("SelfContained",)):
                bundle = self.inputs / (rid + "-" + deployment)
                assets = bundle / "assets"
                assets.mkdir(parents=True)
                for name in self.names:
                    if rid not in name:
                        continue
                    if deployment == "FrameworkDependent" and "framework-dependent" not in name:
                        continue
                    if deployment == "SelfContained" and "framework-dependent" in name:
                        continue
                    (assets / name).write_text("fixture payload: " + name)
                release.write(bundle / "bundle.json", {"passed": True, "version": self.version,
                              "sourceCommit": self.commit, "target": rid, "deployment": deployment,
                              "files": release.inventory(assets)})

    def tearDown(self):
        self.assertEqual(self.work.parent, release.REPO / "output")
        shutil.rmtree(self.work)

    def seal(self):
        release.seal(self.root, self.inputs, self.version, self.commit, "v" + self.version)

    def test_complete_matrix_is_sealed_with_every_hash(self):
        self.assertEqual(len(self.names), 7)
        self.seal()
        index = release.read(self.root / "release-index.json")
        self.assertEqual(index["schemaVersion"], 2)
        self.assertEqual({path.name for path in (self.root / "assets").iterdir()}, self.names)
        release.verify_files(self.root, index["files"])
        self.assertEqual(len((self.root / "SHA256SUMS").read_text().splitlines()), 7)

    def test_missing_platform_fails_before_sealing(self):
        (self.inputs / "android-arm64-AOT/bundle.json").unlink()
        with self.assertRaisesRegex(ValueError, "Incomplete"):
            self.seal()

    def test_wrong_source_cannot_mix_releases(self):
        path = self.inputs / "linux-x64-SelfContained/bundle.json"
        bundle = release.read(path)
        bundle["sourceCommit"] = "another-commit"
        release.write(path, bundle)
        with self.assertRaisesRegex(ValueError, "source/version"):
            self.seal()

    def test_changed_payload_is_rejected(self):
        path = next((self.inputs / "win-x64-SelfContained/assets").iterdir())
        path.write_text("tampered")
        with self.assertRaisesRegex(ValueError, "changed"):
            self.seal()

    def test_desktop_demo_requires_aot_evidence_and_manifest(self):
        bundle = self.inputs / "win-x64-SelfContained"
        package = self.work / "demo.zip"
        with zipfile.ZipFile(package, "w") as archive:
            archive.writestr("docs/release-manifest.json", json.dumps({"nativeAot": True, "runtime": "win-x64",
                "version": self.version, "content": {"projectId": "GameTestCase"}}))
            for path in ("lib/live2d/Live2DCubismCore.dll", "docs/ThirdParty/Live2D/SDK-LICENSE.md",
                         "docs/ThirdParty/Live2D/CORE-LICENSE.md", "docs/ThirdParty/Live2D/NOTICE.txt"):
                archive.writestr(path, "fixture")
        report = self.work / "demo-report.json"
        evidence = {"passed": True, "version": self.version, "sourceCommit": self.commit,
                    "target": "win-x64", "compilation": "AOT", "videoProfile": "basic",
                    "projectId": "GameTestCase", "sha256": release.digest(package)}
        release.write(report, evidence)
        missing = self.work / "missing-live2d.zip"
        with zipfile.ZipFile(missing, "w") as archive:
            archive.writestr("docs/release-manifest.json", json.dumps({"nativeAot": True, "runtime": "win-x64",
                "version": self.version, "content": {"projectId": "GameTestCase"}}))
        release.write(report, {**evidence, "sha256": release.digest(missing)})
        with self.assertRaisesRegex(ValueError, "missing Live2D dependency"):
            release.aot_demo(bundle, missing, report, self.version, self.commit, "win-x64")
        release.write(report, evidence)
        old_game = bundle / "assets" / release.asset_name("CrossPlatform-Sample-GameTestCase", self.version, "win-x64", "SelfContained")
        release.aot_demo(bundle, package, report, self.version, self.commit, "win-x64")
        self.assertEqual(old_game.read_bytes(), package.read_bytes())
        self.assertEqual(len(list((bundle / "assets").glob("*Sample*.zip"))), 1)
        release.verify_files(bundle / "assets", release.read(bundle / "bundle.json")["files"])
        evidence["videoProfile"] = "full"
        release.write(report, evidence)
        with self.assertRaisesRegex(ValueError, "evidence"):
            release.aot_demo(bundle, package, report, self.version, self.commit, "win-x64")

    def test_traversal_and_duplicate_entries_are_rejected(self):
        with self.assertRaisesRegex(ValueError, "Invalid"):
            release.verify_files(self.root, [{"path": "../escape", "size": 0, "sha256": "x"}])
        path = self.root / "file"
        path.write_text("content")
        item = {"path": "file", "size": path.stat().st_size, "sha256": release.digest(path)}
        with self.assertRaisesRegex(ValueError, "changed"):
            release.verify_files(self.root, [item, item])


if __name__ == "__main__":
    unittest.main()
