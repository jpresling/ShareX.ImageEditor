#region License Information (GPL v3)

/*
    ShareX.ImageEditor - The UI-agnostic Editor library for ShareX
    Copyright (c) 2007-2026 ShareX Team

    This program is free software; you can redistribute it and/or
    modify it under the terms of the GNU General Public License
    as published by the Free Software Foundation; either version 2
    of the License, or (at your option) any later version.

    This program is distributed in the hope that it will be useful,
    but WITHOUT ANY WARRANTY; without even the implied warranty of
    MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE.  See the
    GNU General Public License for more details.

    You should have received a copy of the GNU General Public License
    along with this program; if not, write to the Free Software
    Foundation, Inc., 51 Franklin Street, Fifth Floor, Boston, MA  02110-1301, USA.

    Optionally you can also view the license at <http://www.gnu.org/licenses/>.
*/

#endregion License Information (GPL v3)

using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.Json.Nodes;
using ShareX.ImageEditor.Core.Annotations;
using ShareX.ImageEditor.Core.Documents;
using SkiaSharp;

namespace ShareX.ImageEditor.Core.Projects;

/// <summary>V1 ZIP codec. Call with a detached snapshot; keep it alive and read-only until Save returns.</summary>
public static class EditableProjectCodec
{
    public const int CurrentVersion = 1;
    internal const long MaxBytes = 128L * 1024 * 1024;
    internal const int MaxAssetBytes = 64 * 1024 * 1024;
    internal const int MaxJsonBytes = 8 * 1024 * 1024;
    internal const int MaxEntries = 4096;
    internal const int MaxAnnotations = 2048;

    /// <summary>Writes a unique sibling temporary file, flushes it, then replaces the destination.</summary>
    public static void Save(string path, EditorDocumentSnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        path = Path.GetFullPath(path);
        string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using (var file = new FileStream(temp, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None))
            {
                using (var zip = new ZipArchive(file, ZipArchiveMode.Create, leaveOpen: true))
                    Write(zip, snapshot);
                file.Flush(flushToDisk: true);
                if (file.Length > MaxBytes) throw new InvalidDataException("Container is too large.");
            }
            File.Move(temp, path, overwrite: true); // Same directory/filesystem; never delete the old file first.
        }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }

    /// <summary>Loads an independent disposable snapshot. No external asset paths are opened.</summary>
    public static EditorDocumentSnapshot Load(string path)
    {
        using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        if (file.Length > MaxBytes) throw new InvalidDataException("Container is too large.");
        try
        {
            using var zip = new ZipArchive(file, ZipArchiveMode.Read);
            return Read(zip);
        }
        catch (Exception e) when (e is JsonException or ArgumentException or InvalidOperationException or OverflowException or FormatException or EndOfStreamException)
        { throw new InvalidDataException("Malformed editable project.", e); }
    }

    private static void Write(ZipArchive zip, EditorDocumentSnapshot snapshot)
    {
        if (snapshot.CanvasSize.Width > 16384 || snapshot.CanvasSize.Height > 16384)
            throw new InvalidDataException("Canvas too large.");
        var budget = new Budget();
        int nextAsset = 0;
        string Asset(byte[] bytes)
        {
            if (bytes.Length > MaxAssetBytes) throw new InvalidDataException("Asset is too large.");
            budget.Add(bytes.Length);
            string name = $"assets/{nextAsset++:D6}.bin";
            using var stream = zip.CreateEntry(name, CompressionLevel.Optimal).Open();
            stream.Write(bytes);
            return name;
        }
        JsonObject Raster(SKBitmap bitmap)
        {
            ValidateRaster(bitmap.Width, bitmap.Height, bitmap.ColorType, bitmap.AlphaType);
            // ToProfile describes skcms transforms; its Buffer is not an ICC serializer.
            // Keep exact bytes when representable, otherwise colour-convert supported RGB.
            using SKBitmap? converted = TryWriteColorSpace(bitmap.ColorSpace, out var profile)
                ? null : DocumentColorManagement.ToSrgb(bitmap);
            if (converted != null) { bitmap = converted; profile = "srgb"; }
            // Tight rows avoid storing uninitialized padding bytes.
            int stride = checked(bitmap.Width * 4);
            byte[] bytes = new byte[checked(stride * bitmap.Height)];
            var pixels = bitmap.GetPixelSpan();
            for (int y = 0; y < bitmap.Height; y++) pixels.Slice(y * bitmap.RowBytes, stride).CopyTo(bytes.AsSpan(y * stride));
            return new JsonObject
            {
                ["asset"] = Asset(bytes), ["width"] = bitmap.Width, ["height"] = bitmap.Height,
                ["colorType"] = bitmap.ColorType == SKColorType.Bgra8888 ? "bgra8888" : "rgba8888",
                ["alphaType"] = bitmap.AlphaType switch { SKAlphaType.Opaque => "opaque", SKAlphaType.Premul => "premul", _ => "unpremul" },
                ["colorSpace"] = profile
            };
        }
        if (snapshot.Annotations.Count > MaxAnnotations) throw new InvalidDataException("Too many annotations.");
        var annotations = new JsonArray();
        foreach (var annotation in snapshot.Annotations)
        {
            var item = ProjectContract.WriteAnnotation(annotation);
            if (annotation is ImageAnnotation image)
                item["bitmap"] = Raster(image.ImageBitmap ?? throw new InvalidDataException("Missing image bitmap."));
            annotations.Add(item);
        }
        var j = new JsonObject
        {
            ["format"] = "sharex-editable-project", ["version"] = CurrentVersion,
            ["revisionId"] = snapshot.RevisionId.ToString(),
            ["canvas"] = new JsonArray(snapshot.CanvasSize.Width, snapshot.CanvasSize.Height),
            ["baseRaster"] = Raster(snapshot.BaseRaster),
            ["backgroundRaster"] = snapshot.BackgroundRaster is { } background ? Raster(background) : null,
            ["composition"] = ProjectContract.WriteComposition(snapshot.Composition),
            ["annotations"] = annotations
        };
        if (snapshot.OriginalImport is { } original)
            j["originalImport"] = new JsonObject { ["asset"] = Asset(original.CopyEncodedBytes()),
                ["fileName"] = original.FileName, ["mediaType"] = original.MediaType };
        byte[] json = JsonSerializer.SerializeToUtf8Bytes(j);
        if (json.Length > MaxJsonBytes) throw new InvalidDataException("Manifest is too large.");
        budget.Add(json.Length);
        using var manifest = zip.CreateEntry("document.json", CompressionLevel.Optimal).Open();
        manifest.Write(json);
    }

    private static EditorDocumentSnapshot Read(ZipArchive zip)
    {
        if (zip.Entries.Count > MaxEntries) throw new InvalidDataException("Too many ZIP entries.");
        var entries = new Dictionary<string, ZipArchiveEntry>(StringComparer.OrdinalIgnoreCase);
        var declared = new Budget();
        foreach (var entry in zip.Entries)
        {
            string name = entry.FullName;
            if (!SafePath(name) || !entries.TryAdd(name, entry)) throw new InvalidDataException("Unsafe or duplicate ZIP entry.");
            if (entry.Length > (name == "document.json" ? MaxJsonBytes : MaxAssetBytes)) throw new InvalidDataException("Entry too large.");
            declared.Add(entry.Length);
        }
        var reads = new Budget();
        byte[] Bytes(string name, int limit)
        {
            if (!SafePath(name) || !entries.TryGetValue(name, out var entry) || entry.FullName != name)
                throw new InvalidDataException($"Missing or invalid asset: {name}");
            if (entry.Length > limit) throw new InvalidDataException("Entry too large.");
            reads.Add(entry.Length); // Also bounds repeated references to the same compressed asset.
            byte[] result = new byte[checked((int)entry.Length)];
            using var stream = entry.Open(); stream.ReadExactly(result);
            if (stream.ReadByte() != -1) throw new InvalidDataException("Entry length mismatch.");
            return result;
        }
        using var doc = JsonDocument.Parse(Bytes("document.json", MaxJsonBytes), new JsonDocumentOptions { MaxDepth = 32 });
        CheckJson(doc.RootElement);
        var j = Object(JsonNode.Parse(doc.RootElement.GetRawText()));
        if (ProjectContract.Get<string>(j, "format") != "sharex-editable-project" || ProjectContract.Get<int>(j, "version") != CurrentVersion)
            throw new InvalidDataException("Unsupported editable project format/version.");
        SKBitmap Raster(JsonObject node)
        {
            int width = ProjectContract.Get<int>(node, "width"), height = ProjectContract.Get<int>(node, "height");
            var color = ProjectContract.Get<string>(node, "colorType") switch { "bgra8888" => SKColorType.Bgra8888, "rgba8888" => SKColorType.Rgba8888, _ => SKColorType.Unknown };
            var alpha = ProjectContract.Get<string>(node, "alphaType") switch { "opaque" => SKAlphaType.Opaque, "premul" => SKAlphaType.Premul, "unpremul" => SKAlphaType.Unpremul, _ => SKAlphaType.Unknown };
            ValidateRaster(width, height, color, alpha);
            var bytes = Bytes(ProjectContract.Get<string>(node, "asset"), MaxAssetBytes);
            if (bytes.Length != checked(width * height * 4)) throw new InvalidDataException("Raster length mismatch.");
            string? profile = ProjectContract.Get<string?>(node, "colorSpace");
            if (profile?.Length > 90000) throw new InvalidDataException("Colour profile too large.");
            using var space = ReadColorSpace(profile);
            var bitmap = new SKBitmap(new SKImageInfo(width, height, color, alpha, space));
            try
            {
                if (bitmap.GetPixels() == IntPtr.Zero) throw new InvalidDataException("Raster allocation failed.");
                bytes.AsSpan().CopyTo(bitmap.GetPixelSpan());
                return bitmap;
            }
            catch { bitmap.Dispose(); throw; }
        }
        SKBitmap? source = null, background = null;
        var annotations = new List<Annotation>();
        try
        {
            source = Raster(Object(j["baseRaster"]));
            background = j["backgroundRaster"] == null ? null : Raster(Object(j["backgroundRaster"]));
            var list = (j["annotations"] as JsonArray ?? throw new InvalidDataException("Missing annotations."));
            if (list.Count > MaxAnnotations) throw new InvalidDataException("Too many annotations.");
            foreach (var item in list)
            {
                var annotation = ProjectContract.ReadAnnotation(Object(item));
                annotations.Add(annotation);
                if (annotation is ImageAnnotation image) image.SetImage(Raster(Object(item!["bitmap"])));
            }
            ImportedImageAsset? original = null;
            if (j["originalImport"] != null)
            {
                var o = Object(j["originalImport"]);
                original = new ImportedImageAsset(Bytes(ProjectContract.Get<string>(o, "asset"), MaxAssetBytes),
                    ProjectContract.Get<string?>(o, "fileName"), ProjectContract.Get<string?>(o, "mediaType"));
            }
            var canvas = ProjectContract.Get<SKSize>(j, "canvas");
            if (canvas.Width > 16384 || canvas.Height > 16384) throw new InvalidDataException("Canvas too large.");
            return EditorDocumentSnapshot.Capture(source, canvas, annotations,
                ProjectContract.ReadComposition(Object(j["composition"])), background, original,
                ProjectContract.Get<Guid>(j, "revisionId"), allowCrop: true);
        }
        finally
        {
            source?.Dispose(); background?.Dispose();
            foreach (var annotation in annotations.OfType<IDisposable>()) annotation.Dispose();
        }
    }

    private static JsonObject Object(JsonNode? node) => node as JsonObject ?? throw new InvalidDataException("Missing object.");

    private static bool TryWriteColorSpace(SKColorSpace? space, out string? value)
    {
        value = null;
        if (space == null) return true;
        using var srgb = SKColorSpace.CreateSrgb();
        using var linear = SKColorSpace.CreateSrgbLinear();
        if (SKColorSpace.Equal(space, srgb)) { value = "srgb"; return true; }
        if (SKColorSpace.Equal(space, linear)) { value = "srgb-linear"; return true; }
        using var profile = space.ToProfile();
        if (profile.Buffer == IntPtr.Zero || profile.Size <= 0) return false;
        if (profile.Size > 65536) throw new InvalidDataException("Colour profile too large.");
        byte[] bytes = new byte[checked((int)profile.Size)];
        Marshal.Copy(profile.Buffer, bytes, 0, bytes.Length);
        value = "icc:" + Convert.ToBase64String(bytes);
        return true;
    }

    private static SKColorSpace? ReadColorSpace(string? value) => value switch
    {
        null => null,
        "srgb" => SKColorSpace.CreateSrgb(),
        "srgb-linear" => SKColorSpace.CreateSrgbLinear(),
        _ when value.StartsWith("icc:", StringComparison.Ordinal) => SKColorSpace.CreateIcc(Convert.FromBase64String(value[4..]))
            ?? throw new InvalidDataException("Invalid ICC profile."),
        _ => throw new InvalidDataException("Unsupported colour space.")
    };

    private static bool SafePath(string path) => path.Length is > 0 and <= 200 &&
        path.Split('/').All(part => part.Length > 0 && part != "." && part != ".." &&
            part.All(c => char.IsAsciiLetterOrDigit(c) || c is '.' or '_' or '-'));

    private static void ValidateRaster(int width, int height, SKColorType color, SKAlphaType alpha)
    {
        if (width <= 0 || height <= 0 || width > 16384 || height > 16384 || (long)width * height * 4 > MaxAssetBytes ||
            color is not (SKColorType.Bgra8888 or SKColorType.Rgba8888) || alpha is not (SKAlphaType.Opaque or SKAlphaType.Premul or SKAlphaType.Unpremul))
            throw new InvalidDataException("Unsupported raster format or dimensions.");
    }

    private static void CheckJson(JsonElement element)
    {
        if (element.ValueKind == JsonValueKind.Object)
        {
            var names = new HashSet<string>(StringComparer.Ordinal);
            foreach (var property in element.EnumerateObject())
            {
                if (!names.Add(property.Name)) throw new InvalidDataException("Duplicate JSON field.");
                CheckJson(property.Value);
            }
        }
        else if (element.ValueKind == JsonValueKind.Array)
            foreach (var child in element.EnumerateArray()) CheckJson(child);
    }

    private sealed class Budget
    {
        private long bytes;
        private int entries;
        internal void Add(long count)
        {
            if (count < 0 || count > MaxBytes - bytes || ++entries > MaxEntries)
                throw new InvalidDataException("Project resource limit exceeded.");
            bytes += count;
        }
    }
}
