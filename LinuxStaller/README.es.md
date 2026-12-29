# MSXCore LinuxStaller

Variante Linux de [MSXCore WinStaller](../WinStaller/README.es.md) que graba firmware
**MSXCore** (MSXCore, MSXCore_x86 o MSXCore_Modern) en una memoria USB o disco. Se empaqueta como **AppImage** portable y autocontenido con el
slice ISO/EFI embebido, y comparte el mismo motor de maquetación que la edición Windows.

Forma parte del repositorio **MSXCoreInstalers**: WinStaller y LinuxStaller conviven en el
mismo repositorio, comparten el árbol `assets/` de la raíz y se compilan con GitHub Actions a
partir de las imágenes oficiales de MSXCore.

## Características (paridad con WinStaller)

- **BIOS + UEFI**: copia el área ISO/EFI (particiones 1 y 2 descritas en el MBR de la
  imagen) desde la imagen embebida y escribe una tabla de particiones nueva.
- **MSXMEDIA (FAT32)** reconstruida al instalar con el árbol incluido
  (`ROM/`, `CAS/`, `DSK/`, `UTILES/`, `SYSBIOS/` con `machines/`, `extensions/`,
  `systemroms/`, `README.TXT` bilingüe único y el ejemplo RainBIOS MSX1, `LOCALDISK/`, y
  `README.TXT` / `LEEME.TXT` en la raíz).
- **Tamaño MSXMEDIA por defecto o personalizado**: por defecto sale del MBR de la imagen
  (1024 MiB); el rango personalizado es 128–32768 MiB.
- **Persistencia opcional**: partición ext2 etiquetada `msxpersistence`, de 30% del espacio
  restante tras MSXMEDIA (redondeado hacia abajo a MiB, mínimo 64 MiB), con
  `/persistence.conf` -> `/ union`. Para usar la persistencia de forma eficiente se
  recomienda preferentemente un dispositivo de alta velocidad (USB 3 o superior); sin
  persistencia se puede usar cualquier tipo de dispositivo USB.
- **Selección de disco** con sondeo de conectados cada 3 s, actualizar, columnas de
  modelo/tamaño/bus/particiones y filtrado de solo lectura/sin medio.
- **Protección del disco de sistema/arranque**: cualquier disco que contenga `/`, `/usr`,
  `/boot`, `/boot/efi` o swap activa queda siempre bloqueado y nunca puede seleccionarse ni
  escribirse, ni siquiera activando discos internos.
- **Discos internos**: desactivados por defecto. Activarlos exige confirmación de aviso;
  escribir en uno exige la confirmación destructiva normal más una segunda confirmación
  final. Los dispositivos extraíbles USB/SD/MMC se permiten por defecto.
- **Progreso, estado, log y Cancelar** (la GUI cancela mediante un fichero de petición que
  sondea el ayudante elevado; la CLI cancela con `--cancel-file`).
- **Dos confirmaciones destructivas** (más confirmación final para discos internos) en la
  GUI; la CLI exige `--allow-internal` para discos no extraíbles.
- **Preparación automática del dispositivo** antes de escribir: se desmontan las
  particiones montadas del disco destino y se desactiva la swap activa en ese disco. El
  dispositivo se abre en exclusiva (`O_RDWR | O_EXCL`), se escribe con `pwrite` + `fsync`
  por bloques y después se refresca la tabla de particiones del kernel (`BLKRRPART`).
- **Montaje de MSXMEDIA**: tras escribir, la GUI pide al ayudante que monte la partición
  FAT32 en `/run/media/<usuario>/MSXMEDIA` (propiedad del uid/gid solicitante) y ofrece
  **Open MSXMEDIA** (`xdg-open`).
- **Elevación segura**: la GUI nunca se ejecuta como root. Lanza el ayudante CLI mediante
  `pkexec` con el mismo ejecutable (el AppImage) pasando `DISPLAY`, `WAYLAND_DISPLAY`,
  `XAUTHORITY`, `XDG_RUNTIME_DIR` y variables de sesión con `env`. Si no hay `pkexec`, un
  diálogo muestra el comando exacto con `sudo` para ejecutarlo en una terminal.

## Variantes

| AppImage | Firmware embebido | Runtime anfitrión |
|---|---|---|
| `MSXCore-LinuxStaller-amd64.AppImage` | `msxcore-live-amd64.img` | x86_64 |
| `MSXCore-LinuxStaller-x86.AppImage` | `msxcore-live-x86.img` | x86_64 |
| `MSXCore-LinuxStaller-modern-amd64.AppImage` | `msxcore-modern-amd64.img` (MSXCore_Modern) | x86_64 |

- Ambos paquetes son totalmente autocontenidos: runtime .NET 8, UI Avalonia, SkiaSharp y el
  slice ISO/EFI embebido van dentro del AppImage. No hace falta instalar .NET.
- **Nota sobre `x86`**: .NET 8 no ofrece runtime Linux de 32 bits, así que el paquete `x86`
  es el mismo ejecutable anfitrión x86_64 con el **firmware MSXCore x86** embebido. Sirve
  para instalar la imagen de sistema x86 desde cualquier escritorio Linux de 64 bits.
- Los datos embebidos usan el mismo footer `MSXCORE-IMG-V1` que la build Windows:
  `[apphost][slice ISO/EFI][footer de 64 bytes: magic, offset u64, tamaño u64, SHA-256]`.
- Se activa `InvariantGlobalization`, por lo que no se necesita ICU.

### Requisitos en ejecución

- Linux x86_64 con escritorio X11 o Wayland (librerías estándar de escritorio como
  `libX11`, `libfontconfig`, `libfreetype`, `libICE`, `libSM`).
- FUSE 2 (`libfuse.so.2`) para ejecutar el AppImage directamente. En distribuciones sin
  FUSE 2, ejecútalo con `--appimage-extract-and-run` (o pasa `--appimage-extract-and-run`
  como primer argumento); ese modo no necesita instalar nada ni root.
- Para escribir en discos físicos: privilegios de root (la GUI los pide con `pkexec`,
  polkit estándar; la CLI debe ejecutarse con `sudo`).

## Uso

```bash
chmod +x MSXCore-LinuxStaller-amd64.AppImage
./MSXCore-LinuxStaller-amd64.AppImage                # GUI
./MSXCore-LinuxStaller-amd64.AppImage --help         # CLI
./MSXCore-LinuxStaller-amd64.AppImage --appimage-extract-and-run --help
```

Flujo GUI: selecciona un disco extraíble (la lista muestra en rojo los protegidos y en gris
los no seleccionables), opcionalmente marca *Allow internal disks* (aviso), elige tamaño
personalizado de MSXMEDIA y/o persistencia, revisa la vista previa de la maquetación, pulsa
**START**, confirma el aviso destructivo, espera a que termine y luego copia ficheros
ROM/CAS/DSK o pulsa **Open MSXMEDIA**.

### Línea de comandos

```
--selftest-fat32 <file> <MiB>     Genera una imagen de prueba FAT32 MSXMEDIA (sin tocar discos)
--selftest-ext2  <file> <MiB>     Genera una imagen de prueba ext2 persistence (sin tocar discos)
--write-file <out.img> <diskMiB> [--msx-mib <MiB>] [--persist] [--image <path>]
                                  Escribe la maquetación completa en un fichero de imagen
                                  con el mismo motor que los discos físicos
--list-disks                      Lista los discos físicos desde /sys/block
--write-disk <N|/dev/sdX> [--msx-mib <MiB>] [--persist|--no-persist]
             [--allow-internal] [--expect-bytes <bytes>] [--image <path>]
             [--no-mount]         DESTRUCTIVO: escribe la maquetación completa en un disco físico
--version
--help
```

- `--image <path>` usa un fichero `.img` externo en lugar del slice embebido (útil para
  pruebas locales; la maquetación se lee del MBR de la imagen, solo se copia el slice ISO/EFI).
- `--expect-bytes` aborta si el tamaño del disco cambió desde que se seleccionó (la GUI
  siempre pasa el tamaño que mostró).
- `--write-disk` acepta el número de disco de `--list-disks`, una ruta (`/dev/sdb`) o un
  nombre del kernel (`sdb`).
- Opciones de ayudante usadas por la GUI (no hacen falta en la CLI normal):
  `--progress-machine` (protocolo por líneas: `PROGRESS\t<pct>\t<msg>`, `LOG\t<msg>`,
  `RESULT\tOK\t<partición>\t<mount>`, `RESULT\tERROR\t<msg>`, `RESULT\tCANCELLED\t<msg>`),
  `--cancel-file <path>`, `--mount-user <name>`, `--mount-uid <n>`, `--mount-gid <n>`.
- Ejemplo de salida de `--list-disks`:
  `Disk 0: /dev/sdb [SanDisk Cruzer] | /dev/sdb | 28.6 GiB | USB / removable / MBR | ...`
- Solo desarrollo/pruebas: `MSXSTALLER_INCLUDE_LOOPS=1` hace visibles los dispositivos
  `loop` en la enumeración (se usa para probar el escritor físico sobre un loop device
  respaldado por fichero). `MSXSTALLER_DEBUG=1` muestra la traza de excepciones en stderr.

### Particiones escritas

| Entrada | Tipo | Contenido |
|---|---|---|
| 1 | valor de la imagen (0x00) | Área ISO/EFI copiada del slice embebido, flag de arranque conservado |
| 2 | valor de la imagen (0xEF) | Partición de sistema EFI, conservada |
| 3 | 0x0C FAT32 LBA | `MSXMEDIA`, reconstruida al instalar |
| 4 | 0x83 Linux | `msxpersistence` ext2 (solo con persistencia activada; si no, se borra) |

El código de arranque del MBR y las entradas 1–2 se copian tal cual de la imagen embebida.
La partición MSXMEDIA se formatea con el árbol incluido; la de persistencia contiene
`persistence.conf` -> `/ union`.

### Seguridad en Linux

- El disco destino se vuelve a enumerar justo antes de escribir; los discos de
  sistema/arranque/swap se rechazan en todas las capas (GUI, validación de argumentos CLI
  y escritor).
- Las particiones montadas del destino se desmontan con `umount()`; si un punto de montaje
  está ocupado se aborta con error en lugar de forzar el desmontaje. La swap activa del
  destino se desactiva con `swapoff()`.
- El dispositivo crudo se abre con `O_RDWR | O_EXCL` y `O_CLOEXEC`; si el kernel aún lo
  considera en uso, se rechaza la escritura.
- No se monta ningún sistema de ficheros del destino hasta terminar la escritura y el
  reescaneo de particiones.
- Cancelar durante una escritura deja el destino **incompleto**, igual que en Windows; tanto
  la GUI como la CLI lo advierten.

## Construcción local

Requisitos en la máquina de build: SDK .NET 8, `python3`, `curl`, `sha256sum` y
`appimagetool` (se descarga solo un AppImage de ~15 MB y se extrae en
`build/tools/appimagetool`, o se pasa `--appimagetool <path>` / se tiene en `PATH`). El
runtime del AppImage se descarga con `curl` (o se pasa con `APPIMAGETOOL_RUNTIME_FILE`).
Las imágenes de firmware se toman de ficheros locales.

```bash
cd LinuxStaller
./build.sh --arch all \
  --image-amd64 /ruta/msxcore-live-amd64.img \
  --image-x86   /ruta/msxcore-live-x86.img \
  --image-modern-amd64 /ruta/msxcore-modern-amd64.img
```

o con las variables de entorno `MSX_IMAGE_AMD64` / `MSX_IMAGE_X86` /
`MSX_IMAGE_MODERN`. `--arch all` construye `amd64`, `x86` y `modern-amd64`. Sin rutas
explícitas el script también busca en `LinuxStaller/images/`, `images/` en la raíz del
repositorio, `../MSXCore_Artefactos/` y los repos de imágenes correspondientes
(`MSXCore`, `MSXCore_x86`, `MSXCore_Modern`).

Qué hace para cada arquitectura:

1. `dotnet publish MSXCore.LinuxStaller.csproj -c Release -r linux-x64
   --self-contained true -p:ImageArch=<arch>` (`x86` define `MSX_IMAGE_X86`; `modern-amd64`
   define `MSX_PRODUCT_MODERN`).
2. Construye `build/<arch>/MSXCore-LinuxStaller.AppDir` (app en
   `usr/lib/msxcore-linuxstaller/`, enlace `AppRun`, `.desktop` e icono PNG 256×256).
3. Ejecuta `packaging/append_footer.py` para validar el MBR de la imagen, copiar el slice
   ISO/EFI (hasta el inicio de la partición 3) tras el apphost y añadir el footer
   `MSXCORE-IMG-V1` de 64 bytes.
4. Empaqueta el AppDir con `appimagetool --no-appstream --runtime-file` en
   `dist/MSXCore-LinuxStaller-<arch>.AppImage` y genera el `.sha256`.

El proyecto embebe los ficheros compartidos `assets/msxmedia/README.TXT` y `LEEME.TXT`,
`assets/sysbios/...` + `assets/licenses/RainBIOS-LICENSES.txt` de la raíz del repositorio,
los mismos que usa WinStaller.

Opciones útiles: `--skip-appimage` (se detiene tras construir el AppDir; se ejecuta con
`build/<arch>/MSXCore-LinuxStaller.AppDir/AppRun`), `--arch amd64|x86|modern-amd64|all`,
`--image-modern-amd64 <img>`, `--dotnet <path>`.
`MSX_STALLER_BUILD_DIR` cambia el directorio de build. Los artefactos quedan en `dist/`.

### Pruebas (sin disco físico)

```bash
APP=dist/MSXCore-LinuxStaller-amd64.AppImage
$APP --selftest-fat32 /tmp/msxmedia.img 256
fsck.vfat -n /tmp/msxmedia.img && mdir -i /tmp/msxmedia.img ::
$APP --selftest-ext2 /tmp/persist.img 64
e2fsck -fn /tmp/persist.img && debugfs -R 'ls -l /' /tmp/persist.img
$APP --write-file /tmp/full.img 2000 --persist
```

`--list-disks` y los rechazos de protección funcionan sin root. Escribir en un disco físico
requiere root (`sudo ... --write-disk /dev/sdX`) o usar la GUI con `pkexec`.

## Estructura del código

```text
.github/workflows/build-linuxstaller.yml   CI: compilar, verificar, artifact, release opcional
LinuxStaller/
  build.sh                         Script de build del AppImage
  MSXCore.LinuxStaller.csproj      app Avalonia autocontenida .NET 8
  src/
    Program.cs                     CLI + punto de entrada
    App.cs, MainWindow.cs          GUI Avalonia (solo código, tema Fluent)
    Dialogs.cs                     diálogos modales de confirmación/aviso
    LinuxDiskApi.cs                enumeración de discos /sys + /proc, protección, escritor crudo
    LibC.cs                        P/Invoke a libc (open/pwrite/fsync/ioctl/umount/mount/...)
    ImageSource.cs                 lector de imagen embebida (footer) y externa
    ImageWriter.cs                 escritor de la maquetación
    Planner.cs                     reglas de tamaño (MSXMEDIA, persistencia)
    Fat32Builder.cs                constructor FAT32 MSXMEDIA
    Ext2Builder.cs                 constructor ext2 persistence
    PartitionTable.cs              parseo/construcción de MBR
    Assets.cs, Util.cs             árbol de recursos embebidos y utilidades
  packaging/
    append_footer.py               validación del MBR + copia del slice + footer MSXCORE-IMG-V1
    msxcore-linuxstaller.desktop   entrada de escritorio
    msxcore-linuxstaller.png       icono 256x256
assets/msxmedia/                   README.TXT y LEEME.TXT compartidos embebidos en MSXMEDIA
assets/sysbios/                    árbol SYSBIOS compartido embebido en MSXMEDIA
assets/licenses/                   licencia RainBIOS compartida embebida en MSXMEDIA
```

## Estado

- Soporta `amd64` (MSXCore), `x86` (MSXCore_x86) y la variante `modern-amd64` preparada
  para MSXCore_Modern (`MSXCore-LinuxStaller-modern-amd64.AppImage`).
- Construido con las imágenes de firmware disponibles en la máquina y validado con
  `fsck.vfat`/`e2fsck`, `--write-file`, escrituras completas de disco sobre loop device
  (montaje, particiones, persistencia, reescritura sin persistencia, cancelación), arranque
  de humo de la GUI bajo WSLg y una escritura física real en memoria USB.
- Integrado en el repositorio MSXCoreInstalers con el workflow de GitHub Actions
  `.github/workflows/build-linuxstaller.yml` (disparo manual, tags `linuxstaller-v*` y
  compilaciones diarias al release consolidado compartido `installers-*`), con la misma
  logica de creacion y publicacion que WinStaller. Cada build registra su imagen origen en
  `BUILD-INFO-linuxstaller-<arch>.txt` como artifact del workflow (no se publica en el
  release); los repositorios `msxcorelive/MSXCore` y `msxcorelive/MSXCore_x86` sincronizan
  el AppImage y su `.sha256` en los Releases `live-*` correspondientes con
  `.github/workflows/sync-linuxstaller.yml`, igual que WinStaller. Consulta
  [README.md](README.md) para la documentación en inglés.
