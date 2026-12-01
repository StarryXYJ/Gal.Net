`tone.ogg` is a GalNet-generated 440 Hz sine wave (2 seconds, mono), encoded with LibVLC's Vorbis encoder solely for decoder regression tests. It contains no recorded or third-party audio. The tests copy it to a Unicode filename and verify the new backend's decoding and duration query.

`tone.flac` is a generated 440 Hz sine wave (2 seconds, mono, 8 kHz), encoded with FLAC for decoder seek regression tests. It contains no recorded or third-party audio.
