# Versatile Media Player (VMP)

[![Download VMP for Windows x64](https://img.shields.io/badge/Download_for_Windows_x64-VMP--Setup.exe-FFD64A?style=for-the-badge&labelColor=151923)](https://github.com/manumalik23/versatile-media-player/releases/latest/download/VMP-Setup.exe)

![A film reel made from a lemon slice, with VMP stickers and a strip of film](docs/lemon-reel.jpg)

A modern media player for Windows, built with C#, WPF and .NET 10 on top of the LibVLC 3 engine.

VMP is an independent project. It uses the LibVLC engine but is not affiliated with or endorsed by VideoLAN.

## Features

**Playback**
- Plays what LibVLC plays: local files, folders, drag and drop, and "Open with"
- Seek bar with thumbnail previews, and intro / credits sections shown as coloured stripes
- Queue, bookmarks and chapters in a side panel you can open and close
- Resume where you left off, sleep timer, mini-player and fullscreen
- VLC's default keyboard shortcuts, plus a searchable shortcuts list (F1)

**TV shows**
- Skip Intro for intros shared between episodes, found on your PC by comparing episodes
- An Up Next card when the end credits start
- "Skip to scene" when a scene follows the credits
- Audio, subtitle and delay choices remembered per show

**Subtitles and languages**
- Preferred audio and subtitle languages, chosen automatically
- Delay controls, a sync timeline, and text size and position

**Library**
- Home with Continue Watching; Videos, Music, Playlists and Network pages
- Music by artist, album and genre, with album art
- Network streams, saved stations and M3U import

**Look and feel**
- Light, dark and follow-Windows themes with an accent colour
- Layout profiles and a first-run tour

Detection runs entirely on your PC. Video and frames are not uploaded anywhere.

See [ROADMAP.md](ROADMAP.md) for what is finished and what is planned, and
[CHECKLIST.md](CHECKLIST.md) for the summary.

**Want a feature?** [FUTURE-IDEAS.md](FUTURE-IDEAS.md) lists ideas for later, such as website links and casting. They aren't built yet. Open an issue to tell us which ones you want.

## Download

[Download VMP-Setup.exe](https://github.com/manumalik23/versatile-media-player/releases/latest/download/VMP-Setup.exe) for 64-bit Windows (tested on Windows 11). Open the file and click **Install**. No ZIP extraction or administrator account is needed. The .NET runtime is included.

Setup adds VMP to Start, Open with and Default apps. You can add a desktop shortcut during setup. To choose VMP as your default player, go to **Settings > Apps > Default apps > VMP**. Removing VMP through Installed apps keeps your media library.

**Portable version** — [VMP-win-x64.zip](https://github.com/manumalik23/versatile-media-player/releases/latest/download/VMP-win-x64.zip). Extract the entire folder and run `VMP.exe`. Keep the files together.

VMP is unsigned, so Windows may show a warning. You can check the SHA-256 hash against the [release notes](https://github.com/manumalik23/versatile-media-player/releases/latest).

## Build from source

You need Windows and the [.NET 10 SDK](https://dotnet.microsoft.com/download).

```bash
dotnet build VMP/VMP.csproj
```

`ffmpeg.exe` is not stored in this repository. Without it the app builds and plays normally, but
seek-bar previews, thumbnails, album art and intro / credits detection are off. To turn them on,
put an `ffmpeg.exe` in `VMP/third_party/ffmpeg/`. The small LGPL build we ship comes from
[tools/ffmpeg/build-minimal-ffmpeg.sh](tools/ffmpeg/build-minimal-ffmpeg.sh).

Text-based credits detection also uses [Tesseract OCR](https://github.com/tesseract-ocr/tesseract)
if it is installed. It is optional. `tessdata/kor.traineddata` (Apache-2.0, from
[tessdata_fast](https://github.com/tesseract-ocr/tessdata_fast)) ships with VMP so Tesseract can read Korean credits.

To make the release packages:

```bash
powershell -File tools/publish.ps1
```

```bash
powershell -File tools/publish.ps1 -FrameworkDependent
```

The detection method and its measured results are in
[tools/detection/README.md](tools/detection/README.md).

## Contributing

Contributions are welcome. See [CONTRIBUTING.md](CONTRIBUTING.md). The network and website items
in the roadmap are open for anyone to pick up.

## Support

VMP is free, with no paid version. If you like it, you can
[buy me a coffee on Ko-fi](https://ko-fi.com/shivanshmalik) or
[support it on GitHub Sponsors](https://github.com/sponsors/manumalik23).

## Credits

- **Design:** the interface is adapted from the
  [VLC Redesign](https://www.figma.com/community/file/1691465999134370980) concept by
  **Juxtopposed** ([video](https://youtu.be/ERFeOgqk324)), licensed under
  [CC BY 4.0](https://creativecommons.org/licenses/by/4.0/). The layout, icons, colours and logo
  have been changed. Juxtopposed is not otherwise involved in this project.
- **Engine:** [LibVLC](https://www.videolan.org/vlc/libvlc.html) and
  [LibVLCSharp](https://code.videolan.org/videolan/LibVLCSharp) by VideoLAN.
- **Media tools:** [FFmpeg](https://ffmpeg.org), [dav1d](https://code.videolan.org/videolan/dav1d)
  and [zlib](https://zlib.net).

## Licence

VMP is licensed under the [GNU General Public License, version 3](LICENSE).

The third-party software it includes keeps its own licences, listed in
[THIRD-PARTY-NOTICES.txt](THIRD-PARTY-NOTICES.txt), with the full texts in [licenses](licenses).

VLC and the VLC cone are trademarks of VideoLAN. All other names belong to their owners.
