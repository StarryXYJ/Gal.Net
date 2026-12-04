#!/bin/sh
# Rebuild a Windows x64 profile from the unmodified VLC 3.0.23 source archive.
# Usage: sh rebuild.sh basic|extended vlc-3.0.23.tar.xz NEW_WORK_DIRECTORY
set -eu
profile=${1:?profile required}
archive=${2:?VLC source archive required}
work=${3:?new work directory required}
case "$profile" in basic|extended) ;; *) echo 'Use basic or extended.' >&2; exit 2 ;; esac
test ! -e "$work" || { echo 'Work directory already exists.' >&2; exit 2; }
script_dir=$(CDPATH= cd -- "$(dirname -- "$0")" && pwd)
archive=$(realpath "$archive")
test "$(sha256sum "$archive" | cut -d ' ' -f 1)" = e891cae6aa3ccda69bf94173d5105cbc55c7a7d9b1d21b9b21666e69eff3e7e0 || { echo 'Unexpected VLC source hash.' >&2; exit 2; }
mkdir -p "$work"
work=$(realpath "$work")
tar -xJf "$archive" -C "$work"
src="$work/vlc-3.0.23"
cd "$src"
patch -p1 < "$script_dir/$profile-ffmpeg.patch"
mkdir contrib/profile
cd contrib/profile
../bootstrap --host=x86_64-w64-mingw32 --enable-small --disable-net --disable-sout --disable-gpl --disable-gnuv3
make -j4 .ffmpeg
if test "$profile" = extended; then make -j4 .ogg .opus .dav1d; fi
prefix="$src/contrib/x86_64-w64-mingw32"
export PKG_CONFIG_LIBDIR="$prefix/lib/pkgconfig"
export PKG_CONFIG_PATH="$prefix/lib/pkgconfig"
export PKG_CONFIG='pkg-config --static'
export CPPFLAGS="-I$prefix/include"
export LDFLAGS="-L$prefix/lib"
cd "$src"
mkdir profile-build
cd profile-build
if test "$profile" = basic; then avformat=--disable-avformat; else avformat=--enable-avformat; fi
../configure --host=x86_64-w64-mingw32 --disable-nls --disable-lua --disable-sout --disable-vlc --disable-update-check --disable-dbus --disable-qt --disable-skins2 --disable-libass "$avformat" --enable-avcodec --enable-swscale --disable-debug
if test "$profile" = extended; then build_libs='-lswresample -lavutil -lsynchronization'; else build_libs='-lsynchronization'; fi
make -j4 LIBS="$build_libs"
if test "$profile" = extended; then
    touch "$src/modules/codec/avcodec/avcodec.c" "$src/modules/demux/avformat/avformat.c"
    make -C modules -j4 libavcodec_plugin.la libavformat_plugin.la LIBS='-lswresample -lavutil -lsynchronization'
fi
target="$work/player"
mkdir -p "$target/plugins"
cp lib/.libs/libvlc.dll src/.libs/libvlccore.dll "$target/"
plugins='adjust amem audio_format avcodec cache_read console_logger equalizer filesystem integer_mixer logo marq memory_keystore mmdevice mp4 record scaletempo simple_channel_mixer subsdec subtitle swscale tdummy trivial_channel_mixer ugly_resampler vmem wasapi yuvp'
if test "$profile" = extended; then plugins="$plugins avformat opus dav1d"; fi
for name in $plugins; do cp "modules/.libs/lib${name}_plugin.dll" "$target/plugins/"; done
x86_64-w64-mingw32-strip --strip-unneeded "$target"/*.dll "$target"/plugins/*.dll
printf 'Rebuilt player: %s\n' "$target"
