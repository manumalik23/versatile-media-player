#!/bin/bash
# Builds the small, LGPL ffmpeg.exe that VMP ships (MSYS2 UCRT64 shell).
# Only what VMP asks FFmpeg to do is included:
#   - read common files: MP4/MOV, MKV/WebM, AVI, MPEG-TS/PS, FLV, WMV/ASF, and audio files
#     with cover art (MP3, FLAC, OGG, WAV, M4A)
#   - decode video: H.264, HEVC, MPEG-4 Part 2, MPEG-1/2, VP8, VP9, AV1 (dav1d), VC-1/WMV,
#     Theora, Sorenson/H.263 (old FLV), and MJPEG/PNG/BMP for embedded cover art
#   - filters: fps, scale, format, lutyuv
#   - write: BMP and raw grey frames to a pipe, PNG images (for OCR)
# Usage: ./build-minimal-ffmpeg.sh /path/to/ffmpeg-source /path/to/output-dir
set -euo pipefail
SRC="$1"
OUT="$2"
export PATH=/ucrt64/bin:$PATH

cd "$SRC"
./configure \
  --arch=x86_64 --target-os=mingw32 \
  --pkg-config-flags=--static --extra-ldflags="-static -static-libgcc" \
  --enable-static --disable-shared --disable-debug --disable-doc --disable-autodetect \
  --disable-everything --disable-network --disable-ffplay --disable-ffprobe \
  --enable-w32threads --enable-zlib --enable-libdav1d \
  --enable-protocol=file,pipe \
  --enable-demuxer=mov,matroska,avi,mpegts,mpegps,flv,asf,mp3,flac,ogg,wav,aac,h264,hevc,m4v,mpegvideo,image2,ivf \
  --enable-decoder=h264,hevc,mpeg4,msmpeg4v1,msmpeg4v2,msmpeg4v3,mpeg1video,mpeg2video,vp8,vp9,libdav1d,vc1,wmv1,wmv2,wmv3,theora,flv,h263,mjpeg,png,bmp,gif \
  --enable-parser=h264,hevc,mpeg4video,mpegvideo,vp8,vp9,av1,vc1,mjpeg,png \
  --enable-filter=fps,scale,format,lutyuv,null,copy,trim,setpts \
  --enable-encoder=bmp,png,rawvideo \
  --enable-muxer=image2,image2pipe,rawvideo,null \
  --enable-swscale

make -j"$(nproc)"
strip ffmpeg.exe
mkdir -p "$OUT"
cp ffmpeg.exe "$OUT/"
ls -l "$OUT/ffmpeg.exe"
