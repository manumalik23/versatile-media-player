using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using Microsoft.Win32;

namespace VMP
{
    public enum AppTheme
    {
        Dark,
        Light,
        System   // follow Windows' app mode
    }

    /// <summary>
    /// Puts the theme's brushes into the application resources. Every window refers to them
    /// with {DynamicResource …}, so changing the theme or accent repaints at once, without a
    /// restart. Things drawn over the video (on-screen messages, the fullscreen bar) keep
    /// fixed dark colours in both themes.
    /// </summary>
    public static class ThemeManager
    {
        public sealed record Accent(string Name, Color Color);

        /// <summary>Bindable reduced-motion state for XAML triggers (updates when Windows animations toggle).</summary>
        public sealed class MotionSettings : INotifyPropertyChanged
        {
            public bool AnimationsEnabled => !ReducedMotion;
            public event PropertyChangedEventHandler? PropertyChanged;
            internal void Refresh() => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(AnimationsEnabled)));
        }

        public static MotionSettings MotionState { get; } = new();

        /// <summary>True when Windows animations are disabled (Settings › Accessibility › Visual effects).</summary>
        public static bool ReducedMotion => !SystemParameters.ClientAreaAnimation;

        /// <summary>True when Windows High Contrast mode is active.</summary>
        public static bool IsHighContrast => SystemParameters.HighContrast;

        /// <summary>Returns 0 ms when Windows animations are off, otherwise the requested duration.</summary>
        public static Duration AnimationDuration(int milliseconds) =>
            new(ReducedMotion ? TimeSpan.Zero : TimeSpan.FromMilliseconds(milliseconds));

        public static IReadOnlyList<Accent> Accents { get; } = new List<Accent>
        {
            new("Yellow", Color.FromRgb(0xF2, 0xE6, 0xA0)), // VMP soft yellow (Redesign v3); a saved "Orange" falls back to it
            new("Blue", Color.FromRgb(0x3B, 0x82, 0xF6)),
            new("Green", Color.FromRgb(0x10, 0xB9, 0x81)),
            new("Purple", Color.FromRgb(0x8B, 0x5C, 0xF6)),
            new("Pink", Color.FromRgb(0xEC, 0x48, 0x99)),
        };

        // Brush keys. Each XAML colour role maps to one of these.
        private static readonly Dictionary<string, (string Dark, string Light)> Palette = new()
        {
            // Values from mockups\Redesign-v3 (design B): graphite on dark, warm paper on light.
            ["WindowBackground"] = ("#1A1B1E", "#F4F2EC"),
            ["PanelBackground"] = ("#161719", "#EFEDE6"),
            ["Surface"] = ("#232428", "#FFFFFF"),
            ["Control"] = ("#2A2B2F", "#E9E6DE"),
            ["ControlHover"] = ("#34353A", "#DDD9CF"),
            ["Divider"] = ("#2C2D31", "#DDD9CF"),
            ["TextPrimary"] = ("#EDEBE6", "#1A1B1E"),
            ["TextSecondary"] = ("#DAD8D2", "#2A2B2F"),
            ["TextLabel"] = ("#C9C7C1", "#3E3D39"),
            ["TextMuted"] = ("#8B8A86", "#6A6860"),
            ["TextFaint"] = ("#6A6965", "#8E8B82"),
            // The Strip logo: two watched cells and the lit one.
            ["LogoCell"] = ("#4A4A46", "#C9C6BC"),
            ["LogoLit"] = ("#F2E6A0", "#B8930F"),
            // Home show strips: one plain colour per show (no pictures from the internet).
            ["ShowTone0"] = ("#4F7A8F", "#4F7A8F"),
            ["ShowTone1"] = ("#8F7A4F", "#8F7A4F"),
            ["ShowTone2"] = ("#6A5A8F", "#6A5A8F"),
            ["ShowTone3"] = ("#5A7D6A", "#5A7D6A"),
            ["ShowTone4"] = ("#8F5A6A", "#8F5A6A"),
            ["ShowTone5"] = ("#7D6A4F", "#7D6A4F"),
            ["ShowTone6"] = ("#4E7A64", "#4E7A64"),
            ["ShowTone7"] = ("#B0607E", "#B0607E"),
            ["StripBackground"] = ("#0E0F11", "#E4E1D8"),
            // The floating control bar: translucent so the page shows through at the edges.
            ["ControlBarBackground"] = ("#D10E0F11", "#D10E0F11"), // always dark glass: it floats over video
            // Segmented controls (side panel tabs): the strip and the chosen segment.
            ["SegmentBackground"] = ("#0FFFFFFF", "#E9E6DE"),
            ["SegmentActive"] = ("#1FFFFFFF", "#FFFFFF"),
            // Home card chips ("WATCHING · 64%", "WATCHED") and the LIVE tag on saved streams.
            ["ChipWatching"] = ("#F5B544", "#F5B544"),
            ["ChipWatched"] = ("#34D399", "#34D399"),
            ["Live"] = ("#F0525F", "#D93A48"),
            // Seek-bar sections; the same in both themes.
            ["IntroSection"] = ("#38BDF8", "#38BDF8"),
            ["CreditsSection"] = ("#A855F7", "#A855F7"),
        };

        public static bool IsLight { get; private set; }

        private static InterfaceSettings? _current;
        private static bool _listening;
        private static bool _listeningSystemParams;

        public static void Apply(InterfaceSettings settings)
        {
            if (!_listeningSystemParams)
            {
                SystemParameters.StaticPropertyChanged += SystemParameters_StaticPropertyChanged;
                _listeningSystemParams = true;
            }

            if (SystemParameters.HighContrast)
            {
                ApplyHighContrast(settings);
                return;
            }

            IsLight = settings.Theme switch
            {
                AppTheme.Light => true,
                AppTheme.System => WindowsUsesLightApps(),
                _ => false
            };

            ResourceDictionary resources = Application.Current.Resources;
            LoadPalette(resources);

            Accent chosen = Accents.FirstOrDefault(a => a.Name == settings.AccentColor) ?? Accents[0];
            settings.AccentColor = chosen.Name; // an old name ("Orange") becomes the default, so Settings ticks it
            // Soft yellow cannot be read on white: the light theme uses the logo's deeper gold.
            Color gold = Color.FromRgb(0xB8, 0x93, 0x0F);
            Color accent = IsLight && chosen == Accents[0] ? gold : chosen.Color;
            Color surface = (Color)ColorConverter.ConvertFromString(IsLight ? Palette["Surface"].Light : Palette["Surface"].Dark);
            // The VMP yellow for the logo and the Play button, whatever the accent.
            Color brand = IsLight ? gold : Accents[0].Color;
            resources["Brand"] = Freeze(new SolidColorBrush(brand));
            resources["BrandColor"] = brand;
            var brandGradient = new LinearGradientBrush(Mix(brand, Colors.White, 0.1), Mix(brand, Colors.Black, 0.08), 45);
            brandGradient.Freeze();
            resources["BrandGradient"] = brandGradient;
            resources["BrandHover"] = Freeze(new SolidColorBrush(Mix(brand, Colors.White, 0.18)));
            resources["OnBrand"] = Freeze(new SolidColorBrush(Color.FromRgb(0x1A, 0x1B, 0x1E)));
            // Brand as text on a page: the light theme's gold is darkened until it reads (4.5:1).
            Color page = (Color)ColorConverter.ConvertFromString(IsLight ? Palette["PanelBackground"].Light : Palette["PanelBackground"].Dark);
            Color brandText = brand;
            for (double t = 0.05; Contrast(brandText, page) < 4.5 && t <= 1; t += 0.05)
                brandText = Mix(brand, IsLight ? Colors.Black : Colors.White, t);
            resources["BrandText"] = Freeze(new SolidColorBrush(brandText));

            resources["AccentColor"] = accent;
            resources["Accent"] = Freeze(new SolidColorBrush(accent));
            resources["AccentHover"] = Freeze(new SolidColorBrush(Mix(accent, Colors.White, 0.18)));
            resources["AccentPressed"] = Freeze(new SolidColorBrush(Mix(accent, Colors.Black, 0.10)));
            // The played part of the seek bar and the ring around its playhead.
            var accentGradient = new LinearGradientBrush(accent, Mix(accent, Colors.White, 0.35), 0);
            accentGradient.Freeze();
            resources["AccentGradient"] = accentGradient;
            resources["AccentRing"] = Freeze(new SolidColorBrush(Color.FromArgb(0x59, accent.R, accent.G, accent.B)));
            // Selected rows and the playing queue item: a faint wash of the accent.
            resources["AccentSoft"] = Freeze(new SolidColorBrush(Mix(surface, accent, IsLight ? 0.16 : 0.20)));
            // Accent as text: moved toward black or white until it reads (4.5:1) on the selected-row wash.
            Color wash = Mix(surface, accent, IsLight ? 0.16 : 0.20);
            Color text = accent;
            for (double t = 0.05; Contrast(text, wash) < 4.5 && t <= 1; t += 0.05)
                text = Mix(accent, IsLight ? Colors.Black : Colors.White, t);
            resources["AccentText"] = Freeze(new SolidColorBrush(text));
            resources["AccentDim"] = Freeze(new SolidColorBrush(Mix(surface, accent, 0.35)));
            // Text on accent-coloured buttons: dark on light accents, white on deep ones.
            resources["OnAccent"] = Freeze(new SolidColorBrush(Contrast(accent, Color.FromRgb(0x0A, 0x0A, 0x0A)) > Contrast(accent, Colors.White) ? Color.FromRgb(0x0A, 0x0A, 0x0A) : Colors.White));
            // The active sidebar button: a fading wash, a soft glow, and an icon that stands out on the wash.
            var navFill = new LinearGradientBrush(Mix(surface, accent, 0.30), Mix(surface, accent, 0.12), 0);
            navFill.Freeze();
            resources["NavActiveFill"] = navFill;
            var navGlow = new System.Windows.Media.Effects.DropShadowEffect { Color = accent, BlurRadius = 14, ShadowDepth = 0, Opacity = IsLight ? 0.25 : 0.4 };
            navGlow.Freeze();
            resources["NavActiveGlow"] = navGlow;
            resources["NavActiveIcon"] = Freeze(new SolidColorBrush(IsLight ? Mix(accent, Colors.Black, 0.35) : Mix(accent, Colors.White, 0.25)));

            if (settings.Theme == AppTheme.System && !_listening)
            {
                SystemEvents.UserPreferenceChanged += SystemEvents_UserPreferenceChanged;
                _listening = true;
            }

            _current = settings;
        }

        private static void LoadPalette(ResourceDictionary resources)
        {
            foreach ((string key, (string dark, string light)) in Palette)
                resources[key] = Freeze(new SolidColorBrush((Color)ColorConverter.ConvertFromString(IsLight ? light : dark)));
        }

        // Windows High Contrast: map every app brush role onto SystemColors so text, borders and
        // focus states stay readable in every High Contrast theme (Aquatics, Desert, Dusk, Night Sky).
        private static void ApplyHighContrast(InterfaceSettings settings)
        {
            Color window = SystemColors.WindowColor;
            Color text = SystemColors.WindowTextColor;
            Color highlight = SystemColors.HighlightColor;
            Color highlightText = SystemColors.HighlightTextColor;
            Color control = SystemColors.ControlColor;
            Color muted = SystemColors.GrayTextColor;

            IsLight = Contrast(window, Colors.Black) > Contrast(window, Colors.White);

            // Hover, selected and pressed fills carry normal text, so they are only a light wash of the highlight.
            Color wash = Mix(window, highlight, 0.10);

            ResourceDictionary resources = Application.Current.Resources;
            LoadPalette(resources); // roles with no system colour (show tones, chips on dark labels) keep the app's own
            resources["WindowBackground"] = Freeze(new SolidColorBrush(window));
            resources["StripBackground"] = Freeze(new SolidColorBrush(window));
            resources["PanelBackground"] = Freeze(new SolidColorBrush(window));
            resources["Surface"] = Freeze(new SolidColorBrush(window));
            resources["Control"] = Freeze(new SolidColorBrush(control));
            resources["ControlHover"] = Freeze(new SolidColorBrush(wash));
            resources["Divider"] = Freeze(new SolidColorBrush(text));
            resources["TextPrimary"] = Freeze(new SolidColorBrush(text));
            resources["TextSecondary"] = Freeze(new SolidColorBrush(text));
            resources["TextLabel"] = Freeze(new SolidColorBrush(text));
            resources["TextMuted"] = Freeze(new SolidColorBrush(muted));
            resources["TextFaint"] = Freeze(new SolidColorBrush(muted));
            resources["ControlBarBackground"] = Freeze(new SolidColorBrush(window));
            // Used by the control bar and queue drawer when they drop their dark-glass colours (MainWindow.WatchHighContrast).
            resources["CapsuleBorder"] = Freeze(new SolidColorBrush(text));
            resources["CapsulePill"] = Freeze(new SolidColorBrush(control));
            resources["CapsulePillBorder"] = Freeze(new SolidColorBrush(text));
            resources["TimelineRest"] = Freeze(new SolidColorBrush(muted));
            resources["TimelineTick"] = Freeze(new SolidColorBrush(text));
            resources["DrawerBackground"] = Freeze(new SolidColorBrush(window));
            resources["DrawerBorder"] = Freeze(new SolidColorBrush(text));
            resources["BrandText"] = Freeze(new SolidColorBrush(text));
            resources["SegmentBackground"] = Freeze(new SolidColorBrush(control));
            resources["SegmentActive"] = Freeze(new SolidColorBrush(highlight));
            resources["Live"] = Freeze(new SolidColorBrush(highlight));
            resources["IntroSection"] = Freeze(new SolidColorBrush(highlight));
            resources["CreditsSection"] = Freeze(new SolidColorBrush(text));

            resources["LogoCell"] = Freeze(new SolidColorBrush(muted));
            resources["LogoLit"] = Freeze(new SolidColorBrush(highlight));
            resources["Brand"] = Freeze(new SolidColorBrush(highlight));
            resources["BrandColor"] = highlight;
            resources["BrandGradient"] = Freeze(new SolidColorBrush(highlight));
            resources["BrandHover"] = Freeze(new SolidColorBrush(highlight));
            resources["OnBrand"] = Freeze(new SolidColorBrush(highlightText));

            resources["AccentColor"] = highlight;
            resources["Accent"] = Freeze(new SolidColorBrush(highlight));
            resources["AccentHover"] = Freeze(new SolidColorBrush(highlight));
            resources["AccentPressed"] = Freeze(new SolidColorBrush(highlight));
            resources["AccentGradient"] = Freeze(new SolidColorBrush(highlight));
            resources["AccentRing"] = Freeze(new SolidColorBrush(text));
            resources["AccentSoft"] = Freeze(new SolidColorBrush(wash));
            resources["AccentText"] = Freeze(new SolidColorBrush(text));
            resources["AccentDim"] = Freeze(new SolidColorBrush(text));
            resources["OnAccent"] = Freeze(new SolidColorBrush(highlightText));
            resources["NavActiveFill"] = Freeze(new SolidColorBrush(highlight));
            resources["NavActiveGlow"] = null;
            resources["NavActiveIcon"] = Freeze(new SolidColorBrush(highlightText));

            _current = settings;
        }

        private static void SystemParameters_StaticPropertyChanged(object? sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(SystemParameters.ClientAreaAnimation))
            {
                Application.Current?.Dispatcher.BeginInvoke(new Action(MotionState.Refresh));
            }
            else if (e.PropertyName == nameof(SystemParameters.HighContrast) && _current is InterfaceSettings current)
            {
                Application.Current?.Dispatcher.BeginInvoke(new Action(() => Apply(current)));
            }
        }

        // "Follow Windows": repaint when the Windows app mode changes.
        private static void SystemEvents_UserPreferenceChanged(object sender, UserPreferenceChangedEventArgs e)
        {
            if (e.Category != UserPreferenceCategory.General || _current is not { Theme: AppTheme.System } current)
                return;

            Application.Current?.Dispatcher.BeginInvoke(new Action(() => Apply(current)));
        }

        /// <summary>Windows' "Choose your app mode" setting; dark when it cannot be read.</summary>
        private static bool WindowsUsesLightApps()
        {
            try
            {
                using RegistryKey? key = Registry.CurrentUser.OpenSubKey(
                    @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
                return key?.GetValue("AppsUseLightTheme") is int value && value != 0;
            }
            catch (Exception ex)
            {
                Debug.WriteLine("[VMP.Theme] could not read the Windows app mode: " + ex.Message);
                return false;
            }
        }

        [System.Runtime.InteropServices.DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

        /// <summary>
        /// Paints a window's Windows title bar in the theme's colours instead of the Windows accent
        /// (Windows 11; older Windows ignores it and keeps its own bar).
        /// </summary>
        public static void ColorTitleBar(Window window)
        {
            IntPtr hwnd = new System.Windows.Interop.WindowInteropHelper(window).Handle;
            if (hwnd == IntPtr.Zero)
                return;
            static int ColorRef(object? resource) =>
                resource is SolidColorBrush { Color: var c } ? c.R | (c.G << 8) | (c.B << 16) : -1;
            int caption = ColorRef(Application.Current.TryFindResource("WindowBackground"));
            int text = ColorRef(Application.Current.TryFindResource("TextPrimary"));
            int border = ColorRef(Application.Current.TryFindResource("Divider"));
            if (caption >= 0) DwmSetWindowAttribute(hwnd, 35, ref caption, sizeof(int)); // DWMWA_CAPTION_COLOR
            if (text >= 0) DwmSetWindowAttribute(hwnd, 36, ref text, sizeof(int));       // DWMWA_TEXT_COLOR
            if (border >= 0) DwmSetWindowAttribute(hwnd, 34, ref border, sizeof(int));   // DWMWA_BORDER_COLOR
        }

        // WCAG contrast ratio, 1 to 21.
        private static double Contrast(Color a, Color b)
        {
            static double Channel(byte v) => v <= 10 ? v / 255.0 / 12.92 : Math.Pow((v / 255.0 + 0.055) / 1.055, 2.4);
            static double L(Color c) => 0.2126 * Channel(c.R) + 0.7152 * Channel(c.G) + 0.0722 * Channel(c.B);
            double x = L(a), y = L(b);
            return (Math.Max(x, y) + 0.05) / (Math.Min(x, y) + 0.05);
        }

        private static Brush Freeze(SolidColorBrush brush)
        {
            brush.Freeze();
            return brush;
        }

        private static Color Mix(Color from, Color to, double amount) => Color.FromRgb(
            (byte)Math.Round(from.R + (to.R - from.R) * amount),
            (byte)Math.Round(from.G + (to.G - from.G) * amount),
            (byte)Math.Round(from.B + (to.B - from.B) * amount));

    }
}
