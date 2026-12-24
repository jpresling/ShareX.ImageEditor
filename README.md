# ShareX Editable Editor — Public Preview 1

Unofficial standalone editor for Windows x64. This preview annotates existing
images. It does not install ShareX, capture screenshots or upload your work.

Open a screenshot, draw an arrow and press **Ctrl+S**. The editor saves
an editable `.sxedit` project and a flattened PNG beside the original.
Reopen the project to move that arrow or correct text, even if the source
image has moved.

**Keep `.sxedit` projects private.** They may contain the unredacted original,
including metadata, content under blur or outside a crop, and local paths to
inserted images. Open only trusted projects and keep backups. Blur and
pixelation do not guarantee secure redaction. Inspect the flattened PNG
before sharing it.

## Start on Windows

1. Install the latest [Microsoft .NET 10 Runtime for Windows x64](https://dotnet.microsoft.com/en-us/download/dotnet/10.0)
   if missing. On Microsoft's page choose **.NET Runtime → Windows → x64**.
   The editor uses the shared runtime. Only developers need the SDK.
2. [Download the pre-release](https://github.com/jpresling/ShareX.ImageEditor/releases/tag/editable-preview-1). Choose
   `ShareX-Editable-Editor-0.2.0-win-x64-fdd.zip` and the matching `.sha256` file.
3. [Check the checksum](docs/PORTABLE_WINDOWS.md) and extract everything into
   a new empty folder. Keep older builds separate. Run `ShareX.ImageEditor.App.exe`.
   This preview is **unsigned**. Keep Windows protections enabled.
4. Press **Ctrl+O** to open an image. Add annotations and finish any active
   text, crop or effect. **Ctrl+S** creates a pair such as
   `photo.annotated.sxedit` and `photo.annotated.png`. Existing names are
   skipped. A later save updates the same pair.
5. Reopen the `.sxedit` file to continue editing. **Ctrl+Shift+S** saves a new
   pair with an unused name. The PNG alone cannot restore editable objects.

The project is authoritative. A failed PNG export can leave it newer than
the PNG. Read the error, keep the project and retry after fixing the cause.
See [Open and Save](docs/STANDALONE_WORKFLOW.md) for conflicts and retries.

## Preview limits

Only live annotations remain individually editable. Destructive changes and
flattened objects stay in the image. Undo history starts fresh on reopen.
Ordinary image imports are limited to 64 MiB, 16,384 pixels per side and
16,777,216 pixels total. The V1 project also has a 128 MiB aggregate limit.
Editing uses 8-bit sRGB. Wide-gamut colours may clip and text placement can
vary with fonts and display scaling.

Windows desktop startup, native pickers, locks, DPI and font rendering need
separate testing from the automated suite. See [portable instructions](docs/PORTABLE_WINDOWS.md)
for optional background-removal prerequisites. No installer or file
associations are provided.

## Feedback

**Maintenance only.** This unofficial preview is available for use and feedback. I may address reproducible data loss, project corruption, serious privacy or security issues, launch failures and regressions in saving or reopening. There is no planned feature schedule or guaranteed response time. For ordinary bugs, include the version, Windows build, display scaling and reproduction steps using a synthetic example. Keep private screenshots, editable projects and sensitive security details out of public issues.

[Report an ordinary bug in this fork](https://github.com/jpresling/ShareX.ImageEditor/issues).
Please direct preview reports here, away from the upstream ShareX tracker.

## Source and library

Based on [ShareX.ImageEditor](https://github.com/ShareX/ShareX.ImageEditor/tree/f34dd43bf8b54f36e6c1f08bcb9badc1b5b5ce14),
copyright © 2007–2026 ShareX Team and contributors. Modified by jpresling
on 24 December 2026 for editable documents, paired saves, colour handling,
the standalone workflow, tests and portable packaging. This unofficial
preview is independent of the ShareX team.
This product includes DNG technology under license by Adobe Systems Incorporated.

[Matching source](https://github.com/jpresling/ShareX.ImageEditor/tree/editable-preview-1) · [Build and test](docs/PORTABLE_WINDOWS.md#build-from-source)
· [GNU GPL v3](LICENSE) · [Third-party notices](THIRD-PARTY-NOTICES.txt)

[Exact dependency sources](docs/DEPENDENCY_SOURCES.md)

With the .NET 10.0.405 SDK, NuGet access and a graphical desktop, run the standalone
host from the repository root.

```sh
dotnet run --project src/ShareX.ImageEditor.App -c Release -p:Platform=x64
```

The reusable library lives in `src/ShareX.ImageEditor`. Start with
`Hosting/AvaloniaIntegration.cs` for `ShowEditor` and `ShowEditorDialog`.
Hosts can supply `ImageEditorOptions` and `EditorEvents` callbacks for tasks
such as copy, save, upload and pin. The standalone app controls its own
file handling and hides unsupported host actions. The editing engine lives
in `Core`, with Avalonia views and tools in `Presentation`.

See the [source map](STRUCTURE.md), [host APIs](docs/EDITOR_DOCUMENT_API.md),
[V1 format](docs/PROJECT_FORMAT.md) and [image fidelity notes](docs/IMAGE_FIDELITY.md).
