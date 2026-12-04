#!/bin/sh
# Run after VideoProfiles/Notices/rebuild.sh extended.
# Usage: sh rebuild-probe.sh EXTENDED_WORK_DIRECTORY libwinpthread-1.dll NEW_OUTPUT_DIRECTORY
set -eu
work=$(realpath "${1:?extended work directory required}")
pthread=$(realpath "${2:?libwinpthread-1.dll required}")
target=${3:?new output directory required}
test ! -e "$target" || { echo 'Output directory already exists.' >&2; exit 2; }
src="$work/vlc-3.0.23"
prefix="$src/contrib/x86_64-w64-mingw32"
export PKG_CONFIG_LIBDIR="$prefix/lib/pkgconfig"
cd "$src/contrib/profile/ffmpeg"
./configure --extra-ldflags="-L$prefix/lib" --cc=x86_64-w64-mingw32-gcc --pkg-config=pkg-config \
  --disable-doc --disable-encoder=vorbis --disable-decoder=opus --disable-everything \
  --enable-decoder=h264,hevc,av1,mpeg4,aac,vp8,vp9,opus,vorbis,mp3,pcm_s16le \
  --enable-parser=h264,hevc,av1,mpeg4video,aac,vp8,vp9,opus,vorbis,mpegaudio \
  --enable-demuxer=mov,matroska,avi,mpegts,ogg --enable-protocol=file --disable-debug \
  --disable-avdevice --disable-devices --disable-avfilter --disable-filters --disable-protocol=concat \
  --disable-bsfs --disable-bzlib --disable-libvpx --disable-avresample --enable-bsf=vp9_superframe \
  --enable-swresample --disable-iconv --disable-avisynth --disable-nvenc --disable-linux-perf \
  --disable-libopenjpeg --disable-network --disable-encoders --disable-muxers --enable-small \
  --enable-cross-compile --disable-programs --cross-prefix=x86_64-w64-mingw32- --arch=x86_64 \
  --target-os=mingw32 --disable-w32threads --enable-pthreads --extra-libs=-lpthread \
  --disable-mediafoundation --disable-amf --disable-schannel --enable-dxva2 --cpu=athlon64 \
  --ar=x86_64-w64-mingw32-ar --ranlib=x86_64-w64-mingw32-ranlib --prefix="$prefix" \
  --enable-static --disable-shared --enable-ffprobe --enable-libdav1d --enable-decoder=libdav1d
make -j4 ffprobe.exe
mkdir -p "$target"
cp ffprobe.exe "$target/"
cp "$pthread" "$target/libwinpthread-1.dll"
printf 'Rebuilt video probe: %s\n' "$target"
