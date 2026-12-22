#!/bin/bash
# Builds self-contained MSXCore LinuxStaller AppImages.
# Firmware variants: amd64 (MSXCore), x86 (MSXCore_x86), modern-amd64 (MSXCore_Modern).
#
# Requirements: .NET 8 SDK (dotnet), python3, curl, sha256sum, and appimagetool
# (auto-downloaded/extracted if not present in PATH). The AppImage runtime is
# fetched with curl (or supplied via APPIMAGETOOL_RUNTIME_FILE).
#
# Usage (from the LinuxStaller directory):
#   ./build.sh [--arch amd64|x86|modern-amd64|all] [--image-amd64 <img>]
#              [--image-x86 <img>] [--image-modern-amd64 <img>]
#              [--skip-appimage] [--dotnet <path>] [--appimagetool <path>]
#
# The firmware images are the official MSXCore .img files. If not given with
# --image-<variant> (or MSX_IMAGE_AMD64 / MSX_IMAGE_X86 / MSX_IMAGE_MODERN),
# the script looks in ./images/, ../images/, ../../MSXCore_Artefactos/ and
# the matching source repo (MSXCore, MSXCore_x86 or MSXCore_Modern).
set -euo pipefail

Here="$(cd "$(dirname "$0")" && pwd)"
RepoRoot="$(cd "$Here/.." && pwd)"
Proj="$Here"
Dist="$Here/dist"
BuildRoot="${MSX_STALLER_BUILD_DIR:-$Here/build}"
Dotnet="${DOTNET:-dotnet}"
ImageAmd64="${MSX_IMAGE_AMD64:-}"
ImageX86="${MSX_IMAGE_X86:-}"
ImageModern="${MSX_IMAGE_MODERN:-${MSX_IMAGE_MODERN_AMD64:-}}"
Archs="all"
SkipAppImage=0
AppImageTool="${APPIMAGETOOL:-}"

usage() {
    sed -n '2,17p' "$0" | sed 's/^# \{0,1\}//'
}

while [ $# -gt 0 ]; do
    case "$1" in
        --arch)
            [ $# -ge 2 ] || { echo "--arch requires a value" >&2; exit 2; }
            Archs="$2"; shift 2 ;;
        --image-amd64)
            [ $# -ge 2 ] || { echo "--image-amd64 requires a value" >&2; exit 2; }
            ImageAmd64="$2"; shift 2 ;;
        --image-x86)
            [ $# -ge 2 ] || { echo "--image-x86 requires a value" >&2; exit 2; }
            ImageX86="$2"; shift 2 ;;
        --image-modern-amd64|--image-modern)
            [ $# -ge 2 ] || { echo "--image-modern-amd64 requires a value" >&2; exit 2; }
            ImageModern="$2"; shift 2 ;;
        --skip-appimage)
            SkipAppImage=1; shift ;;
        --dotnet)
            [ $# -ge 2 ] || { echo "--dotnet requires a value" >&2; exit 2; }
            Dotnet="$2"; shift 2 ;;
        --appimagetool)
            [ $# -ge 2 ] || { echo "--appimagetool requires a value" >&2; exit 2; }
            AppImageTool="$2"; shift 2 ;;
        -h|--help)
            usage; exit 0 ;;
        *)
            echo "Unknown option: $1" >&2; usage >&2; exit 2 ;;
    esac
done

case "$Archs" in
    all) BuildArchs="amd64 x86 modern-amd64" ;;
    amd64|x86|modern-amd64) BuildArchs="$Archs" ;;
    *) echo "Invalid --arch value: $Archs (use amd64, x86, modern-amd64 or all)" >&2; exit 2 ;;
esac

command -v "$Dotnet" >/dev/null 2>&1 || { echo "dotnet not found ($Dotnet). Install the .NET 8 SDK or pass --dotnet <path>." >&2; exit 1; }
command -v python3 >/dev/null 2>&1 || { echo "python3 not found (needed by packaging/append_footer.py)." >&2; exit 1; }
command -v sha256sum >/dev/null 2>&1 || { echo "sha256sum not found (coreutils)." >&2; exit 1; }

resolve_image() {
    local arch="$1"
    local img="$2"
    local image=""
    case "$arch" in
        amd64) image="msxcore-live-amd64.img" ;;
        x86) image="msxcore-live-x86.img" ;;
        modern-amd64) image="msxcore-modern-amd64.img" ;;
        *) echo "Unknown variant: $arch" >&2; return 1 ;;
    esac
    if [ -n "$img" ]; then
        if [ ! -f "$img" ]; then echo "Image not found for $arch: $img" >&2; return 1; fi
        echo "$img"; return 0
    fi
    local candidates=(
        "$Here/images/$image"
        "$RepoRoot/images/$image"
        "$RepoRoot/../MSXCore_Artefactos/$image"
        "$Here/$image"
    )
    case "$arch" in
        amd64)
            candidates+=("$RepoRoot/../MSXCore/msxcore-live-amd64.img") ;;
        x86)
            candidates+=("$RepoRoot/../MSXCore_x86/msxcore-live-x86.img") ;;
        modern-amd64)
            candidates+=(
                "$RepoRoot/../MSXCore_Modern/msxcore-modern-amd64.img"
                "$RepoRoot/../MSXCore_Modern/download/msxcore-modern-amd64.img"
            ) ;;
    esac
    local c
    for c in "${candidates[@]}"; do
        if [ -f "$c" ]; then echo "$c"; return 0; fi
    done
    local envname="MSX_IMAGE_${arch^^}"
    envname="${envname//-/_}"
    echo "Image for $arch not found. Pass --image-$arch <path> (or set $envname)." >&2
    echo "Looked in: ${candidates[*]}" >&2
    return 1
}

get_appimagetool() {
    if [ -n "$AppImageTool" ] && [ -x "$AppImageTool" ]; then echo "$AppImageTool"; return 0; fi
    if command -v appimagetool >/dev/null 2>&1; then command -v appimagetool; return 0; fi
    local dir="$BuildRoot/tools/appimagetool"
    local run="$dir/squashfs-root/AppRun"
    if [ ! -x "$run" ]; then
        mkdir -p "$dir"
        local file="$dir/appimagetool-x86_64.AppImage"
        if [ ! -f "$file" ]; then
            command -v curl >/dev/null 2>&1 || { echo "curl not found and appimagetool not installed." >&2; return 1; }
            echo "Downloading appimagetool (continuous)..." >&2
            curl -fsSL --retry 3 -o "$file" \
                "https://github.com/AppImage/appimagetool/releases/download/continuous/appimagetool-x86_64.AppImage" || return 1
            chmod +x "$file"
        fi
        (cd "$dir" && "$file" --appimage-extract >/dev/null) || { echo "Failed to extract appimagetool." >&2; return 1; }
    fi
    echo "$run"
}

get_runtime() {
    if [ -n "${APPIMAGETOOL_RUNTIME_FILE:-}" ] && [ -s "$APPIMAGETOOL_RUNTIME_FILE" ]; then
        echo "$APPIMAGETOOL_RUNTIME_FILE"; return 0
    fi
    local dir="$BuildRoot/tools"
    local rt="$dir/runtime-x86_64"
    if [ ! -s "$rt" ]; then
        mkdir -p "$dir"
        command -v curl >/dev/null 2>&1 || { echo "curl not found and runtime file missing." >&2; return 1; }
        echo "Downloading AppImage runtime (type2-runtime continuous)..." >&2
        curl -fsSL --retry 3 --connect-timeout 20 --max-time 300 -o "$rt.tmp" \
            "https://github.com/AppImage/type2-runtime/releases/download/continuous/runtime-x86_64" || {
                rm -f "$rt.tmp"; echo "Failed to download AppImage runtime." >&2; return 1; }
        mv "$rt.tmp" "$rt"
    fi
    echo "$rt"
}

mkdir -p "$Dist"

for arch in $BuildArchs; do
    case "$arch" in
        amd64) img="$(resolve_image amd64 "$ImageAmd64")" ;;
        x86) img="$(resolve_image x86 "$ImageX86")" ;;
        modern-amd64) img="$(resolve_image modern-amd64 "$ImageModern")" ;;
    esac
    img="$(cd "$(dirname "$img")" && pwd)/$(basename "$img")"
    echo "=============================================================="
    echo "Building MSXCore LinuxStaller ($arch)"
    echo "Image: $img"
    echo "=============================================================="

    Work="$BuildRoot/$arch"
    PubDir="$Work/publish"
    AppDir="$Work/MSXCore-LinuxStaller.AppDir"
    rm -rf "$Work"
    mkdir -p "$Work" "$PubDir"

    echo "Publishing self-contained .NET app (linux-x64, ImageArch=$arch)..."
    "$Dotnet" publish "$Proj/MSXCore.LinuxStaller.csproj" \
        -c Release -r linux-x64 --self-contained true \
        -p:ImageArch="$arch" -p:DebugType=none -p:DebugSymbols=false \
        -o "$PubDir" --nologo

    rm -f "$PubDir"/*.pdb

    LibDir="$AppDir/usr/lib/msxcore-linuxstaller"
    mkdir -p "$LibDir" \
        "$AppDir/usr/share/applications" \
        "$AppDir/usr/share/icons/hicolor/256x256/apps"
    cp -a "$PubDir/." "$LibDir/"

    echo "Appending ISO/EFI slice and MSXCORE-IMG-V1 footer to apphost..."
    python3 "$Here/packaging/append_footer.py" "$LibDir/msxcore-linuxstaller" "$img"

    ln -sf usr/lib/msxcore-linuxstaller/msxcore-linuxstaller "$AppDir/AppRun"
    cp "$Proj/packaging/msxcore-linuxstaller.desktop" "$AppDir/msxcore-linuxstaller.desktop"
    cp "$Proj/packaging/msxcore-linuxstaller.desktop" "$AppDir/usr/share/applications/msxcore-linuxstaller.desktop"
    cp "$Proj/packaging/msxcore-linuxstaller.png" "$AppDir/msxcore-linuxstaller.png"
    cp "$Proj/packaging/msxcore-linuxstaller.png" "$AppDir/usr/share/icons/hicolor/256x256/apps/msxcore-linuxstaller.png"
    chmod 755 "$LibDir/msxcore-linuxstaller"
    chmod -R a+rX "$AppDir"
    chmod 755 "$AppDir" "$LibDir/msxcore-linuxstaller"

    if [ "$SkipAppImage" -eq 1 ]; then
        echo "Skipping AppImage; AppDir ready: $AppDir"
        echo "Run: $AppDir/AppRun --version"
        continue
    fi

    Tool="$(get_appimagetool)"
    Runtime="$(get_runtime)" || exit 1
    Out="$Dist/MSXCore-LinuxStaller-$arch.AppImage"
    rm -f "$Out"
    echo "Building AppImage: $Out"
    ARCH=x86_64 NO_STRIP="${NO_STRIP:-1}" APPIMAGETOOL_RUNTIME_FILE="$Runtime" \
        "$Tool" --no-appstream --runtime-file "$Runtime" "$AppDir" "$Out"
    chmod +x "$Out"
    (cd "$Dist" && sha256sum "$(basename "$Out")" > "$(basename "$Out").sha256")
    echo "Built: $Out ($(stat -c %s "$Out") bytes)"
    cat "$Out.sha256"
done

echo "Done. Artifacts in $Dist"
