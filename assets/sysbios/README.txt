SYSBIOS - openMSX machines, extensions and ROMs
================================================

English
-------

This folder lets you add openMSX user data from the MSXMEDIA folder, both on
the live system and on an installed system. openMSX cannot read these files
directly from MSXMEDIA, so /usr/local/bin/msx-sysbios links them into your
openMSX user folder (~/.openMSX/share) automatically when openMSX starts:

    SYSBIOS/machines/      openMSX machine definitions (*.xml) and optional subfolders
    SYSBIOS/extensions/    openMSX extension definitions (*.xml) and optional subfolders
    SYSBIOS/systemroms/    ROM files used by machines and extensions (subfolders allowed)
    SYSBIOS/default-machine.txt  machine started by default (optional; see below)
    SYSBIOS/README.txt     this file

On the live system MSXMEDIA is usually the USB partition mounted at
/home/msx/msx-media. On an installed system it is the local folder
/home/<user>/msx-media of the user created by the installer. In that case a
second USB partition labelled MSXMEDIA is mounted as USB-MSXMEDIA and its
SYSBIOS folder is also used as a read-only fallback (the local folder always
has priority).

After copying files into MSXMEDIA, restart openMSX (or run
/usr/local/bin/msx-sysbios and restart openMSX). Files on a FAT32 USB are
case-insensitive; avoid names that differ only in upper/lower case.

ADDING A MACHINE
----------------
1. Copy the machine XML file (for example MyMSX.xml) into SYSBIOS/machines/.
   If the XML uses relative paths (for example <filename>MyMSX/rom.rom</filename>),
   copy that subfolder inside SYSBIOS/machines/ too.
2. Copy its ROM files into SYSBIOS/systemroms/ (subfolders are allowed; openMSX
   finds them by filename and by the SHA-1 listed in the XML).
3. Restart openMSX and choose the machine from the F8 menu ->
   "More machines...", from the openMSX menu bar -> Machine -> Select MSX
   machine..., or from the openMSX console (F10) with: machine MyMSX

Included example: RainBIOS MSX1 (free firmware, BSD-3-Clause,
https://github.com/salvogendut/rainbios)
    machines/RainBIOS_MSX1.xml
    systemroms/rainbios_msx1.rom
    RainBIOS-LICENSES.txt
It appears in F8 -> "More machines..." as RainBIOS MSX1 [MSXMEDIA] and can be
used as a template for other machines.

DEFAULT MACHINE
---------------
Any machine listed in the F8 menu (the built-in MSX1, MSX2, MSX2+ and MSX
turbo R, or any extra machine from SYSBIOS) can be made the default machine:

1. Open the F8 menu and choose "Default: ..." (the label starts with "Default:").
   The submenu lists every machine available in F8, marking the current one
   with "[default]".
2. Select the machine you want. The choice is written to
   SYSBIOS/default-machine.txt on the active MSXMEDIA folder and the F8 menu
   updates its "[default]" mark.
3. Restart openMSX; the selected machine is then started automatically.

To return to the standard machine, open the same submenu and select "MSX1"
(it writes C-BIOS_MSX1 to default-machine.txt). The full openMSX OSD
menu and the console still switch machines for the current session only.

default-machine.txt format:
- One useful line with the exact machine ID, for example RainBIOS_MSX1 or
  C-BIOS_MSX2. The optional .xml suffix is accepted and removed.
- Blank lines and lines starting with # are ignored; spaces around the ID and
  Windows CRLF line endings are accepted. Only one useful line is allowed.
- Valid IDs are 1 to 64 characters: ASCII letters and digits, underscore, dot,
  plus and hyphen, starting with a letter or digit. Never put a path or Tcl/console
  commands in this file: its content is validated and never evaluated.
- Local SYSBIOS/default-machine.txt (MSXMEDIA/SYSBIOS) is read first. On the
  installed system, USB-MSXMEDIA/SYSBIOS/default-machine.txt is used as a
  lower-priority fallback only when the local file does not exist; the F8
  selector always writes the local file.
- The machine XML must be available (in SYSBIOS/machines and linked by
  msx-sysbios, or built in). If the file is missing, unreadable or invalid, or
  the machine is not available, the reason is logged in ~/openmsx.log (and the
  serial console when available) and C-BIOS_MSX1 is started.
- If the selected default machine fails to start, MSXCore tries C-BIOS_MSX1
  (when a different machine was selected).

Persistence:
- Installed system: the local folder is persistent; the marker survives
  reboots.
- Live system: the marker is persistent when live-boot persistence is enabled
  or the MSXMEDIA USB partition is mounted (writable FAT32). With a purely
  volatile live root the marker only lasts for the current session: the F8
  menu shows "Default: <id> (session)" and the selector header says "Default
  machine (not persistent)", and the log warns that changes will be lost on
  reboot.
- Live-boot persistence recommendation: to use the `msxpersistence` partition
  efficiently, prefer a high-speed USB device (USB 3 or higher); without
  persistence any USB device can be used.

Example with the included RainBIOS MSX1:
    F8 -> "Default: ..." -> "RainBIOS MSX1 ... [MSXMEDIA]"
or create SYSBIOS/default-machine.txt containing:
    RainBIOS_MSX1
Then restart openMSX. The next boot or start uses RainBIOS MSX1 by default.
To revert, choose MSX1 in the same submenu (or write C-BIOS_MSX1 in
default-machine.txt).

ADDING AN EXTENSION
-------------------
openMSX already includes many built-in extension definitions (FMPAC,
Carnivore2, GFX9000, IDE, etc.). Many of them need a ROM file: put that ROM
in SYSBIOS/systemroms/ with the exact filename and SHA-1 expected by openMSX.
If a ROM is missing, openMSX reports the required filename and SHA-1.

To add a new or custom extension:
1. Copy its XML file (for example MyExt.xml) into SYSBIOS/extensions/.
2. Copy the ROM files it needs, if any, into SYSBIOS/systemroms/.
3. Restart openMSX. The extension name is the XML filename without .xml
   (MyExt in the example). Insert it from the F8 menu -> "More extensions...",
   from the openMSX menu bar -> Media -> Extensions, or from the openMSX
   console (F10):
       ext MyExt          insert in the first free slot
       exta MyExt         insert in slot A
       extb MyExt         insert in slot B
       list_extensions    list inserted extensions
       remove_extension MyExt

Do not edit the built-in openMSX files: use SYSBIOS/extensions/ for your own
extension XMLs. The C-BIOS extensions that come with the system (C-BIOS_Disk,
C-BIOS_Disk_2drives, C-BIOS_MSX-DOS2 and C-BIOS_MSX-MUSIC) stay installed even
if SYSBIOS is removed.

LEGAL NOTE
----------
MSXCore does not include proprietary MSX BIOS/ROM files. Only free firmware
and ROMs are bundled (RainBIOS and C-BIOS 0.38, including its disk, MSX-DOS 2
and MSX-MUSIC ROMs). Use only ROM dumps that you are legally allowed to use.

------------------------------------------------------------

Español
-------

Esta carpeta permite añadir datos de usuario de openMSX desde la carpeta
MSXMEDIA, tanto en el sistema live como en el sistema instalado. openMSX no
puede leer estos ficheros directamente desde MSXMEDIA, por eso
/usr/local/bin/msx-sysbios los enlaza automáticamente en tu carpeta de usuario
de openMSX (~/.openMSX/share) al arrancar openMSX:

    SYSBIOS/machines/      definiciones de máquina de openMSX (*.xml) y subcarpetas opcionales
    SYSBIOS/extensions/    definiciones de extensión de openMSX (*.xml) y subcarpetas opcionales
    SYSBIOS/systemroms/    ficheros ROM usados por máquinas y extensiones (se permiten subcarpetas)
    SYSBIOS/default-machine.txt  máquina que arranca por defecto (opcional; ver abajo)
    SYSBIOS/README.txt     este fichero

En el sistema live, MSXMEDIA suele ser la partición USB montada en
/home/msx/msx-media. En el sistema instalado es la carpeta local
/home/<usuario>/msx-media del usuario creado por el instalador. En ese caso,
una segunda partición USB con la etiqueta MSXMEDIA se monta como USB-MSXMEDIA
y su carpeta SYSBIOS se usa también como respaldo de solo lectura (la carpeta
local siempre tiene prioridad).

Después de copiar ficheros en MSXMEDIA, reinicia openMSX (o ejecuta
/usr/local/bin/msx-sysbios y vuelve a abrir openMSX). En una memoria FAT32 no
se distinguen mayúsculas y minúsculas; evita nombres que solo difieran en eso.

AÑADIR UNA MÁQUINA
------------------
1. Copia el XML de la máquina (por ejemplo MiMSX.xml) en SYSBIOS/machines/.
   Si el XML usa rutas relativas (por ejemplo <filename>MiMSX/rom.rom</filename>),
   copia también esa subcarpeta dentro de SYSBIOS/machines/.
2. Copia sus ficheros ROM en SYSBIOS/systemroms/ (se permiten subcarpetas;
   openMSX los localiza por el nombre y por el SHA-1 indicado en el XML).
3. Reinicia openMSX y elige la máquina en el menú F8 ->
   "More machines...", en la barra de menú de openMSX -> Machine -> Select MSX
   machine..., o en la consola de openMSX (F10) con: machine MiMSX

Ejemplo incluido: RainBIOS MSX1 (firmware libre, BSD-3-Clause,
https://github.com/salvogendut/rainbios)
    machines/RainBIOS_MSX1.xml
    systemroms/rainbios_msx1.rom
    RainBIOS-LICENSES.txt
Aparece en F8 -> "More machines..." como RainBIOS MSX1 [MSXMEDIA] y sirve de
plantilla para otras máquinas.

MÁQUINA PREDETERMINADA
----------------------
Cualquier máquina listada en el menú F8 (las integradas MSX1, MSX2, MSX2+ y
MSX turbo R, o cualquier máquina extra de SYSBIOS) puede marcarse como máquina
predeterminada:

1. Abre el menú F8 y elige "Default: ..." (la etiqueta empieza por "Default:").
   El submenú lista todas las máquinas disponibles en F8 y marca la actual con
   "[default]".
2. Selecciona la máquina que quieras. La elección se guarda en
   SYSBIOS/default-machine.txt de la carpeta MSXMEDIA activa y el menú F8
   actualiza su marca "[default]".
3. Reinicia openMSX; a partir de entonces se arranca automáticamente la
   máquina elegida.

Para volver a la máquina estándar, abre el mismo submenú y elige "MSX1"
(escribe C-BIOS_MSX1 en default-machine.txt). El menú OSD completo de openMSX
y la consola siguen cambiando de máquina solo para la sesión actual.

Formato de default-machine.txt:
- Una línea útil con el ID exacto de la máquina, por ejemplo RainBIOS_MSX1 o
  C-BIOS_MSX2. El sufijo .xml opcional se acepta y se elimina.
- Las líneas vacías y las que empiezan por # se ignoran; se aceptan espacios
  alrededor del ID y finales de línea CRLF de Windows. Solo se permite una
  línea útil.
- Los ID válidos tienen de 1 a 64 caracteres: letras y dígitos ASCII, guion
  bajo, punto, signo más y guion, empezando por letra o dígito. Nunca pongas una ruta ni
  comandos Tcl/consola en este fichero: su contenido se valida y no se evalúa.
- Se lee primero SYSBIOS/default-machine.txt local (MSXMEDIA/SYSBIOS). En el
  sistema instalado, USB-MSXMEDIA/SYSBIOS/default-machine.txt se usa como
  respaldo de menor prioridad solo si no existe el fichero local; el selector
  F8 siempre escribe el fichero local.
- El XML de la máquina debe estar disponible (en SYSBIOS/machines y enlazado
  por msx-sysbios, o integrado). Si el fichero falta, no se puede leer o es
  inválido, o la máquina no está disponible, el motivo se anota en
  ~/openmsx.log (y en la consola serie si existe) y se arranca C-BIOS_MSX1.
- Si la máquina predeterminada falla al arrancar, MSXCore prueba C-BIOS_MSX1
  (cuando se había elegido otra máquina).

Persistencia:
- Sistema instalado: la carpeta local es persistente; el marcador sobrevive a
  los reinicios.
- Sistema live: el marcador es persistente cuando live-boot tiene persistencia
  activada o la partición USB MSXMEDIA está montada (FAT32 con escritura). Con
  una raíz live totalmente volátil el marcador solo dura la sesión actual: el
  menú F8 muestra "Default: <id> (session)" y la cabecera del selector dice
  "Default machine (not persistent)", y el log avisa de que los cambios se
  perderán al reiniciar.
- Recomendación para la persistencia de live-boot: para usar la partición
  `msxpersistence` de forma eficiente se recomienda preferentemente un
  dispositivo de alta velocidad (USB 3 o superior); sin persistencia se puede
  usar cualquier tipo de dispositivo USB.

Ejemplo con RainBIOS MSX1 incluido:
    F8 -> "Default: ..." -> "RainBIOS MSX1 ... [MSXMEDIA]"
o crea SYSBIOS/default-machine.txt con:
    RainBIOS_MSX1
Después reinicia openMSX; el siguiente arranque o reinicio usa RainBIOS MSX1
por defecto. Para volver, elige MSX1 en el mismo submenú (o escribe
C-BIOS_MSX1 en default-machine.txt).

AÑADIR UNA EXTENSIÓN
--------------------
openMSX ya incluye muchas definiciones de extensión (FMPAC, Carnivore2,
GFX9000, IDE, etc.). Muchas necesitan una ROM: copia esa ROM en
SYSBIOS/systemroms/ con el nombre y el SHA-1 exactos que espera openMSX. Si
falta una ROM, openMSX indica el nombre de fichero y el SHA-1 necesarios.

Para añadir una extensión nueva o personalizada:
1. Copia su XML (por ejemplo MiExt.xml) en SYSBIOS/extensions/.
2. Copia las ROMs que necesite, si las hay, en SYSBIOS/systemroms/.
3. Reinicia openMSX. El nombre de la extensión es el del fichero XML sin .xml
   (MiExt en el ejemplo). Insértala desde el menú F8 -> "More extensions...",
   desde la barra de menú de openMSX -> Media -> Extensions, o desde la
   consola de openMSX (F10):
       ext MiExt          insertar en el primer hueco libre
       exta MiExt         insertar en el slot A
       extb MiExt         insertar en el slot B
       list_extensions    ver las extensiones insertadas
       remove_extension MiExt

No edites los ficheros incluidos de openMSX: usa SYSBIOS/extensions/ para tus
propios XML de extensión. Las extensiones C-BIOS que vienen con el sistema
(C-BIOS_Disk, C-BIOS_Disk_2drives, C-BIOS_MSX-DOS2 y C-BIOS_MSX-MUSIC) siguen
instaladas aunque se borre SYSBIOS.

NOTA LEGAL
----------
MSXCore no incluye BIOS/ROMs propietarias de MSX. Solo se incluye firmware y
ROMs libres (RainBIOS y C-BIOS 0.38, incluidas sus ROMs de disco, MSX-DOS 2 y
MSX-MUSIC). Usa únicamente volcados de ROM que puedas utilizar legalmente.
