"""Build actual desktop applications with the configured SDK and validate raw publish payloads."""
import argparse
import hashlib
import json
import os
from pathlib import Path
import platform
import re
import shutil
import subprocess
from process_steps import run
from sdk_policy import matches_sdk_policy
import live2d_demo


PROJECTS = {
    "Editor": "src/Editor/GalNet.Editor/GalNet.Editor.csproj",
    "CLI": "src/Editor/GalNet.Editor.Headless/GalNet.Editor.Headless.csproj",
    "CrossPlatform": "src/Samples/GalNet.Sample.CrossPlatform/GalNet.Sample.CrossPlatform.Desktop/GalNet.Sample.CrossPlatform.Desktop.csproj",
}
TARGETS = {
    "win-x64": ("galnet_miniaudio.dll", "SDL3.dll", "coreclr.dll", ".exe"),
    "linux-x64": ("libgalnet_miniaudio.so", "libSDL3.so.0", "libcoreclr.so", ""),
}


def sha256(path):
    with path.open("rb") as stream:
        return hashlib.file_digest(stream, "sha256").hexdigest()


def check_binary(path, target):
    with path.open("rb") as stream:
        header = stream.read(64)
        if target.startswith("win-"):
            if header[:2] != b"MZ":
                raise ValueError(f"Not a PE image: {path}")
            stream.seek(int.from_bytes(header[60:64], "little"))
            pe = stream.read(6)
            valid = pe == b"PE\0\0\x64\x86"
        elif target == "linux-x64":
            valid = header[:6] == b"\x7fELF\x02\x01" and header[18:20] == b"\x3e\0"
        else:
            cpu = 0x01000007 if target == "osx-x64" else 0x0100000c
            valid = header[:4] == b"\xcf\xfa\xed\xfe" and int.from_bytes(header[4:8], "little") == cpu
        if not valid:
            raise ValueError(f"Binary architecture does not match {target}: {path}")


def msbuild_value(value):
    return "".join(f"%{ord(char):02X}" if char in "%$@();?*'," else char for char in str(value))


def validate_sample_capabilities(root, role, dependencies):
    flavor = role.partition("-")[2]
    if flavor not in ("Player", "Developer", "Bound", "BoundDeveloper"):
        raise ValueError(f"Sample publish requires a valid player flavor: {role}")
    enabled = flavor in ("Developer", "BoundDeveloper")
    names = {name.split("/")[0] for name in dependencies}
    required = {"GalNet.Avalonia.Debugging", "GalNet.Debugging", "AvaloniaUI.DiagnosticsSupport"}
    present = required & names
    if enabled and present != required:
        raise ValueError(f"Developer publish is missing debug dependencies: {sorted(required - present)}")
    if not enabled and present:
        raise ValueError(f"Player publish contains debug dependencies: {sorted(present)}")
    required_files = {"GalNet.Avalonia.Debugging.dll", "GalNet.Debugging.dll",
                      "AvaloniaUI.DiagnosticsSupport.Avalonia.dll"}
    debug_files = [path for path in root.rglob("*.dll") if path.name in required_files]
    symbols = list(root.rglob("*.pdb"))
    if (not enabled and debug_files) or symbols:
        raise ValueError(f"Sample publish contains debug files or symbols: {debug_files + symbols}")
    assembly = Path(PROJECTS[role.split("-")[0]]).stem
    if enabled:
        missing = sorted(name for name in required_files if not (root / name).is_file())
        if missing:
            raise FileNotFoundError(f"Developer publish is missing debug assemblies: {missing}")
    return {"flavor": flavor, "gameDebugging": enabled, "launchArguments": flavor != "Bound",
            "symbolsIncluded": False}


def validate_publish(root, role, target, self_contained=True):
    kind = role.split("-")[0]
    assembly = Path(PROJECTS[kind]).stem
    entry = root / (assembly + TARGETS[target][3])
    for binary in ((entry, root / TARGETS[target][2]) if self_contained else (entry,)):
        if not binary.is_file():
            raise FileNotFoundError(f"Incomplete {role} publish: {binary}")
        check_binary(binary, target)
    if not self_contained and (root / TARGETS[target][2]).exists():
        raise ValueError("Framework-dependent publish unexpectedly contains CoreCLR.")
    for suffix in (".dll", ".deps.json", ".runtimeconfig.json"):
        if not (root / (assembly + suffix)).is_file():
            raise FileNotFoundError(f"Missing application payload: {assembly}{suffix}")
    dependencies = json.loads((root / (assembly + ".deps.json")).read_text())["libraries"]
    capabilities = validate_sample_capabilities(root, role, dependencies) if kind == "CrossPlatform" else {}
    if any(name.startswith("GalNet.Media.Miniaudio/") for name in dependencies):
        check_binary(root / TARGETS[target][0], target)
    if kind == "Editor":
        # The Editor needs its default Entry registrations for authoring. Game
        # applications keep managed assemblies as ordinary publish files.
        default_contracts = root / "DefaultContracts"
        for filename in ("GalNet.Core.dll", "GalNet.Contracts.Builtins.dll", "GalNet.Project.Contracts.dll"):
            if not (default_contracts / filename).is_file():
                raise FileNotFoundError(f"Editor is missing default Entry registrations: {filename}")
    if kind == "CrossPlatform":
        notices = root / "ThirdParty/SDL3"
        for filename in ("native-runtime.json", "SDL-LICENSE.txt", "SDL3-CS-LICENSE.txt"):
            if not (notices / filename).is_file():
                raise FileNotFoundError(f"Missing SDL notice: {filename}")
        native = root / TARGETS[target][1]
        check_binary(native, target)
        inventory = json.loads((notices / "native-runtime.json").read_text())
        if sha256(native) != inventory["assets"][target]["sha256"]:
            raise ValueError("SDL differs from the pinned native inventory.")
    return {"role": role, "root": str(root), "entry": entry.name, **capabilities,
            "files": [{"path": path.relative_to(root).as_posix(), "size": path.stat().st_size, "sha256": sha256(path)}
                      for path in sorted(root.rglob("*")) if path.is_file()]}


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--rid", "--target", dest="target", choices=TARGETS, required=True)
    parser.add_argument("--out", "--output", dest="output", type=Path, required=True)
    parser.add_argument("--repository", type=Path, default=Path(__file__).resolve().parents[2])
    parser.add_argument("--dotnet", default="dotnet")
    parser.add_argument("--native-audio", type=Path)
    parser.add_argument("--package-apphosts", action="store_true", help="Also generate apphosts targeting lib/ for release packaging.")
    parser.add_argument("--deployment", choices=["SelfContained", "FrameworkDependent"], default="SelfContained")
    parser.add_argument("--framework", action="store_true", help="Require an installed .NET runtime instead of bundling it.")
    parser.add_argument("--bind-game", action="store_true", help="Export GameTestCase and bind the player to its project identity.")
    parser.add_argument("--live2d-sdk", type=Path, help="Add the pinned Live2D SDK demo to a Windows GameTestCase build.")
    parser.add_argument("--live2d-demo", action="store_true", help="Download or reuse the pinned SDK and add the Windows Live2D demo.")
    parser.add_argument("--pak", type=Path, help="Bind and include an existing .galpak game package.")
    parser.add_argument("--version", default="0.0.0-dev.1")
    parser.add_argument("--flavors", nargs="+", choices=["Player", "Developer", "Bound", "BoundDeveloper"], default=None)
    parser.add_argument("--debug", "--game-debug", dest="game_debug", action="store_true", help="Enable game debugging.")
    parser.add_argument("--update-locks", action="store_true", help="Explicit maintainer action; CI always uses locked restores.")
    args = parser.parse_args()
    if args.pak and args.bind_game:
        parser.error("Use --pak or --bind-game, not both.")
    if args.live2d_demo and args.live2d_sdk:
        parser.error("Use --live2d-demo or --live2d-sdk, not both.")
    if args.live2d_demo and (args.target != "win-x64" or not args.bind_game):
        parser.error("--live2d-demo requires win-x64 and --bind-game.")
    if args.live2d_sdk:
        args.live2d_sdk = args.live2d_sdk.resolve()
        if args.target != "win-x64" or not args.bind_game or not args.live2d_sdk.is_file():
            parser.error("--live2d-sdk requires win-x64, --bind-game, and an existing SDK archive.")
    if args.pak:
        args.pak = args.pak.resolve()
        if args.pak.suffix.lower() != ".galpak" or not args.pak.is_file():
            parser.error("--pak must name an existing .galpak file.")
        args.package_apphosts = True
    binding = args.bind_game or args.pak is not None
    if args.framework:
        args.deployment = "FrameworkDependent"
    if args.game_debug and args.flavors is not None:
        parser.error("Use --game-debug or --flavors, not both.")
    if args.flavors is None:
        args.flavors = (["Player", "BoundDeveloper"] if binding else ["Developer"]) if args.game_debug else (["Player", "Bound"] if binding else ["Player"])
    if "Bound" in args.flavors and "BoundDeveloper" in args.flavors:
        parser.error("Build Bound and BoundDeveloper in separate invocations.")
    if any(f in args.flavors for f in ("Bound", "BoundDeveloper")) and (not binding or "Player" not in args.flavors):
        parser.error("Bound publishing requires --pak (or --bind-game for the demo) and the Player flavor.")
    if binding and not any(f in args.flavors for f in ("Bound", "BoundDeveloper")):
        parser.error("A game package requires a bound flavor.")
    if not re.fullmatch(r"\d+\.\d+\.\d+(?:-(?:dev|preview)\.\d+)?", args.version):
        parser.error("Use a release or numbered dev/preview version.")
    repo, output = args.repository.resolve(), args.output.resolve()
    if output == repo or output in repo.parents:
        parser.error("Output cannot contain the repository.")
    output.mkdir(parents=True, exist_ok=True)
    if any(output.iterdir()):
        parser.error("Use an empty output directory; existing files are preserved.")
    if args.live2d_demo:
        args.live2d_sdk = live2d_demo.download_sdk(repo / "output/live2d-sdk")
    logs = output / "logs"
    logs.mkdir()
    environment = dict(os.environ, DOTNET_CLI_TELEMETRY_OPTOUT="1", DOTNET_NOLOGO="1",
                       DOTNET_SKIP_FIRST_TIME_EXPERIENCE="1", AVALONIA_TELEMETRY_OPTOUT="1")
    report = {"passed": False, "target": args.target, "version": args.version,
              "deployment": args.deployment,
              "sourceCommit": subprocess.check_output(["git", "rev-parse", "HEAD"], cwd=repo, text=True).strip(),
              "rawPublishOnly": True, "runtimeTested": False, "physicalControllerTested": False,
              "privateVideoClosureTested": False, "steps": [], "applications": []}
    try:
        sdk_policy = json.loads((repo / "global.json").read_text())["sdk"]
        required = sdk_policy["version"]
        run([args.dotnet, "--version"], repo, environment, logs / "sdk.log", report["steps"])
        actual = [line.strip() for line in (logs / "sdk.log").read_text().splitlines() if re.fullmatch(r"\d+\.\d+\.\d+", line.strip())]
        if len(actual) != 1 or not matches_sdk_policy(actual[0], sdk_policy):
            raise ValueError(f"SDK must satisfy global.json ({required}, {sdk_policy.get('rollForward', 'patch')}); got {actual}")
        report["sdkVersion"] = actual[0]
        if args.native_audio:
            native = args.native_audio.resolve()
        else:
            host_os = {"Windows": "win", "Linux": "linux", "Darwin": "osx"}[platform.system()]
            host_arch = "arm64" if platform.machine().lower() in ("arm64", "aarch64") else "x64"
            if args.target != f"{host_os}-{host_arch}":
                raise ValueError("Cross-host publishing requires an explicit target --native-audio library.")
            build = output / "native/build"
            install = output / "native/install"
            run(["cmake", "-S", str(repo / "src/Infrastructure/GalNet.Media.Miniaudio/native"),
                 "-B", str(build), "-DCMAKE_BUILD_TYPE=Release"], repo, environment, logs / "native-configure.log", report["steps"])
            run(["cmake", "--build", str(build), "--config", "Release", "--parallel", "4"],
                repo, environment, logs / "native-build.log", report["steps"])
            run(["cmake", "--install", str(build), "--config", "Release", "--prefix", str(install)],
                repo, environment, logs / "native-install.log", report["steps"])
            native = install / TARGETS[args.target][0]
        check_binary(native, args.target)
        report["nativeAudio"] = {"path": str(native), "sha256": sha256(native)}
        roles = [("Editor", None), ("CLI", None)] + [
            ("CrossPlatform-" + flavor, flavor) for flavor in sorted(dict.fromkeys(args.flavors), key=lambda f: f in ("Bound", "BoundDeveloper"))]
        for role, flavor in roles:
            if flavor in ("Bound", "BoundDeveloper"):
                cli = [args.dotnet, str(output / "publish/CLI/GalNet.Editor.Headless.dll")]
                package = args.pak
                if package is None:
                    source = output / "game-source/GameTestCase"
                    source.mkdir(parents=True)
                    for name in ("Assets", "Buildin", "Graph", "I18n", "Presets", "settings.json"):
                        item = repo / "GameTestCase" / name
                        if item.is_dir():
                            shutil.copytree(item, source / name)
                        elif item.is_file():
                            shutil.copyfile(item, source / name)
                    if args.live2d_sdk:
                        live2d_demo.prepare_assets(args.live2d_sdk, source, output / "live2d/Live2DCubismCore.dll")
                    (source / "Contracts").mkdir()
                    for name in ("GalNet.Core.dll", "GalNet.Contracts.Builtins.dll", "GalNet.Project.Contracts.dll"):
                        shutil.copyfile(output / "publish/CrossPlatform-Player" / name, source / "Contracts" / name)
                    run([*cli, "export", str(source), "--output", str(output / "game-package")],
                        repo, environment, logs / "export-game.log", report["steps"])
                    exported = json.loads((logs / "export-game.log").read_text(encoding="utf-8-sig"))
                    package = Path(exported["data"]["packagePath"]).resolve()
                    if not package.is_relative_to(output / "game-package") or package.suffix != ".galpak":
                        raise ValueError("Game export escaped its output directory.")
                report["gamePackage"] = str(package)
                report["gameTestCaseBundled"] = args.bind_game
                run([*cli, "galpak", "install", str(package), "--output", str(output / "content")],
                    repo, environment, logs / "install-game.log", report["steps"])
                run([*cli, "game", "inspect", str(output / "content")],
                    repo, environment, logs / "inspect-game.log", report["steps"])
                inspection = json.loads((logs / "inspect-game.log").read_text(encoding="utf-8-sig"))
                if not inspection.get("success"):
                    raise ValueError("Game package inspection failed.")
                report["boundProjectId"] = inspection["data"]["projectId"]
                if not re.fullmatch(r"[A-Za-z0-9_-]+", report["boundProjectId"]):
                    raise ValueError("Invalid bound project identity.")
                report["content"] = inspection["data"]
            kind = role.split("-")[0]
            project = repo / PROJECTS[kind]
            properties = ["-p:Configuration=Release", "-p:PublishProfile=Desktop",
                          "-p:RuntimeIdentifier=" + args.target, "-p:GalNetDesktopPublishTarget=" + args.target,
                          "-p:GalNetMiniaudioNativePath=" + msbuild_value(native), "-p:GalNetBuildMiniaudio=false",
                          "-p:Version=" + args.version, "-p:ContinuousIntegrationBuild=true",
                          "-p:SelfContained=" + str(args.deployment == "SelfContained").lower(),
                          "-p:CopyOutputSymbolsToPublishDirectory=false",
                          "-p:UseSharedCompilation=false",
                          "-p:NuGetAudit=false", "-m:1", "-nr:false"]
            if flavor:
                properties += ["-p:GalNetPlayerMode=" + flavor]
                if flavor in ("Bound", "BoundDeveloper"):
                    properties += ["-p:GalNetBoundProjectId=" + report["boundProjectId"],
                                   "-p:GalNetGamePackage=" + msbuild_value(report["gamePackage"])]
                    if args.live2d_sdk:
                        properties += ["-p:EnableLive2D=true", "-p:Live2DCorePath=" + msbuild_value(output / "live2d/Live2DCubismCore.dll")]
            if args.package_apphosts:
                (output / "apphosts").mkdir(exist_ok=True)
                properties += ["-p:PackageAppHostDestinationPath=" + msbuild_value(
                    output / "apphosts" / (role + TARGETS[args.target][3]))]
            restore = [args.dotnet, "restore", str(project), *properties]
            restore += ["--force-evaluate", "-p:RestoreLockedMode=false"] if args.update_locks else ["--locked-mode"]
            run(restore, repo, environment, logs / (role + "-restore.log"), report["steps"])
            destination = output / "publish" / role
            run([args.dotnet, "publish", str(project), "-c", "Release", "--no-restore", "-o", str(destination), *properties],
                repo, environment, logs / (role + "-publish.log"), report["steps"])
            if flavor in ("Bound", "BoundDeveloper") and args.live2d_sdk:
                shutil.copytree(output / "live2d/notices", destination / "ThirdParty/Live2D")
            application = validate_publish(destination, role, args.target, args.deployment == "SelfContained")
            if flavor in ("Bound", "BoundDeveloper") and args.live2d_sdk:
                for name in ("GalNet.Live2D.CSharp.dll", "live2d/Live2DCubismCore.dll"):
                    if not (destination / name).is_file():
                        raise FileNotFoundError("Missing Live2D demo dependency: " + name)
                check_binary(destination / "live2d/Live2DCubismCore.dll", args.target)
                application["live2dDemo"] = True
            application["boundProjectId"] = report.get("boundProjectId") if flavor in ("Bound", "BoundDeveloper") else None
            report["applications"].append(application)
        report["passed"] = True
    except Exception as error:
        report["error"] = str(error)
        raise
    finally:
        (output / "application-publish.json").write_text(json.dumps(report, indent=2) + "\n", encoding="utf-8")
    print("Validated raw application publishes: " + str(output), flush=True)


if __name__ == "__main__":
    main()
