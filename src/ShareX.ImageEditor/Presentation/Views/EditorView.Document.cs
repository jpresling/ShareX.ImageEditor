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

using Avalonia.Controls;
using Avalonia.Threading;
using Avalonia.VisualTree;
using ShareX.ImageEditor.Core.Annotations;
using ShareX.ImageEditor.Core.Documents;
using ShareX.ImageEditor.Hosting;
using ShareX.ImageEditor.Presentation.ViewModels;

namespace ShareX.ImageEditor.Presentation.Views;

public partial class EditorView : IEditableDocumentEditor
{
    /// <summary>
    /// Captures one quiescent UI-thread state, synchronously and without yielding to events.
    /// Throws for unfinished edits; callers must let the user finish/cancel and retry.
    /// No file IO, rendered export, history or original-file inference is performed.
    /// </summary>
    public EditorDocumentSnapshot CaptureDocument(ImportedImageAsset? originalImport = null)
    {
        var vm = RequireQuiescentDocument();
        var composition = vm.CaptureDocumentComposition();
        using var background = composition.Background;
        return _editorCore.CaptureDocument(composition.Composition, background, originalImport);
    }

    internal void EnsureReadyToOpenDocument() => RequireQuiescentDocument(allowStartScreen: true);

    private MainViewModel RequireQuiescentDocument(bool allowStartScreen = false)
    {
        Dispatcher.UIThread.VerifyAccess();
        ObjectDisposedException.ThrowIf(_workspaceDisposed, this);
        if (DataContext is not MainViewModel vm)
            throw new InvalidOperationException("No editor view model is attached.");
        new DocumentCaptureState(
            TextEditing: this.GetVisualDescendants().OfType<TextBox>().Any(box => box.Tag is Annotation),
            PointerInteraction: _inputController.IsDrawingActive || _inputController.IsCropInteractionActive ||
                _selectionController.IsInteractionActive,
            PendingCrop: _inputController.HasPendingDocumentCrop,
            EffectPreview: vm.IsEffectPreviewActive,
            ModalEdit: (vm.IsModalOpen && !(allowStartScreen && vm.ModalContent is StartScreenDialogViewModel)) ||
                vm.IsRotateCustomAngleDialogOpen).EnsureReady();

        return vm;
    }

    private Avalonia.Input.IPointer? _documentInteractionPointer;
    private bool _restoringDocument;
    private bool _hasRestoredDocument;
    private int _documentGeneration;
    internal int DocumentGeneration => _documentGeneration;
    internal bool IsCurrentDocument(int generation) => !_workspaceDisposed && generation == _documentGeneration;

    private void PostDocumentUpdate(Action action)
    {
        if (_restoringDocument) return;
        int generation = _documentGeneration;
        Dispatcher.UIThread.Post(() =>
        {
            if (!_workspaceDisposed && generation == _documentGeneration) action();
        });
    }

    /// <summary>
    /// Replaces the loaded workspace synchronously on the UI thread. Borrows the snapshot;
    /// callers may dispose it immediately afterwards. Discards unfinished edits and resets history.
    /// The view must be loaded and have its MainViewModel attached.
    /// </summary>
    public void RestoreDocument(EditorDocumentSnapshot snapshot)
    {
        using var prepared = PrepareDocumentRestore(snapshot);
        RestorePreparedDocument(prepared);
    }

    internal sealed record PreparedDocument(EditorDocumentSnapshot Snapshot, MainViewModel.DocumentPresentation Presentation) : IDisposable
    {
        public void Dispose()
        {
            Presentation.Dispose();
            Snapshot.Dispose();
        }
    }

    internal PreparedDocument PrepareDocumentRestore(EditorDocumentSnapshot snapshot)
    {
        Dispatcher.UIThread.VerifyAccess();
        ObjectDisposedException.ThrowIf(_workspaceDisposed, this);
        if (!IsLoaded || _canvasControl == null || DataContext is not MainViewModel)
            throw new InvalidOperationException("Restore requires a loaded editor view and attached view model.");
        ArgumentNullException.ThrowIfNull(snapshot);
        var presentation = new MainViewModel.DocumentPresentation(snapshot);
        try { return new(_editorCore.PrepareDocumentRestore(snapshot), presentation); }
        catch { presentation.Dispose(); throw; }
    }

    internal void RestorePreparedDocument(PreparedDocument prepared)
    {
        Dispatcher.UIThread.VerifyAccess();
        ObjectDisposedException.ThrowIf(_workspaceDisposed, this);
        if (!IsLoaded || _canvasControl == null || DataContext is not MainViewModel vm)
            throw new InvalidOperationException("Restore requires a loaded editor view and attached view model.");
        _restoringDocument = true;
        try
        {
            var snapshot = prepared.Snapshot;
            _editorCore.RestorePreparedDocument(snapshot);
            _documentGeneration++; // Invalidate queued work from the previous document.
            _pendingAutoCopyImageVersion++;
            _cancelPendingImageInsertion?.Invoke();
            ClearEffectPreviewCache();
            _inputController.ResetDocumentInteraction();
            _selectionController.ResetDocumentInteraction();
            _zoomController.ResetDocumentInteraction();
            _documentInteractionPointer?.Capture(null); _documentInteractionPointer = null;
            HideInteractionCaptureLayer();
            ReleaseAnnotationDisplayBitmaps();
            this.FindControl<Canvas>("AnnotationCanvas")?.Children.Clear();
            this.FindControl<Canvas>("OverlayCanvas")?.Children.Clear();
            vm.ApplyDocumentPresentation(prepared.Presentation, snapshot.CanvasSize);
            _canvasControl.Initialize((int)snapshot.CanvasSize.Width, (int)snapshot.CanvasSize.Height);
            _skipNextCoreImageChanged = false; _suppressNextHistoryDirtyMark = false;
            _hasRestoredDocument = true;
            _pendingZoomToFitOnOpen = false; _pendingZoomToFitRetryCount = 0;
            OnAnnotationsRestored();
            UpdateViewModelHistoryState(vm); UpdateViewModelMetadata(vm);
            vm.RecalculateNumberCounter(_editorCore.Annotations);
            _zoomController.ResetScrollViewerOffset();
            vm.IsDirty = false;
        }
        finally { _restoringDocument = false; }
    }

    /// <summary>Captures both outputs without yielding; rejects unfinished interactions.</summary>
    public DocumentSaveArtifacts CaptureSaveArtifacts()
    {
        RequireQuiescentDocument();
        var rendered = GetSnapshot() ?? throw new InvalidOperationException("No document is loaded.");
        // Render/settle layout first, then capture durable state before any asynchronous IO.
        EditorDocumentSnapshot? document = null;
        try
        {
            document = CaptureDocument();
            return new DocumentSaveArtifacts(document, rendered) { DocumentStateToken = DocumentToken() };
        }
        catch { document?.Dispose(); rendered.Dispose(); throw; }
    }

    private bool BlockDocumentReplacement()
    {
        if (DataContext is MainViewModel { AllowDocumentReplacement: false } vm)
        {
            vm.ShowNotification("This document replacement route is unavailable in this host.", force: true);
            return true;
        }
        return false;
    }
}
