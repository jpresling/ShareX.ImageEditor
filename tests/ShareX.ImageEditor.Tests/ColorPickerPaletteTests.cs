using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.VisualTree;
using ShareX.ImageEditor.Presentation.Converters;
using ShareX.ImageEditor.Presentation.Views;
using System.Globalization;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Threading;
using ShareX.ImageEditor.Core.Annotations;
using ShareX.ImageEditor.Hosting;
using ShareX.ImageEditor.Presentation.Controls;
using ShareX.ImageEditor.Presentation.ViewModels;
using Xunit;

namespace ShareX.ImageEditor.Tests;

public sealed class ColorPickerPaletteTests
{
    [Fact]
    public Task Shared_presets_include_exact_white_black_and_default_text_without_duplicates_on_reload() =>
        SnapshotTestApplication.Session.Dispatch(() =>
        {
            var panel = new ColorPickerPanel();
            var view = panel.FindControl<ColorView>("ColorViewControl")!;
            // FluentColorPalette is the editor's ColorView theme default. Supply it
            // explicitly because this test application only installs FluentTheme.
            view.Palette = new FluentColorPalette();
            var window = new Window { Content = panel };
            try
            {
                window.Show(); Dispatcher.UIThread.RunJobs();
                var presets = view.PaletteColors!.ToArray();
                Assert.Equal(51, presets.Length);
                Assert.Equal(presets.Length, presets.Distinct().Count());
                Assert.Contains(Colors.White, presets); Assert.Contains(Colors.Black, presets);
                Assert.Contains(Colors.Transparent, presets);
                Assert.DoesNotContain(Color.FromRgb(235, 235, 235), presets);
                Assert.DoesNotContain(Color.FromRgb(20, 20, 20), presets);
                var options = new ImageEditorOptions();
                Assert.Equal(Color.FromRgb(250, 250, 250), options.TextTextColor);
                foreach (var color in new[] { options.BorderColor, options.FillColor, options.TextBorderColor,
                    options.TextTextColor, options.SpeechBalloonBorderColor, options.SpeechBalloonFillColor,
                    options.SpeechBalloonTextColor, options.StepBorderColor, options.StepFillColor,
                    options.StepTextColor, options.HighlightFillColor, options.ShadowColor }) Assert.Contains(color, presets);
                Assert.DoesNotContain(Color.FromRgb(255, 67, 67), presets);
                Assert.Contains(options.TextTextColor, presets);
                Assert.Contains(options.SpeechBalloonTextColor, presets);
                Assert.Contains(options.StepTextColor, presets);
                using var vm = new MainViewModel(options);
                vm.ActiveTool = EditorTool.Text;
                Assert.Equal(options.TextTextColor, vm.TextColorValue);
                vm.ActiveTool = EditorTool.SpeechBalloon;
                Assert.Equal(options.SpeechBalloonTextColor, vm.TextColorValue);
                vm.ActiveTool = EditorTool.Step;
                Assert.Equal(options.StepTextColor, vm.TextColorValue);

                window.Content = null; Dispatcher.UIThread.RunJobs();
                window.Content = panel; Dispatcher.UIThread.RunJobs();
                Assert.Equal(presets, view.PaletteColors!.ToArray());
            }
            finally { window.Close(); }
            return true;
        }, CancellationToken.None);

    [Fact]
    public Task Preset_changes_and_custom_alpha_colours_keep_exact_RGBA_through_shared_binding() =>
        SnapshotTestApplication.Session.Dispatch(() =>
        {
            var custom = Color.FromArgb(73, 12, 34, 56);
            var panel = new ColorPickerPanel { SelectedColorValue = custom };
            var view = panel.FindControl<ColorView>("ColorViewControl")!;
            view.Palette = new FluentColorPalette();
            var window = new Window { Content = panel };
            try
            {
                window.Show(); Dispatcher.UIThread.RunJobs();
                Assert.Equal(custom, panel.SelectedColorValue); Assert.Equal(custom, view.Color);
                foreach (var colour in new[] { Colors.White, Colors.Black, ImageEditorOptions.SecondaryColor, ImageEditorOptions.PrimaryColor, Colors.Yellow, ImageEditorOptions.DefaultShadowColor, custom })
                {
                    view.Color = colour; Dispatcher.UIThread.RunJobs();
                    Assert.Equal(colour, panel.SelectedColorValue);
                }
            }
            finally { window.Close(); }
            return true;
        }, CancellationToken.None);
    [Fact]
    public Task Realized_palette_has_complete_exact_tooltips_and_accessibility_names() =>
        SnapshotTestApplication.Session.Dispatch(() =>
        {
            var window = new EditorWindow(); var vm = (MainViewModel)window.DataContext!;
            vm.ShowStartScreen = false; vm.Options.ShowExitConfirmation = false;
            try
            {
                window.Show(); Dispatcher.UIThread.RunJobs();
                var picker = window.GetVisualDescendants().OfType<ColorPickerDropdown>().First();
                var popup = picker.FindControl<Popup>("ColorPopup")!;
                popup.IsOpen = true; Dispatcher.UIThread.RunJobs();
                AvaloniaHeadlessPlatform.ForceRenderTimerTick(1); Dispatcher.UIThread.RunJobs();
                var view = popup.Child!.GetVisualDescendants().OfType<ColorView>().Single();
                view.ApplyTemplate();
                view.Measure(new Size(400, 600)); view.Arrange(new Rect(0, 0, 400, 600));
                Dispatcher.UIThread.RunJobs();
                var swatches = view.GetVisualDescendants().OfType<Panel>()
                    .Where(p => p.DataContext is Color && ToolTip.GetTip(p) is TextBlock).ToArray();
                Assert.True(swatches.Length == 51, $"Swatches={swatches.Length}; palette={view.PaletteColors?.Count()}; theme={view.Theme}; lists={view.GetVisualDescendants().OfType<ListBox>().Count()}");
                var converter = new PaletteColorLabelConverter();
                foreach (var swatch in swatches)
                {
                    string expected = (string)converter.Convert(swatch.DataContext, typeof(string), null, CultureInfo.InvariantCulture);
                    ToolTip.SetIsOpen(swatch, true); Dispatcher.UIThread.RunJobs();
                    var tip = Assert.IsType<TextBlock>(ToolTip.GetTip(swatch));
                    Assert.Equal(expected, tip.Text);
                    Assert.Single(tip.TextLayout.TextLines);
                    var expectedText = new FormattedText(expected, CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
                        new Typeface(tip.FontFamily, tip.FontStyle, tip.FontWeight, tip.FontStretch), tip.FontSize, tip.Foreground);
                    Assert.Equal(expectedText.Width, tip.TextLayout.Width, precision: 3);
                    Assert.Equal(expected, AutomationProperties.GetName(swatch));
                    ToolTip.SetIsOpen(swatch, false);
                }
                Assert.Equal(51, swatches.Select(AutomationProperties.GetName).Distinct().Count());
                Assert.Equal("Annotation red (#F23C3C)", converter.Convert(ImageEditorOptions.PrimaryColor, typeof(string), null, CultureInfo.InvariantCulture));
                Assert.Equal("Black (#000000)", converter.Convert(Colors.Black, typeof(string), null, CultureInfo.InvariantCulture));
                Assert.Equal("White (#FFFFFF)", converter.Convert(Colors.White, typeof(string), null, CultureInfo.InvariantCulture));
                Assert.Equal("Off-white (#FAFAFA)", converter.Convert(ImageEditorOptions.SecondaryColor, typeof(string), null, CultureInfo.InvariantCulture));
                Assert.Equal("Shadow black (#000000, alpha 128/255)", converter.Convert(ImageEditorOptions.DefaultShadowColor, typeof(string), null, CultureInfo.InvariantCulture));
                popup.IsOpen = false;
            }
            finally { window.Close(); }
            return true;
        }, CancellationToken.None);

    [Theory]
    [InlineData(EditorTool.Rectangle)][InlineData(EditorTool.Text)][InlineData(EditorTool.Step)]
    [InlineData(EditorTool.SpeechBalloon)][InlineData(EditorTool.Highlight)]
    public Task Tool_initialization_respects_host_colours_instead_of_legacy_red(EditorTool tool) =>
        SnapshotTestApplication.Session.Dispatch(() =>
        {
            var options = new ImageEditorOptions { LastUsedAnnotationTool = tool };
            using var vm = new MainViewModel(options);
            Assert.Equal(ImageEditorOptions.PrimaryColor, options.BorderColor);
            if (tool == EditorTool.Text) Assert.Equal(options.TextBorderColor, vm.SelectedColorValue);
            else if (tool == EditorTool.Step) Assert.Equal(options.StepBorderColor, vm.SelectedColorValue);
            else if (tool == EditorTool.SpeechBalloon) Assert.Equal(options.SpeechBalloonBorderColor, vm.SelectedColorValue);
            else Assert.Equal(options.BorderColor, vm.SelectedColorValue);
            var custom = Color.FromArgb(91, 10, 20, 30);
            using var configured = new MainViewModel(new ImageEditorOptions { BorderColor = custom, LastUsedAnnotationTool = EditorTool.Rectangle });
            Assert.Equal(custom, configured.SelectedColorValue);
            return true;
        }, CancellationToken.None);
}
