using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

namespace VMP
{
    /// <summary>
    /// Local intro and end-credits detector (analysis version 3).
    ///
    /// Credits: only the end of the file is read (keyframes, small grey frames streamed from
    /// FFmpeg, no temporary images). Each frame is scored for "lines of light text on a dark
    /// background"; the longest such stretch near the end is the credits, refined to about
    /// half a second with a short accurate pass and confirmed with Tesseract OCR when it is
    /// installed. Credits over moving pictures are found by OCR alone.
    ///
    /// Intro: episodes of a show share their intro, so the first minutes of this file are
    /// fingerprinted and matched against neighbouring episodes in the same folder; the
    /// longest stretch they have in common is the intro (cold opens are handled). A film or
    /// a lone episode gets no intro rather than a guess. Fingerprints are cached on disk.
    /// </summary>
    internal static class IntroCreditsDetector
    {
        // Frame size for credits scoring: big enough to see lines of text.
        private const int ScoreWidth = 480;
        private const int ScoreHeight = 270;

        private const double CoarseStepSeconds = 2;
        private const double FineStepSeconds = 0.25;
        private const double MinCreditsSeconds = 20;
        private const double MinPostCreditsSceneSeconds = 15;  // a studio logo is shorter
        private const double MaxCreditsWindowSeconds = 12 * 60;
        private const double MaxCreditsBreakSeconds = 60;
        private const double MaxDimTitlesSeconds = 150;
        private const double KoreanScanSeconds = 120;
        private const double KoreanStepSeconds = 6;
        private const int MinKoreanNames = 10;  // a sign or a stray subtitle has fewer
        private static readonly string KoreanTessdata = Path.Combine(AppContext.BaseDirectory, "tessdata");

        private const double MinIntroSeconds = 12;
        private const double MaxIntroSearchSeconds = 10 * 60;
        private const int MaxIntroShiftSeconds = 5 * 60;
        private const int MatchingBits = 10;  // of 64: same picture despite re-encoding

        private static readonly string[] CreditPhrases =
        {
            "directed by", "written by", "produced by", "executive producer", "co producer",
            "story by", "screenplay by", "based on", "director of photography", "cinematography",
            "production designer", "music by", "edited by", "editor", "casting by",
            "costume designer", "special thanks", "visual effects", "sound design", "sound mixing",
            "starring", "guest starring", "associate producer", "line producer", "original score",
            "original music", "art direction", "makeup", "stunt", "assistant director",
            "in association with", "thanks to", "camera operator", "gaffer", "key grip"
        };

        internal sealed class Result
        {
            /// <summary>Markers to store, also when nothing was found (so it is not re-analysed).</summary>
            public SectionMarkers? Markers { get; init; }
            public string Message { get; init; } = string.Empty;
        }

        public static Result Analyze(string mediaPath, CancellationToken cancellationToken, Action<string>? reportProgress = null)
        {
            void Report(string message) => reportProgress?.Invoke(message);

            string? ffmpeg = FindExecutable("ffmpeg.exe", "ffmpeg");
            if (ffmpeg == null)
                return new Result { Message = "Intro and credits detection needs FFmpeg (ffmpeg.exe beside VMP)." };
            string? tesseract = FindExecutable("tesseract.exe", "tesseract");

            try
            {
                double duration = ProbeDurationSeconds(ffmpeg, mediaPath, cancellationToken);
                if (duration < 90)
                    return new Result { Message = "Too short for intro and credits detection." };

                Report("Looking for the end credits…");
                Detection credits = DetectCredits(ffmpeg, tesseract, mediaPath, duration, cancellationToken, Report);

                Report("Looking for the intro…");
                (Detection intro, int siblings) = DetectIntro(ffmpeg, mediaPath, duration, cancellationToken, Report);

                SectionMarkers markers = MarkerStore.CreateFor(mediaPath, (long)(duration * 1000));
                markers.Source = MarkerSource.Detected;
                markers.AnalysisVersion = SectionMarkers.CurrentAnalysisVersion;
                markers.CreditsChecked = true;
                markers.IntroChecked = true;
                // All videos beside it, as NeedsSectionAnalysis counts them (siblings + 1 made every folder of 4+ videos re-analyse on each play).
                markers.FolderVideoCount = MainWindow.CountVideosBeside(mediaPath);

                if (credits.Found)
                {
                    markers.CreditsStartMs = (long)(credits.Start * 1000);
                    markers.CreditsEndMs = (long)(credits.End * 1000);
                    markers.MainEndMs = markers.CreditsStartMs;
                    markers.CreditsConfidence = credits.Confidence;
                }

                if (intro.Found)
                {
                    markers.IntroStartMs = (long)(intro.Start * 1000);
                    markers.IntroEndMs = (long)(intro.End * 1000);
                    markers.MainStartMs = markers.IntroEndMs;
                    markers.IntroConfidence = intro.Confidence;
                }

                if (markers.HasAnyMarker)
                    markers.MainStartMs ??= 0;
                markers.Confidence = new[] { markers.CreditsConfidence, markers.IntroConfidence }.Max();

                Report("Section analysis complete.");
                return new Result { Markers = markers, Message = Describe(intro, credits, siblings, tesseract != null) };
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                Debug.WriteLine("[VMP.Detector] failed: " + ex);
                return new Result { Message = "Section analysis failed safely: " + TrimMessage(ex.Message) };
            }
        }

        private readonly record struct Detection(bool Found, double Start, double End, double Confidence)
        {
            public static Detection None => new(false, 0, 0, 0);
        }

        private static string Describe(Detection intro, Detection credits, int siblings, bool hasOcr)
        {
            static string T(double s) => TimeSpan.FromSeconds(s).ToString(s >= 3600 ? @"h\:mm\:ss" : @"m\:ss");
            var parts = new List<string>();
            parts.Add(intro.Found
                ? $"intro {T(intro.Start)}–{T(intro.End)}"
                : siblings == 0 ? "no intro (needs another episode in the folder)" : "no intro found");
            parts.Add(credits.Found ? $"credits from {T(credits.Start)}" : "no end credits found");
            return "Analysis: " + string.Join(", ", parts) + (hasOcr ? "." : " (OCR not installed).");
        }

        // ---------------------------------------------------------------- credits

        private enum FrameKind { Other, Black, Credits }

        // Dim: nearly all black with nothing bright, as under stylised titles (faint coloured
        // text and line art). Language-free, and a night scene is too grey to pass.
        // Band: credits in the lower part of the frame while the picture goes on above
        // (common in Indian films); see BandCredits.
        private readonly record struct FrameScore(FrameKind Kind, double Dark, double Edges, bool Dim, bool Band = false);

        private const double MinBandCreditsSeconds = 30;

        private static Detection DetectCredits(string ffmpeg, string? tesseract, string path, double duration,
            CancellationToken token, Action<string> report)
        {
            double window = Math.Min(MaxCreditsWindowSeconds, Math.Max(150, duration * 0.25));
            double windowStart = Math.Max(0, duration - window);

            // 1. Coarse: keyframes only, a frame every two seconds, end of the file only.
            List<byte[]> coarse = ReadGrayFrames(ffmpeg, path, windowStart, duration - windowStart, 1 / CoarseStepSeconds,
                ScoreWidth, ScoreHeight, keyframesOnly: true, token);

            // Some encodings give nothing in keyframes-only mode (HEVC from x265, whose keyframes
            // are not "IDR" frames; AV1 through dav1d). Then decode the window fully: slower,
            // but correct.
            int expected = (int)((duration - windowStart) / CoarseStepSeconds);
            if (coarse.Count < expected / 2)
            {
                report("Reading the end of the video…");
                coarse = ReadGrayFrames(ffmpeg, path, windowStart, duration - windowStart, 1 / CoarseStepSeconds,
                    ScoreWidth, ScoreHeight, keyframesOnly: false, token);
            }
            FrameScore[] scores = coarse.Select(Score).ToArray();
            FrameKind[] kinds = scores.Select(s => s.Kind).ToArray();
            Debug.WriteLine($"[VMP.Detector] {Path.GetFileName(path)} from {windowStart:0}s, every {CoarseStepSeconds}s: " +
                            new string(scores.Select(s => s.Kind == FrameKind.Credits ? 'C' : s.Kind == FrameKind.Black ? 'b' : s.Band ? 'B' : '.').ToArray()));

            (int first, int last, int creditFrames)? run = LongestCreditsRun(kinds);
            if (run is { } r)
            {
                double start = windowStart + r.first * CoarseStepSeconds;
                double end = windowStart + (r.last + 1) * CoarseStepSeconds;

                // 2. Fine: decode every frame around the coarse start for a precise boundary.
                // Credits that began in a band over the last scenes start there instead.
                report("Refining the credits start…");
                int bandFirst = BandCreditsStart(scores, r.first);
                start = bandFirst < r.first
                    ? RefineBandStart(ffmpeg, path, windowStart + bandFirst * CoarseStepSeconds, token)
                    : ExtendOverDimTitles(ffmpeg, path, RefineCreditsStart(ffmpeg, path, start, token), token);

                // More than a few seconds after the credits: a post-credits scene. Find where it
                // starts precisely, so Skip Credits lands on its first frame.
                if (end > duration - 8)
                    end = duration;
                else
                    end = RefineCreditsEnd(ffmpeg, path, end, token);

                // A few seconds of studio logo after the credits are not a scene worth jumping to.
                if (duration - end < MinPostCreditsSceneSeconds)
                    end = duration;

                double confidence = 0.62;
                if ((end - start) >= 40) confidence += 0.08;
                if (r.creditFrames >= 0.85 * (r.last - r.first + 1)) confidence += 0.1;
                if (tesseract != null)
                {
                    report("Reading the credits text…");
                    int hits = OcrHits(ffmpeg, tesseract, path, new[] { start + (end - start) * 0.3, start + (end - start) * 0.65 }, token);
                    confidence += hits > 0 ? 0.15 : -0.1;
                }

                return new Detection(true, start, end, Math.Clamp(confidence, 0, 0.97));
            }

            // 3. Credits in a band under the last scenes, running to the end of the file.
            int bandStart = BandCreditsStart(scores, scores.Length);
            if (bandStart < scores.Length)
            {
                report("Refining the credits start…");
                return new Detection(true,
                    RefineBandStart(ffmpeg, path, windowStart + bandStart * CoarseStepSeconds, token), duration, 0.7);
            }

            // 4. No dark-background credits: credits over moving pictures, found by reading them.
            if (tesseract == null)
                return Detection.None;

            report("Reading the ending for credits text…");
            double ocrWindow = Math.Min(window, Math.Max(90, duration * 0.15));
            double ocrStart = duration - ocrWindow;
            var times = Enumerable.Range(0, 10).Select(i => ocrStart + ocrWindow * (i + 0.5) / 10).ToArray();
            int[] hitsAt = times.Select(t => OcrHits(ffmpeg, tesseract, path, new[] { t }, token)).ToArray();

            // The credits run to the end: the earliest sample from which most samples read as credits.
            for (int i = 0; i < times.Length - 2; i++)
            {
                int remaining = times.Length - i;
                int hits = hitsAt.Skip(i).Count(h => h > 0);
                if (hitsAt[i] > 0 && hits >= Math.Max(3, (int)Math.Ceiling(remaining * 0.7)))
                {
                    // Narrow the boundary down to about two seconds with a few more reads.
                    double lo = i == 0 ? ocrStart : times[i - 1], hi = times[i];
                    while (hi - lo > 2)
                    {
                        double mid = (lo + hi) / 2;
                        if (OcrHits(ffmpeg, tesseract, path, new[] { mid }, token) > 0) hi = mid;
                        else lo = mid;
                    }

                    // The first readable credit line appears a moment after the credits begin.
                    return new Detection(true, Math.Max(ocrStart, lo - 1), duration, 0.66);
                }
            }

            // 5. Korean credits run briefly over the next-episode preview, so read the last
            // minutes closely. Tiny job titles do not survive OCR; rows of names do.
            if (!File.Exists(Path.Combine(KoreanTessdata, "kor.traineddata")))
                return Detection.None;

            report("Reading the ending for Korean credits…");
            double[] closeTimes = Enumerable.Range(0, (int)(KoreanScanSeconds / KoreanStepSeconds))
                .Select(i => duration - KoreanScanSeconds + i * KoreanStepSeconds).ToArray();
            bool[] names = closeTimes.Select(t => OcrHits(ffmpeg, tesseract, path, new[] { t }, token, korean: true) > 0).ToArray();
            int firstNames = Array.IndexOf(names, true);
            return names.Count(n => n) >= 2
                ? new Detection(true, closeTimes[firstNames] - KoreanStepSeconds, duration, 0.66)
                : Detection.None;
        }

        // Light text in rows on a mostly dark picture; black frames are neutral. Covers both
        // full screens of scrolling names and modern sparse credit cards (one or two small
        // lines on black).
        private static FrameScore Score(byte[] gray)
        {
            int w = ScoreWidth, h = ScoreHeight;
            int dark = 0, black = 0, mid = 0, bright = 0, edges = 0, textRows = 0, emptyRows = 0;
            for (int y = 0; y < h; y++)
            {
                int rowEdges = 0;
                int offset = y * w;
                for (int x = 0; x < w; x++)
                {
                    byte v = gray[offset + x];
                    if (v < 20) black++;
                    else if (v < 80) mid++;
                    if (v < 45) dark++;
                    else if (v > 165) bright++;
                    if (x > 0 && Math.Abs(v - gray[offset + x - 1]) > 50)
                        rowEdges++;
                }

                edges += rowEdges;
                if (rowEdges >= 4) textRows++;
                else if (rowEdges == 0) emptyRows++;
            }

            double pixels = w * h;
            double darkRatio = dark / pixels, blackRatio = black / pixels, brightRatio = bright / pixels, midRatio = mid / pixels;
            double edgeDensity = edges / pixels, emptyRowRatio = emptyRows / (double)h;

            // Black (a fade, or scrolling credits about to appear): neutral, so it neither
            // starts nor breaks a run of credits. Credits sit on true black; a night scene is
            // dark grey with grain, which is why "black" means pixel values under 20.
            bool dim = darkRatio >= 0.9 && blackRatio >= 0.8 && brightRatio < 0.01;
            if (blackRatio >= 0.98 && brightRatio < 0.03 && textRows < 2)
                return new FrameScore(FrameKind.Black, darkRatio, edgeDensity, dim);

            // Text forms lines: a few bands of rows with many light/dark steps each, and empty
            // rows between them. Scattered dots (a starfield) touch nearly every row; a lamp in
            // a dark room gives only two steps per row.
            // A credit card is true black plus crisp text, with hardly any dark-grey pixels; a
            // night scene is full of them (gradients, grain, faces in shadow).
            double stepsPerTextRow = edges / Math.Max(1.0, textRows);
            bool sparse = emptyRowRatio >= 0.85;
            // A dense crawl fills nearly every row, but with far more steps per row than dots.
            bool denseCrawl = blackRatio >= 0.85 && stepsPerTextRow >= 20;
            bool credits = darkRatio >= 0.7 && blackRatio >= (sparse ? 0.93 : 0.6) && brightRatio <= 0.25 &&
                           midRatio <= (sparse ? 0.02 : 0.08) &&
                           textRows >= 2 && (emptyRowRatio >= 0.3 || denseCrawl) && stepsPerTextRow >= 6;
            return new FrameScore(credits ? FrameKind.Credits : FrameKind.Other, darkRatio, edgeDensity, dim,
                !credits && BandCredits(gray));
        }

        // Credits in a band across the bottom while the film's last scenes play above. Two
        // layouts, measured on real films (Viruman, Im.Game): many rows of text over a band
        // darker than the picture above it, or a black band with small faint text under a
        // shrunken picture. Busy scenes pass now and then for a few seconds, never for
        // half a minute, so callers need a long run (MinBandCreditsSeconds).
        private static bool BandCredits(byte[] gray)
        {
            int w = ScoreWidth, h = ScoreHeight;

            // 1. Text over a darkened band: from 55 % of the height down.
            int y0 = (int)(h * 0.55);
            int textRows = 0, dark = 0, bright = 0;
            var band = new int[256];
            for (int y = y0; y < h; y++)
            {
                int steps = 0, offset = y * w;
                for (int x = 0; x < w; x++)
                {
                    byte v = gray[offset + x];
                    band[v]++;
                    if (v < 45) dark++;
                    else if (v > 165) bright++;
                    if (x > 0 && Math.Abs(v - gray[offset + x - 1]) > 60) steps++;
                }
                if (steps >= 8) textRows++;
            }
            double bandPixels = (h - y0) * (double)w;
            if (textRows >= 40 && dark / bandPixels >= 0.35 && bright / bandPixels <= 0.2 &&
                Median(band) <= Median(gray, 0, h / 2) - 8)
                return true;

            // 2. Black band with faint text under the picture: the bottom quarter.
            int y1 = (int)(h * 0.75);
            int black = 0, faintRows = 0;
            for (int y = y1; y < h; y++)
            {
                int steps = 0, offset = y * w;
                for (int x = 0; x < w; x++)
                {
                    byte v = gray[offset + x];
                    if (v < 20) black++;
                    if (x > 0 && Math.Abs(v - gray[offset + x - 1]) > 25) steps++;
                }
                if (steps >= 4) faintRows++;
            }
            if (black / ((h - y1) * (double)w) >= 0.75 && faintRows >= 3 &&
                Median(gray, (int)(h * 0.15), (int)(h * 0.6)) >= 25)
                return true;

            // 3. A crawl of dim coloured text on black (The Odyssey): too faint for the
            // credits test, but rows of small steps with empty rows between them.
            black = 0;
            faintRows = 0;
            int brightAll = 0, emptyRows = 0;
            for (int y = 0; y < h; y++)
            {
                int steps = 0, offset = y * w;
                for (int x = 0; x < w; x++)
                {
                    byte v = gray[offset + x];
                    if (v < 20) black++;
                    else if (v > 165) brightAll++;
                    if (x > 0 && Math.Abs(v - gray[offset + x - 1]) > 20) steps++;
                }
                if (steps >= 6) faintRows++;
                else if (steps == 0) emptyRows++;
            }
            double pixels = w * (double)h;
            return black / pixels >= 0.85 && brightAll / pixels < 0.01 && faintRows >= 8 && emptyRows >= 0.3 * h;
        }

        private static int Median(byte[] gray, int fromRow, int toRow)
        {
            var histogram = new int[256];
            for (int i = fromRow * ScoreWidth; i < toRow * ScoreWidth; i++)
                histogram[gray[i]]++;
            return Median(histogram);
        }

        private static int Median(int[] histogram)
        {
            int half = histogram.Sum() / 2, seen = 0;
            for (int v = 0; v < histogram.Length; v++)
                if ((seen += histogram[v]) > half)
                    return v;
            return 255;
        }

        // Walks back from frame `end` over band credits (credits and black frames count too,
        // ordinary picture only in gaps of up to three frames). Returns the first band frame
        // when the band lasted long enough and filled most of the stretch, otherwise `end`.
        private static int BandCreditsStart(FrameScore[] scores, int end)
        {
            const int maxGap = 3;
            int first = end, bandFrames = 0, gap = 0;
            for (int i = end - 1; i >= 0 && gap <= maxGap; i--)
            {
                if (scores[i].Band || scores[i].Kind == FrameKind.Credits)
                {
                    if (scores[i].Band) bandFrames++;
                    first = i;
                    gap = 0;
                }
                else if (scores[i].Kind != FrameKind.Black)
                {
                    gap++;
                }
            }

            int span = end - first;
            if (bandFrames * CoarseStepSeconds < MinBandCreditsSeconds || bandFrames < 0.6 * span)
                return end;

            // Black just before belongs to the credits: sparse name cards too small to score, after the cut to black.
            for (int k = 0; k < MaxDimTitlesSeconds / CoarseStepSeconds && first > 0 && scores[first - 1].Kind == FrameKind.Black; k++)
                first--;
            return first;
        }

        // The credits are the last block of text before the end: of the runs of credits frames
        // (gaps of up to two other frames; black allowed, but a long black stretch ends a run),
        // the valid one that ends nearest the end of the file. A long dark scene earlier on
        // must not win just by being longer. A valid run soon after the previous one continues
        // it: name cards, a shot of the title, then the crawl are one set of credits.
        // shortcut: a stinger under a minute with 20 s of credits after it loses "Skip to scene";
        // upgrade by telling picture from cards if such a film turns up.
        private static (int first, int last, int creditFrames)? LongestCreditsRun(FrameKind[] kinds)
        {
            const int maxGap = 2, maxBlack = 5;
            int maxBreak = (int)(MaxCreditsBreakSeconds / CoarseStepSeconds);
            (int first, int last, int creditFrames)? best = null;
            int i = 0;
            while (i < kinds.Length)
            {
                if (kinds[i] != FrameKind.Credits)
                {
                    i++;
                    continue;
                }

                int first = i, last = i, credits = 0, gap = 0, blackRun = 0;
                for (int j = i; j < kinds.Length; j++)
                {
                    if (kinds[j] == FrameKind.Other)
                    {
                        if (++gap > maxGap) break;
                        continue;
                    }

                    if (kinds[j] == FrameKind.Black)
                    {
                        if (++blackRun > maxBlack) break;
                        continue;
                    }

                    gap = 0;
                    blackRun = 0;
                    last = j;
                    credits++;
                }

                // A few black frames just before the text belong to the credits (the fade).
                for (int k = 0; k < maxBlack && first > 0 && kinds[first - 1] == FrameKind.Black; k++)
                    first--;

                int length = last - first + 1;
                if (length * CoarseStepSeconds >= MinCreditsSeconds && credits >= 0.6 * length)
                    best = best is { } b && first - b.last <= maxBreak
                        ? (b.first, last, b.creditFrames + credits)
                        : (first, last, credits);   // later valid runs replace earlier ones

                i = last + 1;
            }

            return best;
        }

        // Keyframes make the rough start late, never early, and by a lot over still black (few keyframes
        // there, so the last story frame repeats). Decode the half minute before it fully and walk back
        // over black and band frames to the last ordinary picture.
        private static double RefineBandStart(string ffmpeg, string path, double coarseStart, CancellationToken token)
        {
            const double lookBack = 30, step = 0.5;
            const int maxGap = 2;
            double from = Math.Max(0, coarseStart - lookBack);
            List<byte[]> frames = ReadGrayFrames(ffmpeg, path, from, coarseStart - from + 1, 1 / step,
                ScoreWidth, ScoreHeight, keyframesOnly: false, token);
            int first = frames.Count;
            for (int i = frames.Count - 1, gap = 0; i >= 0 && gap <= maxGap; i--)
            {
                FrameScore score = Score(frames[i]);
                if (score.Kind != FrameKind.Other || score.Band) { first = i; gap = 0; }
                else gap++;
            }

            return Math.Min(coarseStart, from + first * step);
        }

        // band: band credits (see BandCredits) count as credits.
        private static double RefineCreditsStart(string ffmpeg, string path, double coarseStart, CancellationToken token,
            bool band = false)
        {
            // Keyframe timing can be off by a whole keyframe interval (about 10 s in HEVC files),
            // mostly late, so look well before it. If the window opens on credits already, the
            // credits began earlier still: step back.
            double from = Math.Max(0, coarseStart - 16);
            double earliest = coarseStart;
            for (int attempt = 0; attempt < 4; attempt++)
            {
                List<byte[]> frames = ReadGrayFrames(ffmpeg, path, from, 26, 1 / FineStepSeconds,
                    ScoreWidth, ScoreHeight, keyframesOnly: false, token);
                FrameKind[] kinds = frames.Select(f => Score(f))
                    .Select(s => band && s.Band ? FrameKind.Credits : s.Kind).ToArray();
                Debug.WriteLine($"[VMP.Detector] fine start from {from:0.0}s, every {FineStepSeconds}s: " +
                                new string(kinds.Select(k => k == FrameKind.Credits ? 'C' : k == FrameKind.Black ? 'b' : '.').ToArray()));

                // First frame from which the next second is all credits or black, with text within
                // six seconds (scrolling credits start on a black screen while the names roll in).
                int second = (int)(1 / FineStepSeconds);
                int found = -1;
                for (int i = 0; i + second <= kinds.Length; i++)
                {
                    if (kinds.Skip(i).Take(second).All(k => k != FrameKind.Other) &&
                        kinds.Skip(i).Take(second * 6).Any(k => k == FrameKind.Credits))
                    {
                        found = i;
                        break;
                    }
                }

                if (found < 0)
                    break;
                if (found > 0 || from <= 0)
                    return from + found * FineStepSeconds;
                earliest = from;
                from = Math.Max(0, from - 24);
            }

            return earliest;
        }

        // Stylised opening titles do not score as credits, but the picture before the crawl stays
        // dim: walk back through it to the cut from ordinary picture. Credits that open on pure
        // black follow the story's own ending, which may be just as dark (a night scene), so
        // those stay put: better a late start than Up Next over the last scene.
        private static double ExtendOverDimTitles(string ffmpeg, string path, double start, CancellationToken token)
        {
            const int maxGap = 2, pureBlack = 24;
            double from = Math.Max(0, start - MaxDimTitlesSeconds);
            List<byte[]> frames = ReadGrayFrames(ffmpeg, path, from, start - from + 1, 1 / CoarseStepSeconds,
                ScoreWidth, ScoreHeight, keyframesOnly: false, token);
            if (frames.Count == 0 || frames[^1].Max() < pureBlack)
                return start;

            int first = frames.Count, gap = 0;
            for (int i = frames.Count - 1; i >= 0 && gap <= maxGap; i--)
            {
                if (Score(frames[i]).Dim)
                {
                    first = i;
                    gap = 0;
                }
                else
                {
                    gap++;
                }
            }

            return first < frames.Count ? from + first * CoarseStepSeconds : start;
        }

        private static double RefineCreditsEnd(string ffmpeg, string path, double coarseEnd, CancellationToken token)
        {
            // Like the start, the coarse end can be a keyframe interval late.
            double from = Math.Max(0, coarseEnd - 16);
            List<byte[]> frames = ReadGrayFrames(ffmpeg, path, from, 24, 1 / FineStepSeconds,
                ScoreWidth, ScoreHeight, keyframesOnly: false, token);
            FrameKind[] kinds = frames.Select(f => Score(f).Kind).ToArray();
            Debug.WriteLine($"[VMP.Detector] fine end from {from:0.0}s, every {FineStepSeconds}s: " +
                            new string(kinds.Select(k => k == FrameKind.Credits ? 'C' : k == FrameKind.Black ? 'b' : '.').ToArray()));

            // The scene starts where the last stretch of ordinary picture begins (logo cards
            // inside the credits are ordinary picture too, but credits follow them).
            int second = (int)(1 / FineStepSeconds);
            int lastCredits = Array.FindLastIndex(kinds, k => k != FrameKind.Other);
            int scene = lastCredits + 1;
            if (lastCredits >= 0 && scene + second <= kinds.Length && kinds.Take(scene).Any(k => k == FrameKind.Credits))
                return from + scene * FineStepSeconds;

            return coarseEnd;
        }

        private static int OcrHits(string ffmpeg, string tesseract, string path, IEnumerable<double> times, CancellationToken token,
            bool korean = false)
        {
            int hits = 0;
            string folder = Path.Combine(Path.GetTempPath(), "VMP-ocr-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
            try
            {
                int n = 0;
                foreach (double t in times)
                {
                    token.ThrowIfCancellationRequested();
                    string png = Path.Combine(folder, $"f{n++}.png");
                    // Credits are light text: keep only the lightest pixels and invert, giving
                    // OCR black text on white even when the credits run over moving pictures.
                    RunProcess(ffmpeg, token, "-hide_banner", "-loglevel", "error", "-nostdin", "-y",
                        "-ss", Seconds(t), "-i", path, "-map", "0:V:0", "-frames:v", "1",
                        "-vf", "scale=1280:-2,format=gray,lutyuv=y='if(gt(val,190),0,255)'", png);
                    if (!File.Exists(png))
                        continue;
                    if (korean
                        ? KoreanNames(RunProcess(tesseract, token, png, "stdout", "--tessdata-dir", KoreanTessdata, "-l", "kor", "--psm", "6").Output) >= MinKoreanNames
                        : CreditTextScore(RunProcess(tesseract, token, png, "stdout", "--psm", "6").Output) > 0)
                        hits++;
                }
            }
            finally
            {
                try { Directory.Delete(folder, recursive: true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
            }

            return hits;
        }

        private static int CreditTextScore(string text)
        {
            string normal = Regex.Replace(Regex.Replace(text.ToLowerInvariant(), @"[^a-z0-9]+", " "), @"\s+", " ");
            return CreditPhrases.Count(phrase => normal.Contains(phrase, StringComparison.Ordinal));
        }

        private static int KoreanNames(string text) => Regex.Count(text, @"(?<![가-힣])[가-힣]{2,4}(?![가-힣])");

        // ---------------------------------------------------------------- intro

        private static (Detection Intro, int Siblings) DetectIntro(string ffmpeg, string path, double duration,
            CancellationToken token, Action<string> report)
        {
            List<string> siblings = NeighbourEpisodes(path);
            if (siblings.Count == 0)
                return (Detection.None, 0);

            double span = Math.Min(MaxIntroSearchSeconds, duration * 0.4);
            Fingerprint mine = GetFingerprint(ffmpeg, path, span, token);

            Detection best = Detection.None;
            int agreeing = 0;
            foreach (string other in siblings)
            {
                token.ThrowIfCancellationRequested();
                report($"Comparing with {Path.GetFileNameWithoutExtension(other)}…");
                Fingerprint theirs = GetFingerprint(ffmpeg, other, span, token);
                (int start, int length) = LongestSharedStretch(mine, theirs);
                if (length < MinIntroSeconds)
                    continue;

                agreeing++;
                if (length > best.End - best.Start)
                    best = new Detection(true, start, start + length, 0);
            }

            if (!best.Found)
                return (Detection.None, siblings.Count);

            double confidence = Math.Min(0.95, 0.7 + 0.1 * (agreeing - 1) + (best.End - best.Start >= 25 ? 0.1 : 0));
            return (best with { Confidence = confidence }, siblings.Count);
        }

        // The episodes just before and after this one in the folder (natural order).
        private static List<string> NeighbourEpisodes(string path)
        {
            try
            {
                string? folder = Path.GetDirectoryName(path);
                if (folder == null)
                    return new List<string>();

                List<string> videos = Directory.EnumerateFiles(folder)
                    .Where(MediaLibrary.IsVideo)
                    .OrderBy(file => Path.GetFileName(file), MainWindow.NaturalStringComparer.Instance)
                    .ToList();
                int index = videos.FindIndex(file => string.Equals(file, path, StringComparison.OrdinalIgnoreCase));
                if (index < 0)
                    return new List<string>();

                return new[] { index + 1, index - 1, index + 2 }
                    .Where(i => i >= 0 && i < videos.Count)
                    .Select(i => videos[i])
                    .Take(2)
                    .ToList();
            }
            catch (Exception ex)
            {
                Debug.WriteLine("[VMP.Detector] no neighbour episodes: " + ex.Message);
                return new List<string>();
            }
        }

        /// <summary>
        /// Per second: a 64-bit hash of the picture's light/dark pattern, its average
        /// brightness (pattern alone confuses smooth gradients of different colours), and
        /// whether it has any detail (black or flat pictures never count as a match).
        /// </summary>
        private sealed record Fingerprint(ulong[] Hashes, byte[] Brightness, bool[] Detailed);

        private const int MatchingBrightness = 12;

        // Longest run of seconds where both files show the same pictures at some fixed offset
        // (one mismatching second tolerated). Featureless seconds (black, flat) never match.
        private static (int Start, int Length) LongestSharedStretch(Fingerprint a, Fingerprint b)
        {
            int bestStart = 0, bestLength = 0;
            for (int shift = -MaxIntroShiftSeconds; shift <= MaxIntroShiftSeconds; shift++)
            {
                int runStart = -1, misses = 0, lastHit = -1;
                for (int t = 0; t < a.Hashes.Length; t++)
                {
                    int u = t + shift;
                    if (u < 0 || u >= b.Hashes.Length)
                        continue;

                    // Featureless seconds (black, flat, smooth gradients) prove nothing either
                    // way: they neither extend nor break a run.
                    if (!a.Detailed[t] || !b.Detailed[u])
                        continue;

                    bool same = BitOperations.PopCount(a.Hashes[t] ^ b.Hashes[u]) <= MatchingBits &&
                                Math.Abs(a.Brightness[t] - b.Brightness[u]) <= MatchingBrightness;
                    if (same)
                    {
                        if (runStart < 0) runStart = t;
                        lastHit = t;
                        misses = 0;
                    }
                    else if (runStart >= 0 && ++misses > 1)
                    {
                        Consider(runStart, lastHit);
                        runStart = -1;
                        misses = 0;
                    }
                }

                if (runStart >= 0)
                    Consider(runStart, lastHit);
            }

            return (bestStart, bestLength);

            void Consider(int start, int last)
            {
                int length = last - start + 1;
                if (length > bestLength)
                {
                    bestLength = length;
                    bestStart = start;
                }
            }
        }

        private static Fingerprint GetFingerprint(string ffmpeg, string path, double seconds, CancellationToken token)
        {
            string? cache = FingerprintCacheFile(path, seconds);
            if (cache != null && File.Exists(cache))
            {
                try
                {
                    byte[] data = File.ReadAllBytes(cache);
                    int count = data.Length / 10;
                    var cached = new Fingerprint(new ulong[count], new byte[count], new bool[count]);
                    for (int i = 0; i < count; i++)
                    {
                        cached.Hashes[i] = BitConverter.ToUInt64(data, i * 10);
                        cached.Brightness[i] = data[i * 10 + 8];
                        cached.Detailed[i] = data[i * 10 + 9] != 0;
                    }
                    return cached;
                }
                catch (IOException ex)
                {
                    Debug.WriteLine("[VMP.Detector] fingerprint cache unreadable: " + ex.Message);
                }
            }

            // 9x8 grey thumbnails, one per second: a difference hash per second.
            List<byte[]> frames = ReadGrayFrames(ffmpeg, path, 0, seconds, 1, 9, 8, keyframesOnly: false, token);
            var result = new Fingerprint(new ulong[frames.Count], new byte[frames.Count], new bool[frames.Count]);
            for (int i = 0; i < frames.Count; i++)
            {
                byte[] f = frames[i];
                ulong hash = 0;
                int bit = 0;
                for (int y = 0; y < 8; y++)
                    for (int x = 0; x < 8; x++, bit++)
                        if (f[y * 9 + x] > f[y * 9 + x + 1])
                            hash |= 1UL << bit;

                // Texture: second differences are near zero on smooth gradients and flat
                // pictures, high on real detail.
                double texture = 0;
                for (int y = 0; y < 8; y++)
                    for (int x = 1; x < 8; x++)
                        texture += Math.Abs(f[y * 9 + x - 1] - 2 * f[y * 9 + x] + f[y * 9 + x + 1]);
                texture /= 8 * 7;

                result.Hashes[i] = hash;
                result.Brightness[i] = (byte)Math.Round(f.Average(v => (double)v));
                result.Detailed[i] = texture >= 6;
            }

            if (cache != null)
            {
                try
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(cache)!);
                    var data = new byte[frames.Count * 10];
                    for (int i = 0; i < frames.Count; i++)
                    {
                        BitConverter.GetBytes(result.Hashes[i]).CopyTo(data, i * 10);
                        data[i * 10 + 8] = result.Brightness[i];
                        data[i * 10 + 9] = result.Detailed[i] ? (byte)1 : (byte)0;
                    }
                    File.WriteAllBytes(cache, data);
                }
                catch (IOException ex)
                {
                    Debug.WriteLine("[VMP.Detector] fingerprint not cached: " + ex.Message);
                }
            }

            return result;
        }

        private static string? FingerprintCacheFile(string path, double seconds)
        {
            try
            {
                var info = new FileInfo(path);
                string key = $"v3|{Path.GetFullPath(path).ToLowerInvariant()}|{info.Length}|{info.LastWriteTimeUtc.Ticks}|{(int)seconds}";
                string name = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(key)))[..32];
                return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "VLCNext", "fingerprints", name + ".bin");
            }
            catch (Exception ex)
            {
                Debug.WriteLine("[VMP.Detector] no fingerprint cache key: " + ex.Message);
                return null;
            }
        }

        // ---------------------------------------------------------------- FFmpeg

        private static double ProbeDurationSeconds(string ffmpeg, string path, CancellationToken token)
        {
            // "ffmpeg -i file" prints the container header (and exits with an error: no output).
            string header = RunProcess(ffmpeg, token, "-hide_banner", "-nostdin", "-i", path).Error;
            Match m = Regex.Match(header, @"Duration:\s*(\d+):(\d+):(\d+(?:\.\d+)?)");
            if (!m.Success)
                throw new InvalidOperationException("Could not read the video length.");

            return int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture) * 3600 +
                   int.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture) * 60 +
                   double.Parse(m.Groups[3].Value, CultureInfo.InvariantCulture);
        }

        private static readonly TimeSpan ProcessTimeout = TimeSpan.FromMinutes(2);
        private static readonly TimeSpan ExitGraceTimeout = TimeSpan.FromSeconds(5);

        // Grey frames of width x height at the given rate, streamed (no files). Frame i is at
        // start + i / fps. keyframesOnly decodes only keyframes: far faster, about a second rough.
        private static List<byte[]> ReadGrayFrames(string ffmpeg, string path, double start, double length, double fps,
            int width, int height, bool keyframesOnly, CancellationToken token)
        {
            var info = new ProcessStartInfo
            {
                FileName = ffmpeg,
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            };
            var args = new List<string> { "-hide_banner", "-loglevel", "error", "-nostdin" };
            if (keyframesOnly)
                args.AddRange(new[] { "-skip_frame", "nokey" });
            args.AddRange(new[]
            {
                "-ss", Seconds(start), "-t", Seconds(length), "-i", path, "-map", "0:V:0", "-an", "-sn",
                "-vf", $"fps={fps.ToString(CultureInfo.InvariantCulture)},scale={width}:{height}:flags=area,format=gray",
                "-f", "rawvideo", "-pix_fmt", "gray", "-"
            });
            foreach (string arg in args)
                info.ArgumentList.Add(arg);

            var frames = new List<byte[]>();
            using Process process = Process.Start(info) ?? throw new InvalidOperationException("FFmpeg could not be started.");
            LowerPriority(process);
            var errors = process.StandardError.ReadToEndAsync();
            using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(token);
            timeoutCts.CancelAfter(ProcessTimeout);
            using var registration = timeoutCts.Token.Register(() => TryKill(process));

            Stream output = process.StandardOutput.BaseStream;
            int frameSize = width * height;
            while (true)
            {
                var frame = new byte[frameSize];
                int read = 0;
                while (read < frameSize)
                {
                    int n = output.Read(frame, read, frameSize - read);
                    if (n == 0) break;
                    read += n;
                }

                if (read < frameSize)
                    break;
                frames.Add(frame);
            }

            if (!process.WaitForExit((int)ExitGraceTimeout.TotalMilliseconds))
            {
                TryKill(process);
                token.ThrowIfCancellationRequested();
                throw new TimeoutException("FFmpeg timed out while reading frames.");
            }

            token.ThrowIfCancellationRequested();
            if (timeoutCts.IsCancellationRequested)
                throw new TimeoutException("FFmpeg timed out while reading frames.");

            if (process.ExitCode != 0 && frames.Count == 0)
            {
                string errorText = errors.Wait(ExitGraceTimeout) ? errors.Result : string.Empty;
                throw new InvalidOperationException("FFmpeg could not read this file: " + TrimMessage(errorText));
            }
            return frames;
        }

        // Analysis and thumbnails share the CPU with video decoding: never let them make playback stutter.
        internal static void LowerPriority(Process process)
        {
            try { process.PriorityClass = ProcessPriorityClass.BelowNormal; }
            catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception) { }  // already exited
        }

        private static void TryKill(Process process)
        {
            try
            {
                if (!process.HasExited)
                    process.Kill(entireProcessTree: true);
            }
            catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception)
            {
                // Already exited or inaccessible.
            }
        }

        private static (string Output, string Error) RunProcess(string exe, CancellationToken token, params string[] args)
        {
            var info = new ProcessStartInfo
            {
                FileName = exe,
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                StandardOutputEncoding = Encoding.UTF8  // Tesseract writes UTF-8, whatever the console uses
            };
            foreach (string arg in args)
                info.ArgumentList.Add(arg);

            using Process process = Process.Start(info) ?? throw new InvalidOperationException($"{Path.GetFileName(exe)} could not be started.");
            LowerPriority(process);
            using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(token);
            timeoutCts.CancelAfter(ProcessTimeout);
            using var registration = timeoutCts.Token.Register(() => TryKill(process));
            var output = process.StandardOutput.ReadToEndAsync();
            var error = process.StandardError.ReadToEndAsync();
            if (!process.WaitForExit((int)ProcessTimeout.TotalMilliseconds))
            {
                TryKill(process);
                token.ThrowIfCancellationRequested();
                throw new TimeoutException($"{Path.GetFileName(exe)} timed out.");
            }
            token.ThrowIfCancellationRequested();
            if (timeoutCts.IsCancellationRequested)
                throw new TimeoutException($"{Path.GetFileName(exe)} timed out.");
            Task.WhenAll(output, error).Wait(ExitGraceTimeout);
            return (
                output.IsCompletedSuccessfully ? output.Result : string.Empty,
                error.IsCompletedSuccessfully ? error.Result : string.Empty);
        }

        private static string Seconds(double seconds) => Math.Max(0, seconds).ToString("0.###", CultureInfo.InvariantCulture);

        private static string TrimMessage(string message)
        {
            string oneLine = Regex.Replace(message ?? string.Empty, @"\s+", " ").Trim();
            return oneLine.Length > 220 ? oneLine[..220] + "…" : oneLine;
        }

        // Also used by FrameGrabber (thumbnails, seek previews).
        internal static string? FindExecutable(string exeName, string commandName)
        {
            // 1. Beside VMP.
            string besideApp = Path.Combine(AppContext.BaseDirectory, exeName);
            if (File.Exists(besideApp))
                return besideApp;

            // 2. Tesseract: an explicit TESSERACT_EXE, then the usual install folders.
            if (string.Equals(exeName, "tesseract.exe", StringComparison.OrdinalIgnoreCase))
            {
                string? configured = Environment.GetEnvironmentVariable("TESSERACT_EXE");
                if (!string.IsNullOrWhiteSpace(configured))
                {
                    try
                    {
                        string expanded = Environment.ExpandEnvironmentVariables(configured.Trim().Trim('"'));
                        if (File.Exists(expanded))
                            return expanded;
                    }
                    catch (ArgumentException)
                    {
                        // Malformed override: ignore it.
                    }
                }

                foreach (string candidate in new[]
                         {
                             Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Tesseract-OCR", "tesseract.exe"),
                             Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "Tesseract-OCR", "tesseract.exe"),
                             Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "Tesseract-OCR", "tesseract.exe")
                         })
                {
                    if (File.Exists(candidate))
                        return candidate;
                }
            }

            // 3. PATH.
            foreach (string folder in (Environment.GetEnvironmentVariable("PATH") ?? string.Empty)
                         .Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
            {
                try
                {
                    string candidate = Path.Combine(folder.Trim(), exeName);
                    if (File.Exists(candidate))
                        return candidate;
                    if (!OperatingSystem.IsWindows() && File.Exists(Path.Combine(folder.Trim(), commandName)))
                        return Path.Combine(folder.Trim(), commandName);
                }
                catch (ArgumentException)
                {
                    // Malformed PATH entry.
                }
            }

            return null;
        }
    }
}
