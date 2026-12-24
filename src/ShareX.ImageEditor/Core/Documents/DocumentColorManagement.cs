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

using SkiaSharp;

namespace ShareX.ImageEditor.Core.Documents;

/// <summary>SDR photographic RGB policy. Conversions return an independent, caller-owned raster.</summary>
internal static class DocumentColorManagement
{
    internal static void ValidatePhotographicSpace(SKColorSpace space)
    {
        // HDR transfer functions use special negative G tokens in skcms. They need
        // an explicit tone-mapping/precision policy, not this 8-bit SDR conversion.
        if (!space.GetNumericalTransferFunction(out var transfer) || transfer.G <= 0 ||
            transfer.Values.Any(v => !float.IsFinite(v)) ||
            !space.ToColorSpaceXyz(out var xyz) || xyz.Values.Any(v => !float.IsFinite(v)))
            throw new InvalidDataException("Unsupported photographic RGB colour space.");
        var m = xyz.Values;
        double determinant = m[0] * (m[4] * m[8] - m[5] * m[7]) -
            m[1] * (m[3] * m[8] - m[5] * m[6]) + m[2] * (m[3] * m[7] - m[4] * m[6]);
        if (!double.IsFinite(determinant) || Math.Abs(determinant) < 1e-9)
            throw new InvalidDataException("Invalid photographic RGB colour matrix.");
        float previous = -1e-5f;
        foreach (float input in new[] { 0f, .25f, .5f, .75f, 1f })
        {
            float value = transfer.Transform(input);
            if (!float.IsFinite(value) || value < previous - 1e-5f || value < -1e-5f || value > 1.00001f)
                throw new InvalidDataException("Unsupported photographic RGB transfer function.");
            previous = value;
        }
    }

    internal static SKBitmap ToSrgb(SKBitmap source)
    {
        if (source.ColorSpace is { } space) ValidatePhotographicSpace(space);
        using var srgb = SKColorSpace.CreateSrgb();
        var result = new SKBitmap(source.Info.WithColorSpace(srgb));
        try
        {
            using var pixels = source.PeekPixels();
            if (result.GetPixels() == IntPtr.Zero || pixels == null ||
                !pixels.ReadPixels(result.Info, result.GetPixels(), result.RowBytes, 0, 0))
                throw new InvalidDataException("Could not colour-convert the document raster to sRGB.");
            return result;
        }
        catch { result.Dispose(); throw; }
    }

    internal static SKBitmap CopyForEditing(SKBitmap source) => source.ColorSpace is { IsSrgb: false }
        ? ToSrgb(source) : EditorDocumentSnapshot.CopyBitmap(source);

    /// <summary>
    /// Skia can silently ignore unusable JPEG ICC metadata. Validate embedded APP2
    /// profiles before import so we never save uninterpreted channels as sRGB.
    /// Other image formats continue to use Skia's decoder and existing validation.
    /// </summary>
    internal static void ValidateJpegProfile(ReadOnlySpan<byte> bytes)
    {
        if (bytes.Length < 2 || bytes[0] != 0xff || bytes[1] != 0xd8) return;
        var chunks = new SortedDictionary<int, byte[]>();
        int count = 0, position = 2;
        while (position < bytes.Length)
        {
            if (bytes[position++] != 0xff) throw new InvalidDataException("Invalid JPEG header.");
            while (position < bytes.Length && bytes[position] == 0xff) position++;
            if (position == bytes.Length) throw new InvalidDataException("Truncated JPEG header.");
            int marker = bytes[position++];
            if (marker is 0xda or 0xd9) break; // Start of entropy data or end of image.
            if (marker is 0x01 or >= 0xd0 and <= 0xd7) continue;
            if (position + 2 > bytes.Length) throw new InvalidDataException("Truncated JPEG segment.");
            int length = (bytes[position] << 8) | bytes[position + 1];
            if (length < 2 || length > bytes.Length - position) throw new InvalidDataException("Invalid JPEG segment length.");
            var payload = bytes.Slice(position + 2, length - 2);
            position += length;
            if (marker != 0xe2 || !payload.StartsWith("ICC_PROFILE\0"u8)) continue;
            if (payload.Length < 14) throw new InvalidDataException("Truncated JPEG ICC segment.");
            int sequence = payload[12], total = payload[13];
            if (total == 0 || sequence == 0 || sequence > total || (count != 0 && total != count) ||
                !chunks.TryAdd(sequence, payload[14..].ToArray()))
                throw new InvalidDataException("Invalid JPEG ICC segment ordering.");
            count = total;
        }
        if (chunks.Count == 0) return;
        if (chunks.Count != count) throw new InvalidDataException("Incomplete JPEG ICC profile.");
        byte[] data = new byte[chunks.Values.Sum(c => c.Length)];
        int offset = 0;
        foreach (var chunk in chunks.Values) { chunk.CopyTo(data, offset); offset += chunk.Length; }
        using var profile = SKColorSpaceIccProfile.Create(data)
            ?? throw new InvalidDataException("Invalid embedded JPEG ICC profile.");
        using var space = SKColorSpace.CreateIcc(profile)
            ?? throw new InvalidDataException("Unsupported embedded JPEG ICC profile; photographic RGB is required.");
        ValidatePhotographicSpace(space);
    }
}
