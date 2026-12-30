# Intro and credits detection — method and validation

VMP finds two things in a video, in the background, the first time it plays:

1. **When the end credits start** — the Up Next card ("Play next episode") appears then,
   instead of four minutes before the end. If a scene follows the credits, a
   **Skip Credits** button jumps to it.
2. **Where the intro is** — a **Skip Intro** button appears during it.

Results are saved per file (`%LOCALAPPDATA%\VLCNext\markers`), including "nothing found",
so a file is analysed once. Manual markers are never replaced.

## How it works (analysis version 6, `IntroCreditsDetector.cs`)

**Credits**
- The real length is read from the file header (no estimates).
- Only the end of the file is read: the last 25 % (at least 2½ minutes, at most
  12 minutes), keyframes only, as 320×180 grey frames streamed from FFmpeg (no temporary
  image files).
- Each frame is scored: *credits* (lines of light text on a mostly dark picture),
  *black* (black or nearly black: fades, the first line of scrolling credits) or *other*.
  Scattered light dots (a starfield) are not text: text forms rows.
- The longest stretch of credits frames near the end (gaps of up to two frames allowed,
  at least 20 seconds) is the credits. Valid stretches under a minute apart are one set of
  credits (name cards, a shot of the title, then the crawl).
- A very dense crawl fills nearly every row, so it counts by its many light/dark steps per
  row instead of by empty rows.
- Stylised titles before the crawl: the start walks back up to 2½ minutes through dim frames
  to the cut from ordinary picture. Not when the credits open on pure black: that is the
  story's own ending, which can be just as dim (a late start is the safe mistake).
- Its start is refined with an accurate pass (4 frames per second) around the rough
  position. Keyframes can be a whole keyframe interval apart (about 10 s in HEVC files), so
  the rough boundaries can be that late: the pass looks 16 s back, and steps back further
  while it still opens on credits. If ordinary picture follows the credits, the start of
  the last stretch of ordinary picture is the post-credits scene (logo cards inside the
  credits do not count, because credits follow them).
- Tesseract OCR (if installed) reads two frames inside the credits for words like
  "Directed by", "Produced by": found raises the confidence, not found lowers it.
- **Band credits (version 6)**: credits that start while the film goes on: a band of text
  over a darkened lower part of the picture (Viruman), a black band with small text under a
  shrunken picture (Im.Game), or a crawl of dim coloured text on black (The Odyssey). A band
  counts only when it lasts at least 30 s and runs straight into the credits or to the end
  of the file; busy scenes pass for a few seconds at most (measured on 4 hours of story from
  8 films). Black just before a band belongs to it. The start is refined with a full decode
  of the 30 s before it, because keyframes over still black are rare and the rough start late.
- Credits over moving pictures (no dark background) are found by OCR alone: ten frames
  across the ending, then a few more reads to narrow the start down to about two seconds.
  Frames are turned into black text on white first, which OCR reads far better.

**Intro**
- Episodes of a show share their intro. The first minutes (up to 10, at most 40 % of the
  file) of this episode and of up to two neighbouring episodes in the same folder are
  reduced to one fingerprint per second: a 64-bit hash of the picture's light/dark
  pattern, its average brightness, and whether it has texture.
- The longest stretch of seconds the episodes share, at any offset up to ±5 minutes, is
  the intro (at least 12 seconds). Cold opens before the intro are therefore handled.
- Featureless seconds (black, flat colour, smooth gradients) prove nothing either way:
  they neither extend nor break a match.
- Fingerprints are cached (`%LOCALAPPDATA%\VLCNext\fingerprints`), so each episode's
  opening is read once. When a new episode appears in the folder, the intro is looked
  for again.
- A film, or a lone episode, gets no intro rather than a guess.

## Validation set (synthetic, known answers)

`make-detectset.ps1` builds six videos with FFmpeg; `truth.json` has the answers:

| Video | Intro | Credits | What it tests |
|---|---|---|---|
| Show, Episode 1 | 0:20–0:50 | 2:50–end (3:35) | 20 s cold open before a shared intro |
| Show, Episode 2 | 0:00–0:30 | 3:00–end (3:40) | intro at the very start |
| Show, Episode 3 | 0:35–1:05 | 3:05–3:45, scene after | 35 s cold open; post-credits scene |
| Film One | none | 4:00–end (5:00) | ordinary scrolling credits |
| Film Two | none | **none** | dark ending with scattered light dots (must not be credits) |
| Film Three | none | 3:20–end (4:05) | credits over moving colour (OCR only) |

`score-detect.ps1` runs the detector (`VMP.exe --analyze`) and compares.

## Results (2026-10-30, Tesseract installed)

**24 of 24 checks within tolerance** (credits ±3 s, intro ±2 s); 1.6–4.9 s per video.

| Video | Intro found | Credits found | Confidence (intro / credits) |
|---|---|---|---|
| Episode 1 | 0:20–0:50 (exact) | 2:50–end (exact) | 0.90 / 0.95 |
| Episode 2 | 0:00–0:30 (exact) | 3:00–end (exact) | 0.90 / 0.95 |
| Episode 3 | 0:35–1:05 (exact) | 3:05–3:45 (exact) | 0.80 / 0.87 |
| Film One | none (correct) | 4:00–end (exact) | – / 0.95 |
| Film Two | none (correct) | none (correct) | – |
| Film Three | none (correct) | 3:22 (+2.4 s) | – / 0.66 |

## Real-world check (2026-10-30): one season, 10 episodes of ~25 min (720p H.264)

The first real run found **nothing**: these episodes end with modern sparse credit cards
(one or two small lines on black), not a screen of scrolling names. Fixes it led to:
sparse cards are credits; "black" means true black (night scenes are dark grey); a card
has almost no dark-grey pixels (a night shot is full of them); the credits are the valid
run nearest the end, and a long dark stretch splits runs; a few seconds of studio logo
after the credits is not a post-credits scene (15 s minimum).

After the fixes, checked frame by frame:

| Episode | Credits start found | Picture goes black / first card |
|---|---|---|
| E01–E05, E07–E10 | 24:35.8, 27:16.3, 20:08.6, 25:40.6, 23:28.3, 23:48.5, 20:31.9, 28:45.8, 24:53.4 | within about 1 s |
| E06 | 23:15.6 | black from ~23:09, first card ~23:20 (long black lead-in) |

**10 of 10 found**, no false positives; 2–21 s per episode (about 20 s when the intro
fingerprints of neighbouring episodes are read the first time). The show has no recurring
intro — each episode opens with a ~10 s TV-MA card and the title over that episode's own
footage — so "no intro" is the correct answer there.

## Real-world check 2 (2026-10-30): a show with a recurring intro, 12 episodes of ~77 min (1080p)

- **Intro: 12 of 12 correct**, 0:00–0:58 in every episode — the studio logo and title
  sequence (character name cards) ending on the show's title card; checked frame by frame
  in two episodes: identical up to 0:56, different from 1:01. ~22 s per episode the first
  time (fingerprints of the openings), cached afterwards.
- **Credits: not found (correctly "can't tell")**: the show has no credits section — the
  story ends on a title card, followed by a next-episode preview with small Korean credit
  text over the footage. No dark background, and the OCR words are English. The player
  falls back to showing Up Next four minutes before the end.

## Real-world check 3 (2026-10-30): a documentary series, 10 episodes of ~26 min (1080p)

Nothing found, correctly: the only shared opening is a 3 s series title card (then each
episode's own title card), too short for Skip Intro; episodes end on two logo cards, no
credits.

## Real-world check 4 (2026-10-30): a film with a post-credits scene (2 h 6 min, 1080p HEVC 10-bit)

- **Post-credits scene: found at 2:05:14.05**, on the cut from the last legal-text card to
  the scene (checked frame by frame). Before the keyframe-lag fix it was 9 s late.
- **Credits start: 1:58:22**, inside the credits. They really begin at ~1:57:18 with
  stylised titles (coloured names over dark animated artwork), which do not score as
  credits; the plain white crawl begins ~1:58:30. For a film this only decides when
  "Skip to scene" appears.
- Synthetic set re-checked after the fix: 24 / 24; the first real season: identical.

## Real-world check 5 (2026-11-02): analysis version 5

| Video | Before | Now | Credits really start |
|---|---|---|---|
| Colony (Korean film, dense crawl) | 2:01:19 | 1:58:21 | black at ~1:58:19, first card just after |
| Hope (Korean film, crawl split by a title shot) | 2:36:26 | 2:30:35 | first card ~2:30:31 |
| Iron Man (stylised titles) | 1:58:22 | 1:57:18 | cut at ~1:57:18 |

The "really start" times are from frame sheets at 2–10 s steps. McFarland USA and all 10
episodes of the first real season are unchanged. Synthetic set: 24 / 24. The first attempt at
the dim rule moved one episode 28 s into a night scene, hence the pure-black rule.

## Real-world check 6 (2026-11-02): Korean credits over footage

When everything else finds nothing, the last 2 minutes are read every 6 s with Korean OCR
(`tessdatakor.traineddata` beside VMP; Tesseract still has to be installed). Job titles are
too small to read, so a frame counts when it shows at least 10 Korean words of 2–4 syllables,
and two such frames are needed. Credit frames read 17–25, other frames at most 4.

- Law and the City E01–E04: all found, 54–60 s before the end (E01: names appear between
  4603 and 4609 s, found 4603 s).
- Two English episodes with no credits section: still none. Adds up to about 30 s, once.
- Other languages over footage are still not found (only English and Korean are read).

## What the player does with the results

| Video | At the credits | Intro |
|---|---|---|
| Episode (name like S01E03 / 1x03 / "Episode 3", or in a Season folder) | Up Next card ("Play next") | Skip Intro |
| Episode or film with a scene after the credits | "Skip to scene »", then Up Next once the scene starts | — |
| Film, nothing after the credits | nothing (no next film to go to) | none |

## Limits (honest)

- The set is synthetic. Real shows vary more (credits over busy footage, recaps, "next
  time" previews, intros that change between seasons). It should be checked on a few
  real seasons; manual markers remain the fallback.
- Without Tesseract, credits over moving pictures are not found (dark-background credits
  still are).
- Intros need at least one other episode in the same folder.
- Very short videos (under 1½ minutes) are not analysed; songs and streams never are.

## Real-world check 4 (2026-11-23): 11 films, analysis version 6

Credits start found, compared with version 5 and with the picture checked by eye:

| Film | Version 5 | Version 6 | By eye |
|---|---|---|---|
| Viruman | 2:29:05 (end screen only) | 2:28:13 | band of text from ~2:28:08 |
| Im.Game | none | 2:48:58 | picture shrinks, credits below from ~2:48:55 |
| The Odyssey | none | 2:45:39 | cut to black at 2:45:38, dim blue crawl |
| Colony, Hope, Michael, Regretting You, Sardaar Ji 3, Supergirl, The End of Oak Street, The Uprising | unchanged | unchanged | |

Still missed: Sardaar Ji 3 shows small picture boxes beside the credits for about 2½ minutes
before its plain crawl; that layout is found only from the crawl. A rule for it fired on dark
story scenes for minutes at a time, so it was left out. Synthetic set: 24 of 24.
