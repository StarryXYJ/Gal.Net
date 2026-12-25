"""Publish GameTestCase with the basic video profile and native AOT."""
import argparse
import hashlib
import json
from pathlib import Path
import shutil
import subprocess
import sys
import zipfile


ROOT = Path(__file__).resolve().parents[2]


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--rid', choices=('win-x64', 'linux-x64', 'android-arm64'), required=True)
    parser.add_argument('--version', required=True)
    parser.add_argument('--output', type=Path, required=True)
    parser.add_argument('--work-directory', type=Path, required=True)
    parser.add_argument('--headless', type=Path, required=True)
    parser.add_argument('--media-directory', type=Path)
    parser.add_argument('--miniaudio-native', type=Path)
    parser.add_argument('--android-ndk', type=Path)
    args = parser.parse_args()
    work = args.work_directory.resolve()
    work.mkdir(parents=True, exist_ok=False)
    game = work / 'GameTestCase'
    game.mkdir()
    for name in ('Assets', 'Buildin', 'Graph', 'I18n', 'Presets', 'settings.json'):
        source = ROOT / 'GameTestCase' / name
        if source.is_dir():
            shutil.copytree(source, game / name)
        elif source.is_file():
            shutil.copyfile(source, game / name)
    settings_path = game / 'settings.json'
    settings = json.loads(settings_path.read_text(encoding='utf-8-sig'))
    packaging = settings['sections'].setdefault('galnet.packaging', {'version': 1, 'data': {}})
    packaging['data']['videoProfile'] = 'basic'
    settings_path.write_text(json.dumps(settings, ensure_ascii=False, indent=2) + '\n', encoding='utf-8')
    base = ROOT / 'src/Samples/GalNet.Sample.CrossPlatform'
    android = args.rid.startswith('android-')
    project = (base / 'GalNet.Sample.CrossPlatform.Android/GalNet.Sample.CrossPlatform.Android.csproj' if android else
               base / 'GalNet.Sample.CrossPlatform.Desktop/GalNet.Sample.CrossPlatform.Desktop.csproj')
    command = ['dotnet', str(args.headless.resolve()), 'build-compose', '--app-project', str(project),
               '--game-project', str(game), '--runtime-id', args.rid, '--version', args.version,
               '--compilation', 'AOT', '--output', str(args.output.resolve())]
    if android:
        if args.android_ndk is None:
            parser.error('--android-ndk is required for Android')
        command += ['--msbuild-properties', json.dumps({'AndroidNdkDirectory': str(args.android_ndk.resolve()),
                                                        'GalNetAndroidNdkDirectory': str(args.android_ndk.resolve()),
                                                        'EnableLive2D': 'true', 'GalNetLive2DAndroid': 'true',
                                                        'Live2DCorePath': str((ROOT / 'output/live2d-sdk/android/arm64-v8a/libLive2DCubismCore.so').resolve()),
                                                        'Live2DNoticesPath': str((ROOT / 'output/live2d-sdk/notices').resolve())})]
    else:
        suffix = '.exe' if args.rid == 'win-x64' else ''
        command += ['--entry-point', 'GalNet.Sample.CrossPlatform.Desktop' + suffix,
                    '--publish-profile', 'Desktop']
        if args.rid == 'win-x64':
            command += ['--msbuild-properties', json.dumps({
                'EnableLive2D': 'true',
                'Live2DCorePath': str((ROOT / 'output/live2d-sdk/Live2DCubismCore.dll').resolve()),
                'Live2DNoticesPath': str((ROOT / 'output/live2d-sdk/notices').resolve())})]
        if args.media_directory:
            command += ['--media-directory', str(args.media_directory.resolve())]
        if args.miniaudio_native:
            command += ['--miniaudio-native', str(args.miniaudio_native.resolve())]
    result = subprocess.run(command, cwd=ROOT, text=True, capture_output=True)
    print(result.stdout, end='')
    if result.stderr:
        print(result.stderr, end='')
    result.check_returncode()
    report = json.loads(result.stdout)
    if not report.get('success') or report['data']['distribution']['projectId'] != 'GameTestCase':
        raise ValueError('The game export did not complete successfully.')
    with args.output.open('rb') as stream:
        actual = hashlib.file_digest(stream, 'sha256').hexdigest()
    if actual != report['data']['distribution']['sha256']:
        raise ValueError('The generated game package changed after verification.')
    if android:
        content = work / 'verified-game.galpak'
        with zipfile.ZipFile(args.output) as apk:
            if 'lib/arm64-v8a/libLive2DCubismCore.so' not in apk.namelist():
                raise ValueError('The Android APK is missing the Live2D Core library.')
            for notice in ('SDK-LICENSE.md', 'CORE-LICENSE.md', 'NOTICE.txt'):
                if 'assets/live2d-notices/' + notice not in apk.namelist():
                    raise ValueError('The Android APK is missing Live2D notice: ' + notice)
            content.write_bytes(apk.read('assets/game.galpak'))
        verifier = ROOT / 'features/F-20261029-05-cross-platform-applications/probes/mobile/verify-android-package.py'
        subprocess.run([sys.executable, str(verifier), str(args.output.resolve()), str(content),
                        '--abi', 'arm64-v8a', '--compilation', 'AOT', '--video-profile', 'basic',
                        '--output', str(work / 'android-package-verification.json')], check=True)
        content.unlink()
    (work / 'demo-report.json').write_text(json.dumps({
        'passed': True, 'version': args.version, 'target': args.rid,
        'sourceCommit': subprocess.check_output(['git', 'rev-parse', 'HEAD'], cwd=ROOT, text=True).strip(),
        'compilation': 'AOT', 'videoProfile': 'basic', 'projectId': 'GameTestCase',
        'sha256': actual,
    }, indent=2) + '\n', encoding='utf-8')


if __name__ == '__main__':
    main()
