using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace MSXCore.WinStaller
{
    internal sealed class FatNode
    {
        public string Name;
        public bool IsDir;
        public byte[] Content;
        public List<FatNode> Children = new List<FatNode>();
        public byte[] ShortName;
        public bool NeedsLfn;
        public int FirstCluster;
        public int NClusters;
        public int EntriesBytes;

        public static FatNode Dir(string name, params FatNode[] children)
        {
            FatNode n = new FatNode();
            n.Name = name;
            n.IsDir = true;
            n.Content = new byte[0];
            if (children != null)
            {
                for (int i = 0; i < children.Length; i++) n.Children.Add(children[i]);
            }
            return n;
        }

        public static FatNode File(string name, byte[] content)
        {
            FatNode n = new FatNode();
            n.Name = name;
            n.IsDir = false;
            n.Content = content != null ? content : new byte[0];
            return n;
        }
    }

    internal static class Fat32Builder
    {
        private static readonly HashSet<string> ReservedNames = new HashSet<string>(new string[] {
            "CON","PRN","AUX","NUL",
            "COM1","COM2","COM3","COM4","COM5","COM6","COM7","COM8","COM9",
            "LPT1","LPT2","LPT3","LPT4","LPT5","LPT6","LPT7","LPT8","LPT9"
        });

        private static bool IsValid83Char(char c)
        {
            if ((c >= '0' && c <= '9') || (c >= 'A' && c <= 'Z') || (c >= 'a' && c <= 'z')) return true;
            return "$%'-_@~`!(){}^#&".IndexOf(c) >= 0;
        }

        private static string Clean83(string s, int maxLen)
        {
            StringBuilder sb = new StringBuilder();
            for (int i = 0; i < s.Length && sb.Length < maxLen; i++)
            {
                char c = s[i];
                if (IsValid83Char(c)) sb.Append(c);
            }
            return sb.ToString();
        }

        private static byte[] ChooseShortName(string name, HashSet<string> used, out bool needsLfn)
        {
            string up = name.ToUpperInvariant();
            int dot = up.LastIndexOf('.');
            string baseName = dot >= 0 ? up.Substring(0, dot) : up;
            string ext = dot >= 0 ? up.Substring(dot + 1) : "";

            bool can83 = baseName.Length >= 1 && baseName.Length <= 8 && ext.Length <= 3;
            if (can83)
            {
                for (int i = 0; i < baseName.Length; i++) if (!IsValid83Char(baseName[i])) { can83 = false; break; }
            }
            if (can83)
            {
                for (int i = 0; i < ext.Length; i++) if (!IsValid83Char(ext[i])) { can83 = false; break; }
            }
            if (can83 && !ReservedNames.Contains(baseName) && name == up)
            {
                string candidate = baseName.PadRight(8, ' ') + ext.PadRight(3, ' ');
                if (!used.Contains(candidate))
                {
                    used.Add(candidate);
                    needsLfn = false;
                    return Encoding.ASCII.GetBytes(candidate);
                }
            }

            // Lossy 8.3 alias with numeric tail.
            int rdot = name.LastIndexOf('.');
            string rawBase = rdot >= 0 ? name.Substring(0, rdot) : name;
            string rawExt = rdot >= 0 ? name.Substring(rdot + 1) : "";
            string cb = Clean83(rawBase.ToUpperInvariant(), 8);
            string ce = Clean83(rawExt.ToUpperInvariant(), 3);
            if (cb.Length == 0) cb = "_";
            for (int n = 1; n < 10000; n++)
            {
                string tail = "~" + n.ToString(CultureInfo.InvariantCulture);
                int maxBase = 8 - tail.Length;
                if (maxBase < 1) break;
                string b = cb.Substring(0, Math.Min(cb.Length, maxBase)) + tail;
                b = b.PadRight(8, ' ');
                string candidate = b + ce.PadRight(3, ' ');
                if (!used.Contains(candidate))
                {
                    used.Add(candidate);
                    needsLfn = true;
                    return Encoding.ASCII.GetBytes(candidate);
                }
            }
            throw new InvalidOperationException("Cannot generate a short name for " + name);
        }

        private static byte LfnChecksum(byte[] short11)
        {
            byte sum = 0;
            for (int i = 0; i < short11.Length; i++)
            {
                sum = (byte)((((sum & 1) << 7) + (sum >> 1) + short11[i]) & 0xFF);
            }
            return sum;
        }

        private static int CountLfnEntries(string name)
        {
            int n = (name.Length + 12) / 13;
            return n < 1 ? 1 : n;
        }

        private static List<byte[]> BuildLfnEntries(string name, byte[] short11)
        {
            List<ushort> units = new List<ushort>();
            for (int i = 0; i < name.Length; i++) units.Add((ushort)name[i]);
            List<List<ushort>> chunks = new List<List<ushort>>();
            for (int i = 0; i < units.Count; i += 13)
            {
                List<ushort> c = new List<ushort>();
                int take = Math.Min(13, units.Count - i);
                for (int j = 0; j < take; j++) c.Add(units[i + j]);
                chunks.Add(c);
            }
            if (chunks.Count == 0) chunks.Add(new List<ushort>());
            List<ushort> last = chunks[chunks.Count - 1];
            if (last.Count < 13)
            {
                last.Add(0);
                while (last.Count < 13) last.Add(0xFFFF);
            }
            byte chk = LfnChecksum(short11);
            List<byte[]> result = new List<byte[]>();
            int count = chunks.Count;
            for (int idx = count; idx >= 1; idx--)
            {
                List<ushort> c = chunks[idx - 1];
                while (c.Count < 13) c.Add(0xFFFF);
                byte[] e = new byte[32];
                e[0] = (byte)(idx | (idx == count ? 0x40 : 0));
                for (int j = 0; j < 5; j++) Util.U16(e, 1 + j * 2, c[j]);
                e[11] = 0x0F;
                e[12] = 0;
                e[13] = chk;
                for (int j = 0; j < 6; j++) Util.U16(e, 14 + j * 2, c[5 + j]);
                Util.U16(e, 26, 0);
                for (int j = 0; j < 2; j++) Util.U16(e, 28 + j * 2, c[11 + j]);
                result.Add(e);
            }
            return result;
        }

        private static byte[] ShortEntry(byte[] short11, byte attr, int cluster, uint size, ushort time, ushort date)
        {
            byte[] e = new byte[32];
            Buffer.BlockCopy(short11, 0, e, 0, 11);
            e[11] = attr;
            e[12] = 0;
            e[13] = 0;
            Util.U16(e, 14, time);
            Util.U16(e, 16, date);
            Util.U16(e, 18, date);
            Util.U16(e, 20, (ushort)(((uint)cluster >> 16) & 0xFFFF));
            Util.U16(e, 22, time);
            Util.U16(e, 24, date);
            Util.U16(e, 26, (ushort)((uint)cluster & 0xFFFF));
            Util.U32(e, 28, size);
            return e;
        }

        private static ushort FatTime(DateTime dt)
        {
            int sec = dt.Second / 2;
            return (ushort)((dt.Hour << 11) | (dt.Minute << 5) | sec);
        }

        private static ushort FatDate(DateTime dt)
        {
            int year = dt.Year < 1980 ? 1980 : (dt.Year > 2107 ? 2107 : dt.Year);
            return (ushort)(((year - 1980) << 9) | (dt.Month << 5) | dt.Day);
        }

        private static void AssignNames(FatNode node)
        {
            HashSet<string> used = new HashSet<string>();
            for (int i = 0; i < node.Children.Count; i++)
            {
                FatNode ch = node.Children[i];
                bool lfn;
                ch.ShortName = ChooseShortName(ch.Name, used, out lfn);
                ch.NeedsLfn = lfn;
                if (ch.IsDir) AssignNames(ch);
            }
        }

        private static void ComputeDirSizes(FatNode node, bool isRoot)
        {
            int total = isRoot ? 32 : 64; // root: volume label; subdir: '.' and '..'
            for (int i = 0; i < node.Children.Count; i++)
            {
                FatNode ch = node.Children[i];
                if (ch.NeedsLfn) total += CountLfnEntries(ch.Name) * 32;
                total += 32;
                if (ch.IsDir) ComputeDirSizes(ch, false);
            }
            node.EntriesBytes = total;
        }

        private static int Alloc(uint[] fat, ref int next, int count)
        {
            int first = next;
            for (int k = 0; k < count; k++)
            {
                int c = next + k;
                if (c < 2 || c >= fat.Length)
                    throw new InvalidOperationException("FAT32 cluster allocation out of range");
                fat[c] = (k < count - 1) ? (uint)(c + 1) : 0x0FFFFFFF;
            }
            next += count;
            return first;
        }

        private static void AllocateContents(FatNode node, uint[] fat, ref int next, int clusterSize)
        {
            for (int i = 0; i < node.Children.Count; i++)
            {
                FatNode ch = node.Children[i];
                if (ch.IsDir)
                {
                    AllocateContents(ch, fat, ref next, clusterSize);
                    int nc = (ch.EntriesBytes + clusterSize - 1) / clusterSize;
                    if (nc < 1) nc = 1;
                    ch.NClusters = nc;
                    ch.FirstCluster = Alloc(fat, ref next, nc);
                }
                else
                {
                    int len = ch.Content != null ? ch.Content.Length : 0;
                    int nc = len == 0 ? 0 : (len + clusterSize - 1) / clusterSize;
                    ch.NClusters = nc;
                    if (nc > 0) ch.FirstCluster = Alloc(fat, ref next, nc);
                    else ch.FirstCluster = 0;
                }
            }
        }

        private static byte[] BuildDirBuffer(FatNode node, FatNode parent, bool isRoot, int clusterSize,
            string label, ushort time, ushort date)
        {
            byte[] buf = new byte[node.NClusters * clusterSize];
            int pos = 0;
            if (isRoot)
            {
                byte[] lab = new byte[32];
                byte[] labName = Util.AsciiPadded(label.ToUpperInvariant(), 11);
                for (int i = 0; i < 11; i++) lab[i] = labName[i] == 0 ? (byte)' ' : labName[i];
                lab[11] = 0x08;
                Buffer.BlockCopy(lab, 0, buf, pos, 32);
                pos += 32;
            }
            else
            {
                byte[] dot = Encoding.ASCII.GetBytes(".          ");
                byte[] dotdot = Encoding.ASCII.GetBytes("..         ");
                byte[] eDot = ShortEntry(dot, 0x10, node.FirstCluster, 0, time, date);
                int upCluster = (parent == null || parent.Name.Length == 0) ? 0 : parent.FirstCluster;
                byte[] eDotDot = ShortEntry(dotdot, 0x10, upCluster, 0, time, date);
                Buffer.BlockCopy(eDot, 0, buf, pos, 32); pos += 32;
                Buffer.BlockCopy(eDotDot, 0, buf, pos, 32); pos += 32;
            }
            for (int i = 0; i < node.Children.Count; i++)
            {
                FatNode ch = node.Children[i];
                if (ch.NeedsLfn)
                {
                    List<byte[]> lfn = BuildLfnEntries(ch.Name, ch.ShortName);
                    for (int j = 0; j < lfn.Count; j++)
                    {
                        if (pos + 32 > buf.Length) throw new InvalidOperationException("Directory buffer overflow");
                        Buffer.BlockCopy(lfn[j], 0, buf, pos, 32);
                        pos += 32;
                    }
                }
                if (pos + 32 > buf.Length) throw new InvalidOperationException("Directory buffer overflow");
                byte attr = ch.IsDir ? (byte)0x10 : (byte)0x20;
                int cl = ch.IsDir ? ch.FirstCluster : (ch.Content != null && ch.Content.Length > 0 ? ch.FirstCluster : 0);
                uint size = ch.IsDir ? 0 : (uint)(ch.Content != null ? ch.Content.Length : 0);
                byte[] se = ShortEntry(ch.ShortName, attr, cl, size, time, date);
                Buffer.BlockCopy(se, 0, buf, pos, 32);
                pos += 32;
            }
            return buf;
        }

        private static void WriteAt(IBlockTarget target, long offset, byte[] data)
        {
            target.Write(offset, data, 0, data.Length);
        }

        private static void WriteTree(FatNode node, IBlockTarget target, long partitionOffset, long dataStart,
            int spc, int clusterSize, string label, ushort time, ushort date)
        {
            for (int i = 0; i < node.Children.Count; i++)
            {
                FatNode ch = node.Children[i];
                if (ch.IsDir)
                {
                    byte[] db = BuildDirBuffer(ch, node, false, clusterSize, label, time, date);
                    long off = partitionOffset + (dataStart + (long)(ch.FirstCluster - 2) * spc) * 512L;
                    WriteAt(target, off, db);
                    WriteTree(ch, target, partitionOffset, dataStart, spc, clusterSize, label, time, date);
                }
                else if (ch.Content != null && ch.Content.Length > 0)
                {
                    byte[] padded = new byte[ch.NClusters * clusterSize];
                    Buffer.BlockCopy(ch.Content, 0, padded, 0, ch.Content.Length);
                    long off = partitionOffset + (dataStart + (long)(ch.FirstCluster - 2) * spc) * 512L;
                    WriteAt(target, off, padded);
                }
            }
        }

        public static void Build(IBlockTarget target, long partitionOffset, long partitionBytes, string label, FatNode root)
        {
            const int BPS = 512;
            if (partitionBytes % BPS != 0) throw new ArgumentException("FAT32 partition size must be a multiple of 512 bytes");
            long total = partitionBytes / BPS;
            int mib = (int)(partitionBytes / (1024L * 1024L));

            int spc;
            if (mib <= 260) spc = 1;
            else if (partitionBytes <= 8L * 1024L * 1024L * 1024L) spc = 8;
            else if (partitionBytes <= 16L * 1024L * 1024L * 1024L) spc = 16;
            else if (partitionBytes <= 32L * 1024L * 1024L * 1024L) spc = 32;
            else spc = 64;

            const int reserved = 32;
            long fat = 1;
            while (true)
            {
                long dataSectors = total - reserved - 2 * fat;
                long cl = dataSectors / spc;
                long need = ((cl + 2) * 4 + 511) / 512;
                if (need == fat) break;
                fat = need;
            }
            long dataStart = reserved + 2 * fat;
            long clustersLong = (total - dataStart) / spc;
            if (clustersLong < 65525)
                throw new InvalidOperationException("Volume is too small for FAT32 (" + clustersLong + " clusters)");
            if (clustersLong + 2 > int.MaxValue || fat > int.MaxValue)
                throw new InvalidOperationException("Volume is too large for this FAT32 builder");
            int clusters = (int)clustersLong;
            int fatSectors = (int)fat;
            int clusterSize = spc * BPS;

            if (root == null || !root.IsDir) throw new ArgumentException("FAT32 root must be a directory node");
            if (root.Name == null) root.Name = "";

            AssignNames(root);
            ComputeDirSizes(root, true);

            uint[] fatArr = new uint[clusters + 2];
            fatArr[0] = 0x0FFFFFF8;
            fatArr[1] = 0x0FFFFFFF;
            int nextCluster = 2;
            root.FirstCluster = 2;
            root.NClusters = Math.Max(1, (root.EntriesBytes + clusterSize - 1) / clusterSize);
            Alloc(fatArr, ref nextCluster, root.NClusters); // will be cluster 2
            AllocateContents(root, fatArr, ref nextCluster, clusterSize);

            int allocated = nextCluster - 2;
            int freeClusters = clusters - allocated;
            if (freeClusters < 0) throw new InvalidOperationException("Not enough clusters on FAT32 volume");

            DateTime now = DateTime.Now;
            ushort time = FatTime(now);
            ushort date = FatDate(now);

            // Boot sector
            byte[] bs = new byte[512];
            bs[0] = 0xEB; bs[1] = 0x58; bs[2] = 0x90;
            byte[] oem = Encoding.ASCII.GetBytes("MSXWIN  ");
            Buffer.BlockCopy(oem, 0, bs, 3, 8);
            Util.U16(bs, 11, BPS);
            bs[13] = (byte)spc;
            Util.U16(bs, 14, reserved);
            bs[16] = 2;
            Util.U16(bs, 17, 0);
            Util.U16(bs, 19, 0);
            bs[21] = 0xF8;
            Util.U16(bs, 22, 0);
            Util.U16(bs, 24, 63);
            Util.U16(bs, 26, 255);
            Util.U32(bs, 28, 0);
            Util.U32(bs, 32, (uint)total);
            Util.U32(bs, 36, (uint)fatSectors);
            Util.U16(bs, 40, 0);
            Util.U16(bs, 42, 0);
            Util.U32(bs, 44, 2);
            Util.U16(bs, 48, 1);
            Util.U16(bs, 50, 6);
            bs[64] = 0x80;
            bs[65] = 0;
            bs[66] = 0x29;
            Util.U32(bs, 67, 0x12345678);
            byte[] labelBytes = Util.AsciiPadded(label.ToUpperInvariant(), 11);
            for (int i = 0; i < 11; i++) bs[71 + i] = labelBytes[i] == 0 ? (byte)' ' : labelBytes[i];
            byte[] fsType = Encoding.ASCII.GetBytes("FAT32   ");
            Buffer.BlockCopy(fsType, 0, bs, 82, 8);
            bs[510] = 0x55; bs[511] = 0xAA;

            // FSInfo
            byte[] fi = new byte[512];
            Util.U32(fi, 0, 0x41615252);
            Util.U32(fi, 484, 0x61417272);
            Util.U32(fi, 488, (uint)freeClusters);
            long nextFree = 2L + allocated;
            Util.U32(fi, 492, nextFree < clusters + 2 ? (uint)nextFree : 0xFFFFFFFF);
            Util.U32(fi, 508, 0xAA550000);

            // FAT tables
            byte[] fatBytes = new byte[fatSectors * 512];
            for (int i = 0; i < clusters + 2; i++)
                Util.U32(fatBytes, i * 4, fatArr[i] & 0x0FFFFFFF);

            byte[] reservedZero = new byte[reserved * 512];
            WriteAt(target, partitionOffset, reservedZero);
            WriteAt(target, partitionOffset, bs);
            WriteAt(target, partitionOffset + 512, fi);
            WriteAt(target, partitionOffset + 6 * 512, bs);
            WriteAt(target, partitionOffset + 7 * 512, fi);
            long fatOffset = partitionOffset + (long)reserved * 512L;
            WriteAt(target, fatOffset, fatBytes);
            WriteAt(target, fatOffset + (long)fatSectors * 512L, fatBytes);

            // Root directory and tree
            byte[] rootBuf = BuildDirBuffer(root, null, true, clusterSize, label, time, date);
            long rootOff = partitionOffset + (dataStart + (long)(root.FirstCluster - 2) * spc) * 512L;
            WriteAt(target, rootOff, rootBuf);
            WriteTree(root, target, partitionOffset, dataStart, spc, clusterSize, label, time, date);
        }
    }
}
