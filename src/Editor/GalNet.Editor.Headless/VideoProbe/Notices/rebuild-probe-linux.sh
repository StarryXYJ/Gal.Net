#!/bin/sh
# Run after VideoProfiles/Notices/rebuild-linux.sh extended.
# Usage: sh rebuild-probe-linux.sh EXTENDED_WORK_DIRECTORY NEW_OUTPUT_DIRECTORY
set -eu
work=$(realpath "${1:?extended work directory required}")
target=${2:?new output directory required}
test ! -e "$target" || { echo 'Output directory already exists.' >&2; exit 2; }
src="$work/vlc-3.0.23"
prefix="$src/contrib/x86_64-linux-gnu"
export PKG_CONFIG_LIBDIR="$prefix/lib/pkgconfig" PKG_CONFIG_PATH="$prefix/lib/pkgconfig"
cd "$src/contrib/profile/ffmpeg"
./configure --extra-ldflags="-L$prefix/lib" --extra-cflags="-I$prefix/include" --cc=gcc --pkg-config=pkg-config \
 --disable-doc --disable-everything --enable-decoder=h264,hevc,av1,mpeg4,aac,vp8,vp9,opus,vorbis,mp3,pcm_s16le \
 --enable-parser=h264,hevc,av1,mpeg4video,aac,vp8,vp9,opus,vorbis,mpegaudio \
 --enable-demuxer=mov,matroska,avi,mpegts,ogg --enable-protocol=file --disable-debug \
 --disable-avdevice --disable-devices --disable-avfilter --disable-filters --disable-bsfs --disable-bzlib \
 --enable-bsf=vp9_superframe --enable-swresample --disable-iconv --disable-linux-perf --disable-network \
 --disable-encoders --disable-muxers --enable-small --disable-programs --enable-ffprobe \
 --enable-static --disable-shared --enable-libdav1d --enable-decoder=libdav1d
make -j4 ffprobe
mkdir -p "$target"
cp ffprobe "$target/ffprobe"
strip --strip-unneeded "$target/ffprobe"
printf 'Rebuilt video probe: %s\n' "$target"
