using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace Preflight
{
    public enum DialogKind { Info, Question, Success, Warning, Error }
    public enum DialogResultKind { Cancel, Yes, YesRemember, Third }

    /// <summary>Preflight's own message box: themed, rounded, with an icon, an optional list and a "don't ask again" box.</summary>
    public partial class Dialog : Window
    {
        private DialogResultKind _result = DialogResultKind.Cancel;

        private Dialog() { InitializeComponent(); }

        /// <summary>Asks a question. Returns Cancel, Yes, YesRemember (Yes with the box ticked) or Third.</summary>
        public static DialogResultKind Ask(Window owner, string title, string body, string yes = "Yes", string no = "Cancel",
                                           DialogKind kind = DialogKind.Question, string remember = null, IEnumerable<string> list = null, string third = null,
                                           IEnumerable<KeyValuePair<string, string>> links = null)
            => Show(owner, title, body, kind, yes, no, remember, list, third, links);

        /// <summary>Tells something. One button.</summary>
        public static void Info(Window owner, string title, string body = null, DialogKind kind = DialogKind.Info, IEnumerable<string> list = null, string ok = "OK")
            => Show(owner, title, body, kind, ok, null, null, list, null, null);

        private static DialogResultKind Show(Window owner, string title, string body, DialogKind kind, string yes, string no,
                                             string remember, IEnumerable<string> list, string third, IEnumerable<KeyValuePair<string, string>> links)
        {
            var d = new Dialog();
            if (MainWindow.DemoGame != null)
            {
                // Demo recordings capture each window with PrintWindow, which can't see a transparent (layered) window.
                d.AllowsTransparency = false;
                d.Card.Margin = new Thickness(0);
                d.Card.Effect = null;
                d.SetResourceReference(BackgroundProperty, "Surface");
            }
            if (owner != null && owner.IsVisible && owner.WindowState != WindowState.Minimized) d.Owner = owner;
            else d.WindowStartupLocation = WindowStartupLocation.CenterScreen;

            d.Title = "Preflight";
            d.Title_.Text = title;
            d.Body.Text = body ?? "";
            d.Body.Visibility = string.IsNullOrWhiteSpace(body) ? Visibility.Collapsed : Visibility.Visible;
            var items = list?.Where(s => !string.IsNullOrWhiteSpace(s)).ToList();
            if (items != null && items.Count > 0) { d.ListBox_.ItemsSource = items; d.ListBox_.Visibility = Visibility.Visible; }
            foreach (var link in links ?? Enumerable.Empty<KeyValuePair<string, string>>())
            {
                var url = link.Value;
                var h = new System.Windows.Documents.Hyperlink(new System.Windows.Documents.Run(link.Key)) { ToolTip = url, TextDecorations = null };
                h.SetResourceReference(System.Windows.Documents.TextElement.ForegroundProperty, "Accent");
                h.Click += (s, e) => Core.Shell.Open(url);
                var pair = new System.Windows.Controls.StackPanel { Orientation = System.Windows.Controls.Orientation.Horizontal, Margin = new Thickness(0, 0, 16, 5), Cursor = Cursors.Hand };
                pair.Children.Add(new System.Windows.Controls.TextBlock { Text = "", FontFamily = (FontFamily)d.FindResource("Icons"), FontSize = 10, Margin = new Thickness(0, 3, 5, 0), Opacity = 0.6 });
                pair.Children.Add(new System.Windows.Controls.TextBlock(h) { FontSize = 12.5 });
                d.Links.Children.Add(pair);
            }
            if (d.Links.Children.Count > 0) { d.Links.Visibility = Visibility.Visible; d.LinksTitle.Visibility = Visibility.Visible; }

            d.Yes.Content = yes;
            if (no != null) { d.No.Content = no; d.No.Visibility = Visibility.Visible; }
            else d.Yes.IsCancel = true;
            if (remember != null) { d.Remember.Content = remember; d.Remember.Visibility = Visibility.Visible; }
            if (third != null) { d.Third.Content = third; d.Third.Visibility = Visibility.Visible; }

            string glyph, color, soft;
            switch (kind)
            {
                case DialogKind.Success: glyph = ""; color = "Good"; soft = "GoodSoft"; break;
                case DialogKind.Warning: glyph = ""; color = "Warn"; soft = "WarnSoft"; break;
                case DialogKind.Error: glyph = ""; color = "Bad"; soft = "BadSoft"; break;
                case DialogKind.Question: glyph = ""; color = "Accent"; soft = "AccentSoft"; break;
                default: glyph = ""; color = "Info"; soft = "InfoSoft"; break;
            }
            d.Glyph.Text = glyph;
            d.Glyph.SetResourceReference(System.Windows.Controls.TextBlock.ForegroundProperty, color);
            d.GlyphBg.SetResourceReference(System.Windows.Controls.Border.BackgroundProperty, soft);
            d.Stripe.SetResourceReference(System.Windows.Controls.Border.BackgroundProperty, color);

            var dim = owner?.FindName("DimLayer") as UIElement;
            if (dim != null && d.Owner != null) Fade(dim, 1, 160);
            try { d.ShowDialog(); }
            finally { if (dim != null) Fade(dim, 0, 140); }
            return d._result;
        }

        private static void Fade(UIElement e, double to, int ms)
        {
            if (to > 0) e.Visibility = Visibility.Visible;
            var a = new DoubleAnimation(to, TimeSpan.FromMilliseconds(ms));
            if (to <= 0) a.Completed += (s, _) => { if (e.Opacity <= 0.01) e.Visibility = Visibility.Collapsed; };
            e.BeginAnimation(OpacityProperty, a);
        }

        protected override void OnContentRendered(EventArgs e)
        {
            base.OnContentRendered(e);
            var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
            Card.BeginAnimation(OpacityProperty, new DoubleAnimation(1, TimeSpan.FromMilliseconds(170)));
            Zoom.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(1, TimeSpan.FromMilliseconds(200)) { EasingFunction = ease });
            Zoom.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(1, TimeSpan.FromMilliseconds(200)) { EasingFunction = ease });
            Yes.Focus();
        }

        protected override void OnSourceInitialized(EventArgs e)
        {
            base.OnSourceInitialized(e);
            if (Owner == null) return;
            // Centre on the owner's content, ignoring the transparent margin that holds the shadow.
            Left = Owner.Left + (Owner.ActualWidth - Width) / 2;
        }

        protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
        {
            base.OnMouseLeftButtonDown(e);
            try { DragMove(); } catch { }
        }

        private void Yes_Click(object sender, RoutedEventArgs e)
        {
            _result = Remember.Visibility == Visibility.Visible && Remember.IsChecked == true ? DialogResultKind.YesRemember : DialogResultKind.Yes;
            Close();
        }

        private void Third_Click(object sender, RoutedEventArgs e) { _result = DialogResultKind.Third; Close(); }
        private void Close_Click(object sender, RoutedEventArgs e) { _result = DialogResultKind.Cancel; Close(); }
    }
}
