using System.IO.Compression;
using System.Text.Json.Nodes;
using ShareX.ImageEditor.Core.Annotations;
using ShareX.ImageEditor.Core.Documents;
using ShareX.ImageEditor.Core.Projects;
using ShareX.ImageEditor.Presentation.Rendering;
using SkiaSharp;
using Xunit;

namespace ShareX.ImageEditor.Tests;

internal static class ColorFixtures
{
    internal static string PathFor(string name) => Path.Combine(AppContext.BaseDirectory, "Fixtures/Color", name);

    internal static void EqualSrgbPixels(SKBitmap expected, SKBitmap actual, int tolerance = 3)
    {
        Assert.Equal(expected.Width, actual.Width); Assert.Equal(expected.Height, actual.Height);
        int maxError = 0;
        for (int y = 0; y < actual.Height; y++)
            for (int x = 0; x < actual.Width; x++)
            {
                var a = expected.GetPixel(x, y); var b = actual.GetPixel(x, y);
                maxError = Math.Max(maxError, Math.Max(Math.Abs(a.Red - b.Red),
                    Math.Max(Math.Abs(a.Green - b.Green), Math.Abs(a.Blue - b.Blue))));
                Assert.Equal(a.Alpha, b.Alpha);
            }
        Assert.True(maxError <= tolerance, $"Maximum channel error {maxError} exceeds {tolerance}.");
    }

    internal static byte[] JpegWithProfile(byte[] profile, string fault = "", bool split = false)
    {
        using var bitmap = new SKBitmap(16, 16); bitmap.Erase(SKColors.CornflowerBlue);
        using var jpeg = bitmap.Encode(SKEncodedImageFormat.Jpeg, 100);
        using var result = new MemoryStream(); result.Write(new byte[] { 0xff, 0xd8 });
        var chunks = split ? new[] { profile[..(profile.Length / 2)], profile[(profile.Length / 2)..] } : new[] { profile };
        // Deliberately reversed physical order: ICC sequence numbers, not marker order, govern assembly.
        for (int index = chunks.Length - 1; index >= 0; index--)
        {
            if (fault == "missing" && index == 0) continue;
            int length = chunks[index].Length + 16;
            result.Write(new byte[] { 0xff, 0xe2, (byte)(length >> 8), (byte)length });
            result.Write("ICC_PROFILE\0"u8);
            result.WriteByte((byte)(fault == "duplicate" ? 1 : index + 1));
            result.WriteByte((byte)(fault == "zeroCount" ? 0 : chunks.Length));
            result.Write(chunks[index]);
        }
        result.Write(jpeg.ToArray().AsSpan(2)); return result.ToArray();
    }
}

public sealed class ImageColorFidelityTests : IDisposable
{
    private readonly string directory = Path.Combine(Path.GetTempPath(), "colour-fidelity-" + Guid.NewGuid().ToString("N"));
    private string Project => Path.Combine(directory, "photo.sxedit");
    public ImageColorFidelityTests() => Directory.CreateDirectory(directory);
    public void Dispose() => Directory.Delete(directory, true);

    [Theory]
    [InlineData("adobe-rgb")][InlineData("display-p3")][InlineData("srgb")]
    public void Profiled_JPEG_rasters_round_trip_against_independent_LittleCMS_reference(string name)
    {
        byte[] original = File.ReadAllBytes(ColorFixtures.PathFor(name + ".jpg"));
        using var raster = SKBitmap.Decode(original);
        using var expected = SKBitmap.Decode(ColorFixtures.PathFor(name + "-srgb.png"));
        Assert.NotNull(raster.ColorSpace);
        if (name != "srgb")
        {
            Assert.False(raster.ColorSpace.IsSrgb);
            using var profile = raster.ColorSpace.ToProfile();
            Assert.Equal(IntPtr.Zero, profile.Buffer); // Valid transform, not an ICC byte serializer.
            Assert.NotEqual(raster.GetPixel(50, 50), expected.GetPixel(50, 50));
        }
        using var inserted = new ImageAnnotation();
        inserted.SetImage(EditorDocumentSnapshot.CopyBitmap(raster));
        using var snapshot = EditorDocumentSnapshot.Capture(raster, new(320, 200), [inserted],
            new() { Enabled = true, BackgroundMode = "Image" }, raster,
            new ImportedImageAsset(original, "source.jpg", "image/jpeg"));
        var before = raster.GetPixelSpan().ToArray();
        EditableProjectCodec.Save(Project, snapshot);
        using var loaded = EditableProjectCodec.Load(Project);
        Assert.True(loaded.BaseRaster.ColorSpace.IsSrgb);
        ColorFixtures.EqualSrgbPixels(expected, loaded.BaseRaster);
        ColorFixtures.EqualSrgbPixels(expected, loaded.BackgroundRaster!);
        ColorFixtures.EqualSrgbPixels(expected, ((ImageAnnotation)Assert.Single(loaded.Annotations)).ImageBitmap!);
        Assert.Equal(original, loaded.OriginalImport!.CopyEncodedBytes());
        Assert.Equal(before, raster.GetPixelSpan().ToArray()); // Neither live source nor snapshot was normalized in place.
        Assert.Equal(before, snapshot.BaseRaster.GetPixelSpan().ToArray());
        EditableProjectCodec.Save(Project, loaded);
        using var again = EditableProjectCodec.Load(Project);
        AnnotationSamples.EqualPixels(loaded.BaseRaster, again.BaseRaster);
        Assert.Equal(snapshot.Annotations[0].Id, again.Annotations[0].Id);
        snapshot.Dispose(); Assert.NotEqual(IntPtr.Zero, loaded.BaseRaster.GetPixels());
    }

    [Theory]
    [InlineData("adobe-rgb")][InlineData("display-p3")]
    public Task Display_conversion_is_colour_managed_and_readback_declares_srgb(string name) =>
        SnapshotTestApplication.Session.Dispatch(() =>
        {
            using var source = SKBitmap.Decode(ColorFixtures.PathFor(name + ".jpg"));
            using var display = BitmapConversionHelpers.ToAvaloniBitmap(source);
            using var readback = BitmapConversionHelpers.ToSKBitmap(display);
            using var expected = SKBitmap.Decode(ColorFixtures.PathFor(name + "-srgb.png"));
            Assert.True(readback.ColorSpace.IsSrgb);
            ColorFixtures.EqualSrgbPixels(expected, readback);
            return true;
        }, CancellationToken.None);

    [Theory]
    [InlineData(SKAlphaType.Premul)][InlineData(SKAlphaType.Unpremul)]
    public void Converted_rasters_preserve_alpha_and_ownership(SKAlphaType alpha)
    {
        using var space = SKColorSpace.CreateRgb(SKColorSpaceTransferFn.TwoDotTwo, SKColorSpaceXyz.AdobeRgb);
        using var source = new SKBitmap(new SKImageInfo(8, 8, SKColorType.Rgba8888, alpha, space));
        source.Erase(new SKColor(100, 160, 190, 128));
        using var snapshot = EditorDocumentSnapshot.Capture(source, new(8, 8), [], new(), null, null);
        EditableProjectCodec.Save(Project, snapshot);
        using var loaded = EditableProjectCodec.Load(Project);
        Assert.Equal(alpha, loaded.BaseRaster.AlphaType);
        Assert.Equal(SKColorType.Rgba8888, loaded.BaseRaster.ColorType);
        Assert.Equal(128, loaded.BaseRaster.GetPixel(0, 0).Alpha);
        var pixel = loaded.BaseRaster.GetPixel(0, 0);
        Assert.InRange(pixel.Red, 97, 103); Assert.InRange(pixel.Green, 157, 163); Assert.InRange(pixel.Blue, 187, 193);
        loaded.Dispose(); Assert.NotEqual(IntPtr.Zero, source.GetPixels());
    }

    [Theory]
    [InlineData(false)][InlineData(true)]
    public void Valid_JPEG_ICC_can_use_one_or_reordered_multiple_APP2_segments(bool split)
    {
        byte[] jpeg = ColorFixtures.JpegWithProfile(File.ReadAllBytes(ColorFixtures.PathFor("adobe-rgb.icc")), split: split);
        DocumentColorManagement.ValidateJpegProfile(jpeg);
        using var decoded = SKBitmap.Decode(jpeg);
        Assert.False(decoded.ColorSpace.IsSrgb);
        using var normalized = DocumentColorManagement.CopyForEditing(decoded);
        Assert.True(normalized.ColorSpace.IsSrgb);
    }

    [Theory]
    [InlineData("missing")][InlineData("duplicate")][InlineData("zeroCount")]
    [InlineData("corrupt")][InlineData("unsupported")]
    public void Invalid_or_unsupported_JPEG_profiles_are_rejected(string fault)
    {
        byte[] profile = fault == "corrupt" ? new byte[] { 1, 2, 3 } :
            File.ReadAllBytes(ColorFixtures.PathFor(fault == "unsupported" ? "unsupported-lab.icc" : "adobe-rgb.icc"));
        Assert.Throws<InvalidDataException>(() => DocumentColorManagement.ValidateJpegProfile(
            ColorFixtures.JpegWithProfile(profile, fault, split: fault is "missing" or "duplicate")));
    }

    [Theory]
    [InlineData(false)][InlineData(true)]
    public void Unsupported_HDR_or_singular_RGB_space_does_not_replace_a_valid_project(bool singular)
    {
        using var valid = new SKBitmap(2, 2);
        using var initial = EditorDocumentSnapshot.Capture(valid, new(2, 2), [], new(), null, null);
        EditableProjectCodec.Save(Project, initial);
        byte[] before = File.ReadAllBytes(Project);
        using var space = SKColorSpace.CreateRgb(singular ? SKColorSpaceTransferFn.TwoDotTwo : SKColorSpaceTransferFn.Pq,
            singular ? new SKColorSpaceXyz(new float[9]) : SKColorSpaceXyz.Rec2020);
        using var raster = new SKBitmap(new SKImageInfo(2, 2, SKColorType.Bgra8888, SKAlphaType.Opaque, space));
        using var snapshot = EditorDocumentSnapshot.Capture(raster, new(2, 2), [], new(), null, null);
        Assert.Throws<InvalidDataException>(() => EditableProjectCodec.Save(Project, snapshot));
        Assert.Equal(before, File.ReadAllBytes(Project)); Assert.Empty(Directory.GetFiles(directory, "*.tmp"));
    }

    [Theory]
    [InlineData("adobe-rgb.icc", false)][InlineData("display-p3.icc", false)]
    [InlineData("unsupported-lab.icc", true)][InlineData("corrupt", true)]
    public void Existing_v1_ICC_contract_remains_readable_and_invalid_profiles_still_fail(string name, bool reject)
    {
        using var raster = SKBitmap.Decode(ColorFixtures.PathFor((reject ? "adobe-rgb" : Path.GetFileNameWithoutExtension(name)) + ".jpg"));
        using var snapshot = EditorDocumentSnapshot.Capture(raster, new(320, 200), [], new(), null, null);
        EditableProjectCodec.Save(Project, snapshot);
        using (var zip = ZipFile.Open(Project, ZipArchiveMode.Update))
        {
            var entry = zip.GetEntry("document.json")!;
            JsonObject manifest;
            using (var reader = new StreamReader(entry.Open())) manifest = JsonNode.Parse(reader.ReadToEnd())!.AsObject();
            byte[] profile = name == "corrupt" ? [1, 2, 3] : File.ReadAllBytes(ColorFixtures.PathFor(name));
            manifest["baseRaster"]!["colorSpace"] = "icc:" + Convert.ToBase64String(profile);
            string asset = manifest["baseRaster"]!["asset"]!.GetValue<string>();
            zip.GetEntry(asset)!.Delete();
            using (var pixels = zip.CreateEntry(asset).Open()) pixels.Write(raster.GetPixelSpan());
            entry.Delete();
            using var writer = new StreamWriter(zip.CreateEntry("document.json").Open()); writer.Write(manifest.ToJsonString());
        }
        if (reject) Assert.Throws<InvalidDataException>(() => EditableProjectCodec.Load(Project));
        else
        {
            using var loaded = EditableProjectCodec.Load(Project);
            Assert.False(loaded.BaseRaster.ColorSpace.IsSrgb);
            AnnotationSamples.EqualPixels(raster, loaded.BaseRaster);
        }
    }
}
