# MSXCore WinStaller

Official Windows installers for MSXCore Live, built by GitHub Actions from the official
release images. This repository is the source of truth for the WinStaller tool and for the
CI pipeline that produces `MSXCore-WinStaller-amd64.exe` and `MSXCore-WinStaller-x86.exe`.

Español: [README.es.md](README.es.md)

## What it produces

| Executable | Embedded firmware | Size | SHA-256 sidecar |
|---|---|---:|---|
| `MSXCore-WinStaller-amd64.exe` | `msxcore-live-amd64.img` (MSXCore) | 633,537,600 B | yes |
| `MSXCore-WinStaller-x86.exe` | `msxcore-live-x86.img` (MSXCore_x86) | 532,874,304 B | yes |

Both are 64-bit Windows applications (`requireAdministrator`). The `amd64`/`x86` suffix
identifies the MSXCore firmware that the installer writes to the USB drive, not the
architecture of the Windows executable.

The installer writes the ISO/EFI area of MSXCore Live to a USB drive (internal disks only
after an explicit red warning), rebuilds a fresh FAT32 `MSXMEDIA` partition (1,024 MiB by
default, 128-32,768 MiB custom) with the SYSBIOS tree, and optionally adds an ext2
`persistence` partition at 30% of the remaining space. The Windows system/boot disk can
never be selected or written.

## Repository layout

```text
.github/workflows/build-winstaller.yml   CI: build, verify, artifact, optional release
WinStaller/                              .NET WinForms tool + build.ps1
  src/                                   C# sources
  assets/LEEME.TXT                       bilingual readme copied to MSXMEDIA
  app.ico, app.manifest                  icon and requireAdministrator manifest
assets/sysbios/                          SYSBIOS tree embedded into MSXMEDIA
assets/licenses/RainBIOS-LICENSES.txt    license embedded into MSXMEDIA
```

`WinStaller/build.ps1` requires `assets/sysbios/...` and
`assets/licenses/RainBIOS-LICENSES.txt` at the repository root and a base image passed with
`-ImagePath`.

## How the CI works

Workflow: `.github/workflows/build-winstaller.yml`

1. **select** (`ubuntu-latest`) resolves the image release tag for each architecture
   (`msxcorelive/MSXCore` and `msxcorelive/MSXCore_x86`, latest by default) and builds the
   build matrix.
2. **build** (`windows-latest`, one job per architecture, in parallel):
   downloads `msxcore-live-<arch>.img` from the official release, verifies its SHA-256,
   compiles with the built-in .NET Framework `csc.exe`, appends the ISO/EFI slice plus the
   64-byte footer, verifies the footer and embedded slice, runs the FAT32/ext2 self-tests,
   optionally writes to a temporary 4 GiB VHD and verifies `MSXMEDIA` + `persistence`, and
   uploads `MSXCore-WinStaller-<arch>.exe`, its `.sha256` and `BUILD-INFO-<arch>.txt`.
3. **release** (when publishing) downloads the artifacts and creates the GitHub Release(s)
   with bilingual notes. Manual runs create a **draft**; a `winstaller-v*` tag publishes one
   combined Release; the daily schedule publishes one Release per architecture tagged
   `winstaller-<arch>-<image_tag>`.

### Triggers

- `workflow_dispatch` with inputs:
  - `arch`: `both` (default), `amd64` or `x86`.
  - `image_tag_amd64` / `image_tag_x86`: pin a specific release tag; empty means latest.
  - `run_vhd_test`: run the VHD write test (default `true`).
  - `publish`: create a draft Release with the executables (default `false`).
- Push of a `winstaller-v*` tag: builds both architectures and publishes the Release.
- `schedule` (daily at 03:00 UTC): reads the latest official release of `MSXCore` and
  `MSXCore_x86` and builds only the architectures whose per-architecture Release
  `winstaller-amd64-<image_tag>` / `winstaller-x86-<image_tag>` does not exist yet. If
  both already exist, no build is run. The VHD test runs by default.

### Daily synchronization with the image repositories

`msxcorelive/MSXCore` and `msxcorelive/MSXCore_x86` each have a
`.github/workflows/sync-winstaller.yml` workflow that runs daily at 05:00 UTC (and can be
started manually). It reads the published Releases of this repository and copies
`MSXCore-WinStaller-<arch>.exe`, its `.sha256` and `BUILD-INFO-<arch>.txt` to the release of
the matching image tag (`live-*`) in its own repository, **only when the asset does not
already exist there**. It uses each repository's own `GITHUB_TOKEN` (public repository
reads plus writes in the same repository), so no PAT or GitHub App is required.

### Running it

```powershell
# Manual build without publishing (artifacts only)
gh workflow run build-winstaller.yml -f arch=both -f run_vhd_test=true -f publish=false

# Manual build pinned to specific image releases
gh workflow run build-winstaller.yml -f arch=both `
  -f image_tag_amd64=v1.4.2 -f image_tag_x86=v1.4.1

# Official release
git tag winstaller-v1.0.0
git push origin winstaller-v1.0.0
```

## Building locally (optional)

Requires Windows x64 with .NET Framework 4.8 and a base image:

```powershell
cd WinStaller
powershell -NoProfile -ExecutionPolicy Bypass -File .\build.ps1 -Arch amd64 `
  -ImagePath D:\images\msxcore-live-amd64.img
```

See [WinStaller/README.md](WinStaller/README.md) for the full build, CLI and testing
details.

## Notes

- Images are never stored in this repository: every build downloads them from the official
  releases and verifies their checksums.
- Each run stores ~1.27 GiB of artifacts (30-day retention) and each Release holds ~1.27 GiB
  of assets; GitHub's per-asset limit is 2 GiB, so both executables fit.
- The executables are not Authenticode-signed yet, so SmartScreen may warn on first run.
