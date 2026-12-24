# ShareX Editable Editor — Public Preview 1 for Windows x64

Unofficial standalone preview based on ShareX.ImageEditor.

Open a screenshot, draw an arrow and press **Ctrl+S**. The editor saves
an editable `.sxedit` project and a flattened PNG beside the original.
Reopen the project to move that arrow or correct text, even if the source
image has moved.

**Keep `.sxedit` projects private.** They may contain the unredacted original,
including metadata, content under blur or outside a crop, and local paths to
inserted images. Open only trusted projects and keep backups. Blur and
pixelation do not guarantee secure redaction. Inspect the flattened PNG
before sharing it.

## Download, verify and start

The ZIP is **unsigned** and requires the [Microsoft .NET 10 Runtime for Windows x64](https://dotnet.microsoft.com/en-us/download/dotnet/10.0).
Choose **.NET Runtime → Windows → x64** and use the latest serviced 10.0.x
installer if needed. In PowerShell, `dotnet --list-runtimes` on x64 should
show `Microsoft.NETCore.App 10.0.x`. Only developers need the SDK.
Keep Windows protections enabled.

1. From the [unofficial pre-release](https://github.com/jpresling/ShareX.ImageEditor/releases/tag/editable-preview-1), download
   `ShareX-Editable-Editor-0.2.0-win-x64-fdd.zip` and its `.sha256` file to one folder.
   The source archives contain code, not the Windows application.
2. In PowerShell in that folder, run the commands below. Compare the hash
   with the digest on the release page as well. Stop if either differs.

```powershell
$zip = 'ShareX-Editable-Editor-0.2.0-win-x64-fdd.zip'
$expected = ((Get-Content -LiteralPath "$zip.sha256" -Raw) -split '\s+')[0]
$actual = (Get-FileHash -Algorithm SHA256 -LiteralPath $zip).Hash
if ($actual -ne $expected) { throw 'Checksum mismatch' }
$actual
```

3. Use **Extract All** into a new empty folder, away from older builds. Open
   `ShareX.ImageEditor.App.exe` from the extracted folder. This unsigned
   preview may trigger a Windows warning. Keep protections enabled. There
   is no installer, capture tool or file association. Keep all files together.
4. Use **Ctrl+O** to open an image in a writable folder. Finish text edits
   and confirm or cancel previews before **Ctrl+S**. For `photo.jpg`, expect
   `photo.annotated.sxedit` and `photo.annotated.png`. The original stays
   unchanged. A number is added if either name is taken.
5. Reopen the project with **Ctrl+O**. Edit an existing object and press
   **Ctrl+S** to update both files. A missing PNG is regenerated next to the
   project. **Ctrl+Shift+S** chooses a new pair with both names unused.

The project is authoritative. If export fails, a newer project may already
be on disk. Keep it, resolve the error and retry. Never approve replacement
of a PNG you need to keep. See `STANDALONE_WORKFLOW.md` for details.

## Limits and optional components

Only live annotations remain individually editable. Destructive changes and
flattened objects stay in the image. Undo history starts fresh on reopen.
Ordinary image imports are limited to 64 MiB, 16,384 pixels per side and
16,777,216 pixels total. The V1 project also has a 128 MiB aggregate limit.
Editing uses 8-bit sRGB. Wide-gamut colours may clip and text placement can
vary with fonts and display scaling.

A Windows CI build and automated tests cannot establish clean-machine
launch, native dialogs, locking, graphics, toolbar icons or DPI behaviour.
The optional ONNX background-removal integration for hosts needs a compatible
model and may need the Microsoft Visual C++ v14 x64 Redistributable. GPU
acceleration relies on compatible Windows DirectML and drivers. No model
or DirectML binaries are bundled. These prerequisites are separate from
ordinary annotation and saving. Official ONNX Runtime builds may collect
diagnostic data during inference. See the [Microsoft privacy statement](https://go.microsoft.com/fwlink/?LinkID=824704)
and the provider's Privacy.md in the `licenses` folder.

## Feedback

**Maintenance only.** This unofficial preview is available for use and feedback. I may address reproducible data loss, project corruption, serious privacy or security issues, launch failures and regressions in saving or reopening. There is no planned feature schedule or guaranteed response time. For ordinary bugs, include the version, Windows build, display scaling and reproduction steps using a synthetic example. Keep private screenshots, editable projects and sensitive security details out of public issues.

[Report an ordinary bug in this fork](https://github.com/jpresling/ShareX.ImageEditor/issues).
Please direct preview reports here, away from the upstream ShareX tracker.

## Build from source

Based on [ShareX.ImageEditor](https://github.com/ShareX/ShareX.ImageEditor/tree/f34dd43bf8b54f36e6c1f08bcb9badc1b5b5ce14),
copyright © 2007–2026 ShareX Team and contributors. Modified by jpresling
on 24 December 2026 for editable documents, paired saves, colour handling,
the standalone workflow, tests and portable packaging. This unofficial
preview is independent of the ShareX team.
This product includes DNG technology under license by Adobe Systems Incorporated.

[Download the corresponding source](https://github.com/jpresling/ShareX.ImageEditor/archive/refs/tags/editable-preview-1.zip)
or [browse the tagged source](https://github.com/jpresling/ShareX.ImageEditor/tree/editable-preview-1). The `sourceCommit` in `build-info.json`
identifies the precise revision. The GNU GPL v3 text is in `LICENSE` in the
source tree and `LICENSE.txt` in the application folder. See
`THIRD-PARTY-NOTICES.txt` and the packaged `licenses` directory for credits
and dependency terms.

See [dependency sources](https://github.com/jpresling/ShareX.ImageEditor/blob/editable-preview-1/docs/DEPENDENCY_SOURCES.md)
or `DEPENDENCY_SOURCES.md` beside the executable for package revisions.
The complete source is free. Packaging reads Git metadata with `git rev-parse HEAD`.
Use the tagged Git checkout below. A downloaded source archive lacks that metadata.

Use Git, .NET SDK 10.0.405 (pinned by `global.json`), NuGet access and
Python 3.11 or newer on Windows or Linux x64. Use `python3` if needed.
Linux tests need native Skia support and TrueType fonts.

```sh
git clone --branch editable-preview-1 --single-branch https://github.com/jpresling/ShareX.ImageEditor.git
cd ShareX.ImageEditor
git rev-parse HEAD
dotnet --version
dotnet build ShareX.ImageEditor.sln -c Release -p:Platform=x64 -m:2 --nologo
dotnet test ShareX.ImageEditor.sln -c Release --no-build --no-restore -p:Platform=x64 --nologo
python scripts/build-portable.py
```

The script publishes `src/ShareX.ImageEditor.App` using the PortableWinX64
profile into a fresh folder. It checks the external runtime requirement, native binaries, managed
revision, icon font and theme before producing the ZIP and checksum under
`artifacts/portable/`. The build is framework-dependent,
untrimmed and multi-file. `build-info.json` records the SDK, launcher package
and required framework. The installed .NET 10 patch can change independently.
Rebuilds can differ byte for byte.
