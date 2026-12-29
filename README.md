# MSXCore Installers (WinStaller + LinuxStaller)

Official installers for MSXCore Live, built by GitHub Actions from the official release
images. This repository is the source of truth for both tools and for the CI pipelines:

- **WinStaller** (Windows): `MSXCore-WinStaller-amd64.exe`, `MSXCore-WinStaller-x86.exe`
  and `MSXCore-WinStaller-modern-amd64.exe`.
- **LinuxStaller** (Linux): `MSXCore-LinuxStaller-amd64.AppImage`,
  `MSXCore-LinuxStaller-x86.AppImage` and `MSXCore-LinuxStaller-modern-amd64.AppImage`.

Español: [README.es.md](README.es.md)

## Tools and outputs

### WinStaller (Windows)

| Executable | Embedded firmware | Size | SHA-256 sidecar |
|---|---|---:|---|
| `MSXCore-WinStaller-amd64.exe` | `msxcore-live-amd64.img` (MSXCore) | 633,537,600 B | yes |
| `MSXCore-WinStaller-x86.exe` | `msxcore-live-x86.img` (MSXCore_x86) | 532,874,304 B | yes |
| `MSXCore-WinStaller-modern-amd64.exe` | `msxcore-modern-amd64.img` (MSXCore_Modern) | see Release | yes |

All are 64-bit Windows applications (`requireAdministrator`). The `amd64`/`x86`/
`modern-amd64` suffix identifies the MSXCore firmware that the installer writes to the
USB drive, not the architecture of the Windows executable. Details: [WinStaller/README.md](WinStaller/README.md).

### LinuxStaller (Linux)

| AppImage | Embedded firmware | Host runtime | Size |
|---|---|---|---:|
| `MSXCore-LinuxStaller-amd64.AppImage` | `msxcore-live-amd64.img` (MSXCore) | x86_64 | 664,521,208 B |
| `MSXCore-LinuxStaller-x86.AppImage` | `msxcore-live-x86.img` (MSXCore_x86) | x86_64 | 738,310,648 B |
| `MSXCore-LinuxStaller-modern-amd64.AppImage` | `msxcore-modern-amd64.img` (MSXCore_Modern) | x86_64 | see Release |

All are self-contained portable AppImages (no .NET installation required). The
`amd64`/`x86`/`modern-amd64` suffix again identifies the firmware; .NET 8 has no 32-bit
Linux runtime, so the `x86` package is the same x86_64 host with the x86 firmware embedded. Exact sizes and SHA-256 hashes are
recorded in each Release. Details: [LinuxStaller/README.md](LinuxStaller/README.md).

### Shared behavior

Both installers write the ISO/EFI area of MSXCore Live to a USB drive (internal disks only
after an explicit red warning), rebuild a fresh FAT32 `MSXMEDIA` partition (1,024 MiB by
default, 128-32,768 MiB custom) with the MSXMEDIA tree (`ROM`, `CAS`, `DSK`, `UTILES`,
`SYSBIOS` with `machines/`, `extensions/`, `systemroms/` and its single bilingual
`README.TXT`, `LOCALDISK`, `README.TXT` and `LEEME.TXT`), and optionally add an ext2
`msxpersistence` partition at 30% of the remaining space. The system/boot disk can never be
selected or written. On Linux the GUI never runs as root: physical writes elevate through
`pkexec` (or show the exact `sudo` command if polkit is unavailable).

> **USB speed:** to use persistence efficiently, prefer a high-speed USB device
> (USB 3 or higher). Without persistence, any USB device can be used.

## Repository layout

```text
.github/workflows/build-winstaller.yml    CI: build, verify, artifact, optional release (Windows)
.github/workflows/build-linuxstaller.yml  CI: build, verify, artifact, optional release (Linux)
WinStaller/                               .NET WinForms tool + build.ps1
  src/                                    C# sources
  app.ico, app.manifest                   icon and requireAdministrator manifest
LinuxStaller/                             .NET 8 + Avalonia AppImage tool + build.sh
  MSXCore.LinuxStaller.csproj             self-contained linux-x64 project
  src/                                    C# sources (CLI, Avalonia GUI, Linux disk backend)
  packaging/                              append_footer.py, .desktop and PNG icon
assets/msxmedia/                          shared README.TXT and LEEME.TXT copied to MSXMEDIA
assets/sysbios/                           shared SYSBIOS tree (bilingual README + RainBIOS)
assets/licenses/RainBIOS-LICENSES.txt     shared license embedded into MSXMEDIA
```

Both build scripts require `assets/msxmedia/...`, `assets/sysbios/...` and
`assets/licenses/RainBIOS-LICENSES.txt` at the repository root.
`WinStaller/build.ps1` takes the base image with `-ImagePath` (variants `amd64`, `x86`
and `modern-amd64`); `LinuxStaller/build.sh` takes `--image-amd64`, `--image-x86` and
`--image-modern-amd64`.

## How the CI works

### WinStaller workflow

Workflow: `.github/workflows/build-winstaller.yml`

1. **select** (`ubuntu-latest`) resolves the image release tag for each architecture
   (`msxcorelive/MSXCore`, `msxcorelive/MSXCore_x86` and `msxcorelive/MSXCore_Modern`,
   latest by default) and builds the build matrix. `modern-amd64` selects
   `msxcore-modern-amd64.img` from `MSXCore_Modern`; `all` builds `amd64`, `x86` and
   `modern-amd64`.
2. **build** (`windows-latest`, one job per architecture, in parallel):
   downloads `msxcore-live-<arch>.img` from the official release, verifies its SHA-256,
   compiles with the built-in .NET Framework `csc.exe`, appends the ISO/EFI slice plus the
   64-byte footer, verifies the footer and embedded slice, runs the FAT32/ext2 self-tests,
   optionally writes to a temporary 4 GiB VHD and verifies `MSXMEDIA` + `msxpersistence`, and
   uploads `MSXCore-WinStaller-<arch>.exe`, its `.sha256` and `BUILD-INFO-<arch>.txt`
   as workflow artifacts (the build info is not published to the release).
3. **release** (when publishing) downloads the artifacts and updates the shared
   consolidated MSXCore Installers release (`installers-YYYYMMDD-HHMMSS`) through
   `.github/scripts/publish-installers.sh`, which also writes the short release note.

### LinuxStaller workflow

Workflow: `.github/workflows/build-linuxstaller.yml`

1. **select** (`ubuntu-latest`) resolves the image release tag for each architecture exactly
   like WinStaller and builds the build matrix.
2. **build** (`ubuntu-latest`, one job per architecture, in parallel):
   sets up the .NET 8 SDK, downloads `msxcore-live-<arch>.img` from the official release and
   verifies its SHA-256, runs `LinuxStaller/build.sh` to publish the self-contained app,
   append the ISO/EFI slice + footer and pack the AppImage, verifies the `MSXCORE-IMG-V1`
   footer and embedded slice, runs the CLI smoke tests (`--version`, `--selftest-fat32`,
   `--selftest-ext2`), optionally writes the complete layout to a temporary 2 GiB loop
   device and verifies `MSXMEDIA` + `msxpersistence` with `fsck.vfat`/`e2fsck`, and uploads
   `MSXCore-LinuxStaller-<arch>.AppImage`, its `.sha256` and
   `BUILD-INFO-linuxstaller-<arch>.txt` as workflow artifacts (the build info is not
   published to the release).
3. **release** (when publishing) downloads the artifacts and updates the same shared
   consolidated MSXCore Installers release (`installers-YYYYMMDD-HHMMSS`) through
   `.github/scripts/publish-installers.sh`, which also writes the short release note.

### Consolidated releases

All current WinStaller and LinuxStaller assets (`amd64`, `x86` and `modern-amd64`, with
their `.sha256` sidecars) live together in a single published release tagged
`installers-YYYYMMDD-HHMMSS`. The `BUILD-INFO-*.txt` files stay in the workflow artifacts
and are not included in the release. The release jobs of both workflows use the shared
`publish-installers` concurrency group and apply the same rule:

- A **new release** is created only when the latest official image releases of
  `MSXCore` (amd64), `MSXCore_x86` (x86) and `MSXCore_Modern` (modern-amd64) are all
  less than 24 hours apart and the complete set of six installers is available for those
  image tags.
- If only one or two projects changed (or the three releases are not within 24 hours of
  each other), the **latest** `installers-*` release is updated in place: changed assets
  are replaced and any missing current assets are added from the other published release.
- Release notes are a single short bilingual paragraph with the source image tags, plus a
  hidden HTML comment block mapping each installer to its source image tag.

### Triggers

- `build-winstaller.yml`:
  - `workflow_dispatch` inputs `arch` (`both`, `all`, `amd64`, `x86`, `modern-amd64`),
    `image_tag_amd64`, `image_tag_x86`, `image_tag_modern`, `run_vhd_test`, `publish`.
  - Push of a `winstaller-v*` tag.
  - Daily schedule at **03:00 UTC**: checks all three variants (`amd64`, `x86`,
    `modern-amd64`) and builds only those whose recorded image tag in the latest
    `installers-*` release metadata does not match the current image tag yet.
- `build-linuxstaller.yml`:
  - `workflow_dispatch` inputs `arch` (`both`, `all`, `amd64`, `x86`, `modern-amd64`),
    `image_tag_amd64`, `image_tag_x86`, `image_tag_modern`, `run_write_test`, `publish`.
  - Push of a `linuxstaller-v*` tag.
  - Daily schedule at **03:30 UTC**: checks all three variants (`amd64`, `x86`,
    `modern-amd64`) and builds only those whose recorded image tag in the latest
    `installers-*` release metadata does not match the current image tag yet.

### Daily synchronization with the image repositories

`msxcorelive/MSXCore`, `msxcorelive/MSXCore_x86` and
`msxcorelive/MSXCore_Modern` each have the same two synchronization workflows. They read
the published `installers-*` Releases of this repository, resolve the source image tag
from the release metadata block and copy the installer assets into the Release of that
image tag in their own repository (`live-*` for classic/x86, `modern-*` for
MSXCore_Modern), **only when the asset does not already exist there**:

- `.github/workflows/sync-winstaller.yml` runs daily at 05:00 UTC and copies
  `MSXCore-WinStaller-<variant>.exe` and its `.sha256` (`<variant>` is `amd64`, `x86` or
  `modern-amd64`).
- `.github/workflows/sync-linuxstaller.yml` runs daily at 05:15 UTC and copies
  `MSXCore-LinuxStaller-<variant>.AppImage` and its `.AppImage.sha256`.

`BUILD-INFO-*.txt` files are not published and are not synchronized. Both workflows use
each repository's own `GITHUB_TOKEN`, so no PAT or GitHub App is required, and both can
also be started manually from the Actions tab.

### Running it

```bash
# Manual WinStaller build without publishing (artifacts only)
gh workflow run build-winstaller.yml -f arch=both -f run_vhd_test=true -f publish=false

# Manual LinuxStaller build without publishing (artifacts only)
gh workflow run build-linuxstaller.yml -f arch=both -f run_write_test=true -f publish=false

# Manual modern-amd64 build (MSXCore_Modern)
gh workflow run build-winstaller.yml -f arch=modern-amd64 -f run_vhd_test=true -f publish=false
gh workflow run build-linuxstaller.yml -f arch=modern-amd64 -f run_write_test=true -f publish=false

# Manual builds pinned to specific image releases
gh workflow run build-winstaller.yml -f arch=all -f image_tag_amd64=v1.4.2 -f image_tag_x86=v1.4.1 -f image_tag_modern=modern-20261222
gh workflow run build-linuxstaller.yml -f arch=all -f image_tag_amd64=v1.4.2 -f image_tag_x86=v1.4.1 -f image_tag_modern=modern-20261222

# Manual build that publishes to the shared consolidated release
gh workflow run build-winstaller.yml -f arch=all -f publish=true
gh workflow run build-linuxstaller.yml -f arch=all -f publish=true

# Official releases (push tags)
git tag winstaller-v1.0.0 && git push origin winstaller-v1.0.0
git tag linuxstaller-v1.0.0 && git push origin linuxstaller-v1.0.0
```

## Building locally (optional)

WinStaller requires Windows x64 with .NET Framework 4.8 and a base image:

```powershell
cd WinStaller
powershell -NoProfile -ExecutionPolicy Bypass -File .\build.ps1 -Arch amd64 `
  -ImagePath D:\images\msxcore-live-amd64.img
powershell -NoProfile -ExecutionPolicy Bypass -File .\build.ps1 -Arch modern-amd64 `
  -ImagePath D:\images\msxcore-modern-amd64.img
```

LinuxStaller requires a Linux build host with the .NET 8 SDK, `python3`, `curl` and
`sha256sum` (`appimagetool` and the AppImage runtime are fetched with `curl` if missing),
plus local base images:

```bash
cd LinuxStaller
./build.sh --arch all \
  --image-amd64 /path/to/msxcore-live-amd64.img \
  --image-x86   /path/to/msxcore-live-x86.img \
  --image-modern-amd64 /path/to/msxcore-modern-amd64.img
```

See [WinStaller/README.md](WinStaller/README.md) and
[LinuxStaller/README.md](LinuxStaller/README.md) for full build, CLI and testing details.

## Notes

- Images are never stored in this repository: every build downloads them from the official
  releases and verifies their checksums.
- Each WinStaller run stores ~1.27 GiB of artifacts (30-day retention) and each LinuxStaller
  run stores ~1.37 GiB; GitHub's per-asset limit is 2 GiB, so every installer fits.
- The executables are not Authenticode-signed yet, so SmartScreen may warn on first run. The
  AppImages are not GPG-signed either; verify the SHA-256 sidecars.
