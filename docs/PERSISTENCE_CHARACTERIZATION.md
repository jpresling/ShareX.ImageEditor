# Existing .xann persistence: Phase 1

This suite characterizes the existing GZip/JSON service. It introduces no new
project format, dual-save workflow, or changes to application/annotation behavior.

## Running the tests

Requires .NET 10 and the editor's native Skia dependencies. No display or Avalonia
application startup is required. Run from the repository root:

```sh
dotnet build ShareX.ImageEditor.sln -p:Platform=x64 -m:2
dotnet test ShareX.ImageEditor.sln --no-build --no-restore -p:Platform=x64
```

## Coverage

The xUnit project references the real editor library and exercises public
`XannProjectFileService.SaveAsync` / `LoadAsync`, not a replacement serializer.
Temporary files are isolated per test. Tests explicitly own and dispose their
input/output bitmaps and annotation resources.

An inventory test compares fixtures against `Annotation`'s `JsonDerivedType`
registrations so new serializable types require deliberate coverage. The current
18 are Arrow, Blur, Crop, Cursor, Ellipse, Emoji, Freehand, Highlight, Image, Line,
Magnify, Number, Pixelate, Rectangle, SmartEraser, SpeechBalloon, Spotlight, Text.
CutOut is not registered and is not claimed as supported persisted state.

Fixtures use non-default editable values. Model-value comparisons verify concrete
types, IDs, ordering, ZIndex, geometry, stroke/fill/shadow properties, text/font
properties, curves, steps/tails, freehand points, effect parameters and eraser edge
pixels. Image/emoji/cursor assets are checked pixel-by-pixel and reopened after
their external files are deleted. All curve-capable arrow styles are exercised.

Snapshot tests call `EditorCore.GetAnnotationsSnapshotForPersistence`, mutate live
state and mutable resources, and check the captured copies remain independent.
Effect caches are deliberately excluded from clones. Other tests cover metadata,
source pixels, SHA-256 matching, timestamps, empty collections, invalid GZip/JSON,
null documents, unknown annotation discriminators, malformed points/source data,
and unsupported future versions.

## Observed limitations, deliberately left unchanged

Tests named `Known_limitation_*` assert existing undesirable behavior. They are
explanatory tests, not skipped tests or claims that the desired behavior works.
When a defect is fixed, replace its characterization with the intended invariant.

- **Modern arrow setter order:** `ArrowAnnotation.Style = Modern` resets the curve
  to the endpoint midpoint and disables it. During ordinary deserialization the
  setter runs before base endpoints are populated, replacing the saved midpoint
  with `(0,0)`. Moving `style` after the endpoints in JSON produces a different
  restored point. Modern arrows do not use an active curve, so this establishes
  model-state loss/order dependence, not a demonstrated visible rendering defect.
- **Translucent pixel precision:** the first test run exposed seven exact-pixel
  failures for source and embedded assets. A dedicated test now records the
  PNG/Skia conversion of unpremultiplied `#804080c0` to decoded premultiplied
  `#804080bf`. General resource tests still require exact preservation of opaque,
  transparent and representable semi-transparent pixels; no blanket tolerance
  masks the discovered loss. Pixel format/alpha representation is not preserved.
- **Empty save deletes the project:** `SaveAsync` returns null and deletes any
  existing sidecar for zero annotations. A manually emptied valid document loads.
  This conflicts with the editable format’s support for empty documents.
- **Missing assets can silently disappear:** if both the embedded entry and
  external image file are missing, load succeeds with a null image bitmap.
- **Nonpositive versions are accepted:** only versions greater than CurrentVersion
  are rejected; there is no migration/validation policy for zero or negative values.
- **Missing output hash verification:** a missing expected image produces
  `ImageHashMatches == true`; this conflates "unchecked" with "matching".
- **Calculated step radius:** NumberAnnotation.Radius is written to JSON, but its
  setter ignores the stored value. Geometry depends on font metrics and the model's
  calculation, so radius is not an independent durable field.

## Ownership and contract audit

The save-clone lifetime test supplies a tracked bitmap-owning clone and confirms
the service leaves it undisposed after saving. The test cleans it up explicitly.
This demonstrates missing deterministic cleanup, not a quantified permanent leak.

Additional code-inspection concerns (not stress-tested):

- `XannProjectLoadResult` owns a source bitmap and potentially image annotations
  but exposes no aggregate IDisposable contract. Callers must dispose each resource.
- Decode failures after source allocation lack comprehensive cleanup of partially
  restored assets. History mementos and core disposal also need an ownership audit
  before sharing snapshots between history, persistence and the live document.
- Save clones annotations on the worker thread and does not capture the source
  bitmap at the API boundary. Snapshot isolation tests do not establish safety for
  concurrent edits or disposal while SaveAsync is running.
- The writer uses a fixed `.tmp` path and delete-then-move replacement. Concurrent
  saves/crash recovery are not guaranteed by the tested successful save path.
- Public property serialization exposes runtime names, defaults and setters as
  file-contract details. ImagePath's filesystem fallback is not a portability
  guarantee. IsSelected, ImageBitmap and EffectBitmap are correctly excluded;
  bitmap assets must be handled explicitly and caches regenerated.
