"""Package validated desktop/Android publishes and seal the complete release matrix."""
import argparse
import hashlib
import importlib.util
import json
import os
from pathlib import Path
import shutil
import sys
import tarfile
import zipfile

REPO = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(REPO / "scripts/ci"))
spec = importlib.util.spec_from_file_location("publisher", REPO / "scripts/ci/publish-applications.py")
publisher = importlib.util.module_from_spec(spec)
spec.loader.exec_module(publisher)


def read(path):
    return json.loads(path.read_text(encoding="utf-8-sig"))


def write(path, value):
    path.parent.mkdir(parents=True, exist_ok=True)
    path.write_text(json.dumps(value, indent=2) + "\n", encoding="utf-8")


def digest(path):
    with path.open("rb") as stream:
        return hashlib.file_digest(stream, "sha256").hexdigest()


def inventory(root):
    return [{"path": path.relative_to(root).as_posix(), "size": path.stat().st_size, "sha256": digest(path)}
            for path in sorted(root.rglob("*")) if path.is_file()]


def verify_files(root, files):
    seen = set()
    for item in files:
        relative = Path(item["path"])
        path = (root / relative).resolve()
        if "\\" in item["path"] or relative.is_absolute() or not path.is_relative_to(root.resolve()) or path == root.resolve():
            raise ValueError("Invalid release payload path.")
        if item["path"] in seen or path.is_symlink() or path.stat().st_size != item["size"] or digest(path) != item["sha256"]:
            raise ValueError("Release payload changed: " + item["path"])
        seen.add(item["path"])


def copy_tree(source, target):
    for path in sorted(source.rglob("*")):
        if path.is_symlink():
            raise ValueError("Release payload cannot contain symlinks.")
        if path.is_dir() or path.suffix == ".pdb":
            continue
        relative = path.relative_to(source)
        if len(relative.parts) == 1 and path.name.lower().startswith("readme"):
            continue
        if "libvlc" in relative.parts and any(part in ("win-x86", "win-arm64") for part in relative.parts):
            continue
        destination = target / relative
        destination.parent.mkdir(parents=True, exist_ok=True)
        if destination.exists() and digest(destination) != digest(path):
            raise ValueError("Application dependency collision: " + str(relative))
        shutil.copyfile(path, destination)
        destination.chmod(0o644)


def archive(root, output, linux):
    files = inventory(root)
    if linux:
        with tarfile.open(output, "w:gz", compresslevel=3) as tar:
            tar.add(root, arcname=root.name)
        with tarfile.open(output) as tar:
            members = {item.name: item for item in tar.getmembers()}
            for item in files:
                member = members[root.name + "/" + item["path"]]
                with tar.extractfile(member) as stream:
                    if hashlib.file_digest(stream, "sha256").hexdigest() != item["sha256"]:
                        raise ValueError("Archive verification failed.")
                if item["path"].startswith("GalNet.") and not member.mode & 0o111:
                    raise ValueError("Launcher lost executable permissions.")
    else:
        with zipfile.ZipFile(output, "w", zipfile.ZIP_DEFLATED, compresslevel=3) as zipped:
            for path in sorted(root.rglob("*")):
                zipped.write(path, path.relative_to(root).as_posix())
        with zipfile.ZipFile(output) as zipped:
            for item in files:
                with zipped.open(item["path"]) as stream:
                    if hashlib.file_digest(stream, "sha256").hexdigest() != item["sha256"]:
                        raise ValueError("Archive verification failed.")


def asset_name(product, version, rid, deployment):
    suffix = "" if deployment == "SelfContained" else "-framework-dependent"
    extension = ".tar.gz" if rid == "linux-x64" else ".zip"
    return f"GalNet-{product}-{version}-{rid}{suffix}{extension}"


def expected_assets(version):
    return {asset_name(product, version, rid, deployment)
            for rid in ("win-x64", "linux-x64")
            for deployment in ("SelfContained",)
            for product in ("Editor", "CrossPlatform-Sample-GameTestCase")} | {
                f"GalNet-CrossPlatform-Sample-GameTestCase-{version}-android-arm64.apk",
                f"GalNet-CrossPlatform-Sample-GameTestCase-{version}-win-x64-live2d.zip"}


def desktop(raw, output, media=None, demo_only=False, game_only=False):
    report = read(raw / "application-publish.json")
    if not report["passed"] or not report.get("boundProjectId"):
        raise ValueError("A successful, game-bound application publish is required.")
    if output.exists():
        raise FileExistsError("Use a fresh package output.")
    rid, version, deployment = report["target"], report["version"], report["deployment"]
    linux = rid == "linux-x64"
    if linux and (media is None or not (media / "media-manifest.json").is_file()):
        raise ValueError("Prepare the private Linux media closure first.")
    for application in report["applications"]:
        role = application["role"]
        root = raw / "publish" / role
        verify_files(root, application["files"])
        publisher.validate_publish(root, role, rid, deployment == "SelfContained")
    assets = output / "assets"
    assets.mkdir(parents=True)
    if demo_only and game_only:
        raise ValueError("Choose either demo-only or game-only.")
    bound_role = "CrossPlatform-BoundDeveloper" if game_only and any(
        application["role"] == "CrossPlatform-BoundDeveloper" for application in report["applications"]) else "CrossPlatform-Bound"
    game_product = "CrossPlatform-Sample-GameTestCase" if report.get("gameTestCaseBundled", True) else "Game"
    products = [] if game_only else [("Editor", "Editor")]
    products.append((bound_role, game_product))
    if not demo_only and not game_only:
        products += [("CrossPlatform-Player", "CrossPlatform-Sample-Player"),
                     ("CrossPlatform-Developer", "CrossPlatform-Sample-Developer")]
    for role, product in products:
        name = asset_name(product, version, rid, deployment)
        root = output / "staging" / name.removesuffix(".tar.gz").removesuffix(".zip")
        library = root / "lib"
        copy_tree(raw / "publish" / role, library)
        roles = (role, "CLI") if role == "Editor" else (role,)
        if role == "Editor":
            copy_tree(raw / "publish/CLI", library)
            if (library / "Skills").exists():
                shutil.move(str(library / "Skills"), root / "Skills")
            for filename in ("compose.sh", "compose.ps1", "build-compose.sh", "build-compose.ps1", "bind-game.ps1"):
                copy_tree_file = root / "Tools" / filename
                copy_tree_file.parent.mkdir(parents=True, exist_ok=True)
                shutil.copyfile(REPO / "scripts/distribution" / filename, copy_tree_file)
                copy_tree_file.chmod(0o755 if filename.endswith(".sh") else 0o644)
        for current in roles:
            assembly = Path(publisher.PROJECTS[current.split("-")[0]]).stem
            executable = assembly + ("" if linux else ".exe")
            publisher.check_binary(library / executable, rid)
            if linux:
                (library / executable).chmod(0o755)
                (root / executable).write_text(
                    '#!/bin/sh\nset -eu\napp_root=$(CDPATH= cd -- "$(dirname -- "$0")" && pwd)\n'
                    'export LD_LIBRARY_PATH="$app_root/lib/native:$app_root/lib/native/vlc-bundle:$app_root/lib/native/vlc-bundle/vlc:$app_root/lib${LD_LIBRARY_PATH:+:$LD_LIBRARY_PATH}"\n'
                    'export VLC_PLUGIN_PATH="$app_root/lib/native/vlc-bundle/vlc/plugins"\n'
                    'if [ -e /dev/dxg ] && [ -z "${GALLIUM_DRIVER:-}" ]; then export GALLIUM_DRIVER=d3d12; fi\n'
                    f'exec "$app_root/lib/{executable}" "$@"\n', encoding="utf-8", newline="\n")
                (root / executable).chmod(0o755)
            else:
                host = raw / "apphosts" / (current + ".exe")
                publisher.check_binary(host, rid)
                if ("lib/" + assembly + ".dll").encode() not in host.read_bytes():
                    raise ValueError("Packaged apphost does not target lib/.")
                shutil.copyfile(host, root / executable)
        if linux:
            bundle = library / "native/vlc-bundle"
            if bundle.exists():
                raise ValueError("Published application uses the reserved VLC bundle path.")
            copy_tree(media / "native", bundle)
            write(root / "docs/vlc-bundle.json", {"schemaVersion": 1})
            copy_tree(media / "licenses", root / "docs/licenses")
            shutil.copyfile(media / "media-manifest.json", root / "docs/native-media.json")
            linux_spec = importlib.util.spec_from_file_location("linux_package", REPO / "scripts/release/package-linux.py")
            linux_package = importlib.util.module_from_spec(linux_spec)
            linux_spec.loader.exec_module(linux_package)
            linux_package.verify_native(root)
        (root / "docs").mkdir(exist_ok=True)
        shutil.copyfile(REPO / "LICENSE", root / "docs/LICENSE")
        if role in ("CrossPlatform-Bound", "CrossPlatform-BoundDeveloper") and any(
                app["role"] == role and app.get("live2dDemo") for app in report["applications"]):
            copy_tree(library / "ThirdParty/Live2D", root / "docs/Live2D")
        if role in ("CrossPlatform-Bound", "CrossPlatform-BoundDeveloper"):
            copy_tree(raw / "content", root / "pak")
        for directory in ("I18n", "ResourcePatches", "StoryPatches"):
            (root / "pak" / directory).mkdir(parents=True, exist_ok=True)
        entry = Path(publisher.PROJECTS[role.split("-")[0]]).stem + ("" if linux else ".exe")
        write(root / "docs/application-layout.json", {"schemaVersion": 1, "runtimeIdentifier": rid,
              "entryPoint": entry, "managedDirectory": "lib", "contentDirectory": "pak",
              "contractsDirectory": "lib/DefaultContracts" if role == "Editor" else "lib"})
        (root / "docs/README.txt").write_text(
            f"GalNet {product} {version} ({rid}, {deployment})\nRun ../{entry}; keep the entire directory together.\n"
            + ("Requires the x64 .NET 10 Runtime (latest servicing patch), not the SDK.\n" if deployment == "FrameworkDependent"
               else "Includes .NET; no SDK/runtime installation required.\n")
            + ("Ubuntu 24.04 x64 baseline. Host glibc, ICU, display/graphics drivers, fonts and audio service are required.\n"
               "Private VLC dependencies, source provenance and copyright notices are in lib/native and docs/.\n" if linux else "")
            + ("Game content is included; debug and launch arguments are disabled; the player is bound to its project identity.\n"
               if role == "CrossPlatform-Bound" else "")
            + ("The game includes Live2D sample data. See Live2D/NOTICE.txt for copyright and license notices.\n"
               if (root / "docs/Live2D/NOTICE.txt").is_file() else "")
            + ("Game content and debugging are included; the player is bound to its project identity.\n"
               if role == "CrossPlatform-BoundDeveloper" else "")
            + ("No game included. Launch with <content-directory> [--profile <directory>]; debug tools are enabled.\n"
               if role == "CrossPlatform-Developer" else "")
            + ("No game included. Launch with <content-directory> [--profile <directory>]; debug tools are disabled.\n"
               if role == "CrossPlatform-Player" else ""), encoding="utf-8")
        write(root / "docs/release-manifest.json", {"schemaVersion": 1, "version": version,
              "sourceCommit": report["sourceCommit"], "runtime": rid, "package": product,
              "selfContained": deployment == "SelfContained", "readyToRun": False,
              "boundProjectId": report["boundProjectId"] if role in ("CrossPlatform-Bound", "CrossPlatform-BoundDeveloper") else None,
              "sampleFlavor": role.partition("-")[2] or None, "files": inventory(root)})
        archive(root, assets / name, linux)
    write(output / "bundle.json", {"passed": True, "version": version, "sourceCommit": report["sourceCommit"],
          "target": rid, "deployment": deployment,
          "live2dDemo": any(app["role"] == bound_role and app.get("live2dDemo") for app in report["applications"]),
          "files": inventory(assets)})


def android(raw, output, version, commit):
    report = read(raw / "android-publish.json")
    verification = read(raw / "android-package-verification.json")
    if not report.get("passed") or not report.get("monoAot") or report.get("gameDebugging") or not report.get("boundProjectId") or not report.get("gameTestCaseBundled"):
        raise ValueError("A successful bound, non-debug GameTestCase Mono AOT Android publish is required.")
    # verify-android-package.py raises on failure; preserve its full evidence with the bundle.
    if verification.get("apkSha256") != digest(Path(report["apk"])) or verification.get("contentSha256") != digest(Path(report["content"])):
        raise ValueError("Missing Android package evidence.")
    assets = output / "assets"
    assets.mkdir(parents=True)
    shutil.copyfile(Path(report["apk"]), assets / f"GalNet-CrossPlatform-Sample-GameTestCase-{version}-android-arm64.apk")
    write(output / "bundle.json", {"passed": True, "version": version, "sourceCommit": commit,
          "target": "android-arm64", "deployment": "MonoAOT", "files": inventory(assets)})


def aot_demo(bundle, package, report, version, commit, rid):
    evidence = read(report)
    if (not evidence.get("passed") or evidence.get("version") != version or evidence.get("sourceCommit") != commit
            or evidence.get("target") != rid or evidence.get("compilation") != "AOT"
            or evidence.get("videoProfile") != "basic" or evidence.get("projectId") != "GameTestCase"
            or evidence.get("sha256") != digest(package)):
        raise ValueError("Game demo evidence does not match the release candidate.")
    if rid == "android-arm64":
        with zipfile.ZipFile(package) as apk:
            names = apk.namelist()
            if len(names) != len(set(names)) or "assets/game.galpak" not in names:
                raise ValueError("Android APK does not contain a unique game package.")
            if any(name.startswith("lib/arm64-v8a/libaot-") or name.endswith("/libmonosgen-2.0.so") for name in names):
                raise ValueError("Android APK is not Native AOT.")
            with apk.open("lib/arm64-v8a/libvlc.so") as library:
                if hashlib.file_digest(library, "sha256").hexdigest() != "77b9ede15d34285a99222f0ce77f0d8f098df45da0ef49a8f0289673ba7fd8ba":
                    raise ValueError("Android APK does not contain the basic VLC payload.")
        assets = bundle / "assets"
        assets.mkdir(parents=True, exist_ok=False)
        shutil.copyfile(package, assets / f"GalNet-CrossPlatform-Sample-GameTestCase-{version}-android-arm64.apk")
        write(bundle / "bundle.json", {"passed": True, "version": version, "sourceCommit": commit,
              "target": rid, "deployment": "AOT", "files": inventory(assets)})
        return
    bundle_report = read(bundle / "bundle.json")
    if (not bundle_report.get("passed") or bundle_report.get("version") != version
            or bundle_report.get("sourceCommit") != commit or bundle_report.get("target") != rid):
        raise ValueError("Desktop bundle does not match the release candidate.")
    verify_files(bundle / "assets", bundle_report["files"])
    if rid == "win-x64":
        with zipfile.ZipFile(package) as archive:
            manifest = json.loads(archive.read("docs/release-manifest.json"))
    else:
        with tarfile.open(package) as archive:
            matches = [m for m in archive.getmembers() if m.name.endswith("/docs/release-manifest.json")]
            if len(matches) != 1:
                raise ValueError("Linux game archive has no unique release manifest.")
            manifest = json.load(archive.extractfile(matches[0]))
    if (not manifest.get("nativeAot") or manifest.get("runtime") != rid or manifest.get("version") != version
            or manifest.get("content", {}).get("projectId") != "GameTestCase"):
        raise ValueError("Desktop archive is not the expected Native AOT game demo.")
    destination = bundle / "assets" / asset_name("CrossPlatform-Sample-GameTestCase", version, rid, "SelfContained")
    if not destination.is_file():
        raise ValueError("Desktop bundle is missing its game asset.")
    if bundle_report.get("live2dDemo"):
        if rid != "win-x64":
            raise ValueError("The Live2D demo is only supported on Windows x64.")
        live2d = bundle / "assets" / f"GalNet-CrossPlatform-Sample-GameTestCase-{version}-win-x64-live2d.zip"
        if live2d.exists():
            raise FileExistsError("The Live2D demo asset already exists.")
        destination.rename(live2d)
    shutil.copyfile(package, destination)
    bundle_report["files"] = inventory(bundle / "assets")
    write(bundle / "bundle.json", bundle_report)


def seal(root, inputs, version, commit, tag):
    index = read(root / "release-index.json")
    if index["version"] != version or index["sourceCommit"] != commit or index["tag"] != tag or not index["packageValidation"]["passed"]:
        raise ValueError("NuGet source/version/validation does not match the candidate.")
    verify_files(root, index["files"])
    assets = root / "assets"
    assets.mkdir(exist_ok=True)
    bundles = [read(path) for path in sorted(inputs.glob("*/bundle.json"))]
    keys = {(bundle["target"], bundle["deployment"]) for bundle in bundles}
    expected = {(rid, deployment) for rid in ("win-x64", "linux-x64")
                for deployment in ("SelfContained",)} | {("android-arm64", "AOT")}
    if len(bundles) != 3 or keys != expected:
        raise ValueError("Incomplete platform/deployment matrix.")
    for path in sorted(inputs.glob("*/bundle.json")):
        bundle = read(path)
        if not bundle["passed"] or bundle["version"] != version or bundle["sourceCommit"] != commit:
            raise ValueError("Platform source/version/validation does not match the candidate.")
        verify_files(path.parent / "assets", bundle["files"])
        for item in bundle["files"]:
            if Path(item["path"]).name != item["path"] or (assets / item["path"]).exists():
                raise ValueError("Invalid or duplicate platform asset.")
            shutil.copyfile(path.parent / "assets" / item["path"], assets / item["path"])
    if {path.name for path in assets.iterdir()} != expected_assets(version):
        raise ValueError("Unexpected cross-platform release asset set.")
    index.update(schemaVersion=2, runtime="cross-platform", platforms=sorted(keys), files=inventory(root),
                 sampleModes=["AOT", "SelfContained-Live2D"], sampleFlavor="Player")
    index["files"] = [item for item in index["files"] if item["path"] not in ("release-index.json", "SHA256SUMS")]
    write(root / "release-index.json", index)
    (root / "SHA256SUMS").write_text("".join(f"{item['sha256']}  {item['path']}\n" for item in index["files"]), encoding="ascii")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    commands = parser.add_subparsers(dest="command", required=True)
    desktop_parser = commands.add_parser("desktop")
    desktop_parser.add_argument("--raw", type=Path, required=True)
    desktop_parser.add_argument("--out", "--output", dest="output", type=Path, required=True)
    desktop_parser.add_argument("--media", type=Path)
    desktop_parser.add_argument("--demo-only", action="store_true", help="Package only Editor and the bound sample for CI.")
    desktop_parser.add_argument("--game-only", action="store_true", help="Package only the bound game.")
    android_parser = commands.add_parser("android")
    android_parser.add_argument("--raw", type=Path, required=True)
    android_parser.add_argument("--output", type=Path, required=True)
    android_parser.add_argument("--version", required=True)
    android_parser.add_argument("--commit", required=True)
    demo_parser = commands.add_parser("aot_demo")
    demo_parser.add_argument("--bundle", type=Path, required=True)
    demo_parser.add_argument("--package", type=Path, required=True)
    demo_parser.add_argument("--report", type=Path, required=True)
    demo_parser.add_argument("--version", required=True)
    demo_parser.add_argument("--commit", required=True)
    demo_parser.add_argument("--rid", choices=("win-x64", "linux-x64", "android-arm64"), required=True)
    seal_parser = commands.add_parser("seal")
    seal_parser.add_argument("--root", type=Path, required=True)
    seal_parser.add_argument("--inputs", type=Path, required=True)
    seal_parser.add_argument("--version", required=True)
    seal_parser.add_argument("--commit", required=True)
    seal_parser.add_argument("--tag", default="")
    arguments = vars(parser.parse_args())
    command = arguments.pop("command")
    globals()[command](**arguments)
