#!/bin/sh
# Rebuild one Android experimental profile from pinned upstream sources.
# Usage: ANDROID_NDK=/path/to/ndk sh rebuild-android.sh basic|extended arm64|x86_64 NEW_WORK_DIRECTORY
set -eu
profile=${1:?profile required}
abi=${2:?ABI required}
work=${3:?new work directory required}
case "$profile" in basic|extended) ;; *) echo 'Use basic or extended.' >&2; exit 2 ;; esac
case "$abi" in arm64|x86_64) ;; *) echo 'Use arm64 or x86_64.' >&2; exit 2 ;; esac
test -n "${ANDROID_NDK:-}" && test -f "$ANDROID_NDK/source.properties" || { echo 'Set ANDROID_NDK to the Linux NDK r28c.' >&2; exit 2; }
grep -q '^Pkg.Revision *= *28\.2\.13676358' "$ANDROID_NDK/source.properties" || { echo 'The Android rebuild requires NDK r28c.' >&2; exit 2; }
test ! -e "$work" || { echo 'Work directory already exists.' >&2; exit 2; }
script_dir=$(CDPATH= cd -- "$(dirname -- "$0")" && pwd)
mkdir -p "$work"
work=$(realpath "$work")
git clone https://code.videolan.org/videolan/libvlcjni.git "$work/libvlcjni"
root="$work/libvlcjni"
git -C "$root" checkout --detach 7cd0c151da4162aa3052fb6949ddab1436d8fafb
# git am in the upstream source preparation script needs an identity even in CI.
export GIT_AUTHOR_NAME='GalNet build' GIT_AUTHOR_EMAIL='build@localhost'
export GIT_COMMITTER_NAME="$GIT_AUTHOR_NAME" GIT_COMMITTER_EMAIL="$GIT_AUTHOR_EMAIL"
(cd "$root" && sh buildsystem/get-vlc.sh)
git -C "$root" apply "$script_dir/android-jni.patch"
git -C "$root" apply "$script_dir/android-$profile-build.patch"
git -C "$root/vlc" apply "$script_dir/android-$profile-ffmpeg.patch"
cp "$root/buildsystem/compile-libvlc.sh" "$root/buildsystem/compile-$profile-experiment.sh"
sh "$script_dir/build-android-experiment.sh" "$root" "$profile" -a "$abi" --license a --release
echo "Built libraries: $root/libvlc/jni/libs"
