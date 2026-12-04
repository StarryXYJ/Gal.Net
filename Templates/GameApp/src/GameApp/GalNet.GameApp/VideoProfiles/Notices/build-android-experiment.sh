#!/bin/sh
# Apply the verified RV32 mapping before an existing experimental libvlcjni build.
# Usage: sh build-android-experiment.sh LIBVLCJNI_DIR PROFILE [BUILD_ARGS...]
set -eu
root=$(realpath "${1:?libvlcjni directory required}")
profile=${2:?profile required}
shift 2
case "$profile" in basic|extended) ;; *) echo 'Use basic or extended.' >&2; exit 2 ;; esac
script_dir=$(CDPATH= cd -- "$(dirname -- "$0")" && pwd)
source_dir="$root/vlc"
build_script="$root/buildsystem/compile-$profile-experiment.sh"
test -f "$source_dir/modules/codec/avcodec/chroma.c" || { echo 'VLC source is missing.' >&2; exit 2; }
test -f "$build_script" || { echo 'The experimental build script is missing; this wrapper is not a complete build recipe.' >&2; exit 2; }
python3 - "$source_dir/modules/codec/avcodec/chroma.c" "$script_dir/android-rv32.patch" <<'PY'
import pathlib, sys
source, patch = map(pathlib.Path, sys.argv[1:])
data = source.read_bytes()
lines = patch.read_bytes().splitlines(keepends=True)
hunk = next(i for i, line in enumerate(lines) if line.startswith(b'@@ '))
body = lines[hunk + 1:]
old = b''.join(line[1:] for line in body if line[:1] in (b' ', b'-'))
new = b''.join(line[1:] for line in body if line[:1] in (b' ', b'+'))
if b'\r\n' in data:
    old, new = old.replace(b'\n', b'\r\n'), new.replace(b'\n', b'\r\n')
if data.count(old) == 1 and data.count(new) == 0:
    source.write_bytes(data.replace(old, new, 1))
    print('Applied Android RV32 patch.', flush=True)
elif data.count(new) == 1 and data.count(old) == 0:
    print('Android RV32 patch already applied.', flush=True)
else:
    sys.exit('Android RV32 patch does not match this source; refusing to build.')
PY
cd "$root"
exec sh "$build_script" "$@"
