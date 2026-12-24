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

using System.Runtime.CompilerServices;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using ShareX.ImageEditor.Core.Annotations;
using ShareX.ImageEditor.Core.Projects;
using ShareX.ImageEditor.Presentation.ViewModels;

namespace ShareX.ImageEditor.Presentation.Views;

public partial class EditorView
{
    private bool _trackDocumentChanges, _dirtyCheckQueued;
    private string? _savedDocumentToken;
    private int _rasterChangeEpoch;
    private readonly ConditionalWeakTable<object, ResourceIdentity> _resourceIdentities = new();
    private sealed class ResourceIdentity { public ResourceIdentity() { } internal readonly string Id = Guid.NewGuid().ToString("N"); }
    private string Identity(object? resource) => resource == null ? "none" : _resourceIdentities.GetOrCreateValue(resource).Id;

    /// <summary>Opt-in UI dirty detection, independent of undo recording. Call after initial load.</summary>
    public void EnableDocumentChangeTracking()
    {
        Dispatcher.UIThread.VerifyAccess();
        _trackDocumentChanges = true;
        MarkDocumentSaved();
    }

    /// <summary>Records the current live state as saved; the host calls only after both outputs commit.</summary>
    public void MarkDocumentSaved(ShareX.ImageEditor.Hosting.DocumentSaveArtifacts? artifacts = null)
    {
        Dispatcher.UIThread.VerifyAccess();
        _savedDocumentToken = artifacts == null ? DocumentToken() : artifacts.DocumentStateToken ?? throw new ArgumentException("Use artifacts captured by this editor.", nameof(artifacts));
        if (DataContext is MainViewModel vm) vm.IsDirty = DocumentToken() != _savedDocumentToken;
    }

    public void RefreshDocumentDirtyState()
    {
        Dispatcher.UIThread.VerifyAccess();
        if (!_trackDocumentChanges || _restoringDocument || _workspaceDisposed) return;
        if (DocumentToken() != _savedDocumentToken && DataContext is MainViewModel vm) vm.IsDirty = true;
    }

    private void QueueDocumentDirtyCheck()
    {
        if (!_trackDocumentChanges || _restoringDocument || _workspaceDisposed || _dirtyCheckQueued) return;
        _dirtyCheckQueued = true;
        Dispatcher.UIThread.Post(() => { _dirtyCheckQueued = false; RefreshDocumentDirtyState(); }, DispatcherPriority.Background);
    }

    private string DocumentToken()
    {
        if (DataContext is not MainViewModel vm) return "empty";
        var annotations = new JsonArray();
        foreach (var a in _editorCore.Annotations)
        {
            if (a is CropAnnotation or CutOutAnnotation) continue;
            var item = ProjectContract.WriteAnnotation(a);
            if (a is ImageAnnotation image) item["assetIdentity"] = Identity(image.ImageBitmap);
            annotations.Add(item);
        }
        var drafts = new JsonArray();
        foreach (var box in this.GetVisualDescendants().OfType<TextBox>())
        {
            string? text = box.Tag switch { TextAnnotation t => t.Text, SpeechBalloonAnnotation b => b.Text, _ => null };
            if (text != null && text != (box.Text ?? "")) drafts.Add(box.Text ?? "");
        }
        var j = new JsonObject
        {
            ["annotations"] = annotations, ["drafts"] = drafts,
            ["composition"] = ProjectContract.WriteComposition(vm.CaptureDocumentComposition(includeBackground: false).Composition),
            ["background"] = vm.DocumentBackgroundGeneration,
            ["base"] = Identity(_editorCore.SourceImage), ["rasterEpoch"] = _rasterChangeEpoch,
            ["width"] = _editorCore.CanvasSize.Width, ["height"] = _editorCore.CanvasSize.Height
        };
        NormalizeColors(j);
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(j.ToJsonString())));
    }

    // Selecting an annotation normalizes some editor colour strings (#rgb -> #aarrggbb).
    // Compare their meaning without changing the model or its persistence representation.
    private static void NormalizeColors(JsonNode node)
    {
        if (node is JsonObject obj)
            foreach (var pair in obj.ToArray())
            {
                if ((pair.Key.Equals("color", StringComparison.OrdinalIgnoreCase) || pair.Key.EndsWith("Color", StringComparison.Ordinal)) &&
                    pair.Value is JsonValue value && value.TryGetValue<string>(out var text) && Color.TryParse(text, out var color))
                    obj[pair.Key] = color.ToString();
                else if (pair.Value != null) NormalizeColors(pair.Value);
            }
        else if (node is JsonArray array)
            foreach (var item in array) if (item != null) NormalizeColors(item);
    }
}
