# Editable documents at the UI boundary (Phase 4)

`Hosting.IEditableDocumentEditor` is implemented by `EditorView` and
`EditorWindow`. Both expose:

- `CaptureDocument(ImportedImageAsset? originalImport = null)`: returns an owned
  `EditorDocumentSnapshot` from the quiescent editor, including composition.
- `RestoreDocument(EditorDocumentSnapshot snapshot)`: synchronously replaces a
  loaded editor, borrowing the caller's snapshot and creating independent core,
  view-model and presentation resources. The caller may dispose the input as soon
  as the call returns.

Call these APIs on the Avalonia UI thread after the editor is loaded and its
`MainViewModel` attached. For a window, post a callback from `Loaded` so its child
view is ready too. Restoration into a fresh window and replacement in an existing
window use the same API. No file paths or IO live in this interface.

```csharp
// UI thread, after the editor is loaded:
using var snapshot = editor.CaptureDocument();
await Task.Run(() => EditableProjectCodec.Save(projectPath, snapshot));

// Loading can happen away from the UI thread. Keep the snapshot alive through restore.
using var loaded = await Task.Run(() => EditableProjectCodec.Load(projectPath));
await Dispatcher.UIThread.InvokeAsync(() => editor.RestoreDocument(loaded));
```

`editor` can be either a view or window held as `IEditableDocumentEditor`.
The host must finish/cancel unfinished interactions before capture; capture never
silently commits them. Restore explicitly discards the replaced document's
unfinished interactions. The host owns any unsaved-change prompt and file-path
policy. These APIs do not implement that policy, dialogs, dual-save, or file
associations.

## Restored state and editing

The core restores the current editable base, independent canvas dimensions,
annotation IDs/order/ZIndex/properties and original-import metadata. It rebuilds
effect caches. The view synchronously rebuilds annotation visuals against the
restored models, with ordinary selection handlers and editing tools. Core image,
annotation, render and history callbacks from an earlier document are invalidated
by a document generation; restore's own core notifications do not queue a second
VM-to-core image load.

Restore clears selection, drawing/dragging/crop/pan state, text editors, effect
and rotation previews, modal content, pending image insertion, preview caches,
scroll offset and undo/redo. It updates counters, metadata and annotation flags,
and marks the loaded document clean. Subsequent edits use the existing editor
paths. The working smart-padding backup is a copy of the **current base**; it is
not the imported original. Original-import encoded bytes remain distinct in the
core and in subsequent document captures. A flattened export is still derived
through the existing rendering API.

Composition restores every V1 setting and resolved value: enablement, solid and
gradient colours/endpoints, image/wallpaper raster and placement, source/destination
rects, alignment, stretch, tiling, opacity, margins, padding, crop insets, smart
padding colour, rounded corners, shadows and output-ratio settings. The loaded
background raster is retained independently of its Avalonia display conversion;
no saved image path or OS wallpaper service is consulted during restoration.
Unsupported enum/colour values are rejected during presentation preparation.

`MainViewModel.BackgroundEffectsEnabled` now controls document composition.
`IsSettingsPanelOpen` controls only the panel. Opening/closing the panel through
that property does not alter loaded enablement or appearance. The existing
Background toolbar command explicitly enables composition when opening its
controls; the host's existing `openBackgroundPanel` option also enables it.
Hosts can explicitly set `BackgroundEffectsEnabled = false` without closing the
panel or discarding saved settings.

Resolved geometry is replayed rather than running smart-padding detection again.
It survives annotation edits, panel visibility changes and recapture. When a
composition control or canvas size changes, the editor resumes its existing
layout/detection rules and captures the newly resolved state. There are no new
controls for asymmetric padding or arbitrary image/gradient placement.

## Ownership and failure boundaries

Snapshot resources, core resources and view-model images have separate owners.
Presentation preparation validates settings and allocates independent images
before core replacement. Invalid settings, disposed input and core preparation
failures leave the prior core document intact. Unexpected host event-handler or
platform-rendering exceptions are not a general rollback transaction.

Replacing a document releases old presentation image/effect/eraser display
bitmaps, view-model previews/backgrounds/backups and transient caches. The core
owns its restored annotation/base resources and resets history. Display conversion
can premultiply pixels for Avalonia; the authoritative base/background copies do
not round-trip through those display images. Snapshot readers must still respect
the Phase 2 borrowed-reference and lifetime contract.

## Validation and remaining limitations

The test suite uses one shared Avalonia headless dispatcher to avoid multiple UI threads
competing for global platform resources. Each test disposes its own windows,
view models, snapshots and images; test assertions from earlier phases remain.

Coverage includes UI capture → ZIP save → load → fresh-view restore → model edit
→ recapture for all 17 durable annotation types. It compares rendered exports
before/after those restores, exercises all five background modes and non-default
composition geometry, checks enabled/disabled panel independence, uses real
pointer selection/movement plus toolbar editing, tests fresh undo history,
independent canvas/base sizes, disposal, invalid input and replacement with
queued work and unfinished UI edits, including a real text-creation editor whose
focus-loss callback must not commit into the replacement document. Same-platform rendered comparisons found
no pixel differences.

A Debug-only standalone diagnostic is available:

```sh
dotnet run --project src/ShareX.ImageEditor.App -p:Platform=x64 --no-build --no-restore -- --document-restore-smoke /absolute/output-directory
```

It uses the ordinary standalone window and sample image, adds an arrow, numbered
marker, text, rectangle and blur region, captures/saves/loads/restores through the
public APIs, closes the settings panel, and writes `document.sxedit`, `before.png`
and `after.png` into the explicitly supplied directory. The console prints the
annotation count, enablement, panel visibility and exact pixel comparison. This
is a developer diagnostic, excluded from Release builds. It registers no normal
Open/Save workflow. Xvfb validation rendered the five restored annotations with
gradient background, padding, shadow and rounded corners; exports matched
exactly and Escape exited normally.

Limitations retained deliberately:

- Font availability, text metrics, DPI and upstream rendering changes can affect
  appearance on other platforms; these tests do not establish Windows/ARM64
  equivalence or arbitrary ICC fidelity.
- Crop/CutOut remain transient editor operations. The codec can preserve the
  legacy Crop model, but capture still rejects pending Crop/CutOut state. A legacy
  Crop must be resolved/removed before a quiescent UI capture; comprehensive legacy
  migration remains deferred.
- The existing toolbar style and pointer-manipulation paths do not create undo
  entries. Selection, movement and property edits work after restoration; Phase 4
  does not change those upstream history semantics. Newly recorded core operations
  still undo correctly after the history reset.
- Codec resource limits and compatibility constraints remain as
  described in `PROJECT_FORMAT.md`. Older history/.xann lifetime paths outside
  whole-document replacement have not been redesigned.

The standalone workflow uses paired capture artifacts, opt-in UI dirty tracking and success-gated
close handling. The standalone host coordinates command-line and GUI Open, Save
and Save As through a single session. The session prepares candidate core and
presentation resources before prompting for unsaved changes. Embedded hosts
continue to use their existing commands and callbacks. See
[STANDALONE_WORKFLOW.md](STANDALONE_WORKFLOW.md).
