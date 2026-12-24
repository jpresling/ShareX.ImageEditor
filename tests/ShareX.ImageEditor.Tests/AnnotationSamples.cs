using System.Reflection;
using System.Text.Json.Serialization;
using ShareX.ImageEditor.Core.Annotations;
using SkiaSharp;
using Xunit;

namespace ShareX.ImageEditor.Tests;

internal static class AnnotationSamples
{
    // Explicit inventory: a new registered subtype must get a deliberate fixture.
    internal static readonly string[] Names = ["Arrow", "Blur", "Crop", "Cursor", "Ellipse", "Emoji",
        "Freehand", "Highlight", "Image", "Line", "Magnify", "Number", "Pixelate", "Rectangle",
        "SmartEraser", "SpeechBalloon", "Spotlight", "Text"];

    internal static Annotation Create(string name)
    {
        Annotation a = name switch
        {
            "Arrow" => new ArrowAnnotation { Style = ArrowStyle.Double, CurvePoint = new(17, 41), CurvePointActivated = true },
            "Blur" => new BlurAnnotation(),
            "Crop" => new CropAnnotation(),
            "Cursor" => new CursorAnnotation { CursorType = CursorType.Hand },
            "Ellipse" => new EllipseAnnotation { BorderStyle = BorderStyle.DashDot },
            "Emoji" => new EmojiAnnotation { UnicodeSequence = "1F469 200D 1F4BB", DisplayName = "Technologist" },
            "Freehand" => new FreehandAnnotation { Points = [new(1.25f, 3), new(7, 9.5f), new(16, 4)], BorderStyle = BorderStyle.Dot, SmoothingTolerance = 3.5f },
            "Highlight" => new HighlightAnnotation(),
            "Image" => new ImageAnnotation(),
            "Line" => new LineAnnotation { BorderStyle = BorderStyle.Dash, CurvePoint = new(19, 43), CurvePointActivated = true },
            "Magnify" => new MagnifyAnnotation(),
            "Number" => new NumberAnnotation { Number = 27, StepType = StepType.LowercaseRoman, FontSize = 31, TextColor = "#FF123456", IsBold = false, TailPoint = new(72, 83), TailPointInitialized = true, TailEnabled = false },
            "Pixelate" => new PixelateAnnotation(),
            "Rectangle" => new RectangleAnnotation { CornerRadius = 13, BorderStyle = BorderStyle.DashDotDot },
            "SmartEraser" => new SmartEraserAnnotation { FillMode = SmartEraserFillMode.StretchVertically, EdgePixels = [0xFF123456, 0x80123456, 0x00000000] },
            "SpeechBalloon" => new SpeechBalloonAnnotation { Text = "Balloon\nΩ", FontFamily = "DejaVu Sans", FontSize = 29, TextColor = "#80442211", IsBold = true, IsItalic = true, HorizontalAlignment = TextHorizontalAlignment.Left, CornerRadius = 17, TailPoint = new(80, 90), TailPointInitialized = true, TailEnabled = false },
            "Spotlight" => new SpotlightAnnotation { DarkenOpacity = 99, BlurAmount = 4.5f, IsEllipse = true, CanvasSize = new(111, 222) },
            "Text" => new TextAnnotation { Text = "Editable\n日本語 Ω", FontFamily = "DejaVu Sans", FontSize = 33.5f, TextColor = "#80443322", IsBold = true, IsItalic = true, HorizontalAlignment = TextHorizontalAlignment.Right },
            _ => throw new ArgumentOutOfRangeException(nameof(name))
        };
        a.Id = Guid.NewGuid();
        a.StartPoint = new(2.25f, 4.5f);
        a.EndPoint = new(41.75f, 52.5f);
        a.ZIndex = -7;
        a.RotationAngle = 27.5f;
        a.StrokeColor = "#80445566";
        a.FillColor = "#70332211";
        a.StrokeWidth = 6.25f;
        a.ShadowEnabled = true;
        a.ShadowColor = "#90224466";
        a.ShadowBlurRadius = 7.25;
        a.ShadowOpacity = 0.6;
        a.ShadowOffsetX = -4.5;
        a.ShadowOffsetY = 8.5;
        a.TailStyle = StepTailStyle.Arrow;
        a.IsSelected = true;
        if (a is BaseEffectAnnotation effect)
        {
            effect.Amount = 3.5f;
            effect.IsFreehand = true;
            effect.IsEllipse = true;
        }
        if (a is ImageAnnotation image)
        {
            image.ImagePath = "missing/external.png";
            image.SetImage(Bitmap());
        }
        return a;
    }

    internal static SKBitmap Bitmap()
    {
        var bitmap = new SKBitmap(3, 2, SKColorType.Bgra8888, SKAlphaType.Unpremul);
        bitmap.SetPixel(0, 0, SKColors.Red);
        bitmap.SetPixel(1, 0, SKColors.Green);
        bitmap.SetPixel(2, 0, SKColors.Blue);
        bitmap.SetPixel(0, 1, new SKColor(255, 0, 0, 128));
        bitmap.SetPixel(1, 1, SKColors.Transparent);
        bitmap.SetPixel(2, 1, SKColors.White);
        return bitmap;
    }

    internal static void EqualPixels(SKBitmap expected, SKBitmap actual)
    {
        Assert.Equal(expected.Width, actual.Width);
        Assert.Equal(expected.Height, actual.Height);
        for (int y = 0; y < expected.Height; y++)
            for (int x = 0; x < expected.Width; x++)
                Assert.Equal(expected.GetPixel(x, y), actual.GetPixel(x, y));
    }

    internal static void EqualEditableProperties(Annotation expected, Annotation actual)
    {
        Assert.Equal(expected.GetType(), actual.GetType());
        // Compare model values, not a second serialization with the same codec.
        // New public editable properties are automatically checked with their fixture value.
        foreach (var property in expected.GetType().GetProperties(BindingFlags.Public | BindingFlags.Instance))
        {
            if (property.SetMethod?.IsPublic != true || property.GetCustomAttribute<JsonIgnoreAttribute>() != null)
                continue;
            object? left = property.GetValue(expected), right = property.GetValue(actual);
            if (left is System.Collections.IEnumerable sequence && left is not string)
                Assert.Equal(sequence.Cast<object>(), ((System.Collections.IEnumerable)right!).Cast<object>());
            else
                Assert.True(Equals(left, right), $"{expected.GetType().Name}.{property.Name}: expected {left}, actual {right}");
        }
        if (expected is ImageAnnotation image)
            EqualPixels(image.ImageBitmap!, Assert.IsAssignableFrom<ImageAnnotation>(actual).ImageBitmap!);
    }
}
