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
extension XMLs. Extensions such as C-BIOS_Disk that come with the system stay
installed even if SYSBIOS is removed.

LEGAL NOTE
----------
MSXCore does not include proprietary MSX BIOS/ROM files. Only free firmware
and ROMs are bundled (RainBIOS, C-BIOS, zerobas and C-BIOS Disk). Use only
ROM dumps that you are legally allowed to use.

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
propios XML de extensión. Las extensiones que vienen con el sistema, como
C-BIOS_Disk, siguen instaladas aunque se borre SYSBIOS.

NOTA LEGAL
----------
MSXCore no incluye BIOS/ROMs propietarias de MSX. Solo se incluye firmware y
ROMs libres (RainBIOS, C-BIOS, zerobas y C-BIOS Disk). Usa únicamente volcados
de ROM que puedas utilizar legalmente.
