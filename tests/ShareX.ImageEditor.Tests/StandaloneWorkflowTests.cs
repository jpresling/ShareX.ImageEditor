using System.Security.Cryptography;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using Avalonia.VisualTree;
using ShareX.ImageEditor.App.Documents;
using ShareX.ImageEditor.Core.Annotations;
using ShareX.ImageEditor.Core.Documents;
using ShareX.ImageEditor.Core.Editor;
using ShareX.ImageEditor.Core.Projects;
using ShareX.ImageEditor.Presentation.ViewModels;
using ShareX.ImageEditor.Presentation.Views;
using SkiaSharp;
using Xunit;

namespace ShareX.ImageEditor.Tests;

public sealed class StandaloneWorkflowTests : IDisposable
{
    private readonly string dir = Path.Combine(Path.GetTempPath(), "standalone-" + Guid.NewGuid().ToString("N"));
    private readonly Xunit.Abstractions.ITestOutputHelper output;
    public StandaloneWorkflowTests(Xunit.Abstractions.ITestOutputHelper output) { this.output = output; Directory.CreateDirectory(dir); }
    public void Dispose() => Directory.Delete(dir, true);
    private Task UI(Func<Task> action) => SnapshotTestApplication.Session.Dispatch(async () => { await action(); return true; }, CancellationToken.None);
    private sealed class Host : IDisposable
    {
        internal readonly EditorWindow Window = new();
        internal readonly StandaloneDocumentSession Session;
        internal MainViewModel Vm => (MainViewModel)Window.DataContext!;
        internal EditorView View => Window.FindControl<EditorView>("EditorViewControl")!;
        internal Host()
        {
            Session = new(Window)
            {
                PickOpenPath = () => Task.FromResult<string?>(null),
                PickSaveAsPath = () => Task.FromResult<string?>(null)
            };
            Window.Show();
            Dispatcher.UIThread.RunJobs();
        }
        internal void Flush() { Dispatcher.UIThread.RunJobs(); AvaloniaHeadlessPlatform.ForceRenderTimerTick(1); Dispatcher.UIThread.RunJobs(); }
        public void Dispose() { Session.Dispose(); Vm.Options.ShowExitConfirmation = false; Window.Close(); }
    }
    private string Image(string name = "photo.png")
    {
        var path = Path.Combine(dir, name);
        using var b = new SKBitmap(320, 200); b.Erase(SKColors.CornflowerBlue);
        using var paint = new SKPaint { Color = SKColors.Gold };
        using (var canvas = new SKCanvas(b)) canvas.DrawCircle(140, 90, 60, paint);
        using var data = b.Encode(name.EndsWith("jpg") ? SKEncodedImageFormat.Jpeg : SKEncodedImageFormat.Png, 95);
        File.WriteAllBytes(path, data.ToArray()); return path;
    }

    [Fact]
    public Task Standalone_task_completion_button_command_and_Enter_cannot_close_dirty_document() => UI(async () =>
    {
        using var host = new Host(); await host.Session.OpenAsync(Image()); host.Flush();
        host.View.EditorCore.AddAnnotation(new RectangleAnnotation { StartPoint = new(10, 10), EndPoint = new(60, 60) });
        host.Window.RefreshDocumentDirtyState(); Assert.True(host.Vm.IsDirty);
        var button = host.View.GetVisualDescendants().OfType<Button>().Single(b => b.Command == host.Vm.ContinueCommand);
        Assert.False(button.IsVisible); Assert.False(button.IsEffectivelyEnabled);
        Assert.False(host.Vm.ContinueCommand.CanExecute(null));
        // RelayCommand.Execute can be invoked directly even when CanExecute is false.
        host.Vm.ContinueCommand.Execute(null);
        host.View.Focus(); host.Window.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null); host.Window.KeyRelease(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null); host.Flush();
        Assert.True(host.Window.IsVisible); Assert.True(host.Vm.IsDirty);
        Assert.Equal(MainViewModel.EditorTaskResult.None, host.Vm.TaskResult);
    });

    [Theory]
    [InlineData(false, false)][InlineData(true, false)]
    [InlineData(false, true)][InlineData(true, true)]
    public Task Embedded_task_completion_still_closes_and_returns_Continue(bool taskMode, bool useEnter) => UI(() =>
    {
        var window = new EditorWindow(); var vm = (MainViewModel)window.DataContext!;
        try
        {
            vm.ShowTaskButtons = true; vm.UseContinueWorkflow = taskMode; vm.ShowStartScreen = false;
            window.Show(); Dispatcher.UIThread.RunJobs();
            using var bitmap = SKBitmap.Decode(Image()); vm.UpdatePreview(bitmap); Dispatcher.UIThread.RunJobs();
            Assert.True(vm.SupportsTaskCompletion); Assert.True(vm.ContinueCommand.CanExecute(null));
            if (useEnter)
            {
                window.FindControl<EditorView>("EditorViewControl")!.Focus();
                window.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);
            }
            else vm.ContinueCommand.Execute(null);
            Assert.Equal(MainViewModel.EditorTaskResult.Continue, vm.TaskResult);
            Assert.False(window.IsVisible);
        }
        finally { if (window.IsVisible) { vm.Options.ShowExitConfirmation = false; window.Close(); } }
        return Task.CompletedTask;
    });

    [Fact]
    public Task Standalone_Enter_confirms_crop_and_text_edit_without_task_completion() => UI(async () =>
    {
        using var host = new Host(); await host.Session.OpenAsync(Image()); host.Flush();
        host.Vm.Options.QuickCrop = false;
        host.Vm.ActiveTool = EditorTool.Crop; host.Flush();
        var crop = host.View.FindControl<Avalonia.Controls.Shapes.Rectangle>("CropOverlay")!;
        Assert.True(crop.IsVisible);
        host.View.Focus(); host.Window.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null); host.Window.KeyRelease(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null); host.Flush();
        Assert.False(crop.IsVisible); Assert.True(host.Window.IsVisible);

        host.Vm.ActiveTool = EditorTool.Text; host.Flush();
        var canvas = host.View.FindControl<Canvas>("AnnotationCanvas")!;
        var point = canvas.TranslatePoint(new Point(100, 70), host.Window)!.Value;
        host.Window.MouseDown(point, MouseButton.Left); host.Window.MouseUp(point, MouseButton.Left); host.Flush();
        var box = Assert.Single(canvas.Children.OfType<TextBox>()); box.Text = "Keep this text"; box.Focus();
        box.CaretIndex = box.Text.Length;
        host.Window.KeyPress(Key.Enter, RawInputModifiers.Control, PhysicalKey.Enter, null);
        host.Window.KeyRelease(Key.Enter, RawInputModifiers.Control, PhysicalKey.Enter, null); host.Flush();
        Assert.Equal("Keep this text\n", box.Text);
        host.Window.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null); host.Window.KeyRelease(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null); host.Flush();
        Assert.Equal("Keep this text", Assert.Single(host.View.EditorCore.Annotations.OfType<TextAnnotation>()).Text.TrimEnd());
        Assert.True(host.Window.IsVisible); Assert.Equal(MainViewModel.EditorTaskResult.None, host.Vm.TaskResult);
    });
    [Fact]
    public Task Standalone_toolbar_hides_unsupported_actions_and_preserves_working_controls() => UI(async () =>
    {
        using var host = new Host(); await host.Session.OpenAsync(Image()); host.Flush();
        var toolbar = host.View.GetVisualDescendants().OfType<EditorBuiltInToolbars>().Single();
        Button For(System.Windows.Input.ICommand command) => toolbar.GetVisualDescendants().OfType<Button>().Single(b => b.Command == command);
        foreach (var command in new System.Windows.Input.ICommand[] { host.Vm.ContinueCommand, host.Vm.PinToScreenCommand, host.Vm.PrintCommand, host.Vm.UploadCommand })
        {
            Assert.False(For(command).IsVisible); Assert.False(command.CanExecute(null));
        }
        foreach (var command in new System.Windows.Input.ICommand[] { host.Vm.CancelCommand, host.Vm.CopyCommand, host.Vm.SaveCommand, host.Vm.SaveAsCommand })
            Assert.True(For(command).IsEffectivelyVisible);
        Assert.True(toolbar.GetVisualDescendants().OfType<ShareX.ImageEditor.Presentation.Controls.ZoomPickerDropdown>().Single().IsEffectivelyVisible);
        var cancel = For(host.Vm.CancelCommand);
        Assert.Equal(40, cancel.Bounds.Width); Assert.Equal(40, ((Grid)cancel.Parent!).Bounds.Width);
        Assert.Equal(new Thickness(0), cancel.Padding); Assert.Equal(new CornerRadius(4), cancel.CornerRadius);
        var notification = host.Vm.NotificationMessage;
        host.Vm.ContinueCommand.Execute(null); host.Vm.PinToScreenCommand.Execute(null); host.Vm.PrintCommand.Execute(null);
        await host.Vm.UploadCommand.ExecuteAsync(null);
        foreach (var key in new[] { Key.P, Key.U })
        {
            host.Window.KeyPress(key, RawInputModifiers.Control, PhysicalKey.None, null);
            host.Window.KeyRelease(key, RawInputModifiers.Control, PhysicalKey.None, null);
        }
        host.Window.KeyPress(Key.P, RawInputModifiers.Control | RawInputModifiers.Shift, PhysicalKey.P, null);
        host.Window.KeyRelease(Key.P, RawInputModifiers.Control | RawInputModifiers.Shift, PhysicalKey.P, null);
        host.View.Focus(); host.Window.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);
        host.Window.KeyRelease(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null); host.Flush();
        Assert.Equal(notification, host.Vm.NotificationMessage); Assert.True(host.Window.IsVisible);
        Assert.Equal(MainViewModel.EditorTaskResult.None, host.Vm.TaskResult);
    });

    [Fact]
    public Task Embedded_toolbar_preserves_defaults_and_tracks_callback_support_when_opted_in() => UI(async () =>
    {
        var window = new EditorWindow(); var vm = (MainViewModel)window.DataContext!;
        vm.ShowStartScreen = false; vm.Options.ShowExitConfirmation = false;
        int pins = 0, prints = 0, uploads = 0;
        Action pin = () => pins++, print = () => prints++, upload = () => uploads++;
        try
        {
            window.Show(); Dispatcher.UIThread.RunJobs();
            var toolbar = window.GetVisualDescendants().OfType<EditorBuiltInToolbars>().Single();
            Button For(System.Windows.Input.ICommand command) => toolbar.GetVisualDescendants().OfType<Button>().Single(b => b.Command == command);
            Assert.False(vm.HideUnsupportedHostActions);
            foreach (var command in new System.Windows.Input.ICommand[] { vm.ContinueCommand, vm.PinToScreenCommand, vm.PrintCommand, vm.UploadCommand }) Assert.True(For(command).IsVisible);
            vm.HideUnsupportedHostActions = true;
            Assert.False(For(vm.PinToScreenCommand).IsVisible); Assert.False(For(vm.PrintCommand).IsVisible); Assert.False(For(vm.UploadCommand).IsVisible);
            vm.PinRequested += pin; vm.PrintRequested += print; vm.UploadRequested += upload;
            foreach (var command in new System.Windows.Input.ICommand[] { vm.PinToScreenCommand, vm.PrintCommand, vm.UploadCommand })
            {
                Assert.True(For(command).IsVisible); Assert.False(command.CanExecute(null));
            }
            using var image = AnnotationSamples.Bitmap(); vm.UpdatePreview(image); Dispatcher.UIThread.RunJobs();
            foreach (var command in new System.Windows.Input.ICommand[] { vm.PinToScreenCommand, vm.PrintCommand, vm.UploadCommand }) Assert.True(For(command).IsEffectivelyEnabled);
            vm.PinToScreenCommand.Execute(null); vm.PrintCommand.Execute(null); await vm.UploadCommand.ExecuteAsync(null);
            Assert.Equal(1, pins); Assert.Equal(1, prints); Assert.Equal(1, uploads); Assert.True(window.IsVisible);
            Assert.True(For(vm.ContinueCommand).IsVisible); Assert.Equal(90, ((Grid)For(vm.CancelCommand).Parent!).Bounds.Width);
            vm.PinRequested -= pin; vm.PrintRequested -= print; vm.UploadRequested -= upload;
            Assert.False(For(vm.PinToScreenCommand).IsVisible); Assert.False(For(vm.PrintCommand).IsVisible); Assert.False(For(vm.UploadCommand).IsVisible);
            vm.HideUnsupportedHostActions = false; vm.ShowBottomToolbar = false;
            Assert.False(For(vm.PinToScreenCommand).IsVisible); Assert.False(For(vm.PrintCommand).IsVisible); Assert.False(For(vm.UploadCommand).IsVisible);
        }
        finally { window.Close(); }
    });

    [Fact]
    public Task Standalone_start_screen_hides_URL_without_gaps_and_blocks_direct_URL_commands() => UI(() =>
    {
        using var host = new Host(); host.Vm.RequestStartScreen(); host.Flush();
        var dialog = Assert.IsType<StartScreenDialogViewModel>(host.Vm.ModalContent);
        var view = host.View.GetVisualDescendants().OfType<StartScreenDialogView>().Single();
        Button For(System.Windows.Input.ICommand command) => view.GetVisualDescendants().OfType<Button>().Single(b => b.Command == command);
        Assert.False(host.Vm.AllowDocumentReplacement); Assert.False(dialog.SupportsUrlImport);
        Assert.False(For(dialog.LoadFromUrlCommand).IsVisible); Assert.False(dialog.LoadFromUrlCommand.CanExecute(null));
        foreach (var command in new[] { dialog.NewImageCommand, dialog.OpenFileCommand, dialog.LoadFromClipboardCommand, dialog.ExitCommand })
            Assert.True(For(command).IsEffectivelyVisible);
        Assert.Equal(6, For(dialog.ExitCommand).Bounds.Top - For(dialog.LoadFromClipboardCommand).Bounds.Bottom, precision: 3);
        int requests = 0; host.Vm.LoadFromUrlRequested += (_, _) => requests++;
        dialog.LoadFromUrlCommand.Execute(null); dialog.ShowUrlInput("https://example.com/image.png");
        Assert.False(dialog.IsUrlInputVisible);
        dialog.Url = "https://example.com/image.png";
        Assert.False(dialog.SubmitUrlCommand.CanExecute(null)); dialog.SubmitUrlCommand.Execute(null);
        Assert.Equal(0, requests); Assert.Same(dialog, host.Vm.ModalContent); Assert.True(host.Window.IsVisible);
        return Task.CompletedTask;
    });

    [Fact]
    public Task Embedded_start_screen_keeps_URL_and_refreshes_cached_dialog_policy() => UI(() =>
    {
        var window = new EditorWindow(); var vm = (MainViewModel)window.DataContext!;
        vm.Options.ShowExitConfirmation = false; vm.ShowStartScreen = false;
        try
        {
            window.Show(); Dispatcher.UIThread.RunJobs(); vm.RequestStartScreen(); Dispatcher.UIThread.RunJobs();
            var dialog = Assert.IsType<StartScreenDialogViewModel>(vm.ModalContent);
            var button = window.GetVisualDescendants().OfType<Button>().Single(b => b.Command == dialog.LoadFromUrlCommand);
            Assert.True(vm.AllowDocumentReplacement); Assert.True(dialog.SupportsUrlImport);
            Assert.True(button.IsEffectivelyVisible); Assert.True(button.IsEffectivelyEnabled);
            dialog.LoadFromUrlCommand.Execute(null); Dispatcher.UIThread.RunJobs();
            Assert.True(dialog.IsUrlInputVisible);
            vm.AllowDocumentReplacement = false; vm.RequestStartScreen(); Dispatcher.UIThread.RunJobs();
            Assert.Same(dialog, vm.ModalContent); Assert.False(button.IsVisible); Assert.False(dialog.IsUrlInputVisible);
            vm.AllowDocumentReplacement = true; vm.RequestStartScreen(); Dispatcher.UIThread.RunJobs();
            Assert.True(button.IsEffectivelyVisible); Assert.True(dialog.LoadFromUrlCommand.CanExecute(null));
        }
        finally { window.Close(); }
        return Task.CompletedTask;
    });

    [Fact]
    public void Start_screen_URL_default_callbacks_and_validation_are_preserved()
    {
        int shows = 0; string? submitted = null;
        var dialog = new StartScreenDialogViewModel([], () => { }, () => { }, () => { },
            () => shows++, url => submitted = url, () => { }, () => { }, _ => { });
        Assert.True(dialog.SupportsUrlImport); dialog.LoadFromUrlCommand.Execute(null); Assert.Equal(1, shows);
        dialog.ShowUrlInput("  https://example.com/image.png  ");
        Assert.True(dialog.SubmitUrlCommand.CanExecute(null)); dialog.SubmitUrlCommand.Execute(null);
        Assert.Equal("https://example.com/image.png", submitted);
        submitted = null; dialog.Url = "file:///tmp/image.png"; dialog.SubmitUrlCommand.Execute(null);
        Assert.Null(submitted); Assert.True(dialog.HasStatusMessage);
        dialog.SupportsUrlImport = false; Assert.False(dialog.IsUrlInputVisible);
        dialog.LoadFromUrlCommand.Execute(null); dialog.SubmitUrlCommand.Execute(null);
        Assert.Equal(1, shows); Assert.Null(submitted);
    }

    private static EditorDocumentSnapshot Snapshot()
    {
        using var core = new EditorCore(); core.LoadImage(AnnotationSamples.Bitmap());
        core.AddAnnotation(new TextAnnotation { Text = "editable" }); return core.CaptureDocument();
    }

    [Theory]
    [InlineData("photo.png")][InlineData("photo.jpg")][InlineData("Space Ω.png")]
    public Task Image_annotate_save_reopen_edit_save_preserves_source_and_output_pair(string name) => UI(async () =>
    {
        string source = Image(name), hash = ProjectOutputPair.Hash(source), project;
        using (var host = new Host())
        {
            Assert.True(await host.Session.OpenAsync(source)); host.Flush(); Assert.False(host.Vm.IsDirty);
            host.View.RestoreAnnotations([new ArrowAnnotation { StartPoint = new(20, 20), EndPoint = new(150, 80) },
                new NumberAnnotation { StartPoint = new(10, 100), EndPoint = new(40, 130), Number = 2 },
                new TextAnnotation { StartPoint = new(40, 100), EndPoint = new(220, 160), Text = "first", FontSize = 22 },
                new RectangleAnnotation { StartPoint = new(180, 20), EndPoint = new(270, 90) },
                new BlurAnnotation { StartPoint = new(220, 130), EndPoint = new(280, 180), Amount = 6 }]); host.Flush();
            Assert.True(host.Vm.IsDirty);
            Assert.NotNull(await host.Session.SaveAsync());
            project = host.Session.Pair!.ProjectPath;
            Assert.EndsWith(Path.GetFileNameWithoutExtension(name) + ".annotated.sxedit", project);
            Assert.True(File.Exists(host.Session.Pair.PngPath)); Assert.False(host.Vm.IsDirty);
            using var loaded = EditableProjectCodec.Load(project); Assert.Equal(5, loaded.Annotations.Count);
            Assert.Equal(File.ReadAllBytes(source), loaded.OriginalImport!.CopyEncodedBytes());
            using var export = SKBitmap.Decode(host.Session.Pair.PngPath);
            using var rendered = host.Window.GetResultBitmap(); AnnotationSamples.EqualPixels(export, rendered!);
        }
        using (var host = new Host())
        {
            Assert.True(await host.Session.OpenAsync(project)); host.Flush();
            Assert.False(host.Session.Pair!.PngConflict);
            var text = host.View.EditorCore.Annotations.OfType<TextAnnotation>().Single(); var id = text.Id;
            text.Text = "changed"; host.Window.RefreshDocumentDirtyState(); Assert.True(host.Vm.IsDirty);
            Assert.Equal(project, await host.Session.SaveAsync()); host.Flush(); Assert.False(host.Vm.IsDirty);
            using var again = EditableProjectCodec.Load(project);
            Assert.Equal("changed", again.Annotations.OfType<TextAnnotation>().Single().Text);
            Assert.Equal(id, again.Annotations.OfType<TextAnnotation>().Single().Id);
            Assert.Single(Directory.GetFiles(dir, "*.sxedit"));
        }
        Assert.Equal(hash, ProjectOutputPair.Hash(source));
    });

    [Theory]
    [InlineData("adobe-rgb", false)][InlineData("display-p3", false)][InlineData("srgb", false)]
    [InlineData("adobe-rgb", true)]
    public Task Profiled_photo_can_save_both_outputs_and_reopen_editable(string name, bool pngInput) => UI(async () =>
    {
        string source = Path.Combine(dir, "profiled Ω" + (pngInput ? ".png" : ".jpg")), project;
        byte[] original = File.ReadAllBytes(ColorFixtures.PathFor(name + ".jpg"));
        if (pngInput)
        {
            using var decoded = SKBitmap.Decode(original);
            using var encoded = decoded.Encode(SKEncodedImageFormat.Png, 100);
            original = encoded.ToArray();
        }
        File.WriteAllBytes(source, original);
        using var reference = SKBitmap.Decode(ColorFixtures.PathFor(name + "-srgb.png"));
        Guid textId;
        using (var host = new Host())
        {
            Assert.True(await host.Session.OpenAsync(source)); host.Flush();
            Assert.True(host.View.EditorCore.SourceImage!.ColorSpace.IsSrgb);
            ColorFixtures.EqualSrgbPixels(reference, host.View.EditorCore.SourceImage);
            var text = new TextAnnotation { StartPoint = new(10, 110), EndPoint = new(200, 170), Text = "editable", FontSize = 22 };
            textId = text.Id;
            host.View.RestoreAnnotations([text,
                new ArrowAnnotation { StartPoint = new(20, 20), EndPoint = new(130, 70), Style = ArrowStyle.Modern },
                new BlurAnnotation { StartPoint = new(240, 140), EndPoint = new(280, 180), Amount = 6 }]);
            host.Flush();
            using var before = host.Window.GetResultBitmap();
            var expectedPixel = reference.GetPixel(280, 40); var displayedPixel = before!.GetPixel(280, 40);
            Assert.InRange(Math.Abs(expectedPixel.Red - displayedPixel.Red), 0, 3);
            Assert.InRange(Math.Abs(expectedPixel.Green - displayedPixel.Green), 0, 3);
            Assert.InRange(Math.Abs(expectedPixel.Blue - displayedPixel.Blue), 0, 3);
            project = (await host.Session.SaveAsync())!;
            Assert.NotNull(project); Assert.Null(host.Session.LastError);
            Assert.True(File.Exists(project)); Assert.True(File.Exists(host.Session.Pair!.PngPath));
            using var png = SKBitmap.Decode(host.Session.Pair.PngPath);
            Assert.True(png.ColorSpace.IsSrgb); AnnotationSamples.EqualPixels(before, png);
            Assert.False(host.Vm.IsDirty);
        }
        Assert.Equal(original, File.ReadAllBytes(source)); File.Delete(source);
        using var reopened = new Host();
        Assert.True(await reopened.Session.OpenAsync(project)); reopened.Flush();
        Assert.False(reopened.Session.Pair!.PngConflict);
        var restored = reopened.View.EditorCore.Annotations.OfType<TextAnnotation>().Single();
        Assert.Equal(textId, restored.Id); restored.Text = "changed after reopen";
        reopened.Window.RefreshDocumentDirtyState(); Assert.True(reopened.Vm.IsDirty);
        Assert.Equal(project, await reopened.Session.SaveAsync());
        using var loaded = EditableProjectCodec.Load(project);
        Assert.Equal(original, loaded.OriginalImport!.CopyEncodedBytes());
        Assert.Equal(pngInput ? "image/png" : "image/jpeg", loaded.OriginalImport.MediaType);
        Assert.Equal("changed after reopen", loaded.Annotations.OfType<TextAnnotation>().Single().Text);
        Assert.Equal(textId, loaded.Annotations.OfType<TextAnnotation>().Single().Id);
        Assert.Equal(3, loaded.Annotations.Count);
        using var renderedAgain = reopened.Window.GetResultBitmap();
        using var pngAgain = SKBitmap.Decode(reopened.Session.Pair.PngPath);
        AnnotationSamples.EqualPixels(renderedAgain!, pngAgain);
    });

    [Theory]
    [InlineData(false)][InlineData(true)]
    public Task Unsupported_or_corrupt_JPEG_ICC_is_rejected_without_replacing_live_work(bool corrupt) => UI(async () =>
    {
        using var host = new Host();
        Assert.True(await host.Session.OpenAsync(Image())); host.Flush();
        host.View.EditorCore.AddAnnotation(new TextAnnotation { Text = "keep this work" }); host.Flush();
        var live = host.View.EditorCore.SourceImage;
        byte[] profile = corrupt ? [1, 2, 3] : File.ReadAllBytes(ColorFixtures.PathFor("unsupported-lab.icc"));
        string path = Path.Combine(dir, "bad-profile.jpg"); File.WriteAllBytes(path, ColorFixtures.JpegWithProfile(profile));
        Assert.False(await host.Session.OpenAsync(path));
        Assert.Contains("ICC", host.Session.LastError);
        Assert.Same(live, host.View.EditorCore.SourceImage);
        Assert.Equal("keep this work", Assert.IsType<TextAnnotation>(Assert.Single(host.View.EditorCore.Annotations)).Text);
        Assert.True(host.Vm.IsDirty); Assert.Empty(Directory.GetFiles(dir, "*.sxedit"));
    });

    [Fact]
    public Task Empty_documents_and_missing_png_regeneration_are_supported() => UI(async () =>
    {
        var source = Image(); string project, png;
        using (var h = new Host())
        {
            Assert.True(await h.Session.OpenAsync(source)); project = (await h.Session.SaveAsync())!; png = h.Session.Pair!.PngPath;
            using var doc = EditableProjectCodec.Load(project); Assert.Empty(doc.Annotations);
        }
        File.Delete(source); File.Delete(png);
        using var reopened = new Host(); Assert.True(await reopened.Session.OpenAsync(project));
        Assert.NotNull(await reopened.Session.SaveAsync()); Assert.True(File.Exists(png));
    });

    [Fact]
    public void Both_names_and_case_insensitive_conflicts_advance_together()
    {
        string source = Image(); File.WriteAllText(Path.Combine(dir, "photo.annotated.PNG"), "unrelated");
        File.WriteAllText(Path.Combine(dir, "photo.annotated-2.sxedit"), "unrelated");
        var pair = ProjectOutputPair.ForSource(source); Assert.EndsWith("photo.annotated-3.sxedit", pair.ProjectPath);
        Assert.EndsWith("photo.annotated-3.png", pair.PngPath);
    }

    [Theory]
    [InlineData((int)SaveCheckpoint.StageProject)][InlineData((int)SaveCheckpoint.StagePng)]
    [InlineData((int)SaveCheckpoint.PublishProject)][InlineData((int)SaveCheckpoint.PublishPng)]
    public void Write_failures_preserve_project_authority_and_retry_the_same_pair(int faultValue)
    {
        var fault = (SaveCheckpoint)faultValue;
        string path = Path.Combine(dir, "saved.sxedit"); bool fail = true;
        var pair = new ProjectOutputPair(path, checkpoint: stage => { if (stage == fault && fail) throw new IOException("injected IO failure"); });
        using var doc = Snapshot(); using var png = AnnotationSamples.Bitmap();
        var result = pair.Save(doc, png, null); Assert.False(result.Success);
        Assert.Equal(fault == SaveCheckpoint.PublishPng, pair.PendingExport);
        Assert.Equal(fault == SaveCheckpoint.PublishPng, File.Exists(path));
        Assert.False(File.Exists(pair.PngPath)); Assert.Empty(Directory.GetFiles(dir, "*.stage"));
        fail = false; Assert.True(pair.Save(doc, png, null).Success); Assert.False(pair.PendingExport);
        using var reopened = EditableProjectCodec.Load(path); Assert.Single(reopened.Annotations);
    }

    [Fact]
    public void Staging_failure_does_not_touch_either_existing_output()
    {
        using var doc = Snapshot(); using var png = AnnotationSamples.Bitmap();
        var pair = new ProjectOutputPair(Path.Combine(dir, "saved.sxedit")); Assert.True(pair.Save(doc, png, null).Success);
        var projectHash = ProjectOutputPair.Hash(pair.ProjectPath); var pngHash = ProjectOutputPair.Hash(pair.PngPath);
        var failing = new ProjectOutputPair(pair.ProjectPath, projectHash, pngHash, checkpoint: stage => { if (stage == SaveCheckpoint.StagePng) throw new UnauthorizedAccessException("read-only"); });
        Assert.False(failing.Save(doc, png, null).Success);
        Assert.Equal(projectHash, ProjectOutputPair.Hash(pair.ProjectPath)); Assert.Equal(pngHash, ProjectOutputPair.Hash(pair.PngPath));
    }

    [Theory]
    [InlineData(false)][InlineData(true)]
    public void Files_created_during_save_are_not_overwritten(bool pngRace)
    {
        string path = Path.Combine(dir, "raced.sxedit");
        var pair = new ProjectOutputPair(path, checkpoint: stage =>
        { if (stage == (pngRace ? SaveCheckpoint.PublishPng : SaveCheckpoint.PublishProject)) File.WriteAllText(pngRace ? Path.ChangeExtension(path, ".png") : path, "external file"); });
        using var doc = Snapshot(); using var png = AnnotationSamples.Bitmap(); Assert.False(pair.Save(doc, png, null).Success);
        Assert.Equal("external file", File.ReadAllText(pngRace ? pair.PngPath : path));
    }

    [Fact]
    public Task Ambiguous_png_requires_confirmation_cancellation_keeps_it_and_window_open() => UI(async () =>
    {
        string project;
        using (var h = new Host()) { await h.Session.OpenAsync(Image()); project = (await h.Session.SaveAsync())!; }
        string png = Path.ChangeExtension(project, ".png"); File.WriteAllText(png, "unrelated output");
        using var host = new Host(); Assert.True(await host.Session.OpenAsync(project)); Assert.True(host.Session.Pair!.PngConflict);
        string projectHash = ProjectOutputPair.Hash(project);
        string? declinedPath = null;
        host.Session.ConfirmRegeneration = path => { declinedPath = path; return Task.FromResult(false); };
        host.View.EditorCore.AddAnnotation(new TextAnnotation { Text = "unsaved" }); host.Flush();
        host.Vm.RequestClose(); var confirm = Assert.IsType<ConfirmationDialogViewModel>(host.Vm.ModalContent);
        confirm.YesCommand.Execute(null);
        // Save-on-close hashes the conflicting PNG asynchronously before asking for permission.
        await WaitForAsync(() => declinedPath != null && !host.Session.Busy);
        host.Flush();
        Assert.Equal(png, declinedPath);
        Assert.True(host.Session.Pair.PngConflict);
        Assert.Equal(projectHash, ProjectOutputPair.Hash(project));
        Assert.Equal("unsaved", Assert.Single(host.View.EditorCore.Annotations.OfType<TextAnnotation>()).Text);
        Assert.True(host.Window.IsVisible); Assert.True(host.Vm.IsDirty); Assert.Equal("unrelated output", File.ReadAllText(png));
        string? acceptedPath = null;
        host.Session.ConfirmRegeneration = path => { acceptedPath = path; return Task.FromResult(true); };
        Assert.Equal(project, await host.Session.SaveAsync());
        Assert.Equal(png, acceptedPath);
        Assert.False(host.Vm.IsDirty);
        Assert.False(host.Session.Pair.PngConflict);
        using var saved = EditableProjectCodec.Load(project);
        Assert.Equal("unsaved", Assert.Single(saved.Annotations.OfType<TextAnnotation>()).Text);
        using var exported = SKBitmap.Decode(png);
        Assert.NotNull(exported);
    });

    [Fact]
    public Task Externally_changed_owned_output_is_preserved() => UI(async () =>
    {
        using var host = new Host(); await host.Session.OpenAsync(Image()); await host.Session.SaveAsync();
        File.WriteAllText(host.Session.Pair!.ProjectPath, "externally replaced");
        Assert.Null(await host.Session.SaveAsync()); Assert.True(host.Vm.IsDirty);
        Assert.Equal("externally replaced", File.ReadAllText(host.Session.Pair.ProjectPath));
    });

    [Fact]
    public Task Protected_original_filename_prevents_project_pair_from_overwriting_import() => UI(async () =>
    {
        string source = Image(), hash = ProjectOutputPair.Hash(source), project = Path.ChangeExtension(source, ".sxedit");
        using var core = new EditorCore(); core.LoadImage(SKBitmap.Decode(source));
        using var document = core.CaptureDocument(originalImport: new ImportedImageAsset(File.ReadAllBytes(source), "photo.png"));
        EditableProjectCodec.Save(project, document);
        using var host = new Host(); Assert.True(await host.Session.OpenAsync(project));
        host.Session.ConfirmRegeneration = _ => throw new Exception("Protected input must not be offered for overwrite.");
        Assert.Null(await host.Session.SaveAsync()); Assert.Equal(hash, ProjectOutputPair.Hash(source));
    });

    [Fact]
    public Task Partial_session_save_is_dirty_keeps_reserved_paths_and_recovers() => UI(async () =>
    {
        using var host = new Host(); string source = Image(); await host.Session.OpenAsync(source); bool fail = true;
        host.Session.CreatePair = p => new ProjectOutputPair(Path.Combine(dir, "photo.annotated.sxedit"), checkpoint: step =>
        { if (fail && step == SaveCheckpoint.PublishPng) throw new IOException("PNG locked"); });
        Assert.Null(await host.Session.SaveAsync()); Assert.True(host.Vm.IsDirty); Assert.True(host.Session.Pair!.PendingExport);
        Assert.Contains("PNG not updated", host.Session.LastError); string path = host.Session.Pair.ProjectPath;
        fail = false; Assert.Equal(path, await host.Session.SaveAsync()); Assert.False(host.Vm.IsDirty);
        Assert.Single(Directory.GetFiles(dir, "*.sxedit"));
    });

    [Fact]
    public Task Dirty_tracking_covers_toolbar_move_text_composition_and_ignores_selection_zoom_panel() => UI(async () =>
    {
        using var host = new Host(); await host.Session.OpenAsync(Image());
        // Sidebar width transitions run on the animation clock, not dispatcher jobs.
        // This test checks document dirty tracking, not animation: keep layout stable
        // before converting canvas coordinates to headless window input coordinates.
        foreach (var sidebar in host.View.GetVisualDescendants().OfType<Border>()
                     .Where(b => b.Classes.Contains("editor-sidebar"))) sidebar.Transitions = null;
        host.View.RestoreAnnotations([new RectangleAnnotation { StartPoint = new(30, 30), EndPoint = new(160, 110), FillColor = "#FF00AA44" }]); host.Flush();
        await host.Session.SaveAsync(); host.Flush();
        host.Vm.ActiveTool = EditorTool.Select;
        var canvas = host.View.FindControl<Canvas>("AnnotationCanvas")!;
        host.Window.UpdateLayout();
        var point = canvas.TranslatePoint(new Point(80, 70), host.Window)!.Value;
        host.Window.MouseDown(point, MouseButton.Left); host.Window.MouseUp(point, MouseButton.Left); host.Flush();
        host.Vm.Zoom = 1.1; host.Vm.IsSettingsPanelOpen = true; host.Vm.IsSettingsPanelOpen = false; host.Flush();
        host.Window.RefreshDocumentDirtyState();
        Assert.False(host.Vm.IsDirty);
        host.Vm.StrokeWidth = 12; host.Flush(); Assert.True(host.Vm.IsDirty); await host.Session.SaveAsync();
        host.Vm.Zoom = 1; host.Flush(); host.Window.UpdateLayout();
        Assert.False(host.Vm.IsDirty);
        point = canvas.TranslatePoint(new Point(80, 70), host.Window)!.Value;
        var annotation = host.View.EditorCore.Annotations[0];
        var beforeMove = annotation.StartPoint;
        IPointer? pointer = null;
        host.Window.AddHandler(InputElement.PointerPressedEvent, (_, e) => pointer = e.Pointer,
            Avalonia.Interactivity.RoutingStrategies.Bubble, handledEventsToo: true);
        host.Window.MouseMove(point);
        host.Window.MouseDown(point, MouseButton.Left);
        Assert.Same(annotation, host.Vm.SelectedAnnotation);
        Assert.NotNull(pointer);
        Assert.Same(host.View.FindControl<Border>("InteractionCaptureLayer"), pointer.Captured);
        var end = point + new Vector(12, 10);
        host.Window.MouseMove(end, RawInputModifiers.LeftMouseButton);
        host.Window.MouseUp(end, MouseButton.Left); host.Flush();
        output.WriteLine($"Drag {point} -> {end}: {beforeMove} -> {annotation.StartPoint}");
        Assert.NotEqual(beforeMove, annotation.StartPoint);
        Assert.Equal(beforeMove.X + 12, annotation.StartPoint.X, precision: 3);
        Assert.Equal(beforeMove.Y + 10, annotation.StartPoint.Y, precision: 3);
        Assert.Null(pointer.Captured);
        Assert.True(host.Vm.IsDirty); await host.Session.SaveAsync();
        host.Vm.BackgroundEffectsEnabled = true; host.Vm.BackgroundMargin = 18; host.Flush(); Assert.True(host.Vm.IsDirty);
        await host.Session.SaveAsync();
        host.View.EditorCore.AddAnnotation(new TextAnnotation { Text = "text" }); host.Flush(); await host.Session.SaveAsync();
        host.View.EditorCore.Annotations.OfType<TextAnnotation>().Single().Text = "edited";
        host.Window.RefreshDocumentDirtyState(); Assert.True(host.Vm.IsDirty);
        host.Vm.RequestClose(); Assert.IsType<ConfirmationDialogViewModel>(host.Vm.ModalContent).CancelCommand.Execute(null);
        Assert.True(host.Window.IsVisible); Assert.True(host.Vm.IsDirty);
    });

    [Fact]
    public Task Busy_save_blocks_edits_and_close_until_both_outputs_complete() => UI(async () =>
    {
        using var host = new Host(); await host.Session.OpenAsync(Image());
        using var release = new ManualResetEventSlim(); var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        host.Session.CreatePair = p => new ProjectOutputPair(Path.Combine(dir, "photo.annotated.sxedit"), checkpoint: step =>
        { if (step == SaveCheckpoint.StagePng) { entered.TrySetResult(); if (!release.Wait(TimeSpan.FromSeconds(10))) throw new IOException("test timeout"); } });
        var save = host.Session.SaveAsync(); await entered.Task;
        try { Assert.False(host.Window.IsEnabled); host.Vm.RequestClose(); Assert.True(host.Window.IsVisible); Assert.Null(await host.Session.SaveAsync()); }
        finally { release.Set(); }
        Assert.NotNull(await save); Assert.True(host.Window.IsEnabled); Assert.False(host.Vm.IsDirty);
    });

    [Fact]
    public Task Cancelled_pickers_and_invalid_candidates_leave_dirty_document_and_paths_intact() => UI(async () =>
    {
        using var host = new Host();
        string source = Image();
        Assert.True(await host.Session.OpenAsync(source));
        string? project = await host.Session.SaveAsync();
        var pair = host.Session.Pair;
        var current = host.View.EditorCore.SourceImage;
        var edit = new TextAnnotation { Text = "unsaved" };
        host.View.EditorCore.AddAnnotation(edit);
        host.Flush();
        Assert.True(host.Vm.IsDirty);
        bool prompted = false;
        host.Session.ConfirmReplacement = () =>
        {
            prompted = true;
            return Task.FromResult(StandaloneDocumentSession.ReplacementChoice.Cancel);
        };

        string corrupt = Path.Combine(dir, "bad.sxedit");
        File.WriteAllText(corrupt, "bad");
        Assert.False(await host.Session.OpenAsync(corrupt));
        Assert.False(await host.Session.OpenAsync(Path.Combine(dir, "missing.png")));
        Assert.False(await host.Session.OpenAsync(null));
        await host.Vm.SaveAsCommand.ExecuteAsync(null);
        host.Vm.RequestLoadFromUrl("https://example.invalid/image.png");
        Assert.Same(current, host.View.EditorCore.SourceImage);
        Assert.Same(edit, Assert.Single(host.View.EditorCore.Annotations));
        Assert.True(host.Vm.IsDirty);
        Assert.Equal(source, host.Session.SourcePath);
        Assert.Equal(project, host.Vm.ImageFilePath);
        Assert.Same(pair, host.Session.Pair);
        Assert.False(prompted);
        Assert.False(host.Session.Busy);
    });

    [Theory]
    [InlineData("Cancel")]
    [InlineData("Discard")]
    [InlineData("Save")]
    public Task Dirty_replacement_uses_the_confirmation_choice(string choice) => UI(async () =>
    {
        using var host = new Host();
        string source = Image(), next = Image("second.png");
        Assert.True(await host.Session.OpenAsync(source));
        host.View.EditorCore.AddAnnotation(new TextAnnotation { Text = "before replacement" });
        host.Flush();
        var open = host.Session.OpenAsync(next);
        await WaitForAsync(() => host.Vm.ModalContent is ConfirmationDialogViewModel);
        var prompt = Assert.IsType<ConfirmationDialogViewModel>(host.Vm.ModalContent);
        Assert.Equal("Save", prompt.YesLabel);
        Assert.Equal("Discard", prompt.NoLabel);
        Assert.Equal(source, host.Vm.ImageFilePath);
        Assert.False(await host.Session.OpenAsync(next));
        switch (choice)
        {
            case "Save": prompt.YesCommand.Execute(null); break;
            case "Discard": prompt.NoCommand.Execute(null); break;
            default: host.Vm.CloseModalCommand.Execute(null); break; // Escape/dismiss
        }

        Assert.Equal(choice != "Cancel", await open);
        Assert.Equal(choice == "Cancel" ? source : next, host.Vm.ImageFilePath);
        Assert.Equal(choice == "Cancel", host.Vm.IsDirty);
        Assert.Equal(choice == "Cancel" ? 1 : 0, host.View.EditorCore.Annotations.Count);
        string saved = Path.Combine(dir, "photo.annotated.sxedit");
        Assert.Equal(choice == "Save", File.Exists(saved));
        if (choice == "Save")
        {
            using var previous = EditableProjectCodec.Load(saved);
            Assert.Equal("before replacement", Assert.IsType<TextAnnotation>(Assert.Single(previous.Annotations)).Text);
        }
    });

    [Fact]
    public Task Replacement_save_as_cancel_or_failure_preserves_untitled_document() => UI(async () =>
    {
        using var host = new Host();
        using var bitmap = AnnotationSamples.Bitmap();
        Assert.True(await host.Session.OpenUntitledAsync(bitmap));
        var current = host.View.EditorCore.SourceImage;
        host.Session.ConfirmReplacement = () => Task.FromResult(StandaloneDocumentSession.ReplacementChoice.Save);
        string next = Image();
        Assert.False(await host.Session.OpenAsync(next)); // Save As cancelled.
        string occupied = Path.Combine(dir, "occupied.png");
        File.WriteAllText(occupied, "keep");
        host.Session.PickSaveAsPath = () => Task.FromResult<string?>(Path.ChangeExtension(occupied, ".sxedit"));
        Assert.False(await host.Session.OpenAsync(next));
        Assert.Same(current, host.View.EditorCore.SourceImage);
        Assert.Null(host.Vm.ImageFilePath);
        Assert.Contains("Untitled", host.Vm.WindowTitle);
        Assert.True(host.Vm.IsDirty);
        Assert.Equal("keep", File.ReadAllText(occupied));
        Assert.Empty(Directory.GetFiles(dir, "*.sxedit"));
    });

    [Fact]
    public Task Save_as_checks_both_destinations_and_adopts_pair_only_after_success() => UI(async () =>
    {
        using var host = new Host();
        string source = Image(), sourceHash = ProjectOutputPair.Hash(source);
        Assert.True(await host.Session.OpenAsync(source));
        var oldPath = (await host.Session.SaveAsync())!;
        var oldPair = host.Session.Pair!;
        string oldProjectHash = ProjectOutputPair.Hash(oldPath), oldPngHash = ProjectOutputPair.Hash(oldPair.PngPath);
        string destination = Path.Combine(dir, "Custom Ω.sxedit");
        string png = Path.ChangeExtension(destination, ".png");
        host.Session.PickSaveAsPath = () => Task.FromResult<string?>(destination);
        string conflict = Path.Combine(dir, Path.GetFileName(png).ToUpperInvariant());
        File.WriteAllText(conflict, "unrelated PNG");
        Assert.Null(await host.Session.SaveAsAsync());
        Assert.False(File.Exists(destination));
        Assert.Equal("unrelated PNG", File.ReadAllText(conflict));
        File.Delete(conflict);
        File.WriteAllText(destination, "unrelated project");
        Assert.Null(await host.Session.SaveAsAsync());
        Assert.False(File.Exists(png));
        Assert.Equal("unrelated project", File.ReadAllText(destination));
        Assert.Same(oldPair, host.Session.Pair);
        File.Delete(destination);

        host.Session.PickSaveAsPath = () => Task.FromResult<string?>(Path.ChangeExtension(source, ".sxedit"));
        Assert.Null(await host.Session.SaveAsAsync());
        Assert.Equal(sourceHash, ProjectOutputPair.Hash(source));

        host.Session.PickSaveAsPath = () => Task.FromResult<string?>(Path.ChangeExtension(destination, null));
        await host.Vm.SaveAsCommand.ExecuteAsync(null);
        Assert.Equal(destination, host.Vm.ImageFilePath);
        Assert.Equal(destination, host.Vm.RecentImageFiles.First());
        Assert.DoesNotContain(png, host.Vm.RecentImageFiles);
        host.View.EditorCore.AddAnnotation(new TextAnnotation { Text = "new pair" });
        host.Flush();
        Assert.Equal(destination, await host.Session.SaveAsync());
        Assert.Equal(oldProjectHash, ProjectOutputPair.Hash(oldPath));
        Assert.Equal(oldPngHash, ProjectOutputPair.Hash(oldPair.PngPath));
        Assert.Equal(sourceHash, ProjectOutputPair.Hash(source));
        using var updated = EditableProjectCodec.Load(destination);
        Assert.Equal("new pair", Assert.IsType<TextAnnotation>(Assert.Single(updated.Annotations)).Text);
    });

    [Fact]
    public Task Partial_save_as_retains_old_pair_until_retry_completes() => UI(async () =>
    {
        using var host = new Host();
        Assert.True(await host.Session.OpenAsync(Image()));
        var previous = await host.Session.SaveAsync();
        var previousPair = host.Session.Pair;
        string target = Path.Combine(dir, "copy.sxedit");
        host.Session.PickSaveAsPath = () => Task.FromResult<string?>(target);
        bool fail = true;
        host.Session.CreateSaveAsPair = path => new(path, checkpoint: step =>
        {
            if (fail && step == SaveCheckpoint.PublishPng) throw new IOException("locked PNG");
        });

        Assert.Null(await host.Session.SaveAsAsync());
        Assert.True(File.Exists(target));
        Assert.False(File.Exists(Path.ChangeExtension(target, ".png")));
        Assert.Same(previousPair, host.Session.Pair);
        Assert.Equal(previous, host.Vm.ImageFilePath);
        Assert.True(host.Vm.IsDirty);
        Assert.Contains("PNG not updated", host.Session.LastError);
        fail = false;
        Assert.Equal(target, await host.Session.SaveAsAsync());
        Assert.True(File.Exists(Path.ChangeExtension(target, ".png")));
        Assert.Equal(target, host.Session.Pair!.ProjectPath);
        Assert.False(host.Vm.IsDirty);
    });

    [Fact]
    public Task Open_shortcut_start_screen_recent_and_drop_share_the_session() => UI(async () =>
    {
        using var host = new Host();
        string first = Image(), second = Image("second.png");
        host.Session.PickOpenPath = () => Task.FromResult<string?>(first);
        host.Window.KeyPress(Key.O, RawInputModifiers.Control, PhysicalKey.O, "o");
        host.Window.KeyRelease(Key.O, RawInputModifiers.Control, PhysicalKey.O, "o");
        await WaitForAsync(() => host.Vm.ImageFilePath == first && !host.Session.Busy);

        string project = (await host.Session.SaveAsync())!;
        string movedProject = Path.Combine(dir, "moved.sxedit");
        File.Move(project, movedProject);
        File.Move(Path.ChangeExtension(project, ".png"), Path.ChangeExtension(movedProject, ".png"));
        host.Session.PickOpenPath = () => Task.FromResult<string?>(second);
        host.Vm.RequestStartScreen();
        Assert.IsType<StartScreenDialogViewModel>(host.Vm.ModalContent).OpenFileCommand.Execute(null);
        await WaitForAsync(() => host.Vm.ImageFilePath == second && !host.Session.Busy);

        using var dropped = await host.Window.StorageProvider.TryGetFileFromPathAsync(movedProject);
        Assert.NotNull(dropped);
        using var data = new DataTransfer();
        data.Add(DataTransferItem.CreateFile(dropped));
        host.View.RaiseEvent(new DragEventArgs(DragDrop.DropEvent, data, host.View, default, KeyModifiers.None));
        await WaitForAsync(() => host.Vm.ImageFilePath == movedProject && !host.Session.Busy);
        Assert.Equal(movedProject, await host.Session.SaveAsync());

        host.Vm.OpenRecentImageCommand.Execute(first);
        await WaitForAsync(() => host.Vm.ImageFilePath == first && !host.Session.Busy);
        Assert.Equal(first, host.Session.SourcePath);
        Assert.Null(host.Session.Pair);
    });

    [Fact]
    public Task Clipboard_and_new_image_routes_create_saveable_untitled_documents() => UI(async () =>
    {
        using var host = new Host();
        host.Session.ReadClipboardBitmap = () => Task.FromResult<SKBitmap?>(AnnotationSamples.Bitmap());
        host.Vm.RequestLoadFromClipboard();
        await WaitForAsync(() => host.Vm.HasPreviewImage && !host.Session.Busy);
        Assert.True(host.Vm.IsDirty);
        Assert.Null(host.Session.SourcePath);
        string clipboard = Path.Combine(dir, "clipboard.sxedit");
        host.Session.PickSaveAsPath = () => Task.FromResult<string?>(clipboard);
        Assert.Equal(clipboard, await host.Session.SaveAsync());

        host.Vm.NewImageCommand.Execute(null);
        var dialog = Assert.IsType<NewImageDialogViewModel>(host.Vm.ModalContent);
        dialog.Width = 72;
        dialog.Height = 64;
        dialog.OkCommand.Execute(null);
        await WaitForAsync(() => host.Vm.ImageWidth == 72 && !host.Session.Busy);
        Assert.True(host.Vm.IsDirty);
        Assert.Null(host.Session.Pair);
        Assert.Null(host.Vm.ImageFilePath);
        string blank = Path.Combine(dir, "blank.sxedit");
        host.Session.PickSaveAsPath = () => Task.FromResult<string?>(blank);
        host.Window.KeyPress(Key.S, RawInputModifiers.Control | RawInputModifiers.Shift, PhysicalKey.S, "s");
        host.Window.KeyRelease(Key.S, RawInputModifiers.Control | RawInputModifiers.Shift, PhysicalKey.S, "s");
        await WaitForAsync(() => host.Vm.ImageFilePath == blank && !host.Session.Busy);
        Assert.True(File.Exists(Path.ChangeExtension(blank, ".png")));
    });

    [Fact]
    public Task Clipboard_bitmap_survives_paste_and_subsequent_reads() => UI(async () =>
    {
        using var host = new Host();
        Assert.True(await host.Session.OpenAsync(Image()));
        host.Vm.Options.ShowInsertImageDialog = false;
        host.Flush();
        var clipboard = Assert.IsAssignableFrom<IClipboard>(host.Window.Clipboard);
        try
        {
            await host.Vm.CopyCommand.ExecuteAsync(null);
            var original = await clipboard.TryGetBitmapAsync();
            Assert.NotNull(original);
            host.Vm.PasteCommand.Execute(null);
            await WaitForAsync(() => host.View.EditorCore.Annotations.OfType<ImageAnnotation>().Any());
            using var imported = await host.Session.ReadClipboardBitmap();
            Assert.NotNull(imported);
            Assert.Equal(320, imported.Width);
            Assert.Equal(200, imported.Height);

            // A second process may ask the clipboard owner to encode the same bitmap later.
            using var encoded = new MemoryStream();
            original.Save(encoded, Avalonia.Media.Imaging.PngBitmapEncoderOptions.Default);
            using var decoded = SKBitmap.Decode(encoded.ToArray());
            Assert.NotNull(decoded);
            Assert.Equal(imported.GetPixel(140, 90), decoded.GetPixel(140, 90));
        }
        finally { await clipboard.ClearAsync(); }
    });

    private static async Task WaitForAsync(Func<bool> condition)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        while (!condition()) await Task.Delay(10, timeout.Token);
    }

    [Fact]
    public Task Untitled_save_and_unfinished_capture_never_report_success_or_close() => UI(async () =>
    {
        using var host = new Host(); host.Window.LoadImage(AnnotationSamples.Bitmap()); host.Flush(); host.Window.EnableDocumentChangeTracking();
        Assert.Null(await host.Session.SaveAsync()); Assert.Empty(Directory.GetFiles(dir));
        await host.Session.OpenAsync(Image());
        host.View.FindControl<Canvas>("OverlayCanvas")!.Children.Add(new TextBox { Tag = new TextAnnotation(), Text = "unfinished" });
        Assert.Null(await host.Session.SaveAsync()); Assert.True(host.Vm.IsDirty); Assert.True(host.Window.IsVisible);
        Assert.Empty(Directory.GetFiles(dir, "*.sxedit"));
    });

    [Fact]
    public Task Delayed_edit_during_io_does_not_get_marked_saved_with_an_older_capture() => UI(async () =>
    {
        using var host = new Host(); await host.Session.OpenAsync(Image());
        host.View.EditorCore.AddAnnotation(new TextAnnotation { Text = "captured" }); host.Flush();
        using var release = new ManualResetEventSlim(); var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        host.Session.CreatePair = p => new ProjectOutputPair(Path.Combine(dir, "photo.annotated.sxedit"), checkpoint: step =>
        { if (step == SaveCheckpoint.StagePng) { entered.TrySetResult(); if (!release.Wait(TimeSpan.FromSeconds(10))) throw new IOException("test timeout"); } });
        var save = host.Session.SaveAsync(); await entered.Task;
        try { host.View.EditorCore.Annotations.OfType<TextAnnotation>().Single().Text = "late callback"; }
        finally { release.Set(); }
        Assert.NotNull(await save); Assert.True(host.Vm.IsDirty);
        using var doc = EditableProjectCodec.Load(host.Session.Pair!.ProjectPath);
        Assert.Equal("captured", doc.Annotations.OfType<TextAnnotation>().Single().Text);
    });

    [Fact]
    public Task Unwritable_source_directory_preserves_original_and_editable_document() => UI(async () =>
    {
        if (!OperatingSystem.IsLinux() || Environment.UserName == "root") return;
        string source = Image(), hash = ProjectOutputPair.Hash(source);
        using var host = new Host(); await host.Session.OpenAsync(source);
        var mode = File.GetUnixFileMode(dir);
        try
        {
            File.SetUnixFileMode(dir, UnixFileMode.UserRead | UnixFileMode.UserExecute);
            Assert.Null(await host.Session.SaveAsync()); Assert.True(host.Vm.IsDirty); Assert.NotNull(host.Session.LastError);
        }
        finally { File.SetUnixFileMode(dir, mode); }
        Assert.Equal(hash, ProjectOutputPair.Hash(source)); Assert.Empty(Directory.GetFiles(dir, "*.sxedit"));
        Assert.NotNull(await host.Session.SaveAsync());
    });

    [Theory]
    [InlineData(false)][InlineData(true)]
    public Task Save_on_close_closes_only_when_the_complete_pair_succeeds(bool failPng) => UI(async () =>
    {
        using var host = new Host(); await host.Session.OpenAsync(Image());
        host.Session.CreatePair = p => new ProjectOutputPair(Path.Combine(dir, "photo.annotated.sxedit"), checkpoint: step =>
        { if (failPng && step == SaveCheckpoint.PublishPng) throw new IOException("PNG locked"); });
        host.View.EditorCore.AddAnnotation(new TextAnnotation { Text = "keep me" }); host.Flush();
        host.Vm.RequestClose(); Assert.IsType<ConfirmationDialogViewModel>(host.Vm.ModalContent).YesCommand.Execute(null);
        var deadline = DateTime.UtcNow.AddSeconds(10);
        while (host.Session.Busy && DateTime.UtcNow < deadline) await Task.Delay(10);
        host.Flush(); Assert.False(host.Session.Busy);
        Assert.Equal(failPng, host.Window.IsVisible); Assert.Equal(failPng, host.Vm.IsDirty);
        using var saved = EditableProjectCodec.Load(host.Session.Pair!.ProjectPath);
        Assert.Equal("keep me", saved.Annotations.OfType<TextAnnotation>().Single().Text);
        Assert.Equal(!failPng, File.Exists(host.Session.Pair.PngPath));
    });

    [Fact]
    public Task Dismissing_conflict_modal_with_escape_cancels_the_pending_save() => UI(async () =>
    {
        string project;
        using (var first = new Host()) { await first.Session.OpenAsync(Image()); project = (await first.Session.SaveAsync())!; }
        File.WriteAllText(Path.ChangeExtension(project, ".png"), "unrelated");
        using var host = new Host(); await host.Session.OpenAsync(project);
        var save = host.Session.SaveAsync();
        var deadline = DateTime.UtcNow.AddSeconds(10);
        while (!host.Vm.IsModalOpen && !save.IsCompleted && DateTime.UtcNow < deadline) await Task.Delay(10);
        Assert.True(host.Vm.IsModalOpen); host.Vm.CloseModalCommand.Execute(null);
        Assert.Null(await save.WaitAsync(TimeSpan.FromSeconds(5))); Assert.False(host.Session.Busy);
        Assert.True(host.Window.IsEnabled); Assert.Equal("unrelated", File.ReadAllText(Path.ChangeExtension(project, ".png")));
    });

    [Fact]
    public Task Duplicated_annotations_keep_distinct_ids_and_remain_saveable() => UI(async () =>
    {
        using var host = new Host(); await host.Session.OpenAsync(Image());
        host.View.RestoreAnnotations([new RectangleAnnotation { StartPoint = new(30, 30), EndPoint = new(150, 110), FillColor = "#FF11AA33" }]); host.Flush();
        host.Vm.ActiveTool = EditorTool.Select;
        var point = host.View.FindControl<Canvas>("AnnotationCanvas")!.TranslatePoint(new Point(80, 70), host.Window)!.Value;
        host.Window.MouseDown(point, MouseButton.Left); host.Window.MouseUp(point, MouseButton.Left); host.Flush();
        host.Window.KeyPress(Key.D, RawInputModifiers.Control, PhysicalKey.D, "d"); host.Window.KeyRelease(Key.D, RawInputModifiers.Control, PhysicalKey.D, "d"); host.Flush();
        Assert.Equal(2, host.View.EditorCore.Annotations.Count);
        Assert.Equal(2, host.View.EditorCore.Annotations.Select(a => a.Id).Distinct().Count());
        host.Vm.CopyAnnotationCommand.Execute(null); host.Vm.PasteCommand.Execute(null);
        var deadline = DateTime.UtcNow.AddSeconds(5);
        while (host.View.EditorCore.Annotations.Count < 3 && DateTime.UtcNow < deadline) await Task.Delay(10);
        Assert.Equal(3, host.View.EditorCore.Annotations.Select(a => a.Id).Distinct().Count());
        Assert.NotNull(await host.Session.SaveAsync());
    });

    [Fact]
    public Task Project_without_import_provenance_does_not_silently_claim_an_existing_png() => UI(async () =>
    {
        string project = Path.Combine(dir, "legacy.sxedit");
        using var core = new EditorCore(); core.LoadImage(AnnotationSamples.Bitmap());
        using var snapshot = core.CaptureDocument(); EditableProjectCodec.Save(project, snapshot);
        using (var data = snapshot.BaseRaster.Encode(SKEncodedImageFormat.Png, 100)) File.WriteAllBytes(Path.ChangeExtension(project, ".png"), data.ToArray());
        using var host = new Host(); Assert.True(await host.Session.OpenAsync(project)); Assert.True(host.Session.Pair!.PngConflict);
        host.Session.ConfirmRegeneration = _ => Task.FromResult(false);
        Assert.Null(await host.Session.SaveAsync());
    });
}
