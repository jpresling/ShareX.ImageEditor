#!/usr/bin/env python3
"""Publish and verify a self-contained Windows x64 folder, then archive it."""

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


def run(*args):
    return subprocess.check_output(args, cwd=ROOT, text=True).strip()


def verify_publish(folder, commit):
    """Structural checks only; a Windows launch is still required."""
    required = [
        f"{APP}.exe", f"{APP}.dll", f"{APP}.deps.json",
        f"{APP}.runtimeconfig.json", "ShareX.ImageEditor.dll",
        "coreclr.dll", "clrjit.dll", "hostfxr.dll", "hostpolicy.dll",
        "System.Private.CoreLib.dll", "Avalonia.Base.dll", "Avalonia.Controls.dll",
        "Avalonia.Win32.dll", "Avalonia.Skia.dll", "Avalonia.Themes.Fluent.dll",
        "Avalonia.Fonts.Inter.dll", "libSkiaSharp.dll", "libHarfBuzzSharp.dll",
        "av_libglesv2.dll", "onnxruntime.dll", "onnxruntime_providers_shared.dll",
        "Assets/Sample.png",
    ]
    for name in required:
        if not (folder / name).is_file() or (folder / name).stat().st_size == 0:
            raise RuntimeError(f"Missing or empty published file: {name}")

    for path in folder.rglob("*"):
        if path.suffix.lower() == ".pdb" or path.name.lower().startswith("directml."):
            raise RuntimeError(f"Unexpected symbol or DirectML redistributable: {path.name}")

    config = json.loads((folder / f"{APP}.runtimeconfig.json").read_text(encoding="utf-8"))
    options = config["runtimeOptions"]
    if "framework" in options or "frameworks" in options or not any(
        framework["name"] == "Microsoft.NETCore.App"
        for framework in options.get("includedFrameworks", [])
    ):
        raise RuntimeError("Publish requires an installed .NET runtime")
    deps = json.loads((folder / f"{APP}.deps.json").read_text(encoding="utf-8"))
    if not deps["runtimeTarget"]["name"].endswith("/win-x64"):
        raise RuntimeError("Unexpected runtime target")

    # Native executables/libraries must be PE AMD64, not Linux binaries or ARM64.
    for name in [f"{APP}.exe", "coreclr.dll", "libSkiaSharp.dll",
                 "libHarfBuzzSharp.dll", "av_libglesv2.dll", "onnxruntime.dll",
                 "onnxruntime_providers_shared.dll"]:
        data = (folder / name).read_bytes()
        pe_offset = struct.unpack_from("<I", data, 0x3C)[0]
        if (data[:2] != b"MZ" or data[pe_offset:pe_offset + 4] != b"PE\0\0"
                or struct.unpack_from("<H", data, pe_offset + 4)[0] != 0x8664):
            raise RuntimeError(f"Not a Windows x64 binary: {name}")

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
    return options["includedFrameworks"]


def include_notices(folder, frameworks):
    # Keep license/notice files supplied by restored dependency packages, along
    # with their NuGet license metadata. The SDK does not publish these itself.
    assets = json.loads((ROOT / f"src/{APP}/obj/project.assets.json").read_text(encoding="utf-8"))
    package_roots = [Path(path) for path in assets["packageFolders"]]
    packages = [library["path"] for library in assets["libraries"].values()
                if library["type"] == "package"]
    runtime = next(item for item in frameworks if item["name"] == "Microsoft.NETCore.App")
    packages.append(f"microsoft.netcore.app.runtime.win-x64/{runtime['version']}")
    for package in packages:
        if package.startswith("microsoft.ai.directml/"):
            continue  # The Windows system component is not redistributed.
        source = next((root / package for root in package_roots
                       if (root / package).is_dir()), None)
        if source is None:
            raise RuntimeError(f"Cannot locate restored dependency notices: {package}")
        for path in source.rglob("*"):
            name = path.name.lower()
            if path.is_file() and (name.endswith(".nuspec") or name.startswith("license")
                                  or name.startswith("thirdpartynotice")
                                  or name.startswith("third-party-notice")):
                target = folder / "licenses" / package / path.relative_to(source)
                target.parent.mkdir(parents=True, exist_ok=True)
                shutil.copy2(path, target)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--output", type=Path, default=ROOT / "artifacts/portable",
                        help="Destination for the ZIP and SHA-256 file")
    args = parser.parse_args()
    output = args.output.resolve()
    output.mkdir(parents=True, exist_ok=True)
    version = ET.parse(ROOT / "Directory.Build.props").findtext(".//Version")
    name = f"ShareX-Editable-Editor-{version}-win-x64"
    archive_path = output / f"{name}.zip"
    commit = run("git", "rev-parse", "HEAD")
    dirty = bool(run("git", "status", "--porcelain"))
    sdk = run("dotnet", "--version")

    # A fresh staging directory prevents stale publish files entering the ZIP.
    # Keep any previous archive until the replacement passes verification.
    with tempfile.TemporaryDirectory(prefix=".portable-", dir=output) as temporary:
        staging = Path(temporary)
        folder = staging / name
        subprocess.run([
            "dotnet", "publish", str(ROOT / f"src/{APP}/{APP}.csproj"),
            "-c", "Release", "-r", "win-x64", "--self-contained", "true",
            "-p:Platform=x64", "-p:PublishProfile=PortableWinX64",
            # Keep checkout paths and Source Link metadata out of the distribution.
            # Isolate intermediate assemblies from the preceding symbol-enabled test build.
            "-p:IntermediateOutputPath=obj/portable-win-x64/",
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
        frameworks = verify_publish(folder, commit)
        include_notices(folder, frameworks)
        shutil.copy2(ROOT / "LICENSE", folder / "LICENSE.txt")
        shutil.copy2(ROOT / "THIRD-PARTY-NOTICES.txt", folder / "THIRD-PARTY-NOTICES.txt")
        shutil.copy2(ROOT / "docs/PORTABLE_WINDOWS.md", folder / "README.md")
        shutil.copy2(ROOT / "docs/STANDALONE_WORKFLOW.md", folder / "STANDALONE_WORKFLOW.md")
        (folder / "build-info.json").write_text(json.dumps({
            "version": version, "sourceCommit": commit, "workingTreeDirty": dirty,
            "sdkVersion": sdk, "runtimeIdentifier": "win-x64",
            "configuration": "Release", "selfContained": True,
            "singleFile": False, "trimmed": False, "includedFrameworks": frameworks,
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

    print(f"Verified {count} files; .NET runtime, Windows x64 native libraries, "
          "Lucide font and theme resources included.")
    print(f"{archive_path} ({archive_path.stat().st_size / (1024 ** 2):.1f} MiB)")
    print(f"SHA-256: {digest}")
    print("Native Windows launch/rendering has NOT been verified by this script.")


if __name__ == "__main__":
    main()
