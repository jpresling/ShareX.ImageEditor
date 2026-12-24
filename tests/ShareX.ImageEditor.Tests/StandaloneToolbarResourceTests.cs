using System.Reflection;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Platform;
using Avalonia.Threading;
using Avalonia.VisualTree;
using ShareX.ImageEditor.Presentation.Theming;
using ShareX.ImageEditor.Presentation.ViewModels;
using ShareX.ImageEditor.Presentation.Views;
using Xunit;

namespace ShareX.ImageEditor.Tests;

public sealed class StandaloneToolbarResourceTests
{
    [Fact]
    public Task Bundled_icon_font_loads_from_its_existing_uri_and_covers_editor_icons() =>
        SnapshotTestApplication.Session.Dispatch(() =>
        {
            Assert.True(AssetLoader.Exists(new Uri("avares://ShareX.ImageEditor/Assets/lucide.ttf")));
            var font = new Typeface(new FontFamily("avares://ShareX.ImageEditor/Assets#lucide")).GlyphTypeface;
            Assert.Equal("lucide", font.FamilyName);
            foreach (var field in typeof(EditorIcons).GetFields(BindingFlags.Public | BindingFlags.Static))
            {
                if (field.GetRawConstantValue() is not string icon) continue;
                Assert.Single(icon);
                Assert.NotEqual((ushort)0, font.CharacterToGlyphMap.GetGlyph(icon[0]));
            }
        }, CancellationToken.None);

    [Fact]
    public Task Standalone_application_provides_the_resource_requested_by_toolbar_controls() =>
        SnapshotTestApplication.Session.Dispatch(() =>
        {
            // Load the actual standalone XAML, not the embedding host's resource setup.
            var app = new ShareX.ImageEditor.App.App();
            app.Initialize();
            Assert.True(app.Resources.TryGetResource("ShareX.FontFamily.Icon", ThemeManager.ShareXDark, out var resource),
                "The standalone application must supply the icon FontFamily used by DynamicResource bindings.");
            var family = Assert.IsType<FontFamily>(resource);
            Assert.Equal(new FontFamily("avares://ShareX.ImageEditor/Assets#lucide"), family);
            Assert.True(app.Resources.TryGetResource("ShareX.Brush.Text", ThemeManager.ShareXDark, out _));
            var window = new EditorWindow();
            // A dictionary has one resource owner. Transfer the standalone root into this
            // window to exercise the same lookup chain without mutating the shared test app.
            var resources = app.Resources;
            app.Resources = new ResourceDictionary();
            window.Resources.MergedDictionaries.Add(resources);
            window.RequestedThemeVariant = ThemeManager.ShareXDark;
            var vm = (MainViewModel)window.DataContext!;
            vm.ShowStartScreen = false; vm.ShowBottomToolbar = true;
            try
            {
                window.Show(); Dispatcher.UIThread.RunJobs();
                var icons = window.GetVisualDescendants().OfType<TextBlock>()
                    .Where(t => t.Text == EditorIcons.ToolArrow || t.Text == EditorIcons.ActionSave).ToArray();
                Assert.True(icons.Length >= 2, "Both tool and action toolbar icons must be realized.");
                foreach (var icon in icons)
                {
                    Assert.Equal(family, icon.FontFamily);
                    Assert.Equal("lucide", new Typeface(icon.FontFamily, icon.FontStyle, icon.FontWeight).GlyphTypeface.FamilyName);
                }
            }
            finally { vm.Options.ShowExitConfirmation = false; window.Close(); }
        }, CancellationToken.None);
}
