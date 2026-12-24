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
using System.Security.Cryptography;
using System.Threading.Tasks;
using Avalonia.Threading;
using ShareX.ImageEditor.Core.Documents;
using ShareX.ImageEditor.Core.Editor;
using ShareX.ImageEditor.Core.Projects;
using ShareX.ImageEditor.Presentation.ViewModels;
using ShareX.ImageEditor.Presentation.Views;
using SkiaSharp;

namespace ShareX.ImageEditor.App.Documents;

internal sealed partial class StandaloneDocumentSession : IDisposable
{
    internal enum ReplacementChoice { Cancel, Save, Discard }

    private readonly EditorWindow window;
    private readonly MainViewModel vm;
    private ProjectOutputPair? pendingSaveAs;
    private TaskCompletionSource<ReplacementChoice>? pendingConfirmation;
    private bool disposed;

    internal string? SourcePath { get; private set; }
    internal ProjectOutputPair? Pair { get; private set; }
    internal string? LastError { get; private set; }
    internal bool Busy { get; private set; }

    internal Func<string, Task<bool>> ConfirmRegeneration { get; set; }
    internal Func<Task<ReplacementChoice>> ConfirmReplacement { get; set; }
    internal Func<Task<string?>> PickOpenPath { get; set; }
    internal Func<Task<string?>> PickSaveAsPath { get; set; }
    internal Func<Task<SKBitmap?>> ReadClipboardBitmap { get; set; }
    internal Func<string, ProjectOutputPair> CreatePair { get; set; } = ProjectOutputPair.ForSource;
    internal Func<string, ProjectOutputPair> CreateSaveAsPair { get; set; } = path => new(path);

    internal StandaloneDocumentSession(EditorWindow window)
    {
        this.window = window;
        vm = (MainViewModel)window.DataContext!;
        vm.SupportsTaskCompletion = false;
        vm.HideUnsupportedHostActions = true;
        vm.Options.ShowExitConfirmation = true;
        vm.Options.AutoCloseEditorOnTask = false;
        vm.ShowStartScreen = false; // Startup chooses when to show it after processing arguments.
        vm.AllowDocumentReplacement = false;
        vm.OpenDocument = async path => { await OpenAsync(path); };
        vm.OpenUntitledDocument = async bitmap => { await OpenUntitledAsync(bitmap); };
        vm.OpenClipboardDocument = OpenClipboardAsync;
        vm.HasHostSaveHandler = true;
        vm.HasHostSaveAsHandler = true;
        vm.SaveRequested += SaveAsync;
        vm.SaveAsRequested += SaveAsAsync;
        ConfirmRegeneration = ConfirmRegenerationAsync;
        ConfirmReplacement = ConfirmReplacementAsync;
        PickOpenPath = PickOpenPathAsync;
        PickSaveAsPath = PickSaveAsPathAsync;
        ReadClipboardBitmap = ReadClipboardBitmapAsync;
        vm.PropertyChanged += OnModalChanged;
    }

    internal Task<bool> OpenAsync(string? path) => ReplaceAsync(async () =>
    {
        path ??= await PickOpenPath();
        return path == null ? null : await LoadFileAsync(path);
    });

    internal Task<bool> OpenUntitledAsync(SKBitmap bitmap, bool unsaved = true) =>
        ReplaceAsync(() => Task.FromResult<LoadedDocument?>(LoadUntitled(bitmap, unsaved)));

    private Task<bool> OpenClipboardAsync() => ReplaceAsync(LoadClipboardAsync);

    private async Task<bool> ReplaceAsync(Func<Task<LoadedDocument?>> prepare)
    {
        Dispatcher.UIThread.VerifyAccess();
        if (Busy || disposed) return false;
        SetBusy(true);
        try
        {
            window.EnsureReadyToOpenDocument();
            using var loaded = await prepare();
            if (loaded == null || disposed) return false;
            window.EnsureReadyToOpenDocument();
            using var prepared = window.PrepareDocumentRestore(loaded.Document);

            window.RefreshDocumentDirtyState();
            if (vm.IsDirty)
            {
                var choice = await ConfirmReplacement();
                if (choice == ReplacementChoice.Cancel || disposed) return false;
                if (choice == ReplacementChoice.Save)
                {
                    string? savedPath = await SaveCurrentAsync();
                    if (savedPath == null || vm.IsDirty || disposed) return false;
                    if (PathsMatch(savedPath, loaded.Path))
                    {
                        // The staged candidate predates the successful save to this same path.
                        using var updated = await LoadFileAsync(savedPath);
                        if (disposed) return false;
                        using var updatedPreparation = window.PrepareDocumentRestore(updated.Document);
                        return await ApplyLoadedAsync(updated, updatedPreparation);
                    }
                }
            }

            return await ApplyLoadedAsync(loaded, prepared);
        }
        catch (Exception e) when (IsDocumentError(e))
        {
            Report($"Could not open the document. {e.Message}");
            return false;
        }
        finally { SetBusy(false); }
    }

    private async Task<bool> ApplyLoadedAsync(LoadedDocument loaded, EditorView.PreparedDocument prepared)
    {
        window.IsEnabled = false;
        window.RestorePreparedDocument(prepared);
        SourcePath = loaded.IsProject ? null : loaded.Path;
        Pair = loaded.IsProject ? await ResolveOpenedPairAsync(loaded) : null;
        pendingSaveAs = null;
        if (disposed) return false;

        window.EnableDocumentChangeTracking();
        vm.ImageFilePath = loaded.Path;
        vm.RefreshDocumentTitle();
        window.MarkDocumentSaved();
        vm.IsDirty = loaded.UnsavedUntitled;
        if (loaded.Path != null) vm.AddRecentImageFile(loaded.Path);
        LastError = null;
        return true;
    }

    private async Task<ProjectOutputPair> ResolveOpenedPairAsync(LoadedDocument loaded)
    {
        string path = loaded.Path!;
        string pngPath = Path.ChangeExtension(path, ".png");
        try
        {
            if (!ProjectOutputPair.Exists(pngPath))
                return new(path, loaded.Fingerprint);

            if (!ProtectedPng(loaded.Document, pngPath) &&
                !string.IsNullOrWhiteSpace(loaded.Document.OriginalImport?.FileName))
            {
                // Let the restored view apply bindings and settle its visual tree before comparing.
                using var rendered = await Dispatcher.UIThread.InvokeAsync(window.GetResultBitmap, DispatcherPriority.Background);
                if (rendered != null)
                {
                    var (matches, hash) = await Task.Run(() => MatchPng(pngPath, rendered));
                    if (matches) return new(path, loaded.Fingerprint, hash);
                }
            }
        }
        catch (Exception e) when (IsDocumentError(e))
        {
            // Export inspection cannot invalidate a restored project. Preserve the PNG as a conflict.
        }
        return new(path, loaded.Fingerprint, pngConflict: true);
    }

    private sealed record LoadedDocument(EditorDocumentSnapshot Document, string? Path = null,
        bool IsProject = false, string? Fingerprint = null, bool UnsavedUntitled = false) : IDisposable
    {
        public void Dispose() => Document.Dispose();
    }

    private static readonly string[] Images = [".png", ".jpg", ".jpeg", ".bmp", ".gif", ".webp", ".ico", ".tiff", ".tif"];

    private static Task<LoadedDocument> LoadFileAsync(string path) => Task.Run(() =>
    {
        path = Path.GetFullPath(path);
        bool project = Path.GetExtension(path).Equals(".sxedit", StringComparison.OrdinalIgnoreCase);
        if (!project && !Images.Contains(Path.GetExtension(path), StringComparer.OrdinalIgnoreCase))
            throw new InvalidDataException($"Unsupported input: {path}. Select an image or .sxedit project.");
        return Load(path, project);
    });

    private static LoadedDocument LoadUntitled(SKBitmap bitmap, bool unsaved = true)
    {
        ValidateImageSize(bitmap.Width, bitmap.Height);
        using var core = new EditorCore();
        core.LoadImage(EditorDocumentSnapshot.CopyBitmap(bitmap));
        return new(core.CaptureDocument(), UnsavedUntitled: unsaved);
    }

    private static void ValidateImageSize(int width, int height)
    {
        if (width <= 0 || height <= 0 || width > 16384 || height > 16384 || (long)width * height > 16 * 1024 * 1024)
            throw new InvalidDataException("Image dimensions exceed the project raster limit.");
    }

    private static LoadedDocument Load(string path, bool project)
    {
        if (new FileInfo(path).Length > (project ? 128L : 64L) * 1024 * 1024)
            throw new InvalidDataException("Input exceeds the project resource limit.");
        string before = ProjectOutputPair.Hash(path);
        EditorDocumentSnapshot document;
        if (project) document = EditableProjectCodec.Load(path);
        else
        {
            if (new FileInfo(path).Length > 64 * 1024 * 1024) throw new InvalidDataException("Original image exceeds the project's 64 MiB asset limit.");
            byte[] bytes = File.ReadAllBytes(path);
            DocumentColorManagement.ValidateJpegProfile(bytes);
            using var memory = new SKMemoryStream(bytes);
            using var codec = SKCodec.Create(memory) ?? throw new InvalidDataException("Image could not be decoded.");
            ValidateImageSize(codec.Info.Width, codec.Info.Height);
            using var core = new EditorCore();
            using var decoded = SKBitmap.Decode(bytes) ?? throw new InvalidDataException("Image could not be decoded.");
            core.LoadImage(DocumentColorManagement.CopyForEditing(decoded));
            document = core.CaptureDocument(originalImport: new ImportedImageAsset(bytes, Path.GetFileName(path),
                Path.GetExtension(path).Equals(".png", StringComparison.OrdinalIgnoreCase) ? "image/png" :
                Path.GetExtension(path).Equals(".jpg", StringComparison.OrdinalIgnoreCase) || Path.GetExtension(path).Equals(".jpeg", StringComparison.OrdinalIgnoreCase) ? "image/jpeg" : null));
        }
        try
        {
            if (before != ProjectOutputPair.Hash(path)) throw new IOException("Input changed while loading; retry.");
            return new(document, path, project, before);
        }
        catch { document.Dispose(); throw; }
    }

    private static bool ProtectedPng(EditorDocumentSnapshot document, string pngPath) =>
        document.OriginalImport?.FileName is { } original &&
        string.Equals(Path.GetFileName(original), Path.GetFileName(pngPath), StringComparison.OrdinalIgnoreCase);

    private static (bool, string?) MatchPng(string path, SKBitmap rendered)
    {
        if (!File.Exists(path) || new FileInfo(path).Length > 64 * 1024 * 1024) return (false, null);
        byte[] bytes = File.ReadAllBytes(path);
        string hash = Convert.ToHexString(SHA256.HashData(bytes));
        using var stream = new SKMemoryStream(bytes);
        using var codec = SKCodec.Create(stream);
        if (codec == null || codec.Info.Width != rendered.Width || codec.Info.Height != rendered.Height) return (false, hash);
        using var actual = SKBitmap.Decode(bytes);
        using var encoded = rendered.Encode(SKEncodedImageFormat.Png, 100);
        using var expected = SKBitmap.Decode(encoded);
        if (actual == null || expected == null) return (false, hash);
        for (int y = 0; y < actual.Height; y++)
            for (int x = 0; x < actual.Width; x++)
                if (actual.GetPixel(x, y) != expected.GetPixel(x, y)) return (false, hash);
        return (true, hash);
    }

    internal Task<string?> SaveAsync() => RunSaveAsync(SaveCurrentAsync);

    internal Task<string?> SaveAsAsync() => RunSaveAsync(SaveToNewPairAsync);

    private async Task<string?> RunSaveAsync(Func<Task<string?>> save)
    {
        Dispatcher.UIThread.VerifyAccess();
        if (Busy || disposed || !vm.HasPreviewImage) return null;
        SetBusy(true);
        try { return await save(); }
        finally { SetBusy(false); }
    }

    private async Task<string?> SaveCurrentAsync()
    {
        if (Pair == null && SourcePath == null) return await SaveToNewPairAsync();

        try
        {
            window.RefreshDocumentDirtyState();
            Pair ??= CreatePair(SourcePath!);
            if (Pair.PngConflict)
            {
                using var document = window.CaptureDocument();
                if (ProtectedPng(document, Pair.PngPath))
                    throw new IOException("The sibling PNG is the protected original. Use Save As with a different name.");
                string? fingerprint = File.Exists(Pair.PngPath) ? await Task.Run(() => ProjectOutputPair.Hash(Pair.PngPath)) : null;
                if (!await ConfirmRegeneration(Pair.PngPath) || disposed) return null;
                Pair.AcceptPngReplacement(fingerprint);
            }
            string? savedPath = await WritePairAsync(Pair, saveAs: false);
            if (savedPath == null && Pair.ExpectedProjectHash == null) Pair = null;
            return savedPath;
        }
        catch (Exception e) when (IsDocumentError(e))
        {
            vm.IsDirty = true;
            Report($"Save did not complete. The document remains open. {e.Message} You can choose another destination with Save As.");
            return null;
        }
    }

    private async Task<string?> SaveToNewPairAsync()
    {
        try
        {
            window.EnsureReadyToOpenDocument();
            string? selection = await PickSaveAsPath();
            if (selection == null || disposed) return null;
            string path = Path.GetFullPath(selection);
            if (Path.GetExtension(path).Length == 0) path += ".sxedit";
            if (!Path.GetExtension(path).Equals(".sxedit", StringComparison.OrdinalIgnoreCase))
                throw new IOException("Choose a filename with the .sxedit extension.");

            bool retry = pendingSaveAs is { } pending && PathsMatch(path, pending.ProjectPath);
            var target = retry ? pendingSaveAs! : CreateSaveAsPair(path);
            if (!retry)
            {
                bool projectExists = ProjectOutputPair.Exists(target.ProjectPath);
                bool pngExists = ProjectOutputPair.Exists(target.PngPath);
                if (projectExists || pngExists)
                    throw new IOException($"Choose a new name. The project and PNG must both be available:\n{target.ProjectPath}\n{target.PngPath}");
            }
            return await WritePairAsync(target, saveAs: true);
        }
        catch (Exception e) when (IsDocumentError(e))
        {
            Report($"Save As did not complete. {e.Message}");
            return null;
        }
    }

    private async Task<string?> WritePairAsync(ProjectOutputPair target, bool saveAs)
    {
        window.IsEnabled = false;
        using var artifacts = window.CaptureSaveArtifacts();
        var result = await Task.Run(() => target.Save(artifacts.Document, artifacts.Flattened, SourcePath));
        if (disposed) return null;
        if (!result.Success)
        {
            if (!saveAs || target.PendingExport) vm.IsDirty = true;
            if (saveAs && target.PendingExport) pendingSaveAs = target;
            Report((result.ProjectPublished ? $"Project saved: {target.ProjectPath}\nPNG not updated: {target.PngPath}\n" :
                target.PendingExport ? $"The previous project save remains on disk; this Save did not complete. PNG not updated: {target.PngPath}\n" :
                "Neither output was updated.\n") + result.Error);
            return null;
        }
        Pair = target;
        if (saveAs) pendingSaveAs = null;
        vm.ImageFilePath = target.ProjectPath;
        vm.AddRecentImageFile(target.ProjectPath);
        window.MarkDocumentSaved(artifacts);
        LastError = null;
        Console.WriteLine($"SAVED_PAIR {target.ProjectPath} | {target.PngPath}");
        return target.ProjectPath;
    }

    private static bool PathsMatch(string path, string? other) =>
        string.Equals(path, other, StringComparison.OrdinalIgnoreCase);

    private static bool IsDocumentError(Exception e) =>
        e is IOException or InvalidDataException or UnauthorizedAccessException or ArgumentException or InvalidOperationException
            or FormatException or NotSupportedException or System.Runtime.InteropServices.COMException;

    private void SetBusy(bool value)
    {
        Busy = value;
        vm.IsDocumentOperationBusy = value;
        if (!value && !disposed) window.IsEnabled = true;
    }

    internal void Report(string message)
    {
        LastError = message;
        Console.Error.WriteLine(message);
        vm.ShowNotification(message, duration: TimeSpan.FromSeconds(30), force: true);
    }

    public void Dispose()
    {
        disposed = true;
        pendingConfirmation?.TrySetResult(ReplacementChoice.Cancel);
        vm.PropertyChanged -= OnModalChanged;
        vm.SaveRequested -= SaveAsync;
        vm.SaveAsRequested -= SaveAsAsync;
        vm.OpenDocument = null;
        vm.OpenUntitledDocument = null;
        vm.OpenClipboardDocument = null;
    }
}
