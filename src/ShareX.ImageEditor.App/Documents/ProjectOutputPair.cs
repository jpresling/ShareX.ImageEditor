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
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using ShareX.ImageEditor.Core.Documents;
using ShareX.ImageEditor.Core.Projects;
using SkiaSharp;

namespace ShareX.ImageEditor.App.Documents;

internal enum SaveCheckpoint { StageProject, StagePng, PublishProject, PublishPng }
internal sealed record PairSaveResult(bool Success, bool ProjectPublished, string? Error);

// Host policy only. A pair is not a filesystem transaction; retain committed project state on failure.
internal sealed class ProjectOutputPair
{
    internal string ProjectPath { get; }
    internal string PngPath { get; }
    internal string? ExpectedProjectHash { get; private set; }
    internal string? ExpectedPngHash { get; private set; }
    internal bool PendingExport { get; private set; }
    internal bool PngConflict { get; private set; }
    private readonly Action<SaveCheckpoint>? checkpoint;

    internal ProjectOutputPair(string projectPath, string? projectHash = null, string? pngHash = null,
        bool pngConflict = false, Action<SaveCheckpoint>? checkpoint = null)
    {
        ProjectPath = Path.GetFullPath(projectPath);
        PngPath = Path.ChangeExtension(ProjectPath, ".png");
        ExpectedProjectHash = projectHash; ExpectedPngHash = pngHash;
        PngConflict = pngConflict; this.checkpoint = checkpoint;
    }

    internal static ProjectOutputPair ForSource(string source)
    {
        source = Path.GetFullPath(source);
        string stem = Path.Combine(Path.GetDirectoryName(source)!, Path.GetFileNameWithoutExtension(source) + ".annotated");
        for (int n = 1; n <= 10000; n++)
        {
            string name = stem + (n == 1 ? "" : "-" + n);
            if (!Exists(name + ".sxedit") && !Exists(name + ".png")) return new(name + ".sxedit");
        }
        throw new IOException("No available output pair. Move conflicting files aside and retry.");
    }

    internal static bool Exists(string path) => File.Exists(path) || Directory.Exists(path) ||
        Directory.EnumerateFileSystemEntries(Path.GetDirectoryName(path)!).Any(p =>
            string.Equals(Path.GetFileName(p), Path.GetFileName(path), StringComparison.OrdinalIgnoreCase));

    internal static string Hash(string path)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        return Convert.ToHexString(SHA256.HashData(stream));
    }

    internal void AcceptPngReplacement(string? fingerprint)
    {
        ExpectedPngHash = fingerprint; PngConflict = false;
    }

    private static void Verify(string path, string? expected)
    {
        if (expected == null ? Exists(path) : !File.Exists(path) || Hash(path) != expected)
            throw new IOException($"Output changed or is not owned by this session: {path}");
    }

    internal PairSaveResult Save(EditorDocumentSnapshot snapshot, SKBitmap png, string? sourcePath)
    {
        string projectTemp = ProjectPath + "." + Guid.NewGuid().ToString("N") + ".stage";
        string pngTemp = PngPath + "." + Guid.NewGuid().ToString("N") + ".stage";
        bool published = false;
        try
        {
            if (PngConflict) throw new IOException("The sibling PNG differs from this project. Confirm regeneration before saving.");
            if (sourcePath != null && (string.Equals(Path.GetFullPath(sourcePath), PngPath, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(Path.GetFullPath(sourcePath), ProjectPath, StringComparison.OrdinalIgnoreCase)))
                throw new IOException("The original image is protected.");
            // Original-import metadata remains portable: protect its leaf filename on project reopen too.
            if (snapshot.OriginalImport?.FileName is { } original &&
                string.Equals(Path.GetFileName(original), Path.GetFileName(PngPath), StringComparison.OrdinalIgnoreCase))
                throw new IOException("The output filename matches the protected original image. Rename the project before saving.");
            Verify(ProjectPath, ExpectedProjectHash); Verify(PngPath, ExpectedPngHash);
            checkpoint?.Invoke(SaveCheckpoint.StageProject);
            EditableProjectCodec.Save(projectTemp, snapshot);
            checkpoint?.Invoke(SaveCheckpoint.StagePng);
            using (var data = png.Encode(SKEncodedImageFormat.Png, 100) ?? throw new IOException("PNG encoding failed."))
            using (var stream = new FileStream(pngTemp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            { data.SaveTo(stream); stream.Flush(true); }
            string projectHash = Hash(projectTemp), pngHash = Hash(pngTemp);
            checkpoint?.Invoke(SaveCheckpoint.PublishProject);
            Verify(ProjectPath, ExpectedProjectHash); Verify(PngPath, ExpectedPngHash);
            File.Move(projectTemp, ProjectPath, overwrite: ExpectedProjectHash != null);
            ExpectedProjectHash = projectHash; published = true; PendingExport = true;
            checkpoint?.Invoke(SaveCheckpoint.PublishPng);
            Verify(PngPath, ExpectedPngHash);
            File.Move(pngTemp, PngPath, overwrite: ExpectedPngHash != null);
            ExpectedPngHash = pngHash; PendingExport = false;
            return new(true, true, null);
        }
        catch (Exception e) when (e is IOException or InvalidDataException or UnauthorizedAccessException or InvalidOperationException or ArgumentException)
        { return new(false, published, e.Message); }
        finally
        {
            // Cleanup must not hide a partial-success result or delete committed files.
            foreach (var temp in new[] { projectTemp, pngTemp })
                try { if (File.Exists(temp)) File.Delete(temp); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
    }
}
