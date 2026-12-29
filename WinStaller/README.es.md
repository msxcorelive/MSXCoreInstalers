# MSXCore WinStaller

MSXCore WinStaller es una aplicación Windows GUI de un solo archivo que graba el área
ISO/EFI de MSXCore Live en un disco USB (o, solo tras una advertencia explícita, en un
disco interno), construye una partición FAT32 `MSXMEDIA` nueva (1.024 MiB por defecto o
un tamaño personalizado) y, opcionalmente, añade una partición ext2 `msxpersistence`. Se
compila en tres variantes: `-amd64` embebe `msxcore-live-amd64.img`, `-x86` embebe
`msxcore-live-x86.img` y `-modern-amd64` embebe `msxcore-modern-amd64.img`
(MSXCore_Modern). Todos los ejecutables funcionan en Windows de 64 bits; el sufijo
identifica el firmware MSXCore que graban.

Todo lo necesario en tiempo de ejecución está dentro del ejecutable seleccionado
`dist\MSXCore-WinStaller-<arch>.exe` (~604 MiB para amd64, ~607 MiB para x86, ~833 MiB
para modern-amd64): la
aplicación .NET WinForms, el icono de aplicación de disco HDD con flecha hacia dentro y el
tramo ISO/EFI correspondiente embebido al final del ejecutable. La partición FAT32
`MSXMEDIA` original de 1 GiB (que solo contiene ~56 KB de archivos reales, casi todo espacio
vacío) no se embebe; `MSXMEDIA` se genera en el disco de destino con el generador FAT32
interno en C#. No descarga nada de la red, no requiere Python/módulos de PowerShell ni WSL,
y solo usa APIs/herramientas incluidas en Windows (clases WMI Storage y, para asignar la
letra, el módulo Storage integrado de PowerShell).

> **ADVERTENCIA: HERRAMIENTA DESTRUCTIVA.** Escribir borra la tabla de particiones y los
> primeros ~604 MiB (amd64), ~607 MiB (x86) o ~833 MiB (modern-amd64) más las zonas de MSXMEDIA/persistencia del
> disco seleccionado. Se pierden todos los datos del disco de destino. Un disco USB se
> considera siempre extraíble; los discos internos están deshabilitados por defecto y
> requieren marcar una casilla roja explícita. El disco de sistema/arranque de Windows
> nunca se puede seleccionar ni escribir.

Documentación en inglés: [README.md](README.md).

## Uso (GUI)

1. Conecta el disco USB de destino (para las pruebas físicas se usó un USB de 30 GB).
2. Ejecuta `dist\MSXCore-WinStaller-amd64.exe`, `dist\MSXCore-WinStaller-x86.exe` o
   `dist\MSXCore-WinStaller-modern-amd64.exe`, según la edición oficial de MSXCore que
   quieras grabar. Pide permisos de
   administrador (UAC) porque bloquea/desmonta volúmenes y escribe directamente en
   `\\.\PhysicalDriveN`.
3. Selecciona el disco de destino en la lista:
   - **Disk**: número de disco físico (numeración del Administrador de discos de Windows).
   - **Model / device**: modelo/nombre.
   - **Size**: capacidad.
   - **Type / bus**: USB/interno, tipo de bus y MBR/GPT.
   - **Drive letters / labels**: volúmenes montados en ese disco, sistema de archivos y
     tamaño.
4. Opciones de `MSXMEDIA`:
   - **Sin marcar (por defecto)**: construye la partición FAT32 `MSXMEDIA` de 1.024 MiB por
     defecto con el árbol embebido (el mismo contenido que la imagen original, regenerado
     en lugar de copiado).
   - **Custom MSXMEDIA partition size**: construye desde cero una partición FAT32 del
     tamaño elegido (128-32768 MiB) con el árbol embebido: `ROM`, `CAS`, `DSK`, `UTILES`,
     `SYSBIOS` (`machines/RainBIOS_MSX1.xml`, `extensions/`, `systemroms/rainbios_msx1.rom`,
     `README.TXT` bilingüe y `RainBIOS-LICENSES.txt`), `LOCALDISK`, y `README.TXT` y
     `LEEME.TXT` en la raíz.
5. Casilla **Persistent system**: añade una partición ext2 con etiqueta `msxpersistence` de
   tamaño `floor(30% del espacio restante tras MSXMEDIA, en MiB)`. Mínimo 64 MiB, lo que
   exige unos 214 MiB libres tras `MSXMEDIA`. Contiene `/persistence.conf` con `/ union`.
   La partición usa el tipo Linux estándar `0x83` y el indicador de arranque MBR `0x00`;
   Windows no monta ext2, así que solo `MSXMEDIA` recibe letra, mientras que el contenido
   ext2 queda intacto para Linux / MSXCore. Para usar la persistencia de forma eficiente se
   recomienda preferentemente un dispositivo de alta velocidad (USB 3 o superior); sin
   persistencia se puede usar cualquier tipo de dispositivo USB.
6. Revisa **Layout preview** con los sectores/tamaños exactos y cualquier error del
   planificador.
7. Pulsa **START**, confirma la advertencia destructiva (dos veces si es un disco interno),
   espera a que termine y usa **Open MSXMEDIA** o la letra que indique la barra de estado.

Durante la escritura, la herramienta:

1. rechaza discos de sistema/arranque, de solo lectura u offline (y discos internos salvo
   que se permitan explícitamente);
2. bloquea/desmonta los volúmenes del disco de destino (si falla el bloqueo, cierra
   Explorador/antivirus que tengan archivos abiertos en el destino);
3. abre `\\.\PhysicalDriveN`, verifica su tamaño real y calcula el plan contra él;
4. escribe el MBR parcheado, la zona ISO/EFI (bytes 512..final del tramo embebido), la
   partición FAT32 `MSXMEDIA` recién generada y, opcionalmente, la partición ext2
   `msxpersistence`; vacía la caché de escritura y solicita `IOCTL_DISK_UPDATE_PROPERTIES`;
5. refresca el almacenamiento de Windows, asigna una letra libre (D:..Z:) a la partición
   `MSXMEDIA` (con fallback `diskpart rescan`), limpia cualquier ruta de acceso residual de
   Windows en la partición de persistencia si existe, espera a que se monte el volumen y
   avisa al Explorador.

## Diseño de particiones

Las dos compilaciones oficiales embeben estos tramos ISO/EFI:

| Compilación | Imagen embebida | Tramo ISO/EFI | Inicio de `MSXMEDIA` | `MSXMEDIA` por defecto | `.exe` final |
|---|---|---|---|---|---|
| amd64 | `msxcore-live-amd64.img` | 633.339.904 B (604 MiB) | sector 1.236.992 | 1.024 MiB | 633.537.600 B |
| x86 | `msxcore-live-x86.img` | 636.485.632 B (607 MiB) | sector 1.243.136 | 1.024 MiB | 636.683.328 B |
| modern-amd64 | `msxcore-modern-amd64.img` | leído del MBR de la imagen (873.463.808 B / 833 MiB para la imagen actual) | leído del MBR (sector 1.705.984) | 1.024 MiB | núcleo + tramo + footer (ver Release) |

SHA-256 del tramo embebido:

- amd64: `7da527ecacbfaccbc48016a6b8ecfeb4e8b9bafe628c518961f173fe156dd4e7` (SHA-256 de
  la imagen completa `msxcore-live-amd64.img`:
  `d6845c88e944601c021d303dd6735a971b94af34bb8ac78a6af7852794a7a949`).
- x86: `d1d4e40508a0201cf4ced0c70645f78a517bc90f6f3423669d5f69b5616f20d1` (SHA-256 de
  la imagen completa `msxcore-live-x86.img`:
  `f63f26d9587fc0975b7334b6856cca13345e56990e0db198a575baf3d46daa96`).
- modern-amd64: el SHA-256 del tramo y de la imagen se registran en el artifact del
  workflow `BUILD-INFO-modern-amd64.txt`; el tramo y la geometría de MSXMEDIA se leen del
  MBR de la imagen.

| Ranura MBR | Contenido | Inicio | Tamaño | Tipo |
|---|---|---|---|---|
| 1 | Zona ISO de MSXCore Live | sector 64 (32 KiB) | tramo menos 32 KiB: 1.236.928 sectores (amd64) o 1.243.072 sectores (x86) | `0x00` arrancable |
| 2 | Partición de sistema EFI | sector 540 (270 KiB) | 1.280 sectores (640 KiB) amd64, 832 sectores (416 KiB) x86 | `0xEF` |
| 3 | `MSXMEDIA` FAT32 | final del área ISO/EFI: sector 1.236.992 (amd64) o 1.243.136 (x86) | 1.024 MiB por defecto, o personalizado 128-32.768 MiB | `0x0C` |
| 4 | `msxpersistence` ext2 (opcional) | justo tras MSXMEDIA | 30% del espacio restante (MiB, redondeado abajo) | `0x83` |

El área ISO/EFI embebida son los primeros 604 MiB (amd64), 607 MiB (x86) o ~833 MiB
(modern-amd64) de la `.img` oficial correspondiente. La entrada de partición 3 del MBR de cada imagen define el tamaño
`MSXMEDIA` por defecto de 1.024 MiB; los sistemas de archivos FAT32 y ext2 se generan
internamente en C# (sin `mkfs`, `diskpart format`, WSL ni herramientas dependientes del
idioma). Los tipos de sistema de archivos del MBR usan los valores estándar indicados y son
reconocidos por Linux y Windows.

## Compilación

Requisitos en la máquina de compilación:

- Windows x64 con .NET Framework 4.8 (`csc.exe` en
  `%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\`).
- Esta disposición del repositorio (o indicar la ruta de la imagen):
  - `WinStaller\` (esta carpeta)
  - `assets\msxmedia\README.TXT` / `LEEME.TXT`, `assets\sysbios\...` y
    `assets\licenses\RainBIOS-LICENSES.txt`
  - imagen base: pasar `-ImagePath <archivo>`; el workflow de GitHub Actions descarga
    `msxcore-live-<arch>.img` del release oficial en una carpeta temporal y le pasa esa
    ruta explícitamente (no hace falta ninguna copia local de la imagen).

Compilar los ejecutables finales de un solo archivo (con manifiesto
`requireAdministrator`):

```powershell
cd C:\MSX-Proyects\MSXCore_Dinamic\WinStaller
powershell -NoProfile -ExecutionPolicy Bypass -File .\build.ps1 -Arch amd64
powershell -NoProfile -ExecutionPolicy Bypass -File .\build.ps1 -Arch x86
powershell -NoProfile -ExecutionPolicy Bypass -File .\build.ps1 -Arch modern-amd64
```

`build.cmd` usa amd64 por defecto; para la variante de firmware de 32 bits usa
`build.cmd -Arch x86` y para MSXCore_Modern `build.cmd -Arch modern-amd64`. Salida:

- `build\MSXCore-WinStaller-amd64.core.exe` - solo aplicación gestionada + recursos + icono
- `dist\MSXCore-WinStaller-amd64.exe` - núcleo + tramo ISO/EFI amd64 + footer (~604 MiB)
- `dist\MSXCore-WinStaller-amd64.exe.sha256`
- `build\MSXCore-WinStaller-x86.core.exe`
- `dist\MSXCore-WinStaller-x86.exe` - núcleo + tramo ISO/EFI x86 + footer (~607 MiB)
- `dist\MSXCore-WinStaller-x86.exe.sha256`
- `build\MSXCore-WinStaller-modern-amd64.core.exe`
- `dist\MSXCore-WinStaller-modern-amd64.exe` - núcleo + tramo ISO/EFI modern-amd64 + footer (~833 MiB)
- `dist\MSXCore-WinStaller-modern-amd64.exe.sha256`

Opciones:

```powershell
.\build.ps1 -Arch auto                  # deduce la arquitectura de -ImagePath; si no, amd64
.\build.ps1 -Arch x86                    # imagen oficial x86 + compilación x86
.\build.ps1 -Arch modern-amd64           # msxcore-modern-amd64.img oficial + build modern
.\build.ps1 -CoreOnly                   # solo compilar (sin copiar imagen, iteración rápida)
.\build.ps1 -AsInvoker                  # build de desarrollo sin elevación; crea build\MSXCore-WinStaller-<arch>.dev.exe
.\build.ps1 -ImagePath D:\ruta\msxcore-live-x86.img
```

El icono de la aplicación es `WinStaller\app.ico` (disco HDD con flecha hacia dentro,
multitamaño 16-256 px) y se compila en el núcleo con `/win32icon:` y se asigna a la ventana
principal. `build.ps1` extrae solo el tramo ISO/EFI (hasta el sector donde empieza la
partición 3 del MBR) de la `.img` base y embebe ese tramo.

El footer son 64 bytes añadidos después del tramo embebido:

- bytes 0..15: magic `MSXCORE-IMG-V1\0\0`
- bytes 16..23: offset del tramo en el ejecutable (int64)
- bytes 24..31: tamaño del tramo (int64, 633.339.904 B amd64 / 636.485.632 B x86)
- bytes 32..63: SHA-256 del tramo ISO/EFI embebido (32 bytes)

`EmbeddedImageSource` valida el magic y los límites y muestra la variante
correspondiente (`amd64`, `x86` o `modern-amd64`) en el título de la GUI y en la vista previa del layout; el
resto del layout (inicio del área ISO/EFI y tamaño `MSXMEDIA` por defecto de 1.024 MiB) se
lee del MBR del tramo.

`build\` y `dist\` están ignorados por `WinStaller\.gitignore`. La variante modern-amd64 usa
`msxcore-modern-amd64.img` de MSXCore_Modern; `build.ps1 -Arch modern-amd64` también busca
`..\MSXCore_Modern\msxcore-modern-amd64.img` y
`..\MSXCore_Modern\download\msxcore-modern-amd64.img` si no se pasa `-ImagePath`.

## Línea de comandos para desarrollo

El mismo ejecutable puede ejecutar diagnósticos/pruebas (imprimen en la consola adjunta;
para el ejecutable final `requireAdministrator`, lanzar desde consola elevada):

```text
MSXCore-WinStaller-<arch>.exe --help
MSXCore-WinStaller-<arch>.exe --version
MSXCore-WinStaller-<arch>.exe --list-disks
MSXCore-WinStaller-<arch>.exe --selftest-fat32 <file> <MiB>
MSXCore-WinStaller-<arch>.exe --selftest-ext2  <file> <MiB>
MSXCore-WinStaller-<arch>.exe --write-file <out.img> <diskMiB> [--msx-mib N] [--persist]
MSXCore-WinStaller-<arch>.exe --write-disk <N> [--msx-mib N] [--persist] [--allow-internal]
```

- `--selftest-fat32` / `--selftest-ext2` escriben imágenes de sistemas de archivos
  independientes; útiles con `fsck.fat`, `mdir`, `mtype`, `e2fsck`, `debugfs` en WSL/Linux.
- `--write-file` ejercita el escritor completo del layout (MBR, copia del tramo ISO,
  reconstrucción FAT32, ext2) sobre un archivo `.img`, sin tocar un disco físico.
- `--write-disk` es la ruta física destructiva que usa la GUI; requiere elevación para
  discos reales, rechaza discos internos salvo `--allow-internal`, y rechaza siempre el
  disco de sistema/arranque. No apuntar nunca al disco donde está Windows.

Se puede generar una versión de desarrollo sin elevación con `.\build.ps1 -AsInvoker`;
crea `build\MSXCore-WinStaller-<arch>.dev.exe` con la imagen embebida y sirve para
`--selftest-*`, `--write-file`, `--list-disks` y `--write-disk` (ejecutar desde consola
elevada para escrituras físicas).

## Notas de pruebas

Validado durante el desarrollo en Windows con herramientas WSL:

- Autotests FAT32 (`--selftest-fat32`, 128-2048 MiB): `fsck.fat -n` limpio; árboles y
  hashes mediante `mdir`/`mtype` coinciden con los assets embebidos; `README.TXT` y
  `LEEME.TXT` verificados; probados los cambios de tamaño de clúster.
- Autotests ext2 (`--selftest-ext2`, 64-2048 MiB): `e2fsck -fn` limpio; `debugfs` muestra
  etiqueta `msxpersistence` y `/persistence.conf` = `/ union`.
- Layouts completos con `--write-file`: MBR mediante `sfdisk -d`; tramo ISO/EFI comparado
  byte a byte con los primeros 633.339.904 B (amd64) o 636.485.632 B (x86) de la imagen
  oficial correspondiente; `MSXMEDIA` FAT32 extraída y comprobada con
  `fsck.fat`/`mdir`/`mtype` y hashes; verificados los layouts por defecto de 1.024 MiB y
  los personalizados de 128 MiB + persistencia ext2 (`e2fsck -fn`, `/persistence.conf` =
  `/ union`, ranura 4 del MBR tipo `0x83` con indicador de arranque estándar `0x00`).
- Comprobaciones de arranque en QEMU con MSXCore Live: las imágenes amd64 por defecto y
  personalizada de 128 MiB + persistencia, y la imagen x86 por defecto, son detectadas por
  udev y montadas en `/home/msx/msx-media` (`SYSBIOS: maquinas y ROMs de MSXMEDIA
  enlazadas`). Regresión corregida: un indicador de arranque MBR no estándar `0x10` en la
  ranura 4 hacía que Linux rechazara la tabla de particiones.
- Disco USB real (Disco 1, 30.000 MiB, USB, no sistema):
  - builds anteriores: `MSXMEDIA` personalizada de 128 MiB, sin persistencia;
    `MSXMEDIA` personalizada de 28.976 MiB (`spc=32`) + persistencia ext2 de 126 MiB
    (`e2fsck` limpio, `/persistence.conf` verificado); ejecución GUI completa elevada (se
    seleccionó el Disco 1, `MSXMEDIA` personalizada de 2.048 MiB, se pulsó START y se
    confirmó el aviso; se asignó `D:` y los archivos coincidieron con los hashes incluidos);
  - ejecutables finales por arquitectura, tanto `MSXCore-WinStaller-amd64.exe` como
    `MSXCore-WinStaller-x86.exe`:
    - `MSXMEDIA` por defecto de 1.024 MiB regenerada como FAT32 (letra `D:` asignada;
      hashes de todos los archivos embebidos y `README.TXT`/`LEEME.TXT` verificados);
    - `MSXMEDIA` personalizada de 128 MiB + `msxpersistence` ext2 (ranura 4 del MBR con tipo
      `0x83` e indicador de arranque estándar `0x00`, sin letra asignada a persistencia;
      archivos y hashes de `D:` verificados);
  - pruebas de humo elevadas de la GUI para ambos ejecutables finales: títulos `MSXCore
    WinStaller (amd64)` y `MSXCore WinStaller (x86)`, icono de HDD con flecha, etiquetas y
    vista previa del layout superadas.
  El disco del sistema de Windows no se toca en las pruebas.

## Seguridad y limitaciones

- Solo Windows x64. Requiere permisos de administrador para escrituras reales.
- Solo layout MBR; los discos GPT existentes se sobrescriben con el layout MBR.
- `MSXMEDIA` FAT32 está limitada a 32.768 MiB (rango del planificador 128-32.768 MiB).
- Si se activa persistencia debe haber al menos ~214 MiB libres tras `MSXMEDIA`; el tamaño
  de persistencia se redondea hacia abajo a MiB enteros y es como mínimo 64 MiB.
- Si no se puede bloquear un volumen, cierra programas/ventanas que usen la unidad de
  destino y reintenta.
- Algunos puentes USB/lectores de tarjetas no admiten bloqueo de volumen en crudo; si
  Windows deniega el acceso, cierra ventanas del Explorador o reconecta la unidad. No
  desconectes la unidad durante la escritura.
- Los discos internos solo se habilitan con la casilla de advertencia explícita; los discos
  de sistema/arranque siguen bloqueados por flags de WMI y comprobaciones adicionales.
- Los assets de firmware de MSXCore / MSXCore_Modern embebidos en `SYSBIOS` conservan sus licencias;
  ver `assets\licenses\RainBIOS-LICENSES.txt` en el repositorio.
