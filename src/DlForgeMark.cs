using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;

namespace Preflight
{
    /// <summary>
    /// The DL Forge mark, as in the other DL Forge apps: an outline that draws itself in, fills on hover,
    /// and opens dlforge.dungenlabs.com. Light parts follow the theme's text colour; the rest is DL Forge coral.
    /// </summary>
    public sealed class DlForgeMark : Button
    {
        public const string Url = "https://dlforge.dungenlabs.com";
        private const double Stroke = 13;
        private static readonly Color Coral = Color.FromRgb(0xE8, 0x7E, 0x6A);

        private sealed class Part { public Path Path; public double Dash; public SolidColorBrush Fill, Line; public double LineOpacity; }
        private readonly List<Part> _parts = new List<Part>();
        private readonly TranslateTransform _lift = new TranslateTransform();

        public DlForgeMark()
        {
            Cursor = Cursors.Hand;
            ToolTip = "DL Forge · dlforge.dungenlabs.com";
            Opacity = 0.7;
            Template = (ControlTemplate)XamlReader.Parse(
                "<ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' TargetType='Button'>" +
                "<Border Background='Transparent' Padding='8,6'><ContentPresenter/></Border></ControlTemplate>");

            // viewBox 141 426 907 439 of the DL Forge SVG; i = part order for the staggered draw.
            var canvas = new Canvas { Width = 907, Height = 439, RenderTransform = new TranslateTransform(-141, -426) };
            Add(canvas, true, Geometry.Parse("M274.03,441.8h-117.07v312.54h196.01v-223.39l-78.94-89.14ZM274.03,675.4h-38.13v-154.66h38.13v154.66Z"));
            Add(canvas, false, Poly("352.97 769.91 352.97 609.88 274.03 520.74 274.03 769.91 274.03 848.85 352.97 848.85 501.19 848.85 501.19 769.91 352.97 769.91"));
            Add(canvas, false, Poly("859.32 702.36 830.33 702.27 830.34 662.54 900.57 662.5 900.57 754.23 778.51 754.22 778.53 628.6 796.06 611.14 900.46 611.13 900.55 651.82 819.7 651.84 819.51 713.27 859.37 713.22 859.32 702.36"));
            Add(canvas, false, Geometry.Parse("M724.1,721.8l-18.74-19.04-11.78-.42-.04-39.74,20.18-.19c3.41-3.27,6.67-6.64,9.41-10.44h-39.61s-.04,102.37-.04,102.37l-40.68-.26-.03-142.88,95.46-.1,27.11,24.98.07,35.93-15.2,15.17,15.12,15.18.04,51.91-41.1-.07-.19-32.39Z"));
            Add(canvas, false, Poly("951.66 713.21 1031.92 713.3 1031.9 754.23 911.23 754.24 911.27 611.16 1031.89 611.13 1031.93 651.8 951.7 651.88 951.66 713.21"));
            Add(canvas, true, Poly("421.22 651.88 421.19 754.31 380.39 754.09 380.42 611.13 500.6 611.15 500.63 651.78 421.22 651.88"));
            var bar = new TransformGroup();
            bar.Children.Add(new RotateTransform(-89.99));
            bar.Children.Add(new TranslateTransform(-216.53, 1148.14));
            Add(canvas, true, new RectangleGeometry(new Rect(445.97, 647.61, 39.92, 69.49)) { Transform = bar });
            Add(canvas, false, new RectangleGeometry(new Rect(961.96, 662.39, 70.05, 39.93)));
            Add(canvas, false, Geometry.Parse("M606.51,754.25h-70.8s-24.79-24.84-24.79-24.84v-93.15s24.91-25.14,24.91-25.14l70.87.04,25.13,25.01v93.27s-25.31,24.8-25.31,24.8ZM551.64,651.79v61.51s39.41,0,39.41,0v-61.51s-39.41,0-39.41,0Z"));

            Content = new Viewbox { Width = 76, Height = 37, Child = canvas, RenderTransform = _lift };
            Click += (s, e) => Core.Shell.Open(Url);
            MouseEnter += (s, e) => Hover(true);
            MouseLeave += (s, e) => Hover(false);
            Loaded += (s, e) => { ApplyTheme(); Draw(TimeSpan.FromSeconds(1.2), fill: false); };
            App.ThemeChanged += () => Dispatcher.BeginInvoke(new Action(ApplyTheme));
        }

        private static Geometry Poly(string points)
        {
            var n = points.Split(' ');
            var d = "M" + n[0] + "," + n[1] + " L" + string.Join(" ", Enumerable.Range(1, n.Length / 2 - 1).Select(i => n[2 * i] + "," + n[2 * i + 1])) + " Z";
            return Geometry.Parse(d);
        }

        private void Add(Canvas canvas, bool light, Geometry g)
        {
            var fill = new SolidColorBrush(Coral) { Opacity = 0 };
            var line = new SolidColorBrush(Coral) { Opacity = light ? 0.78 : 1 };
            var path = new Path
            {
                Data = g, Fill = fill, Stroke = line, StrokeThickness = Stroke, Tag = light,
                StrokeLineJoin = PenLineJoin.Round, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round, StrokeDashCap = PenLineCap.Flat,
            };
            canvas.Children.Add(path);
            _parts.Add(new Part { Path = path, Dash = Length(g) / Stroke, Fill = fill, Line = line, LineOpacity = line.Opacity });
        }

        /// <summary>Outline length in stroke-thickness units, for the draw-in dash animation.</summary>
        private static double Length(Geometry g)
        {
            double len = 0;
            foreach (var f in g.GetFlattenedPathGeometry(0.5, ToleranceType.Absolute).Figures)
            {
                var p = f.StartPoint; var start = p;
                foreach (var s in f.Segments)
                {
                    IEnumerable<Point> pts = s is PolyLineSegment pl ? pl.Points : s is LineSegment ls ? new[] { ls.Point } : Enumerable.Empty<Point>();
                    foreach (var q in pts) { len += (q - p).Length; p = q; }
                }
                if (f.IsClosed) len += (start - p).Length;
            }
            return Math.Max(1, len);
        }

        private void ApplyTheme()
        {
            var text = TryFindResource("Text") is SolidColorBrush b ? b.Color : Colors.White;
            foreach (var p in _parts.Where(x => (bool)x.Path.Tag)) { p.Fill.Color = text; p.Line.Color = text; }
        }

        /// <summary>Draws the outline in, part by part; with fill, ends as the solid logo.</summary>
        private void Draw(TimeSpan delay, bool fill)
        {
            var ease = new CubicEase { EasingMode = EasingMode.EaseInOut };
            for (int i = 0; i < _parts.Count; i++)
            {
                var p = _parts[i];
                var begin = delay + TimeSpan.FromMilliseconds(i * 55);
                p.Path.StrokeDashArray = new DoubleCollection { p.Dash, p.Dash };
                var draw = new DoubleAnimation(p.Dash, 0, TimeSpan.FromMilliseconds(900)) { BeginTime = begin, EasingFunction = ease, FillBehavior = FillBehavior.Stop };
                draw.Completed += (s, e) => { p.Path.StrokeDashArray = null; p.Path.StrokeDashOffset = 0; };
                p.Path.StrokeDashOffset = p.Dash;
                p.Path.BeginAnimation(Shape.StrokeDashOffsetProperty, draw);
                if (fill)
                {
                    var solid = begin + TimeSpan.FromMilliseconds(700);
                    p.Fill.BeginAnimation(Brush.OpacityProperty, new DoubleAnimation(1, TimeSpan.FromMilliseconds(450)) { BeginTime = solid });
                    p.Line.BeginAnimation(Brush.OpacityProperty, new DoubleAnimation(0, TimeSpan.FromMilliseconds(450)) { BeginTime = solid });
                }
            }
        }

        /// <summary>Plays the hover animation once (for the demo tour).</summary>
        public void Flourish() => Hover(true);

        private void Hover(bool on)
        {
            var quick = TimeSpan.FromMilliseconds(250);
            BeginAnimation(OpacityProperty, new DoubleAnimation(on ? 1 : 0.7, quick));
            _lift.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(on ? -1 : 0, quick));
            if (on) { Draw(TimeSpan.Zero, fill: true); return; }
            foreach (var p in _parts)
            {
                p.Path.BeginAnimation(Shape.StrokeDashOffsetProperty, null);
                p.Path.StrokeDashArray = null; p.Path.StrokeDashOffset = 0;
                p.Fill.BeginAnimation(Brush.OpacityProperty, new DoubleAnimation(0, quick));
                p.Line.BeginAnimation(Brush.OpacityProperty, new DoubleAnimation(p.LineOpacity, quick));
            }
        }
    }
}
