# Editable project format V1 (Phase 3A)

`EditableProjectCodec.Save(path, snapshot)` and `Load(path)` in
`Core/Projects` write/read the reusable editor library's `EditorDocumentSnapshot`.
These synchronous APIs perform no UI work. A host may run them on a worker using
an already captured snapshot. They do not call the legacy `.xann` service, which
remains unchanged. The standalone workflow uses `.sxedit` and paired PNGs; see
`STANDALONE_WORKFLOW.md`. No file association is registered.

## Container and manifest

The container is a ZIP archive with UTF-8 `document.json` and embedded
`assets/000000.bin`, `assets/000001.bin`, etc. Asset filenames are opaque local
references, not annotation IDs; future writers need not use sequential numbers.
No entry is extracted to the filesystem. ZIP compression handles raw asset data.

The manifest has the following explicit, case-sensitive fields:

| Field | V1 value |
| --- | --- |
| `format` | `"sharex-editable-project"` |
| `version` | integer `1`; every other value is rejected |
| `revisionId` | GUID string identifying the captured state |
| `canvas` | `[width,height]`, positive finite numbers, each at most 16384 |
| `baseRaster` | required raster descriptor, representing current editable base |
| `backgroundRaster` | raster descriptor or null |
| `composition` | required composition record described below |
| `annotations` | ordered array, including an empty array for zero annotations |
| `originalImport` | optional/null object: `asset`, nullable `fileName`, nullable `mediaType` |

Original-import asset bytes are retained verbatim without decoding. The base is
the current raster after committed destructive operations; it is neither the
original import nor a flattened export. A flattened export is not stored here.

Raster descriptors contain `asset`, integer `width`/`height`, `colorType`
(`bgra8888` or `rgba8888`), `alphaType` (`opaque`, `premul`, `unpremul`), and
`colorSpace`. The asset is exactly width × height × 4 bytes of tightly packed
rows, top to bottom, channels in the named byte order. Alpha representation and
invisible RGB are retained exactly. Native stride/padding bytes are not stored.

`colorSpace` is null for an untagged raster, `srgb`, `srgb-linear`, or `icc:`
followed by base64 ICC profile bytes. Existing V1 ICC descriptors remain readable
when supported by Skia. Untagged/sRGB/linear-sRGB rasters retain exact pixel bytes;
exportable ICC data is retained when available. Skia's `ToProfile()` describes a
transform and commonly has no ICC byte buffer, even for a valid photographic
profile. Such supported SDR RGB matrix/transfer-function rasters are now converted
to 8-bit sRGB using colour-managed `SKPixmap.ReadPixels` with an explicit sRGB
destination. The snapshot is never mutated. This applies to base, background and
inserted-image rasters. It can clip colours outside sRGB and introduces 8-bit
rounding; it is not a lossless wide-gamut raster archive. Unsupported/HDR/invalid
transforms and non-BGRA/RGBA pixel formats still fail. There is no PNG encode/decode
cycle in the project codec. Original encoded bytes, including original ICC data,
remain verbatim in optional original-import assets. No schema/version change is
required: converted rasters use the existing `srgb` token. See
[IMAGE_FIDELITY.md](IMAGE_FIDELITY.md) for the photographic import/display policy,
root cause, reference tests and remaining limits.

## Annotation contract

`ProjectContract` explicitly reads/writes each approved field; it never reflects
all public model properties. JSON property ordering has no semantic meaning.
Types are fixed strings: `arrow`, `blur`, `crop`, `cursor`, `ellipse`, `emoji`,
`freehand`, `highlight`, `image`, `line`, `magnify`, `number`, `pixelate`,
`rectangle`, `smartEraser`, `speechBalloon`, `spotlight`, `text`.
Unknown types are required information and cause failure. CutOut is unsupported.

Every annotation contains `type`, `id`, `strokeColor`, `strokeWidth`, `fillColor`,
`shadowEnabled`, `shadowColor`, `shadowBlurRadius`, `shadowOpacity`,
`shadowOffsetX`, `shadowOffsetY`, `startPoint`, `endPoint`, `zIndex`,
`rotationAngle`, `tailStyle`. IDs must be unique. Array order is preserved
independently of ZIndex. Points and sizes are two-number arrays. Enum values are
symbolic member names of the V1 enums (for example `Modern`, `Double`, `DashDot`,
`LowercaseRoman`); these spellings are file-contract tokens and must remain stable
or be explicitly mapped/migrated when upstream changes. Frozen converters map
these literal tokens to model values; numeric enum ordinals never enter the file.
Undefined values fail.

| Enum | V1 tokens |
| --- | --- |
| ArrowStyle | `Classic`, `Modern`, `Double`, `Basic`, `Line` |
| BorderStyle | `Solid`, `Dash`, `Dot`, `DashDot`, `DashDotDot` |
| StepTailStyle | `Triangle`, `Arrow` |
| StepType | `Numeric`, `UppercaseLetter`, `LowercaseLetter`, `UppercaseRoman`, `LowercaseRoman` |
| CursorType | `AppStarting`, `Arrow`, `Cross`, `Default`, `Hand`, `Help`, `HSplit`, `IBeam`, `No`, `NoMove2D`, `NoMoveHoriz`, `NoMoveVert`, `PanEast`, `PanNE`, `PanNorth`, `PanNW`, `PanSE`, `PanSouth`, `PanSW`, `PanWest`, `SizeAll`, `SizeNESW`, `SizeNS`, `SizeNWSE`, `SizeWE`, `UpArrow`, `VSplit`, `WaitCursor` |
| TextHorizontalAlignment | `Left`, `Center`, `Right` |
| SmartEraserFillMode | `SolidColor`, `StretchHorizontally`, `StretchVertically` |

Additional fields (including inherited fields where applicable):

| Type/model family | Fields |
| --- | --- |
| Arrow | `style`, `curvePoint`, `curvePointActivated` |
| Line | `borderStyle`, `curvePoint`, `curvePointActivated` |
| Rectangle, SmartEraser | `borderStyle`, `cornerRadius` |
| Ellipse | `borderStyle` |
| Freehand | `points`, `borderStyle`, `smoothingTolerance` |
| Blur, Highlight, Pixelate, Magnify | `amount`, `isFreehand`, `isEllipse` |
| Spotlight | `darkenOpacity`, `blurAmount`, `isEllipse`, `canvasSize` |
| Image, Emoji, Cursor | `imagePath` metadata and required `bitmap` raster descriptor |
| Emoji | `unicodeSequence`, `displayName` |
| Cursor | `cursorType` |
| SmartEraser | `fillMode`, nullable `edgePixels` (array of unsigned packed ARGB integers) |
| Text | `text`, `textColor`, `fontSize`, `fontFamily`, `isBold`, `isItalic`, `horizontalAlignment` |
| Number | `number`, `stepType`, `fontSize`, `textColor`, `isBold`, `tailPoint`, `tailPointInitialized`, `tailEnabled` |
| SpeechBalloon | `tailPoint`, `tailPointInitialized`, `tailEnabled`, `text`, `fontSize`, `fontFamily`, `textColor`, `isBold`, `isItalic`, `horizontalAlignment`, `cornerRadius` |

Crop has only common fields. Category/ToolType derive from the
subtype constructor. Selection, native resources, caches, calculated step radius
and display text are not runtime properties to serialize. Modern arrow restore
sets style first, then the exact curve point/activation, avoiding setter-order
loss. Effect caches are regenerated only on core restore, not by the file reader.

Crop is preserved for compatibility with the 18 legacy serializable types;
live document capture still rejects pending crop/cut-out interactions. Cloning a
loaded snapshot can preserve Crop. This does not make an unfinished crop a new
non-destructive editor layer or change existing editing behaviour.

## Composition contract

All V1 fields are explicitly mapped: `enabled`, `backgroundMode`, `color`,
`gradientStartColor`, `gradientEndColor`, `gradientStartX`, `gradientStartY`,
`gradientEndX`, `gradientEndY`, `imageLayout`, `imageAlignmentX`, `imageAlignmentY`,
`imageSourceRect`, `imageDestinationRect`, `imageOpacity`, `imageTileMode`,
`margin`, `padding`, `smartPadding`, `resolvedCropInsets`, `resolvedCanvasPadding`,
`resolvedSmartPadding`, `resolvedSmartPaddingColor`, `resolvedCornerRadius`,
`resolvedShadow`, `outputAspectRatio`, `cornerRadius`, `shadowRadius`,
`shadowColor`.

Insets are `[left,top,right,bottom]`; rects are `[x,y,width,height,relative]`;
shadow is `[offsetX,offsetY,blur,spread,color,inset]`. Colours/settings retain
snapshot strings. Enabled Image/Wallpaper composition requires the background
raster. Resolved crop describes composition clipping, not another destructive
crop of the base. Applying composition to UI controls is now provided by the Phase 4
restoration adapter; see `EDITOR_DOCUMENT_API.md`.

## Ownership, limits and replacement

The writer borrows a detached snapshot. Keep it alive and read-only until Save
returns. It never clones/enumerates the live editor. The loader allocates temporary
rasters/models, constructs a detached snapshot through the existing snapshot
factory, then disposes all temporaries on success or failure. The caller owns and
must dispose the returned snapshot; subsequent loads and core restores share no
native resource ownership. History, selection, unfinished interactions, host
paths/output pairing, font binaries and rendered exports are excluded.

Both directions impose: 128 MiB container/aggregate uncompressed payload, 64 MiB
per asset, 8 MiB manifest, 4096 entries, 2048 annotations, maximum raster dimension
16384, and 64 MiB of pixel bytes per raster. JSON nesting is limited to 32 on load;
ICC strings are bounded to 90000 characters. Repeated asset references count
against the read budget too. These bound input and pixel allocations, not exact
process working-set overhead (JSON trees, cloned snapshots and native memory add
to it). Large documents may be rejected in this initial version.

Entry paths are ASCII letters/digits/dot/underscore/hyphen segments separated by
`/`; empty, dot and parent segments, absolute paths, backslashes and drive names
are rejected. Entry names are unique even ignoring case; references match exact
case. Duplicate JSON fields, missing required fields/assets, invalid dimensions,
unknown types/versions, undefined enums and malformed asset lengths fail with
`InvalidDataException`. File access failures retain normal IO exceptions. No
external `imagePath` or original filename is opened. Unknown optional JSON fields
and safe unused entries are ignored within the limits, not preserved on resave.

Save writes a unique sibling temporary file, completes the ZIP, flushes its file
data, and uses same-filesystem overwrite rename. It never deletes a valid
project first. A write/validation failure cleans up its temporary file and keeps
the old destination. This is not a multi-file transaction, concurrent-save lock,
backup/recovery journal or guarantee of durability after power loss.

## Compatibility and limitations

V1 includes all 18 current serializable model types without a second annotation
hierarchy. `.xann` remains a separate, unchanged reader/writer; automatic detection,
migration, cross-format validation and comprehensive recovery are deferred.

No signatures,
encryption or safe-redaction guarantees are provided: embedded bases/originals
can contain unredacted content. Font metrics and upstream rendering changes can
change appearance even when every stored model value survives.
