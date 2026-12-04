# Windows video profile source and notices

The `basic` and `extended` profiles use VLC 3.0.23, FFmpeg 4.4.5 and zlib 1.3.1. The extended build additionally uses Opus 1.3, libogg 1.3.6 headers and dav1d 1.5.1. Their notices are included in this directory. VLC's `codec/opus_header.c` includes a separate Xiph BSD notice; it is reproduced in `Opus-header.txt`. The GPL `mono` and `deinterlace` plugins are not included. These libraries are independent of the GalNet MIT license.

Corresponding upstream source archives and SHA-256:

| Component | Source | SHA-256 |
| --- | --- | --- |
| VLC 3.0.23 | https://download.videolan.org/pub/videolan/vlc/3.0.23/vlc-3.0.23.tar.xz | `e891cae6aa3ccda69bf94173d5105cbc55c7a7d9b1d21b9b21666e69eff3e7e0` |
| FFmpeg 4.4.5 | https://ffmpeg.org/releases/ffmpeg-4.4.5.tar.xz | `f9514e0d3515aee5a271283df71636e1d1ff7274b15853bcd84e144be416ab07` |
| Opus 1.3 | https://archive.mozilla.org/pub/opus/opus-1.3.tar.gz | `4f3d69aefdf2dbaf9825408e452a8a414ffc60494c70633560700398820dc550` |
| libogg 1.3.6 | https://downloads.xiph.org/releases/ogg/libogg-1.3.6.tar.xz | `5c8253428e181840cd20d41f3ca16557a9cc04bad4a3d04cce84808677fa1061` |
| dav1d 1.5.1 | https://download.videolan.org/pub/videolan/dav1d/1.5.1/dav1d-1.5.1.tar.xz | `401813f1f89fa8fd4295805aa5284d9aed9bc7fc1fdbe554af4292f64cbabe21` |
| zlib 1.3.1 | https://github.com/madler/zlib/releases/download/v1.3.1/zlib-1.3.1.tar.xz | `38ef96b8dfe510d42707d9c781877914792541133e1870841463bfa73f883e32` |

Apply the matching `basic-ffmpeg.patch` or `extended-ffmpeg.patch` to VLC's contrib rules before building FFmpeg. The build uses the VLC contrib FFmpeg patches, static FFmpeg libraries, disabled encoders, muxers, network and GPL options; VLC uses `--host=x86_64-w64-mingw32 --disable-nls --disable-lua --disable-sout --disable-vlc --disable-update-check --disable-dbus --disable-qt --disable-skins2 --disable-libass --enable-avcodec --enable-swscale --disable-debug`, with `--disable-avformat` for basic and `--enable-avformat` for extended. Extended additionally links the VLC Opus and dav1d modules. The builds used GCC 13-win32 and MinGW binutils 2.45.90; this toolchain needed `-lsynchronization`. The archives contain only the selected runtime modules, not every module produced by VLC's build.

The initial basic archive combines the basic core and decoding modules with the VLC adjust, equalizer, logo, marquee, simple/trivial channel mixer, subtitle decoder and subtitle demuxer modules from the extended build of the same VLC version. The rebuild script instead produces all selected modules in the matching profile build; it provides a functionally tested source route, not a byte-for-byte recreation of that mixed archive.

`rebuild.sh` applies the corresponding patch to a verified upstream source archive and builds the selected profile into a new work directory. It requires the MinGW toolchain, GNU make, autotools, pkg-config, Meson, Ninja and NASM. Its output is not guaranteed to be byte-identical: replacing the packaged archive requires updating the corresponding hash in the compose tool and running the media and packaging tests again.

These notices and source details must accompany a redistributed profile. Preserve the LGPL requirements to provide corresponding source and permit modification and relinking of the LGPL components; audit the final distribution and its complete dependencies before redistribution.

## Linux x86-64 profiles

The Linux profiles use the same upstream VLC, FFmpeg, zlib and extended Opus, libogg and dav1d sources and patches listed above. They additionally use the LGPL-2.1-or-later VLC ALSA output module and require the host ALSA library. The GPL mono and deinterlace modules are excluded. `rebuild-linux.sh` builds on Ubuntu 24.04 using GCC, autotools, pkg-config, make, Meson, Ninja, NASM and ALSA development headers. It installs VLC into the work directory before selecting modules so no build-directory RUNPATH is retained. Rebuilt binaries are not guaranteed to match byte for byte; update hashes and repeat format and distribution tests.

## Android experimental color correction

The Android experimental builds use the libvlcjni 3.7.0 source tree and its patched VLC source. `android-rv32.patch` corrects the VLC RGB32-to-FFmpeg mapping used by swscale to respect native byte order. Without it, Android arm64 RV32 callbacks produced ARGB bytes while the player consumed BGRA. Corrected basic and extended arm64 experiments passed red, green and blue callback probes; the extended build also displayed the sample video correctly on one Android device.

On a Linux build host with Git, a C/C++ compiler, make, autotools, pkg-config, Python 3, standard archive/download tools and Android NDK r28c, run `ANDROID_NDK=/path/to/ndk sh rebuild-android.sh basic|extended arm64|x86_64 NEW_WORK_DIRECTORY`. This checks out libvlcjni commit `7cd0c151da4162aa3052fb6949ddab1436d8fafb`, uses its upstream source preparation script and patches, applies the included profile and RGB32 patches, and builds the selected ABI. The associated upstream VLC base commit is `3458be162f476ff64b639140b684efa1143ddeea`. Build results need not be byte-identical to the bundled libraries; replacing them requires updating their pinned hashes and repeating the packaging and playback tests. `build-android-experiment.sh` is the patching entry point for an already prepared tree. Full LGPL static relinking and final redistribution obligations must still be audited.
