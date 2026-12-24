using System.IO.Compression;
using System.Text;
using System.Text.Json.Nodes;
using ShareX.ImageEditor.Core.Annotations;
using ShareX.ImageEditor.Core.Documents;
using ShareX.ImageEditor.Core.Editor;
using ShareX.ImageEditor.Core.Projects;
using SkiaSharp;
using Xunit;

namespace ShareX.ImageEditor.Tests;

public sealed class EditableProjectCodecTests : IDisposable
{
    private readonly string directory = Path.Combine(Path.GetTempPath(), "sharex-project-" + Guid.NewGuid().ToString("N"));
    private string FilePath => Path.Combine(directory, "document.sxedit");
    public EditableProjectCodecTests() => Directory.CreateDirectory(directory);
    public void Dispose() => Directory.Delete(directory, true);
    public static IEnumerable<object[]> Types => AnnotationSamples.Names.Select(n => new object[] { n });

    private static EditorDocumentSnapshot Snapshot(params string[] names)
    {
        using var raster = AnnotationSamples.Bitmap();
        var annotations = names.Select(AnnotationSamples.Create).ToList();
        try { return EditorDocumentSnapshot.Capture(raster, new(101, 202), annotations, new(), null, null, allowCrop: true); }
        finally { foreach (var a in annotations.OfType<IDisposable>()) a.Dispose(); }
    }

    [Theory]
    [MemberData(nameof(Types))]
    public void All_eighteen_subtypes_round_trip_nondefault_editable_state(string name)
    {
        using var input = Snapshot(name);
        EditableProjectCodec.Save(FilePath, input);
        using var loaded = EditableProjectCodec.Load(FilePath);
        AnnotationSamples.EqualEditableProperties(input.Annotations[0], Assert.Single(loaded.Annotations));
        Assert.Equal(input.RevisionId, loaded.RevisionId);
        Assert.Equal(input.CanvasSize, loaded.CanvasSize);
        AnnotationSamples.EqualPixels(input.BaseRaster, loaded.BaseRaster);
        Assert.False(loaded.Annotations[0].IsSelected);
        using var clone = loaded.Clone(); // Includes the legacy Crop subtype.
        Assert.Equal(input.Annotations[0].Id, clone.Annotations[0].Id);
    }

    [Fact]
    public void Complete_document_is_portable_and_loaded_resources_are_independently_owned()
    {
        using var source = AnnotationSamples.Bitmap();
        using var background = AnnotationSamples.Bitmap();
        var live = (ImageAnnotation)AnnotationSamples.Create("Image");
        var external = Path.Combine(directory, "original.png");
        using (var encoded = source.Encode(SKEncodedImageFormat.Png, 100)) File.WriteAllBytes(external, encoded.ToArray());
        live.LoadImage(external);
        var composition = new DocumentComposition { Enabled = true, BackgroundMode = "Image", Margin = 12, Padding = 7,
            ResolvedCropInsets = new(1, 2, 3, 4), ResolvedCanvasPadding = new(5, 6, 7, 8),
            ResolvedSmartPadding = new(9, 10, 11, 12), SmartPadding = true,
            ImageDestinationRect = new(1, 2, 30, 40, false), ImageSourceRect = new(0, 0, 1, 1, true),
            ImageOpacity = 0.7, ImageLayout = "Fill", ImageAlignmentX = "Right", ImageAlignmentY = "Bottom",
            ImageTileMode = "Tile", GradientStartX = 0.3, GradientEndY = 0.8,
            ResolvedShadow = new(2, 4, 6, 8, "#80556677", true), ResolvedCornerRadius = 5, OutputAspectRatio = "16:9" };
        using var snapshot = EditorDocumentSnapshot.Capture(source, new(100, 200),
            new Annotation[] { live, new RectangleAnnotation { ZIndex = -9 }, new TextAnnotation { Text = "last", ZIndex = 8 } },
            composition, background, new ImportedImageAsset(File.ReadAllBytes(external), "original.png", "image/png"));
        live.Dispose();
        EditableProjectCodec.Save(FilePath, snapshot);
        File.Delete(external);
        using var loaded = EditableProjectCodec.Load(FilePath);
        using var second = EditableProjectCodec.Load(FilePath);
        Assert.Equal(snapshot.Annotations.Select(a => a.Id), loaded.Annotations.Select(a => a.Id));
        Assert.Equal(snapshot.Annotations.Select(a => a.ZIndex), loaded.Annotations.Select(a => a.ZIndex));
        Assert.Equal(composition, loaded.Composition);
        Assert.Equal(snapshot.OriginalImport!.CopyEncodedBytes(), loaded.OriginalImport!.CopyEncodedBytes());
        Assert.Equal("original.png", loaded.OriginalImport.FileName);
        AnnotationSamples.EqualPixels(snapshot.BackgroundRaster!, loaded.BackgroundRaster!);
        var pixels = ((ImageAnnotation)loaded.Annotations[0]).ImageBitmap!;
        snapshot.Dispose();
        Assert.Equal(SKColors.Red, pixels.GetPixel(0, 0));
        using var core = new EditorCore(); core.RestoreDocument(loaded);
        var baseBitmap = loaded.BaseRaster; var bg = loaded.BackgroundRaster!;
        loaded.Dispose(); loaded.Dispose();
        Assert.Equal(IntPtr.Zero, baseBitmap.Handle); Assert.Equal(IntPtr.Zero, bg.Handle); Assert.Equal(IntPtr.Zero, pixels.Handle);
        Assert.Equal(SKColors.Red, core.SourceImage!.GetPixel(0, 0));
        Assert.Equal(SKColors.Red, second.BaseRaster.GetPixel(0, 0));
        Assert.False(core.CanUndo);
    }

    [Theory]
    [InlineData(SKColorType.Bgra8888, SKAlphaType.Unpremul, false)]
    [InlineData(SKColorType.Rgba8888, SKAlphaType.Premul, true)]
    [InlineData(SKColorType.Bgra8888, SKAlphaType.Opaque, true)]
    public void Pixels_alpha_and_colour_space_survive_without_png_conversion(SKColorType type, SKAlphaType alpha, bool linear)
    {
        using var space = linear ? SKColorSpace.CreateSrgbLinear() : SKColorSpace.CreateSrgb();
        using var raster = new SKBitmap(new SKImageInfo(3, 2, type, alpha, space), 32);
        // Deliberately include invisible RGB and unrepresentable-in-PNG premultiplied channel values.
        var span = raster.GetPixelSpan(); for (int i = 0; i < span.Length; i++) span[i] = (byte)(i * 3);
        using var input = EditorDocumentSnapshot.Capture(raster, new(3, 2), [], new(), null, null);
        EditableProjectCodec.Save(FilePath, input);
        using var output = EditableProjectCodec.Load(FilePath);
        Assert.Equal(type, output.BaseRaster.ColorType); Assert.Equal(alpha, output.BaseRaster.AlphaType);
        Assert.True(SKColorSpace.Equal(space, output.BaseRaster.ColorSpace));
        for (int y = 0; y < 2; y++)
            Assert.Equal(span.Slice(y * 32, 12).ToArray(), output.BaseRaster.GetPixelSpan().Slice(y * 12, 12).ToArray());
    }

    [Fact]
    public void Empty_document_remains_valid_and_successful_save_replaces_existing_file()
    {
        using var first = Snapshot("Text"); EditableProjectCodec.Save(FilePath, first);
        using var empty = Snapshot(); EditableProjectCodec.Save(FilePath, empty);
        using var actual = EditableProjectCodec.Load(FilePath);
        Assert.Empty(actual.Annotations); Assert.Null(actual.OriginalImport); Assert.Null(actual.BackgroundRaster);
        Assert.Empty(Directory.GetFiles(directory, "*.tmp"));
    }

    [Fact]
    public void Failed_save_keeps_existing_project_and_removes_its_temporary_file()
    {
        using var valid = Snapshot(); EditableProjectCodec.Save(FilePath, valid);
        var before = File.ReadAllBytes(FilePath);
        using var unsupported = new SKBitmap(2, 2, SKColorType.Gray8, SKAlphaType.Opaque);
        using var input = EditorDocumentSnapshot.Capture(unsupported, new(2, 2), [], new(), null, null);
        Assert.Throws<InvalidDataException>(() => EditableProjectCodec.Save(FilePath, input));
        Assert.Equal(before, File.ReadAllBytes(FilePath));
        Assert.Empty(Directory.GetFiles(directory, "*.tmp"));
        using var stillValid = EditableProjectCodec.Load(FilePath);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Modern_arrow_actual_curve_fields_survive_regardless_of_json_order(bool reverse)
    {
        using var core = new EditorCore(); core.LoadImage(AnnotationSamples.Bitmap());
        var arrow = new ArrowAnnotation { StartPoint = new(10, 20), EndPoint = new(90, 80), Style = ArrowStyle.Modern,
            CurvePoint = new(31, 43), CurvePointActivated = true };
        core.AddAnnotation(arrow);
        using var snapshot = core.CaptureDocument(); EditableProjectCodec.Save(FilePath, snapshot);
        if (reverse) Rewrite(j => { var a = j["annotations"]![0]!.AsObject(); var copy = a.Reverse().Select(p => (p.Key, Value: p.Value?.DeepClone())).ToArray(); a.Clear(); foreach (var p in copy) a[p.Key] = p.Value; });
        using var result = EditableProjectCodec.Load(FilePath);
        AnnotationSamples.EqualEditableProperties(arrow, result.Annotations[0]);
    }

    [Theory]
    [InlineData("future")][InlineData("zero")][InlineData("negative")][InlineData("type")]
    [InlineData("missingBase")][InlineData("missingBitmap")][InlineData("missingAsset")]
    [InlineData("alpha")][InlineData("profile")][InlineData("dimensions")][InlineData("canvas")][InlineData("enum")]
    [InlineData("duplicateId")][InlineData("point")][InlineData("null")][InlineData("composition")]
    public void Malformed_or_unsupported_documents_are_rejected(string fault)
    {
        using var snapshot = Snapshot("Image", "Arrow"); EditableProjectCodec.Save(FilePath, snapshot);
        Rewrite(j =>
        {
            switch (fault)
            {
                case "future": j["version"] = 2; break;
                case "zero": j["version"] = 0; break;
                case "negative": j["version"] = -1; break;
                case "type": j["annotations"]![1]!["type"] = "futureTool"; break;
                case "missingBase": j.Remove("baseRaster"); break;
                case "missingBitmap": j["annotations"]![0]!.AsObject().Remove("bitmap"); break;
                case "missingAsset": j["baseRaster"]!["asset"] = "assets/missing.bin"; break;
                case "profile": j["baseRaster"]!["colorSpace"] = "icc:invalid"; break;
                case "alpha": j["baseRaster"]!["alphaType"] = "unknown"; break;
                case "dimensions": j["baseRaster"]!["width"] = int.MaxValue; break;
                case "canvas": j["canvas"] = new JsonArray(-1, 0); break;
                case "enum": j["annotations"]![1]!["style"] = "999"; break;
                case "duplicateId": j["annotations"]![1]!["id"] = j["annotations"]![0]!["id"]!.DeepClone(); break;
                case "point": j["annotations"]![1]!["startPoint"] = new JsonArray(1); break;
                case "null": j["annotations"]![1] = null; break;
                case "composition": j.Remove("composition"); break;
            }
        });
        Assert.Throws<InvalidDataException>(() => EditableProjectCodec.Load(FilePath));
    }

    [Theory]
    [InlineData("../escape")][InlineData("/absolute")][InlineData("assets\\bad")]
    [InlineData("assets/./bad")][InlineData("C:/bad")][InlineData("document.json")][InlineData("DOCUMENT.JSON")]
    public void Unsafe_and_duplicate_zip_entries_are_rejected(string name)
    {
        using var snapshot = Snapshot(); EditableProjectCodec.Save(FilePath, snapshot);
        using (var zip = ZipFile.Open(FilePath, ZipArchiveMode.Update))
        using (var writer = new StreamWriter(zip.CreateEntry(name).Open())) writer.Write("bad");
        Assert.Throws<InvalidDataException>(() => EditableProjectCodec.Load(FilePath));
    }

    [Theory]
    [InlineData("json")][InlineData("nullManifest")][InlineData("duplicateJson")][InlineData("depth")][InlineData("manifestSize")]
    [InlineData("assetLength")][InlineData("entries")][InlineData("annotations")]
    public void Corrupt_data_and_resource_limits_are_rejected(string fault)
    {
        using var snapshot = Snapshot(); EditableProjectCodec.Save(FilePath, snapshot);
        if (fault == "annotations") Rewrite(j => { var list = j["annotations"]!.AsArray(); for (int i = 0; i < 2049; i++) list.Add(new JsonObject()); });
        else using (var zip = ZipFile.Open(FilePath, ZipArchiveMode.Update))
        {
            if (fault == "entries") { for (int i = 0; i < 4096; i++) zip.CreateEntry($"assets/extra{i}"); }
            else if (fault == "assetLength") { var entry = zip.GetEntry("assets/000000.bin")!; entry.Delete(); zip.CreateEntry("assets/000000.bin"); }
            else
            {
                zip.GetEntry("document.json")!.Delete();
                using var stream = zip.CreateEntry("document.json").Open();
                var text = fault switch { "nullManifest" => "null", "json" => "{broken", "duplicateJson" => "{\"version\":1,\"version\":1}", "depth" => new string('[', 40) + new string(']', 40), _ => new string(' ', 8 * 1024 * 1024 + 1) };
                stream.Write(Encoding.UTF8.GetBytes(text));
            }
        }
        Assert.Throws<InvalidDataException>(() => EditableProjectCodec.Load(FilePath));
    }

    [Fact]
    public void Arbitrary_nonzip_input_is_rejected()
    {
        File.WriteAllText(FilePath, "not a ZIP");
        Assert.Throws<InvalidDataException>(() => EditableProjectCodec.Load(FilePath));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Compressed_zip_bombs_are_rejected_by_declared_asset_and_total_limits(bool aggregate)
    {
        using var snapshot = Snapshot(); EditableProjectCodec.Save(FilePath, snapshot);
        using (var zip = ZipFile.Open(FilePath, ZipArchiveMode.Update))
        {
            var chunk = new byte[1024 * 1024];
            for (int i = 0; i < (aggregate ? 3 : 1); i++)
            {
                using var stream = zip.CreateEntry($"assets/oversize{i}.bin").Open();
                for (int n = 0; n < (aggregate ? 45 : 65); n++) stream.Write(chunk);
            }
        }
        Assert.True(new FileInfo(FilePath).Length < 1024 * 1024);
        Assert.Throws<InvalidDataException>(() => EditableProjectCodec.Load(FilePath));
    }

    [Fact]
    public void Wire_contract_uses_explicit_fields_and_omits_calculated_and_runtime_state()
    {
        using var snapshot = Snapshot("Arrow", "Number", "Image"); EditableProjectCodec.Save(FilePath, snapshot);
        using var zip = ZipFile.OpenRead(FilePath);
        using var reader = new StreamReader(zip.GetEntry("document.json")!.Open());
        var j = JsonNode.Parse(reader.ReadToEnd())!.AsObject();
        Assert.Equal("sharex-editable-project", j["format"]!.GetValue<string>());
        Assert.Equal(1, j["version"]!.GetValue<int>());
        var arrow = j["annotations"]![0]!.AsObject();
        Assert.Equal(new[] { "type", "id", "strokeColor", "strokeWidth", "fillColor", "shadowEnabled", "shadowColor",
            "shadowBlurRadius", "shadowOpacity", "shadowOffsetX", "shadowOffsetY", "startPoint", "endPoint", "zIndex",
            "rotationAngle", "tailStyle", "style", "curvePoint", "curvePointActivated" }.Order(), arrow.Select(p => p.Key).Order());
        Assert.Equal("arrow", arrow["type"]!.GetValue<string>());
        Assert.Equal("Double", arrow["style"]!.GetValue<string>());
        Assert.False(j["annotations"]![1]!.AsObject().ContainsKey("radius"));
        Assert.False(j["annotations"]![2]!.AsObject().ContainsKey("imageBitmap"));
        Assert.IsType<JsonObject>(j["annotations"]![2]!["bitmap"]);
    }

    private void Rewrite(Action<JsonObject> edit)
    {
        using var zip = ZipFile.Open(FilePath, ZipArchiveMode.Update);
        var entry = zip.GetEntry("document.json")!;
        JsonObject j; using (var reader = new StreamReader(entry.Open())) j = JsonNode.Parse(reader.ReadToEnd())!.AsObject();
        edit(j); entry.Delete();
        using var writer = new StreamWriter(zip.CreateEntry("document.json").Open()); writer.Write(j.ToJsonString());
    }
}
