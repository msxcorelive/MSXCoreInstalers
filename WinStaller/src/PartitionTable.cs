using System;

namespace MSXCore.WinStaller
{
    internal sealed class PartitionEntry
    {
        public byte Boot;
        public byte Type;
        public uint StartLba;
        public uint Sectors;
        public byte[] Raw = new byte[16];
    }

    internal static class PartitionTable
    {
        public const int MbrSize = 512;
        public const byte TypeFat32Lba = 0x0C;
        public const byte TypeLinux = 0x83;

        public static PartitionEntry[] Parse(byte[] mbr)
        {
            if (mbr == null || mbr.Length < MbrSize)
                throw new ArgumentException("MBR is too small");
            if (mbr[510] != 0x55 || mbr[511] != 0xAA)
                throw new InvalidOperationException("MBR boot signature (55 AA) not found");

            PartitionEntry[] entries = new PartitionEntry[4];
            for (int i = 0; i < 4; i++)
            {
                PartitionEntry e = new PartitionEntry();
                int off = 446 + i * 16;
                Array.Copy(mbr, off, e.Raw, 0, 16);
                e.Boot = e.Raw[0];
                e.Type = e.Raw[4];
                e.StartLba = BitConverter.ToUInt32(e.Raw, 8);
                e.Sectors = BitConverter.ToUInt32(e.Raw, 12);
                entries[i] = e;
            }
            return entries;
        }

        public static byte[] BuildMbr(byte[] baseMbr, long msxStartSector, long msxSectors, long persistStartSector, long persistSectors)
        {
            if (baseMbr == null || baseMbr.Length < MbrSize)
                throw new ArgumentException("Base MBR is too small");
            byte[] mbr = new byte[MbrSize];
            Buffer.BlockCopy(baseMbr, 0, mbr, 0, MbrSize);
            if (mbr[510] != 0x55 || mbr[511] != 0xAA)
                throw new InvalidOperationException("Base MBR boot signature (55 AA) not found");

            // Entry 1 (ISO) and entry 2 (EFI) are kept exactly as in the image.
            WriteEntry(mbr, 2, 0x00, TypeFat32Lba, msxStartSector, msxSectors);
            if (persistSectors > 0)
            {
                // Standard 0x00 MBR boot indicator. Non-standard values such as 0x10
                // ("hidden") make Linux reject the whole MBR, so no MSXMEDIA partition
                // appears and udev cannot mount /home/msx/msx-media. Windows does not
                // mount ext2 (type 0x83), so the persistence partition still gets no
                // drive letter and only MSXMEDIA is assigned one.
                WriteEntry(mbr, 3, 0x00, TypeLinux, persistStartSector, persistSectors);
            }
            else
                Array.Clear(mbr, 446 + 3 * 16, 16);
            return mbr;
        }

        private static void WriteEntry(byte[] mbr, int index, byte boot, byte type, long startLba, long sectors)
        {
            if (startLba < 0 || sectors <= 0 || startLba > uint.MaxValue || sectors > uint.MaxValue)
                throw new InvalidOperationException("Partition entry out of MBR (32-bit LBA) range");
            int off = 446 + index * 16;
            mbr[off + 0] = boot;
            mbr[off + 1] = 0xFE;
            mbr[off + 2] = 0xFF;
            mbr[off + 3] = 0xFF;
            mbr[off + 4] = type;
            mbr[off + 5] = 0xFE;
            mbr[off + 6] = 0xFF;
            mbr[off + 7] = 0xFF;
            Array.Copy(BitConverter.GetBytes((uint)startLba), 0, mbr, off + 8, 4);
            Array.Copy(BitConverter.GetBytes((uint)sectors), 0, mbr, off + 12, 4);
        }
    }
}
