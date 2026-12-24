#region License Information (GPL v3)

/*
    ShareX.ImageEditor - The UI-agnostic Editor library for ShareX
    Copyright (c) 2007-2026 ShareX Team

    This program is free software; you can redistribute it and/or
    modify it under the terms of the GNU General Public License
    as published by the Free Software Foundation; either version 2
    of the License, or (at your option) any later version.

    This program is distributed in the hope that it will be useful,
    but WITHOUT ANY WARRANTY; without even the implied warranty of
    MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE.  See the
    GNU General Public License for more details.

    You should have received a copy of the GNU General Public License
    along with this program; if not, write to the Free Software
    Foundation, Inc., 51 Franklin Street, Fifth Floor, Boston, MA  02110-1301, USA.

    Optionally you can also view the license at <http://www.gnu.org/licenses/>.
*/

#endregion License Information (GPL v3)

using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using Avalonia.Threading;
using ShareX.ImageEditor.Core.Documents;
using ShareX.ImageEditor.Presentation.Rendering;
using SkiaSharp;

namespace ShareX.ImageEditor.Presentation.ViewModels;

public partial class MainViewModel
{
    internal (DocumentComposition Composition, SKBitmap? Background) CaptureDocumentComposition(bool includeBackground = true)
    {
        Dispatcher.UIThread.VerifyAccess();
        // Capture resolved smart-padding geometry rather than making a future reader rerun
        // a potentially changed content-detection algorithm.
        // Read current resolved state only: capture must not raise property-change events
        // or modify the document by rerunning smart-padding detection.
        var shadow = CanvasShadow.Count > 0 ? CanvasShadow[0] : default;
        var smartPadding = SmartPaddingThickness;
        var imageBrush = CanvasBackground as ImageBrush;
        var gradient = CanvasBackground as LinearGradientBrush;
        var settings = new DocumentComposition
        {
            Enabled = AreBackgroundEffectsActive,
            BackgroundMode = SelectedBackgroundMode.ToString(),
            Color = BackgroundColorHex,
            GradientStartColor = BackgroundGradientColor1Hex,
            GradientEndColor = BackgroundGradientColor2Hex,
            GradientStartX = gradient?.StartPoint.Point.X ?? 0,
            GradientStartY = gradient?.StartPoint.Point.Y ?? 0,
            GradientEndX = gradient?.EndPoint.Point.X ?? 1,
            GradientEndY = gradient?.EndPoint.Point.Y ?? 1,
            ImageLayout = imageBrush?.Stretch.ToString() ?? "UniformToFill",
            ImageAlignmentX = imageBrush?.AlignmentX.ToString() ?? "Center",
            ImageAlignmentY = imageBrush?.AlignmentY.ToString() ?? "Center",
            ImageSourceRect = imageBrush == null ? new(0, 0, 1, 1, true) : new(
                imageBrush.SourceRect.Rect.X, imageBrush.SourceRect.Rect.Y,
                imageBrush.SourceRect.Rect.Width, imageBrush.SourceRect.Rect.Height,
                imageBrush.SourceRect.Unit == Avalonia.RelativeUnit.Relative),
            ImageDestinationRect = imageBrush == null ? new(0, 0, 1, 1, true) : new(
                imageBrush.DestinationRect.Rect.X, imageBrush.DestinationRect.Rect.Y,
                imageBrush.DestinationRect.Rect.Width, imageBrush.DestinationRect.Rect.Height,
                imageBrush.DestinationRect.Unit == Avalonia.RelativeUnit.Relative),
            ImageOpacity = imageBrush?.Opacity ?? 1,
            ImageTileMode = imageBrush?.TileMode.ToString() ?? "None",
            Margin = BackgroundMargin, Padding = BackgroundPadding,
            SmartPadding = BackgroundSmartPadding,
            ResolvedCropInsets = !IsSmartPaddingActive ? default : new(_smartPaddingCropInsets.Left, _smartPaddingCropInsets.Top,
                _smartPaddingCropInsets.Right, _smartPaddingCropInsets.Bottom),
            ResolvedCanvasPadding = new(CanvasPadding.Left, CanvasPadding.Top, CanvasPadding.Right, CanvasPadding.Bottom),
            ResolvedSmartPadding = new(smartPadding.Left, smartPadding.Top, smartPadding.Right, smartPadding.Bottom),
            ResolvedSmartPaddingColor = SmartPaddingColor is ISolidColorBrush solid ? solid.Color.ToString() : "#00000000",
            ResolvedCornerRadius = CanvasCornerRadius,
            ResolvedShadow = new(shadow.OffsetX, shadow.OffsetY, shadow.Blur, shadow.Spread, shadow.Color.ToString(), shadow.IsInset),
            OutputAspectRatio = SelectedOutputRatio,
            CornerRadius = BackgroundRoundedCorner,
            ShadowRadius = BackgroundShadowRadius,
            ShadowColor = Options.ShadowColorHex
        };
        // Convert the already loaded background. Do not re-read a path or current wallpaper.
        return (_restoredComposition ?? settings, !includeBackground ? null : _documentBackgroundRaster != null
            ? EditorDocumentSnapshot.CopyBitmap(_documentBackgroundRaster)
            : _backgroundBitmap == null ? null : BitmapConversionHelpers.ToSKBitmap(_backgroundBitmap));
    }

    private DocumentComposition? _restoredComposition;
    private SKBitmap? _documentBackgroundRaster;
    private bool _applyingDocument;

    [ObservableProperty]
    private bool _backgroundEffectsEnabled;

    partial void OnBackgroundEffectsEnabledChanged(bool value)
    {
        if (!_applyingDocument && _restoredComposition is { } c) _restoredComposition = c with { Enabled = value };
        OnPropertyChanged(nameof(AreBackgroundEffectsActive));
        OnPropertyChanged(nameof(EffectiveCanvasBackground));
        if (!_applyingDocument) RefreshSmartPaddingState(ensureCache: value);
    }

    private static Thickness Insets(DocumentInsets i) => new(i.Left, i.Top, i.Right, i.Bottom);

    // Validate and allocate before changing the editor. Every resource here is independently owned.
    internal sealed class DocumentPresentation : IDisposable
    {
        internal SKBitmap? Base, Backup, BackgroundRaster;
        internal Bitmap? Preview, Background;
        internal IBrush Brush = Brushes.Transparent;
        internal CanvasBackgroundMode Mode;
        internal DocumentComposition Composition;
        internal DocumentPresentation(EditorDocumentSnapshot snapshot)
        {
            Composition = snapshot.Composition;
            try
            {
                var c = Composition;
                Mode = Parse<CanvasBackgroundMode>(c.BackgroundMode);
                var stretch = Parse<Stretch>(c.ImageLayout);
                var alignX = Parse<AlignmentX>(c.ImageAlignmentX);
                var alignY = Parse<AlignmentY>(c.ImageAlignmentY);
                var tile = Parse<TileMode>(c.ImageTileMode);
                // Validate even inactive colours; Apply must not fail halfway through document replacement.
                foreach (var color in new[] { c.Color, c.GradientStartColor, c.GradientEndColor,
                    c.ResolvedSmartPaddingColor, c.ResolvedShadow.Color ?? "#00000000", c.ShadowColor }) Color.Parse(color);
                Base = EditorDocumentSnapshot.CopyBitmap(snapshot.BaseRaster);
                Backup = EditorDocumentSnapshot.CopyBitmap(snapshot.BaseRaster); // Working backup, never original import.
                Preview = BitmapConversionHelpers.ToAvaloniBitmap(Base);
                if (snapshot.BackgroundRaster != null)
                {
                    BackgroundRaster = EditorDocumentSnapshot.CopyBitmap(snapshot.BackgroundRaster);
                    Background = BitmapConversionHelpers.ToAvaloniBitmap(BackgroundRaster);
                }
                Brush = Mode switch
                {
                    CanvasBackgroundMode.Color => new SolidColorBrush(Color.Parse(c.Color)),
                    CanvasBackgroundMode.Gradient => new LinearGradientBrush
                    {
                        StartPoint = new RelativePoint(c.GradientStartX, c.GradientStartY, RelativeUnit.Relative),
                        EndPoint = new RelativePoint(c.GradientEndX, c.GradientEndY, RelativeUnit.Relative),
                        GradientStops = new GradientStops { new(Color.Parse(c.GradientStartColor), 0), new(Color.Parse(c.GradientEndColor), 1) }
                    },
                    CanvasBackgroundMode.Image or CanvasBackgroundMode.Wallpaper when Background != null => new ImageBrush(Background)
                    {
                        Stretch = stretch, AlignmentX = alignX, AlignmentY = alignY, TileMode = tile,
                        Opacity = c.ImageOpacity, SourceRect = Rect(c.ImageSourceRect), DestinationRect = Rect(c.ImageDestinationRect)
                    },
                    CanvasBackgroundMode.Image or CanvasBackgroundMode.Wallpaper when c.Enabled => throw new InvalidOperationException("Background asset required."),
                    _ => Brushes.Transparent
                };
            }
            catch { Dispose(); throw; }
        }
        private static T Parse<T>(string value) where T : struct, Enum =>
            Enum.TryParse<T>(value, out var parsed) && Enum.IsDefined(parsed) ? parsed : throw new ArgumentException($"Unsupported {typeof(T).Name}: {value}");
        private static RelativeRect Rect(DocumentRect r) => new(new Rect(r.X, r.Y, r.Width, r.Height), r.Relative ? RelativeUnit.Relative : RelativeUnit.Absolute);
        public void Dispose()
        {
            Base?.Dispose(); Backup?.Dispose(); BackgroundRaster?.Dispose(); Preview?.Dispose(); Background?.Dispose();
            Base = null; Backup = null; BackgroundRaster = null; Preview = null; Background = null;
        }
    }

    internal void ApplyDocumentPresentation(DocumentPresentation p, SKSize canvas)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        _applyingDocument = true;
        _isInitializingBackgroundSettings = true;
        try
        {
            _preEffectImage?.Dispose(); _preEffectImage = null;
            _latestEffectPreviewImage?.Dispose(); _latestEffectPreviewImage = null;
            _rotateCustomAngleOriginalBitmap?.Dispose(); _rotateCustomAngleOriginalBitmap = null;
            _isPreviewingEffect = false;
            IsRotateCustomAngleDialogOpen = false; IsModalOpen = false; ModalContent = null;
            _currentSourceImage?.Dispose(); _originalSourceImage?.Dispose(); _documentBackgroundRaster?.Dispose();
            _currentSourceImage = p.Base; p.Base = null;
            _originalSourceImage = p.Backup; p.Backup = null;
            _documentBackgroundRaster = p.BackgroundRaster; p.BackgroundRaster = null;
            PreviewImage = p.Preview; p.Preview = null;
            var c = p.Composition;
            BackgroundColorHex = c.Color; BackgroundGradientColor1Hex = c.GradientStartColor; BackgroundGradientColor2Hex = c.GradientEndColor;
            BackgroundImagePath = null; // No external lookup, including for wallpaper.
            SelectedBackgroundModeOption = FindBackgroundModeOption(p.Mode);
            BackgroundMargin = c.Margin; BackgroundPadding = c.Padding; BackgroundSmartPadding = c.SmartPadding;
            BackgroundRoundedCorner = c.CornerRadius; BackgroundShadowRadius = c.ShadowRadius; SelectedOutputRatio = c.OutputAspectRatio;
            BackgroundEffectsEnabled = c.Enabled;
            Options.BackgroundType = c.BackgroundMode; Options.BackgroundColorHex = c.Color;
            Options.BackgroundGradientColor1Hex = c.GradientStartColor; Options.BackgroundGradientColor2Hex = c.GradientEndColor;
            Options.BackgroundMargin = c.Margin; Options.BackgroundPadding = c.Padding; Options.BackgroundSmartPadding = c.SmartPadding;
            Options.BackgroundRoundedCorner = c.CornerRadius; Options.BackgroundShadowRadius = c.ShadowRadius;
            Options.ShadowColorHex = c.ShadowColor;
            SetCanvasBackground(p.Brush, p.Background); p.Background = null;
            _restoredComposition = c;
            _smartPaddingCropInsets = Insets(c.ResolvedCropInsets); _smartPaddingCacheValid = true;
            ImageWidth = canvas.Width; ImageHeight = canvas.Height; HasPreviewImage = true;
            ImageDimensions = $"{canvas.Width} x {canvas.Height}";
            ImageFilePath = null; // Host chooses project/export paths separately.
            UpdateCanvasProperties(); NotifySmartPaddingStateChanged();
            OnPropertyChanged(nameof(AreBackgroundEffectsActive)); OnPropertyChanged(nameof(EffectiveCanvasBackground));
            OnPropertyChanged(nameof(IsGradientBackgroundModeSelected)); OnPropertyChanged(nameof(IsColorBackgroundModeSelected)); OnPropertyChanged(nameof(IsImageBackgroundModeSelected));
            SelectedAnnotation = null; HasSelectedAnnotation = false;
            foreach (var property in new[] { nameof(BackgroundColorBrush), nameof(BackgroundColorValue),
                nameof(BackgroundGradientColor1Value), nameof(BackgroundGradientColor2Value), nameof(BackgroundGradientBrush),
                nameof(HasBackgroundImagePath) }) OnPropertyChanged(property);
            Zoom = 1; IsDirty = false;
        }
        finally { _isInitializingBackgroundSettings = false; _applyingDocument = false; }
    }
}
