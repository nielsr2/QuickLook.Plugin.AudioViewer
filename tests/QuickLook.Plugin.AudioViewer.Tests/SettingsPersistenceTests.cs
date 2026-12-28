using System;
using QuickLook.Common.Helpers;
using QuickLook.Common.Plugin;
using QuickLook.Plugin.AudioViewer.Settings;
using Xunit;

namespace QuickLook.Plugin.AudioViewer.Tests
{
    [Collection("Settings")] // shares the settings file with SettingsPanelTests
    public class SettingsPersistenceTests
    {
        [Fact]
        public void OpeningAPreview_LeavesSavedSettingsAlone() => LoadingOverlayTests.OnSta(() =>
        {
            // Never write to the real settings: portable.lock must have taken effect.
            Assert.StartsWith(AppDomain.CurrentDomain.BaseDirectory, SettingHelper.LocalDataPath,
                StringComparison.OrdinalIgnoreCase);

            PluginSettings.Gamma = 1.3;
            PluginSettings.DbFloor = -75;
            PluginSettings.LoadingAnimation = LoadingAnimation.TapeReels;
            var control = new AudioViewerControl("unused.wav", new ContextObject());
            Assert.Equal(1.3, PluginSettings.Gamma);
            Assert.Equal(-75, PluginSettings.DbFloor);
            Assert.Equal(LoadingAnimation.TapeReels, PluginSettings.LoadingAnimation);
            Assert.Equal((int)LoadingAnimation.TapeReels, control.LoadingCombo.SelectedIndex);
            Assert.Equal(Enum.GetValues(typeof(LoadingAnimation)).Length, control.LoadingCombo.Items.Count);
        });
    }
}
