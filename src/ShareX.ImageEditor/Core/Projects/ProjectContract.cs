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

using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using ShareX.ImageEditor.Core.Annotations;
using ShareX.ImageEditor.Core.Documents;
using SkiaSharp;

namespace ShareX.ImageEditor.Core.Projects;

// V1's deliberate allowlist. Runtime additions never enter the contract automatically.
internal static class ProjectContract
{
    internal static readonly JsonSerializerOptions Options = new()
    {
        Converters =
        {
            new FrozenEnumConverter<ArrowStyle>(("Classic", ArrowStyle.Classic), ("Modern", ArrowStyle.Modern), ("Double", ArrowStyle.Double), ("Basic", ArrowStyle.Basic), ("Line", ArrowStyle.Line)),
            new FrozenEnumConverter<BorderStyle>(("Solid", BorderStyle.Solid), ("Dash", BorderStyle.Dash), ("Dot", BorderStyle.Dot), ("DashDot", BorderStyle.DashDot), ("DashDotDot", BorderStyle.DashDotDot)),
            new FrozenEnumConverter<StepTailStyle>(("Triangle", StepTailStyle.Triangle), ("Arrow", StepTailStyle.Arrow)),
            new FrozenEnumConverter<StepType>(("Numeric", StepType.Numeric), ("UppercaseLetter", StepType.UppercaseLetter), ("LowercaseLetter", StepType.LowercaseLetter), ("UppercaseRoman", StepType.UppercaseRoman), ("LowercaseRoman", StepType.LowercaseRoman)),
            new FrozenEnumConverter<CursorType>(("AppStarting", CursorType.AppStarting), ("Arrow", CursorType.Arrow), ("Cross", CursorType.Cross), ("Default", CursorType.Default), ("Hand", CursorType.Hand), ("Help", CursorType.Help), ("HSplit", CursorType.HSplit), ("IBeam", CursorType.IBeam), ("No", CursorType.No), ("NoMove2D", CursorType.NoMove2D), ("NoMoveHoriz", CursorType.NoMoveHoriz), ("NoMoveVert", CursorType.NoMoveVert), ("PanEast", CursorType.PanEast), ("PanNE", CursorType.PanNE), ("PanNorth", CursorType.PanNorth), ("PanNW", CursorType.PanNW), ("PanSE", CursorType.PanSE), ("PanSouth", CursorType.PanSouth), ("PanSW", CursorType.PanSW), ("PanWest", CursorType.PanWest), ("SizeAll", CursorType.SizeAll), ("SizeNESW", CursorType.SizeNESW), ("SizeNS", CursorType.SizeNS), ("SizeNWSE", CursorType.SizeNWSE), ("SizeWE", CursorType.SizeWE), ("UpArrow", CursorType.UpArrow), ("VSplit", CursorType.VSplit), ("WaitCursor", CursorType.WaitCursor)),
            new FrozenEnumConverter<TextHorizontalAlignment>(("Left", TextHorizontalAlignment.Left), ("Center", TextHorizontalAlignment.Center), ("Right", TextHorizontalAlignment.Right)),
            new FrozenEnumConverter<SmartEraserFillMode>(("SolidColor", SmartEraserFillMode.SolidColor), ("StretchHorizontally", SmartEraserFillMode.StretchHorizontally), ("StretchVertically", SmartEraserFillMode.StretchVertically)),
            new PointConverter(), new SizeConverter()
        }
    };
    internal static void Put<T>(JsonObject j, string name, T value) => j[name] = JsonSerializer.SerializeToNode(value, Options);
    internal static T Get<T>(JsonObject j, string name)
    {
        if (!j.ContainsKey(name)) throw new InvalidDataException($"Missing field: {name}");
        if (j[name] is null && name is not ("edgePixels" or "fileName" or "mediaType" or "colorSpace")) throw new InvalidDataException($"Null field: {name}");
        T value = j[name] is null ? default! : j[name]!.Deserialize<T>(Options)!;
        if (typeof(T).IsEnum && !Enum.IsDefined(typeof(T), value!)) throw new InvalidDataException($"Invalid enum: {name}");
        if (value is double d && !double.IsFinite(d) || value is float f && !float.IsFinite(f))
            throw new InvalidDataException($"Non-finite value: {name}");
        return value;
    }
    internal static JsonObject WriteAnnotation(Annotation a)
    {
        var j = new JsonObject();
        j["type"] = a.GetType() switch
        {
            var t when t == typeof(ArrowAnnotation) => "arrow",
            var t when t == typeof(BlurAnnotation) => "blur",
            var t when t == typeof(CropAnnotation) => "crop",
            var t when t == typeof(CursorAnnotation) => "cursor",
            var t when t == typeof(EllipseAnnotation) => "ellipse",
            var t when t == typeof(EmojiAnnotation) => "emoji",
            var t when t == typeof(FreehandAnnotation) => "freehand",
            var t when t == typeof(HighlightAnnotation) => "highlight",
            var t when t == typeof(ImageAnnotation) => "image",
            var t when t == typeof(LineAnnotation) => "line",
            var t when t == typeof(MagnifyAnnotation) => "magnify",
            var t when t == typeof(NumberAnnotation) => "number",
            var t when t == typeof(PixelateAnnotation) => "pixelate",
            var t when t == typeof(RectangleAnnotation) => "rectangle",
            var t when t == typeof(SmartEraserAnnotation) => "smartEraser",
            var t when t == typeof(SpeechBalloonAnnotation) => "speechBalloon",
            var t when t == typeof(SpotlightAnnotation) => "spotlight",
            var t when t == typeof(TextAnnotation) => "text",
            _ => throw new InvalidDataException("Unsupported annotation subtype.")
        };
        Put(j, "id", a.Id);
        Put(j, "strokeColor", a.StrokeColor);
        Put(j, "strokeWidth", a.StrokeWidth);
        Put(j, "fillColor", a.FillColor);
        Put(j, "shadowEnabled", a.ShadowEnabled);
        Put(j, "shadowColor", a.ShadowColor);
        Put(j, "shadowBlurRadius", a.ShadowBlurRadius);
        Put(j, "shadowOpacity", a.ShadowOpacity);
        Put(j, "shadowOffsetX", a.ShadowOffsetX);
        Put(j, "shadowOffsetY", a.ShadowOffsetY);
        Put(j, "startPoint", a.StartPoint);
        Put(j, "endPoint", a.EndPoint);
        Put(j, "zIndex", a.ZIndex);
        Put(j, "rotationAngle", a.RotationAngle);
        Put(j, "tailStyle", a.TailStyle);
        if (a is ArrowAnnotation arrow)
        {
            Put(j, "style", arrow.Style);
            Put(j, "curvePoint", arrow.CurvePoint);
            Put(j, "curvePointActivated", arrow.CurvePointActivated);
        }
        if (a is LineAnnotation line)
        {
            Put(j, "borderStyle", line.BorderStyle);
            Put(j, "curvePoint", line.CurvePoint);
            Put(j, "curvePointActivated", line.CurvePointActivated);
        }
        if (a is RectangleAnnotation rectangle)
        {
            Put(j, "borderStyle", rectangle.BorderStyle);
            Put(j, "cornerRadius", rectangle.CornerRadius);
        }
        if (a is EllipseAnnotation ellipse)
        {
            Put(j, "borderStyle", ellipse.BorderStyle);
        }
        if (a is FreehandAnnotation freehand)
        {
            Put(j, "points", freehand.Points);
            Put(j, "borderStyle", freehand.BorderStyle);
            Put(j, "smoothingTolerance", freehand.SmoothingTolerance);
        }
        if (a is BaseEffectAnnotation baseEffect)
        {
            Put(j, "amount", baseEffect.Amount);
            Put(j, "isFreehand", baseEffect.IsFreehand);
            Put(j, "isEllipse", baseEffect.IsEllipse);
        }
        if (a is SpotlightAnnotation spotlight)
        {
            Put(j, "darkenOpacity", spotlight.DarkenOpacity);
            Put(j, "blurAmount", spotlight.BlurAmount);
            Put(j, "isEllipse", spotlight.IsEllipse);
            Put(j, "canvasSize", spotlight.CanvasSize);
        }
        if (a is ImageAnnotation image)
        {
            Put(j, "imagePath", image.ImagePath);
        }
        if (a is CursorAnnotation cursor)
        {
            Put(j, "cursorType", cursor.CursorType);
        }
        if (a is EmojiAnnotation emoji)
        {
            Put(j, "unicodeSequence", emoji.UnicodeSequence);
            Put(j, "displayName", emoji.DisplayName);
        }
        if (a is SmartEraserAnnotation smartEraser)
        {
            Put(j, "fillMode", smartEraser.FillMode);
            Put(j, "edgePixels", smartEraser.EdgePixels);
        }
        if (a is TextAnnotation text)
        {
            Put(j, "text", text.Text);
            Put(j, "textColor", text.TextColor);
            Put(j, "fontSize", text.FontSize);
            Put(j, "fontFamily", text.FontFamily);
            Put(j, "isBold", text.IsBold);
            Put(j, "isItalic", text.IsItalic);
            Put(j, "horizontalAlignment", text.HorizontalAlignment);
        }
        if (a is NumberAnnotation number)
        {
            Put(j, "number", number.Number);
            Put(j, "stepType", number.StepType);
            Put(j, "fontSize", number.FontSize);
            Put(j, "textColor", number.TextColor);
            Put(j, "isBold", number.IsBold);
            Put(j, "tailPoint", number.TailPoint);
            Put(j, "tailPointInitialized", number.TailPointInitialized);
            Put(j, "tailEnabled", number.TailEnabled);
        }
        if (a is SpeechBalloonAnnotation speechBalloon)
        {
            Put(j, "tailPoint", speechBalloon.TailPoint);
            Put(j, "tailPointInitialized", speechBalloon.TailPointInitialized);
            Put(j, "tailEnabled", speechBalloon.TailEnabled);
            Put(j, "text", speechBalloon.Text);
            Put(j, "fontSize", speechBalloon.FontSize);
            Put(j, "fontFamily", speechBalloon.FontFamily);
            Put(j, "textColor", speechBalloon.TextColor);
            Put(j, "isBold", speechBalloon.IsBold);
            Put(j, "isItalic", speechBalloon.IsItalic);
            Put(j, "horizontalAlignment", speechBalloon.HorizontalAlignment);
            Put(j, "cornerRadius", speechBalloon.CornerRadius);
        }
        return j;
    }
    internal static Annotation ReadAnnotation(JsonObject j)
    {
        Annotation a = Get<string>(j, "type") switch
        {
            "arrow" => new ArrowAnnotation(),
            "blur" => new BlurAnnotation(),
            "crop" => new CropAnnotation(),
            "cursor" => new CursorAnnotation(),
            "ellipse" => new EllipseAnnotation(),
            "emoji" => new EmojiAnnotation(),
            "freehand" => new FreehandAnnotation(),
            "highlight" => new HighlightAnnotation(),
            "image" => new ImageAnnotation(),
            "line" => new LineAnnotation(),
            "magnify" => new MagnifyAnnotation(),
            "number" => new NumberAnnotation(),
            "pixelate" => new PixelateAnnotation(),
            "rectangle" => new RectangleAnnotation(),
            "smartEraser" => new SmartEraserAnnotation(),
            "speechBalloon" => new SpeechBalloonAnnotation(),
            "spotlight" => new SpotlightAnnotation(),
            "text" => new TextAnnotation(),
            _ => throw new InvalidDataException("Unknown required annotation type.")
        };
        try
        {
            a.Id = Get<Guid>(j, "id");
            a.StrokeColor = Get<string>(j, "strokeColor");
            a.StrokeWidth = Get<float>(j, "strokeWidth");
            a.FillColor = Get<string>(j, "fillColor");
            a.ShadowEnabled = Get<bool>(j, "shadowEnabled");
            a.ShadowColor = Get<string>(j, "shadowColor");
            a.ShadowBlurRadius = Get<double>(j, "shadowBlurRadius");
            a.ShadowOpacity = Get<double>(j, "shadowOpacity");
            a.ShadowOffsetX = Get<double>(j, "shadowOffsetX");
            a.ShadowOffsetY = Get<double>(j, "shadowOffsetY");
            a.StartPoint = Get<SKPoint>(j, "startPoint");
            a.EndPoint = Get<SKPoint>(j, "endPoint");
            a.ZIndex = Get<int>(j, "zIndex");
            a.RotationAngle = Get<float>(j, "rotationAngle");
            a.TailStyle = Get<StepTailStyle>(j, "tailStyle");
            if (a is ArrowAnnotation arrow)
            {
                // Style may reset curve state. Restore exact saved curve fields afterwards.
                arrow.Style = Get<ArrowStyle>(j, "style");
                arrow.CurvePoint = Get<SKPoint>(j, "curvePoint");
                arrow.CurvePointActivated = Get<bool>(j, "curvePointActivated");
            }
            if (a is LineAnnotation line)
            {
                line.BorderStyle = Get<BorderStyle>(j, "borderStyle");
                line.CurvePoint = Get<SKPoint>(j, "curvePoint");
                line.CurvePointActivated = Get<bool>(j, "curvePointActivated");
            }
            if (a is RectangleAnnotation rectangle)
            {
                rectangle.BorderStyle = Get<BorderStyle>(j, "borderStyle");
                rectangle.CornerRadius = Get<int>(j, "cornerRadius");
            }
            if (a is EllipseAnnotation ellipse)
            {
                ellipse.BorderStyle = Get<BorderStyle>(j, "borderStyle");
            }
            if (a is FreehandAnnotation freehand)
            {
                freehand.Points = Get<List<SKPoint>>(j, "points");
                freehand.BorderStyle = Get<BorderStyle>(j, "borderStyle");
                freehand.SmoothingTolerance = Get<float>(j, "smoothingTolerance");
            }
            if (a is BaseEffectAnnotation baseEffect)
            {
                baseEffect.Amount = Get<float>(j, "amount");
                baseEffect.IsFreehand = Get<bool>(j, "isFreehand");
                baseEffect.IsEllipse = Get<bool>(j, "isEllipse");
            }
            if (a is SpotlightAnnotation spotlight)
            {
                spotlight.DarkenOpacity = Get<byte>(j, "darkenOpacity");
                spotlight.BlurAmount = Get<float>(j, "blurAmount");
                spotlight.IsEllipse = Get<bool>(j, "isEllipse");
                spotlight.CanvasSize = Get<SKSize>(j, "canvasSize");
            }
            if (a is ImageAnnotation image)
            {
                image.ImagePath = Get<string>(j, "imagePath");
            }
            if (a is CursorAnnotation cursor)
            {
                cursor.CursorType = Get<CursorType>(j, "cursorType");
            }
            if (a is EmojiAnnotation emoji)
            {
                emoji.UnicodeSequence = Get<string>(j, "unicodeSequence");
                emoji.DisplayName = Get<string>(j, "displayName");
            }
            if (a is SmartEraserAnnotation smartEraser)
            {
                smartEraser.FillMode = Get<SmartEraserFillMode>(j, "fillMode");
                smartEraser.EdgePixels = Get<uint[]?>(j, "edgePixels");
            }
            if (a is TextAnnotation text)
            {
                text.Text = Get<string>(j, "text");
                text.TextColor = Get<string>(j, "textColor");
                text.FontSize = Get<float>(j, "fontSize");
                text.FontFamily = Get<string>(j, "fontFamily");
                text.IsBold = Get<bool>(j, "isBold");
                text.IsItalic = Get<bool>(j, "isItalic");
                text.HorizontalAlignment = Get<TextHorizontalAlignment>(j, "horizontalAlignment");
            }
            if (a is NumberAnnotation number)
            {
                number.Number = Get<int>(j, "number");
                number.StepType = Get<StepType>(j, "stepType");
                number.FontSize = Get<float>(j, "fontSize");
                number.TextColor = Get<string>(j, "textColor");
                number.IsBold = Get<bool>(j, "isBold");
                number.TailPoint = Get<SKPoint>(j, "tailPoint");
                number.TailPointInitialized = Get<bool>(j, "tailPointInitialized");
                number.TailEnabled = Get<bool>(j, "tailEnabled");
            }
            if (a is SpeechBalloonAnnotation speechBalloon)
            {
                speechBalloon.TailPoint = Get<SKPoint>(j, "tailPoint");
                speechBalloon.TailPointInitialized = Get<bool>(j, "tailPointInitialized");
                speechBalloon.TailEnabled = Get<bool>(j, "tailEnabled");
                speechBalloon.Text = Get<string>(j, "text");
                speechBalloon.FontSize = Get<float>(j, "fontSize");
                speechBalloon.FontFamily = Get<string>(j, "fontFamily");
                speechBalloon.TextColor = Get<string>(j, "textColor");
                speechBalloon.IsBold = Get<bool>(j, "isBold");
                speechBalloon.IsItalic = Get<bool>(j, "isItalic");
                speechBalloon.HorizontalAlignment = Get<TextHorizontalAlignment>(j, "horizontalAlignment");
                speechBalloon.CornerRadius = Get<int>(j, "cornerRadius");
            }
            return a;
        }
        catch { (a as IDisposable)?.Dispose(); throw; }
    }
    internal static JsonObject WriteComposition(DocumentComposition c)
    {
        var j = new JsonObject();
        Put(j, "enabled", c.Enabled);
        Put(j, "backgroundMode", c.BackgroundMode);
        Put(j, "color", c.Color);
        Put(j, "gradientStartColor", c.GradientStartColor);
        Put(j, "gradientEndColor", c.GradientEndColor);
        Put(j, "gradientStartX", c.GradientStartX);
        Put(j, "gradientStartY", c.GradientStartY);
        Put(j, "gradientEndX", c.GradientEndX);
        Put(j, "gradientEndY", c.GradientEndY);
        Put(j, "imageLayout", c.ImageLayout);
        Put(j, "imageAlignmentX", c.ImageAlignmentX);
        Put(j, "imageAlignmentY", c.ImageAlignmentY);
        j["imageSourceRect"] = new JsonArray(JsonValue.Create(c.ImageSourceRect.X), JsonValue.Create(c.ImageSourceRect.Y), JsonValue.Create(c.ImageSourceRect.Width), JsonValue.Create(c.ImageSourceRect.Height), JsonValue.Create(c.ImageSourceRect.Relative));
        j["imageDestinationRect"] = new JsonArray(JsonValue.Create(c.ImageDestinationRect.X), JsonValue.Create(c.ImageDestinationRect.Y), JsonValue.Create(c.ImageDestinationRect.Width), JsonValue.Create(c.ImageDestinationRect.Height), JsonValue.Create(c.ImageDestinationRect.Relative));
        Put(j, "imageOpacity", c.ImageOpacity);
        Put(j, "imageTileMode", c.ImageTileMode);
        Put(j, "margin", c.Margin);
        Put(j, "padding", c.Padding);
        Put(j, "smartPadding", c.SmartPadding);
        j["resolvedCropInsets"] = new JsonArray(JsonValue.Create(c.ResolvedCropInsets.Left), JsonValue.Create(c.ResolvedCropInsets.Top), JsonValue.Create(c.ResolvedCropInsets.Right), JsonValue.Create(c.ResolvedCropInsets.Bottom));
        j["resolvedCanvasPadding"] = new JsonArray(JsonValue.Create(c.ResolvedCanvasPadding.Left), JsonValue.Create(c.ResolvedCanvasPadding.Top), JsonValue.Create(c.ResolvedCanvasPadding.Right), JsonValue.Create(c.ResolvedCanvasPadding.Bottom));
        j["resolvedSmartPadding"] = new JsonArray(JsonValue.Create(c.ResolvedSmartPadding.Left), JsonValue.Create(c.ResolvedSmartPadding.Top), JsonValue.Create(c.ResolvedSmartPadding.Right), JsonValue.Create(c.ResolvedSmartPadding.Bottom));
        Put(j, "resolvedSmartPaddingColor", c.ResolvedSmartPaddingColor);
        Put(j, "resolvedCornerRadius", c.ResolvedCornerRadius);
        j["resolvedShadow"] = new JsonArray(JsonValue.Create(c.ResolvedShadow.OffsetX), JsonValue.Create(c.ResolvedShadow.OffsetY), JsonValue.Create(c.ResolvedShadow.Blur), JsonValue.Create(c.ResolvedShadow.Spread), JsonValue.Create(c.ResolvedShadow.Color), JsonValue.Create(c.ResolvedShadow.Inset));
        Put(j, "outputAspectRatio", c.OutputAspectRatio);
        Put(j, "cornerRadius", c.CornerRadius);
        Put(j, "shadowRadius", c.ShadowRadius);
        Put(j, "shadowColor", c.ShadowColor);
        return j;
    }
    internal static DocumentComposition ReadComposition(JsonObject j) => new()
    {
        Enabled = Get<bool>(j, "enabled"),
        BackgroundMode = Get<string>(j, "backgroundMode"),
        Color = Get<string>(j, "color"),
        GradientStartColor = Get<string>(j, "gradientStartColor"),
        GradientEndColor = Get<string>(j, "gradientEndColor"),
        GradientStartX = Get<double>(j, "gradientStartX"),
        GradientStartY = Get<double>(j, "gradientStartY"),
        GradientEndX = Get<double>(j, "gradientEndX"),
        GradientEndY = Get<double>(j, "gradientEndY"),
        ImageLayout = Get<string>(j, "imageLayout"),
        ImageAlignmentX = Get<string>(j, "imageAlignmentX"),
        ImageAlignmentY = Get<string>(j, "imageAlignmentY"),
        ImageSourceRect = new(Element<double>(j, "imageSourceRect", 0, 5), Element<double>(j, "imageSourceRect", 1, 5), Element<double>(j, "imageSourceRect", 2, 5), Element<double>(j, "imageSourceRect", 3, 5), Element<bool>(j, "imageSourceRect", 4, 5)),
        ImageDestinationRect = new(Element<double>(j, "imageDestinationRect", 0, 5), Element<double>(j, "imageDestinationRect", 1, 5), Element<double>(j, "imageDestinationRect", 2, 5), Element<double>(j, "imageDestinationRect", 3, 5), Element<bool>(j, "imageDestinationRect", 4, 5)),
        ImageOpacity = Get<double>(j, "imageOpacity"),
        ImageTileMode = Get<string>(j, "imageTileMode"),
        Margin = Get<double>(j, "margin"),
        Padding = Get<double>(j, "padding"),
        SmartPadding = Get<bool>(j, "smartPadding"),
        ResolvedCropInsets = new(Element<double>(j, "resolvedCropInsets", 0, 4), Element<double>(j, "resolvedCropInsets", 1, 4), Element<double>(j, "resolvedCropInsets", 2, 4), Element<double>(j, "resolvedCropInsets", 3, 4)),
        ResolvedCanvasPadding = new(Element<double>(j, "resolvedCanvasPadding", 0, 4), Element<double>(j, "resolvedCanvasPadding", 1, 4), Element<double>(j, "resolvedCanvasPadding", 2, 4), Element<double>(j, "resolvedCanvasPadding", 3, 4)),
        ResolvedSmartPadding = new(Element<double>(j, "resolvedSmartPadding", 0, 4), Element<double>(j, "resolvedSmartPadding", 1, 4), Element<double>(j, "resolvedSmartPadding", 2, 4), Element<double>(j, "resolvedSmartPadding", 3, 4)),
        ResolvedSmartPaddingColor = Get<string>(j, "resolvedSmartPaddingColor"),
        ResolvedCornerRadius = Get<double>(j, "resolvedCornerRadius"),
        ResolvedShadow = new(Element<double>(j, "resolvedShadow", 0, 6), Element<double>(j, "resolvedShadow", 1, 6), Element<double>(j, "resolvedShadow", 2, 6), Element<double>(j, "resolvedShadow", 3, 6), Element<string?>(j, "resolvedShadow", 4, 6), Element<bool>(j, "resolvedShadow", 5, 6)),
        OutputAspectRatio = Get<string>(j, "outputAspectRatio"),
        CornerRadius = Get<double>(j, "cornerRadius"),
        ShadowRadius = Get<double>(j, "shadowRadius"),
        ShadowColor = Get<string>(j, "shadowColor"),
    };
    private static T Element<T>(JsonObject j, string name, int i, int count)
    {
        if (j[name] is not JsonArray a || a.Count != count) throw new InvalidDataException($"Invalid {name}.");
        if (a[i] == null && typeof(T).IsValueType) throw new InvalidDataException($"Null value: {name}");
        T value = a[i] is null ? default! : a[i]!.Deserialize<T>(Options)!;
        if (value is double d && !double.IsFinite(d)) throw new InvalidDataException($"Non-finite value: {name}");
        return value;
    }
    // Token strings are frozen literals; renaming/reordering upstream enums cannot silently change V1.
    private sealed class FrozenEnumConverter<T>(params (string Token, T Value)[] values) : JsonConverter<T> where T : struct, Enum
    {
        public override T Read(ref Utf8JsonReader reader, Type type, JsonSerializerOptions options)
        {
            if (reader.TokenType == JsonTokenType.String)
                foreach (var entry in values)
                    if (entry.Token == reader.GetString()) return entry.Value;
            throw new InvalidDataException($"Unknown {typeof(T).Name} token.");
        }
        public override void Write(Utf8JsonWriter writer, T value, JsonSerializerOptions options)
        {
            foreach (var entry in values)
                if (EqualityComparer<T>.Default.Equals(value, entry.Value)) { writer.WriteStringValue(entry.Token); return; }
            throw new InvalidDataException($"Unsupported {typeof(T).Name} value.");
        }
    }
    private sealed class PointConverter : JsonConverter<SKPoint>
    {
        public override SKPoint Read(ref Utf8JsonReader r, Type t, JsonSerializerOptions o)
        {
            var values = JsonSerializer.Deserialize<float[]>(ref r) ?? throw new InvalidDataException("Missing coordinates.");
            if (values.Length != 2 || values.Any(v => !float.IsFinite(v))) throw new InvalidDataException("Invalid point.");
            return new(values[0], values[1]);
        }
        public override void Write(Utf8JsonWriter w, SKPoint p, JsonSerializerOptions o) => JsonSerializer.Serialize(w, new[] { p.X, p.Y });
    }
    private sealed class SizeConverter : JsonConverter<SKSize>
    {
        public override SKSize Read(ref Utf8JsonReader r, Type t, JsonSerializerOptions o)
        {
            var values = JsonSerializer.Deserialize<float[]>(ref r) ?? throw new InvalidDataException("Missing coordinates.");
            if (values.Length != 2 || values.Any(v => !float.IsFinite(v))) throw new InvalidDataException("Invalid size.");
            return new(values[0], values[1]);
        }
        public override void Write(Utf8JsonWriter w, SKSize p, JsonSerializerOptions o) => JsonSerializer.Serialize(w, new[] { p.Width, p.Height });
    }
}
