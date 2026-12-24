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

using System;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Platform.Storage;
using ShareX.ImageEditor.Presentation.Rendering;
using ShareX.ImageEditor.Presentation.ViewModels;
using SkiaSharp;

namespace ShareX.ImageEditor.App.Documents;

internal sealed partial class StandaloneDocumentSession
{
    private static readonly FilePickerFileType ProjectType = new("Editable ShareX project")
    {
        Patterns = ["*.sxedit"]
    };

    private static readonly FilePickerFileType ImageType = new("Supported images")
    {
        Patterns = Images.Select(ext => "*" + ext).ToArray()
    };

    private async Task<string?> PickOpenPathAsync()
    {
        if (!window.StorageProvider.CanOpen) throw new InvalidOperationException("The native Open dialog is unavailable.");
        var files = await window.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Open image or editable project",
            FileTypeFilter =
            [
                new FilePickerFileType("Images and editable projects") { Patterns = ["*.sxedit", .. ImageType.Patterns!] },
                ImageType, ProjectType
            ]
        });
        if (files.Count == 0) return null;
        using var file = files[0];
        return GetLocalPath(file);
    }

    private async Task<string?> PickSaveAsPathAsync()
    {
        var storage = window.StorageProvider;
        if (!storage.CanSave) throw new InvalidOperationException("The native Save As dialog is unavailable.");
        string? suggestion = pendingSaveAs?.ProjectPath ?? Pair?.ProjectPath ?? SourcePath;
        string? folder = suggestion == null ? null : Path.GetDirectoryName(suggestion);
        string name = suggestion == null ? "Untitled" : Path.GetFileNameWithoutExtension(suggestion);
        if (pendingSaveAs == null)
            name += Pair != null ? "-copy" : SourcePath != null ? ".annotated" : "";
        using var location = folder == null ? null : await storage.TryGetFolderFromPathAsync(folder);
        using var file = await storage.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = "Save editable project and PNG",
            SuggestedStartLocation = location,
            SuggestedFileName = name + ".sxedit",
            DefaultExtension = "sxedit",
            FileTypeChoices = [ProjectType],
            ShowOverwritePrompt = false // Session checks both names and refuses unrelated files.
        });
        return file == null ? null : GetLocalPath(file);
    }

    private static string GetLocalPath(IStorageFile file) =>
        file.TryGetLocalPath() ?? throw new IOException("Select a file in a local filesystem folder.");

    private async Task<LoadedDocument?> LoadClipboardAsync()
    {
        using var bitmap = await ReadClipboardBitmap();
        if (bitmap != null) return LoadUntitled(bitmap);

        var files = window.Clipboard == null ? null : await window.Clipboard.TryGetFilesAsync();
        var file = files?.OfType<IStorageFile>().FirstOrDefault(item =>
            Images.Contains(Path.GetExtension(item.Name), StringComparer.OrdinalIgnoreCase) ||
            Path.GetExtension(item.Name).Equals(".sxedit", StringComparison.OrdinalIgnoreCase));
        if (file != null) return await LoadFileAsync(GetLocalPath(file));
        throw new InvalidDataException("The clipboard does not contain a supported image or file.");
    }

    private async Task<SKBitmap?> ReadClipboardBitmapAsync()
    {
        if (window.Clipboard == null) return null;
        var bitmap = await window.Clipboard.TryGetBitmapAsync();
        // The clipboard may still need this bitmap to serve other applications.
        return bitmap == null ? null : BitmapConversionHelpers.ToSKBitmap(bitmap);
    }

    private Task<ReplacementChoice> ConfirmReplacementAsync() => PromptAsync(new(
        onYes: () => FinishPrompt(ReplacementChoice.Save),
        onNo: () => FinishPrompt(ReplacementChoice.Discard),
        onCancel: () => FinishPrompt(ReplacementChoice.Cancel),
        title: "Save changes before opening?",
        message: "Save the current document before opening another, discard its unsaved changes, or cancel opening.")
    {
        YesLabel = "Save",
        NoLabel = "Discard"
    });

    private async Task<bool> ConfirmRegenerationAsync(string path) => await PromptAsync(new(
        onYes: () => FinishPrompt(ReplacementChoice.Save),
        onNo: () => FinishPrompt(ReplacementChoice.Cancel),
        onCancel: () => FinishPrompt(ReplacementChoice.Cancel),
        title: "Regenerate existing PNG?",
        message: $"This PNG does not match the project:\n{path}\nYes replaces it with a new export. No or Cancel preserves it and stops Save."))
        == ReplacementChoice.Save;

    private Task<ReplacementChoice> PromptAsync(ConfirmationDialogViewModel dialog)
    {
        var pending = new TaskCompletionSource<ReplacementChoice>(TaskCreationOptions.RunContinuationsAsynchronously);
        pendingConfirmation = pending;
        vm.ModalContent = dialog;
        vm.IsModalOpen = true;
        return pending.Task;
    }

    private void FinishPrompt(ReplacementChoice choice)
    {
        var pending = pendingConfirmation;
        pendingConfirmation = null;
        vm.CloseModalCommand.Execute(null);
        pending?.TrySetResult(choice);
    }

    private void OnModalChanged(object? sender, PropertyChangedEventArgs args)
    {
        if (args.PropertyName == nameof(MainViewModel.IsModalOpen) && !vm.IsModalOpen)
        {
            var pending = pendingConfirmation;
            pendingConfirmation = null;
            pending?.TrySetResult(ReplacementChoice.Cancel);
        }
    }
}
