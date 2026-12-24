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
using ShareX.ImageEditor.Core.Documents;
using ShareX.ImageEditor.Core.History;
using SkiaSharp;

namespace ShareX.ImageEditor.Core.Editor;

public partial class EditorCore
{
    private readonly int documentOwnerThread = Environment.CurrentManagedThreadId;
    private bool documentDisposed;
    private SKBitmap? documentBackground;
    public DocumentComposition DocumentComposition { get; private set; } = new();
    public ImportedImageAsset? OriginalImport { get; private set; }

    /// <summary>
    /// Synchronous capture on the creating thread. All editing and supplied inputs must be
    /// confined to that thread; legacy mutable annotations are NOT made thread-safe by this API.
    /// UI hosts must also resolve their own transient editing state (see EditorView.CaptureDocument).
    /// Only the returned detached snapshot may be handed to asynchronous persistence.
    /// </summary>
    public EditorDocumentSnapshot CaptureDocument(DocumentComposition? composition = null,
        SKBitmap? backgroundRaster = null, ImportedImageAsset? originalImport = null)
    {
        VerifyDocumentAccess();
        if (_isDrawing || _isDragging || _isResizing)
            throw new InvalidOperationException("Finish or cancel the active interaction before capture.");
        if (SourceImage == null) throw new InvalidOperationException("No document is loaded.");
        return EditorDocumentSnapshot.Capture(SourceImage, CanvasSize, _annotations,
            composition ?? DocumentComposition, composition == null && backgroundRaster == null ? documentBackground : backgroundRaster,
            originalImport ?? OriginalImport);
    }

    /// <summary>
    /// Restores independent owned copies, resetting selection and history. The caller retains
    /// its snapshot and may dispose it immediately. Presentation composition mapping is a host
    /// adapter responsibility; this method does not manipulate controls or file paths.
    /// </summary>
    public void RestoreDocument(EditorDocumentSnapshot snapshot)
    {
        using var prepared = PrepareDocumentRestore(snapshot);
        RestorePreparedDocument(prepared);
    }

    internal EditorDocumentSnapshot PrepareDocumentRestore(EditorDocumentSnapshot snapshot)
    {
        VerifyDocumentAccess();
        ArgumentNullException.ThrowIfNull(snapshot);
        var copy = snapshot.Clone();
        try
        {
            foreach (var annotation in copy.Annotations)
            {
                if (annotation is BaseEffectAnnotation effect) effect.UpdateEffect(copy.BaseRaster);
                if (annotation is SpotlightAnnotation spotlight) spotlight.CanvasSize = copy.CanvasSize;
            }
            return copy;
        }
        catch { copy.Dispose(); throw; }
    }

    internal void RestorePreparedDocument(EditorDocumentSnapshot snapshot)
    {
        VerifyDocumentAccess();
        var resources = snapshot.DetachResources();
        ReleaseDocumentResources();
        SourceImage = resources.Base;
        documentBackground = resources.Background;
        _annotations.AddRange(resources.Annotations);
        CanvasSize = snapshot.CanvasSize;
        DocumentComposition = snapshot.Composition;
        OriginalImport = snapshot.OriginalImport;
        _history = new EditorHistory(this);
        _currentAnnotation = null; _selectedAnnotation = null;
        _isDrawing = false; _isDragging = false; _isResizing = false;
        SyncNumberCounterFromAnnotations();
        ImageChanged?.Invoke();
        AnnotationsRestored?.Invoke();
        HistoryChanged?.Invoke();
        InvalidateRequested?.Invoke();
    }

    private void VerifyDocumentAccess()
    {
        ObjectDisposedException.ThrowIf(documentDisposed, this);
        if (Environment.CurrentManagedThreadId != documentOwnerThread)
            throw new InvalidOperationException("Capture and restore must run synchronously on the editor's creating thread.");
    }

    private void ReleaseDocumentResources()
    {
        // Mementos contain independent clones; a restored memento transfers its list and then
        // clears it, so only current stack entries are owned by history here.
        var resources = new HashSet<IDisposable>(ReferenceEqualityComparer.Instance);
        foreach (var item in _annotations.OfType<IDisposable>()) resources.Add(item);
        foreach (var item in _history.GetOwnedAnnotationResources()) resources.Add(item);
        foreach (var item in resources) item.Dispose();
        _annotations.Clear();
        _history.Dispose();
        SourceImage?.Dispose(); SourceImage = null;
        documentBackground?.Dispose(); documentBackground = null;
        OriginalImport = null;
        DocumentComposition = new();
    }
}
