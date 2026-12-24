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

using ShareX.ImageEditor.Core.Annotations;
using SkiaSharp;

namespace ShareX.ImageEditor.Core.Documents;

/// <summary>
/// Owned, detached editable state. Read-only by contract: borrowed annotation/bitmap
/// references must not be mutated or disposed by consumers. Dispose after all readers finish.
/// Clone for an independently owned copy. No UI controls, history or flattened export.
/// </summary>
public sealed class EditorDocumentSnapshot : IDisposable
{
    private SKBitmap? baseRaster;
    private SKBitmap? backgroundRaster;
    private List<Annotation> annotations = [];
    private bool disposed;
    private IReadOnlyList<Annotation> annotationView = Array.Empty<Annotation>();

    /// <summary>Identity of this captured state, not a live edit counter or file-format version.</summary>
    public Guid RevisionId { get; private init; }
    public SKSize CanvasSize { get; private init; }
    public DocumentComposition Composition { get; private init; } = new();
    public ImportedImageAsset? OriginalImport { get; private init; }
    public SKBitmap BaseRaster { get { ThrowIfDisposed(); return baseRaster!; } }
    public SKBitmap? BackgroundRaster { get { ThrowIfDisposed(); return backgroundRaster; } }
    public IReadOnlyList<Annotation> Annotations { get { ThrowIfDisposed(); return annotationView; } }

    private EditorDocumentSnapshot() { }

    // Caller guarantees an owner-thread, synchronous capture of quiescent live state.
    // The codec opts into legacy Crop preservation; live capture still rejects pending crops.
    internal static EditorDocumentSnapshot Capture(SKBitmap source, SKSize canvasSize,
        IEnumerable<Annotation> liveAnnotations, DocumentComposition composition,
        SKBitmap? background, ImportedImageAsset? original, Guid? revision = null, bool allowCrop = false)
    {
        ArgumentNullException.ThrowIfNull(source);
        if (source.Handle == IntPtr.Zero || source.Width <= 0 || source.Height <= 0)
            throw new ArgumentException("A live base raster is required.", nameof(source));
        if (!float.IsFinite(canvasSize.Width) || !float.IsFinite(canvasSize.Height) ||
            canvasSize.Width <= 0 || canvasSize.Height <= 0)
            throw new ArgumentException("Positive finite canvas dimensions are required.", nameof(canvasSize));

        if (composition.Enabled && composition.BackgroundMode is "Image" or "Wallpaper" && background == null)
            throw new InvalidOperationException("An enabled image background must have an embedded raster.");

        var result = new EditorDocumentSnapshot
        {
            RevisionId = revision ?? Guid.NewGuid(), CanvasSize = canvasSize,
            Composition = composition, OriginalImport = original
        };
        try
        {
            result.baseRaster = CopyBitmap(source);
            result.backgroundRaster = background == null ? null : CopyBitmap(background);
            var ids = new HashSet<Guid>();
            foreach (var annotation in liveAnnotations)
            {
                if (annotation is CutOutAnnotation || (!allowCrop && annotation is CropAnnotation))
                    throw new InvalidOperationException("Finish or cancel crop/cut-out before capture.");
                if (!ids.Add(annotation.Id))
                    throw new InvalidOperationException("Annotation IDs must be unique within a document.");
                var clone = annotation.Clone(); // Preserves fields without running JSON setters.
                result.annotations.Add(clone);
                clone.IsSelected = false;
                if (clone is ImageAnnotation image)
                {
                    var liveImage = (ImageAnnotation)annotation;
                    if (liveImage.ImageBitmap == null)
                        throw new InvalidOperationException("Image annotations require an embedded bitmap before capture.");
                    // SKBitmap.Copy can normalize RGB under alpha=0. Use a byte-preserving
                    // copy at the document boundary, including inserted image subclasses.
                    image.SetImage(CopyBitmap(liveImage.ImageBitmap));
                }
            }
            result.annotationView = result.annotations.AsReadOnly();
            return result;
        }
        catch { result.Dispose(); throw; }
    }

    internal static SKBitmap CopyBitmap(SKBitmap bitmap)
    {
        if (bitmap.Handle == IntPtr.Zero) throw new ObjectDisposedException(nameof(bitmap));
        var copy = new SKBitmap(bitmap.Info, bitmap.RowBytes);
        try
        {
            if (copy.GetPixels() == IntPtr.Zero)
                throw new InvalidOperationException("Unable to allocate bitmap copy.");
            bitmap.GetPixelSpan().CopyTo(copy.GetPixelSpan());
            return copy;
        }
        catch { copy.Dispose(); throw; }
    }

    public EditorDocumentSnapshot Clone()
    {
        ThrowIfDisposed();
        return Capture(baseRaster!, CanvasSize, annotations, Composition, backgroundRaster, OriginalImport, RevisionId, allowCrop: true);
    }

    internal (SKBitmap Base, SKBitmap? Background, List<Annotation> Annotations) DetachResources()
    {
        ThrowIfDisposed();
        var resources = (baseRaster!, backgroundRaster, annotations);
        baseRaster = null; backgroundRaster = null; annotations = [];
        annotationView = Array.Empty<Annotation>(); disposed = true;
        return resources;
    }

    private void ThrowIfDisposed() => ObjectDisposedException.ThrowIf(disposed, this);

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        foreach (var annotation in annotations.OfType<IDisposable>()) annotation.Dispose();
        annotations.Clear();
        baseRaster?.Dispose(); backgroundRaster?.Dispose();
        baseRaster = null; backgroundRaster = null;
    }
}
