"""Verify that the Android APK inspector distinguishes runtime and video modes."""
import json
from pathlib import Path
import struct
import subprocess
import sys
import tempfile
import unittest
import zipfile

ROOT = Path(__file__).resolve().parents[2]
INSPECTOR = ROOT / 'features/F-20261029-05-cross-platform-applications/probes/mobile/verify-android-package.py'


def elf():
    data = bytearray(120)
    data[:6] = b'\x7fELF\x02\x01'
    struct.pack_into('<H', data, 18, 183)
    struct.pack_into('<Q', data, 32, 64)
    struct.pack_into('<HH', data, 54, 56, 1)
    struct.pack_into('<I', data, 64, 1)
    struct.pack_into('<Q', data, 112, 16384)
    return bytes(data)


class AndroidPackageModes(unittest.TestCase):
    def test_runtime_and_video_selection(self):
        output = ROOT / 'output'
        output.mkdir(exist_ok=True)
        with tempfile.TemporaryDirectory(prefix='android-mode-test-', dir=output) as directory:
            directory = Path(directory)
            content = directory / 'game.galpak'
            content.write_bytes(b'fixture')
            for mode in ('IL', 'MonoAOT', 'AOT'):
                apk = directory / (mode + '.apk')
                with zipfile.ZipFile(apk, 'w') as package:
                    package.writestr('assets/game.galpak', content.read_bytes())
                    libraries = ['libgalnet_miniaudio.so', 'libc++_shared.so', 'libvlc.so']
                    if mode == 'AOT':
                        libraries += ['libGalNet.Sample.CrossPlatform.Android.so']
                    else:
                        libraries += ['libmonosgen-2.0.so']
                    if mode == 'MonoAOT':
                        libraries += ['libaot-GalNet.Sample.CrossPlatform.Android.dll.so']
                    for name in libraries:
                        package.writestr('lib/arm64-v8a/' + name, elf())
                report = directory / (mode + '.json')
                base = [sys.executable, str(INSPECTOR), str(apk), str(content), '--abi', 'arm64-v8a', '--output', str(report)]
                result = subprocess.run(base + ['--compilation', mode, '--video-profile', 'basic'], capture_output=True)
                self.assertEqual(result.returncode, 0, result.stderr)
                self.assertEqual(json.loads(report.read_text())['compilation'], mode)
                wrong = 'IL' if mode != 'IL' else 'AOT'
                self.assertNotEqual(subprocess.run(base + ['--compilation', wrong, '--video-profile', 'basic'], capture_output=True).returncode, 0)
                self.assertNotEqual(subprocess.run(base + ['--compilation', mode, '--video-profile', 'none'], capture_output=True).returncode, 0)


if __name__ == '__main__':
    unittest.main()
