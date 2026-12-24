# Smoke-test the actual ZIP on a Windows x64 runner. No SDK files in the child runtime root.
$ErrorActionPreference = 'Stop'
$zip = @(Get-ChildItem -Path 'artifacts/portable/*-win-x64-fdd.zip')
if ($zip.Count -ne 1) { throw 'Expected one framework-dependent archive' }
$zip = $zip[0]
$expected = ((Get-Content -Raw -LiteralPath "$($zip.FullName).sha256") -split '\s+')[0]
if ((Get-FileHash $zip.FullName -Algorithm SHA256).Hash -ne $expected) { throw 'ZIP checksum mismatch' }

$root = Join-Path $env:RUNNER_TEMP ("Portable check " + [guid]::NewGuid())
Expand-Archive -LiteralPath $zip.FullName -DestinationPath $root
$app = Join-Path $root $zip.BaseName
$runtime = Join-Path $root 'runtime'
$version = '10.0.16'
$installed = dotnet --list-runtimes | Where-Object { $_.StartsWith("Microsoft.NETCore.App $version [") }
if ($installed -match '\[(.+)\]$') {
    $dotnet = Split-Path (Split-Path $Matches[1])
} else { throw "Missing .NET Runtime $version" }
foreach ($part in @('shared/Microsoft.NETCore.App', 'host/fxr')) {
    $target = New-Item -ItemType Directory -Force -Path (Join-Path $runtime $part)
    Copy-Item -LiteralPath (Join-Path $dotnet "$part/$version") -Destination $target.FullName -Recurse
}

# A synthetic image in a Unicode path tests argument handling and actual decoding.
$image = Join-Path $root 'Preview – test.png'
Add-Type -AssemblyName System.Drawing
$bitmap = [System.Drawing.Bitmap]::new(96, 64)
try {
    $bitmap.SetPixel(10, 20, [System.Drawing.Color]::Navy)
    $bitmap.Save($image, [System.Drawing.Imaging.ImageFormat]::Png)
} finally { $bitmap.Dispose() }
$before = (Get-FileHash -LiteralPath $image).Hash

$start = [System.Diagnostics.ProcessStartInfo]::new((Join-Path $app 'ShareX.ImageEditor.App.exe'))
$start.UseShellExecute = $false
$start.WorkingDirectory = $app
$start.ArgumentList.Add($image)
$start.Environment['DOTNET_ROOT_X64'] = $runtime
$start.Environment['DOTNET_ROOT'] = $runtime
$process = [System.Diagnostics.Process]::Start($start)
try {
    $deadline = [DateTime]::UtcNow.AddSeconds(60)
    do {
        Start-Sleep -Milliseconds 250
        $process.Refresh()
        if ($process.HasExited) { throw "Premature exit $($process.ExitCode)" }
        $title = $process.MainWindowTitle
        if ([DateTime]::UtcNow -gt $deadline) { throw "Timed out loading image. Title '$title'" }
    } until ($title.Contains('96x64') -and $title.Contains('Preview – test.png'))

    $modules = $process.Modules | ForEach-Object { $_.FileName }
    $core = (Get-Item -LiteralPath "$runtime\shared\Microsoft.NETCore.App\$version\coreclr.dll").FullName
    if ($modules -notcontains $core -or $modules -notcontains (Join-Path $app 'libSkiaSharp.dll')) {
        throw 'The editor did not load the isolated runtime and packaged Skia library'
    }
    Write-Host "Opened '$title' with isolated Microsoft.NETCore.App $version and packaged Skia"
    if (!$process.CloseMainWindow() -or !$process.WaitForExit(15000) -or $process.ExitCode -ne 0) {
        throw 'Editor failed to exit normally'
    }
    if ((Get-FileHash -LiteralPath $image).Hash -ne $before) { throw 'Input changed' }
    Write-Host "Clean exit, original unchanged. Tested SHA-256 $expected"
} finally {
    if (!$process.HasExited) { $process.Kill() }
    $process.Dispose()
}
