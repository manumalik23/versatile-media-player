using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;

namespace VMP
{
    /// <summary>
    /// The app's one icon set. Buttons keep their short text ("▶", "⌂   Home"), which the
    /// player logic and screen readers use; the first word of that text picks the drawing.
    /// </summary>
    public static partial class IconLibrary
    {
        // Built on first use: Paths lives in the other half of this class.
        private static Dictionary<string, Icon>? _icons;
        private static Dictionary<string, Icon> Icons => _icons ??= Load();

        internal sealed record Icon(Geometry? Tint, Geometry? Line, Geometry? Solid);

        private static readonly Dictionary<string, string> Symbols = new()
        {
            ["⌂"] = "home", ["▶"] = "play", ["Ⅱ"] = "pause", ["▣"] = "library", ["♫"] = "music",
            ["☷"] = "queue", ["◎"] = "stream", ["▱"] = "panel", ["⚙"] = "settings", ["☆"] = "bookmark",
            ["↺"] = "back", ["×"] = "close",
            [""] = "queue", [""] = "library", [""] = "prev", [""] = "next",
            [""] = "back", [""] = "fwd", [""] = "audio", [""] = "cc",
            [""] = "full", [""] = "exitfull", [""] = "pip", [""] = "bookmark",
            [""] = "close"
        };

        private static Dictionary<string, Icon> Load()
        {
            static Geometry? Parse(string? data)
            {
                if (data == null)
                    return null;

                Geometry shape = Geometry.Parse(data);
                shape.Freeze();
                return shape;
            }

            var icons = new Dictionary<string, Icon>();
            foreach ((string name, string? tint, string? line, string? solid) in Paths)
                icons[name] = new Icon(Parse(tint), Parse(line), Parse(solid));

            return icons;
        }

        /// <summary>Finds the drawing for an icon name or a symbol.</summary>
        internal static Icon? Find(string? key) =>
            !string.IsNullOrEmpty(key) && Icons.TryGetValue(Symbols.GetValueOrDefault(key, key), out Icon? icon) ? icon : null;

        /// <summary>Splits "⌂   Home" into its icon and label; text without an icon stays whole.</summary>
        internal static (string? Icon, string Label) Split(string? text)
        {
            text ??= string.Empty;
            string first = text.Split(' ')[0];
            return Symbols.ContainsKey(first) ? (first, text[first.Length..].Trim()) : (null, text);
        }
    }

    /// <summary>Draws one icon in the text colour around it, scaled a little above the font size.</summary>
    public sealed class VectorIcon : FrameworkElement
    {
        private const double TintOpacity = 0.28;

        public static readonly DependencyProperty GlyphProperty = DependencyProperty.Register(
            nameof(Glyph), typeof(string), typeof(VectorIcon),
            new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsMeasure | FrameworkPropertyMetadataOptions.AffectsRender));

        public static readonly DependencyProperty IconSizeProperty = DependencyProperty.Register(
            nameof(IconSize), typeof(double), typeof(VectorIcon),
            new FrameworkPropertyMetadata(double.NaN, FrameworkPropertyMetadataOptions.AffectsMeasure | FrameworkPropertyMetadataOptions.AffectsRender));

        public static readonly DependencyProperty ForegroundProperty = TextElement.ForegroundProperty.AddOwner(
            typeof(VectorIcon),
            new FrameworkPropertyMetadata(Brushes.White, FrameworkPropertyMetadataOptions.Inherits | FrameworkPropertyMetadataOptions.AffectsRender));

        public string? Glyph
        {
            get => (string?)GetValue(GlyphProperty);
            set => SetValue(GlyphProperty, value);
        }

        public double IconSize
        {
            get => (double)GetValue(IconSizeProperty);
            set => SetValue(IconSizeProperty, value);
        }

        public Brush Foreground
        {
            get => (Brush)GetValue(ForegroundProperty);
            set => SetValue(ForegroundProperty, value);
        }

        private double Side => double.IsNaN(IconSize) ? Math.Round(TextElement.GetFontSize(this) * 1.3) : IconSize;

        protected override Size MeasureOverride(Size availableSize) =>
            IconLibrary.Find(Glyph) != null ? new Size(Side, Side) : new Size(0, 0);

        protected override void OnRender(DrawingContext drawing)
        {
            if (IconLibrary.Find(Glyph) is not { } icon)
                return;

            // Centre the 24×24 drawing: a stretched box must not push it off line.
            double side = Side;
            drawing.PushTransform(new TranslateTransform((ActualWidth - side) / 2, (ActualHeight - side) / 2));
            drawing.PushTransform(new ScaleTransform(side / 24, side / 24));
            if (icon.Tint != null)
            {
                drawing.PushOpacity(TintOpacity);
                drawing.DrawGeometry(Foreground, null, icon.Tint);
                drawing.Pop();
            }

            if (icon.Solid != null)
                drawing.DrawGeometry(Foreground, null, icon.Solid);

            if (icon.Line != null)
                drawing.DrawGeometry(null, new Pen(Foreground, 1.7) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round }, icon.Line);
            drawing.Pop();
            drawing.Pop();
        }
    }

    /// <summary>Button content: an icon, then the label if there is one.</summary>
    public sealed class IconText : StackPanel
    {
        public static readonly DependencyProperty TextProperty = DependencyProperty.Register(
            nameof(Text), typeof(string), typeof(IconText),
            new PropertyMetadata(null, (element, _) => ((IconText)element).Rebuild()));

        // Optional icon colour; without it the icon takes the text colour.
        public static readonly DependencyProperty IconBrushProperty = DependencyProperty.Register(
            nameof(IconBrush), typeof(Brush), typeof(IconText),
            new PropertyMetadata(null, (element, change) =>
            {
                VectorIcon icon = ((IconText)element)._icon;
                if (change.NewValue is Brush brush)
                    icon.Foreground = brush;
                else
                    icon.ClearValue(VectorIcon.ForegroundProperty);
            }));

        private readonly VectorIcon _icon = new() { VerticalAlignment = VerticalAlignment.Center };
        private readonly TextBlock _label = new() { VerticalAlignment = VerticalAlignment.Center };

        public IconText()
        {
            Orientation = Orientation.Horizontal;
            Children.Add(_icon);
            Children.Add(_label);
        }

        public string? Text
        {
            get => (string?)GetValue(TextProperty);
            set => SetValue(TextProperty, value);
        }

        public Brush? IconBrush
        {
            get => (Brush?)GetValue(IconBrushProperty);
            set => SetValue(IconBrushProperty, value);
        }

        private void Rebuild()
        {
            (string? icon, string label) = IconLibrary.Split(Text);
            _icon.Glyph = icon;
            _label.Text = label;
            _label.Margin = icon != null && label.Length > 0 ? new Thickness(10, 0, 0, 0) : new Thickness(0);
        }
    }
}
