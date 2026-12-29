# MSXCore LinuxStaller

Linux variant of [MSXCore WinStaller](../WinStaller/README.md) that writes **MSXCore**
firmware (MSXCore, MSXCore_x86 or MSXCore_Modern) to a USB drive or disk. It is packaged as a self-contained portable **AppImage** with the
ISO/EFI slice embedded, and shares the same layout engine as the Windows edition.

Part of the **MSXCoreInstalers** repository: both WinStaller and LinuxStaller live side by
side, share the `assets/` tree at the repository root, and are built by GitHub Actions from
the official MSXCore images.

## Features (parity with WinStaller)

- **BIOS + UEFI**: copies the ISO/EFI area (partitions 1 and 2 described by the image MBR)
  from the embedded image and writes a fresh partition table.
- **MSXMEDIA (FAT32)** rebuilt at install time with the bundled tree
  (`ROM/`, `CAS/`, `DSK/`, `UTILES/`, `SYSBIOS/` with `machines/`, `extensions/`,
  `systemroms/`, single bilingual `README.TXT` and the RainBIOS MSX1 example,
  `LOCALDISK/`, and root `README.TXT` / `LEEME.TXT`).
- **Default or custom MSXMEDIA size**: default comes from the image MBR (1024 MiB);
  custom range is 128–32768 MiB.
- **Optional persistence**: ext2 partition labelled `msxpersistence`, sized to 30% of the
  space left after MSXMEDIA (rounded down to MiB, minimum 64 MiB), containing
  `/persistence.conf` with `/ union`. For efficient use of persistence, prefer a high-speed
  USB device (USB 3 or higher); without persistence any USB device can be used.
- **Disk selection** with 3-second hotplug polling, refresh, model/size/bus/partition
  columns, and read-only/offline filtering.
- **System/boot disk protection**: any disk backing `/`, `/usr`, `/boot`, `/boot/efi`
  or active swap is always blocked and can never be selected or written, even with
  internal disks enabled.
- **Internal disks**: disabled by default. Enabling them requires a warning confirmation;
  writing to one requires the normal destructive confirmation plus a second final
  confirmation. Removable USB/SD/MMC devices are enabled by default.
- **Progress, status, log and Cancel** (the GUI cancels through a request file polled by
  the elevated helper; the CLI cancels through `--cancel-file`).
- **Two destructive confirmations** (plus final confirmation for internal disks) in the GUI;
  CLI requires `--allow-internal` for non-removable disks.
- **Automatic device preparation** before writing: mounted partitions of the target disk
  are unmounted and active swap on the disk is disabled. The device is opened exclusively
  (`O_RDWR | O_EXCL`), written with staged `pwrite` + `fsync`, then the kernel partition
  table is refreshed (`BLKRRPART`).
- **MSXMEDIA mount**: after writing, the GUI asks the helper to mount the FAT32 partition
  at `/run/media/<user>/MSXMEDIA` (owned by the requesting uid/gid) and offers
  **Open MSXMEDIA** (`xdg-open`).
- **Safe elevation**: the GUI never runs as root. It runs the CLI helper through `pkexec`
  with the same executable (the AppImage file) and passes `DISPLAY`, `WAYLAND_DISPLAY`,
  `XAUTHORITY`, `XDG_RUNTIME_DIR` and session variables through `env`. If `pkexec` is not
  available, a dialog shows the exact `sudo` command to run in a terminal.

## Variants

| AppImage | Embedded firmware | Host runtime |
|---|---|---|
| `MSXCore-LinuxStaller-amd64.AppImage` | `msxcore-live-amd64.img` | x86_64 |
| `MSXCore-LinuxStaller-x86.AppImage` | `msxcore-live-x86.img` | x86_64 |
| `MSXCore-LinuxStaller-modern-amd64.AppImage` | `msxcore-modern-amd64.img` (MSXCore_Modern) | x86_64 |

- Both packages are fully self-contained: .NET 8 runtime, Avalonia UI, SkiaSharp and the
  embedded ISO/EFI slice are inside the AppImage. No .NET installation is needed.
- **Note on `x86`**: .NET 8 does not ship a 32-bit Linux runtime, so the `x86` package is
  the same x86_64 host executable with the **x86 MSXCore firmware** embedded. It is meant
  for installing the x86 system image from any 64-bit Linux desktop.
- The embedded data uses the same `MSXCORE-IMG-V1` footer format as the Windows build:
  `[apphost][ISO/EFI slice][64-byte footer: magic, offset u64, size u64, SHA-256]`.
- `InvariantGlobalization` is enabled, so ICU is not required.

### Runtime requirements

- x86_64 Linux with an X11 or Wayland desktop (standard desktop libraries such as
  `libX11`, `libfontconfig`, `libfreetype`, `libICE`, `libSM`).
- FUSE 2 (`libfuse.so.2`) for direct AppImage execution. On distributions without FUSE 2,
  run the AppImage with `--appimage-extract-and-run` (or pass `--appimage-extract-and-run`
  as the first argument); no installation or root is required for that mode.
- For physical disk writes: root privileges (the GUI requests them with `pkexec`, standard
  polkit; the CLI must be run with `sudo`).

## Usage

```bash
chmod +x MSXCore-LinuxStaller-amd64.AppImage
./MSXCore-LinuxStaller-amd64.AppImage                # GUI
./MSXCore-LinuxStaller-amd64.AppImage --help         # CLI
./MSXCore-LinuxStaller-amd64.AppImage --appimage-extract-and-run --help
```

GUI flow: select a removable disk (disk list shows protected disks in red and non-selectable
devices in grey), optionally tick *Allow internal disks* (warning), optionally choose a
custom MSXMEDIA size and/or persistence, review the layout preview, click **START**, confirm
the destructive warning, wait for completion, then copy ROM/CAS/DSK files or click
**Open MSXMEDIA**.

### Command line

```
--selftest-fat32 <file> <MiB>     Build a FAT32 MSXMEDIA test image (no disk access)
--selftest-ext2  <file> <MiB>     Build an ext2 persistence test image (no disk access)
--write-file <out.img> <diskMiB> [--msx-mib <MiB>] [--persist] [--image <path>]
                                  Write the full layout to an image file with the same
                                  engine as physical disks
--list-disks                      List physical disks from /sys/block
--write-disk <N|/dev/sdX> [--msx-mib <MiB>] [--persist|--no-persist]
             [--allow-internal] [--expect-bytes <bytes>] [--image <path>]
             [--no-mount]         DESTRUCTIVE: write the full layout to a physical disk
--version
--help
```

- `--image <path>` uses an external `.img` file instead of the embedded slice (useful for
  local testing; the layout is read from the image MBR, only the ISO/EFI slice is copied).
- `--expect-bytes` aborts if the disk size changed since it was selected (the GUI always
  passes the size it showed).
- `--write-disk` accepts the disk number from `--list-disks`, a device path (`/dev/sdb`)
  or a kernel name (`sdb`).
- Helper options used by the GUI (not needed for normal CLI use):
  `--progress-machine` (line protocol: `PROGRESS\t<pct>\t<msg>`, `LOG\t<msg>`,
  `RESULT\tOK\t<partition>\t<mount>`, `RESULT\tERROR\t<msg>`, `RESULT\tCANCELLED\t<msg>`),
  `--cancel-file <path>`, `--mount-user <name>`, `--mount-uid <n>`, `--mount-gid <n>`.
- `--list-disks` output example:
  `Disk 0: /dev/sdb [SanDisk Cruzer] | /dev/sdb | 28.6 GiB | USB / removable / MBR | ...`
- Developer/testing only: `MSXSTALLER_INCLUDE_LOOPS=1` makes `loop` block devices visible
  in enumeration (used to test the physical writer on a file-backed loop device).
  `MSXSTALLER_DEBUG=1` prints exception stack traces to stderr.

### Partitions written

| Entry | Type | Content |
|---|---|---|
| 1 | image value (0x00) | ISO/EFI area copied from the embedded slice, boot flag preserved |
| 2 | image value (0xEF) | EFI system partition, preserved |
| 3 | 0x0C FAT32 LBA | `MSXMEDIA`, rebuilt at install time |
| 4 | 0x83 Linux | `msxpersistence` ext2 (only when persistence is enabled; otherwise cleared) |

The MBR boot code and entries 1–2 are copied verbatim from the embedded image.
The MSXMEDIA partition is formatted with the bundled tree; the persistence partition
contains `persistence.conf` -> `/ union`.

### Safety on Linux

- The target disk is re-enumerated right before writing; system/boot/swap disks are refused
  at every layer (GUI, CLI argument validation, and writer).
- Mounted partitions on the target are unmounted with `umount()`; if a mount point is busy
  the write is aborted with an error instead of force-unmounting. Active swap on the target
  is disabled with `swapoff()`.
- The raw device is opened with `O_RDWR | O_EXCL` and `O_CLOEXEC`; if the kernel still
  considers it in use, the write is refused.
- No filesystem is mounted from the target until the write and partition rescan complete.
- Cancel during a write leaves the target **incomplete**, exactly like the Windows edition;
  the GUI and CLI both warn about this.

## Building locally

Requirements on the build machine: .NET 8 SDK, `python3`, `curl`, `sha256sum`, `appimagetool`
(auto-downloaded as a ~15 MB AppImage and extracted to `build/tools/appimagetool`, or pass
`--appimagetool <path>` / have it in `PATH`). The AppImage runtime is fetched with `curl`
(or supplied via `APPIMAGETOOL_RUNTIME_FILE`). Firmware images are taken from local files.

```bash
cd LinuxStaller
./build.sh --arch all \
  --image-amd64 /path/to/msxcore-live-amd64.img \
  --image-x86   /path/to/msxcore-live-x86.img \
  --image-modern-amd64 /path/to/msxcore-modern-amd64.img
```

or with environment variables `MSX_IMAGE_AMD64` / `MSX_IMAGE_X86` / `MSX_IMAGE_MODERN`.
`--arch all` builds `amd64`, `x86` and `modern-amd64`. Without explicit paths the script
also looks in `LinuxStaller/images/`, `images/` at the repository root,
`../MSXCore_Artefactos/` and the corresponding image repos (`MSXCore`, `MSXCore_x86`,
`MSXCore_Modern`).

What it does for each architecture:

1. `dotnet publish MSXCore.LinuxStaller.csproj -c Release -r linux-x64
   --self-contained true -p:ImageArch=<arch>` (`x86` defines `MSX_IMAGE_X86`; `modern-amd64`
   defines `MSX_PRODUCT_MODERN`).
2. Builds `build/<arch>/MSXCore-LinuxStaller.AppDir` (app in
   `usr/lib/msxcore-linuxstaller/`, `AppRun` symlink, `.desktop` and 256×256 PNG icon).
3. Runs `packaging/append_footer.py` to validate the image MBR, copy the ISO/EFI slice
   (up to partition 3 start) after the apphost and append the 64-byte `MSXCORE-IMG-V1` footer.
4. Packs the AppDir with `appimagetool --no-appstream --runtime-file` into
   `dist/MSXCore-LinuxStaller-<arch>.AppImage` and writes the `.sha256` sidecar.

The project embeds the shared `assets/msxmedia/README.TXT` and `LEEME.TXT`,
`assets/sysbios/...` and `assets/licenses/RainBIOS-LICENSES.txt` from the repository
root, the same assets used by WinStaller.

Useful options: `--skip-appimage` (stop after building the AppDir; run it with
`build/<arch>/MSXCore-LinuxStaller.AppDir/AppRun`), `--arch amd64|x86|modern-amd64|all`,
`--image-modern-amd64 <img>`, `--dotnet <path>`.
`MSX_STALLER_BUILD_DIR` overrides the build directory. Built artifacts are in `dist/`.

### Tests (no physical disk required)

```bash
APP=dist/MSXCore-LinuxStaller-amd64.AppImage
$APP --selftest-fat32 /tmp/msxmedia.img 256
fsck.vfat -n /tmp/msxmedia.img && mdir -i /tmp/msxmedia.img ::
$APP --selftest-ext2 /tmp/persist.img 64
e2fsck -fn /tmp/persist.img && debugfs -R 'ls -l /' /tmp/persist.img
$APP --write-file /tmp/full.img 2000 --persist
```

`--list-disks` and the protection refusals work without root. Writing to a physical disk
requires root (`sudo ... --write-disk /dev/sdX`) or using the GUI with `pkexec`.

## Source layout

```text
.github/workflows/build-linuxstaller.yml   CI: build, verify, artifact, optional release
LinuxStaller/
  build.sh                         AppImage build script
  MSXCore.LinuxStaller.csproj      .NET 8 self-contained Avalonia app
  src/
    Program.cs                     CLI + entry point
    App.cs, MainWindow.cs          Avalonia GUI (code-only, Fluent theme)
    Dialogs.cs                     modal confirm/info dialogs
    LinuxDiskApi.cs                /sys + /proc disk enumeration, protection, raw writer
    LibC.cs                        libc P/Invoke (open/pwrite/fsync/ioctl/umount/mount/...)
    ImageSource.cs                 embedded (footer) and external image reader
    ImageWriter.cs                 layout writer
    Planner.cs                     sizing rules (MSXMEDIA, persistence)
    Fat32Builder.cs                FAT32 MSXMEDIA builder
    Ext2Builder.cs                 ext2 persistence builder
    PartitionTable.cs              MBR parse/build
    Assets.cs, Util.cs             embedded resource tree and helpers
  packaging/
    append_footer.py               MBR validation + slice copy + MSXCORE-IMG-V1 footer
    msxcore-linuxstaller.desktop   desktop entry
    msxcore-linuxstaller.png       256x256 icon
assets/msxmedia/                   shared README.TXT and LEEME.TXT embedded into MSXMEDIA
assets/sysbios/                    shared SYSBIOS tree embedded into MSXMEDIA
assets/licenses/                   shared RainBIOS license embedded into MSXMEDIA
```

## Status

- Built with the firmware images available on the machine and validated with
  `fsck.vfat`/`e2fsck`, `--write-file`, loop-device full disk writes (mount, partitions,
  persistence, re-write without persistence, cancel), GUI smoke start under WSLg, and a
  physical USB write.
- Supports `amd64` (MSXCore), `x86` (MSXCore_x86) and the prepared `modern-amd64` variant
  for MSXCore_Modern (`MSXCore-LinuxStaller-modern-amd64.AppImage`).
- Integrated in the MSXCoreInstalers repository with the GitHub Actions workflow
  `.github/workflows/build-linuxstaller.yml` (manual dispatch, `linuxstaller-v*` tags and
  daily scheduled builds into the shared consolidated `installers-*` release), the same
  creation and release logic used by WinStaller. Each build records its source image in
  `BUILD-INFO-linuxstaller-<arch>.txt` as a workflow artifact (it is not published in the
  release); the `msxcorelive/MSXCore` and `msxcorelive/MSXCore_x86` repositories sync the
  AppImage and its `.sha256` into the matching `live-*` Releases with
  `.github/workflows/sync-linuxstaller.yml`, just like WinStaller. See
  [README.es.md](README.es.md) for the Spanish documentation.
