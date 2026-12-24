using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Windows.Forms;

namespace MSXCore.WinStaller
{
    internal static class Program
    {
        private const string Version = "1.0.0";

        private static void WriteLine(string s)
        {
            try { Console.WriteLine(s); }
            catch { }
        }

        private static void PrintUsage()
        {
            WriteLine("MSXCore WinStaller " + Version + " (" + EmbeddedImageSource.Architecture + ")");
            WriteLine("");
            WriteLine("Usage (GUI):");
            WriteLine("  MSXCore-WinStaller-" + EmbeddedImageSource.Architecture + ".exe");
            WriteLine("");
            WriteLine("Developer command line (console):");
            WriteLine("  --selftest-fat32 <file> <MiB>   Build a FAT32 MSXMEDIA test image");
            WriteLine("  --selftest-ext2  <file> <MiB>   Build an ext2 persistence test image");
            WriteLine("  --write-file <out.img> <diskMiB> [--msx-mib <MiB>] [--persist]");
            WriteLine("                                  Write the full layout to an image file");
            WriteLine("                                  using the embedded ISO/EFI slice and rebuilt");
            WriteLine("                                  MSXMEDIA FAT32 (same engine as physical disks)");
            WriteLine("  --list-disks                    List physical disks (WMI)");
            WriteLine("  --write-disk <N> [--msx-mib <MiB>] [--persist] [--allow-internal]");
            WriteLine("                                  DESTRUCTIVE: write the full layout to");
            WriteLine("                                  physical Disk N using the same path as");
            WriteLine("                                  the GUI (lock, raw write, drive letter)");
            WriteLine("  --version");
            WriteLine("  --help");
        }

        private static int ParseInt(string s, string what)
        {
            int v;
            if (!int.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out v))
                throw new ArgumentException("Invalid " + what + ": " + s);
            return v;
        }

        [STAThread]
        private static int Main(string[] args)
        {
            if (args != null && args.Length > 0)
            {
                try { Native.AttachConsole(-1); } catch { }
                if (args[0].StartsWith("--", StringComparison.Ordinal) || args[0] == "-h" || args[0] == "/?")
                    return RunCli(args);
            }

            try
            {
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                try { Native.SetProcessDPIAware(); } catch { }
                Application.Run(new MainForm());
                return 0;
            }
            catch (Exception ex)
            {
                MessageBox.Show("Fatal error:\n\n" + ex.Message, "MSXCore WinStaller", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return 1;
            }
        }

        private static int RunCli(string[] args)
        {
            try
            {
                string cmd = args[0].ToLowerInvariant();
                if (cmd == "--help" || cmd == "-h" || cmd == "/?")
                {
                    PrintUsage();
                    return 0;
                }
                if (cmd == "--version")
                {
                    WriteLine(Version);
                    return 0;
                }
                if (cmd == "--selftest-fat32")
                {
                    if (args.Length < 3) { PrintUsage(); return 2; }
                    string path = args[1];
                    int mib = ParseInt(args[2], "MiB");
                    if (mib < Planner.MinMsxMiB || mib > Planner.MaxMsxMiB)
                        throw new ArgumentException("MiB must be between " + Planner.MinMsxMiB + " and " + Planner.MaxMsxMiB);
                    long bytes = (long)mib * 1048576L;
                    using (FileBlockTarget target = new FileBlockTarget(path, bytes))
                    {
                        FatNode tree = Assets.BuildMsxMediaTree();
                        Fat32Builder.Build(target, 0, bytes, "MSXMEDIA", tree);
                        target.Flush();
                    }
                    WriteLine("OK: FAT32 MSXMEDIA test image written: " + path + " (" + mib + " MiB)");
                    return 0;
                }
                if (cmd == "--selftest-ext2")
                {
                    if (args.Length < 3) { PrintUsage(); return 2; }
                    string path = args[1];
                    int mib = ParseInt(args[2], "MiB");
                    if (mib < 1 || mib > 1048576) throw new ArgumentException("MiB out of range");
                    long bytes = (long)mib * 1048576L;
                    using (FileBlockTarget target = new FileBlockTarget(path, bytes))
                    {
                        Ext2Builder.Build(target, 0, bytes, "msxpersistence", Encoding.ASCII.GetBytes("/ union\n"));
                        target.Flush();
                    }
                    WriteLine("OK: ext2 persistence test image written: " + path + " (" + mib + " MiB)");
                    return 0;
                }
                if (cmd == "--list-disks")
                {
                    List<DiskInfo> list = DiskEnumerator.ListDisks();
                    for (int i = 0; i < list.Count; i++)
                    {
                        DiskInfo d = list[i];
                        WriteLine("Disk " + d.Number.ToString(CultureInfo.InvariantCulture) + ": " + d.ModelText +
                            " | " + Util.FormatBytes((double)d.SizeBytes) + " | " + d.TypeText +
                            (d.IsProtected ? " | SYSTEM PROTECTED" : "") +
                            (d.IsReadOnly ? " | READ-ONLY" : "") +
                            (d.IsOffline ? " | OFFLINE" : "") +
                            " | partitions: " + d.AllPartitionsText);
                    }
                    return 0;
                }
                if (cmd == "--write-disk")
                {
                    if (args.Length < 2) { PrintUsage(); return 2; }
                    int diskNumber = ParseInt(args[1], "disk number");
                    WriteOptions opt = new WriteOptions();
                    bool allowInternal = false;
                    for (int i = 2; i < args.Length; i++)
                    {
                        string a = args[i].ToLowerInvariant();
                        if (a == "--persist") opt.Persistence = true;
                        else if (a == "--no-persist") opt.Persistence = false;
                        else if (a == "--allow-internal") allowInternal = true;
                        else if (a == "--msx-mib")
                        {
                            if (i + 1 >= args.Length) throw new ArgumentException("--msx-mib requires a value");
                            opt.CustomMsx = true;
                            opt.MsxMiB = ParseInt(args[i + 1], "MSXMEDIA MiB");
                            i++;
                        }
                        else throw new ArgumentException("Unknown option: " + args[i]);
                    }
                    return RunWriteDisk(diskNumber, opt, allowInternal);
                }
                if (cmd == "--write-file")
                {
                    if (args.Length < 3) { PrintUsage(); return 2; }
                    string outPath = args[1];
                    int diskMiB = ParseInt(args[2], "disk MiB");
                    if (diskMiB < 1) throw new ArgumentException("disk MiB must be positive");
                    WriteOptions opt = new WriteOptions();
                    for (int i = 3; i < args.Length; i++)
                    {
                        string a = args[i].ToLowerInvariant();
                        if (a == "--persist") opt.Persistence = true;
                        else if (a == "--no-persist") opt.Persistence = false;
                        else if (a == "--msx-mib")
                        {
                            if (i + 1 >= args.Length) throw new ArgumentException("--msx-mib requires a value");
                            opt.CustomMsx = true;
                            opt.MsxMiB = ParseInt(args[i + 1], "MSXMEDIA MiB");
                            i++;
                        }
                        else throw new ArgumentException("Unknown option: " + args[i]);
                    }
                    return RunWriteFile(outPath, diskMiB, opt);
                }
                WriteLine("Unknown option: " + args[0]);
                PrintUsage();
                return 2;
            }
            catch (Exception ex)
            {
                WriteLine("ERROR: " + ex.Message);
                return 1;
            }
        }

        private static int RunWriteDisk(int diskNumber, WriteOptions opt, bool allowInternal)
        {
            DiskInfo target = null;
            List<DiskInfo> disks = DiskEnumerator.ListDisks();
            for (int i = 0; i < disks.Count; i++)
            {
                if (disks[i].Number == diskNumber) { target = disks[i]; break; }
            }
            if (target == null) throw new InvalidOperationException("Disk " + diskNumber + " was not found");
            WriteLine("Target: Disk " + target.Number + " - " + target.ModelText + " | " +
                Util.FormatBytes((double)target.SizeBytes) + " | " + target.TypeText);
            WriteLine("Partitions before: " + target.AllPartitionsText);
            if (target.IsSystem || target.IsBoot)
                throw new InvalidOperationException("Refusing to write the system/boot disk");
            if (!target.IsUsb && !allowInternal)
                throw new InvalidOperationException("Disk " + diskNumber + " is internal; pass --allow-internal to confirm (not recommended)");

            using (ImageSource img = EmbeddedImageSource.TryOpen())
            {
                if (img == null)
                    throw new InvalidOperationException("Embedded " + EmbeddedImageSource.ImageFileName + " not found in executable footer; build the full exe with build.ps1");
                ImageLayout layout = ImageLayout.Read(img);
                WriteLine("Embedded image: " + img.DisplayName + " " + Util.FormatBytes(layout.ImageBytes) + " SHA-256 " + img.Sha256Hex);
                string letter = PhysicalWriter.Write(img, layout, target, opt, allowInternal,
                    delegate(int pct, string msg)
                    {
                        WriteLine("[" + pct.ToString(CultureInfo.InvariantCulture) + "%] " + msg);
                    },
                    delegate(string msg)
                    {
                        WriteLine("LOG: " + msg);
                    },
                    delegate() { return false; });
                WriteLine("OK: Disk " + diskNumber + " written; MSXMEDIA drive letter = " + letter + ":");
                return 0;
            }
        }

        private static int RunWriteFile(string outPath, int diskMiB, WriteOptions opt)
        {
            using (ImageSource img = EmbeddedImageSource.TryOpen())
            {
                if (img == null)
                    throw new InvalidOperationException("Embedded " + EmbeddedImageSource.ImageFileName + " not found in executable footer; build the full exe with build.ps1");
                ImageLayout layout = ImageLayout.Read(img);
                WriteLine("Embedded image: " + img.DisplayName + " " + Util.FormatBytes(layout.ImageBytes) + " SHA-256 " + img.Sha256Hex);
                long diskBytes = (long)diskMiB * 1048576L;
                WritePlan plan = Planner.Compute(layout, diskBytes, opt);
                if (!plan.Valid) throw new InvalidOperationException(plan.Error);
                WriteLine("Plan: disk=" + Util.FormatMiB(plan.DiskMiB) +
                    " iso=" + Util.FormatMiB(plan.IsoMiB) +
                    " msx=" + Util.FormatMiB(plan.MsxMiB) + " (rebuild FAT32)" +
                    " persist=" + (plan.PersistSectors > 0 ? Util.FormatMiB(plan.PersistMiB) : "none") +
                    " endSector=" + plan.TotalEndSector.ToString(CultureInfo.InvariantCulture) +
                    "/" + plan.DiskSectors.ToString(CultureInfo.InvariantCulture));
                string lastPhase = "";
                int lastDec = -1;
                using (FileBlockTarget target = new FileBlockTarget(outPath, diskBytes))
                {
                    ImageWriter.WriteLayout(img, layout, plan, target, delegate(int pct, string msg)
                    {
                        bool copyProgress = msg.StartsWith("Writing ISO / EFI area... ", StringComparison.Ordinal) ||
                                            msg.StartsWith("Writing MSXMEDIA partition... ", StringComparison.Ordinal);
                        if (copyProgress)
                        {
                            int dec = pct / 10;
                            if (dec != lastDec)
                            {
                                lastDec = dec;
                                WriteLine("[" + pct.ToString(CultureInfo.InvariantCulture) + "%] " + msg);
                            }
                        }
                        else if (msg != lastPhase)
                        {
                            lastPhase = msg;
                            WriteLine("[" + pct.ToString(CultureInfo.InvariantCulture) + "%] " + msg);
                        }
                    }, delegate() { return false; });
                }
                WriteLine("OK: full layout written to " + outPath);
                return 0;
            }
        }
    }
}
