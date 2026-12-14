"""Exercise local lock updates and CI locked restores with disposable projects."""
import json
import os
from pathlib import Path
import shutil
import subprocess
import sys
import unittest
import uuid

ROOT = Path(__file__).resolve().parents[2]
OUTPUT = ROOT / "output" / "restore-policy-tests"


def dotnet(*arguments):
    return subprocess.run(["dotnet", *map(str, arguments)], cwd=ROOT, text=True, encoding="utf-8", errors="replace",
                          stdout=subprocess.PIPE, stderr=subprocess.STDOUT, check=False)


class RestorePolicyTests(unittest.TestCase):
    def setUp(self):
        OUTPUT.mkdir(parents=True, exist_ok=True)
        self.root = OUTPUT / uuid.uuid4().hex
        self.root.mkdir()

    def tearDown(self):
        # Only remove this test's newly created directory under the designated output root.
        assert self.root.resolve().parent == OUTPUT.resolve()
        shutil.rmtree(self.root)

    def test_local_restore_updates_lock_and_ci_rejects_changes(self):
        project = self.root / "App.csproj"
        dependency = self.root / "Dep" / "Dep.csproj"
        dependency.parent.mkdir()
        dependency.write_text('<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><TargetFramework>net10.0</TargetFramework></PropertyGroup></Project>', encoding="utf-8")
        project.write_text('<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><TargetFramework>net10.0</TargetFramework></PropertyGroup></Project>', encoding="utf-8")
        options = ("-p:NuGetAudit=false", "--verbosity", "quiet")
        initial = dotnet("restore", project, "-p:CI=false", *options)
        self.assertEqual(initial.returncode, 0, initial.stdout)
        lock = self.root / "packages.lock.json"
        original = lock.read_bytes()
        project.write_text('<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><TargetFramework>net10.0</TargetFramework></PropertyGroup><ItemGroup><ProjectReference Include="Dep/Dep.csproj" /></ItemGroup></Project>', encoding="utf-8")
        locked_addition = dotnet("restore", project, "-p:CI=true", *options)
        self.assertNotEqual(locked_addition.returncode, 0, locked_addition.stdout)
        self.assertIn("NU1004", locked_addition.stdout)
        self.assertEqual(lock.read_bytes(), original)
        updated = dotnet("restore", project, "-p:CI=false", *options)
        self.assertEqual(updated.returncode, 0, updated.stdout)
        self.assertNotEqual(lock.read_bytes(), original)
        verified = dotnet("restore", project, "-p:CI=true", *options)
        self.assertEqual(verified.returncode, 0, verified.stdout)
        updated_lock = lock.read_bytes()
        project.write_text('<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><TargetFramework>net10.0</TargetFramework></PropertyGroup></Project>', encoding="utf-8")
        local_update = dotnet("restore", project, "--force-evaluate", "-p:CI=false", *options)
        self.assertEqual(local_update.returncode, 0, local_update.stdout)
        self.assertNotEqual(lock.read_bytes(), updated_lock)
        verified = dotnet("restore", project, "-p:CI=true", *options)
        self.assertEqual(verified.returncode, 0, verified.stdout)

    def test_first_restore_creates_a_missing_lock(self):
        project = self.root / "Fresh.csproj"
        project.write_text('<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><TargetFramework>net10.0</TargetFramework></PropertyGroup></Project>', encoding="utf-8")
        result = dotnet("restore", project, "-p:NuGetAudit=false", "--verbosity", "quiet")
        self.assertEqual(result.returncode, 0, result.stdout)
        self.assertTrue((self.root / "packages.lock.json").is_file())

    def test_desktop_host_paths_and_explicit_unlock(self):
        project = ROOT / "src/Shared/GalNet.Core/GalNet.Core.csproj"
        args = ("msbuild", project, "-p:PublishProfile=Desktop", "-p:GalNetDesktopPublishTarget=linux-x64",
                "-getProperty:RestoreLockedMode,GalNetBuildHost,BaseIntermediateOutputPath,BaseOutputPath,NuGetLockFilePath", "-nologo")
        result = dotnet(*args, "-p:CI=false")
        self.assertEqual(result.returncode, 0, result.stdout)
        properties = json.loads(result.stdout)["Properties"]
        host = "windows" if os.name == "nt" else "macos" if sys.platform == "darwin" else "linux" if sys.platform.startswith("linux") else "other"
        self.assertNotEqual(properties["RestoreLockedMode"], "true")
        self.assertEqual(properties["GalNetBuildHost"], host)
        self.assertEqual(properties["BaseIntermediateOutputPath"], f"obj/publish/Desktop/linux-x64/{host}/")
        self.assertEqual(properties["BaseOutputPath"], f"bin/publish/Desktop/linux-x64/{host}/")
        self.assertTrue(properties["NuGetLockFilePath"].endswith("packages.lock.Desktop.linux-x64.json"))
        unlocked = dotnet(*args, "-p:CI=true", "-p:RestoreLockedMode=false")
        self.assertEqual(unlocked.returncode, 0, unlocked.stdout)
        self.assertEqual(json.loads(unlocked.stdout)["Properties"]["RestoreLockedMode"], "false")
        ci = dotnet(*args, "-p:CI=true", "-p:RestoreForceEvaluate=true")
        self.assertEqual(ci.returncode, 0, ci.stdout)
        self.assertEqual(json.loads(ci.stdout)["Properties"]["RestoreLockedMode"], "true")

    def test_desktop_vlc_dependency_for_portable_and_rid_graphs(self):
        projects = (
            ROOT / "src/Samples/GalNet.Sample.CrossPlatform/GalNet.Sample.CrossPlatform.Desktop/GalNet.Sample.CrossPlatform.Desktop.csproj",
            ROOT / "Templates/GameApp/src/GameApp/GalNet.GameApp/GalNet.GameApp.Desktop/GalNet.GameApp.Desktop.csproj",
        )
        for project in projects:
            for rid, expected in (("", True), ("win-x64", True), ("linux-x64", False), ("osx-arm64", False)):
                with self.subTest(project=project.name, rid=rid):
                    result = dotnet("msbuild", project, f"-p:RuntimeIdentifier={rid}", "-getItem:PackageReference", "-nologo")
                    self.assertEqual(result.returncode, 0, result.stdout)
                    references = json.loads(result.stdout)["Items"]["PackageReference"]
                    self.assertEqual(any(item["Identity"] == "VideoLAN.LibVLC.Windows" for item in references), expected)


if __name__ == "__main__":
    unittest.main()
