# Editable document snapshot: Phase 2

**Historical design note.** Phase 2 introduced `Core/Documents/EditorDocumentSnapshot`
as an owned, detached in-memory model using existing `Annotation` subclasses.
Preview 1 uses snapshots in the [standalone workflow](STANDALONE_WORKFLOW.md).
The [V1 codec](PROJECT_FORMAT.md) defines the file format. Legacy `.xann`
behaviour remains separate.

## APIs and consistency

- `EditorCore.CaptureDocument(composition?, backgroundRaster?, originalImport?)`
  clones the current base and live annotations synchronously on the core's creating
  thread. Core users must confine **all** document edits to that thread and resolve
  their presentation interactions first. No live enumerable escapes to a worker.
- `EditorView.CaptureDocument(originalImport?)` is the UI adapter. It checks the
  Avalonia UI thread and unfinished interactions, captures composition through
  `MainViewModel.CaptureDocumentComposition`, and captures the core in the same
  synchronous turn. It reads the loaded background, never its external path.
- `EditorCore.RestoreDocument(snapshot)` prepares independent resources and effect
  caches before replacing the old document. It resets selection, interaction
  flags and undo/redo, derives the next numbered marker from live annotations,
  then emits the existing image/annotation/history notifications. The input
  snapshot remains owned by its caller. This is a **core** restore API; applying
  composition back to the view model is provided by `EditorView.RestoreDocument`
  in Phase 4 (see `EDITOR_DOCUMENT_API.md`).
- `EditorDocumentSnapshot.Clone()` makes another independent resource owner.
  `RevisionId` identifies a capture; clones retain it. It is neither an edit
  counter nor a format version. Separate captures receive separate IDs.

Capture rejects unfinished text/speech-balloon editing, pointer drawing/moving/
resizing, pending crop, effect previews, rotation dialogs and modal editing.
`DocumentCaptureState` defines this policy. Callers must finish or cancel the
interaction and retry; capture never commits or cancels edits implicitly.
Pending Crop/CutOut annotations are rejected by the core boundary as well.

## Captured state

| State | Representation |
| --- | --- |
| Current editable base | Owned `BaseRaster`: the current core source **after** committed destructive operations, before live annotations/composition are rendered |
| Canvas | Independent `CanvasSize`; it need not equal the raster's dimensions |
| Live annotations | Ordered deep clones retaining subtype, IDs, ZIndex, geometry/rotation, styles, fonts/text, curves, numbers, freehand points, effect parameters and smart-eraser edge pixels |
| Inserted images | Owned bitmap copies, including image/emoji/cursor subclasses; external paths are not required to restore these copies |
| Composition | Immutable `DocumentComposition`, `DocumentInsets`, `DocumentRect`, `DocumentShadow` values; settings and resolved crop/padding, corner/shadow geometry, solid/gradient colours, gradient endpoints, background image layout/rects/alignment/opacity/tiling and output ratio |
| Background asset | Optional owned `BackgroundRaster`, including the currently loaded wallpaper; an enabled image/wallpaper background requires it |
| Original import | Optional immutable `ImportedImageAsset`: caller-supplied encoded bytes, filename and media type; bytes are copied on input/output |

The original import is **not** inferred from the current raster, the view model's
working backup, or a path. Hosts that want provenance must supply it at import/
capture. A restored core retains that metadata for subsequent captures; loading
a different image clears it. Explicit composition passed to core capture replaces
stored composition and must supply its own background if required. Capturing
without composition/background arguments uses the restored core's stored values.

A flattened export is a separate derived result and is never stored as the base.
Destructive crop/resize/rotate/flip/effect results are captured as they now exist;
previous layers/operation history cannot be recovered. Smart-padding crop insets
describe composition clipping relative to the current base, not another
destructive crop to apply to its pixels.

Not captured: undo/redo, selection, active tool defaults, unfinished edits,
zoom/pan/DPI, dirty flags, host paths/output pairing, rendered export, effect
caches, OS wallpaper identity, or font binaries. Font names/styles remain model
values; identical text metrics on another machine are not guaranteed. Effects
are regenerated from the base on core restore. Image paths may survive as model
metadata, but consumers must use embedded bitmaps and must not resolve those
paths to reconstruct this snapshot.

## Ownership and lifetime

The snapshot exclusively owns its base/background and annotation native resources.
Dispose it after all readers finish; disposal is idempotent. Bitmap copies preserve
pixel bytes, row stride, colour/alpha types and colour space without PNG conversion.
The boundary replaces image-clone bitmaps with byte-preserving copies because
`SKBitmap.Copy()` can normalize invisible RGB underneath zero alpha.
The snapshot remains byte-preserving. The separate file codec can colour-convert
supported noncanonical photographic rasters on write; standalone image import
uses an sRGB working raster. Original imported bytes remain independent of both.
See `IMAGE_FIDELITY.md` for conversion and gamut/precision limits.

The annotation list is read-only, but existing mutable annotation/bitmap types
remain exposed as **borrowed references**. Consumers must not mutate or dispose
them, or dispose the snapshot concurrently with readers. Clone for a separate
lifetime; restore into a core to resume editing. This contract does not make legacy editor objects
thread-safe. Once capture returns, a worker may read the detached snapshot while
the live editor continues editing.

Capture/clone failures dispose partially allocated resources. Restore prepares
copies first; disposed input or preparation failure leaves the old core intact.
Replacing/loading/disposing a whole core document releases its base/background,
live annotation resources and annotation resources still owned by history stacks.
Restoring never transfers ownership from the caller's snapshot. Existing history
trimming, undo replacement and legacy `.xann` allocation paths are not redesigned;
resources already abandoned by those older paths remain a separate ownership
audit item (see `PERSISTENCE_CHARACTERIZATION.md`).

See [the codec](PROJECT_FORMAT.md) for storage and [the UI adapter](EDITOR_DOCUMENT_API.md) for restoration.
