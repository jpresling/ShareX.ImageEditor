using ShareX.ImageEditor.Core.Annotations;
using ShareX.ImageEditor.Core.Documents;
using ShareX.ImageEditor.Core.Editor;
using SkiaSharp;
using Xunit;

namespace ShareX.ImageEditor.Tests;

public sealed class DocumentSnapshotTests
{
    private static EditorCore Editor()
    {
        var core = new EditorCore();
        core.LoadImage(AnnotationSamples.Bitmap()); // Ownership transferred to core.
        return core;
    }

    public static IEnumerable<object[]> DurableAnnotations => AnnotationSamples.Names
        .Where(name => name != "Crop").Select(name => new object[] { name });

    [Theory]
    [MemberData(nameof(DurableAnnotations))]
    public void Snapshot_and_restored_annotations_are_independent_owned_model_copies(string name)
    {
        using var core = Editor();
        var live = AnnotationSamples.Create(name);
        core.AddAnnotation(live);
        using var snapshot = core.CaptureDocument();
        var captured = Assert.Single(snapshot.Annotations);
        AnnotationSamples.EqualEditableProperties(live, captured);
        Assert.NotSame(live, captured);
        Assert.False(captured.IsSelected);

        using var restored = Editor();
        restored.RestoreDocument(snapshot);
        var actual = Assert.Single(restored.Annotations);
        Assert.Equal(live.GetType(), actual.GetType());
        Assert.Equal(live.Id, actual.Id);
        Assert.NotSame(captured, actual);
        // Spotlight canvas size and effect caches are derived on restore.
        if (name != "Spotlight") AnnotationSamples.EqualEditableProperties(live, actual);
        else Assert.Equal(snapshot.CanvasSize, ((SpotlightAnnotation)actual).CanvasSize);

        live.StartPoint = new(999, 888); live.FillColor = "#FFFFFFFF";
        Assert.Equal(new SKPoint(2.25f, 4.5f), captured.StartPoint);
        Assert.Equal("#70332211", captured.FillColor);
        actual.EndPoint = new(777, 666);
        Assert.Equal(new SKPoint(41.75f, 52.5f), captured.EndPoint);
        if (live is ImageAnnotation image)
        {
            image.ClearImage();
            Assert.Equal(SKColors.Red, ((ImageAnnotation)captured).ImageBitmap!.GetPixel(0, 0));
        }
        if (live is FreehandAnnotation freehand)
        {
            freehand.Points.Clear();
            Assert.Equal(3, ((FreehandAnnotation)captured).Points.Count);
        }
        if (live is SmartEraserAnnotation eraser)
        {
            eraser.EdgePixels![0] = 0;
            Assert.Equal(0xFF123456u, ((SmartEraserAnnotation)captured).EdgePixels![0]);
        }
    }

    [Fact]
    public void Bitmap_copies_preserve_pixels_alpha_format_and_do_not_alias()
    {
        using var core = Editor();
        core.SourceImage!.SetPixel(0, 1, new SKColor(64, 128, 192, 128));
        using var background = AnnotationSamples.Bitmap();
        var composition = new DocumentComposition { Enabled = true, BackgroundMode = "Image" };
        using var snapshot = core.CaptureDocument(composition, background);
        Assert.NotSame(core.SourceImage, snapshot.BaseRaster);
        Assert.NotSame(background, snapshot.BackgroundRaster);
        Assert.Equal(SKAlphaType.Unpremul, snapshot.BaseRaster.AlphaType);
        Assert.Equal(SKColorType.Bgra8888, snapshot.BaseRaster.ColorType);
        AnnotationSamples.EqualPixels(core.SourceImage, snapshot.BaseRaster);
        AnnotationSamples.EqualPixels(background, snapshot.BackgroundRaster!);
        core.SourceImage.Erase(SKColors.Black); background.Erase(SKColors.Black);
        Assert.Equal(new SKColor(64, 128, 192, 128), snapshot.BaseRaster.GetPixel(0, 1));
        Assert.Equal(SKColors.Red, snapshot.BackgroundRaster!.GetPixel(0, 0));
    }

    [Fact]
    public void Raw_pixels_row_stride_and_colour_space_survive_all_bitmap_copy_paths()
    {
        using var colourSpace = SKColorSpace.CreateSrgbLinear();
        var info = new SKImageInfo(3, 2, SKColorType.Bgra8888, SKAlphaType.Unpremul, colourSpace);
        var raster = new SKBitmap(info, 32);
        raster.Erase(SKColors.Blue);
        // RGB underneath zero alpha must survive a snapshot even though it is invisible.
        raster.SetPixel(0, 0, new SKColor(33, 12, 7, 0));
        var expected = raster.GetPixelSpan().ToArray();
        using var core = new EditorCore(); core.LoadImage(raster);
        var image = new ImageAnnotation();
        image.SetImage(new SKBitmap(info, 32));
        raster.GetPixelSpan().CopyTo(image.ImageBitmap!.GetPixelSpan());
        core.AddAnnotation(image);
        using var snapshot = core.CaptureDocument(backgroundRaster: raster);
        using var duplicate = snapshot.Clone();
        using var target = Editor(); target.RestoreDocument(duplicate);
        foreach (var bitmap in new[] { snapshot.BaseRaster, snapshot.BackgroundRaster!,
            ((ImageAnnotation)snapshot.Annotations[0]).ImageBitmap!, duplicate.BaseRaster,
            target.SourceImage!, ((ImageAnnotation)target.Annotations[0]).ImageBitmap! })
        {
            Assert.Equal(32, bitmap.RowBytes);
            Assert.Equal(SKAlphaType.Unpremul, bitmap.AlphaType);
            Assert.True(bitmap.ColorSpace.GammaIsLinear);
            Assert.Equal(expected, bitmap.GetPixelSpan().ToArray());
        }
    }

    [Fact]
    public void Empty_document_retains_canvas_and_base_independently_of_export()
    {
        using var core = Editor();
        core.CanvasSize = new(100, 200);
        using var snapshot = core.CaptureDocument();
        Assert.Empty(snapshot.Annotations);
        Assert.Equal(new SKSize(100, 200), snapshot.CanvasSize);
        Assert.Equal(3, snapshot.BaseRaster.Width);
        Assert.Equal(2, snapshot.BaseRaster.Height);
        Assert.Null(snapshot.OriginalImport); // Never infer an original from the current raster.
        using var other = Editor();
        other.RestoreDocument(snapshot);
        Assert.Empty(other.Annotations);
        Assert.Equal(snapshot.CanvasSize, other.CanvasSize);
    }

    [Fact]
    public void Order_ids_and_ZIndex_are_preserved_independently()
    {
        using var core = Editor();
        var first = new RectangleAnnotation { ZIndex = 9 };
        var second = new TextAnnotation { Text = "two", ZIndex = -2 };
        core.AddAnnotation(first); core.AddAnnotation(second);
        core.Select(second); core.BringToFront();
        using var snapshot = core.CaptureDocument();
        Assert.Equal(new[] { first.Id, second.Id }, snapshot.Annotations.Select(a => a.Id));
        Assert.Equal(new[] { 9, -2 }, snapshot.Annotations.Select(a => a.ZIndex));
        core.Select(first); core.BringToFront();
        Assert.Equal(new[] { first.Id, second.Id }, snapshot.Annotations.Select(a => a.Id));
        using var restored = Editor();
        restored.RestoreDocument(snapshot);
        Assert.Equal(snapshot.Annotations.Select(a => a.Id), restored.Annotations.Select(a => a.Id));
        Assert.Null(restored.SelectedAnnotation);
        Assert.False(restored.CanUndo); Assert.False(restored.CanRedo);
    }

    [Fact]
    public void Modern_arrow_fields_survive_capture_and_restore_without_JSON_setters()
    {
        using var core = Editor();
        var arrow = new ArrowAnnotation { StartPoint = new(10, 20), EndPoint = new(70, 80), Style = ArrowStyle.Modern };
        core.AddAnnotation(arrow);
        using var snapshot = core.CaptureDocument();
        Assert.Equal(new SKPoint(40, 50), ((ArrowAnnotation)snapshot.Annotations[0]).CurvePoint);
        using var restored = Editor();
        restored.RestoreDocument(snapshot);
        AnnotationSamples.EqualEditableProperties(arrow, restored.Annotations[0]);
    }

    [Fact]
    public void Disposing_snapshot_releases_all_its_native_resources_but_not_live_state()
    {
        using var core = Editor();
        var live = (ImageAnnotation)AnnotationSamples.Create("Image"); core.AddAnnotation(live);
        using var background = AnnotationSamples.Bitmap();
        var snapshot = core.CaptureDocument(new DocumentComposition(), background);
        var capturedBase = snapshot.BaseRaster;
        var capturedBackground = snapshot.BackgroundRaster!;
        var capturedImage = ((ImageAnnotation)snapshot.Annotations[0]).ImageBitmap!;
        snapshot.Dispose(); snapshot.Dispose();
        Assert.Equal(IntPtr.Zero, capturedBase.Handle);
        Assert.Equal(IntPtr.Zero, capturedBackground.Handle);
        Assert.Equal(IntPtr.Zero, capturedImage.Handle);
        Assert.NotEqual(IntPtr.Zero, core.SourceImage!.Handle);
        Assert.NotEqual(IntPtr.Zero, live.ImageBitmap!.Handle);
        Assert.NotEqual(IntPtr.Zero, background.Handle);
        Assert.Throws<ObjectDisposedException>(() => snapshot.BaseRaster);
        Assert.Throws<ObjectDisposedException>(() => snapshot.Annotations);
        Assert.Throws<ObjectDisposedException>(() => snapshot.Clone());
    }

    [Fact]
    public void Repeated_restore_disposes_replaced_resources_without_taking_snapshot_ownership()
    {
        using var source = Editor();
        source.AddAnnotation(AnnotationSamples.Create("Image"));
        using var background = AnnotationSamples.Bitmap();
        using var snapshot = source.CaptureDocument(new DocumentComposition(), background);
        using var target = Editor();
        for (int i = 0; i < 5; i++)
        {
            var oldBase = target.SourceImage!;
            var oldImage = target.Annotations.OfType<ImageAnnotation>().SingleOrDefault()?.ImageBitmap;
            target.RestoreDocument(snapshot);
            Assert.Equal(IntPtr.Zero, oldBase.Handle);
            if (oldImage != null) Assert.Equal(IntPtr.Zero, oldImage.Handle);
            Assert.NotSame(snapshot.BaseRaster, target.SourceImage);
            Assert.NotSame(((ImageAnnotation)snapshot.Annotations[0]).ImageBitmap,
                ((ImageAnnotation)target.Annotations[0]).ImageBitmap);
            using var recaptured = target.CaptureDocument();
            AnnotationSamples.EqualPixels(background, recaptured.BackgroundRaster!);
        }
        var targetBase = target.SourceImage!;
        var targetImage = ((ImageAnnotation)target.Annotations[0]).ImageBitmap!;
        target.Dispose(); target.Dispose();
        Assert.Equal(IntPtr.Zero, targetBase.Handle); Assert.Equal(IntPtr.Zero, targetImage.Handle);
        Assert.NotEqual(IntPtr.Zero, snapshot.BaseRaster.Handle);
    }

    [Fact]
    public void Replacement_releases_history_bitmap_clones_and_new_document_has_fresh_history()
    {
        using var target = Editor();
        var tracking = new TrackingImage(); tracking.SetImage(AnnotationSamples.Bitmap());
        target.AddAnnotation(tracking);
        target.AddAnnotation(new RectangleAnnotation()); // History clones the image annotation.
        Assert.Single(tracking.Clones);
        var historyBitmap = tracking.Clones[0].ImageBitmap!;
        using var source = Editor();
        using var snapshot = source.CaptureDocument();
        target.RestoreDocument(snapshot);
        Assert.Equal(IntPtr.Zero, historyBitmap.Handle);
        Assert.Null(tracking.ImageBitmap);
        Assert.False(target.CanUndo); Assert.False(target.CanRedo);
        target.AddAnnotation(new RectangleAnnotation());
        Assert.True(target.CanUndo);
        target.Undo(); Assert.Empty(target.Annotations);
        target.Redo(); Assert.Single(target.Annotations);
    }

    [Fact]
    public void Failed_capture_cleans_up_partial_annotation_copies()
    {
        using var core = Editor();
        var tracking = new TrackingImage(); tracking.SetImage(AnnotationSamples.Bitmap());
        core.AddAnnotation(tracking);
        core.AddAnnotation(new ImageAnnotation()); // No embedded bitmap: capture must fail.
        // One existing history clone, followed by the failed capture's temporary clone.
        Assert.Throws<InvalidOperationException>(() => core.CaptureDocument());
        Assert.Equal(2, tracking.Clones.Count);
        Assert.Null(tracking.Clones[1].ImageBitmap);
        Assert.NotNull(tracking.ImageBitmap);
        Assert.NotEqual(IntPtr.Zero, core.SourceImage!.Handle);
    }

    [Fact]
    public void Failed_restore_leaves_old_document_untouched()
    {
        using var source = Editor(); using var snapshot = source.CaptureDocument();
        snapshot.Dispose();
        using var target = Editor();
        var original = target.SourceImage;
        target.AddAnnotation(new TextAnnotation { Text = "keep" });
        Assert.Throws<ObjectDisposedException>(() => target.RestoreDocument(snapshot));
        Assert.Same(original, target.SourceImage);
        Assert.Equal("keep", ((TextAnnotation)Assert.Single(target.Annotations)).Text);
        Assert.True(target.CanUndo);
    }

    [Fact]
    public void Repeated_capture_is_independent_and_safe_to_read_after_live_disposal()
    {
        using var core = Editor();
        using var first = core.CaptureDocument();
        core.SourceImage!.SetPixel(0, 0, SKColors.Black);
        using var second = core.CaptureDocument();
        using var duplicate = first.Clone();
        Assert.NotEqual(first.RevisionId, second.RevisionId);
        Assert.Equal(first.RevisionId, duplicate.RevisionId);
        core.Dispose();
        Assert.Equal(SKColors.Red, first.BaseRaster.GetPixel(0, 0));
        Assert.Equal(SKColors.Black, second.BaseRaster.GetPixel(0, 0));
        first.Dispose();
        Assert.Equal(SKColors.Red, duplicate.BaseRaster.GetPixel(0, 0));
    }

    [Theory]
    [InlineData("crop")]
    [InlineData("resize")]
    [InlineData("rotate")]
    [InlineData("flip")]
    [InlineData("effect")]
    public void Capture_after_destructive_operation_uses_current_base_not_original(string operation)
    {
        using var core = Editor();
        core.AddAnnotation(new RectangleAnnotation { StartPoint = new(1, 0), EndPoint = new(2, 1) });
        var original = new ImportedImageAsset([1, 2, 3], "original.jpg", "image/jpeg");
        using var before = core.CaptureDocument(originalImport: original);
        bool changed = operation switch
        {
            "crop" => core.Crop(new SKRect(1, 0, 3, 2)),
            "resize" => core.ResizeImage(6, 4),
            "rotate" => core.Rotate90Clockwise(),
            "flip" => core.FlipHorizontal(),
            "effect" => core.ApplyImageEffect(image => { var copy = image.Copy(); copy.Erase(SKColors.Black); return copy; }),
            _ => false
        };
        Assert.True(changed);
        using var after = core.CaptureDocument(originalImport: original);
        AnnotationSamples.EqualPixels(core.SourceImage!, after.BaseRaster);
        Assert.Equal(core.CanvasSize, after.CanvasSize);
        Assert.Equal(core.Annotations.Select(a => a.StartPoint), after.Annotations.Select(a => a.StartPoint));
        Assert.Equal(new byte[] { 1, 2, 3 }, after.OriginalImport!.CopyEncodedBytes());
        Assert.Equal(3, before.BaseRaster.Width);
        Assert.Equal(SKColors.Red, before.BaseRaster.GetPixel(0, 0));
        using var restored = Editor(); restored.RestoreDocument(after);
        AnnotationSamples.EqualPixels(after.BaseRaster, restored.SourceImage!);
    }

    [Fact]
    public void Original_import_is_optional_immutable_and_not_inferred_from_current_image()
    {
        byte[] bytes = [1, 2, 3];
        var original = new ImportedImageAsset(bytes, "photo.jpg", "image/jpeg");
        bytes[0] = 99;
        var copy = original.CopyEncodedBytes(); copy[1] = 99;
        using var core = Editor();
        using var snapshot = core.CaptureDocument(originalImport: original);
        core.RestoreDocument(snapshot);
        using var recaptured = core.CaptureDocument();
        Assert.Equal(new byte[] { 1, 2, 3 }, recaptured.OriginalImport!.CopyEncodedBytes());
        Assert.Equal("photo.jpg", recaptured.OriginalImport.FileName);
        Assert.Equal("image/jpeg", recaptured.OriginalImport.MediaType);
        core.LoadImage(AnnotationSamples.Bitmap());
        using var newDocument = core.CaptureDocument();
        Assert.Null(newDocument.OriginalImport);
        Assert.Equal(new DocumentComposition(), newDocument.Composition);
    }

    [Fact]
    public void Composition_is_an_immutable_value_and_survives_restore_with_owned_background()
    {
        using var core = Editor(); using var background = AnnotationSamples.Bitmap();
        var settings = new DocumentComposition
        {
            Enabled = true, BackgroundMode = "Wallpaper", Margin = 42, Padding = 9,
            SmartPadding = true, ResolvedCropInsets = new(1, 2, 3, 4), OutputAspectRatio = "16:9",
            ImageLayout = "None", ImageTileMode = "Tile", CornerRadius = 12, ShadowRadius = 18,
            ResolvedCanvasPadding = new(5, 6, 7, 8), Color = "#FF112233",
            ResolvedShadow = new(2, 3, 18, 1, "#80112233", false),
            ImageDestinationRect = new(0, 0, 3, 2, false)
        };
        using var snapshot = core.CaptureDocument(settings, background);
        settings = settings with { Margin = 1000 };
        using var target = Editor(); target.RestoreDocument(snapshot);
        snapshot.Dispose(); background.Dispose();
        using var actual = target.CaptureDocument();
        Assert.Equal(42, actual.Composition.Margin);
        Assert.Equal(new DocumentInsets(1, 2, 3, 4), actual.Composition.ResolvedCropInsets);
        Assert.Equal(new DocumentRect(0, 0, 3, 2, false), actual.Composition.ImageDestinationRect);
        Assert.Equal(SKColors.Red, actual.BackgroundRaster!.GetPixel(0, 0));
    }

    [Theory]
    [InlineData("text")]
    [InlineData("pointer")]
    [InlineData("crop")]
    [InlineData("effect")]
    [InlineData("modal")]
    public void Unfinished_edit_policy_rejects_capture_without_implicit_commit(string kind)
    {
        var state = new DocumentCaptureState(TextEditing: kind == "text", PointerInteraction: kind == "pointer",
            PendingCrop: kind == "crop", EffectPreview: kind == "effect", ModalEdit: kind == "modal");
        Assert.Throws<InvalidOperationException>(() => state.EnsureReady());
        new DocumentCaptureState().EnsureReady();
    }

    [Fact]
    public void Active_core_drawing_blocks_capture_until_pointer_release()
    {
        using var core = Editor(); core.ActiveTool = EditorTool.Rectangle;
        core.OnPointerPressed(new(0, 0)); core.OnPointerMoved(new(2, 1));
        Assert.Throws<InvalidOperationException>(() => core.CaptureDocument());
        core.OnPointerReleased(new(2, 1));
        using var snapshot = core.CaptureDocument();
        Assert.Single(snapshot.Annotations);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Pending_crop_and_cutout_are_not_persisted_as_durable_layers(bool cutout)
    {
        using var core = Editor();
        core.AddAnnotation(cutout ? new CutOutAnnotation() : new CropAnnotation());
        Assert.Throws<InvalidOperationException>(() => core.CaptureDocument());
        Assert.Single(core.Annotations);
    }

    [Fact]
    public void Wrong_thread_capture_and_restore_are_rejected_but_detached_reading_is_allowed()
    {
        using var core = Editor(); using var snapshot = core.CaptureDocument();
        Exception? captureError = null, restoreError = null;
        SKColor pixel = default;
        var thread = new Thread(() =>
        {
            captureError = Record.Exception(() => core.CaptureDocument());
            restoreError = Record.Exception(() => core.RestoreDocument(snapshot));
            pixel = snapshot.BaseRaster.GetPixel(0, 0);
        });
        thread.Start(); thread.Join();
        Assert.IsType<InvalidOperationException>(captureError);
        Assert.IsType<InvalidOperationException>(restoreError);
        Assert.Equal(SKColors.Red, pixel);
    }

    [Fact]
    public void Missing_source_invalid_canvas_duplicate_ids_and_missing_background_are_rejected()
    {
        using var empty = new EditorCore();
        Assert.Throws<InvalidOperationException>(() => empty.CaptureDocument());
        using var core = Editor();
        core.CanvasSize = new(float.NaN, 2);
        Assert.Throws<ArgumentException>(() => core.CaptureDocument());
        core.CanvasSize = new(3, 2);
        Assert.Throws<InvalidOperationException>(() => core.CaptureDocument(new DocumentComposition { Enabled = true, BackgroundMode = "Image" }));
        var id = Guid.NewGuid(); core.AddAnnotation(new RectangleAnnotation { Id = id });
        core.AddAnnotation(new TextAnnotation { Id = id });
        Assert.Throws<InvalidOperationException>(() => core.CaptureDocument());
    }

    private sealed class TrackingImage : ImageAnnotation
    {
        internal List<ImageAnnotation> Clones { get; } = [];
        public override Annotation Clone()
        {
            var clone = new ImageAnnotation { Id = Id };
            clone.SetImage(ImageBitmap!.Copy());
            Clones.Add(clone);
            return clone;
        }
    }
}
