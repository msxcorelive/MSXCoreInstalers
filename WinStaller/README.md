# MSXCore WinStaller

MSXCore WinStaller is a single-file Windows GUI tool that writes the MSXCore Live ISO/EFI
area to a USB drive (or, only after an explicit warning, an internal disk), builds a fresh
FAT32 `MSXMEDIA` partition (1,024 MiB by default or a custom size) and optionally adds an
ext2 `msxpersistence` partition. It is built in three variants: `-amd64` embeds the official
`msxcore-live-amd64.img`, `-x86` embeds `msxcore-live-x86.img` and `-modern-amd64`
embeds `msxcore-modern-amd64.img` (MSXCore_Modern). All executables run on 64-bit
Windows; the suffix identifies the MSXCore firmware they write.

Everything needed at runtime is inside the selected `dist\MSXCore-WinStaller-<arch>.exe`
(~604 MiB for amd64, ~607 MiB for x86, ~833 MiB for modern-amd64): the .NET WinForms
application, the HDD-with-arrow
application icon and the matching ISO/EFI slice embedded at the end of the executable. The
original 1 GiB FAT32 `MSXMEDIA` partition (which holds only ~56 KB of real files, mostly
empty space) is not embedded; `MSXMEDIA` is generated on the target disk by the built-in C#
FAT32 builder. It does not download anything from the network, does not require
Python/PowerShell modules or WSL, and uses only built-in Windows APIs/tools (WMI Storage
classes and, for assigning the drive letter, the built-in PowerShell Storage module).

> **WARNING: DESTRUCTIVE TOOL.** Writing erases the partition table and the first
> ~604 MiB (amd64), ~607 MiB (x86) or ~833 MiB (modern-amd64) plus the MSXMEDIA/persistence areas of the selected
> disk. All data on the target disk is lost. A USB drive is always treated as removable;
> internal disks are disabled by default and require enabling an explicit red warning
> checkbox. The Windows system/boot disk is never selectable or writable.

Spanish documentation: [README.es.md](README.es.md).

## Usage (GUI)

1. Connect the target USB drive (a 30 GB USB drive has been used for physical tests).
2. Run `dist\MSXCore-WinStaller-amd64.exe`, `dist\MSXCore-WinStaller-x86.exe` or
   `dist\MSXCore-WinStaller-modern-amd64.exe`, matching the official MSXCore edition you
   want to write. It requires administrator rights
   (UAC prompt) because it locks/dismounts volumes and writes directly to
   `\\.\PhysicalDriveN`.
3. Select the target disk in the list:
   - **Disk**: physical disk number (Windows Disk Management numbering).
   - **Model / device**: model/friendly name.
   - **Size**: capacity.
   - **Type / bus**: USB/internal, bus type and MBR/GPT.
   - **Drive letters / labels**: mounted volumes on that disk, filesystem and size.
4. `MSXMEDIA` options:
   - **Unchecked (default)**: builds the default 1,024 MiB `MSXMEDIA` FAT32 partition with
     the bundled tree (the same contents as the original image, regenerated instead of
     copied).
   - **Custom MSXMEDIA partition size**: builds a fresh FAT32 partition of the chosen size
     (128-32768 MiB) with the bundled tree: `ROM`, `CAS`, `DSK`, `UTILES`, `SYSBIOS`
     (`machines/RainBIOS_MSX1.xml`, `extensions/`, `systemroms/rainbios_msx1.rom`,
     `README.TXT` bilingual and `RainBIOS-LICENSES.txt`), `LOCALDISK`, and root
     `README.TXT` and `LEEME.TXT`.
5. **Persistent system** checkbox: adds an ext2 partition labelled `msxpersistence` sized to
   `floor(30% of the space left after MSXMEDIA, in MiB)`. Minimum 64 MiB, which requires
   about 214 MiB free after `MSXMEDIA`. It contains `/persistence.conf` with `/ union`.
   The partition uses standard Linux type `0x83` and MBR boot flag `0x00`; Windows does
   not mount ext2, so only `MSXMEDIA` receives a drive letter, while its ext2 contents are
   untouched for Linux / MSXCore. For efficient use of persistence, prefer a high-speed USB
   device (USB 3 or higher); without persistence any USB device can be used.
6. Check the **Layout preview** for the exact sectors/sizes and any planner error.
7. Press **START**, confirm the destructive warning (twice for an internal disk), wait for
   completion, then use **Open MSXMEDIA** or the drive letter shown in the status bar.

While writing, the tool:

1. refuses system/boot, read-only or offline disks (and internal disks unless allowed);
2. locks/dismounts the volumes belonging to the target disk (close Explorer/antivirus
   windows that hold files on the target if locking fails);
3. opens `\\.\PhysicalDriveN`, verifies its real size and computes the plan against it;
4. writes the patched MBR, the ISO/EFI area (bytes 512..end of the embedded slice), the
   freshly generated FAT32 `MSXMEDIA` partition and, optionally, the ext2 `msxpersistence`
   partition; flushes the write cache and requests `IOCTL_DISK_UPDATE_PROPERTIES`;
5. refreshes Windows storage, assigns a free drive letter (D:..Z:) to the `MSXMEDIA`
   partition (with a `diskpart rescan` fallback), clears any stray Windows access path on
   the persistence partition when present, waits for the volume to mount and notifies
   Explorer.

## Disk layout

The two official builds embed these ISO/EFI slices:

| Build | Embedded image | ISO/EFI slice | `MSXMEDIA` start | Default `MSXMEDIA` | Final `.exe` |
|---|---|---|---|---|---|
| amd64 | `msxcore-live-amd64.img` | 633,339,904 B (604 MiB) | sector 1,236,992 | 1,024 MiB | 633,537,600 B |
| x86 | `msxcore-live-x86.img` | 636,485,632 B (607 MiB) | sector 1,243,136 | 1,024 MiB | 636,683,328 B |
| modern-amd64 | `msxcore-modern-amd64.img` | read from image MBR (873,463,808 B / 833 MiB for the current image) | read from image MBR (sector 1,705,984) | 1,024 MiB | core + slice + footer (see Release) |

Embedded slice SHA-256:

- amd64: `7da527ecacbfaccbc48016a6b8ecfeb4e8b9bafe628c518961f173fe156dd4e7` (full
  `msxcore-live-amd64.img` SHA-256
  `d6845c88e944601c021d303dd6735a971b94af34bb8ac78a6af7852794a7a949`).
- x86: `d1d4e40508a0201cf4ced0c70645f78a517bc90f6f3423669d5f69b5616f20d1` (full
  `msxcore-live-x86.img` SHA-256
  `f63f26d9587fc0975b7334b6856cca13345e56990e0db198a575baf3d46daa96`).
- modern-amd64: slice and image SHA-256 are recorded in the workflow artifact
  `BUILD-INFO-modern-amd64.txt`; the slice and MSXMEDIA geometry are read from the image
  MBR.

| MBR slot | Contents | Start | Size | Type |
|---|---|---|---|---|
| 1 | MSXCore Live ISO area | sector 64 (32 KiB) | slice minus 32 KiB: 1,236,928 sectors (amd64) or 1,243,072 sectors (x86) | `0x00` bootable |
| 2 | EFI system partition | sector 540 (270 KiB) | 1,280 sectors (640 KiB) amd64, 832 sectors (416 KiB) x86 | `0xEF` |
| 3 | `MSXMEDIA` FAT32 | end of ISO/EFI area: sector 1,236,992 (amd64) or 1,243,136 (x86) | default 1,024 MiB, or custom 128-32,768 MiB | `0x0C` |
| 4 | `msxpersistence` ext2 (optional) | right after MSXMEDIA | 30% of remaining space (MiB, rounded down) | `0x83` |

The embedded ISO/EFI area is the first 604 MiB (amd64), 607 MiB (x86) or ~833 MiB
(modern-amd64) of the matching official `.img`. Partition 3 in each image MBR defines the default 1,024 MiB `MSXMEDIA`
size; the FAT32 and ext2 filesystems are generated internally by C# code (no `mkfs`,
`diskpart format`, WSL or locale-dependent tools). MBR filesystem types use the standard
values above and are recognised by Linux and Windows.

## Build

Requirements on the build machine:

- Windows x64 with .NET Framework 4.8 (`csc.exe` in
  `%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\`).
- This repository layout (or override the image path):
  - `WinStaller\` (this folder)
  - `assets\msxmedia\README.TXT` / `LEEME.TXT`, `assets\sysbios\...` and
    `assets\licenses\RainBIOS-LICENSES.txt`
  - base image: pass `-ImagePath <file>`; the GitHub Actions workflow downloads
    `msxcore-live-<arch>.img` from the official release into a temporary folder and
    passes that path explicitly (no local image copy is required).

Build the final single-file executables (with `requireAdministrator` manifest):

```powershell
cd C:\MSX-Proyects\MSXCore_Dinamic\WinStaller
powershell -NoProfile -ExecutionPolicy Bypass -File .\build.ps1 -Arch amd64
powershell -NoProfile -ExecutionPolicy Bypass -File .\build.ps1 -Arch x86
powershell -NoProfile -ExecutionPolicy Bypass -File .\build.ps1 -Arch modern-amd64
```

`build.cmd` defaults to amd64; use `build.cmd -Arch x86` for the 32-bit firmware variant or
`build.cmd -Arch modern-amd64` for MSXCore_Modern. Output:

- `build\MSXCore-WinStaller-amd64.core.exe` - managed application + resources + icon only
- `dist\MSXCore-WinStaller-amd64.exe` - core + amd64 ISO/EFI slice + footer (~604 MiB)
- `dist\MSXCore-WinStaller-amd64.exe.sha256`
- `build\MSXCore-WinStaller-x86.core.exe`
- `dist\MSXCore-WinStaller-x86.exe` - core + x86 ISO/EFI slice + footer (~607 MiB)
- `dist\MSXCore-WinStaller-x86.exe.sha256`
- `build\MSXCore-WinStaller-modern-amd64.core.exe`
- `dist\MSXCore-WinStaller-modern-amd64.exe` - core + modern-amd64 ISO/EFI slice + footer (~833 MiB)
- `dist\MSXCore-WinStaller-modern-amd64.exe.sha256`

Options:

```powershell
.\build.ps1 -Arch auto                  # infer from -ImagePath, otherwise amd64
.\build.ps1 -Arch x86                    # official x86 image + x86 build
.\build.ps1 -Arch modern-amd64           # official msxcore-modern-amd64.img + modern build
.\build.ps1 -CoreOnly                   # compile only (no image copy, fast iteration)
.\build.ps1 -AsInvoker                  # dev build without elevation; writes build\MSXCore-WinStaller-<arch>.dev.exe
.\build.ps1 -ImagePath D:\path\msxcore-live-x86.img
```

The application icon is `WinStaller\app.ico` (HDD with an inward/down arrow, multi-size
16-256 px) and is compiled into the core with `/win32icon:` and assigned to the main window.
`build.ps1` extracts only the ISO/EFI slice (up to the sector where MBR partition 3 starts)
from the base `.img` and embeds that slice.

The footer is 64 bytes appended after the embedded slice:

- bytes 0..15: magic `MSXCORE-IMG-V1\0\0`
- bytes 16..23: slice offset in the executable (int64)
- bytes 24..31: slice size (int64, 633,339,904 B amd64 / 636,485,632 B x86)
- bytes 32..63: SHA-256 of the embedded ISO/EFI slice (32 bytes)

`EmbeddedImageSource` validates the magic and bounds and exposes the matching architecture
(`amd64`, `x86` or `modern-amd64`) in the GUI title and layout preview; the rest of the layout (ISO/EFI start
and default 1,024 MiB `MSXMEDIA` size) is read from the slice MBR.

`build\` and `dist\` are ignored by `WinStaller\.gitignore`. The modern-amd64 variant uses
`msxcore-modern-amd64.img` from MSXCore_Modern; `build.ps1 -Arch modern-amd64` also looks
for `..\MSXCore_Modern\msxcore-modern-amd64.img` and
`..\MSXCore_Modern\download\msxcore-modern-amd64.img` when `-ImagePath` is omitted.

## Developer command line

The same executable can run diagnostics/tests (these modes print to the attached console;
for the final `requireAdministrator` exe, run from an elevated console):

```text
MSXCore-WinStaller-<arch>.exe --help
MSXCore-WinStaller-<arch>.exe --version
MSXCore-WinStaller-<arch>.exe --list-disks
MSXCore-WinStaller-<arch>.exe --selftest-fat32 <file> <MiB>
MSXCore-WinStaller-<arch>.exe --selftest-ext2  <file> <MiB>
MSXCore-WinStaller-<arch>.exe --write-file <out.img> <diskMiB> [--msx-mib N] [--persist]
MSXCore-WinStaller-<arch>.exe --write-disk <N> [--msx-mib N] [--persist] [--allow-internal]
```

- `--selftest-fat32` / `--selftest-ext2` write standalone filesystem images; useful with
  `fsck.fat`, `mdir`, `mtype`, `e2fsck`, `debugfs` in WSL/Linux.
- `--write-file` exercises the full layout writer (MBR, ISO slice copy, FAT32 rebuild, ext2)
  on an ordinary `.img` file without touching a physical disk.
- `--write-disk` is the destructive physical path used by the GUI; it requires elevation
  for real disks, refuses internal disks unless `--allow-internal` is passed, and always
  refuses the system/boot disk. Never point it at the disk holding Windows.

A development build without elevation can be produced with
`.\build.ps1 -AsInvoker`; it creates `build\MSXCore-WinStaller-<arch>.dev.exe` with the image
embedded and can be used for `--selftest-*`, `--write-file`, `--list-disks` and
`--write-disk` (run from an elevated console for physical writes).

## Testing notes

Validated during development on Windows with WSL tools:

- FAT32 selftests (`--selftest-fat32`, 128-2048 MiB): `fsck.fat -n` clean; `mdir`/`mtype`
  trees and hashes match bundled assets; `README.TXT` and `LEEME.TXT` verified; cluster-size
  transitions tested.
- ext2 selftests (`--selftest-ext2`, 64-2048 MiB): `e2fsck -fn` clean; `debugfs` shows
  label `msxpersistence` and `/persistence.conf` = `/ union`.
- Full `--write-file` layouts: MBR via `sfdisk -d`; ISO/EFI slice compared byte-for-byte
  with the first 633,339,904 B (amd64) or 636,485,632 B (x86) of the matching official
  image; extracted `MSXMEDIA` FAT32 checked with `fsck.fat`/`mdir`/`mtype` and hashes;
  default 1,024 MiB layouts and custom 128 MiB + ext2 persistence layouts (`e2fsck -fn`,
  `/persistence.conf` = `/ union`, MBR slot 4 type `0x83` with standard boot flag `0x00`)
  verified.
- QEMU boot checks with MSXCore Live: amd64 default and custom 128 MiB + persistence images,
  plus the x86 default image, are detected by udev and mounted at `/home/msx/msx-media`
  (`SYSBIOS: maquinas y ROMs de MSXMEDIA enlazadas`). Regression fixed: a non-standard
  `0x10` MBR boot flag on slot 4 made Linux reject the partition table.
- Real USB drive (Disk 1, 30,000 MiB, USB, non-system):
  - earlier builds: custom 128 MiB `MSXMEDIA`, no persistence; custom 28,976 MiB
    `MSXMEDIA` (`spc=32`) + 126 MiB ext2 persistence (`e2fsck` clean,
    `/persistence.conf` verified); elevated GUI end-to-end run (selected Disk 1, custom
    2,048 MiB `MSXMEDIA`, pressed START and confirmed; drive `D:` was assigned and its
    files matched the bundled hashes);
  - final arch-specific executables, both `MSXCore-WinStaller-amd64.exe` and
    `MSXCore-WinStaller-x86.exe`:
    - default 1,024 MiB `MSXMEDIA` rebuilt as FAT32 (drive `D:` assigned; all bundled file
      hashes and `README.TXT`/`LEEME.TXT` verified);
    - custom 128 MiB `MSXMEDIA` + ext2 `msxpersistence` (MBR slot 4 type `0x83` with standard
      boot flag `0x00`, no drive letter assigned to persistence; drive `D:` files and
      hashes verified);
  - elevated GUI smoke tests for both final executables: titles `MSXCore WinStaller
    (amd64)` and `MSXCore WinStaller (x86)`, HDD/arrow icon, labels and layout preview
    passed.
  The Windows system disk is never touched by tests.

## Safety and limitations

- Windows x64 only. Requires administrator rights for real writes.
- MBR layout only; existing GPT disks are overwritten with the MBR layout.
- FAT32 `MSXMEDIA` is limited to 32,768 MiB (planner range 128-32,768 MiB).
- Free space after `MSXMEDIA` must be at least ~214 MiB when persistence is enabled;
  persistence size is rounded down to whole MiB and is at least 64 MiB.
- If a volume cannot be locked, close any program/window using the target drive and retry.
- Some USB bridges/card readers do not support raw volume locking; if Windows denies
  access, close Explorer windows or reconnect the drive. Never disconnect the drive while
  writing.
- Internal disks can be enabled only through the explicit warning checkbox; system/boot
  disks remain blocked by WMI flags and additional checks.
- MSXCore Live firmware assets embedded in `SYSBIOS` keep their licenses; see
  `assets\licenses\RainBIOS-LICENSES.txt` in the repository.
