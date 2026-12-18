# MSXCore WinStaller

Instaladores oficiales de Windows para MSXCore Live, compilados por GitHub Actions a partir
de las imágenes oficiales publicadas en Releases. Este repositorio es la fuente de verdad de
la herramienta WinStaller y del pipeline de CI que produce `MSXCore-WinStaller-amd64.exe` y
`MSXCore-WinStaller-x86.exe`.

English: [README.md](README.md)

## Qué produce

| Ejecutable | Firmware embebido | Tamaño | Sidecar SHA-256 |
|---|---|---:|---|
| `MSXCore-WinStaller-amd64.exe` | `msxcore-live-amd64.img` (MSXCore) | 633.537.600 B | sí |
| `MSXCore-WinStaller-x86.exe` | `msxcore-live-x86.img` (MSXCore_x86) | 636.683.328 B | sí |

Ambos son aplicaciones Windows de 64 bits (`requireAdministrator`). El sufijo `amd64`/`x86`
identifica el firmware de MSXCore que el instalador graba en el disco USB, no la
arquitectura del ejecutable de Windows.

El instalador graba el área ISO/EFI de MSXCore Live en un disco USB (los discos internos
solo tras una advertencia roja explícita), regenera una partición FAT32 `MSXMEDIA` nueva
(1.024 MiB por defecto, 128-32.768 MiB personalizado) con el árbol SYSBIOS y, opcionalmente,
añade una partición ext2 `persistence` con el 30% del espacio restante. El disco de
sistema/arranque de Windows nunca se puede seleccionar ni escribir.

## Estructura del repositorio

```text
.github/workflows/build-winstaller.yml   CI: compilar, verificar, artifact, release opcional
WinStaller/                              herramienta .NET WinForms + build.ps1
  src/                                   fuentes C#
  assets/LEEME.TXT                       LEEME bilingüe que se copia a MSXMEDIA
  app.ico, app.manifest                  icono y manifiesto requireAdministrator
assets/sysbios/                          árbol SYSBIOS embebido en MSXMEDIA
assets/licenses/RainBIOS-LICENSES.txt    licencia embebida en MSXMEDIA
```

`WinStaller/build.ps1` necesita `assets/sysbios/...` y
`assets/licenses/RainBIOS-LICENSES.txt` en la raíz del repositorio, y una imagen base pasada
con `-ImagePath`.

## Cómo funciona la CI

Workflow: `.github/workflows/build-winstaller.yml`

1. **select** (`ubuntu-latest`) resuelve el tag de release de la imagen para cada
   arquitectura (`msxcorelive/MSXCore` y `msxcorelive/MSXCore_x86`, por defecto el último) y
   construye la matriz de compilación.
2. **build** (`windows-latest`, un job por arquitectura, en paralelo): descarga
   `msxcore-live-<arch>.img` del release oficial, verifica su SHA-256, compila con el
   `csc.exe` integrado de .NET Framework, añade el tramo ISO/EFI más el footer de 64 bytes,
   verifica el footer y el tramo embebido, ejecuta los autotests FAT32/ext2, opcionalmente
   escribe en un VHD temporal de 4 GiB y verifica `MSXMEDIA` + `persistence`, y sube
   `MSXCore-WinStaller-<arch>.exe`, su `.sha256` y `BUILD-INFO-<arch>.txt`.
3. **release** (opcional) descarga ambos artifacts y crea un Release de GitHub con notas
   bilingües. Las ejecuciones manuales crean un **borrador**; un tag `winstaller-v*` lo
   publica.

### Disparadores

- `workflow_dispatch` con inputs:
  - `arch`: `both` (por defecto), `amd64` o `x86`.
  - `image_tag_amd64` / `image_tag_x86`: fijan un tag de release concreto; vacío = último.
  - `run_vhd_test`: ejecuta la prueba de escritura en VHD (por defecto `true`).
  - `publish`: crea un Release en borrador con los ejecutables (por defecto `false`).
- Push de un tag `winstaller-v*`: compila ambas arquitecturas y publica el Release.

### Ejecutarlo

```powershell
# Compilación manual sin publicar (solo artifacts)
gh workflow run build-winstaller.yml -f arch=both -f run_vhd_test=true -f publish=false

# Compilación manual fijando releases de imagen concretos
gh workflow run build-winstaller.yml -f arch=both `
  -f image_tag_amd64=v1.4.2 -f image_tag_x86=v1.4.1

# Release oficial
git tag winstaller-v1.0.0
git push origin winstaller-v1.0.0
```

## Compilación local (opcional)

Requiere Windows x64 con .NET Framework 4.8 y una imagen base:

```powershell
cd WinStaller
powershell -NoProfile -ExecutionPolicy Bypass -File .\build.ps1 -Arch amd64 `
  -ImagePath D:\imagenes\msxcore-live-amd64.img
```

Consulta [WinStaller/README.es.md](WinStaller/README.es.md) para todos los detalles de
compilación, CLI y pruebas.

## Notas

- Las imágenes nunca se guardan en este repositorio: cada compilación las descarga de los
  releases oficiales y verifica sus checksums.
- Cada ejecución almacena ~1,27 GiB de artifacts (30 días de retención) y cada Release
  contiene ~1,27 GiB de assets; el límite de GitHub es 2 GiB por asset, así que ambos
  ejecutables caben.
- Los ejecutables aún no están firmados con Authenticode, así que SmartScreen puede avisar
  en la primera ejecución.
