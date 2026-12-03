#!/bin/sh
# Build Linux x86-64 playback libraries on Ubuntu 24.04.
# Usage: sh rebuild-linux.sh basic|extended vlc-3.0.23.tar.xz NEW_WORK_DIRECTORY
set -eu
profile=${1:?profile required}
archive=$(realpath "${2:?VLC source archive required}")
work=${3:?new work directory required}
case "$profile" in basic|extended) ;; *) echo 'Use basic or extended.' >&2; exit 2 ;; esac
test ! -e "$work" || { echo 'Work directory already exists.' >&2; exit 2; }
script_dir=$(CDPATH= cd -- "$(dirname -- "$0")" && pwd)
test "$(sha256sum "$archive" | cut -d ' ' -f 1)" = e891cae6aa3ccda69bf94173d5105cbc55c7a7d9b1d21b9b21666e69eff3e7e0 || { echo 'Unexpected VLC source hash.' >&2; exit 2; }
mkdir -p "$work"
work=$(realpath "$work")
tar -xJf "$archive" -C "$work"
src="$work/vlc-3.0.23"
cd "$src"
patch -p1 < "$script_dir/$profile-ffmpeg.patch"
mkdir contrib/profile
cd contrib/profile
../bootstrap --enable-small --disable-net --disable-sout --disable-gpl --disable-gnuv3
make -j4 .ffmpeg
if test "$profile" = extended; then make -j4 .ogg .opus .dav1d; fi
prefix="$src/contrib/x86_64-linux-gnu"
export PKG_CONFIG_LIBDIR="$prefix/lib/pkgconfig:/usr/lib/x86_64-linux-gnu/pkgconfig:/usr/share/pkgconfig"
export PKG_CONFIG_PATH="$prefix/lib/pkgconfig"
export CPPFLAGS="-I$prefix/include" LDFLAGS="-L$prefix/lib"
mkdir "$src/profile-build"
cd "$src/profile-build"
if test "$profile" = basic; then avformat=--disable-avformat; else avformat=--enable-avformat; fi
../configure --disable-nls --disable-lua --disable-sout --disable-vlc --disable-update-check --disable-dbus --disable-qt --disable-skins2 --disable-libass "$avformat" --enable-avcodec --enable-swscale --disable-debug --disable-xcb
if test "$profile" = extended; then make -j4 LIBS='-lswresample -lavutil'; else make -j4; fi
make -j4 install DESTDIR="$work/install"
lib="$work/install/usr/local/lib"
target="$work/player"
mkdir -p "$target/vlc/plugins"
cp -L "$lib/libvlc.so.5" "$target/libvlc.so.5"
cp -L "$lib/libvlccore.so.9" "$target/libvlccore.so.9"
plugins='adjust amem audio_format avcodec cache_read console_logger equalizer filesystem integer_mixer logo marq memory_keystore mp4 record scaletempo simple_channel_mixer subsdec subtitle swscale tdummy trivial_channel_mixer ugly_resampler vmem yuvp alsa'
if test "$profile" = extended; then plugins="$plugins avformat opus dav1d"; fi
for name in $plugins; do
    file=$(find "$lib/vlc/plugins" -name "lib${name}_plugin.so" -print -quit)
    test -n "$file" || { echo "Missing plugin: $name" >&2; exit 1; }
    cp "$file" "$target/vlc/plugins/"
done
strip --strip-unneeded "$target"/*.so* "$target"/vlc/plugins/*.so
printf 'Rebuilt player: %s\n' "$target"
