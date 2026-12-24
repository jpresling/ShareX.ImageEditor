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

using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Markup.Xaml;
using Avalonia.Markup.Xaml.Styling;
using Avalonia.Media.Imaging;
using ShareX.ImageEditor.Hosting;
using ShareX.ImageEditor.App.Documents;
using Avalonia.Threading;
using ShareX.ImageEditor.Presentation.ViewModels;
using ShareX.ImageEditor.Presentation.Views;
using SkiaSharp;
using System;
using System.IO;

namespace ShareX.ImageEditor.App
{
    public partial class App : Application
    {
        public override void Initialize()
        {
            AvaloniaXamlLoader.Load(this);
        }

        public override void OnFrameworkInitializationCompleted()
        {
            if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
            {
                EditorServices.EnsureDefaultDesktopWallpaperService();

                ImageEditorOptions options = new ImageEditorOptions();

                options.ShowExitConfirmation = true;
                options.AutoCloseEditorOnTask = false;

                EditorWindow window = new EditorWindow(options);
                desktop.MainWindow = window;
                var editorView = window.FindControl<EditorView>("EditorViewControl");
                if (editorView?.FindControl<Border>("EditorModalOverlay") is { } dialogs)
                {
                    // Give standalone dialogs their ShareX surfaces without changing the editing toolbar.
                    dialogs.Resources.MergedDictionaries.Add(new ResourceInclude(new Uri("avares://ShareX.ImageEditor/"))
                    {
                        Source = new Uri("avares://ShareX.ImageEditor/Presentation/Theming/ImageEditorTheme.axaml")
                    });
                }
#if DEBUG
                DocumentRestoreSmoke.Schedule(window, desktop.Args);
#endif

                if (window.DataContext is MainViewModel vm)
                {
                    vm.ShowFileMenu = true;
                    vm.ShowTaskButtons = true;
                    vm.UseContinueWorkflow = false;
                    vm.ShowBottomToolbar = true;
#if DEBUG
                    if (desktop.Args is ["--document-restore-smoke", _] && ReadExampleImage() is { } smokeImage)
                        vm.UpdatePreview(smokeImage);
#endif
                    var session = new StandaloneDocumentSession(window);
                    window.Closed += (_, _) => session.Dispose();
                    window.Loaded += (_, _) => Dispatcher.UIThread.Post(async () =>
                    {
                        string[] args = desktop.Args ?? [];
#if DEBUG
                        if (args is ["--document-restore-smoke", _]) return;
#endif
                        if (args.Length == 1) await session.OpenAsync(args[0]);
                        else if (args.Length > 1) session.Report("Supply exactly one image or .sxedit project path.");
                        else
                        {
#if DEBUG
                            using var sample = ReadExampleImage();
                            if (sample != null)
                            {
                                await session.OpenUntitledAsync(sample, unsaved: false);
                                return;
                            }
#endif
                            window.EnableDocumentChangeTracking();
                            vm.RequestStartScreen();
                        }
                    });

                    vm.CopyRequested += async () =>
                    {
                        IClipboard? clipboard = desktop.MainWindow?.Clipboard;

                        if (clipboard != null)
                        {
                            byte[]? bytes = window.GetResultBytes();

                            if (bytes != null)
                            {
                                using (MemoryStream stream = new MemoryStream(bytes))
                                {
                                    Bitmap bitmap = new Bitmap(stream);
                                    DataTransfer data = new DataTransfer();
                                    DataTransferItem item = new DataTransferItem();
                                    item.SetBitmap(bitmap);
                                    data.Add(item);

                                    await clipboard.SetDataAsync(data);
                                }
                            }
                        }
                    };
                }
            }

            base.OnFrameworkInitializationCompleted();
        }

#if DEBUG
        private static SKBitmap? ReadExampleImage()
        {
            string path = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Assets", "Sample.png");
            return File.Exists(path) ? SKBitmap.Decode(path) : null;
        }
#endif
    }
}
