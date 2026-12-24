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
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Templates;
using Avalonia.VisualTree;
using Avalonia.Interactivity;
using Avalonia.Markup.Xaml;
using Avalonia.Media;
using ShareX.ImageEditor.Hosting;
using ShareX.ImageEditor.Presentation.Views;

namespace ShareX.ImageEditor.Presentation.Controls
{
    public partial class ColorPickerPanel : UserControl
    {
        public static readonly StyledProperty<Color> SelectedColorValueProperty =
            AvaloniaProperty.Register<ColorPickerPanel, Color>(
                nameof(SelectedColorValue),
                defaultValue: Colors.Red);

        public static readonly StyledProperty<HsvColor> SelectedHsvColorProperty =
            AvaloniaProperty.Register<ColorPickerPanel, HsvColor>(
                nameof(SelectedHsvColor));

        public static readonly StyledProperty<Popup?> HostPopupProperty =
            AvaloniaProperty.Register<ColorPickerPanel, Popup?>(nameof(HostPopup));

        private bool _isScreenColorPickerOpen;
        private bool _isPaletteInitialized;

        public Color SelectedColorValue
        {
            get => GetValue(SelectedColorValueProperty);
            set => SetValue(SelectedColorValueProperty, value);
        }

        public HsvColor SelectedHsvColor
        {
            get => GetValue(SelectedHsvColorProperty);
            set => SetValue(SelectedHsvColorProperty, value);
        }

        public Popup? HostPopup
        {
            get => GetValue(HostPopupProperty);
            set => SetValue(HostPopupProperty, value);
        }

        public ColorPickerPanel()
        {
            AvaloniaXamlLoader.Load(this);
            var colorView = this.FindControl<ColorView>("ColorViewControl")!;
            colorView.TemplateApplied += (_, _) => ApplySwatchTemplate(colorView);
            Loaded += OnLoaded;
        }

        private void ApplySwatchTemplate(ColorView colorView)
        {
            // The Fluent template assigns ItemTemplate locally, so a style setter
            // cannot override it. Retain the stock ListBox and replace only its content.
            if (colorView.GetVisualDescendants().OfType<ListBox>().FirstOrDefault() is { } palette)
                palette.ItemTemplate = (IDataTemplate)Resources["PaletteSwatchTemplate"]!;
        }

        private void OnLoaded(object? sender, RoutedEventArgs e)
        {
            if (_isPaletteInitialized) return;
            var colorView = this.FindControl<ColorView>("ColorViewControl");
            if (colorView?.PaletteColors == null)
            {
                return;
            }

            var paletteColors = colorView.PaletteColors.ToList();
            int count = paletteColors.Count;
            if (count < 13)
            {
                return;
            }

            // Use the configured annotation red instead of a near-identical Fluent red.
            paletteColors[0] = ImageEditorOptions.PrimaryColor;
            paletteColors[count - 13] = Colors.White;
            paletteColors[count - 7] = Colors.Black;
            paletteColors[count - 1] = Colors.Transparent;
            foreach (var color in new[] { ImageEditorOptions.SecondaryColor, Colors.Yellow, ImageEditorOptions.DefaultShadowColor })
            {
                if (!paletteColors.Contains(color)) paletteColors.Add(color);
            }
            colorView.PaletteColors = paletteColors;
            ApplySwatchTemplate(colorView);
            _isPaletteInitialized = true;
        }

        private async void OnScreenColorPickerClick(object? sender, RoutedEventArgs e)
        {
            if (_isScreenColorPickerOpen)
            {
                return;
            }

            Window? owner = HostPopup?.PlacementTarget is Visual placementTarget
                ? TopLevel.GetTopLevel(placementTarget) as Window
                : TopLevel.GetTopLevel(this) as Window;

            if (HostPopup != null)
            {
                HostPopup.IsOpen = false;
            }

            _isScreenColorPickerOpen = true;

            try
            {
                var picker = new ScreenColorPickerWindow();
                Color? color = await picker.PickAsync(owner);

                if (color.HasValue)
                {
                    SelectedColorValue = color.Value;
                }
            }
            finally
            {
                _isScreenColorPickerOpen = false;
            }
        }
    }
}
