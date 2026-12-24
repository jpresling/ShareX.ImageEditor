# Annotation defaults and preset colours

The shared `ColorPickerPanel` is used by standalone and embedded editors. Hex
values here are RGB unless stated otherwise; saved eight-digit colours use ARGB.

## Defaults (unchanged)

`ImageEditorOptions.PrimaryColor` is opaque `#F23C3C` (RGBA 242,60,60,255),
used for normal shape borders, text borders, speech-balloon fill and step fill.
`SecondaryColor` is opaque `#FAFAFA` (250,250,250,255), used for text,
speech-balloon text and step text. This is an explicit off-white default.
Normal shape fill and balloon/step borders are transparent white (255,255,255,0).
Highlight fill is opaque yellow `#FFFF00` (255,255,0,255).
Default annotation shadow is `#80000000` in ARGB (0,0,0,128), with shadow opacity
multiplier 1; shadows are disabled by default.

These are configured tool defaults, applied when selecting a tool. Bare model
constructors differ: `TextAnnotation` and `SpeechBalloonAnnotation` default to
opaque black text, and `NumberAnnotation` defaults to opaque white. These model
and document compatibility defaults are unchanged.

## Previous shared palette

The ColorView Fluent theme supplies `FluentColorPalette` (6 columns, 8 rows).
The editor replaced indices 35, 41 and 47 with `#EBEBEB`, `#141414` and transparent
white respectively. The resulting presets were:

```text
FF4343 E74856 0078D7 0099BC 7A7574 767676
D13438 E81123 0063B1 2D7D9A 5D5A50 4C4A48
EF6950 EA005E 8E8CD8 00B7C3 68768A 69797E
DA3B01 C30052 6B69D6 038387 515C6B 4A5459
CA5010 E3008C 8764B8 00B294 567C73 647C64
F7630C BF0077 744DA9 018574 486860 EBEBEB
FF8C00 C239B3 B146C2 00CC6A 498205 141414
FFB900 9A0089 881798 10893E 107C10 Transparent
```

Every RGB preset has alpha 255. Transparent has RGBA (255,255,255,0).
Thus the light preset (235,235,235,255) was darker than the text default
(250,250,250,255). This was a numeric RGB mismatch, not opacity or ICC conversion:
the picker binds Avalonia Color channels directly to the tool colour values.
Antialiasing and background compositing can still affect rendered edge pixels.
The separate `MainViewModel.ColorPalette` already contains white/black but has no
picker binding and does not supply these presets.

## Initial white/black correction

Indices 35 and 41 were changed to provide opaque pure white `#FFFFFF` and pure black
`#000000`. One final swatch adds `ImageEditorOptions.SecondaryColor` (`#FAFAFA`),
deliberately retaining the configured text default alongside pure white. The
old near-white and near-black replacements are removed. No other presets change;
that palette had 49 unique colours and reopening it did not add more swatches.
Custom RGB/HSV, alpha and screen picking remain available. No saved colour is
normalised or migrated, and default annotation colours remain unchanged.

`ColorPickerPaletteTests` exercises loaded palette contents, default text across
all three tools, reload stability, and exact custom-alpha/two-way colour binding.
Existing document round-trip and rendering tests cover saved colour compatibility.

## Exact defaults and labels

The current shared palette has 51 unique colours, in the same six-column grid.
The first Fluent red `#FF4343` is replaced by `PrimaryColor` (`#F23C3C`) to avoid
adding another near-identical red. Opaque yellow `#FFFF00` and default shadow
black `#80000000` (ARGB) are added alongside the existing off-white. All configured
annotation border, fill, text and shadow defaults listed above are now present
exactly. Image, emoji, cursor, crop/cut-out and raster-effect tools introduce no
additional configured annotation colours. Background composition gradients,
background fills and UI accent colours are separate settings, not annotation-tool
defaults; their settings and custom selection remain unchanged.

The stock Avalonia 12.1 ColorView swatch template uses
`ColorToDisplayNameConverter` for both tooltip and accessibility name. Its
`ColorHelper.ToDisplayName` rounds HSV, ignores alpha and chooses an approximate
known colour. Runtime examples: `#F23C3C` becomes “Firebrick”, `#FF4343` becomes
“Light Coral”, `#E74856` becomes “Light Pink”, and both white and off-white become
“White”. These are approximate guesses, not palette metadata. The helper returns
complete “Black”; the cloud UI displayed “Blac”, identifying a tooltip display
truncation rather than an incorrect stored colour/name. Live diagnostics showed a
fractional desired text width rounded down on arrangement; wrapping then moved
the suffix to another line while the popup retained one-line height. Explicit
non-wrapping text and unrounded layout keep the complete label on one line.

The shared picker now overrides only the swatch item content template, preserving
the stock checkerboard, colour brush, selection binding, container theme and grid.
An explicit non-wrapping tooltip TextBlock with layout rounding disabled and a
matching accessibility label use exact
RGB hex values; non-opaque colours also state alpha out of 255. The key labels are
“Annotation red (#F23C3C)”, “White (#FFFFFF)”, “Black (#000000)”, “Off-white
(#FAFAFA)”, “Yellow (#FFFF00)” and “Shadow black (#000000, alpha 128/255)”. Other
swatches have exact RGB labels rather than ambiguous nearest-name guesses.

`MainViewModel` previously initialized its private selected-colour field to
`#EF4444`, then immediately replaced it from host options in the constructor and
loaded the selected tool's options. That fallback now references `PrimaryColor`;
configured tool defaults and custom host options still take precedence. The
separate, unused public `ColorPalette` array retains its legacy values for API
compatibility and does not drive this picker.

Regression coverage checks all configured annotation defaults, uniqueness and
reload stability, complete labels on realized swatch tooltips/accessibility names,
initial tool/host-option precedence, and exact custom RGB/alpha selection. Saved
models, colour values, codec and screen picking are unchanged.
