# Standalone Open and Save workflow

**Keep `.sxedit` projects private.** They may contain the unredacted original,
including metadata, content under blur or outside a crop, and local paths to
inserted images. Open only trusted projects and keep backups. Blur and
pixelation do not guarantee secure redaction. Inspect the flattened PNG
before sharing it.

The standalone app opens ordinary images and `.sxedit` projects from the
command line or the native **Open** dialog (Ctrl+O). **Save** (Ctrl+S) and
**Save As** (Ctrl+Shift+S) each write an editable project and a flattened PNG
together. The project is authoritative and the PNG can be regenerated.

```sh
dotnet build ShareX.ImageEditor.sln -p:Platform=x64 -m:2
dotnet run --project src/ShareX.ImageEditor.App -p:Platform=x64 --no-build --no-restore -- /photos/fruits.jpg
# Later:
dotnet run --project src/ShareX.ImageEditor.App -p:Platform=x64 --no-build --no-restore -- /photos/fruits.annotated.sxedit
```

Use the existing editing tools, then Ctrl+S. Finish text editing and confirm/cancel
crop/effect previews first; incomplete interactions are refused without discarding
work. Invalid/missing command-line inputs produce an error rather than loading the
sample. With no arguments, Debug opens an untitled sample and Release opens
the start screen.

File menu Open, start-screen Open, recent files and file drops use the same loader.
Dropping multiple files opens the first file. New Image and clipboard bitmap
imports create untitled documents. Use the start-screen clipboard action or
Ctrl+V in an empty editor to open a clipboard image. Ctrl+V in a populated editor
still pastes as an annotation. Clipboard file references open as named documents.
URL import is unavailable in standalone mode, so the start screen hides its URL
action and disables its URL commands. This follows the existing host document
replacement policy; embedded hosts that allow that route retain URL import.

The loader reads and prepares the candidate before asking **Save**, **Discard**
or **Cancel** for a dirty document. A cancelled picker, cancelled prompt or
invalid candidate keeps the current document, edits and paths. If Save is
chosen, replacement waits for both files to be saved successfully and for the
document to be clean. A cancelled or failed save stops replacement. Finish or
cancel active text, crop and effect edits before opening another document.
A successful open resets history and selection.

## Output paths and protection

First Save of `fruits.jpg` or `fruits.png` selects `fruits.annotated.sxedit` and
`fruits.annotated.png` in the source directory. If either target exists, both names
advance together through `fruits.annotated-2`, `-3`, etc. Filename checks are
conservative about case. Subsequent Save updates the remembered pair.

Save As selects an `.sxedit` path and derives the sibling `.png` path. Both
names must be available, including case variants. If either is occupied, choose
another name. Save As does not replace unrelated files or the current pair.
A complete save adopts the new pair and updates the title and recent files
with the project path. Earlier outputs stay on disk. Ctrl+S on an untitled
document opens Save As.

The source is never used as a save destination. Its original encoded bytes and
filename are retained independently of the current editable base. On project
reopen, the sibling PNG follows the project's current directory/stem, making the
pair portable. An existing PNG is accepted for automatic updates only when import
provenance exists, its decoded pixels match the project's current rendered export,
and its name is not the protected original filename. Missing PNGs are regenerated.
Ambiguous, unreadable, stale or provenance-free PNGs require explicit regeneration
confirmation; No, Cancel or Escape stops Save and preserves the existing file.
A protected original is never offered for replacement. Use Save As with a new
stem when the current sibling name conflicts with the original.

Files accepted/created by a session are fingerprinted; unexpected external changes
cause a refusal. New outputs publish without overwrite, including races after name
selection. Read-only directories and locked files produce visible errors; the app
never silently chooses another directory. Error notifications are shown even when
ordinary notifications are disabled.

## Revision, failure and close semantics

`StandaloneDocumentSession` owns source/pair policy and serializes operations.
`ProjectOutputPair` stages both files, flushes them, verifies expected destinations,
then publishes the project followed by PNG. Preparing either output can fail
without touching existing outputs. If PNG publication fails after the project
commits, the newer editable project remains on disk, the app reports both paths,
keeps the document dirty and retains the same pair for retry. A partial Save As
keeps the previous active pair. To finish the new pair, choose the same project
path in Save As again. A failed retry never claims that newer edits were saved
when only a prior project revision exists.
Temporary staging files are cleaned up where the filesystem permits.

This is **not** a two-file transaction, crash journal or cross-process lock. A
power interruption can leave an authoritative project newer than its PNG. A
reopened mismatched PNG prompts before regeneration. Keep independent backups.

`EditorView`/`EditorWindow.CaptureSaveArtifacts()` returns disposable
`DocumentSaveArtifacts`: a native-resolution flattened raster and an owned
`EditorDocumentSnapshot`, captured synchronously after settling layout with no
asynchronous live collection access. Only detached resources reach worker IO.
The UI is disabled during capture/write; close and repeated saves wait/refuse
while busy. The saved-state token belongs to the captured revision. If a delayed
UI callback changes document state during IO, completion leaves that newer state
dirty instead of falsely marking it saved.

Standalone opts into `EnableDocumentChangeTracking`; `MarkDocumentSaved(artifacts)`
records a successful capture and `RefreshDocumentDirtyState` checks before close.
Tracking compares explicit durable annotation/composition state, source changes
and image-resource identities at UI interaction/property/layout boundaries. It
also detects unfinished text drafts. It does not add undo entries or hash full
base rasters on every pointer event. Equivalent colour-string normalization during
selection is ignored; selection, zoom and panel visibility alone do not dirty a
document. Direct bitmap pixel writes outside editor mutation APIs are not an
observed editing operation. As in the existing editor, undoing back to saved state
can conservatively leave the dirty flag set.

Close confirmation is enabled in both Debug and Release. Save closes only after
both outputs succeed and no newer edits remain. Discard closes without saving;
Cancel, failed capture, cancelled regeneration and partial/failed saves keep the
window open. Closing the confirmation modal precedes capture so it does not itself
block Save. Normal Escape first dismisses selection/panels before requesting exit.

The bottom toolbar's Play action (`ContinueCommand`, also plain Enter after crop
confirmation) returns `EditorTaskResult.Continue` and directly closes the editor
for an embedding host to consume the result. `UseContinueWorkflow` changes its
tooltip, not this behaviour; `AutoCloseEditorOnTask` does not govern this command.
Standalone sessions set `SupportsTaskCompletion = false`, hiding Play and
guarding direct command execution and the Enter shortcut. The property defaults
to true for compatibility with embedded hosts, including both dialog task modes.
Text editing (including Ctrl+Enter for a newline) and Enter to confirm crop retain
their existing routing. Cancel still uses the safe-close workflow above.

Pin (Ctrl+P), Print (Ctrl+Shift+P), and Upload (Ctrl+U) also require host callbacks.
Standalone opts into `HideUnsupportedHostActions`, hiding these buttons when
callbacks are absent. Callback registration/removal updates visibility; an image
is still required to enable a supported action. Embedded hosts retain their
existing visibility defaults unless they opt into this policy. The Play/Cancel
group compacts to a normal Cancel button when Play is unavailable. Copy, Save,
Save As, and zoom have standalone implementations and are unchanged.

A demonstrated integration defect was fixed at duplicate/paste creation sites:
new logical annotations now receive new IDs, so Ctrl+D and shape paste remain
saveable. Snapshot/history clones retain IDs. No annotation tools, rendering style
or undo semantics were redesigned.
