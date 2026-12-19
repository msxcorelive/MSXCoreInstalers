using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading;
using Microsoft.Win32.SafeHandles;

namespace MSXCore.Staller
{
    internal interface IBlockTarget
    {
        void Write(long offset, byte[] buffer, int index, int count);
        void Flush();
    }

    internal sealed class PartitionInfo
    {
        public int DiskNumber;
        public int PartitionNumber;
        public string DeviceName = "";
        public string DevicePath = "";
        public string MountPoint = "";
        public ulong Offset;
        public ulong Size;
        public ushort MbrType;
        public bool IsSystem;
        public bool IsBoot;
        public bool IsSwap;
        public string Label = "";
        public string FileSystem = "";
    }

    internal sealed class DiskInfo
    {
        public int Number;
        public string DeviceName = "";
        public string DevicePath = "";
        public string FriendlyName = "";
        public string Model = "";
        public string MountPoint = "";
        public ulong SizeBytes;
        public ushort BusType;
        public int PartitionStyle;
        public bool IsRemovable;
        public bool IsSystem;
        public bool IsBoot;
        public bool IsReadOnly;
        public bool IsOffline;
        public List<PartitionInfo> Partitions = new List<PartitionInfo>();

        public bool IsUsb
        {
            get { return BusType == 7 || BusType == 12 || BusType == 13 || IsRemovable; }
        }

        public bool IsProtected
        {
            get { return IsSystem || IsBoot; }
        }

        public bool IsWritable
        {
            get { return !IsProtected && !IsReadOnly && !IsOffline && SizeBytes > 0; }
        }

        public string BusName
        {
            get
            {
                switch (BusType)
                {
                    case 1: return "SCSI";
                    case 3: return "ATA";
                    case 4: return "IEEE 1394";
                    case 7: return "USB";
                    case 8: return "RAID";
                    case 10: return "SAS";
                    case 11: return "SATA";
                    case 12: return "SD";
                    case 13: return "MMC";
                    case 14: return "Virtual";
                    case 15: return "Virtual";
                    case 17: return "NVMe";
                    default: return "Unknown";
                }
            }
        }

        public string TypeText
        {
            get
            {
                string kind = IsUsb ? "removable" : "internal";
                string style = PartitionStyle == 1 ? "MBR" : (PartitionStyle == 2 ? "GPT" : "unknown");
                return BusName + " / " + kind + " / " + style;
            }
        }

        public string ModelText
        {
            get
            {
                string fn = FriendlyName != null ? FriendlyName.Trim() : "";
                string md = Model != null ? Model.Trim() : "";
                if (fn.Length == 0) return md;
                if (md.Length == 0 || string.Equals(fn, md, StringComparison.OrdinalIgnoreCase)) return fn;
                return fn + " [" + md + "]";
            }
        }

        public string VolumesText
        {
            get
            {
                StringBuilder sb = new StringBuilder();
                for (int i = 0; i < Partitions.Count; i++)
                {
                    PartitionInfo p = Partitions[i];
                    string where = !string.IsNullOrEmpty(p.MountPoint) ? p.MountPoint : p.DevicePath;
                    if (sb.Length > 0) sb.Append("; ");
                    sb.Append(where);
                    if (!string.IsNullOrEmpty(p.Label)) sb.Append(" \"").Append(p.Label).Append("\" ");
                    string fs = string.IsNullOrEmpty(p.FileSystem) ? "unknown" : p.FileSystem;
                    sb.Append(" (").Append(fs).Append(", ").Append(Util.FormatBytes((double)p.Size)).Append(')');
                }
                if (sb.Length == 0 && !string.IsNullOrEmpty(MountPoint))
                    return MountPoint + " (whole disk)";
                return sb.Length == 0 ? "-" : sb.ToString();
            }
        }

        public string AllPartitionsText
        {
            get
            {
                StringBuilder sb = new StringBuilder();
                if (!string.IsNullOrEmpty(MountPoint))
                    sb.Append("disk mounted at ").Append(MountPoint).Append("; ");
                for (int i = 0; i < Partitions.Count; i++)
                {
                    PartitionInfo p = Partitions[i];
                    if (sb.Length > 0) sb.Append("; ");
                    sb.Append("part ").Append(p.PartitionNumber).Append(": ").Append(p.DevicePath);
                    if (!string.IsNullOrEmpty(p.MountPoint)) sb.Append(" [mounted at ").Append(p.MountPoint).Append(']');
                    else sb.Append(" [not mounted]");
                    sb.Append(", type 0x").Append(p.MbrType.ToString("X2", CultureInfo.InvariantCulture)).Append(", ");
                    sb.Append(Util.FormatBytes((double)p.Size));
                    if (!string.IsNullOrEmpty(p.Label)) sb.Append(", label \"").Append(p.Label).Append('"');
                    if (!string.IsNullOrEmpty(p.FileSystem)) sb.Append(", ").Append(p.FileSystem);
                    if (p.IsSwap) sb.Append(", swap");
                }
                return sb.Length == 0 ? "(no partitions)" : sb.ToString();
            }
        }
    }

    internal sealed class MountEntry
    {
        public string MajorMinor = "";
        public string MountPoint = "";
        public string FsType = "";
        public string Source = "";
    }

    internal static class DiskEnumerator
    {
        private static string ReadTrim(string path)
        {
            try { return File.ReadAllText(path).Trim(); }
            catch { return ""; }
        }

        private static string ReadTrim(string path, bool neverNull)
        {
            string s = ReadTrim(path);
            return s ?? "";
        }

        private static string SysBlockPath(string name)
        {
            return "/sys/block/" + name;
        }

        /// <summary>Parses /run/udev/data/b&lt;major&gt;:&lt;minor&gt; into E:KEY=VALUE pairs.</summary>
        private static Dictionary<string, string> ReadUdev(string majorMinor)
        {
            Dictionary<string, string> d = new Dictionary<string, string>(StringComparer.Ordinal);
            if (string.IsNullOrEmpty(majorMinor)) return d;
            try
            {
                string path = "/run/udev/data/b" + majorMinor;
                if (!File.Exists(path)) return d;
                foreach (string raw in File.ReadLines(path))
                {
                    if (!raw.StartsWith("E:", StringComparison.Ordinal)) continue;
                    string kv = raw.Substring(2);
                    int eq = kv.IndexOf('=');
                    if (eq <= 0) continue;
                    d[kv.Substring(0, eq)] = kv.Substring(eq + 1);
                }
            }
            catch { }
            return d;
        }

        private static string UdevText(Dictionary<string, string> d, string key)
        {
            string v;
            if (d.TryGetValue(key, out v)) return v ?? "";
            return "";
        }

        private static string DecodeMountPoint(string s)
        {
            if (string.IsNullOrEmpty(s)) return s;
            // mountinfo escapes space, tab, newline and backslash as octal.
            return s.Replace("\\040", " ").Replace("\\011", "\t").Replace("\\012", "\n").Replace("\\134", "\\");
        }

        public static List<MountEntry> ParseMountInfo()
        {
            List<MountEntry> list = new List<MountEntry>();
            try
            {
                if (!File.Exists("/proc/self/mountinfo")) return list;
                foreach (string line in File.ReadLines("/proc/self/mountinfo"))
                {
                    string[] f = line.Split(' ');
                    if (f.Length < 7) continue;
                    int sep = -1;
                    for (int i = 6; i < f.Length; i++)
                    {
                        if (f[i] == "-") { sep = i; break; }
                    }
                    if (sep < 0 || sep + 1 >= f.Length) continue;
                    MountEntry m = new MountEntry();
                    m.MajorMinor = f[2];
                    m.MountPoint = DecodeMountPoint(f[4]);
                    m.FsType = f[sep + 1];
                    m.Source = sep + 2 < f.Length ? DecodeMountPoint(f[sep + 2]) : "";
                    list.Add(m);
                }
            }
            catch { }
            return list;
        }

        private static string BlockNameFromRealPath(string real)
        {
            if (string.IsNullOrEmpty(real)) return "";
            return Path.GetFileName(real.TrimEnd('/'));
        }

        /// <summary>
        /// Maps a block device name (e.g. "sda2", "nvme0n1p1", "dm-0", "sdd") to the
        /// underlying physical disk(s) in /sys/block. Device-mapper / md slaves are followed.
        /// </summary>
        public static List<string> ResolveDisksFromBlockName(string name)
        {
            List<string> result = new List<string>();
            HashSet<string> seen = new HashSet<string>(StringComparer.Ordinal);
            ResolveDisksFromBlockName(name, result, seen, 0);
            return result;
        }

        private static void ResolveDisksFromBlockName(string name, List<string> result, HashSet<string> seen, int depth)
        {
            if (string.IsNullOrEmpty(name) || depth > 8 || seen.Contains(name)) return;
            seen.Add(name);
            string sys = "/sys/class/block/" + name;
            if (!Directory.Exists(sys)) return;

            // Device mapper / md: follow slaves.
            string slaves = Path.Combine(sys, "slaves");
            if (Directory.Exists(slaves))
            {
                bool any = false;
                try
                {
                    foreach (string entry in Directory.GetFileSystemEntries(slaves))
                    {
                        any = true;
                        ResolveDisksFromBlockName(Path.GetFileName(entry), result, seen, depth + 1);
                    }
                }
                catch { }
                if (any) return;
            }

            string real = LibC.RealPath(sys);
            bool isPartition = File.Exists(Path.Combine(sys, "partition"));
            if (isPartition)
            {
                // /sys/devices/.../block/sda/sda1 -> parent directory basename is the disk.
                if (!string.IsNullOrEmpty(real))
                {
                    string parent = Path.GetFileName(Path.GetDirectoryName(real.TrimEnd('/')));
                    if (!string.IsNullOrEmpty(parent) && Directory.Exists(SysBlockPath(parent)))
                    {
                        AddUnique(result, parent);
                        return;
                    }
                }
            }
            if (Directory.Exists(SysBlockPath(name)))
            {
                AddUnique(result, name);
                return;
            }
            // e.g. partition whose "partition" attribute was not visible: use realpath parent.
            if (!string.IsNullOrEmpty(real))
            {
                string parent = Path.GetFileName(Path.GetDirectoryName(real.TrimEnd('/')));
                if (!string.IsNullOrEmpty(parent) && Directory.Exists(SysBlockPath(parent)))
                    AddUnique(result, parent);
            }
        }

        private static void AddUnique(List<string> list, string item)
        {
            if (!list.Contains(item)) list.Add(item);
        }

        public static string ResolveDiskForMajorMinor(string majorMinor)
        {
            if (string.IsNullOrEmpty(majorMinor)) return "";
            string real = LibC.RealPath("/sys/dev/block/" + majorMinor);
            string name = BlockNameFromRealPath(real);
            if (string.IsNullOrEmpty(name)) return "";
            List<string> disks = ResolveDisksFromBlockName(name);
            return disks.Count > 0 ? disks[0] : "";
        }

        /// <summary>Returns diskName -> swap device paths currently active.</summary>
        public static Dictionary<string, List<string>> GetSwapDevicesByDisk()
        {
            Dictionary<string, List<string>> map = new Dictionary<string, List<string>>(StringComparer.Ordinal);
            try
            {
                if (!File.Exists("/proc/swaps")) return map;
                bool first = true;
                foreach (string line in File.ReadLines("/proc/swaps"))
                {
                    if (first) { first = false; continue; }
                    string[] f = line.Split(new char[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
                    if (f.Length == 0) continue;
                    string dev = f[0];
                    string blockName = Path.GetFileName(dev);
                    foreach (string disk in ResolveDisksFromBlockName(blockName))
                    {
                        List<string> list;
                        if (!map.TryGetValue(disk, out list)) { list = new List<string>(); map[disk] = list; }
                        if (!list.Contains(dev)) list.Add(dev);
                    }
                }
            }
            catch { }
            return map;
        }

        private static int ParseHexByte(string s)
        {
            if (string.IsNullOrEmpty(s)) return 0;
            string t = s.Trim();
            if (t.StartsWith("0x", StringComparison.OrdinalIgnoreCase)) t = t.Substring(2);
            int v;
            if (int.TryParse(t, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out v)) return v;
            return 0;
        }

        private static int DetectPartitionStyle(string devicePath)
        {
            // Best effort: read LBA0/LBA1 without writing. Unprivileged users usually get EACCES.
            try
            {
                // Simple read-only FileStream (works when permissions allow it).
                using (FileStream fs = new FileStream(devicePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                {
                    byte[] buf = new byte[1024];
                    int got = 0;
                    while (got < buf.Length)
                    {
                        int n = fs.Read(buf, got, buf.Length - got);
                        if (n <= 0) break;
                        got += n;
                    }
                    if (got >= 520 &&
                        buf[512] == (byte)'E' && buf[513] == (byte)'F' && buf[514] == (byte)'I' &&
                        buf[515] == (byte)' ' && buf[516] == (byte)'P' && buf[517] == (byte)'A' &&
                        buf[518] == (byte)'R' && buf[519] == (byte)'T')
                        return 2;
                    if (got >= 512 && buf[510] == 0x55 && buf[511] == 0xAA)
                        return 1;
                }
            }
            catch { }
            return 0;
        }

        private static bool IncludeLoops()
        {
            string v = Environment.GetEnvironmentVariable("MSXSTALLER_INCLUDE_LOOPS");
            return v == "1" || string.Equals(v, "true", StringComparison.OrdinalIgnoreCase);
        }

        private static bool IsVirtualOrNonDisk(string name)
        {
            if (name.StartsWith("loop", StringComparison.Ordinal))
                return !IncludeLoops();
            string[] skipPrefixes = new string[] {
                "ram", "zram", "sr", "fd", "dm-", "md", "nbd", "rbd", "mtdblock", "ubiblock", "mmcblk?boot"
            };
            for (int i = 0; i < skipPrefixes.Length; i++)
            {
                if (name.StartsWith(skipPrefixes[i], StringComparison.Ordinal)) return true;
            }
            return false;
        }

        public static List<DiskInfo> ListDisks()
        {
            List<DiskInfo> disks = new List<DiskInfo>();
            List<MountEntry> mounts = ParseMountInfo();
            Dictionary<string, List<MountEntry>> mountsByDev = new Dictionary<string, List<MountEntry>>(StringComparer.Ordinal);
            foreach (MountEntry m in mounts)
            {
                List<MountEntry> list;
                if (!mountsByDev.TryGetValue(m.MajorMinor, out list)) { list = new List<MountEntry>(); mountsByDev[m.MajorMinor] = list; }
                list.Add(m);
            }

            // Disks that host the running system or its boot partitions.
            Dictionary<string, int> protectedFlags = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (MountEntry m in mounts)
            {
                int flag = 0;
                if (m.MountPoint == "/" || m.MountPoint == "/usr") flag |= 1;
                else if (m.MountPoint == "/boot" || m.MountPoint == "/boot/efi") flag |= 2;
                if (flag == 0) continue;
                string disk = ResolveDiskForMajorMinor(m.MajorMinor);
                if (disk.Length == 0 && m.Source.StartsWith("/dev/", StringComparison.Ordinal))
                {
                    List<string> ds = ResolveDisksFromBlockName(Path.GetFileName(m.Source));
                    if (ds.Count > 0) disk = ds[0];
                    foreach (string extra in ds) MarkProtected(protectedFlags, extra, flag);
                }
                if (disk.Length > 0) MarkProtected(protectedFlags, disk, flag);
            }

            Dictionary<string, List<string>> swapByDisk = GetSwapDevicesByDisk();
            foreach (KeyValuePair<string, List<string>> kv in swapByDisk)
                MarkProtected(protectedFlags, kv.Key, 1);

            string[] dirs;
            try { dirs = Directory.GetDirectories("/sys/block"); }
            catch (Exception ex) { throw new IOException("Cannot enumerate disks via /sys/block: " + ex.Message, ex); }

            List<string> names = new List<string>();
            foreach (string dir in dirs)
            {
                string name = Path.GetFileName(dir.TrimEnd('/'));
                if (IsVirtualOrNonDisk(name)) continue;
                if (!File.Exists("/dev/" + name)) continue;
                if (name.StartsWith("loop", StringComparison.Ordinal) &&
                    ReadTrim(Path.Combine(SysBlockPath(name), "size")) == "0") continue;
                names.Add(name);
            }
            names.Sort(StringComparer.Ordinal);

            int number = 0;
            foreach (string name in names)
            {
                string sys = SysBlockPath(name);
                string devPath = "/dev/" + name;
                string majMin = ReadTrim(Path.Combine(sys, "dev"));
                string sizeText = ReadTrim(Path.Combine(sys, "size"));
                long sectors;
                if (!long.TryParse(sizeText, NumberStyles.Integer, CultureInfo.InvariantCulture, out sectors) || sectors < 0)
                    sectors = 0;

                DiskInfo d = new DiskInfo();
                d.Number = number++;
                d.DeviceName = name;
                d.DevicePath = devPath;
                d.FriendlyName = devPath;
                d.SizeBytes = (ulong)sectors * 512UL;
                if (d.SizeBytes == 0) d.IsOffline = true;
                d.IsReadOnly = ReadTrim(Path.Combine(sys, "ro")) == "1";
                d.IsRemovable = ReadTrim(Path.Combine(sys, "removable")) == "1";

                Dictionary<string, string> udev = ReadUdev(majMin);
                string model = UdevText(udev, "ID_MODEL_FROM_DATABASE");
                if (model.Length == 0) model = ReadTrim(Path.Combine(sys, "device", "model"));
                if (model.Length == 0) model = UdevText(udev, "ID_MODEL").Replace('_', ' ');
                d.Model = model.Trim();

                // Bus type.
                string real = LibC.RealPath(sys) ?? "";
                string idBus = UdevText(udev, "ID_BUS");
                ushort bus = 1; // SCSI generic default for sd*
                if (name.StartsWith("nvme", StringComparison.Ordinal)) bus = 17;
                else if (name.StartsWith("mmcblk", StringComparison.Ordinal)) bus = 13;
                else if (name.StartsWith("vd", StringComparison.Ordinal) || name.StartsWith("xvd", StringComparison.Ordinal)) bus = 15;
                else if (real.IndexOf("/usb", StringComparison.OrdinalIgnoreCase) >= 0 || idBus == "usb") bus = 7;
                else if (real.IndexOf("/ata", StringComparison.OrdinalIgnoreCase) >= 0) bus = 11;
                d.BusType = bus;

                // Partition table style: udev first, then read-only probe.
                string ptt = UdevText(udev, "ID_PART_TABLE_TYPE").ToLowerInvariant();
                if (ptt == "gpt") d.PartitionStyle = 2;
                else if (ptt == "dos" || ptt == "mbr") d.PartitionStyle = 1;
                else d.PartitionStyle = DetectPartitionStyle(devPath);

                // Whole-disk mount (e.g. WSL root disk).
                List<MountEntry> wholeMounts;
                if (mountsByDev.TryGetValue(majMin, out wholeMounts) && wholeMounts.Count > 0)
                    d.MountPoint = wholeMounts[0].MountPoint;

                // Partitions.
                try
                {
                    foreach (string sub in Directory.GetDirectories(sys))
                    {
                        string partName = Path.GetFileName(sub.TrimEnd('/'));
                        string partFile = Path.Combine(sub, "partition");
                        if (!File.Exists(partFile)) continue;
                        int pnum;
                        if (!int.TryParse(ReadTrim(partFile), NumberStyles.Integer, CultureInfo.InvariantCulture, out pnum)) continue;
                        string pmajMin = ReadTrim(Path.Combine(sub, "dev"));
                        long pstart, psize;
                        if (!long.TryParse(ReadTrim(Path.Combine(sub, "start")), NumberStyles.Integer, CultureInfo.InvariantCulture, out pstart)) pstart = 0;
                        if (!long.TryParse(ReadTrim(Path.Combine(sub, "size")), NumberStyles.Integer, CultureInfo.InvariantCulture, out psize)) psize = 0;

                        PartitionInfo p = new PartitionInfo();
                        p.DiskNumber = d.Number;
                        p.PartitionNumber = pnum;
                        p.DeviceName = partName;
                        p.DevicePath = "/dev/" + partName;
                        p.Offset = (ulong)pstart * 512UL;
                        p.Size = (ulong)psize * 512UL;

                        Dictionary<string, string> pudev = ReadUdev(pmajMin);
                        p.FileSystem = UdevText(pudev, "ID_FS_TYPE");
                        p.Label = UdevText(pudev, "ID_FS_LABEL");
                        if (p.Label.Length == 0) p.Label = UdevText(pudev, "ID_PART_ENTRY_NAME");
                        string etype = UdevText(pudev, "ID_PART_ENTRY_TYPE");
                        if (!string.IsNullOrEmpty(etype) && etype.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
                            p.MbrType = (ushort)ParseHexByte(etype);

                        List<MountEntry> pm;
                        if (mountsByDev.TryGetValue(pmajMin, out pm) && pm.Count > 0)
                        {
                            p.MountPoint = pm[0].MountPoint;
                            if (string.IsNullOrEmpty(p.FileSystem)) p.FileSystem = pm[0].FsType;
                        }
                        if (IsSwapDevice(partName, p.DevicePath)) p.IsSwap = true;
                        d.Partitions.Add(p);
                    }
                }
                catch { }
                d.Partitions.Sort(delegate(PartitionInfo a, PartitionInfo b) { return a.PartitionNumber.CompareTo(b.PartitionNumber); });

                int flags;
                if (protectedFlags.TryGetValue(name, out flags))
                {
                    d.IsSystem = (flags & 1) != 0;
                    d.IsBoot = (flags & 2) != 0;
                    foreach (PartitionInfo p in d.Partitions)
                    {
                        if (d.IsSystem) p.IsSystem = true;
                        if (d.IsBoot) p.IsBoot = true;
                    }
                }
                disks.Add(d);
            }

            disks.Sort(delegate(DiskInfo a, DiskInfo b) { return a.Number.CompareTo(b.Number); });
            return disks;
        }

        private static void MarkProtected(Dictionary<string, int> map, string disk, int flag)
        {
            if (string.IsNullOrEmpty(disk)) return;
            int cur;
            map.TryGetValue(disk, out cur);
            map[disk] = cur | flag;
        }

        private static bool IsSwapDevice(string blockName, string devicePath)
        {
            try
            {
                if (!File.Exists("/proc/swaps")) return false;
                foreach (string line in File.ReadLines("/proc/swaps"))
                {
                    if (line.StartsWith(devicePath + " ", StringComparison.Ordinal) ||
                        line.StartsWith(devicePath + "\t", StringComparison.Ordinal)) return true;
                }
            }
            catch { }
            return false;
        }

        public static DiskInfo FindBySelector(string selector)
        {
            if (string.IsNullOrEmpty(selector))
                throw new ArgumentException("Empty disk selector");
            int number;
            bool isNumber = int.TryParse(selector, NumberStyles.Integer, CultureInfo.InvariantCulture, out number);
            List<DiskInfo> disks = ListDisks();
            for (int i = 0; i < disks.Count; i++)
            {
                DiskInfo d = disks[i];
                if (isNumber && d.Number == number) return d;
                if (!isNumber)
                {
                    string sel = selector.Trim();
                    if (sel == d.DeviceName || sel == d.DevicePath) return d;
                    if (!sel.StartsWith("/", StringComparison.Ordinal) && sel == "dev/" + d.DeviceName) return d;
                    if (sel == "/dev/" + d.DeviceName) return d;
                }
            }
            return null;
        }
    }

    internal sealed class DiskBlockTarget : IBlockTarget, IDisposable
    {
        private readonly SafeFileHandle handle;
        private readonly byte[] stage = new byte[4 * 1024 * 1024];
        private long stageOffset = -1;
        private int stageLength;
        public long BytesWritten { get; private set; }
        public int Fd { get { return (int)handle.DangerousGetHandle(); } }

        public DiskBlockTarget(SafeFileHandle handle)
        {
            this.handle = handle;
        }

        public void Write(long offset, byte[] buffer, int index, int count)
        {
            if (count <= 0) return;
            if (count > stage.Length)
            {
                FlushStage();
                WriteDirect(offset, buffer, index, count);
                return;
            }
            bool contiguous = stageLength == 0 || offset == stageOffset + stageLength;
            if (!contiguous || stageLength + count > stage.Length)
                FlushStage();
            if (stageLength == 0) stageOffset = offset;
            Buffer.BlockCopy(buffer, index, stage, stageLength, count);
            stageLength += count;
            if (stageLength == stage.Length)
                FlushStage();
        }

        private void FlushStage()
        {
            if (stageLength == 0) return;
            WriteDirect(stageOffset, stage, 0, stageLength);
            stageLength = 0;
            stageOffset = -1;
        }

        private void WriteDirect(long offset, byte[] buffer, int index, int count)
        {
            int done = 0;
            while (done < count)
            {
                long n = LibC.PWrite(Fd, buffer, index + done, count - done, offset + done);
                if (n < 0)
                {
                    int err = LibC.LastErrno();
                    if (err == LibC.EINTR) continue;
                    throw new IOException("Write failed at offset " + (offset + done) + " (" + count + " bytes): " + LibC.ErrorText(err) + " [errno " + err + "]");
                }
                if (n == 0) throw new IOException("Write returned 0 at offset " + (offset + done));
                done += (int)n;
                BytesWritten += n;
            }
        }

        public void Flush()
        {
            FlushStage();
            int r = LibC.Fsync(Fd);
            if (r != 0)
            {
                int err = LibC.LastErrno();
                throw new IOException("fsync failed: " + LibC.ErrorText(err) + " [errno " + err + "]");
            }
        }

        public void Dispose()
        {
            try { handle.Dispose(); } catch { }
        }
    }

    internal sealed class FileBlockTarget : IBlockTarget, IDisposable
    {
        private readonly FileStream fs;

        public FileBlockTarget(string path, long size)
        {
            fs = new FileStream(path, FileMode.Create, FileAccess.ReadWrite, FileShare.None, 1024 * 1024);
            fs.SetLength(size);
        }

        public void Write(long offset, byte[] buffer, int index, int count)
        {
            if (count <= 0) return;
            fs.Seek(offset, SeekOrigin.Begin);
            fs.Write(buffer, index, count);
        }

        public void Flush()
        {
            fs.Flush(true);
        }

        public void Dispose()
        {
            try { fs.Dispose(); } catch { }
        }
    }

    internal sealed class MountRequest
    {
        public string UserName = "";
        public int Uid = -1;
        public int Gid = -1;
    }

    internal sealed class WriteResult
    {
        public string PartitionPath = "";
        public string MountPoint = "";
    }

    internal static class PhysicalWriter
    {
        private static string RunTool(string exe, string args, int timeoutMs)
        {
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo(exe, args);
                psi.UseShellExecute = false;
                psi.RedirectStandardOutput = true;
                psi.RedirectStandardError = true;
                psi.CreateNoWindow = true;
                using (Process p = Process.Start(psi))
                {
                    if (p == null) return "";
                    p.WaitForExit(timeoutMs);
                    return "";
                }
            }
            catch { return ""; }
        }

        private static string PredictPartitionPath(DiskInfo disk, int partNumber)
        {
            // sdb -> /dev/sdb3 ; nvme0n1 -> /dev/nvme0n1p3 ; mmcblk0 -> /dev/mmcblk0p3
            char last = disk.DeviceName.Length > 0 ? disk.DeviceName[disk.DeviceName.Length - 1] : '0';
            bool endsDigit = last >= '0' && last <= '9';
            return disk.DevicePath + (endsDigit ? "p" : "") + partNumber.ToString(CultureInfo.InvariantCulture);
        }

        private static PartitionInfo FindPartition(DiskInfo disk, int partNumber)
        {
            if (disk == null) return null;
            for (int i = 0; i < disk.Partitions.Count; i++)
                if (disk.Partitions[i].PartitionNumber == partNumber) return disk.Partitions[i];
            return null;
        }

        public static WriteResult Write(ImageSource image, ImageLayout layout, DiskInfo target, WriteOptions options,
            bool allowInternal, long expectedBytes, Action<int, string> progress, Action<string> log, Func<bool> cancelled,
            MountRequest mountRequest)
        {
            if (target == null) throw new InvalidOperationException("No target disk selected");
            if (progress == null) progress = delegate(int p, string m) { };
            if (log == null) log = delegate(string m) { };
            if (cancelled == null) cancelled = delegate() { return false; };

            if (LibC.GetEuid() != 0)
                throw new InvalidOperationException("Root privileges are required to write a physical disk. Run the GUI (it will prompt for elevation) or run the CLI with sudo.");

            // Re-enumerate right before writing so protection flags are always fresh.
            DiskInfo disk = DiskEnumerator.FindBySelector(target.DevicePath);
            if (disk == null)
                throw new InvalidOperationException("Disk " + target.DevicePath + " was not found (was it disconnected?)");
            if (disk.IsSystem || disk.IsBoot)
                throw new InvalidOperationException("Refusing to write the system/boot disk (" + disk.DevicePath + ")");
            if (!disk.IsWritable)
                throw new InvalidOperationException("Disk " + disk.DevicePath + " is not writable" +
                    (disk.IsReadOnly ? " (read-only)" : "") + (disk.IsOffline ? " (no media)" : ""));
            if (!disk.IsUsb && !allowInternal)
                throw new InvalidOperationException("Refusing to write an internal disk while 'Allow internal disks' is not enabled");
            if (expectedBytes > 0 && (long)disk.SizeBytes != expectedBytes)
                throw new InvalidOperationException("Disk size changed since it was selected (expected " +
                    expectedBytes.ToString(CultureInfo.InvariantCulture) + " bytes, found " +
                    disk.SizeBytes.ToString(CultureInfo.InvariantCulture) + " bytes). Refresh the device list and try again.");

            WritePlan plan = Planner.Compute(layout, (long)disk.SizeBytes, options);
            if (!plan.Valid) throw new InvalidOperationException(plan.Error);

            log("Target: " + disk.DevicePath + " (" + disk.ModelText + ", " + Util.FormatBytes((double)disk.SizeBytes) + ", " + disk.TypeText + ")");
            log("Plan: ISO " + Util.FormatMiB(plan.IsoMiB) + ", MSXMEDIA " + Util.FormatMiB(plan.MsxMiB) +
                " (rebuilt FAT32)" +
                (plan.PersistSectors > 0 ? ", persistence " + Util.FormatMiB(plan.PersistMiB) + " (ext2)" : ", no persistence") +
                ", total used " + Util.FormatMiB(plan.TotalUsedMiB) + " of " + Util.FormatMiB(plan.DiskMiB));

            // Disable swap hosted on the target disk.
            Dictionary<string, List<string>> swaps = DiskEnumerator.GetSwapDevicesByDisk();
            List<string> diskSwaps;
            if (swaps.TryGetValue(disk.DeviceName, out diskSwaps))
            {
                foreach (string sw in diskSwaps)
                {
                    log("Disabling swap on " + sw + "...");
                    int sr = LibC.SwapOff(sw);
                    if (sr != 0)
                    {
                        int se = LibC.LastErrno();
                        throw new InvalidOperationException("Cannot disable swap on " + sw + ": " + LibC.ErrorText(se));
                    }
                }
            }

            // Unmount every mounted partition of the target disk.
            foreach (PartitionInfo p in disk.Partitions)
            {
                if (string.IsNullOrEmpty(p.MountPoint)) continue;
                progress(0, "Unmounting " + p.DevicePath + " from " + p.MountPoint + "...");
                log("Unmounting " + p.DevicePath + " from " + p.MountPoint + "...");
                int ur = LibC.Umount(p.MountPoint);
                if (ur != 0)
                {
                    int ue = LibC.LastErrno();
                    throw new InvalidOperationException("Cannot unmount " + p.MountPoint + " (" + LibC.ErrorText(ue) +
                        "). Close any application using that device and try again.");
                }
            }
            if (!string.IsNullOrEmpty(disk.MountPoint))
                throw new InvalidOperationException("Disk " + disk.DevicePath + " is mounted as a whole disk at " + disk.MountPoint);

            if (cancelled()) throw new OperationCanceledException("Cancelled before writing");

            progress(0, "Opening " + disk.DevicePath + " exclusively...");
            string partPath = "";
            try
            {
                using (SafeFileHandle handle = LibC.OpenExclusive(disk.DevicePath))
                {
                    progress(1, "Writing layout to " + disk.DevicePath + "...");
                    DiskBlockTarget blockTarget = new DiskBlockTarget(handle);
                    ImageWriter.WriteLayout(image, layout, plan, blockTarget, progress, cancelled);
                    log("Write finished and flushed; updating kernel partition table...");

                    int r = LibC.BlkFlushBuf(blockTarget.Fd);
                    if (r != 0) log("Warning: BLKFLSBUF failed: " + LibC.ErrorText(LibC.LastErrno()));
                    int lastErr = 0;
                    bool ok = false;
                    for (int attempt = 0; attempt < 4; attempt++)
                    {
                        r = LibC.BlkRrPart(blockTarget.Fd);
                        if (r == 0) { ok = true; break; }
                        lastErr = LibC.LastErrno();
                        Thread.Sleep(250);
                    }
                    if (!ok)
                        log("Warning: BLKRRPART failed (" + LibC.ErrorText(lastErr) + "); udev/partprobe may need to rescan the disk");
                }

                // Let udev create the partition nodes and give it a moment to auto-mount.
                progress(90, "Refreshing storage and waiting for MSXMEDIA partition...");
                RunTool("udevadm", "settle --timeout=5", 7000);
                string predicted = PredictPartitionPath(disk, 3);
                DiskInfo refreshed = null;
                for (int i = 0; i < 40; i++)
                {
                    if (cancelled()) throw new OperationCanceledException("Cancelled");
                    refreshed = DiskEnumerator.FindBySelector(disk.DevicePath);
                    if (refreshed != null && File.Exists(predicted)) break;
                    Thread.Sleep(250);
                }
                PartitionInfo part = FindPartition(refreshed, 3);
                partPath = part != null ? part.DevicePath : predicted;
                if (!File.Exists(partPath))
                {
                    log("Warning: partition node " + partPath + " is not present yet; the layout was written correctly but the partition may need a replug or 'sudo partprobe " + disk.DevicePath + "'");
                    progress(100, "Done. MSXMEDIA partition is " + partPath + " (node not present yet)");
                    return new WriteResult { PartitionPath = partPath, MountPoint = "" };
                }

                WriteResult result = new WriteResult();
                result.PartitionPath = partPath;

                // Mount MSXMEDIA for the requesting user when asked to (GUI path).
                if (mountRequest != null && mountRequest.Uid >= 0)
                {
                    if (part != null && !string.IsNullOrEmpty(part.MountPoint) && Directory.Exists(part.MountPoint))
                    {
                        result.MountPoint = part.MountPoint;
                        log("MSXMEDIA already mounted at " + part.MountPoint);
                    }
                    else
                    {
                        string user = string.IsNullOrEmpty(mountRequest.UserName) ? "user" : mountRequest.UserName;
                        StringBuilder safeUser = new StringBuilder();
                        foreach (char c in user)
                        {
                            if ((c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9') || c == '_' || c == '-' || c == '.')
                                safeUser.Append(c);
                        }
                        if (safeUser.Length == 0) safeUser.Append("user");
                        string mountPoint = "/run/media/" + safeUser + "/MSXMEDIA";
                        try
                        {
                            Directory.CreateDirectory("/run/media/" + safeUser);
                            Directory.CreateDirectory(mountPoint);
                            string data = "uid=" + mountRequest.Uid.ToString(CultureInfo.InvariantCulture) +
                                ",gid=" + mountRequest.Gid.ToString(CultureInfo.InvariantCulture) +
                                ",utf8=1,shortname=mixed";
                            int mr = LibC.Mount(partPath, mountPoint, "vfat", 0, data);
                            if (mr == 0)
                            {
                                result.MountPoint = mountPoint;
                                log("MSXMEDIA mounted at " + mountPoint);
                            }
                            else
                            {
                                int me = LibC.LastErrno();
                                log("Warning: could not mount MSXMEDIA at " + mountPoint + ": " + LibC.ErrorText(me));
                            }
                        }
                        catch (Exception ex)
                        {
                            log("Warning: could not mount MSXMEDIA: " + ex.Message);
                        }
                    }
                }

                string where = result.MountPoint.Length > 0 ? result.MountPoint : partPath;
                progress(100, "Done. MSXMEDIA is available at " + where);
                return result;
            }
            catch (OperationCanceledException)
            {
                throw;
            }
        }
    }
}
