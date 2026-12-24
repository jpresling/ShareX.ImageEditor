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
using Avalonia.Data.Converters;
using Avalonia.Media;
using ShareX.ImageEditor.Hosting;
using System.Globalization;

namespace ShareX.ImageEditor.Presentation.Converters;

// Exact labels avoid Avalonia's rounded-HSV nearest-name guesses and identify alpha.
public sealed class PaletteColorLabelConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        if (value is not Color color) return AvaloniaProperty.UnsetValue;
        string name = color.A == 0 ? "Transparent" :
            color == Colors.White ? "White" : color == Colors.Black ? "Black" :
            color == ImageEditorOptions.SecondaryColor ? "Off-white" :
            color == ImageEditorOptions.PrimaryColor ? "Annotation red" :
            color == Colors.Yellow ? "Yellow" :
            color == ImageEditorOptions.DefaultShadowColor ? "Shadow black" : "RGB";
        string hex = $"#{color.R:X2}{color.G:X2}{color.B:X2}";
        return color.A == 255 ? $"{name} ({hex})" :
            FormattableString.Invariant($"{name} ({hex}, alpha {color.A}/255)");
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
        => AvaloniaProperty.UnsetValue;
}
