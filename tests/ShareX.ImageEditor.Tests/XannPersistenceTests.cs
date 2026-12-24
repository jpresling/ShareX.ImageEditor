using System.IO.Compression;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using ShareX.ImageEditor.Core.Annotations;
using ShareX.ImageEditor.Core.Editor;
using ShareX.ImageEditor.Core.Persistence;
using SkiaSharp;
using Xunit;

namespace ShareX.ImageEditor.Tests;

public sealed class XannPersistenceTests : IDisposable
{
    private readonly string directory = Path.Combine(Path.GetTempPath(), "xann-tests-" + Guid.NewGuid());
    private readonly List<IDisposable> owned = [];
    private string ImagePath => Path.Combine(directory, "photo.png");
    public XannPersistenceTests() => Directory.CreateDirectory(directory);
    private T Own<T>(T value) where T : IDisposable { owned.Add(value); return value; }
    private Annotation Sample(string name)
    {
        var value = AnnotationSamples.Create(name);
        if (value is IDisposable disposable) owned.Add(disposable);
        return value;
    }
    private async Task<XannProjectLoadResult> Load(string path, string? expected = null)
    {
        var result = await XannProjectFileService.LoadAsync(path, expected);
        owned.Add(result.SourceImage);
        owned.AddRange(result.Project.Annotations.OfType<IDisposable>());
        return result;
    }
    private async Task<string> Save(params Annotation[] annotations) =>
        Assert.IsType<string>(await XannProjectFileService.SaveAsync(ImagePath, Own(AnnotationSamples.Bitmap()), annotations));
    private static JsonObject ReadJson(string path)
    {
        using var file = File.OpenRead(path);
        using var gzip = new GZipStream(file, CompressionMode.Decompress);
        return JsonNode.Parse(gzip)!.AsObject();
    }
    private static void WriteJson(string path, JsonNode? document)
    {
        using var file = File.Create(path);
        using var gzip = new GZipStream(file, CompressionLevel.Optimal);
        JsonSerializer.Serialize(gzip, document);
    }

    public static IEnumerable<object[]> AnnotationCases => AnnotationSamples.Names.Select(name => new object[] { name });

    [Fact]
    public void Fixtures_cover_every_registered_serializable_annotation()
    {
        var registered = typeof(Annotation).GetCustomAttributes<JsonDerivedTypeAttribute>()
            .Select(a => (string)a.TypeDiscriminator!).Order().ToArray();
        Assert.Equal(registered, AnnotationSamples.Names.Order().ToArray());
    }

    [Theory]
    [MemberData(nameof(AnnotationCases))]
    public async Task Every_subtype_round_trips_editable_values_and_resources(string name)
    {
        var input = Sample(name);
        var loaded = await Load(await Save(input));
        var actual = Assert.Single(loaded.Project.Annotations);
        AnnotationSamples.EqualEditableProperties(input, actual);
        Assert.False(actual.IsSelected);
        if (actual is BaseEffectAnnotation effect) Assert.Null(effect.EffectBitmap);
    }

    [Fact]
    public async Task Collection_order_is_preserved_independently_of_ZIndex()
    {
        var inputs = new[] { Sample("Text"), Sample("Arrow"), Sample("Rectangle") };
        inputs[0].ZIndex = 9; inputs[1].ZIndex = -3; inputs[2].ZIndex = 9;
        var result = await Load(await Save(inputs));
        Assert.Equal(inputs.Select(a => a.Id), result.Project.Annotations.Select(a => a.Id));
        Assert.Equal(new[] { 9, -3, 9 }, result.Project.Annotations.Select(a => a.ZIndex));
    }

    [Fact]
    public async Task Metadata_source_pixels_and_output_hash_survive_save_and_load()
    {
        byte[] output = [1, 2, 3, 4];
        await File.WriteAllBytesAsync(ImagePath, output);
        var source = Own(AnnotationSamples.Bitmap());
        var created = new DateTimeOffset(2024, 2, 3, 4, 5, 6, TimeSpan.Zero);
        var before = DateTimeOffset.UtcNow;
        string path = Assert.IsType<string>(await XannProjectFileService.SaveAsync(ImagePath, source, [Sample("Text")], created));
        var result = await Load(path, ImagePath);
        Assert.Equal(XannProjectFileService.GetDefaultSidecarPath(ImagePath), path);
        Assert.Equal(1, result.Project.Version);
        Assert.Equal("photo.png", result.Project.ImagePath);
        Assert.Equal("sha256:" + Convert.ToHexString(SHA256.HashData(output)).ToLowerInvariant(), result.Project.ImageHash);
        Assert.Equal(created, result.Project.CreatedAt);
        Assert.InRange(result.Project.ModifiedAt, before, DateTimeOffset.UtcNow);
        Assert.Equal(3, result.Project.CanvasWidth);
        Assert.Equal(2, result.Project.CanvasHeight);
        Assert.True(result.ImageHashMatches);
        AnnotationSamples.EqualPixels(source, result.SourceImage);
        Assert.Empty(result.Project.EmbeddedImages);
        await File.WriteAllBytesAsync(ImagePath, [9]);
        Assert.False((await Load(path, ImagePath)).ImageHashMatches);
        File.Delete(ImagePath);
        // Current behavior: absent expected output is treated as matching, not "unchecked".
        Assert.True((await Load(path, ImagePath)).ImageHashMatches);
    }

    [Fact]
    public async Task Missing_output_has_empty_hash_and_default_creation_timestamp()
    {
        var before = DateTimeOffset.UtcNow;
        var result = await Load(await Save(Sample("Text")));
        Assert.Equal("", result.Project.ImageHash);
        Assert.InRange(result.Project.CreatedAt, before, DateTimeOffset.UtcNow);
        Assert.True(result.ImageHashMatches);
    }

    [Theory]
    [InlineData("Image")]
    [InlineData("Emoji")]
    [InlineData("Cursor")]
    public async Task Embedded_images_reopen_after_external_file_is_deleted(string name)
    {
        var input = (ImageAnnotation)Sample(name);
        input.ImagePath = Path.Combine(directory, "external.png");
        using (var image = SKImage.FromBitmap(input.ImageBitmap!))
        using (var data = image.Encode(SKEncodedImageFormat.Png, 100))
            await File.WriteAllBytesAsync(input.ImagePath, data.ToArray());
        string path = await Save(input);
        File.Delete(input.ImagePath);
        var result = await Load(path);
        Assert.Single(result.Project.EmbeddedImages);
        Assert.Contains(input.Id.ToString("D"), result.Project.EmbeddedImages.Keys);
        AnnotationSamples.EqualEditableProperties(input, Assert.Single(result.Project.Annotations));
    }

    [Theory]
    [MemberData(nameof(AnnotationCases))]
    public void Core_persistence_snapshot_is_isolated_from_live_mutations(string name)
    {
        using var core = new EditorCore();
        var live = Sample(name);
        core.AddAnnotation(live);
        var snapshot = Assert.Single(core.GetAnnotationsSnapshotForPersistence());
        if (snapshot is IDisposable disposable) owned.Add(disposable);
        Assert.NotSame(live, snapshot);
        AnnotationSamples.EqualEditableProperties(live, snapshot);
        Guid id = live.Id;
        live.Id = Guid.NewGuid(); live.StartPoint = new(999, 999); live.StrokeColor = "#FFFFFFFF";
        Assert.Equal(id, snapshot.Id);
        Assert.Equal(new SKPoint(2.25f, 4.5f), snapshot.StartPoint);
        Assert.Equal("#80445566", snapshot.StrokeColor);
        if (live is FreehandAnnotation freehand)
        {
            freehand.Points[0] = new(999, 999); freehand.Points.Add(new(1000, 1000));
            Assert.Equal(3, ((FreehandAnnotation)snapshot).Points.Count);
            Assert.Equal(new SKPoint(1.25f, 3), ((FreehandAnnotation)snapshot).Points[0]);
        }
        if (live is SmartEraserAnnotation eraser)
        {
            eraser.EdgePixels![0] = 0;
            Assert.Equal(0xFF123456u, ((SmartEraserAnnotation)snapshot).EdgePixels![0]);
        }
        if (live is ImageAnnotation image)
        {
            image.ImageBitmap!.SetPixel(0, 0, SKColors.Black);
            image.ClearImage();
            Assert.Equal(SKColors.Red, ((ImageAnnotation)snapshot).ImageBitmap!.GetPixel(0, 0));
        }
        if (live is TextAnnotation text)
        {
            text.Text = "changed";
            Assert.Equal("Editable\n日本語 Ω", ((TextAnnotation)snapshot).Text);
        }
    }

    [Fact]
    public async Task Known_limitation_empty_save_deletes_existing_sidecar()
    {
        string path = await Save(Sample("Text"));
        Assert.True(File.Exists(path));
        Assert.Null(await XannProjectFileService.SaveAsync(ImagePath, Own(AnnotationSamples.Bitmap()), []));
        Assert.False(File.Exists(path));
        Assert.Null(await XannProjectFileService.SaveAsync(ImagePath, Own(AnnotationSamples.Bitmap()), []));
    }

    [Fact]
    public async Task Loader_accepts_empty_annotation_document_even_though_writer_removes_it()
    {
        string path = await Save(Sample("Text"));
        var json = ReadJson(path); json["annotations"] = new JsonArray(); WriteJson(path, json);
        var result = await Load(path);
        Assert.Empty(result.Project.Annotations);
        Assert.Equal(3, result.SourceImage.Width);
    }

    [Fact]
    public async Task Known_limitation_modern_arrow_curve_is_reset_by_deserialization_setter()
    {
        var input = (ArrowAnnotation)Sample("Arrow");
        input.Style = ArrowStyle.Modern; // Canonical state: inactive midpoint curve.
        Assert.Equal(new SKPoint(22, 28.5f), input.CurvePoint);
        var result = await Load(await Save(input));
        var actual = Assert.IsType<ArrowAnnotation>(Assert.Single(result.Project.Annotations));
        Assert.Equal(input.StartPoint, actual.StartPoint);
        Assert.Equal(input.EndPoint, actual.EndPoint);
        Assert.Equal(ArrowStyle.Modern, actual.Style);
        Assert.False(actual.CurvePointActivated);
        // Derived properties are read before base endpoints; Style resets the point to (0,0).
        Assert.Equal(default(SKPoint), actual.CurvePoint);
        Assert.NotEqual(input.CurvePoint, actual.CurvePoint);
    }

    [Fact]
    public async Task Known_limitation_modern_arrow_state_depends_on_JSON_property_order()
    {
        string path = await Save(Sample("Arrow"));
        var json = ReadJson(path);
        var annotation = json["annotations"]![0]!.AsObject();
        annotation.Remove("style"); annotation["style"] = "modern";
        WriteJson(path, json);
        var actual = Assert.IsType<ArrowAnnotation>(Assert.Single((await Load(path)).Project.Annotations));
        Assert.Equal(new SKPoint(22, 28.5f), actual.CurvePoint);
        Assert.False(actual.CurvePointActivated);
    }

    [Fact]
    public async Task Number_radius_is_derived_and_ignores_persisted_value()
    {
        var input = (NumberAnnotation)Sample("Number");
        float radius = input.Radius;
        string path = await Save(input);
        var json = ReadJson(path);
        Assert.NotNull(json["annotations"]![0]!["radius"]);
        json["annotations"]![0]!["radius"] = 9999;
        WriteJson(path, json);
        var actual = Assert.IsType<NumberAnnotation>(Assert.Single((await Load(path)).Project.Annotations));
        Assert.Equal(radius, actual.Radius);
        Assert.NotEqual(9999, actual.Radius);
    }

    [Fact]
    public void Effect_clone_discards_generated_cache_without_disposing_live_cache()
    {
        var effect = (BlurAnnotation)Sample("Blur");
        effect.StartPoint = new(0, 0); effect.EndPoint = new(3, 2); effect.RotationAngle = 0;
        effect.UpdateEffect(Own(AnnotationSamples.Bitmap()));
        Assert.NotNull(effect.EffectBitmap);
        using var clone = (BlurAnnotation)effect.Clone();
        Assert.Null(clone.EffectBitmap);
        Assert.NotEqual(IntPtr.Zero, effect.EffectBitmap.Handle);
    }

    [Theory]
    [InlineData("version")]
    [InlineData("type")]
    [InlineData("point")]
    [InlineData("source")]
    [InlineData("base64")]
    public async Task Invalid_or_unsupported_documents_have_explicit_failures(string corruption)
    {
        string path = await Save(Sample("Text"));
        var json = ReadJson(path);
        switch (corruption)
        {
            case "version": json["version"] = 2; break;
            case "type": json["annotations"]![0]!["$type"] = "FutureShape"; break;
            case "point": json["annotations"]![0]!["startPoint"] = "bad"; break;
            case "source": json["sourceImagePngBase64"] = ""; break;
            case "base64": json["sourceImagePngBase64"] = "!invalid!"; break;
        }
        WriteJson(path, json);
        if (corruption == "version") await Assert.ThrowsAsync<NotSupportedException>(() => XannProjectFileService.LoadAsync(path));
        else if (corruption == "source") await Assert.ThrowsAsync<InvalidDataException>(() => XannProjectFileService.LoadAsync(path));
        else if (corruption == "base64") await Assert.ThrowsAsync<FormatException>(() => XannProjectFileService.LoadAsync(path));
        else await Assert.ThrowsAsync<JsonException>(() => XannProjectFileService.LoadAsync(path));
    }

    [Fact]
    public async Task Invalid_gzip_is_rejected()
    {
        string path = Path.Combine(directory, "bad.xann");
        await File.WriteAllTextAsync(path, "this is not gzip");
        await Assert.ThrowsAsync<InvalidDataException>(() => XannProjectFileService.LoadAsync(path));
    }

    [Fact]
    public async Task Invalid_JSON_inside_valid_gzip_is_rejected()
    {
        string path = Path.Combine(directory, "bad.xann");
        using (var file = File.Create(path))
        using (var gzip = new GZipStream(file, CompressionMode.Compress))
        using (var writer = new StreamWriter(gzip)) writer.Write("{broken");
        await Assert.ThrowsAsync<JsonException>(() => XannProjectFileService.LoadAsync(path));
    }

    [Fact]
    public async Task Null_document_is_rejected()
    {
        string path = Path.Combine(directory, "null.xann"); WriteJson(path, null);
        await Assert.ThrowsAsync<InvalidDataException>(() => XannProjectFileService.LoadAsync(path));
    }

    [Fact]
    public async Task Known_limitation_unpremultiplied_translucent_pixels_lose_channel_precision()
    {
        var source = Own(AnnotationSamples.Bitmap());
        source.SetPixel(0, 1, new SKColor(64, 128, 192, 128));
        var annotation = (ImageAnnotation)Sample("Image");
        annotation.SetImage(source.Copy());
        string path = Assert.IsType<string>(await XannProjectFileService.SaveAsync(ImagePath, source, [annotation]));
        var result = await Load(path);
        Assert.Equal(new SKColor(64, 128, 192, 128), source.GetPixel(0, 1));
        // Current PNG/Skia conversion uses premultiplied decoded pixels. This is
        // a characterization of precision loss, not an exact-preservation claim.
        Assert.Equal(SKAlphaType.Premul, result.SourceImage.AlphaType);
        Assert.Equal(new SKColor(64, 128, 191, 128), result.SourceImage.GetPixel(0, 1));
        var restored = Assert.IsType<ImageAnnotation>(Assert.Single(result.Project.Annotations));
        Assert.Equal(new SKColor(64, 128, 191, 128), restored.ImageBitmap!.GetPixel(0, 1));
    }

    [Theory]
    [InlineData(ArrowStyle.Classic)]
    [InlineData(ArrowStyle.Double)]
    [InlineData(ArrowStyle.Basic)]
    [InlineData(ArrowStyle.Line)]
    public async Task Curve_capable_arrow_styles_preserve_active_control_point(ArrowStyle style)
    {
        var arrow = (ArrowAnnotation)Sample("Arrow");
        arrow.Style = style;
        var actual = Assert.Single((await Load(await Save(arrow))).Project.Annotations);
        AnnotationSamples.EqualEditableProperties(arrow, actual);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public async Task Known_limitation_nonpositive_versions_are_not_rejected(int version)
    {
        string path = await Save(Sample("Text"));
        var json = ReadJson(path); json["version"] = version; WriteJson(path, json);
        Assert.Equal(version, (await Load(path)).Project.Version);
    }

    [Fact]
    public async Task Known_limitation_missing_embedded_and_external_image_loads_without_bitmap()
    {
        string path = await Save(Sample("Image"));
        var json = ReadJson(path); json["embeddedImages"] = new JsonObject(); WriteJson(path, json);
        var annotation = Assert.IsType<ImageAnnotation>(Assert.Single((await Load(path)).Project.Annotations));
        Assert.Null(annotation.ImageBitmap);
    }

    [Fact]
    public async Task Known_limitation_save_does_not_dispose_its_temporary_bitmap_clone()
    {
        using var input = new TrackingImage();
        input.SetImage(AnnotationSamples.Bitmap());
        try
        {
            await Save(input);
            Assert.NotNull(input.CapturedClone);
            Assert.NotNull(input.CapturedClone.ImageBitmap);
            Assert.NotEqual(IntPtr.Zero, input.CapturedClone.ImageBitmap.Handle);
        }
        finally
        {
            input.CapturedClone?.Dispose();
        }
    }

    private sealed class TrackingImage : ImageAnnotation
    {
        internal ImageAnnotation? CapturedClone { get; private set; }
        public override Annotation Clone()
        {
            // Observe the lifetime of the owned bitmap handed to the service,
            // returning a registered subtype so this test needs no codec hooks.
            CapturedClone = new ImageAnnotation { Id = Id };
            CapturedClone.SetImage(ImageBitmap!.Copy());
            return CapturedClone;
        }
    }

    public void Dispose()
    {
        foreach (var resource in owned.AsEnumerable().Reverse()) resource.Dispose();
        Directory.Delete(directory, recursive: true);
    }
}
