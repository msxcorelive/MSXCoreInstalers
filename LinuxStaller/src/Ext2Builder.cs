using System;
using System.Text;

namespace MSXCore.Staller
{
    internal static class Ext2Builder
    {
        public static void Build(IBlockTarget target, long partitionOffset, long partitionBytes, string label, byte[] content)
        {
            const int BS = 4096;
            const int BPG = 8 * BS;             // 32768 blocks per group
            const int INODES_PER_GROUP = 2048;
            const int INODE_SIZE = 128;

            if (partitionBytes % BS != 0)
                throw new ArgumentException("ext2 partition size must be a multiple of 4096 bytes");
            if (content == null) content = new byte[0];
            if (content.Length > BS)
                throw new ArgumentException("ext2 file content must fit in one 4 KiB block");

            long blocksLong = partitionBytes / BS;
            if (blocksLong < 64 || blocksLong > uint.MaxValue)
                throw new InvalidOperationException("ext2 partition size out of supported range");
            uint blocks = (uint)blocksLong;
            long groupsLong = ((long)blocks + BPG - 1) / BPG;
            if (groupsLong > 65535)
                throw new InvalidOperationException("ext2 partition has too many block groups");
            int groups = (int)groupsLong;
            int gdtBlocks = (groups * 32 + BS - 1) / BS;
            int inodeTableBlocks = (INODES_PER_GROUP * INODE_SIZE + BS - 1) / BS; // 64
            int meta = 1 + gdtBlocks + 1 + 1 + inodeTableBlocks;
            if (meta >= BPG)
                throw new InvalidOperationException("ext2 metadata exceeds block group size");
            int totalInodes = groups * INODES_PER_GROUP;

            int[] freeBlocks = new int[groups];
            long freeBlocksTotal = 0;
            for (int g = 0; g < groups; g++)
            {
                long gstart = (long)g * BPG;
                long gblocks = Math.Min((long)BPG, (long)blocks - gstart);
                long used = meta + (g == 0 ? 2 : 0);
                long free = gblocks - used;
                if (free < 0) throw new InvalidOperationException("ext2 block group is too small for metadata");
                freeBlocks[g] = (int)free;
                freeBlocksTotal += free;
            }

            uint now = (uint)(DateTime.UtcNow - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalSeconds;
            // UUID v4 unico por particion: un UUID fijo hace colisionar dos
            // memorias persistentes conectadas a la vez (blkid/systemd).
            byte[] uuid = NewUuid();

            // Superblock (1024 bytes)
            byte[] sb = new byte[1024];
            Util.U32(sb, 0x00, (uint)totalInodes);
            Util.U32(sb, 0x04, blocks);
            Util.U32(sb, 0x08, 0);
            Util.U32(sb, 0x0C, (uint)freeBlocksTotal);
            Util.U32(sb, 0x10, (uint)(totalInodes - 11));
            Util.U32(sb, 0x14, 0);                 // first_data_block
            Util.U32(sb, 0x18, 2);                 // log_block_size = 4096
            Util.U32(sb, 0x1C, 2);
            Util.U32(sb, 0x20, BPG);
            Util.U32(sb, 0x24, BPG);
            Util.U32(sb, 0x28, INODES_PER_GROUP);
            Util.U32(sb, 0x2C, 0);                 // mtime
            Util.U32(sb, 0x30, now);               // wtime
            Util.U16(sb, 0x34, 0);                 // mnt_count
            Util.U16(sb, 0x36, 0xFFFF);            // max_mnt_count
            Util.U16(sb, 0x38, 0xEF53);            // magic
            Util.U16(sb, 0x3A, 1);                 // state clean
            Util.U16(sb, 0x3C, 1);                 // errors continue
            Util.U16(sb, 0x3E, 0);                 // minor rev
            Util.U32(sb, 0x40, now);               // lastcheck
            Util.U32(sb, 0x44, 0);                 // checkinterval
            Util.U32(sb, 0x48, 0);                 // creator os linux
            Util.U32(sb, 0x4C, 1);                 // rev level dynamic
            Util.U16(sb, 0x50, 0);
            Util.U16(sb, 0x52, 0);
            Util.U32(sb, 0x54, 11);                // first_ino
            Util.U16(sb, 0x58, INODE_SIZE);
            Util.U16(sb, 0x5A, 0);                 // block_group_nr
            Util.U32(sb, 0x5C, 0);                 // feature_compat
            Util.U32(sb, 0x60, 0x0002);            // feature_incompat: filetype
            Util.U32(sb, 0x64, 0);                 // feature_ro_compat
            Buffer.BlockCopy(uuid, 0, sb, 0x68, 16);
            byte[] labelBytes = Encoding.ASCII.GetBytes(label ?? "");
            Buffer.BlockCopy(labelBytes, 0, sb, 0x78, Math.Min(labelBytes.Length, 16));

            // Group descriptor table
            byte[] gdt = new byte[gdtBlocks * BS];
            for (int g = 0; g < groups; g++)
            {
                long gstart = (long)g * BPG;
                uint blockBitmapBlock = (uint)(gstart + 1 + gdtBlocks);
                uint inodeBitmapBlock = blockBitmapBlock + 1;
                uint inodeTableBlock = inodeBitmapBlock + 1;
                int off = g * 32;
                Util.U32(gdt, off + 0, blockBitmapBlock);
                Util.U32(gdt, off + 4, inodeBitmapBlock);
                Util.U32(gdt, off + 8, inodeTableBlock);
                Util.U16(gdt, off + 12, (ushort)freeBlocks[g]);
                Util.U16(gdt, off + 14, (ushort)(INODES_PER_GROUP - (g == 0 ? 11 : 0)));
                Util.U16(gdt, off + 16, (ushort)(g == 0 ? 1 : 0));
                Util.U16(gdt, off + 18, 0);
            }

            // Bitmaps
            byte[][] blockBitmaps = new byte[groups][];
            byte[][] inodeBitmaps = new byte[groups][];
            for (int g = 0; g < groups; g++)
            {
                long gstart = (long)g * BPG;
                int gblocks = (int)Math.Min((long)BPG, (long)blocks - gstart);
                byte[] bb = new byte[BS];
                int nused = meta + (g == 0 ? 2 : 0);
                for (int i = 0; i < nused; i++) SetBit(bb, i);
                for (int i = gblocks; i < BPG; i++) SetBit(bb, i);
                blockBitmaps[g] = bb;

                byte[] ib = new byte[BS];
                if (g == 0)
                {
                    for (int i = 0; i < 11; i++) SetBit(ib, i);
                }
                for (int i = INODES_PER_GROUP; i < BPG; i++) SetBit(ib, i);
                inodeBitmaps[g] = ib;
            }

            // Inode table for group 0
            byte[] inodeTable = new byte[inodeTableBlocks * BS];
            // Groups > 0 have no allocated inodes yet, but their inode tables must
            // still be zeroed. Otherwise stale bytes from the previous contents of
            // the partition are interpreted as garbage inodes by e2fsck.
            byte[] emptyInodeTable = new byte[inodeTableBlocks * BS];
            uint rootBlock = (uint)meta;
            uint fileBlock = (uint)(meta + 1);
            byte[] rootInode = MakeInode(0x41ED, BS, 2, BS / 512, rootBlock, now);
            byte[] fileInode = MakeInode(0x81A4, content.Length, 1, BS / 512, fileBlock, now);
            Buffer.BlockCopy(rootInode, 0, inodeTable, 1 * INODE_SIZE, INODE_SIZE);   // inode 2
            Buffer.BlockCopy(fileInode, 0, inodeTable, 10 * INODE_SIZE, INODE_SIZE);  // inode 11

            // Root directory block
            byte[] rootData = new byte[BS];
            WriteDirEntry(rootData, 0, 2, 12, 2, ".");
            WriteDirEntry(rootData, 12, 2, 12, 2, "..");
            WriteDirEntry(rootData, 24, 11, BS - 24, 1, "persistence.conf");

            // File data block
            byte[] fileData = new byte[BS];
            Buffer.BlockCopy(content, 0, fileData, 0, content.Length);

            for (int g = 0; g < groups; g++)
            {
                long gstart = (long)g * BPG;
                long gbyte = partitionOffset + gstart * BS;
                byte[] sbCopy = new byte[1024];
                Buffer.BlockCopy(sb, 0, sbCopy, 0, 1024);
                Util.U16(sbCopy, 0x5A, (ushort)g);
                if (g == 0)
                    target.Write(gbyte + 1024, sb, 0, sb.Length);
                else
                    target.Write(gbyte, sbCopy, 0, sbCopy.Length);
                target.Write(gbyte + BS, gdt, 0, gdt.Length);

                long blockBitmapBlock = gstart + 1 + gdtBlocks;
                long inodeBitmapBlock = blockBitmapBlock + 1;
                long inodeTableBlock = inodeBitmapBlock + 1;
                target.Write(partitionOffset + blockBitmapBlock * BS, blockBitmaps[g], 0, BS);
                target.Write(partitionOffset + inodeBitmapBlock * BS, inodeBitmaps[g], 0, BS);
                if (g == 0)
                {
                    target.Write(partitionOffset + inodeTableBlock * BS, inodeTable, 0, inodeTable.Length);
                    target.Write(partitionOffset + (long)rootBlock * BS, rootData, 0, BS);
                    target.Write(partitionOffset + (long)fileBlock * BS, fileData, 0, BS);
                }
                else
                {
                    target.Write(partitionOffset + inodeTableBlock * BS, emptyInodeTable, 0, emptyInodeTable.Length);
                }
            }
        }

        private static byte[] NewUuid()
        {
            // Guid.ToByteArray() guarda los tres primeros campos en little-endian;
            // el UUID de ext2 es el formato RFC 4122 en orden de bytes.
            byte[] g = Guid.NewGuid().ToByteArray();
            byte[] u = new byte[16];
            u[0] = g[3]; u[1] = g[2]; u[2] = g[1]; u[3] = g[0];
            u[4] = g[5]; u[5] = g[4];
            u[6] = g[7]; u[7] = g[6];
            for (int i = 8; i < 16; i++) u[i] = g[i];
            return u;
        }

        private static void SetBit(byte[] buf, int bit)
        {
            buf[bit >> 3] |= (byte)(1 << (bit & 7));
        }

        private static byte[] MakeInode(ushort mode, int size, ushort links, int blocks512, uint block0, uint now)
        {
            byte[] ino = new byte[128];
            Util.U16(ino, 0, mode);
            Util.U16(ino, 2, 0);              // uid
            Util.U32(ino, 4, (uint)size);
            Util.U32(ino, 8, now);            // atime
            Util.U32(ino, 12, now);           // ctime
            Util.U32(ino, 16, now);           // mtime
            Util.U32(ino, 20, 0);             // dtime
            Util.U16(ino, 24, 0);             // gid
            Util.U16(ino, 26, links);
            Util.U32(ino, 28, (uint)blocks512);
            Util.U32(ino, 32, 0);             // flags
            Util.U32(ino, 40, block0);        // block[0]
            return ino;
        }

        private static void WriteDirEntry(byte[] buf, int offset, uint inode, int recLen, byte fileType, string name)
        {
            byte[] nb = Encoding.ASCII.GetBytes(name);
            Util.U32(buf, offset, inode);
            Util.U16(buf, offset + 4, (ushort)recLen);
            buf[offset + 6] = (byte)nb.Length;
            buf[offset + 7] = fileType;
            Buffer.BlockCopy(nb, 0, buf, offset + 8, nb.Length);
        }
    }
}
