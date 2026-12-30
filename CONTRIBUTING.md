# Contributing to VMP

Thank you for helping. Small, focused changes are the easiest to review.

## Where to start

Open items are in [ROADMAP.md](ROADMAP.md). The "network and websites" section is open for anyone.
If you want to take something big, open an issue first so two people don't build the same thing.

## Getting set up

See "Build from source" in the [README](README.md).

## Rules for changes

**Keep what works**
- Don't rewrite working playback code, or replace LibVLC or LibVLCSharp.
- Don't move to LibVLC 4 or upgrade dependencies without discussing it first.
- Don't change existing keyboard shortcuts. If you add one, update `ShortcutsWindow.xaml.cs`
  and `KEYBOARD-SHORTCUTS.txt`.

**Code**
- Match the code around you: its naming, its comments and its size of method.
- Put new features in their own file or partial class, not in `MainWindow.xaml.cs`.
- Never block the UI thread. Long work is asynchronous and can be cancelled.
- Close any process you start, including when the user cancels or quits.
- Don't hide errors. Show the user a clear message.

**Interface**
- Use the theme brushes (`{DynamicResource Surface}`, `Accent` and so on), never fixed colours,
  except pop-ups that sit over the video.
- The logo and the Play button stay orange (`Brand`), whatever the accent colour.
- Use the `SidebarColumn`, `PanelColumn` and `MainColumn` helpers instead of column numbers,
  because the side panel can move.

**LibVLC traps**
- Nothing can draw on top of the video in the main window. Pop-ups and the video overlay are
  separate windows.
- Never collapse `VideoView` while something may play next. LibVLC opens its own window if you do.
  For songs, shrink it to 1x1 instead.
- A click on the video gives the keyboard to the overlay window. Use `IsPlayerWindowActive()`
  instead of `IsActive`.
- With a debug-output listener attached, rebuilding the engine can crash inside LibVLC 3.

**Website work**
- Keep the original website link in the queue, never the temporary media link.
- Leave direct media links to LibVLC.
- Never bypass DRM, paywalls or logins.

## Testing

- Test your change in the running app, and say what you tested in the pull request.
- Only call something supported after you have tested it.
- Check local file playback still works.
- If you change detection, run `tools/detection` and include the score.
- Automated tests must never send global keystrokes. Post keys only to VMP's own window.

## Licence

By contributing, you agree that your work is licensed under the
[GNU GPL version 3](LICENSE), the same as the project.

New third-party code needs a compatible licence, and an entry in
[THIRD-PARTY-NOTICES.txt](THIRD-PARTY-NOTICES.txt).
