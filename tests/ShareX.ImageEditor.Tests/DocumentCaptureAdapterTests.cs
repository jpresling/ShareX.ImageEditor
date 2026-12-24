using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Themes.Fluent;
using Avalonia.Threading;
using ShareX.ImageEditor.Core.Annotations;
using ShareX.ImageEditor.Presentation.ViewModels;
using ShareX.ImageEditor.Presentation.Views;
using SkiaSharp;
using Xunit;

namespace ShareX.ImageEditor.Tests;

public sealed class SnapshotTestApplication : Application
{
    internal static readonly HeadlessUnitTestSession Session = HeadlessUnitTestSession.StartNew(typeof(SnapshotTestApplication), AvaloniaTestIsolationLevel.PerAssembly);
    public override void Initialize() => Styles.Add(new FluentTheme());
    public static AppBuilder BuildAvaloniaApp() => AppBuilder.Configure<SnapshotTestApplication>()
        .UseSkia().UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false });
}

public sealed class DocumentCaptureAdapterTests
{
    private readonly HeadlessUnitTestSession session = SnapshotTestApplication.Session;
    [Fact]
    public Task Composition_captures_loaded_background_after_file_deletion_without_mutating_view_model() => session.Dispatch(() =>
    {
        using var vm = new MainViewModel();
        vm.UpdatePreview(AnnotationSamples.Bitmap());
        var path = Path.Combine(Path.GetTempPath(), $"snapshot-background-{Guid.NewGuid():N}.png");
        try
        {
            using (var bitmap = AnnotationSamples.Bitmap())
            using (var data = bitmap.Encode(SKEncodedImageFormat.Png, 100))
                File.WriteAllBytes(path, data.ToArray());
            vm.SelectedBackgroundModeOption = vm.BackgroundModeOptions.Single(
                option => option.Mode == MainViewModel.CanvasBackgroundMode.Image);
            vm.SetBackgroundImagePath(path);
            vm.BackgroundEffectsEnabled = true; vm.IsSettingsPanelOpen = true;
            vm.BackgroundMargin = 21;
            vm.BackgroundPadding = 7;
            vm.BackgroundRoundedCorner = 9;
            File.Delete(path);
            var changes = new List<string?>();
            vm.PropertyChanged += (_, args) => changes.Add(args.PropertyName);

            var captured = vm.CaptureDocumentComposition();
            using var background = captured.Background;
            Assert.NotNull(background);
            Assert.Equal(SKColors.Red, background.GetPixel(0, 0));
            Assert.True(captured.Composition.Enabled);
            Assert.Equal("Image", captured.Composition.BackgroundMode);
            Assert.Equal(21, captured.Composition.Margin);
            Assert.Equal(7, captured.Composition.Padding);
            Assert.Equal(9, captured.Composition.CornerRadius);
            Assert.Equal(vm.CanvasPadding.Left, captured.Composition.ResolvedCanvasPadding.Left);
            Assert.Empty(changes);

            vm.SetBackgroundImagePath(null);
            Assert.Equal(SKColors.Red, background.GetPixel(0, 0));
        }
        finally { File.Delete(path); }
    }, CancellationToken.None);

    [Fact]
    public Task View_capture_rejects_unfinished_text_modal_and_effect_edits_then_captures_when_quiescent() => session.Dispatch(() =>
    {
        using var vm = new MainViewModel();
        var view = new EditorView { DataContext = vm };
        var window = new Window { Content = view };
        try
        {
            window.Show();
            Dispatcher.UIThread.RunJobs(); // Attach the existing view/core event bridge.
            vm.UpdatePreview(AnnotationSamples.Bitmap());
            Assert.NotNull(view.EditorCore.SourceImage);
            var overlay = view.FindControl<Canvas>("OverlayCanvas")!;
            var textBox = new TextBox { Tag = new TextAnnotation(), Text = "Uncommitted text" };
            overlay.Children.Add(textBox);
            Assert.Throws<InvalidOperationException>(() => view.CaptureDocument());
            Assert.Equal("Uncommitted text", textBox.Text);
            overlay.Children.Remove(textBox);

            vm.IsModalOpen = true;
            Assert.Throws<InvalidOperationException>(() => view.CaptureDocument());
            vm.IsModalOpen = false;
            vm.IsRotateCustomAngleDialogOpen = true;
            Assert.Throws<InvalidOperationException>(() => view.CaptureDocument());
            vm.IsRotateCustomAngleDialogOpen = false;
            vm.StartEffectPreview();
            Assert.True(vm.IsEffectPreviewActive);
            Assert.Throws<InvalidOperationException>(() => view.CaptureDocument());
            vm.CancelEffectPreview();

            using var snapshot = view.CaptureDocument();
            Assert.Empty(snapshot.Annotations);
            Assert.Equal(SKColors.Red, snapshot.BaseRaster.GetPixel(0, 0));
        }
        finally
        {
            view.DisposeWorkspace();
            window.Close();
        }
    }, CancellationToken.None);
}
