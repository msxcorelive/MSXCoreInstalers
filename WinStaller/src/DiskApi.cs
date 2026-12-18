using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Management;
using System.Text;
using System.Threading;
using Microsoft.Win32.SafeHandles;

namespace MSXCore.WinStaller
{
    internal sealed class PartitionInfo
    {
        public int DiskNumber;
        public int PartitionNumber;
        public char DriveLetter;
        public ulong Offset;
        public ulong Size;
        public ushort MbrType;
        public bool IsSystem;
        public bool IsBoot;
        public string Label = "";
        public string FileSystem = "";
        public ulong VolumeSize;
        public ulong VolumeFree;
    }

    internal sealed class DiskInfo
    {
        public int Number;
        public string FriendlyName = "";
        public string Model = "";
        public ulong SizeBytes;
        public ushort BusType;
        public int PartitionStyle;
        public bool IsSystem;
        public bool IsBoot;
        public bool IsReadOnly;
        public bool IsOffline;
        public List<PartitionInfo> Partitions = new List<PartitionInfo>();

        public bool IsUsb
        {
            get { return BusType == 7 || BusType == 12 || BusType == 13; }
        }

        public bool IsProtected
        {
            get { return IsSystem || IsBoot; }
        }

        public bool IsWritable
        {
            get { return !IsProtected && !IsReadOnly && !IsOffline; }
        }

        public string BusName
        {
            get
            {
                switch (BusType)
                {
                    case 0: return "Unknown";
                    case 1: return "SCSI";
                    case 2: return "ATAPI";
                    case 3: return "ATA";
                    case 4: return "IEEE 1394";
                    case 5: return "SSA";
                    case 6: return "Fibre Channel";
                    case 7: return "USB";
                    case 8: return "RAID";
                    case 9: return "iSCSI";
                    case 10: return "SAS";
                    case 11: return "SATA";
                    case 12: return "SD";
                    case 13: return "MMC";
                    case 14: return "Virtual";
                    case 15: return "Virtual";
                    case 16: return "Storage Spaces";
                    case 17: return "NVMe";
                    case 18: return "SCM";
                    case 19: return "UFS";
                    default: return "Bus " + BusType.ToString(CultureInfo.InvariantCulture);
                }
            }
        }

        public string TypeText
        {
            get
            {
                string kind = IsUsb ? "removable" : "internal";
                string style = PartitionStyle == 1 ? "MBR" : (PartitionStyle == 2 ? "GPT" : "Unknown");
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
                    if (p.DriveLetter == '\0') continue;
                    if (sb.Length > 0) sb.Append("; ");
                    sb.Append(p.DriveLetter).Append(": ");
                    if (!string.IsNullOrEmpty(p.Label)) sb.Append('"').Append(p.Label).Append("\" ");
                    string fs = string.IsNullOrEmpty(p.FileSystem) ? "unknown" : p.FileSystem;
                    sb.Append('(').Append(fs).Append(", ").Append(Util.FormatBytes((double)p.Size)).Append(')');
                }
                return sb.Length == 0 ? "-" : sb.ToString();
            }
        }

        public string AllPartitionsText
        {
            get
            {
                StringBuilder sb = new StringBuilder();
                for (int i = 0; i < Partitions.Count; i++)
                {
                    PartitionInfo p = Partitions[i];
                    if (sb.Length > 0) sb.Append("; ");
                    sb.Append("part ").Append(p.PartitionNumber).Append(": ");
                    if (p.DriveLetter != '\0') sb.Append(p.DriveLetter).Append(": ");
                    else sb.Append("no letter, ");
                    sb.Append("type 0x").Append(p.MbrType.ToString("X2")).Append(", ");
                    sb.Append(Util.FormatBytes((double)p.Size));
                    if (!string.IsNullOrEmpty(p.Label)) sb.Append(", label \"").Append(p.Label).Append('"');
                    if (!string.IsNullOrEmpty(p.FileSystem)) sb.Append(", ").Append(p.FileSystem);
                }
                return sb.Length == 0 ? "(no partitions)" : sb.ToString();
            }
        }
    }

    internal static class DiskEnumerator
    {
        private static object GetProp(ManagementObject mo, string name)
        {
            try { return mo[name]; }
            catch { return null; }
        }

        private static int ToInt(object v)
        {
            if (v == null) return 0;
            try { return Convert.ToInt32(v, CultureInfo.InvariantCulture); }
            catch { return 0; }
        }

        private static ulong ToULong(object v)
        {
            if (v == null) return 0;
            try { return Convert.ToUInt64(v, CultureInfo.InvariantCulture); }
            catch { return 0; }
        }

        private static bool ToBool(object v)
        {
            if (v == null) return false;
            try { return Convert.ToBoolean(v, CultureInfo.InvariantCulture); }
            catch { return false; }
        }

        private static string ToStr(object v)
        {
            if (v == null) return "";
            return Convert.ToString(v, CultureInfo.InvariantCulture);
        }

        private static char ToLetter(object v)
        {
            if (v == null) return '\0';
            char c;
            if (v is char)
            {
                c = (char)v;
            }
            else
            {
                string s = v as string;
                if (s != null)
                {
                    if (s.Length == 0) return '\0';
                    c = s[0];
                }
                else
                {
                    try
                    {
                        int iv = Convert.ToInt32(v, CultureInfo.InvariantCulture);
                        if (iv < 65 || iv > 90) return '\0';
                        return (char)iv;
                    }
                    catch { return '\0'; }
                }
            }
            if (c >= 'a' && c <= 'z') c = (char)(c - 32);
            if (c < 'A' || c > 'Z') return '\0';
            return c;
        }

        public static List<DiskInfo> ListDisks()
        {
            List<DiskInfo> disks = new List<DiskInfo>();
            Dictionary<int, DiskInfo> byNumber = new Dictionary<int, DiskInfo>();
            try
            {
                ManagementScope scope = new ManagementScope(@"root\Microsoft\Windows\Storage");
                scope.Connect();

                using (ManagementObjectSearcher searcher = new ManagementObjectSearcher(scope,
                    new ObjectQuery("SELECT Number, FriendlyName, Model, Size, BusType, PartitionStyle, IsSystem, IsBoot, IsReadOnly, IsOffline FROM MSFT_Disk")))
                {
                    foreach (ManagementBaseObject bo in searcher.Get())
                    {
                        using (ManagementObject mo = (ManagementObject)bo)
                        {
                            DiskInfo d = new DiskInfo();
                            d.Number = ToInt(GetProp(mo, "Number"));
                            d.FriendlyName = ToStr(GetProp(mo, "FriendlyName"));
                            d.Model = ToStr(GetProp(mo, "Model"));
                            d.SizeBytes = ToULong(GetProp(mo, "Size"));
                            d.BusType = (ushort)ToInt(GetProp(mo, "BusType"));
                            object ps = GetProp(mo, "PartitionStyle");
                            if (ps is string)
                            {
                                string pss = ((string)ps).ToUpperInvariant();
                                d.PartitionStyle = pss == "MBR" ? 1 : (pss == "GPT" ? 2 : 0);
                            }
                            else
                            {
                                d.PartitionStyle = ToInt(ps);
                            }
                            d.IsSystem = ToBool(GetProp(mo, "IsSystem"));
                            d.IsBoot = ToBool(GetProp(mo, "IsBoot"));
                            d.IsReadOnly = ToBool(GetProp(mo, "IsReadOnly"));
                            d.IsOffline = ToBool(GetProp(mo, "IsOffline"));
                            disks.Add(d);
                            byNumber[d.Number] = d;
                        }
                    }
                }

                Dictionary<char, PartitionInfo> volByLetter = new Dictionary<char, PartitionInfo>();
                try
                {
                    using (ManagementObjectSearcher searcher = new ManagementObjectSearcher(scope,
                        new ObjectQuery("SELECT DriveLetter, FileSystemLabel, FileSystem, Size, SizeRemaining FROM MSFT_Volume")))
                    {
                        foreach (ManagementBaseObject bo in searcher.Get())
                        {
                            using (ManagementObject mo = (ManagementObject)bo)
                            {
                                char letter = ToLetter(GetProp(mo, "DriveLetter"));
                                if (letter == '\0') continue;
                                PartitionInfo v = new PartitionInfo();
                                v.DriveLetter = letter;
                                v.Label = ToStr(GetProp(mo, "FileSystemLabel"));
                                v.FileSystem = ToStr(GetProp(mo, "FileSystem"));
                                v.VolumeSize = ToULong(GetProp(mo, "Size"));
                                v.VolumeFree = ToULong(GetProp(mo, "SizeRemaining"));
                                volByLetter[letter] = v;
                            }
                        }
                    }
                }
                catch { }

                try
                {
                    using (ManagementObjectSearcher searcher = new ManagementObjectSearcher(scope,
                        new ObjectQuery("SELECT DiskNumber, PartitionNumber, DriveLetter, Offset, Size, MbrType, IsSystem, IsBoot FROM MSFT_Partition")))
                    {
                        foreach (ManagementBaseObject bo in searcher.Get())
                        {
                            using (ManagementObject mo = (ManagementObject)bo)
                            {
                                int diskNo = ToInt(GetProp(mo, "DiskNumber"));
                                DiskInfo owner;
                                if (!byNumber.TryGetValue(diskNo, out owner)) continue;
                                PartitionInfo p = new PartitionInfo();
                                p.DiskNumber = diskNo;
                                p.PartitionNumber = ToInt(GetProp(mo, "PartitionNumber"));
                                p.DriveLetter = ToLetter(GetProp(mo, "DriveLetter"));
                                p.Offset = ToULong(GetProp(mo, "Offset"));
                                p.Size = ToULong(GetProp(mo, "Size"));
                                p.MbrType = (ushort)ToInt(GetProp(mo, "MbrType"));
                                p.IsSystem = ToBool(GetProp(mo, "IsSystem"));
                                p.IsBoot = ToBool(GetProp(mo, "IsBoot"));
                                if (p.DriveLetter != '\0')
                                {
                                    PartitionInfo v;
                                    if (volByLetter.TryGetValue(p.DriveLetter, out v))
                                    {
                                        p.Label = v.Label;
                                        p.FileSystem = v.FileSystem;
                                        if (p.Size == 0) p.Size = v.VolumeSize;
                                    }
                                }
                                owner.Partitions.Add(p);
                            }
                        }
                    }
                }
                catch { }

                for (int i = 0; i < disks.Count; i++)
                {
                    DiskInfo d = disks[i];
                    d.Partitions.Sort(delegate(PartitionInfo a, PartitionInfo b) { return a.PartitionNumber.CompareTo(b.PartitionNumber); });
                }
                disks.Sort(delegate(DiskInfo a, DiskInfo b) { return a.Number.CompareTo(b.Number); });
            }
            catch (Exception ex)
            {
                throw new IOException("Cannot enumerate disks via WMI: " + ex.Message, ex);
            }
            return disks;
        }
    }

    internal static class DriveLetterAssigner
    {
        private static string BuildScript(int diskNumber, long offset, long size, long persistOffset, long persistSize)
        {
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("$ErrorActionPreference = 'Stop'");
            sb.AppendLine("try { Update-HostStorageCache -ErrorAction SilentlyContinue } catch { }");
            sb.AppendLine("$offset = [uint64]" + offset.ToString(CultureInfo.InvariantCulture));
            sb.AppendLine("$size = [uint64]" + size.ToString(CultureInfo.InvariantCulture));
            sb.AppendLine("$persistOffset = [uint64]" + persistOffset.ToString(CultureInfo.InvariantCulture));
            sb.AppendLine("$persistSize = [uint64]" + persistSize.ToString(CultureInfo.InvariantCulture));
            sb.AppendLine("$disk = " + diskNumber.ToString(CultureInfo.InvariantCulture));
            sb.AppendLine("$target = $null");
            sb.AppendLine("for ($try = 0; $try -lt 10 -and -not $target; $try++) {");
            sb.AppendLine("    try { $parts = @(Get-Partition -DiskNumber $disk -ErrorAction SilentlyContinue) } catch { $parts = @() }");
            sb.AppendLine("    foreach ($p in $parts) {");
            sb.AppendLine("        if ($p -ne $null -and ([uint64]$p.Offset -eq $offset) -and ([uint64]$p.Size -eq $size)) { $target = $p; break }");
            sb.AppendLine("    }");
            sb.AppendLine("    if (-not $target) {");
            sb.AppendLine("        try { Update-HostStorageCache -ErrorAction SilentlyContinue } catch { }");
            sb.AppendLine("        Start-Sleep -Milliseconds 700");
            sb.AppendLine("    }");
            sb.AppendLine("}");
            sb.AppendLine("if (-not $target) { Write-Output 'ERROR:NOTFOUND:MSXMEDIA partition was not found after rescanning the disk'; exit 2 }");
            sb.AppendLine("$letter = $target.DriveLetter");
            sb.AppendLine("$valid = $false");
            sb.AppendLine("if ($null -ne $letter) {");
            sb.AppendLine("    $s = [string]$letter");
            sb.AppendLine("    if ($s.Length -ge 1) { $code = [int][char]$s[0]; if ($code -ge 65 -and $code -le 90) { $valid = $true } }");
            sb.AppendLine("}");
            sb.AppendLine("if (-not $valid) {");
            sb.AppendLine("    $used = @()");
            sb.AppendLine("    foreach ($d in [System.IO.DriveInfo]::GetDrives()) { $used += $d.Name.Substring(0,1).ToUpperInvariant() }");
            sb.AppendLine("    $pick = $null");
            sb.AppendLine("    foreach ($code in 68..90) {");
            sb.AppendLine("        $ch = [string][char]$code");
            sb.AppendLine("        if ($used -notcontains $ch) { $pick = $ch; break }");
            sb.AppendLine("    }");
            sb.AppendLine("    if ($null -eq $pick) { Write-Output 'ERROR:No free drive letter available'; exit 3 }");
            sb.AppendLine("    Set-Partition -DiskNumber $disk -PartitionNumber $target.PartitionNumber -NewDriveLetter $pick -ErrorAction Stop");
            sb.AppendLine("    $letter = $pick");
            sb.AppendLine("    Start-Sleep -Milliseconds 600");
            sb.AppendLine("}");
            sb.AppendLine("$l = [string]$letter");
            sb.AppendLine("if ($l.Length -lt 1) { Write-Output 'ERROR:Empty drive letter'; exit 4 }");
            sb.AppendLine("$l = $l.Substring(0,1).ToUpperInvariant()");
            sb.AppendLine("if ($persistSize -gt 0) {");
            sb.AppendLine("    $persist = $null");
            sb.AppendLine("    try {");
            sb.AppendLine("        foreach ($p in @(Get-Partition -DiskNumber $disk -ErrorAction SilentlyContinue)) {");
            sb.AppendLine("            if ($p -ne $null -and ([uint64]$p.Offset -eq $persistOffset) -and ([uint64]$p.Size -eq $persistSize)) { $persist = $p; break }");
            sb.AppendLine("        }");
            sb.AppendLine("    } catch { }");
            sb.AppendLine("    if ($persist -ne $null) {");
            sb.AppendLine("        $pl = $persist.DriveLetter");
            sb.AppendLine("        $hasLetter = $false");
            sb.AppendLine("        if ($null -ne $pl) {");
            sb.AppendLine("            $pls = [string]$pl");
            sb.AppendLine("            if ($pls.Length -ge 1) { $code2 = [int][char]$pls[0]; if ($code2 -ge 65 -and $code2 -le 90) { $hasLetter = $true } }");
            sb.AppendLine("        }");
            sb.AppendLine("        if ($hasLetter) {");
            sb.AppendLine("            $pls = ([string]$pl).Substring(0,1).ToUpperInvariant()");
            sb.AppendLine("            try { Remove-PartitionAccessPath -DiskNumber $disk -PartitionNumber $persist.PartitionNumber -AccessPath ($pls + ':\\') -ErrorAction SilentlyContinue } catch { }");
            sb.AppendLine("            try { Remove-PartitionAccessPath -DiskNumber $disk -PartitionNumber $persist.PartitionNumber -AccessPath ($pls + ':') -ErrorAction SilentlyContinue } catch { }");
            sb.AppendLine("        }");
            sb.AppendLine("        Write-Output 'PERSISTENCE=letter-cleared'");
            sb.AppendLine("    }");
            sb.AppendLine("}");
            sb.AppendLine("Write-Output ('LETTER=' + $l)");
            return sb.ToString();
        }

        private static string RunPowerShell(string script, out string errorOutput)
        {
            string encoded = Convert.ToBase64String(Encoding.Unicode.GetBytes(script));
            ProcessStartInfo psi = new ProcessStartInfo("powershell.exe",
                "-NoProfile -NonInteractive -ExecutionPolicy Bypass -EncodedCommand " + encoded);
            psi.UseShellExecute = false;
            psi.CreateNoWindow = true;
            psi.RedirectStandardOutput = true;
            psi.RedirectStandardError = true;
            StringBuilder so = new StringBuilder();
            StringBuilder se = new StringBuilder();
            using (Process p = new Process())
            {
                p.StartInfo = psi;
                p.OutputDataReceived += delegate(object s, DataReceivedEventArgs e) { if (e.Data != null) so.AppendLine(e.Data); };
                p.ErrorDataReceived += delegate(object s, DataReceivedEventArgs e) { if (e.Data != null) se.AppendLine(e.Data); };
                p.Start();
                p.BeginOutputReadLine();
                p.BeginErrorReadLine();
                if (!p.WaitForExit(60000))
                {
                    try { p.Kill(); } catch { }
                    errorOutput = "PowerShell storage command timed out";
                    return "";
                }
                p.WaitForExit();
                errorOutput = se.ToString().Trim();
                return so.ToString();
            }
        }

        private static void DiskpartRescan(Action<string> log)
        {
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo("diskpart.exe", "");
                psi.UseShellExecute = false;
                psi.CreateNoWindow = true;
                psi.RedirectStandardInput = true;
                psi.RedirectStandardOutput = true;
                psi.RedirectStandardError = true;
                using (Process p = Process.Start(psi))
                {
                    p.StandardInput.WriteLine("rescan");
                    p.StandardInput.WriteLine("exit");
                    p.StandardInput.Close();
                    p.StandardOutput.ReadToEnd();
                    p.StandardError.ReadToEnd();
                    p.WaitForExit(30000);
                }
                log("diskpart rescan requested");
            }
            catch (Exception ex)
            {
                log("Warning: diskpart rescan failed: " + ex.Message);
            }
        }

        private static string ParseLetter(string output, out string error)
        {
            error = "";
            string[] lines = output.Split(new char[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
            for (int i = 0; i < lines.Length; i++)
            {
                string line = lines[i].Trim();
                if (line.StartsWith("LETTER=", StringComparison.OrdinalIgnoreCase))
                    return line.Substring(7).Trim().ToUpperInvariant();
                if (line.StartsWith("ERROR:", StringComparison.OrdinalIgnoreCase) && error.Length == 0)
                    error = line.Substring(6).Trim();
            }
            return "";
        }

        public static string Assign(int diskNumber, long offset, long size, long persistOffset, long persistSize, Action<string> log)
        {
            string script = BuildScript(diskNumber, offset, size, persistOffset, persistSize);
            string errOut;
            string stdout = RunPowerShell(script, out errOut);
            string err;
            string letter = ParseLetter(stdout, out err);
            if (letter.Length == 1) return letter;

            if (err.StartsWith("NOTFOUND:", StringComparison.OrdinalIgnoreCase))
            {
                log("MSXMEDIA partition not visible yet; asking diskpart to rescan...");
                DiskpartRescan(log);
                Thread.Sleep(500);
                stdout = RunPowerShell(script, out errOut);
                letter = ParseLetter(stdout, out err);
                if (letter.Length == 1) return letter;
            }

            StringBuilder msg = new StringBuilder();
            msg.Append("Could not assign a drive letter to the MSXMEDIA partition.");
            if (err.Length > 0) msg.Append(" ").Append(err);
            if (errOut.Length > 0) msg.Append(" ").Append(errOut);
            throw new IOException(msg.ToString());
        }
    }

    internal static class PhysicalWriter
    {
        public static string Write(ImageSource image, ImageLayout layout, DiskInfo disk, WriteOptions options,
            bool allowInternal, Action<int, string> progress, Action<string> log, Func<bool> cancelled)
        {
            if (disk == null) throw new InvalidOperationException("No target disk selected");
            if (disk.IsSystem || disk.IsBoot)
                throw new InvalidOperationException("Refusing to write the system/boot disk (Disk " + disk.Number + ")");
            if (disk.IsReadOnly)
                throw new InvalidOperationException("Disk " + disk.Number + " is read-only");
            if (disk.IsOffline)
                throw new InvalidOperationException("Disk " + disk.Number + " is offline");
            if (!disk.IsUsb && !allowInternal)
                throw new InvalidOperationException("Refusing to write an internal disk while 'Allow internal disks' is not enabled");
            if (progress == null) progress = delegate(int p, string m) { };
            if (log == null) log = delegate(string m) { };
            if (cancelled == null) cancelled = delegate() { return false; };

            int n = disk.Number;
            WritePlan plan = null;
            List<SafeFileHandle> locked = new List<SafeFileHandle>();
            SafeFileHandle handle = null;
            try
            {
                progress(0, "Locking volumes on Disk " + n + "...");
                locked = Native.LockVolumes(n, log);
                progress(1, "Opening Disk " + n + "...");
                handle = Native.OpenPhysicalDisk(n);
                long diskBytes = Native.GetDiskLength(handle);
                log("Disk " + n + " reports " + diskBytes.ToString(CultureInfo.InvariantCulture) + " bytes (" + Util.FormatBytes((double)diskBytes) + ")");

                plan = Planner.Compute(layout, diskBytes, options);
                if (!plan.Valid) throw new InvalidOperationException(plan.Error);
                log("Plan: ISO " + Util.FormatMiB(plan.IsoMiB) + ", MSXMEDIA " + Util.FormatMiB(plan.MsxMiB) +
                    " (rebuilt FAT32)" +
                    (plan.PersistSectors > 0 ? ", persistence " + Util.FormatMiB(plan.PersistMiB) + " (ext2)" : ", no persistence") +
                    ", total used " + Util.FormatMiB(plan.TotalUsedMiB) + " of " + Util.FormatMiB(plan.DiskMiB));

                DiskBlockTarget target = new DiskBlockTarget(handle);
                ImageWriter.WriteLayout(image, layout, plan, target, progress, cancelled);
                if (!target.UpdateProperties())
                    log("Warning: IOCTL_DISK_UPDATE_PROPERTIES failed; Windows may need a rescan");
                log("Write finished and flushed; releasing volume locks...");
            }
            finally
            {
                if (handle != null)
                {
                    try { handle.Dispose(); } catch { }
                }
                for (int i = locked.Count - 1; i >= 0; i--)
                {
                    try { locked[i].Dispose(); } catch { }
                }
            }

            progress(90, "Refreshing storage and assigning drive letter...");
            string letter = DriveLetterAssigner.Assign(n, plan.MsxStartSector * 512L, plan.MsxSectors * 512L,
                plan.PersistSectors > 0 ? plan.PersistStartSector * 512L : 0L,
                plan.PersistSectors > 0 ? plan.PersistSectors * 512L : 0L, log);

            // Give Windows a moment to mount the FAT32 volume.
            string rootPath = letter + ":\\";
            for (int i = 0; i < 20; i++)
            {
                if (Directory.Exists(rootPath)) break;
                Thread.Sleep(250);
            }
            Native.NotifyDriveAdded(letter + ":");
            progress(100, "Done. MSXMEDIA is available as " + letter + ":");
            return letter;
        }
    }
}
