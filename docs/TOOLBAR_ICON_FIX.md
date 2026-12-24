# Standalone toolbar glyph fix

## Cause established before the fix

The standalone `src/ShareX.ImageEditor.App/App.axaml` loaded FluentTheme
but did not provide the editor's resource dictionary.

`AnnotationToolbar.axaml`, `EditorBuiltInToolbars.axaml`, dropdowns and menu items
request `{DynamicResource ShareX.FontFamily.Icon}`. That key is defined in
`Presentation/Theming/ImageEditorTheme.axaml` as
`avares://ShareX.ImageEditor/Assets#lucide`. Without the resource, the private-use
characters supplied by `EditorIcons` were rendered through ordinary fallback
fonts, producing missing-glyph boxes. Palette/typography resources used by the
existing styles were absent too.

This was verified rather than inferred from the screenshot:

- Loading the actual standalone application XAML and querying its resources could
  not find `ShareX.FontFamily.Icon`; the new resource regression failed here before
  any production change.
- The companion font test passed before the fix: `AssetLoader` found the embedded
  `lucide.ttf`, the existing URI resolved to a typeface named `lucide`, and every
  `EditorIcons` constant mapped to a nonzero glyph.
- `ShareX.ImageEditor.csproj` already includes the font as an `AvaloniaResource`.
  Fontconfig inspection also reports family `lucide`, style Regular. No font file,
  URI, generated codepoint mapping, platform font installation or packaging change
  was needed.
- The embedding host's `Hosting/AvaloniaIntegration.AvaloniaApp.Initialize` already
  merges this dictionary. `EditorView` already includes `ImageEditorStyles.axaml`;
  including selectors does not supply the missing resource dictionary.

## Fix and scope

Merge the existing `ImageEditorTheme.axaml` dictionary in the standalone
application's resources. The production fix is seven added XAML lines. This uses
one maintained definition for fonts and palette values rather than duplicating an
icon-font literal or adding another application-wide copy of the editor styles.
Toolbar layout, commands, annotation behaviour, font bytes, glyph mappings and
persistence are unchanged. The visible palette changes are the existing ShareX
styles resolving their intended values, not newly designed styling.
