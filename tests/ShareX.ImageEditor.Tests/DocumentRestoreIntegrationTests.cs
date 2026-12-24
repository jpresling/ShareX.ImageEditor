using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Threading;
using ShareX.ImageEditor.Core.Annotations;
using ShareX.ImageEditor.Core.Documents;
using ShareX.ImageEditor.Hosting;
using ShareX.ImageEditor.Core.Projects;
using ShareX.ImageEditor.Presentation.ViewModels;
using ShareX.ImageEditor.Presentation.Views;
using SkiaSharp;
using Xunit;

namespace ShareX.ImageEditor.Tests;

public sealed class DocumentRestoreIntegrationTests
{
    private readonly HeadlessUnitTestSession session = SnapshotTestApplication.Session;
    private sealed class Editor : IDisposable
    {
        internal readonly MainViewModel Vm = new() { ShowStartScreen = false };
        internal readonly EditorView View;
        internal readonly Window Window;
        internal Editor()
        {
            View = new EditorView { DataContext = Vm };
            Window = new Window { Content = View, Width = 1000, Height = 800 };
            Window.Show(); Dispatcher.UIThread.RunJobs();
        }
        internal void Flush() => Dispatcher.UIThread.RunJobs();
        public void Dispose() { View.DisposeWorkspace(); Window.Close(); Vm.Dispose(); }
    }
    private static SKBitmap Photo()
    {
        var bitmap = new SKBitmap(320, 200, SKColorType.Bgra8888, SKAlphaType.Unpremul);
        bitmap.Erase(SKColors.White);
        using var canvas = new SKCanvas(bitmap);
        using var paint = new SKPaint { Color = SKColors.CornflowerBlue };
        canvas.DrawRect(20, 15, 280, 170, paint);
        return bitmap;
    }
    public static IEnumerable<object[]> Types => AnnotationSamples.Names.Where(n => n != "Crop").Select(n => new object[] { n });

    [Theory]
    [MemberData(nameof(Types))]
    public Task Capture_codec_restore_into_fresh_view_preserves_editable_models_and_visuals(string type) => session.Dispatch(() =>
    {
        using var original = new Editor();
        original.Vm.UpdatePreview(Photo());
        var annotation = AnnotationSamples.Create(type);
        try { original.View.RestoreAnnotations([annotation]); }
        finally { (annotation as IDisposable)?.Dispose(); }
        original.Flush();
        using var beforeRender = original.View.GetSnapshot();
        using var first = original.View.CaptureDocument(new ImportedImageAsset([1, 2, 3], "original.jpg", "image/jpeg"));
        var path = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".sxedit");
        try
        {
            EditableProjectCodec.Save(path, first);
            using var loaded = EditableProjectCodec.Load(path);
            using var target = new Editor();
            ((IEditableDocumentEditor)target.View).RestoreDocument(loaded);
            loaded.Dispose(); // Neither VM previews, effects nor core may borrow its resources.
            target.Flush();
            using var afterRender = target.View.GetSnapshot();
            AnnotationSamples.EqualPixels(beforeRender!, afterRender!);
            using var again = target.View.CaptureDocument();
            AnnotationSamples.EqualEditableProperties(first.Annotations[0], again.Annotations[0]);
            Assert.Equal(first.CanvasSize, again.CanvasSize);
            Assert.Equal(first.Composition, again.Composition);
            Assert.Equal(new byte[] { 1, 2, 3 }, again.OriginalImport!.CopyEncodedBytes());
            Assert.Equal(320, again.BaseRaster.Width); // Original import is never substituted for current base.
            Assert.False(target.Vm.IsDirty); Assert.False(target.Vm.CanUndo); Assert.False(target.Vm.CanRedo);
            Assert.Null(target.Vm.SelectedAnnotation);
            var control = Assert.Single(target.View.FindControl<Canvas>("AnnotationCanvas")!.Children);
            Assert.Same(target.View.EditorCore.Annotations[0], control.Tag);
            if (target.View.EditorCore.Annotations[0] is BaseEffectAnnotation effect) Assert.NotNull(effect.EffectBitmap);
            // Core editing through the restored model, followed by another persistence capture.
            var live = target.View.EditorCore.Annotations[0];
            live.EndPoint = new(100, 110);
            using var edited = target.View.CaptureDocument();
            Assert.Equal(new SKPoint(100, 110), edited.Annotations[0].EndPoint);
            Assert.Equal(first.Annotations[0].Id, edited.Annotations[0].Id);
            Assert.NotEqual(edited.Annotations[0].EndPoint, first.Annotations[0].EndPoint);
        }
        finally { File.Delete(path); }
    }, CancellationToken.None);

    [Theory]
    [InlineData("Color")][InlineData("Gradient")][InlineData("Image")][InlineData("Wallpaper")][InlineData("Transparent")]
    public Task Composition_and_rendered_output_round_trip_with_settings_panel_closed(string mode) => session.Dispatch(() =>
    {
        using var original = new Editor();
        original.Vm.UpdatePreview(Photo());
        original.Vm.BackgroundSmartPadding = false;
        original.Vm.BackgroundEffectsEnabled = true; original.Vm.IsSettingsPanelOpen = true;
        original.Vm.SelectedBackgroundModeOption = original.Vm.BackgroundModeOptions.Single(o => o.Mode.ToString() == "Color");
        original.Vm.BackgroundColorHex = "#FF552244";
        original.Vm.BackgroundMargin = 20; original.Vm.BackgroundPadding = 8; original.Vm.BackgroundRoundedCorner = 12;
        original.View.RestoreAnnotations([new RectangleAnnotation { StartPoint = new(50, 40), EndPoint = new(150, 90), FillColor = "#FF00CC44" },
            new TextAnnotation { StartPoint = new(40, 110), EndPoint = new(180, 160), Text = "Editable", FontFamily = "DejaVu Sans", FontSize = 22 }]);
        original.Flush();
        using var basis = original.View.CaptureDocument();
        using var background = Photo();
        var c = basis.Composition with { BackgroundMode = mode, GradientStartX = 0.2, GradientEndY = 0.7,
            ImageLayout = "Fill", ImageAlignmentX = "Right", ImageAlignmentY = "Bottom", ImageTileMode = "FlipXY",
            ImageOpacity = 0.8, ImageDestinationRect = new(0.1, 0.2, 0.7, 0.6, true),
            ResolvedCropInsets = new(3, 4, 5, 6), SmartPadding = true,
            ResolvedCanvasPadding = new(20, 23, 26, 29), ResolvedSmartPadding = new(8, 9, 10, 11),
            ResolvedSmartPaddingColor = "#FF123456", ResolvedShadow = new(3, 5, 6, 1, "#805588AA", false),
            ResolvedCornerRadius = 12 };
        using var configured = EditorDocumentSnapshot.Capture(basis.BaseRaster, basis.CanvasSize, basis.Annotations, c, background, null);
        original.View.RestoreDocument(configured); original.Vm.IsSettingsPanelOpen = false; original.Flush();
        using var before = original.View.GetSnapshot(); Assert.NotNull(before);
        using var captured = original.View.CaptureDocument(); Assert.Equal(c, captured.Composition);
        var path = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".sxedit");
        using var target = new Editor();
        try
        {
            EditableProjectCodec.Save(path, captured);
            using var loaded = EditableProjectCodec.Load(path);
            target.View.RestoreDocument(loaded);
        }
        finally { File.Delete(path); }
        target.Flush();
        Assert.False(target.Vm.IsSettingsPanelOpen); Assert.True(target.Vm.AreBackgroundEffectsActive);
        Assert.Equal(20, target.Vm.CanvasPadding.Left); Assert.Equal(23, target.Vm.CanvasPadding.Top);
        Assert.Equal(-3, target.Vm.SmartPaddingOffsetX); Assert.Equal(-4, target.Vm.SmartPaddingOffsetY);
        using var after = target.View.GetSnapshot(); Assert.NotNull(after);
        AnnotationSamples.EqualPixels(before, after);
        Assert.NotEqual(SKColors.Transparent, after.GetPixel(0, 0));
        target.Vm.IsSettingsPanelOpen = true; target.Vm.IsSettingsPanelOpen = false; target.Flush();
        using var toggled = target.View.CaptureDocument(); Assert.Equal(c, toggled.Composition);
        Assert.Equal(c.ResolvedCanvasPadding, toggled.Composition.ResolvedCanvasPadding);
        // Composition controls remain useful after restoring resolved geometry.
        target.Vm.BackgroundMargin = 30;
        Assert.Equal(30, target.Vm.CanvasPadding.Left);
        using var changed = target.View.CaptureDocument(); Assert.Equal(30, changed.Composition.Margin);
    }, CancellationToken.None);

    [Fact]
    public Task Restored_rectangle_can_be_selected_with_pointer_and_edited_using_existing_toolbar() => session.Dispatch(() =>
    {
        using var editor = new Editor(); using var bitmap = Photo();
        var rect = new RectangleAnnotation { StartPoint = new(40, 40), EndPoint = new(160, 100), FillColor = "#FF00AA44" };
        using var snapshot = EditorDocumentSnapshot.Capture(bitmap, new(320, 200), [rect], new(), null, null);
        editor.View.RestoreDocument(snapshot); editor.Vm.ActiveTool = EditorTool.Select; editor.Flush();
        var canvas = editor.View.FindControl<Canvas>("AnnotationCanvas")!;
        var point = canvas.TranslatePoint(new Point(80, 70), editor.Window)!.Value;
        editor.Window.MouseDown(point, MouseButton.Left); editor.Window.MouseUp(point, MouseButton.Left); editor.Flush();
        Assert.Equal(rect.Id, editor.Vm.SelectedAnnotation?.Id);
        editor.Vm.StrokeWidth = 11;
        using var captured = editor.View.CaptureDocument();
        Assert.Equal(11, captured.Annotations[0].StrokeWidth);
        editor.Window.MouseDown(point, MouseButton.Left);
        editor.Window.MouseMove(point + new Vector(20, 10));
        editor.Window.MouseUp(point + new Vector(20, 10), MouseButton.Left); editor.Flush();
        using var moved = editor.View.CaptureDocument(); Assert.NotEqual(rect.StartPoint, moved.Annotations[0].StartPoint);
        // The existing UI manipulation path does not create history entries. Preserve that
        // upstream behaviour; verify fresh core history still works after document restore.
        editor.View.EditorCore.AddAnnotation(new TextAnnotation { Text = "new edit" }); editor.Flush();
        Assert.True(editor.Vm.CanUndo);
        editor.Vm.UndoCommand.Execute(null); editor.Flush();
        using var undone = editor.View.CaptureDocument(); Assert.Single(undone.Annotations);
        Assert.Equal(moved.Annotations[0].StartPoint, undone.Annotations[0].StartPoint);
    }, CancellationToken.None);

    [Fact]
    public Task Replace_resets_transients_and_stale_queued_work_does_not_dirty_or_replace_new_document() => session.Dispatch(() =>
    {
        using var editor = new Editor(); editor.Vm.UpdatePreview(Photo()); editor.Flush();
        editor.View.EditorCore.AddAnnotation(new TextAnnotation { Text = "old" }); // Queued history notification.
        editor.Vm.StartEffectPreview(); editor.Vm.IsModalOpen = true;
        editor.View.FindControl<Canvas>("OverlayCanvas")!.Children.Add(new TextBox { Tag = new TextAnnotation(), Text = "unfinished" });
        using var bitmap = Photo();
        using var snapshot = EditorDocumentSnapshot.Capture(bitmap, new(400, 250), [], new(), null, null);
        editor.View.RestoreDocument(snapshot); editor.Flush();
        Assert.False(editor.Vm.IsEffectPreviewActive); Assert.False(editor.Vm.IsModalOpen); Assert.False(editor.Vm.IsDirty);
        Assert.Empty(editor.View.FindControl<Canvas>("OverlayCanvas")!.Children);
        using var captured = editor.View.CaptureDocument();
        Assert.Empty(captured.Annotations); Assert.Equal(new SKSize(400, 250), captured.CanvasSize);
        Assert.Equal(320, captured.BaseRaster.Width); Assert.Equal(400, editor.Vm.ImageWidth);
        Assert.False(editor.Vm.CanUndo);
        var current = editor.View.EditorCore.SourceImage!;
        editor.View.RestoreDocument(snapshot); Assert.Equal(IntPtr.Zero, current.Handle);
    }, CancellationToken.None);

    [Fact]
    public Task Invalid_restore_preserves_existing_document_and_requires_loaded_view() => session.Dispatch(() =>
    {
        using var bitmap = Photo();
        using var snapshot = EditorDocumentSnapshot.Capture(bitmap, new(320, 200), [], new(), null, null);
        var unloaded = new EditorView { DataContext = new MainViewModel() };
        Assert.Throws<InvalidOperationException>(() => unloaded.RestoreDocument(snapshot));
        unloaded.DisposeWorkspace(); ((MainViewModel)unloaded.DataContext!).Dispose();
        using var editor = new Editor(); editor.View.RestoreDocument(snapshot);
        var current = editor.View.EditorCore.SourceImage;
        using var invalid = EditorDocumentSnapshot.Capture(bitmap, new(320, 200), [], new() { Color = "not a colour" }, null, null);
        Assert.Throws<FormatException>(() => editor.View.RestoreDocument(invalid));
        Assert.Same(current, editor.View.EditorCore.SourceImage);
        snapshot.Dispose();
        Assert.Throws<ObjectDisposedException>(() => editor.View.RestoreDocument(snapshot));
        Assert.Same(current, editor.View.EditorCore.SourceImage);
    }, CancellationToken.None);

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public Task Panel_visibility_does_not_change_restored_document_enablement(bool enabled) => session.Dispatch(() =>
    {
        using var editor = new Editor(); using var bitmap = Photo();
        var c = new DocumentComposition { Enabled = enabled, BackgroundMode = "Color", Color = "#FF663311",
            ResolvedCanvasPadding = new(10, 11, 12, 13) };
        using var snapshot = EditorDocumentSnapshot.Capture(bitmap, new(320, 200), [], c, null, null);
        editor.View.RestoreDocument(snapshot); editor.Flush();
        using var before = editor.View.GetSnapshot();
        editor.Vm.IsSettingsPanelOpen = true; editor.Vm.IsSettingsPanelOpen = false; editor.Flush();
        Assert.Equal(enabled, editor.Vm.AreBackgroundEffectsActive);
        using var captured = editor.View.CaptureDocument(); Assert.Equal(c, captured.Composition);
        using var after = editor.View.GetSnapshot(); AnnotationSamples.EqualPixels(before!, after!);
    }, CancellationToken.None);

    [Fact]
    public Task Replacing_a_real_unfinished_text_edit_cannot_commit_old_text_into_new_document() => session.Dispatch(() =>
    {
        using var editor = new Editor(); editor.Vm.UpdatePreview(Photo()); editor.Vm.ActiveTool = EditorTool.Text; editor.Flush();
        var canvas = editor.View.FindControl<Canvas>("AnnotationCanvas")!;
        var point = canvas.TranslatePoint(new Point(100, 70), editor.Window)!.Value;
        editor.Window.MouseDown(point, MouseButton.Left); editor.Window.MouseUp(point, MouseButton.Left); editor.Flush();
        var box = Assert.Single(canvas.Children.OfType<TextBox>());
        box.Text = "Discard this unfinished edit";
        Assert.Throws<InvalidOperationException>(() => editor.View.CaptureDocument());
        using var bitmap = Photo();
        using var snapshot = EditorDocumentSnapshot.Capture(bitmap, new(320, 200), [], new(), null, null);
        editor.View.RestoreDocument(snapshot); editor.Flush();
        editor.View.Focus(); editor.Flush();
        using var captured = editor.View.CaptureDocument();
        Assert.Empty(captured.Annotations); Assert.False(editor.Vm.CanUndo); Assert.False(editor.Vm.IsDirty);
    }, CancellationToken.None);
}
