#region License Information (GPL v3)

/*
    ShareX - A program that allows you to take screenshots and share any file type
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

#if DEBUG
using Avalonia.Controls;
using Avalonia.Threading;
using ShareX.ImageEditor.Core.Annotations;
using ShareX.ImageEditor.Core.Projects;
using ShareX.ImageEditor.Presentation.ViewModels;
using ShareX.ImageEditor.Presentation.Views;
using SkiaSharp;
using System;
using System.IO;

namespace ShareX.ImageEditor.App;

// Explicit developer diagnostic; no normal Open/Save commands, file dialogs or output pairing.
internal static class DocumentRestoreSmoke
{
    internal static void Schedule(EditorWindow window, string[]? args)
    {
        if (args is not ["--document-restore-smoke", var directory]) return;
        window.Loaded += (_, _) => Dispatcher.UIThread.Post(async () =>
        {
            var view = window.FindControl<EditorView>("EditorViewControl")!;
            var vm = (MainViewModel)window.DataContext!;
            vm.IsModalOpen = false; vm.ModalContent = null;
            vm.BackgroundSmartPadding = false; vm.BackgroundEffectsEnabled = true; vm.IsSettingsPanelOpen = true;
            vm.SelectedBackgroundModeOption = vm.BackgroundModeOptions[0]; // Gradient
            vm.BackgroundMargin = 28; vm.BackgroundPadding = 12; vm.BackgroundRoundedCorner = 20;
            view.RestoreAnnotations([
                new ArrowAnnotation { StartPoint = new(400, 100), EndPoint = new(620, 160), StrokeWidth = 7 },
                new NumberAnnotation { StartPoint = new(60, 60), EndPoint = new(105, 105), Number = 3, FontSize = 28 },
                new TextAnnotation { StartPoint = new(380, 220), EndPoint = new(700, 290), Text = "Restored editable document", FontSize = 26, FontFamily = "DejaVu Sans" },
                new RectangleAnnotation { StartPoint = new(35, 35), EndPoint = new(340, 350), CornerRadius = 10, StrokeWidth = 5 },
                new BlurAnnotation { StartPoint = new(740, 220), EndPoint = new(850, 300), Amount = 8 }
            ]);
            await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Background);
            Directory.CreateDirectory(directory);
            using var before = view.GetSnapshot();
            using (var data = before!.Encode(SKEncodedImageFormat.Png, 100)) File.WriteAllBytes(Path.Combine(directory, "before.png"), data.ToArray());
            using (var snapshot = window.CaptureDocument()) EditableProjectCodec.Save(Path.Combine(directory, "document.sxedit"), snapshot);
            using (var loaded = EditableProjectCodec.Load(Path.Combine(directory, "document.sxedit"))) window.RestoreDocument(loaded);
            vm.IsSettingsPanelOpen = false;
            await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Background);
            using var after = view.GetSnapshot();
            using (var data = after!.Encode(SKEncodedImageFormat.Png, 100)) File.WriteAllBytes(Path.Combine(directory, "after.png"), data.ToArray());
            bool same = before.Width == after.Width && before.Height == after.Height;
            for (int y = 0; same && y < before.Height; y++)
            for (int x = 0; x < before.Width; x++)
            if (before.GetPixel(x, y) != after.GetPixel(x, y)) { same = false; break; }
            using var recaptured = window.CaptureDocument();
            Console.WriteLine($"DOCUMENT_RESTORE_SMOKE annotations={recaptured.Annotations.Count} background={vm.AreBackgroundEffectsActive} panel={vm.IsSettingsPanelOpen} equalPixels={same}");
        });
    }

}
#endif
