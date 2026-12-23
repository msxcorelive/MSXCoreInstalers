MSXMEDIA folders
================

ROM/        Cartridge ROM files (.rom)
CAS/        Cassette tape files (.cas)
DSK/        Disk image files (.dsk)
UTILES/     Any other file
SYSBIOS/    openMSX user data: machines/, extensions/, systemroms/
            and default-machine.txt (see SYSBIOS/README.txt)
LOCALDISK/  Local HDD/SSD partitions mounted automatically (when supported)

Copy files here from any operating system (FAT32 on the USB image). Other USB
drives connected to the system appear as subfolders inside msx-media named
after their volume label.

On the live system this folder is /home/msx/msx-media. On an installed system
it is /home/<user>/msx-media of the user created by the installer; a USB
drive labelled MSXMEDIA is mounted there as USB-MSXMEDIA. The Samba share and
the web manager expose the same folder.
