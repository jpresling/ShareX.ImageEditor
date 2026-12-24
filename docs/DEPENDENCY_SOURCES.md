# Windows dependency sources

The free [source archive](https://github.com/jpresling/ShareX.ImageEditor/archive/refs/tags/editable-preview-1.zip)
includes the editor, resources, tests, build profile and packaging script.
Use a [tagged checkout](https://github.com/jpresling/ShareX.ImageEditor/blob/editable-preview-1/docs/PORTABLE_WINDOWS.md#build-from-source)
for packaging. The editor preserves the [upstream source](https://github.com/ShareX/ShareX.ImageEditor/tree/f34dd43bf8b54f36e6c1f08bcb9badc1b5b5ce14)
including the icon font, cursors, sample and emoji catalogue.

Each row links to the package publisher's source revision. The package manifests
and supplied notices are in the ZIP under `licenses/<package>/<version>/`.
The Windows apphost is the launcher embedded in the EXE. Install the .NET 10
runtime separately. The ONNX provider uses system DirectML when available.
See [third-party notices](https://github.com/jpresling/ShareX.ImageEditor/blob/editable-preview-1/THIRD-PARTY-NOTICES.txt)
for further credits. These revisions identify sources without claiming
byte-for-byte reproduction of third-party builds.

| NuGet package and version | Source revision |
| --- | --- |
| `Avalonia.Angle.Windows.Natives/2.1.27548.20260419` | [`1c89805903c1`](https://github.com/AvaloniaUI/angle/tree/1c89805903c1482166356d3b950d474973180e61) |
| `Avalonia.Controls.ColorPicker/12.1.0` | [`a21b9f573172`](https://github.com/AvaloniaUI/Avalonia/tree/a21b9f573172f705a944dcc8aad7f036b9986f39) |
| `Avalonia.Desktop/12.1.0` | [`a21b9f573172`](https://github.com/AvaloniaUI/Avalonia/tree/a21b9f573172f705a944dcc8aad7f036b9986f39) |
| `Avalonia.Fonts.Inter/12.1.0` | [`a21b9f573172`](https://github.com/AvaloniaUI/Avalonia/tree/a21b9f573172f705a944dcc8aad7f036b9986f39) |
| `Avalonia.FreeDesktop.AtSpi/12.1.0` | [`a21b9f573172`](https://github.com/AvaloniaUI/Avalonia/tree/a21b9f573172f705a944dcc8aad7f036b9986f39) |
| `Avalonia.FreeDesktop/12.1.0` | [`a21b9f573172`](https://github.com/AvaloniaUI/Avalonia/tree/a21b9f573172f705a944dcc8aad7f036b9986f39) |
| `Avalonia.HarfBuzz/12.1.0` | [`a21b9f573172`](https://github.com/AvaloniaUI/Avalonia/tree/a21b9f573172f705a944dcc8aad7f036b9986f39) |
| `Avalonia.Native/12.1.0` | [`a21b9f573172`](https://github.com/AvaloniaUI/Avalonia/tree/a21b9f573172f705a944dcc8aad7f036b9986f39) |
| `Avalonia.Remote.Protocol/12.1.0` | [`a21b9f573172`](https://github.com/AvaloniaUI/Avalonia/tree/a21b9f573172f705a944dcc8aad7f036b9986f39) |
| `Avalonia.Skia/12.1.0` | [`a21b9f573172`](https://github.com/AvaloniaUI/Avalonia/tree/a21b9f573172f705a944dcc8aad7f036b9986f39) |
| `Avalonia.Themes.Fluent/12.1.0` | [`a21b9f573172`](https://github.com/AvaloniaUI/Avalonia/tree/a21b9f573172f705a944dcc8aad7f036b9986f39) |
| `Avalonia.Win32/12.1.0` | [`a21b9f573172`](https://github.com/AvaloniaUI/Avalonia/tree/a21b9f573172f705a944dcc8aad7f036b9986f39) |
| `Avalonia.X11/12.1.0` | [`a21b9f573172`](https://github.com/AvaloniaUI/Avalonia/tree/a21b9f573172f705a944dcc8aad7f036b9986f39) |
| `Avalonia/12.1.0` | [`a21b9f573172`](https://github.com/AvaloniaUI/Avalonia/tree/a21b9f573172f705a944dcc8aad7f036b9986f39) |
| `CommunityToolkit.Mvvm/8.4.2` | [`35dfe7b12da0`](https://github.com/CommunityToolkit/dotnet/tree/35dfe7b12da0e64384bfaec7ebc0883196a89f9f) |
| `HarfBuzzSharp.NativeAssets.Win32/8.3.1.3` | [`2888c737ad01`](https://github.com/dotnet/SkiaSharp/tree/2888c737ad016d584c74525e2d35db5097ea8576) |
| `HarfBuzzSharp/8.3.1.3` | [`2888c737ad01`](https://github.com/dotnet/SkiaSharp/tree/2888c737ad016d584c74525e2d35db5097ea8576) |
| `MicroCom.Runtime/0.11.6` | [`76785efcafd9`](https://github.com/kekekeks/MicroCom/tree/76785efcafd91b5902fd19dd11145f6dd655b7b4) |
| `Microsoft.ML.OnnxRuntime.DirectML/1.24.4` | [`2d924974ef14`](https://github.com/Microsoft/onnxruntime/tree/2d924974ef147392ced8409d36bd6d2e7fcc8a74) |
| `Microsoft.ML.OnnxRuntime.Managed/1.24.4` | [`2d924974ef14`](https://github.com/microsoft/onnxruntime/tree/2d924974ef147392ced8409d36bd6d2e7fcc8a74) |
| `Microsoft.NETCore.App.Host.win-x64/10.0.16` | [`70751fcf866e`](https://github.com/dotnet/dotnet/tree/70751fcf866e05a69b085a8d9e233b5da81aef80) |
| `Newtonsoft.Json/13.0.4` | [`4e13299d4b0e`](https://github.com/JamesNK/Newtonsoft.Json/tree/4e13299d4b0ec96bd4df9954ef646bd2d1b5bf2a) |
| `SharpGen.Runtime.COM/2.4.2-beta` | [`6990bcafe124`](https://github.com/SharpGenTools/SharpGenTools/tree/6990bcafe124a4c22515ad19cee5a081da8db67b) |
| `SharpGen.Runtime/2.4.2-beta` | [`6990bcafe124`](https://github.com/SharpGenTools/SharpGenTools/tree/6990bcafe124a4c22515ad19cee5a081da8db67b) |
| `SkiaSharp.NativeAssets.Win32/3.119.4` | [`f568ac94dd76`](https://github.com/dotnet/SkiaSharp/tree/f568ac94dd768ef9a2f593537cfde2dd0d348ef5) |
| `SkiaSharp/3.119.4` | [`f568ac94dd76`](https://github.com/dotnet/SkiaSharp/tree/f568ac94dd768ef9a2f593537cfde2dd0d348ef5) |
| `System.Numerics.Tensors/9.0.0` | [`9d5a6a9aa463`](https://github.com/dotnet/runtime/tree/9d5a6a9aa463d6d10b0b0ba6d5982cc82f363dc3) |
| `Tmds.DBus.Protocol/0.94.2` | [`c75cbb3932b8`](https://github.com/tmds/Tmds.DBus/tree/c75cbb3932b8f51959584357525d8550625d09c2) |
| `Vortice.DXGI/3.8.3` | [`9e609cb9439c`](https://github.com/amerkoleci/Vortice.Windows/tree/9e609cb9439c9872aa1b339f177e40ec96f77239) |
| `Vortice.Direct2D1/3.8.3` | [`9e609cb9439c`](https://github.com/amerkoleci/Vortice.Windows/tree/9e609cb9439c9872aa1b339f177e40ec96f77239) |
| `Vortice.DirectX/3.8.3` | [`9e609cb9439c`](https://github.com/amerkoleci/Vortice.Windows/tree/9e609cb9439c9872aa1b339f177e40ec96f77239) |
| `Vortice.Mathematics/2.1.0` | [`fa05ec6dcba4`](https://github.com/amerkoleci/Vortice.Mathematics/tree/fa05ec6dcba48f3f7331791da6dc7f3d866b2ad6) |
