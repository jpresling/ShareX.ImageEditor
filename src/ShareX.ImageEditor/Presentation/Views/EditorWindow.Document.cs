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
using ShareX.ImageEditor.Core.Documents;
using ShareX.ImageEditor.Hosting;

namespace ShareX.ImageEditor.Presentation.Views;

public partial class EditorWindow : IEditableDocumentEditor
{
    /// <summary>Captures the loaded editor. Caller owns the snapshot.</summary>
    public EditorDocumentSnapshot CaptureDocument(ImportedImageAsset? originalImport = null) =>
        DocumentEditor.CaptureDocument(originalImport);

    /// <summary>Restores the loaded editor. Caller retains snapshot ownership. Invoke after Loaded.</summary>
    public void RestoreDocument(EditorDocumentSnapshot snapshot) => DocumentEditor.RestoreDocument(snapshot);

    internal EditorView.PreparedDocument PrepareDocumentRestore(EditorDocumentSnapshot snapshot) =>
        DocumentEditor.PrepareDocumentRestore(snapshot);

    internal void RestorePreparedDocument(EditorView.PreparedDocument prepared) =>
        DocumentEditor.RestorePreparedDocument(prepared);

    internal void EnsureReadyToOpenDocument() => DocumentEditor.EnsureReadyToOpenDocument();

    public DocumentSaveArtifacts CaptureSaveArtifacts() => DocumentEditor.CaptureSaveArtifacts();
    public void EnableDocumentChangeTracking() => DocumentEditor.EnableDocumentChangeTracking();
    public void RefreshDocumentDirtyState() => DocumentEditor.RefreshDocumentDirtyState();
    public void MarkDocumentSaved(DocumentSaveArtifacts? artifacts = null) => DocumentEditor.MarkDocumentSaved(artifacts);

    private EditorView DocumentEditor => IsLoaded && this.FindControl<EditorView>("EditorViewControl") is { IsLoaded: true } view
        ? view : throw new InvalidOperationException("Document APIs require a loaded editor window.");
}
