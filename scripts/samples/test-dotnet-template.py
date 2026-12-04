"""Install a template package, instantiate it, and build its desktop consumer."""
import argparse
import json
from pathlib import Path
import subprocess
import xml.etree.ElementTree as ET
from xml.sax.saxutils import quoteattr


def run(*args):
    subprocess.run(args, check=True)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--package', type=Path, required=True)
    parser.add_argument('--feed', type=Path, required=True)
    parser.add_argument('--work-directory', type=Path, required=True)
    args = parser.parse_args()
    work = args.work_directory.resolve()
    work.mkdir(parents=True, exist_ok=False)
    hive = str(work / 'hive')
    run('dotnet', 'new', 'install', str(args.package.resolve()), '--debug:custom-hive', hive)
    game = work / 'game'
    title = '星空 & "梦" \\旅'
    run('dotnet', 'new', 'galnet-game', '-n', 'MyGame', '--title', title,
        '-o', str(game), '--debug:custom-hive', hive)
    app = game / 'src/GameApp/MyGame'
    assert (game / 'MyGame.slnx').is_file()
    solution = ET.parse(game / 'MyGame.slnx')
    paths = [p.attrib['Path'] for p in solution.findall('Project')]
    assert len(paths) == 5 and all((game / p).is_file() for p in paths)
    mapping = json.loads((game / 'app-projects.json').read_text(encoding='utf-8-sig'))['projects']
    assert set(mapping) == {'win-x64', 'linux-x64', 'android-arm64', 'android-x64'}
    assert all((game / path).is_file() for path in mapping.values())
    assert (app / 'MyGame.Desktop/Properties/PublishProfiles/Desktop.pubxml').is_file()
    targets = ET.parse(game / 'packaging/GalNet.Player.targets')
    capture = targets.find("Target[@Name='CaptureGalNetAotContracts']")
    assert capture is not None
    assert 'TargetPlatformIdentifier' in capture.get('Condition')
    assert capture.find("ItemGroup/_GalNetAotCore") is not None
    assert capture.find("ItemGroup/_GalNetAotBuiltins") is not None
    assert capture.find('Error').get('Condition')
    android_project = ET.parse(app / 'MyGame.Android/MyGame.Android.csproj')
    assert any(element.get('Condition') and 'GalNetAndroidCompilation' in element.get('Condition')
               for element in android_project.iter())
    for file in (app / 'MyGame/Localization').glob('*.json'):
        assert json.loads(file.read_text(encoding='utf-8-sig'))['App.Title'] == title
    manifest = ET.parse(app / 'MyGame.Android/Properties/AndroidManifest.xml')
    assert manifest.find('application').attrib['{http://schemas.android.com/apk/res/android}label'] == title
    plist = ET.parse(app / 'MyGame.iOS/Info.plist').getroot().find('dict')
    assert list(plist)[1].text == title
    assert not (game / 'src/GameApp/GalNet.Sample.Contracts').exists()
    assert 'GalNet.DefaultProjectContracts' in (app / 'MyGame/MyGame.csproj').read_text(encoding='utf-8-sig')
    assert not any('ScreenshotSchema' in p.read_text(encoding='utf-8-sig') for p in app.rglob('*.cs'))
    program = (app / 'MyGame.Desktop/Program.cs').read_text(encoding='utf-8-sig')
    assert '#if GALNET_GAME_DEBUG' in program and '#if GALNET_LAUNCH_ARGS' in program
    assert (app / 'MyGame/Presentation/SampleScreenshotOutput.cs').is_file()
    default = work / 'default'
    run('dotnet', 'new', 'galnet-game', '-n', 'AnotherGame', '-o', str(default), '--debug:custom-hive', hive)
    default_title = json.loads((default / 'src/GameApp/AnotherGame/AnotherGame/Localization/en-US.json').read_text(encoding='utf-8-sig'))['App.Title']
    assert default_title == 'AnotherGame', default_title
    config = work / 'NuGet.Config'
    config.write_text('<configuration><packageSources><clear/><add key="local" value='
                      + quoteattr(str(args.feed.resolve())) + '/><add key="nuget" value="https://api.nuget.org/v3/index.json" />'
                      '</packageSources></configuration>', encoding='utf-8')
    project = app / 'MyGame.Desktop/MyGame.Desktop.csproj'
    run('dotnet', 'restore', str(project), '--configfile', str(config), '-p:NuGetAudit=false')
    run('dotnet', 'build', str(project), '--no-restore', '-v:q')
    print('Template installation, generation, title, solution and Desktop build passed.')


if __name__ == '__main__':
    main()
