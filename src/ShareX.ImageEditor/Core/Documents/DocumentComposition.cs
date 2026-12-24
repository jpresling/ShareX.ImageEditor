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

namespace ShareX.ImageEditor.Core.Documents;

/// <summary>Value-only composition settings, independent of Avalonia brushes and controls.</summary>
public sealed record DocumentComposition
{
    public bool Enabled { get; init; }
    public string BackgroundMode { get; init; } = "Transparent";
    public string Color { get; init; } = "#00000000";
    public string GradientStartColor { get; init; } = "#FFFF7E5F";
    public string GradientEndColor { get; init; } = "#FFFEB47B";
    public double GradientStartX { get; init; }
    public double GradientStartY { get; init; }
    public double GradientEndX { get; init; } = 1;
    public double GradientEndY { get; init; } = 1;
    public string ImageLayout { get; init; } = "UniformToFill";
    public string ImageAlignmentX { get; init; } = "Center";
    public string ImageAlignmentY { get; init; } = "Center";
    public DocumentRect ImageSourceRect { get; init; } = new(0, 0, 1, 1, true);
    public DocumentRect ImageDestinationRect { get; init; } = new(0, 0, 1, 1, true);
    public double ImageOpacity { get; init; } = 1;
    public string ImageTileMode { get; init; } = "None";
    public double Margin { get; init; }
    public double Padding { get; init; }
    public bool SmartPadding { get; init; }
    public DocumentInsets ResolvedCropInsets { get; init; }
    public DocumentInsets ResolvedCanvasPadding { get; init; }
    public DocumentInsets ResolvedSmartPadding { get; init; }
    public string ResolvedSmartPaddingColor { get; init; } = "#00000000";
    public double ResolvedCornerRadius { get; init; }
    public DocumentShadow ResolvedShadow { get; init; }
    public string OutputAspectRatio { get; init; } = "Auto";
    public double CornerRadius { get; init; }
    public double ShadowRadius { get; init; }
    public string ShadowColor { get; init; } = "#80000000";
}

public readonly record struct DocumentRect(double X, double Y, double Width, double Height, bool Relative);
public readonly record struct DocumentShadow(double OffsetX, double OffsetY, double Blur, double Spread, string? Color, bool Inset);

public readonly record struct DocumentInsets(double Left, double Top, double Right, double Bottom);

/// <summary>
/// Optional provenance supplied at import. This is NOT the current editable base or an export.
/// Encoded bytes are copied on input and output; no external file is required.
/// </summary>
public sealed class ImportedImageAsset
{
    private readonly byte[] bytes;
    public string? FileName { get; }
    public string? MediaType { get; }
    public ImportedImageAsset(ReadOnlySpan<byte> encodedBytes, string? fileName = null, string? mediaType = null)
    {
        bytes = encodedBytes.ToArray();
        FileName = fileName;
        MediaType = mediaType;
    }
    public byte[] CopyEncodedBytes() => bytes.ToArray();
}
