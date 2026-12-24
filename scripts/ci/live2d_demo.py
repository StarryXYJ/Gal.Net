"""Download the pinned Cubism SDK and prepare the optional Windows demo."""
import hashlib
import json
import os
from pathlib import Path, PurePosixPath
import shutil
import urllib.request
import uuid
import zipfile


SDK_SHA256 = "073f623fc3fb06c192e68bb5287fdb9dab1952164c2a956dec6d4b45fd342ffb"
SDK_NAME = "CubismSdkForNative-5-r.1.zip"
SDK_URL = "https://cubism.live2d.com/sdk-native/bin/" + SDK_NAME
SDK_ROOT = "CubismSdkForNative-5-r.1/"
MODEL_ROOT = SDK_ROOT + "Samples/Resources/Haru/"
CORE = SDK_ROOT + "Core/dll/windows/x86_64/Live2DCubismCore.dll"
MODEL_ID = "a1000000000000000000000000000d01"
NAMESPACE = uuid.UUID("cc9a3fa9-d352-4b90-8f59-3e7b1efad492")


def verify_sdk(sdk):
    with sdk.open("rb") as stream:
        if hashlib.file_digest(stream, "sha256").hexdigest() != SDK_SHA256:
            raise ValueError("Live2D SDK archive does not match the pinned SDK: " + str(sdk))


def download_sdk(directory):
    directory.mkdir(parents=True, exist_ok=True)
    sdk = directory / SDK_NAME
    if sdk.exists():
        verify_sdk(sdk)
        return sdk
    temporary = directory / (SDK_NAME + "." + uuid.uuid4().hex + ".part")
    try:
        request = urllib.request.Request(SDK_URL, headers={"User-Agent": "Mozilla/5.0"})
        with urllib.request.urlopen(request, timeout=120) as source, temporary.open("xb") as target:
            shutil.copyfileobj(source, target)
        verify_sdk(temporary)
        try:
            os.link(temporary, sdk)
        except FileExistsError:
            verify_sdk(sdk)
    finally:
        temporary.unlink(missing_ok=True)
    return sdk


def write_json(path, data):
    path.write_text(json.dumps(data, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")


def write_generated(path, contents):
    if path.exists():
        if path.read_bytes() != contents:
            raise ValueError("Existing Live2D file differs; preserve it and resolve the conflict: " + str(path))
    else:
        path.write_bytes(contents)


def prepare_assets(sdk, game, core):
    verify_sdk(sdk)
    with zipfile.ZipFile(sdk) as archive:
        model = json.loads(archive.read(MODEL_ROOT + "Haru.model3.json"))
        refs = model["FileReferences"]
        paths = [refs[key] for key in ("Moc", "Physics", "Pose", "DisplayInfo", "UserData") if key in refs]
        paths += refs["Textures"]
        paths += [item["File"] for item in refs.get("Expressions", [])]
        for group in refs.get("Motions", {}).values():
            for item in group:
                item.pop("Sound", None)
                paths.append(item["File"])
        assets = game / "Assets" / "Live2D" / "Haru"
        assets.mkdir(parents=True, exist_ok=True)
        for name in ["Haru.model3.json", *paths]:
            relative = PurePosixPath(name)
            if relative.is_absolute() or ".." in relative.parts or "\\" in name:
                raise ValueError("Invalid Live2D model reference: " + name)
            target = assets.joinpath(*relative.parts)
            target.parent.mkdir(parents=True, exist_ok=True)
            if name == "Haru.model3.json":
                contents = (json.dumps(model, ensure_ascii=False, indent=2) + "\n").encode("utf-8")
            else:
                contents = archive.read(MODEL_ROOT + name)
            write_generated(target, contents)
            asset_type = "live2d" if name == "Haru.model3.json" else "sprite" if name.endswith(".png") else "live2d-data"
            asset_id = MODEL_ID if asset_type == "live2d" else uuid.uuid5(NAMESPACE, name).hex
            metadata = {"id": asset_id, "type": asset_type, "path": "Live2D/Haru/" + name}
            write_generated(Path(str(target) + ".meta"), (json.dumps(metadata, ensure_ascii=False, indent=2) + "\n").encode("utf-8"))
        core.parent.mkdir(parents=True, exist_ok=True)
        write_generated(core, archive.read(CORE))
        notices = core.parent / "notices"
        notices.mkdir(exist_ok=True)
        (notices / "SDK-LICENSE.md").write_bytes(archive.read(SDK_ROOT + "LICENSE.md"))
        (notices / "CORE-LICENSE.md").write_bytes(archive.read(SDK_ROOT + "Core/LICENSE.md"))
        (notices / "NOTICE.txt").write_text(
            "The demo includes the Haru sample model and Live2D Cubism Core.\n"
            "This content uses sample data owned and copyrighted by Live2D Inc. "
            "The sample data are utilized in accordance with terms and conditions set by Live2D Inc. "
            "This content itself is created at the author’s sole discretion.\n\n"
            "本作品的角色在运用株式会社Live2D的著作物素材样本时依据了株式会社Live2D规定的协议。"
            "本作品完全根据制作者的自我裁量制作而成。\n\n"
            "Sample terms: https://www.live2d.com/en/learn/sample/model-terms/\n"
            "Model license: https://www.live2d.com/eula/live2d-free-material-license-agreement_en.html\n"
            "SDK licenses: https://www.live2d.com/en/sdk/download/native/\n",
            encoding="utf-8")


def prepare(sdk, game, core):
    prepare_assets(sdk, game, core)
    graph = game / "Graph/groups/intro.rawgalgroup"
    document = json.loads(graph.read_text(encoding="utf-8-sig"))
    def entry(name, kind, **parameters):
        return {"id": "ci-live2d-" + name, "type": kind, "condition": "", "parameters": parameters}
    handle = "ci-live2d-haru"
    entries = [
        entry("show", "live2d.show", handleId=handle, assetId=MODEL_ID, transform={"x": 650, "y": 160}, z=20, opacity=1),
        entry("intro", "dialogue.text", content="ci.live2d.intro", speaker="guide"),
        entry("expression", "live2d.expression", handleId=handle, expression="F04"),
        entry("motion", "live2d.motion", handleId=handle, group="TapBody", index=0),
        entry("motion-text", "dialogue.text", content="ci.live2d.motion", speaker="guide"),
        entry("fade", "animation.animate", playbackHandleId="ci-live2d-fade", handleId=handle, property="opacity", **{"from": 1, "to": 0, "duration": 1, "blocking": "true"}),
        entry("hide", "layer.hide", handleId=handle),
    ]
    index = next(i for i, item in enumerate(document["entries"]) if item["id"] == "welcome") + 1
    document["entries"][index:index] = entries
    write_json(graph, document)
    for culture, lines in {
        "en-US": {"ci.live2d.intro": "This demo also supports Live2D characters.", "ci.live2d.motion": "Expressions and motions can be combined with layer animations."},
        "zh-CN": {"ci.live2d.intro": "测试游戏也支持显示 Live2D 角色。", "ci.live2d.motion": "表情和动作可以与图层动画一起使用。"},
    }.items():
        path = game / "I18n" / culture / "groups/intro.json"
        translations = json.loads(path.read_text(encoding="utf-8-sig"))
        translations.update(lines)
        write_json(path, translations)


if __name__ == "__main__":
    repo = Path(__file__).resolve().parents[2]
    sdk = download_sdk(repo / "output/live2d-sdk")
    core = repo / "output/live2d-sdk/Live2DCubismCore.dll"
    prepare_assets(sdk, repo / "GameTestCase", core)
    print("Live2D assets: " + str(repo / "GameTestCase/Assets/Live2D/Haru"))
    print("Live2D Core: " + str(core))
