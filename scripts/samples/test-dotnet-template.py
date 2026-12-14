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
    assert 'GalNetAotContractSnapshotDirectory' in capture.get('Condition')
    assert capture.find("ItemGroup/_GalNetAotCore") is not None
    assert capture.find("ItemGroup/_GalNetAotBuiltins") is not None
    assert capture.find('Error').get('Condition')
    repository_targets = ET.parse(Path(__file__).resolve().parents[2] / 'packaging/GalNet.Player.targets')
    for name in ('CaptureGalNetAotContracts', 'ExposeGalNetAotContractsToAuthoringTool'):
        template_target = targets.find(f"Target[@Name='{name}']")
        repository_target = repository_targets.find(f"Target[@Name='{name}']")
        assert template_target is not None and repository_target is not None
        assert template_target.get('Condition') == repository_target.get('Condition')
    assert targets.find("Target[@Name='ExposeGalNetAotContractsToAuthoringTool']/Copy").get('DestinationFolder') == '$(GalNetAotContractSnapshotDirectory)'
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

    # Load the generated application's own XAML and resources, rather than only
    # compiling them. The same source is also linked into the repository Sample.
    probe = work / 'runtime-probe'
    probe.mkdir()
    probe_project = probe / 'RuntimeProbe.csproj'
    probe_project.write_text('''<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup><OutputType>Exe</OutputType><TargetFramework>net10.0</TargetFramework>
    <ImplicitUsings>enable</ImplicitUsings><ManagePackageVersionsCentrally>false</ManagePackageVersionsCentrally></PropertyGroup>
  <ItemGroup><PackageReference Include="Avalonia.Headless" Version="12.0.5" />
    <ProjectReference Include=''' + quoteattr(str(app / 'MyGame/MyGame.csproj')) + ''' /></ItemGroup>
</Project>''', encoding='utf-8')
    (probe / 'Program.cs').write_text('''using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using GalNet.Core.Entry;
using GalNet.Project.Contracts;
using MyGame;

AppBuilder.Configure<App>().UseHeadless(new AvaloniaHeadlessPlatformOptions()).SetupWithoutStarting();
var view = SampleCustomization.CreateView();
var window = new Window { Width = 800, Height = 450, Content = view };
window.Show();
window.UpdateLayout();
if (view.FindResource("GalNet.Theme.CardColumns") is null)
    throw new InvalidOperationException("Template styles or dimensions could not be loaded.");
using var localization = SampleCustomization.CreateLocalizationService();
if (localization["App.Title"] != args[0])
    throw new InvalidOperationException("Template localization did not load the generated title.");
var catalog = new TargetProfileEntryCatalog(ProjectSchemas.Modules);
if (!catalog.TryGet("dialogue.text", out _) || catalog.TryGet("sample.screenshot", out _))
    throw new InvalidOperationException("Generated template has the wrong project contract.");
window.Close();
''', encoding='utf-8')
    run('dotnet', 'restore', str(probe_project), '--configfile', str(config), '-p:NuGetAudit=false')
    run('dotnet', 'run', '--project', str(probe_project), '--no-restore', '--', title)
    print('Template installation, generation, Desktop build, resources and contract passed.')


if __name__ == '__main__':
    main()
