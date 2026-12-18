"""Export GameApp and its shared native audio sources."""
import argparse
import hashlib
import json
from pathlib import Path
import subprocess


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--repository', type=Path, default=Path(__file__).resolve().parents[2])
    parser.add_argument('--output', type=Path, required=True)
    args = parser.parse_args()
    repository, output = args.repository.resolve(), args.output.resolve()
    source_root = repository / 'Templates/GameApp'
    if output.exists() or output == repository or repository.is_relative_to(output):
        parser.error('Use a new output directory that does not contain the repository.')
    if output.is_relative_to(source_root):
        parser.error('The destination cannot be inside the template.')
    planned = {}
    for path in sorted(source_root.rglob('*')):
        parts = path.relative_to(source_root).parts
        if any(part in ('bin', 'obj', '.git', '.vs') for part in parts):
            continue
        if path.is_symlink():
            raise ValueError('Template must not contain symlinks: ' + str(path))
        if path.is_file() and not path.name.startswith('packages.lock') and path.suffix != '.user':
            planned[path.relative_to(source_root).as_posix()] = path
    native_relative = Path('src/Infrastructure/GalNet.Media.Miniaudio/native')
    native_source = repository / native_relative
    for name in ('CMakeLists.txt', 'README.md', 'build.ps1', 'galnet_miniaudio.c', 'miniaudio.h', 'stb_vorbis.c'):
        source = native_source / name
        relative = (native_relative / name).as_posix()
        if not source.is_file() or source.is_symlink():
            raise ValueError('Missing or invalid native audio source: ' + str(source))
        if relative in planned:
            raise ValueError('Duplicate native audio source in template: ' + relative)
        planned[relative] = source
    # Validate every input before creating anything; inherit the destination parent's ACL.
    output.mkdir(parents=True)
    files = []
    for relative, source in planned.items():
        data = source.read_bytes()
        target = output / relative
        target.parent.mkdir(parents=True, exist_ok=True)
        target.write_bytes(data)
        files.append(dict(path=relative, source=source.relative_to(repository).as_posix(),
                          sha256=hashlib.sha256(data).hexdigest()))
    revision = subprocess.check_output(['git', 'rev-parse', 'HEAD'], cwd=repository, text=True).strip()
    dirty = bool(subprocess.check_output(['git', 'status', '--porcelain'], cwd=repository, text=True, encoding='utf-8').strip())
    (output / 'template-manifest.json').write_text(json.dumps(dict(schemaVersion=1, sourceCommit=revision,
        sourceWorktreeDirty=dirty, files=files), indent=2) + '\n', encoding='utf-8')
    print(json.dumps(dict(output=str(output), fileCount=len(files), sourceCommit=revision,
                          sourceWorktreeDirty=dirty), indent=2))


if __name__ == '__main__':
    main()
