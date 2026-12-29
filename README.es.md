# MSXCore Instaladores (WinStaller + LinuxStaller)

Instaladores oficiales de MSXCore Live, compilados por GitHub Actions a partir de las imágenes
oficiales publicadas en Releases. Este repositorio es la fuente de verdad de ambas
herramientas y de sus pipelines de CI:

- **WinStaller** (Windows): `MSXCore-WinStaller-amd64.exe`, `MSXCore-WinStaller-x86.exe`
  y `MSXCore-WinStaller-modern-amd64.exe`.
- **LinuxStaller** (Linux): `MSXCore-LinuxStaller-amd64.AppImage`,
  `MSXCore-LinuxStaller-x86.AppImage` y `MSXCore-LinuxStaller-modern-amd64.AppImage`.

English: [README.md](README.md)

## Herramientas y artefactos

### WinStaller (Windows)

| Ejecutable | Firmware embebido | Tamaño | Sidecar SHA-256 |
|---|---|---:|---|
| `MSXCore-WinStaller-amd64.exe` | `msxcore-live-amd64.img` (MSXCore) | 633.537.600 B | sí |
| `MSXCore-WinStaller-x86.exe` | `msxcore-live-x86.img` (MSXCore_x86) | 532.874.304 B | sí |
| `MSXCore-WinStaller-modern-amd64.exe` | `msxcore-modern-amd64.img` (MSXCore_Modern) | ver Release | sí |

Todas son aplicaciones Windows de 64 bits (`requireAdministrator`). El sufijo
`amd64`/`x86`/`modern-amd64` identifica el firmware de MSXCore que el instalador graba en
el disco USB, no la arquitectura del ejecutable de Windows. Detalles: [WinStaller/README.es.md](WinStaller/README.es.md).

### LinuxStaller (Linux)

| AppImage | Firmware embebido | Runtime anfitrión | Tamaño |
|---|---|---|---:|
| `MSXCore-LinuxStaller-amd64.AppImage` | `msxcore-live-amd64.img` (MSXCore) | x86_64 | 664.521.208 B |
| `MSXCore-LinuxStaller-x86.AppImage` | `msxcore-live-x86.img` (MSXCore_x86) | x86_64 | 738.310.648 B |
| `MSXCore-LinuxStaller-modern-amd64.AppImage` | `msxcore-modern-amd64.img` (MSXCore_Modern) | x86_64 | ver Release |

Todos son AppImage portables y autocontenidos (no hace falta instalar .NET). El sufijo
`amd64`/`x86`/`modern-amd64` vuelve a identificar el firmware; .NET 8 no tiene runtime
Linux de 32 bits, así que el paquete `x86` es el mismo anfitrión x86_64 con el firmware x86 embebido. Los tamaños
exactos y los SHA-256 quedan registrados en cada Release. Detalles:
[LinuxStaller/README.es.md](LinuxStaller/README.es.md).

### Comportamiento común

Ambos instaladores graban el área ISO/EFI de MSXCore Live en un disco USB (los discos
internos solo tras una advertencia roja explícita), regeneran una partición FAT32 `MSXMEDIA`
nueva (1.024 MiB por defecto, 128-32.768 MiB personalizado) con el árbol MSXMEDIA
(`ROM`, `CAS`, `DSK`, `UTILES`, `SYSBIOS` con `machines/`, `extensions/`, `systemroms/` y su
único `README.TXT` bilingüe, `LOCALDISK`, `README.TXT` y `LEEME.TXT`) y, opcionalmente,
añaden una partición ext2 `msxpersistence` con el 30% del espacio restante. El
disco de sistema/arranque nunca se puede seleccionar ni escribir. En Linux la GUI nunca se
ejecuta como root: la escritura física se eleva con `pkexec` (o muestra el comando `sudo`
exacto si no hay polkit).

> **Velocidad del USB:** para usar la persistencia de forma eficiente se
> recomienda preferentemente un dispositivo de alta velocidad (USB 3 o
> superior). Sin persistencia se puede usar cualquier tipo de dispositivo USB.

## Estructura del repositorio

```text
.github/workflows/build-winstaller.yml    CI: compilar, verificar, artifact, release (Windows)
.github/workflows/build-linuxstaller.yml  CI: compilar, verificar, artifact, release (Linux)
WinStaller/                               herramienta .NET WinForms + build.ps1
  src/                                    fuentes C#
  app.ico, app.manifest                   icono y manifiesto requireAdministrator
LinuxStaller/                             herramienta .NET 8 + Avalonia AppImage + build.sh
  MSXCore.LinuxStaller.csproj             proyecto linux-x64 autocontenido
  src/                                    fuentes C# (CLI, GUI Avalonia, backend de discos Linux)
  packaging/                              append_footer.py, .desktop e icono PNG
assets/msxmedia/                          README.TXT y LEEME.TXT compartidos copiados a MSXMEDIA
assets/sysbios/                           árbol SYSBIOS compartido (README bilingüe + RainBIOS)
assets/licenses/RainBIOS-LICENSES.txt     licencia compartida embebida en MSXMEDIA
```

Ambos scripts de build necesitan `assets/msxmedia/...`, `assets/sysbios/...` y
`assets/licenses/RainBIOS-LICENSES.txt` en la raíz del repositorio. `WinStaller/build.ps1`
recibe la imagen con `-ImagePath` (variantes `amd64`, `x86` y `modern-amd64`);
`LinuxStaller/build.sh` con `--image-amd64`, `--image-x86` y `--image-modern-amd64`.

## Cómo funciona la CI

### Workflow de WinStaller

Workflow: `.github/workflows/build-winstaller.yml`

1. **select** (`ubuntu-latest`) resuelve el tag de release de la imagen para cada
   arquitectura (`msxcorelive/MSXCore`, `msxcorelive/MSXCore_x86` y
   `msxcorelive/MSXCore_Modern`, por defecto el último) y construye la matriz de
   compilación. `modern-amd64` selecciona `msxcore-modern-amd64.img` de `MSXCore_Modern`;
   `all` compila `amd64`, `x86` y `modern-amd64`.
2. **build** (`windows-latest`, un job por arquitectura, en paralelo): descarga
   `msxcore-live-<arch>.img` del release oficial, verifica su SHA-256, compila con el
   `csc.exe` integrado de .NET Framework, añade el tramo ISO/EFI más el footer de 64 bytes,
   verifica el footer y el tramo embebido, ejecuta los autotests FAT32/ext2, opcionalmente
   escribe en un VHD temporal de 4 GiB y verifica `MSXMEDIA` + `msxpersistence`, y sube
   `MSXCore-WinStaller-<arch>.exe`, su `.sha256` y `BUILD-INFO-<arch>.txt` como artifacts
   del workflow (la info de build no se publica en el release).
3. **release** (cuando se publica) descarga los artifacts y actualiza el release
   consolidado compartido de MSXCore Installers (`installers-YYYYMMDD-HHMMSS`) mediante
   `.github/scripts/publish-installers.sh`, que también genera la nota breve del release.

### Workflow de LinuxStaller

Workflow: `.github/workflows/build-linuxstaller.yml`

1. **select** (`ubuntu-latest`) resuelve el tag de release de la imagen para cada
   arquitectura igual que WinStaller y construye la matriz.
2. **build** (`ubuntu-latest`, un job por arquitectura, en paralelo): instala el SDK de .NET 8,
   descarga `msxcore-live-<arch>.img` del release oficial y verifica su SHA-256, ejecuta
   `LinuxStaller/build.sh` para publicar la app autocontenida, añadir el tramo ISO/EFI + footer
   y empaquetar el AppImage, verifica el footer `MSXCORE-IMG-V1` y el tramo embebido, ejecuta
   los smoke tests de CLI (`--version`, `--selftest-fat32`, `--selftest-ext2`), opcionalmente
   escribe la maquetación completa en un loop device temporal de 2 GiB y verifica `MSXMEDIA` +
   `msxpersistence` con `fsck.vfat`/`e2fsck`, y sube `MSXCore-LinuxStaller-<arch>.AppImage`, su
   `.sha256` y `BUILD-INFO-linuxstaller-<arch>.txt` como artifacts del workflow (la info
   de build no se publica en el release).
3. **release** (cuando se publica) descarga los artifacts y actualiza el mismo release
   consolidado compartido de MSXCore Installers (`installers-YYYYMMDD-HHMMSS`) mediante
   `.github/scripts/publish-installers.sh`, que también genera la nota breve del release.

### Releases consolidados

Todos los assets vigentes de WinStaller y LinuxStaller (`amd64`, `x86` y `modern-amd64`,
con sus sidecars `.sha256`) viven juntos en un único release publicado con tag
`installers-YYYYMMDD-HHMMSS`. Los archivos `BUILD-INFO-*.txt` se quedan en los artifacts
del workflow y no se incluyen en el release. Los jobs de release de ambos workflows usan
el mismo grupo de concurrencia `publish-installers` y aplican esta regla:

- Se crea un **release nuevo** solo cuando los últimos releases oficiales de imagen de
  `MSXCore` (amd64), `MSXCore_x86` (x86) y `MSXCore_Modern` (modern-amd64) están todos a
  menos de 24 horas entre sí y está disponible el juego completo de los seis instaladores
  para esos tags de imagen.
- Si solo cambiaron uno o dos proyectos (o los tres releases no están a menos de 24 horas),
  se **actualiza el último** release `installers-*`: se reemplazan los assets cambiados y se
  añaden los assets vigentes que falten desde el otro release publicado.
- Las notas del release son un único párrafo breve bilingüe con los tags de imagen de
  origen, más un bloque HTML oculto que asigna cada instalador a su tag de imagen.

### Disparadores

- `build-winstaller.yml`:
  - `workflow_dispatch` con inputs `arch` (`both`, `all`, `amd64`, `x86`, `modern-amd64`),
    `image_tag_amd64`, `image_tag_x86`, `image_tag_modern`, `run_vhd_test`, `publish`.
  - Push de un tag `winstaller-v*`.
  - Cron diario a las **03:00 UTC**: revisa las tres variantes (`amd64`, `x86`,
    `modern-amd64`) y compila solo aquellas cuyo tag de imagen registrado en los metadatos
    del último release `installers-*` todavía no coincide con el tag actual.
- `build-linuxstaller.yml`:
  - `workflow_dispatch` con inputs `arch` (`both`, `all`, `amd64`, `x86`, `modern-amd64`),
    `image_tag_amd64`, `image_tag_x86`, `image_tag_modern`, `run_write_test`, `publish`.
  - Push de un tag `linuxstaller-v*`.
  - Cron diario a las **03:30 UTC**: revisa las tres variantes (`amd64`, `x86`,
    `modern-amd64`) y compila solo aquellas cuyo tag de imagen registrado en los metadatos
    del último release `installers-*` todavía no coincide con el tag actual.

### Sincronización diaria con los repositorios de imágenes

`msxcorelive/MSXCore`, `msxcorelive/MSXCore_x86` y `msxcorelive/MSXCore_Modern` tienen
cada uno los mismos dos workflows de sincronizacion. Leen los Releases publicados
`installers-*` de este repositorio, resuelven el tag de imagen desde el bloque de metadatos
del release y copian los assets de los instaladores al Release de ese tag de imagen
(`live-*` para clasico/x86, `modern-*` para MSXCore_Modern) en su propio repositorio,
**solo si el asset no existe ya alli**:

- `.github/workflows/sync-winstaller.yml` se ejecuta a diario a las 05:00 UTC y copia
  `MSXCore-WinStaller-<variant>.exe` y su `.sha256` (`<variant>` es `amd64`, `x86` o
  `modern-amd64`).
- `.github/workflows/sync-linuxstaller.yml` se ejecuta a diario a las 05:15 UTC y copia
  `MSXCore-LinuxStaller-<variant>.AppImage` y su `.AppImage.sha256`.

Los archivos `BUILD-INFO-*.txt` no se publican ni se sincronizan. Ambos workflows usan el
`GITHUB_TOKEN` propio de cada repositorio, asi que no hace falta PAT ni GitHub App, y
tambien se pueden lanzar a mano desde la pestana Actions.

### Ejecutarlo

```bash
# Compilación manual de WinStaller sin publicar (solo artifacts)
gh workflow run build-winstaller.yml -f arch=both -f run_vhd_test=true -f publish=false

# Compilación manual de LinuxStaller sin publicar (solo artifacts)
gh workflow run build-linuxstaller.yml -f arch=both -f run_write_test=true -f publish=false

# Compilación manual modern-amd64 (MSXCore_Modern)
gh workflow run build-winstaller.yml -f arch=modern-amd64 -f run_vhd_test=true -f publish=false
gh workflow run build-linuxstaller.yml -f arch=modern-amd64 -f run_write_test=true -f publish=false

# Compilaciones manuales fijando releases de imagen concretos
gh workflow run build-winstaller.yml -f arch=all -f image_tag_amd64=v1.4.2 -f image_tag_x86=v1.4.1 -f image_tag_modern=modern-20261222
gh workflow run build-linuxstaller.yml -f arch=all -f image_tag_amd64=v1.4.2 -f image_tag_x86=v1.4.1 -f image_tag_modern=modern-20261222

# Compilación manual que publica en el release consolidado compartido
gh workflow run build-winstaller.yml -f arch=all -f publish=true
gh workflow run build-linuxstaller.yml -f arch=all -f publish=true

# Releases oficiales (push de tags)
git tag winstaller-v1.0.0 && git push origin winstaller-v1.0.0
git tag linuxstaller-v1.0.0 && git push origin linuxstaller-v1.0.0
```

## Compilación local (opcional)

WinStaller requiere Windows x64 con .NET Framework 4.8 y una imagen base:

```powershell
cd WinStaller
powershell -NoProfile -ExecutionPolicy Bypass -File .\build.ps1 -Arch amd64 `
  -ImagePath D:\imagenes\msxcore-live-amd64.img
powershell -NoProfile -ExecutionPolicy Bypass -File .\build.ps1 -Arch modern-amd64 `
  -ImagePath D:\imagenes\msxcore-modern-amd64.img
```

LinuxStaller requiere un anfitrión Linux con el SDK de .NET 8, `python3`, `curl` y
`sha256sum` (`appimagetool` y el runtime del AppImage se descargan con `curl` si faltan),
además de imágenes base locales:

```bash
cd LinuxStaller
./build.sh --arch all \
  --image-amd64 /ruta/msxcore-live-amd64.img \
  --image-x86   /ruta/msxcore-live-x86.img \
  --image-modern-amd64 /ruta/msxcore-modern-amd64.img
```

Consulta [WinStaller/README.es.md](WinStaller/README.es.md) y
[LinuxStaller/README.es.md](LinuxStaller/README.es.md) para todos los detalles de
compilación, CLI y pruebas.

## Notas

- Las imágenes nunca se guardan en este repositorio: cada compilación las descarga de los
  releases oficiales y verifica sus checksums.
- Cada ejecución de WinStaller almacena ~1,27 GiB de artifacts (30 días de retención) y cada
  una de LinuxStaller ~1,37 GiB; el límite de GitHub es 2 GiB por asset, así que todos los
  instaladores caben.
- Los ejecutables aún no están firmados con Authenticode, así que SmartScreen puede avisar en
  la primera ejecución. Los AppImage tampoco están firmados con GPG; verifica los sidecars
  SHA-256.
