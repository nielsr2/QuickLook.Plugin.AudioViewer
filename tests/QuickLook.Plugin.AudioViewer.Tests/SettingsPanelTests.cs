using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using QuickLook.Common.Helpers;
using QuickLook.Common.Plugin;
using QuickLook.Plugin.AudioViewer.Settings;
using Xunit;

namespace QuickLook.Plugin.AudioViewer.Tests
{
    /// <summary>
    /// Lays the real settings panel out at its narrowest and checks that no text is cut off.
    /// Set SETTINGS_SHEET to a folder to also save a picture of every page.
    /// </summary>
    [Collection("Settings")]
    public class SettingsPanelTests
    {
        [Theory]
        [InlineData(12, ThemeMode.Dark)]     // Windows text size 100 %
        [InlineData(15, ThemeMode.Light)]    // 125 %
        [InlineData(24, ThemeMode.Dark)]     // 200 %
        public void NoTextIsCutOff_AtTheMinimumWidth(double fontSize, ThemeMode theme) => LoadingOverlayTests.OnSta(() =>
        {
            var problems = new List<string>();
            ForEachPage(fontSize, SettingsPaneMetrics.MinWidth * fontSize / 12, theme, (page, panel) =>
            {
                foreach (var text in Descendants(panel).OfType<TextBlock>())
                    if (CutOff(text, panel, out double by)) problems.Add($"{page}: \"{text.Text}\" by {by:0.#}");

                // Every dropdown choice must also fit once it is the selected one.
                foreach (var combo in Descendants(panel).OfType<ComboBox>().ToList())
                    for (int i = 0; i < combo.Items.Count; i++)
                    {
                        string item = combo.Items[i] is ComboBoxItem c ? (string)c.Content : combo.Items[i].ToString();
                        double swatch = combo.Items[i] is WaveColorItem ? 18 : 0;
                        double room = combo.ActualWidth - 17 - 6 - 9 - swatch;
                        if (TextWidth(item, combo) > room) problems.Add($"{page}: choice \"{item}\"");
                    }
            });
            Assert.True(problems.Count == 0, string.Join("\n", problems));
        });

        [Fact]
        public void EveryControl_HasANameForScreenReaders() => LoadingOverlayTests.OnSta(() =>
            ForEachPage(12, SettingsPaneMetrics.DefaultWidth, ThemeMode.Dark, (page, panel) =>
            {
                foreach (var control in Descendants(panel).OfType<Control>().Where(c => c is ComboBox || c is Slider))
                    Assert.False(string.IsNullOrEmpty(AutomationProperties.GetName(control)), page + ": " + control.Name);
            }));

        [Fact]
        public void Sliders_ShowTheirValue_AndOnlyHeadingsAreBold() => LoadingOverlayTests.OnSta(() =>
        {
            AssertPrivateSettings();
            PluginSettings.DbFloor = -80;
            PluginSettings.Gamma = 0.75;
            ForEachPage(12, SettingsPaneMetrics.DefaultWidth, ThemeMode.Dark, (page, panel) =>
            {
                var texts = Descendants(panel).OfType<TextBlock>().ToList();
                if (page == "Spectrogram")
                {
                    Assert.Contains(texts, t => t.Text == "-80 dB");
                    Assert.Contains(texts, t => t.Text == "0.75");
                    Assert.Equal(FontWeights.Normal, texts.Single(t => t.Text == "Colormap").FontWeight);
                }
                Assert.Equal(FontWeights.SemiBold, texts.First(t => t.Text == page).FontWeight);
            });
        });

        [Fact]
        public void EveryControl_CanBeClickedAcrossItsWholeWidth() => LoadingOverlayTests.OnSta(() =>
        {
            var problems = new List<string>();
            ForEachPage(12, SettingsPaneMetrics.DefaultWidth, ThemeMode.Dark, (page, panel) =>
            {
                foreach (var control in Descendants(panel).OfType<Control>()
                             .Where(c => c is ComboBox || c is CheckBox || c is Slider || c is TabItem).ToList())
                    foreach (double at in new[] { 0.05, 0.5, 0.95 })
                    {
                        var hit = Topmost(control, new Point(control.ActualWidth * at, control.ActualHeight / 2));
                        // On a ComboBox only the ToggleButton lying over it opens the list.
                        if (control is ComboBox)
                            while (hit != null && !(hit is ToggleButton))
                                hit = hit == control ? null : VisualTreeHelper.GetParent(hit);
                        if (hit == null) problems.Add($"{page}: {control.GetType().Name} {control.Name} at {at}");
                    }
            });
            Assert.True(problems.Count == 0, string.Join("\n", problems));
        });

        [Fact]
        public void Tooltips_AreShort_BecauseTheyDoNotWrap() => LoadingOverlayTests.OnSta(() =>
            ForEachPage(12, SettingsPaneMetrics.DefaultWidth, ThemeMode.Dark, (page, panel) =>
            {
                foreach (var e in Descendants(panel).OfType<FrameworkElement>())
                    Assert.True(!(e.ToolTip is string tip) || tip.Length <= 60, page + ": " + e.ToolTip);
            }));

        [Fact]
        public void DraggingASlider_AppliesNow_AndSavesOnClose() => LoadingOverlayTests.OnSta(() =>
        {
            AssertPrivateSettings();
            PluginSettings.DbFloor = -80;
            var control = new AudioViewerControl("unused.wav", new ContextObject());
            for (int v = -79; v <= -60; v++) control.ContrastSlider.Value = v;
            Assert.Equal(-80, PluginSettings.DbFloor); // not written at every step
            control.Unload();
            Assert.Equal(-60, PluginSettings.DbFloor);
        });

        internal static void AssertPrivateSettings() => Assert.StartsWith(AppDomain.CurrentDomain.BaseDirectory,
            SettingHelper.LocalDataPath, StringComparison.OrdinalIgnoreCase);

        private static void ForEachPage(double fontSize, double width, ThemeMode theme, Action<string, Border> check)
        {
            AssertPrivateSettings();
            PluginSettings.ThemeMode = theme;
            PluginSettings.TimeZoom = TimeZoomMode.Deep; // shows all the timeline rows
            var control = new AudioViewerControl("unused.wav", new ContextObject());
            var panel = control.SettingsPanel;
            ((Grid)panel.Parent).Children.Remove(panel); // out of the popup, so it can be laid out here
            panel.Resources[SystemFonts.MessageFontSizeKey] = fontSize;
            panel.Width = width;
            panel.Height = SettingsPaneMetrics.DefaultHeight * fontSize / 12;
            var host = new Border { Child = panel, Resources = control.Resources };
            // As in QuickLook's App.xaml. Its implicit styles reach every control that has none of its own.
            foreach (var source in new[]
            {
                "pack://application:,,,/Wpf.Ui;component/Resources/Theme/Dark.xaml",
                "pack://application:,,,/Wpf.Ui;component/Resources/Wpf.Ui.xaml"
            })
                host.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri(source) });
            NameScope.SetNameScope(host, NameScope.GetNameScope(control)); // for the ElementName bindings

            foreach (TabItem page in control.SettingsTabs.Items)
            {
                page.IsSelected = true;
                for (int pass = 0; pass < 2; pass++)
                {
                    host.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
                    host.Arrange(new Rect(host.DesiredSize));
                    host.UpdateLayout();
                    Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.Loaded); // bindings
                }
                Assert.True(Descendants(panel).OfType<Control>().Count(c => c is ComboBox || c is CheckBox) > 0, "empty page " + page.Header);
                check((string)page.Header, panel);
                Save(host, $"{page.Header}_{fontSize}_{theme}");
            }
        }

        /// <summary>What a click would land on. InputHitTest only works on screen.</summary>
        private static DependencyObject Topmost(Visual root, Point point)
        {
            DependencyObject found = null;
            VisualTreeHelper.HitTest(root,
                v => v is UIElement u && (!u.IsHitTestVisible || !u.IsEnabled || u.Visibility != Visibility.Visible)
                    ? HitTestFilterBehavior.ContinueSkipSelfAndChildren : HitTestFilterBehavior.Continue,
                r => { found = r.VisualHit; return HitTestResultBehavior.Stop; },
                new PointHitTestParameters(point));
            return found;
        }

        private static double TextWidth(string s, Control like)
        {
#pragma warning disable CS0618
            return new FormattedText(s, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight,
                new Typeface(like.FontFamily, like.FontStyle, like.FontWeight, like.FontStretch), like.FontSize, Brushes.Black)
                .Width;
#pragma warning restore CS0618
        }

        /// <summary>Whether the text needs more width than it was given or than its containers show.</summary>
        private static bool CutOff(TextBlock text, Visual root, out double by)
        {
            by = 0;
            if (string.IsNullOrEmpty(text.Text) || text.ActualWidth <= 0) return false;
#pragma warning disable CS0618
            var ft = new FormattedText(text.Text, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight,
                new Typeface(text.FontFamily, text.FontStyle, text.FontWeight, text.FontStretch), text.FontSize, Brushes.Black);
#pragma warning restore CS0618
            // A wrapping text only needs room for its longest word.
            double needed = text.TextWrapping == TextWrapping.Wrap ? ft.MinWidth : ft.Width;
            double left = text.TransformToAncestor(root).Transform(new Point()).X, right = left + text.ActualWidth;
            for (DependencyObject v = VisualTreeHelper.GetParent(text); v != null && v != root; v = VisualTreeHelper.GetParent(v))
                if (v is FrameworkElement f)
                    right = Math.Min(right, f.TransformToAncestor(root).Transform(new Point(f.ActualWidth, 0)).X);
            by = left + needed - right;
            return by > 1.5; // Display-mode text rounds glyph widths
        }

        private static IEnumerable<DependencyObject> Descendants(DependencyObject o)
        {
            yield return o;
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(o); i++)
                foreach (var d in Descendants(VisualTreeHelper.GetChild(o, i))) yield return d;
        }

        private static void Save(FrameworkElement e, string name)
        {
            var folder = Environment.GetEnvironmentVariable("SETTINGS_SHEET");
            if (string.IsNullOrEmpty(folder)) return;
            var bmp = new RenderTargetBitmap((int)Math.Ceiling(e.ActualWidth * 1.25), (int)Math.Ceiling(e.ActualHeight * 1.25),
                120, 120, PixelFormats.Pbgra32);
            bmp.Render(e);
            var png = new PngBitmapEncoder();
            png.Frames.Add(BitmapFrame.Create(bmp));
            using (var fs = File.Create(Path.Combine(folder, name + ".png"))) png.Save(fs);
        }
    }
}
