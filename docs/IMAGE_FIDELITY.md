# Photographic colour handling and the ICC Save failure

## Cause and trace

The first portable build rejected ordinary profiled photographs during project
staging. This is reproducible on Linux with a valid Adobe RGB compatible JPEG;
it is not a Windows file-permission, PNG encoder or runtime packaging failure.

1. `StandaloneDocumentSession.Load` decoded the JPEG with `SKBitmap.Decode`.
   The current base retained Skia's non-sRGB colour-space transform.
2. `EditorDocumentSnapshot.CopyBitmap` and `EditorView.CaptureSaveArtifacts`
   preserved that state correctly. Capture still runs in one UI turn, before IO.
3. `ProjectOutputPair.Save` staged the project **before** encoding/publishing PNG.
4. `EditableProjectCodec.Write` / `Raster` tried to obtain ICC bytes through
   `SKColorSpace.ToProfile().Buffer/Size`. Except for canonical sRGB/linear-sRGB,
   the old writer required a nonempty buffer and threw
   `Colour space cannot be represented by an embedded ICC profile.`
5. The host correctly reported `Neither output was updated`; its staging cleanup
   left the live editable work and existing outputs intact.

`ToProfile()` fills a **skcms transform description**, not necessarily serialized
ICC data. In the installed SkiaSharp 3.119.4, valid decoded Adobe RGB and Display
P3 spaces have numerical transfer functions and RGB-to-XYZ matrices, but zero
profile buffer/size. The same happens with programmatically constructed Adobe
RGB. The old check mistook unavailable original profile bytes for an unusable
colour transform. Canonical sRGB took an earlier shortcut, masking this defect.

Investigation also found `BitmapConversionHelpers.ToAvaloniBitmap` reading into
an untagged destination: Skia then preserved channel values without converting
their colour meaning. A direct probe of one Adobe RGB pixel read `#789fbc` into
an untagged surface and `#63a0bf` into sRGB. Merely tagging those channels as sRGB
would give an incorrect result.

## Correction and compatibility

`Core/Documents/DocumentColorManagement` defines the shared SDR photographic
policy. Its owned conversion uses an explicit sRGB `SKImageInfo` and
`SKPixmap.ReadPixels`; Skia applies the source transfer function and colour matrix.
It checks finite, nonsingular matrix data and a supported monotonic SDR transfer
function. Unsupported transforms fail explicitly; there is no catch-all raw
channel fallback.

- Standalone ordinary-image import prepares an sRGB working base before editing,
  effect-cache generation or capture. Untagged/sRGB input retains its pixels.
  `ImportedImageAsset` still contains the exact original encoded bytes, filename
  and media type, including the original embedded ICC profile.
- JPEG APP2 ICC validation rejects corrupt, missing/duplicate/inconsistent profile
  chunks and profiles Skia cannot represent as supported photographic RGB. Valid
  multipart profiles are assembled by sequence number. This prevents Skia's
  permissive decoder from silently ignoring unusable JPEG ICC metadata.
- The V1 writer keeps exact bytes for untagged, sRGB and linear-sRGB rasters.
  When another supported SDR RGB transform cannot supply ICC bytes, it converts a
  temporary raster to sRGB before storing tight raw rows. This covers library
  snapshots, background rasters and image/emoji/cursor assets without mutating
  the caller's snapshot or changing annotations, IDs, ordering or ownership.
- Avalonia bitmap conversion now uses an explicit sRGB display destination.
  Readback declares that sRGB space too, so flattened PNG encoding includes
  the correct colour-space information (a standard `sRGB` chunk in the Cloud
  acceptance output). Project and PNG still derive from the
  same captured revision; paired-save ordering/recovery rules are unchanged.

V1 field names/tokens and the existing `icc:` reader remain intact; old supported
ICC projects can still be opened and resaved. Snapshot capture stays independent
of persistence and remains byte-preserving. Legacy `.xann` is unchanged. The
editor's tools, annotation hierarchy and UI layout are unchanged.

## Supported images and limits

Verified: ordinary untagged/sRGB images, sRGB JPEGs with ICC metadata, Adobe RGB
compatible and Display P3 RGB JPEGs, and profiled RGB PNG import. Supported SDR
RGB matrix/TRC spaces that Skia can represent follow the same conversion path.
Other formats continue to depend on the existing Skia decoder; this change does
not add a new image codec.

The editable working/export space is 8-bit sRGB. Wider-gamut colours can clip;
matrix/transfer approximation and 8-bit conversion introduce rounding. The
original file is retained verbatim, but the editable base is not a promise of
lossless wide-gamut, HDR, high-bit-depth or ICC rendering-intent preservation.
Arbitrary LUT/device-link/Lab/CMYK profiles, HDR PQ/HLG tone mapping, embedded
monitor calibration, orientation/EXIF metadata export and full cross-platform
display equivalence are outside this correction. Unsupported JPEG ICC profiles
are rejected rather than ignored. Non-JPEG decoding still relies on Skia's
metadata handling; this is not a comprehensive validator for every image format.
Existing project size, pixel-format and malformed-input limits remain in force.

## Validation

Frozen synthetic RGB JPEG/ICC fixtures and independent LittleCMS sRGB reference
PNGs cover sRGB, Adobe RGB compatible and Display P3. Tests allow up to three
8-bit channel levels against LittleCMS for decoder/transform quantization;
rendered PNG equality and resaved sRGB pixels are checked exactly. Coverage also
includes alpha/ownership, all raster roles, legacy V1 ICC reads, invalid profiles,
multipart JPEG ICC data, HDR/singular transform rejection preserving old files,
and standalone Save/reopen/edit/Save after deleting the source image.
