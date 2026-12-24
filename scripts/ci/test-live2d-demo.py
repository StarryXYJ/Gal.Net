"""Checks for the opt-in Live2D release fixture."""
import hashlib
import io
import json
from pathlib import Path
import shutil
import unittest
from unittest.mock import patch
import zipfile

import live2d_demo


class Live2DDemoTest(unittest.TestCase):
    def test_download_verifies_and_reuses_archive(self):
        work = Path(__file__).resolve().parents[2] / "output/live2d-demo-test/download"
        if work.exists():
            self.assertFalse(work.is_symlink())
            self.assertEqual(work.resolve().parent, (Path(__file__).resolve().parents[2] / "output/live2d-demo-test").resolve())
            shutil.rmtree(work)
        contents = b"test SDK archive"
        with patch.object(live2d_demo, "SDK_SHA256", hashlib.sha256(contents).hexdigest()):
            with patch.object(live2d_demo.urllib.request, "urlopen", return_value=io.BytesIO(contents)) as request:
                sdk = live2d_demo.download_sdk(work)
                self.assertEqual(sdk.read_bytes(), contents)
                request.assert_called_once()
            with patch.object(live2d_demo.urllib.request, "urlopen", side_effect=AssertionError("unexpected download")):
                self.assertEqual(live2d_demo.download_sdk(work), sdk)
            sdk.write_bytes(b"invalid existing archive")
            with self.assertRaisesRegex(ValueError, "pinned SDK"):
                live2d_demo.download_sdk(work)
            self.assertEqual(sdk.read_bytes(), b"invalid existing archive")
            sdk.unlink()
            with patch.object(live2d_demo.urllib.request, "urlopen", return_value=io.BytesIO(b"invalid download")):
                with self.assertRaisesRegex(ValueError, "pinned SDK"):
                    live2d_demo.download_sdk(work)
            self.assertEqual(list(work.iterdir()), [])

    def test_fixture_is_repeatable_and_excludes_audio(self):
        root = Path(__file__).resolve().parents[2] / "output/live2d-demo-test"
        root.mkdir(parents=True, exist_ok=True)
        work = root / "fixture"
        if work.exists():
            self.assertFalse(work.is_symlink())
            self.assertEqual(work.resolve().parent, root.resolve())
            shutil.rmtree(work)
        work.mkdir()
        sdk = work / "sdk.zip"
        refs = {"Moc": "Haru.moc3", "Textures": ["texture.png"],
                "Expressions": [{"File": "expressions/F04.exp3.json"}],
                "Motions": {"TapBody": [{"File": "motions/tap.motion3.json", "Sound": "voice.wav"}]}}
        with zipfile.ZipFile(sdk, "w") as archive:
            archive.writestr(live2d_demo.MODEL_ROOT + "Haru.model3.json", json.dumps({"FileReferences": refs}))
            for name in ("Haru.moc3", "texture.png", "expressions/F04.exp3.json", "motions/tap.motion3.json", "voice.wav"):
                archive.writestr(live2d_demo.MODEL_ROOT + name, name)
            archive.writestr(live2d_demo.CORE, b"core")
            archive.writestr(live2d_demo.SDK_ROOT + "LICENSE.md", b"sdk license")
            archive.writestr(live2d_demo.SDK_ROOT + "Core/LICENSE.md", b"core license")
        original_hash = live2d_demo.SDK_SHA256
        try:
            live2d_demo.SDK_SHA256 = hashlib.sha256(sdk.read_bytes()).hexdigest()
            outputs = []
            for name in ("first", "second"):
                game = work / name
                (game / "Graph/groups").mkdir(parents=True)
                (game / "Graph/groups/intro.rawgalgroup").write_text(json.dumps({"entries": [{"id": "welcome"}]}), encoding="utf-8")
                for culture in ("en-US", "zh-CN"):
                    path = game / "I18n" / culture / "groups"
                    path.mkdir(parents=True)
                    (path / "intro.json").write_text("{}", encoding="utf-8")
                live2d_demo.prepare(sdk, game, work / (name + ".dll"))
                notice = (work / "notices/NOTICE.txt").read_text(encoding="utf-8")
                self.assertIn("This content uses sample data owned and copyrighted by Live2D Inc.", notice)
                self.assertIn("本作品的角色在运用株式会社Live2D的著作物素材样本", notice)
                assets = game / "Assets/Live2D/Haru"
                self.assertFalse(list(assets.rglob("*.wav")))
                model = json.loads((assets / "Haru.model3.json").read_text(encoding="utf-8"))
                self.assertNotIn("Sound", model["FileReferences"]["Motions"]["TapBody"][0])
                self.assertEqual("live2d", json.loads((assets / "Haru.model3.json.meta").read_text())["type"])
                live2d_demo.prepare_assets(sdk, game, work / (name + ".dll"))
                outputs.append({p.relative_to(assets).as_posix(): p.read_bytes() for p in assets.rglob("*") if p.is_file()})
            self.assertEqual(outputs[0], outputs[1])
            edited = work / "first/Assets/Live2D/Haru/Haru.moc3"
            edited.write_bytes(b"edited")
            with self.assertRaisesRegex(ValueError, "Existing Live2D file differs"):
                live2d_demo.prepare_assets(sdk, work / "first", work / "first.dll")
            self.assertEqual(edited.read_bytes(), b"edited")
            live2d_demo.SDK_SHA256 = "0" * 64
            with self.assertRaisesRegex(ValueError, "pinned SDK"):
                live2d_demo.prepare(sdk, work / "invalid", work / "invalid.dll")
            self.assertFalse((work / "invalid").exists())
        finally:
            live2d_demo.SDK_SHA256 = original_hash


if __name__ == "__main__":
    unittest.main()
