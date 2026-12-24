# ShareX Editable Editor — Public Preview 1 (Windows x64)

Unofficial standalone preview based on ShareX.ImageEditor.

Open a screenshot, draw an arrow and press **Ctrl+S**. The editor saves
an editable `.sxedit` project and a flattened PNG beside the original.
Reopen the project to move that arrow or correct text, even if the source
image has moved.

Install the latest [Microsoft .NET 10 Runtime for Windows x64](https://dotnet.microsoft.com/en-us/download/dotnet/10.0)
if needed. Choose **.NET Runtime → Windows → x64**. The SDK is only for developers.

[Get the Windows ZIP and checksum](https://github.com/jpresling/ShareX.ImageEditor/releases/tag/editable-preview-1) and
[verify the download](https://github.com/jpresling/ShareX.ImageEditor/blob/editable-preview-1/docs/PORTABLE_WINDOWS.md). Extract everything into a new empty folder and open
`ShareX.ImageEditor.App.exe`. **Ctrl+O** opens an image or project.
**Ctrl+Shift+S** creates a separate pair. This **unsigned** preview uses the
shared .NET 10 runtime and registers no file associations. Keep Windows protections enabled.

**Keep `.sxedit` projects private.** They may contain the unredacted original,
including metadata, content under blur or outside a crop, and local paths to
inserted images. Open only trusted projects and keep backups. Blur and
pixelation do not guarantee secure redaction. Inspect the flattened PNG
before sharing it.

Only live annotations remain individually editable. Destructive changes and
flattened objects stay in the image. Undo history starts fresh on reopen.
Ordinary image imports are limited to 64 MiB, 16,384 pixels per side and
16,777,216 pixels total. The V1 project also has a 128 MiB aggregate limit.
Editing uses 8-bit sRGB. Wide-gamut colours may clip and text placement can
vary with fonts and display scaling.

The project is authoritative if PNG export fails. Save again after fixing
the error. Windows CI covers the build and automated tests. Clean-machine
startup, native dialogs, locking, graphics, fonts and DPI require separate
interactive Windows checks. See the [portable guide](https://github.com/jpresling/ShareX.ImageEditor/blob/editable-preview-1/docs/PORTABLE_WINDOWS.md)
for optional background-removal prerequisites.

## Feedback

**Maintenance only.** This unofficial preview is available for use and feedback. I may address reproducible data loss, project corruption, serious privacy or security issues, launch failures and regressions in saving or reopening. There is no planned feature schedule or guaranteed response time. For ordinary bugs, include the version, Windows build, display scaling and reproduction steps using a synthetic example. Keep private screenshots, editable projects and sensitive security details out of public issues.

[Report an ordinary bug in this fork](https://github.com/jpresling/ShareX.ImageEditor/issues).
Please direct preview reports here, away from the upstream ShareX tracker.

## Credits and source

Based on [ShareX.ImageEditor](https://github.com/ShareX/ShareX.ImageEditor/tree/f34dd43bf8b54f36e6c1f08bcb9badc1b5b5ce14),
copyright © 2007–2026 ShareX Team and contributors. Modified by jpresling
on 24 December 2026 for editable documents, paired saves, colour handling,
the standalone workflow, tests and portable packaging. This unofficial
preview is independent of the ShareX team.
This product includes DNG technology under license by Adobe Systems Incorporated.

[Download the complete source for free](https://github.com/jpresling/ShareX.ImageEditor/archive/refs/tags/editable-preview-1.zip) · [Dependency sources](https://github.com/jpresling/ShareX.ImageEditor/blob/editable-preview-1/docs/DEPENDENCY_SOURCES.md)

[Source for this preview](https://github.com/jpresling/ShareX.ImageEditor/tree/editable-preview-1) · [Build instructions](https://github.com/jpresling/ShareX.ImageEditor/blob/editable-preview-1/docs/PORTABLE_WINDOWS.md#build-from-source)
· [GNU GPL v3](https://github.com/jpresling/ShareX.ImageEditor/blob/editable-preview-1/LICENSE) · [Third-party notices](https://github.com/jpresling/ShareX.ImageEditor/blob/editable-preview-1/THIRD-PARTY-NOTICES.txt)
