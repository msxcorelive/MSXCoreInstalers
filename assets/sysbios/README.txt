Alternative MSX machines (BIOS/ROMs)
====================================

This folder lets you load user-defined MSX machines (for example, machines
with free BIOS/ROMs or ROMs from your own collection) from the openMSX menu.

Layout:
  machines/     openMSX machine definition files (*.xml)
  systemroms/   ROMs used by those machines (openMSX finds them by SHA-1)

Included example: RainBIOS MSX1
  machines/RainBIOS_MSX1.xml      machine definition (free firmware)
  systemroms/rainbios_msx1.rom    RainBIOS MSX1 main ROM (32 KiB)
  RainBIOS-LICENSES.txt           license and third-party notices
  https://github.com/salvogendut/rainbios

It is ready to use: on boot it shows up in F8 -> More machines... tagged as
[MSXMEDIA]. You can replace or delete it and add your own machines by
following these steps:

1. Copy the machine XML (for example MyMSX.xml) into machines/.
   If the XML uses relative paths (for example <filename>MyMSX/rom.rom</filename>),
   also copy that subfolder inside machines/.
2. Copy the ROM files into systemroms/ (subfolders are allowed; openMSX
   locates them by the SHA-1 listed in the XML).
3. Restart openMSX or the computer. The added machine appears in the F8 menu:
   F8 -> More machines... (also in F8 -> General Menu -> Hardware... ->
   Change Machine... and in the top menu bar).

The machines built into MSXCore Live (MSX2 C-BIOS and MSX1 zerobas) already
include their free ROMs in the system; you do not need to add anything here
for them.
