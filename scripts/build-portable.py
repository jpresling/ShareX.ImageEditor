#!/usr/bin/env python3
"""Publish and verify a framework-dependent Windows x64 folder, then archive it."""

import argparse
import hashlib
import json
import os
from pathlib import Path
import shutil
import struct
import subprocess
import tempfile
import xml.etree.ElementTree as ET
import zipfile


ROOT = Path(__file__).resolve().parents[1]
APP = "ShareX.ImageEditor.App"
HOST = "Microsoft.NETCore.App.Host.win-x64/10.0.16"
TMDS = "Tmds.DBus.Protocol/0.94.2"
EXTERNAL = {"name": "Microsoft.NETCore.App", "version": "10.0.0"}


def run(*args):
    return subprocess.check_output(args, cwd=ROOT, text=True).strip()


def verify_amd64(path):
    data = path.read_bytes()
    pe = struct.unpack_from("<I", data, 0x3C)[0]
    if data[:2] != b"MZ" or data[pe:pe + 6] != b"PE\0\0\x64\x86":
        raise RuntimeError(f"Not a Windows x64 binary: {path.name}")
    if path.suffix.lower() == ".exe":
        if f"{APP}.dll\0".encode() not in data:
            raise RuntimeError("Incorrect application entry point")
        # The SDK patches resources and the DLL path, leaving apphost code intact.
        first = pe + 24 + struct.unpack_from("<H", data, pe + 20)[0]
        size, offset = struct.unpack_from("<II", data, first + 16)
        digest = hashlib.sha256(data[offset:offset + size]).hexdigest()
        if data[first:first + 8].rstrip(b"\0") != b".text" or digest != (
            "0268b1011057c783acb003a54d61af8f3db469a2d1b161a52c939ed4a38b3c37"
        ):
            raise RuntimeError(f"Launcher does not match {HOST}")


def verify_publish(folder, commit):
    """Structural checks only; a Windows launch is still required."""
    required = [
        f"{APP}.exe", f"{APP}.dll", f"{APP}.deps.json",
        f"{APP}.runtimeconfig.json", "ShareX.ImageEditor.dll",
        "Avalonia.Base.dll", "Avalonia.Controls.dll",
        "Avalonia.Win32.dll", "Avalonia.Skia.dll", "Avalonia.Themes.Fluent.dll",
        "Avalonia.Fonts.Inter.dll", "libSkiaSharp.dll", "libHarfBuzzSharp.dll",
        "av_libglesv2.dll", "onnxruntime.dll", "onnxruntime_providers_shared.dll",
        "Assets/Sample.png",
    ]
    for name in required:
        if not (folder / name).is_file() or (folder / name).stat().st_size == 0:
            raise RuntimeError(f"Missing or empty published file: {name}")

    config = json.loads((folder / f"{APP}.runtimeconfig.json").read_text(encoding="utf-8"))
    options = config["runtimeOptions"]
    if (options.get("tfm") != "net10.0" or options.get("framework") != EXTERNAL
            or "includedFrameworks" in options or "frameworks" in options):
        raise RuntimeError("Expected only the external Microsoft.NETCore.App 10 framework")

    deps = json.loads((folder / f"{APP}.deps.json").read_text(encoding="utf-8"))
    target = deps["runtimeTarget"]["name"]
    if target != ".NETCoreApp,Version=v10.0/win-x64" or any(
        lib["type"] == "runtimepack" or key.lower().startswith("runtimepack.")
        for key, lib in deps["libraries"].items()
    ):
        raise RuntimeError("Unexpected runtime target or bundled runtime pack")

    allowed = set(required)
    verify_amd64(folder / f"{APP}.exe")
    for entry in deps["targets"][target].values():
        for section in ("native", "runtime", "resources"):
            for source, metadata in entry.get(section, {}).items():
                name = metadata.get("localPath", Path(source).name)
                if name.lower().endswith(".pdb"):
                    continue
                path = folder / name
                if not path.is_file() or not path.stat().st_size:
                    raise RuntimeError(f"Missing dependency: {name}")
                allowed.add(name)
                if section == "native" and path.suffix.lower() == ".dll":
                    verify_amd64(path)
    forbidden = ("coreclr.", "clrjit.", "hostfxr.", "hostpolicy.", "system.private.corelib.",
                 "microsoft.diasymreader.native", "directml.")
    for path in folder.rglob("*"):
        name = path.name.lower()
        if path.is_file() and (name.startswith(forbidden) or name.endswith((".pdb", ".onnx"))
                               or path.relative_to(folder).as_posix() not in allowed):
            raise RuntimeError(f"Unexpected file in application payload: {path.name}")

    editor = (folder / "ShareX.ImageEditor.dll").read_bytes()
    app = (folder / f"{APP}.dll").read_bytes()
    if not all(f"+{commit}".encode("ascii") in assembly for assembly in (app, editor)):
        raise RuntimeError("Published assembly version does not match the source commit")
    for assembly in (app, editor):
        for path in (str(ROOT), ROOT.as_posix(), "ShareX.ImageEditor.pdb", f"{APP}.pdb"):
            if path.encode() in assembly or path.encode("utf-16le") in assembly:
                raise RuntimeError("Published assembly contains checkout or debug paths")
    font = (ROOT / "src/ShareX.ImageEditor/Assets/lucide.ttf").read_bytes()
    theme = "avares://ShareX.ImageEditor/Presentation/Theming/ImageEditorTheme.axaml"
    if (font not in editor or b"!AvaloniaResources" not in editor
            or b"ImageEditorTheme.axaml" not in editor
            or theme.encode("utf-16le") not in app):
        raise RuntimeError("Embedded Lucide font/editor theme resources are missing")
    return [key for key, lib in deps["libraries"].items() if lib["type"] == "package"]


def include_notices(folder, packages):
    assets = json.loads((ROOT / f"src/{APP}/obj/project.assets.json").read_text(encoding="utf-8"))
    roots = [Path(path) for path in assets["packageFolders"]]
    # A Windows SDK installation may have the launcher but omit its licence files.
    # Restore the matching host package separately, without linking it to the app.
    if not any((root / HOST.lower() / "LICENSE.TXT").is_file() for root in roots):
        host, version = HOST.split("/")
        project = folder.parent / "HostNotices.csproj"
        project.write_text(
            '<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup>'
            '<TargetFramework>net10.0</TargetFramework><UseAppHost>false</UseAppHost>'
            '</PropertyGroup><ItemGroup>'
            f'<PackageDownload Include="{host}" Version="[{version}]" />'
            '</ItemGroup></Project>', encoding="utf-8")
        subprocess.run(["dotnet", "restore", str(project), "--packages", str(roots[0])],
                       cwd=ROOT, check=True)

    sources = ROOT / "docs/DEPENDENCY_SOURCES.md"
    mapping = sources.read_text(encoding="utf-8").splitlines()
    if TMDS not in packages:
        raise RuntimeError("Review Tmds.DBus licence for the new version")
    for key in [*packages, HOST]:
        package = key.lower()
        source = next((root / package for root in roots if (root / package).is_dir()), None)
        if source is None:
            raise RuntimeError(f"Cannot locate restored dependency notices: {key}")
        manifest = next(source.glob("*.nuspec"))
        revision = ET.parse(manifest).find(".//{*}repository").attrib["commit"]
        if not any(f"`{key}`" in line and f"/tree/{revision})" in line for line in mapping):
            raise RuntimeError(f"Review dependency source mapping: {key}")
        dest = folder / "licenses" / package
        for path in source.rglob("*"):
            name = path.name.lower()
            if path.is_file() and (name.endswith(".nuspec") or name == "privacy.md"
                                   or name.startswith(("license", "thirdpartynotice",
                                                       "third-party-notice"))):
                target = dest / path.relative_to(source)
                target.parent.mkdir(parents=True, exist_ok=True)
                shutil.copy2(path, target)
        if key == HOST:
            for notice in ("LICENSE.TXT", "THIRD-PARTY-NOTICES.TXT"):
                if not (dest / notice).is_file():
                    raise RuntimeError(f"Missing apphost notice: {notice}")
    copying = ROOT / "licenses" / TMDS / "COPYING"
    if hashlib.sha256(copying.read_bytes()).hexdigest() != (
        "aca3b49277abcc7886ccb2f115603a9f5b15fc3f96019a10c00f2974098b210c"
    ):
        raise RuntimeError("Unexpected Tmds.DBus COPYING content")
    shutil.copy2(copying, folder / "licenses" / TMDS.lower() / "COPYING")
    shutil.copy2(sources, folder / sources.name)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--output", type=Path, default=ROOT / "artifacts/portable",
                        help="Destination for the ZIP and SHA-256 file")
    args = parser.parse_args()
    output = args.output.resolve()
    output.mkdir(parents=True, exist_ok=True)
    version = ET.parse(ROOT / "Directory.Build.props").findtext(".//Version")
    name = f"ShareX-Editable-Editor-{version}-win-x64-fdd"
    archive_path = output / f"{name}.zip"
    commit = run("git", "rev-parse", "HEAD")
    dirty = bool(run("git", "status", "--porcelain"))
    sdk = run("dotnet", "--version")

    print(f"Using .NET SDK {sdk}", flush=True)
    if sdk != json.loads((ROOT / "global.json").read_text(encoding="utf-8"))["sdk"]["version"]:
        raise RuntimeError("Install the pinned .NET SDK")

    # A fresh staging directory prevents stale publish files entering the ZIP.
    # Keep any previous archive until the replacement passes verification.
    with tempfile.TemporaryDirectory(prefix=".portable-", dir=output) as temporary:
        staging = Path(temporary)
        folder = staging / name
        subprocess.run([
            "dotnet", "publish", str(ROOT / f"src/{APP}/{APP}.csproj"),
            "-c", "Release", "-r", "win-x64", "--self-contained", "false",
            "-p:Platform=x64", "-p:UseAppHost=true", "-p:PublishProfile=PortableWinX64",
            # Keep checkout paths and Source Link metadata out of the distribution.
            # Isolate intermediate assemblies from the preceding symbol-enabled test build.
            "-p:IntermediateOutputPath=obj/portable-fdd-win-x64/",
            "-p:DebugType=none", "-p:DebugSymbols=false", "-p:EnableSourceLink=false",
            "-p:PublishRepositoryUrl=false", "-p:ContinuousIntegrationBuild=true",
            f"-p:SourceRevisionId={commit}",
            # Leave optional GPU acceleration to the Windows system DirectML.
            "-p:Microsoft_AI_DirectML_SkipLibraryCopy=true",
            "-p:Microsoft_AI_DirectML_SkipDebugLayerCopy=true",
            "--output", str(folder), "--nologo",
        ], cwd=ROOT, check=True)
        for symbol in folder.rglob("*.pdb"):
            symbol.unlink()  # Some third-party packages supply their own symbols.
        packages = verify_publish(folder, commit)
        include_notices(folder, packages)
        shutil.copy2(ROOT / "LICENSE", folder / "LICENSE.txt")
        shutil.copy2(ROOT / "THIRD-PARTY-NOTICES.txt", folder / "THIRD-PARTY-NOTICES.txt")
        shutil.copy2(ROOT / "docs/PORTABLE_WINDOWS.md", folder / "README.md")
        shutil.copy2(ROOT / "docs/STANDALONE_WORKFLOW.md", folder / "STANDALONE_WORKFLOW.md")
        (folder / "build-info.json").write_text(json.dumps({
            "version": version, "sourceCommit": commit, "workingTreeDirty": dirty,
            "sdkVersion": sdk, "runtimeIdentifier": "win-x64",
            "configuration": "Release", "selfContained": False,
            "singleFile": False, "trimmed": False, "requiredFramework": EXTERNAL,
            "useAppHost": True, "appHostPackage": HOST,
        }, indent=2) + "\n", encoding="utf-8")

        staged_zip = staging / archive_path.name
        with zipfile.ZipFile(staged_zip, "w", zipfile.ZIP_DEFLATED, compresslevel=6) as archive:
            for path in sorted(folder.rglob("*")):
                if path.is_file():
                    archive.write(path, path.relative_to(staging).as_posix())
        with zipfile.ZipFile(staged_zip) as archive:
            bad = archive.testzip()
            if bad:
                raise RuntimeError(f"ZIP integrity check failed: {bad}")
            count = len(archive.infolist())
        with staged_zip.open("rb") as stream:
            digest = hashlib.file_digest(stream, "sha256").hexdigest()
        os.replace(staged_zip, archive_path)
        checksum = staging / "checksum"
        checksum.write_text(f"{digest}  {archive_path.name}\n", encoding="utf-8")
        os.replace(checksum, archive_path.with_suffix(".zip.sha256"))

    print(f"Verified {count} files. External .NET 10 required. Windows x64 native libraries, "
          "Lucide font and theme resources included.")
    print(f"{archive_path} ({archive_path.stat().st_size / (1024 ** 2):.1f} MiB)")
    print(f"SHA-256: {digest}")
    print("Native Windows launch/rendering has NOT been verified by this script.")


if __name__ == "__main__":
    main()
