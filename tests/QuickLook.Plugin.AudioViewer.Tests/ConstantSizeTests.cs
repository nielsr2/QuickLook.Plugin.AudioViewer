using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Threading;
using QuickLook.Common.Helpers;
using QuickLook.Common.Plugin;
using QuickLook.Plugin.AudioViewer.Settings;
using Xunit;

namespace QuickLook.Plugin.AudioViewer.Tests
{
    /// <summary>Loads a real file in a hidden window and watches the size of the plot.</summary>
    [Collection("Settings")]
    public class ConstantSizeTests
    {
        [Theory]
        [InlineData(LayoutMode.Stacked, 1)]
        [InlineData(LayoutMode.Stacked, 2)]
        [InlineData(LayoutMode.Single, 2)]
        public void ThePlotKeepsItsSize_WhileTheSpectrogramLoads(LayoutMode layout, int channels) => LoadingOverlayTests.OnSta(() =>
        {
            Assert.StartsWith(AppDomain.CurrentDomain.BaseDirectory, SettingHelper.LocalDataPath,
                StringComparison.OrdinalIgnoreCase);
            PluginSettings.Layout = layout;
            PluginSettings.AutoPlay = false;
            PluginSettings.LoadingAnimation = LoadingAnimation.Horizon;
            SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext());

            var wav = TestSignals.WriteSineWavPcm16(Path.GetTempPath(), 44100, 5.0, channels: channels);
            var control = new AudioViewerControl(wav, new ContextObject());
            var sizes = new List<string>();
            control.ContentGrid.SizeChanged += (s, e) => sizes.Add($"{e.NewSize.Width:0.#} x {e.NewSize.Height:0.#}");
            // Never shown: no WS_VISIBLE.
            using (var source = new HwndSource(new HwndSourceParameters("test", 880, 600) { WindowStyle = 0 }))
            {
                try
                {
                    source.RootVisual = control;
                    if (layout == LayoutMode.Single)
                    {
                        PumpUntil(() => control.Waveform.Waveform != null && control.SpectrogramButton.IsEnabled);
                        control.SpectrogramButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    }
                    PumpUntil(() => control.SpectrogramImage.Source != null && !control.Loading.IsRunning);
                    PumpUntil(() => control.Colorbar.IsVisible || control.Colorbar.Visibility == Visibility.Visible);
                    Pump(TimeSpan.FromMilliseconds(200));
                }
                finally { control.Unload(); }
            }
            Pump(TimeSpan.FromMilliseconds(50));
            File.Delete(wav);
            Assert.True(sizes.Count == 1, "The plot went " + string.Join(" -> ", sizes));
        });

        private static void PumpUntil(Func<bool> done)
        {
            var clock = Stopwatch.StartNew();
            while (!done())
            {
                Assert.True(clock.Elapsed.TotalSeconds < 15, "The preview did not finish loading");
                Pump(TimeSpan.FromMilliseconds(20));
            }
        }

        private static void Pump(TimeSpan time)
        {
            var frame = new DispatcherFrame();
            var timer = new DispatcherTimer { Interval = time };
            timer.Tick += (s, e) => { timer.Stop(); frame.Continue = false; };
            timer.Start();
            Dispatcher.PushFrame(frame);
        }
    }
}
