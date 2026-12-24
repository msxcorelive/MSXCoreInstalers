using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using Avalonia;

namespace MSXCore.Staller
{
    internal static class Program
    {
        public const string Version = "1.0.0";
        private static bool machineMode;

        private static void WriteLine(string s)
        {
            try
            {
                Console.WriteLine(s);
                if (machineMode) Console.Out.Flush();
            }
            catch { }
        }

        private static void PrintUsage()
        {
            WriteLine("MSXCore LinuxStaller " + Version + " (" + EmbeddedImageSource.Architecture + ")");
            WriteLine("");
            WriteLine("Usage (GUI):");
            WriteLine("  MSXCore-LinuxStaller-" + EmbeddedImageSource.Architecture + ".AppImage");
            WriteLine("");
            WriteLine("Developer command line (console):");
            WriteLine("  --selftest-fat32 <file> <MiB>   Build a FAT32 MSXMEDIA test image");
            WriteLine("  --selftest-ext2  <file> <MiB>   Build an ext2 persistence test image");
            WriteLine("  --write-file <out.img> <diskMiB> [--msx-mib <MiB>] [--persist] [--image <path>]");
            WriteLine("                                  Write the full layout to an image file");
            WriteLine("                                  using the embedded ISO/EFI slice and rebuilt");
            WriteLine("                                  MSXMEDIA FAT32 (same engine as physical disks)");
            WriteLine("  --list-disks                    List physical disks (/sys/block)");
            WriteLine("  --write-disk <N|/dev/sdX> [--msx-mib <MiB>] [--persist] [--allow-internal]");
            WriteLine("               [--expect-bytes <bytes>] [--image <path>]");
            WriteLine("                                  DESTRUCTIVE: write the full layout to");
            WriteLine("                                  a physical disk (same path as the GUI: unmount,");
            WriteLine("                                  exclusive raw write, partition rescan, mount)");
            WriteLine("                                  Run as root (sudo) or via the GUI elevation.");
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

        private static long ParseLong(string s, string what)
        {
            long v;
            if (!long.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out v))
                throw new ArgumentException("Invalid " + what + ": " + s);
            return v;
        }

        [STAThread]
        private static int Main(string[] args)
        {
            if (args != null && args.Length > 0)
            {
                string first = args[0];
                if (first == "--smoke-gui")
                {
                    App.SmokeTest = true;
                    args = new string[0];
                }
                else if (first.StartsWith("--", StringComparison.Ordinal) || first == "-h" || first == "-v" || first == "/?")
                    return RunCli(args);
            }
            try
            {
                App.StartupError = null;
                AppBuilder builder = App.BuildAvaloniaApp();
                builder.StartWithClassicDesktopLifetime(args ?? new string[0]);
                string err = App.StartupError;
                if (!string.IsNullOrEmpty(err))
                {
                    Console.Error.WriteLine("Fatal error: " + err);
                    return 1;
                }
                return 0;
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine("Fatal error: " + ex.Message);
                return 1;
            }
        }

        private static ImageSource OpenImage(string imagePath)
        {
            if (!string.IsNullOrEmpty(imagePath))
            {
                if (!File.Exists(imagePath))
                    throw new FileNotFoundException("Image file not found: " + imagePath);
                return new ExternalImageSource(imagePath);
            }
            EmbeddedImageSource img = EmbeddedImageSource.TryOpen();
            if (img == null)
                throw new InvalidOperationException("Embedded " + EmbeddedImageSource.ImageFileName +
                    " not found in executable footer; build the AppImage with build-linux.sh " +
                    "(or pass --image <path> to use an external image)");
            return img;
        }

        private static string DescribeImage(ImageSource img, ImageLayout layout)
        {
            string s = img.DisplayName + " " + Util.FormatBytes(layout.ImageBytes);
            if (!string.IsNullOrEmpty(img.Sha256Hex)) s += " SHA-256 " + img.Sha256Hex;
            return s;
        }

        private static int RunCli(string[] args)
        {
            machineMode = false;
            try
            {
                string cmd = args[0].ToLowerInvariant();
                if (cmd == "--help" || cmd == "-h" || cmd == "/?")
                {
                    PrintUsage();
                    return 0;
                }
                if (cmd == "--version" || cmd == "-v")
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
                            " | " + d.DevicePath +
                            " | " + Util.FormatBytes((double)d.SizeBytes) + " | " + d.TypeText +
                            (d.IsProtected ? " | SYSTEM PROTECTED" : "") +
                            (d.IsReadOnly ? " | READ-ONLY" : "") +
                            (d.IsOffline ? " | OFFLINE" : "") +
                            " | mounted: " + (string.IsNullOrEmpty(d.MountPoint) ? "-" : d.MountPoint) +
                            " | partitions: " + d.AllPartitionsText);
                    }
                    return 0;
                }
                if (cmd == "--write-disk")
                {
                    if (args.Length < 2) { PrintUsage(); return 2; }
                    string selector = args[1];
                    WriteOptions opt = new WriteOptions();
                    bool allowInternal = false;
                    string imagePath = "";
                    string cancelFile = "";
                    long expectBytes = 0;
                    MountRequest mount = new MountRequest();
                    bool noMount = false;
                    for (int i = 2; i < args.Length; i++)
                    {
                        string a = args[i].ToLowerInvariant();
                        if (a == "--persist") opt.Persistence = true;
                        else if (a == "--no-persist") opt.Persistence = false;
                        else if (a == "--allow-internal") allowInternal = true;
                        else if (a == "--progress-machine") { machineMode = true; }
                        else if (a == "--no-mount") noMount = true;
                        else if (a == "--msx-mib")
                        {
                            if (i + 1 >= args.Length) throw new ArgumentException("--msx-mib requires a value");
                            opt.CustomMsx = true;
                            opt.MsxMiB = ParseInt(args[i + 1], "MSXMEDIA MiB");
                            i++;
                        }
                        else if (a == "--expect-bytes")
                        {
                            if (i + 1 >= args.Length) throw new ArgumentException("--expect-bytes requires a value");
                            expectBytes = ParseLong(args[i + 1], "expected bytes");
                            i++;
                        }
                        else if (a == "--image")
                        {
                            if (i + 1 >= args.Length) throw new ArgumentException("--image requires a value");
                            imagePath = args[i + 1];
                            i++;
                        }
                        else if (a == "--cancel-file")
                        {
                            if (i + 1 >= args.Length) throw new ArgumentException("--cancel-file requires a value");
                            cancelFile = args[i + 1];
                            i++;
                        }
                        else if (a == "--mount-user")
                        {
                            if (i + 1 >= args.Length) throw new ArgumentException("--mount-user requires a value");
                            mount.UserName = args[i + 1];
                            i++;
                        }
                        else if (a == "--mount-uid")
                        {
                            if (i + 1 >= args.Length) throw new ArgumentException("--mount-uid requires a value");
                            mount.Uid = ParseInt(args[i + 1], "mount uid");
                            i++;
                        }
                        else if (a == "--mount-gid")
                        {
                            if (i + 1 >= args.Length) throw new ArgumentException("--mount-gid requires a value");
                            mount.Gid = ParseInt(args[i + 1], "mount gid");
                            i++;
                        }
                        else throw new ArgumentException("Unknown option: " + args[i]);
                    }
                    if (noMount) mount = null;
                    else if (mount.Uid < 0) mount = null;
                    return RunWriteDisk(selector, opt, allowInternal, expectBytes, imagePath, cancelFile, mount);
                }
                if (cmd == "--write-file")
                {
                    if (args.Length < 3) { PrintUsage(); return 2; }
                    string outPath = args[1];
                    int diskMiB = ParseInt(args[2], "disk MiB");
                    if (diskMiB < 1) throw new ArgumentException("disk MiB must be positive");
                    WriteOptions opt = new WriteOptions();
                    string imagePath = "";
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
                        else if (a == "--image")
                        {
                            if (i + 1 >= args.Length) throw new ArgumentException("--image requires a value");
                            imagePath = args[i + 1];
                            i++;
                        }
                        else throw new ArgumentException("Unknown option: " + args[i]);
                    }
                    return RunWriteFile(outPath, diskMiB, opt, imagePath);
                }
                WriteLine("Unknown option: " + args[0]);
                PrintUsage();
                return 2;
            }
            catch (OperationCanceledException)
            {
                if (machineMode) WriteLine("RESULT\tCANCELLED\tWrite cancelled; the target disk is INCOMPLETE");
                else WriteLine("CANCELLED: write stopped; the target disk is INCOMPLETE and must be rewritten");
                return 130;
            }
            catch (Exception ex)
            {
                if (Environment.GetEnvironmentVariable("MSXSTALLER_DEBUG") == "1")
                {
                    Console.Error.WriteLine(ex.ToString());
                    Console.Error.Flush();
                }
                if (machineMode) WriteLine("RESULT\tERROR\t" + ex.Message.Replace('\n', ' ').Replace('\r', ' ').Replace('\t', ' '));
                else WriteLine("ERROR: " + ex.Message);
                return 1;
            }
        }

        private static int RunWriteDisk(string selector, WriteOptions opt, bool allowInternal, long expectBytes,
            string imagePath, string cancelFile, MountRequest mount)
        {
            DiskInfo target = DiskEnumerator.FindBySelector(selector);
            if (target == null) throw new InvalidOperationException("Disk " + selector + " was not found");
            WriteLine("Target: Disk " + target.Number.ToString(CultureInfo.InvariantCulture) + " - " + target.ModelText +
                " | " + target.DevicePath + " | " + Util.FormatBytes((double)target.SizeBytes) + " | " + target.TypeText);
            WriteLine("Partitions before: " + target.AllPartitionsText);
            if (target.IsSystem || target.IsBoot)
                throw new InvalidOperationException("Refusing to write the system/boot disk (" + target.DevicePath + ")");
            if (target.IsReadOnly)
                throw new InvalidOperationException("Disk " + target.DevicePath + " is read-only");
            if (!target.IsWritable)
                throw new InvalidOperationException("Disk " + target.DevicePath + " is not writable");
            if (!target.IsUsb && !allowInternal)
                throw new InvalidOperationException("Disk " + selector + " is internal; pass --allow-internal to confirm (not recommended)");

            using (ImageSource img = OpenImage(imagePath))
            {
                ImageLayout layout = ImageLayout.Read(img);
                WriteLine("Image: " + DescribeImage(img, layout));

                Action<int, string> progress = delegate(int pct, string msg)
                {
                    if (machineMode) WriteLine("PROGRESS\t" + pct.ToString(CultureInfo.InvariantCulture) + "\t" + msg);
                    else WriteLine("[" + pct.ToString(CultureInfo.InvariantCulture) + "%] " + msg);
                };
                Action<string> log = delegate(string msg)
                {
                    if (machineMode) WriteLine("LOG\t" + msg);
                    else WriteLine("LOG: " + msg);
                };
                Func<bool> cancelled = delegate()
                {
                    if (string.IsNullOrEmpty(cancelFile)) return false;
                    try { return File.Exists(cancelFile); } catch { return false; }
                };

                WriteResult res = PhysicalWriter.Write(img, layout, target, opt, allowInternal, expectBytes,
                    progress, log, cancelled, mount);
                if (machineMode)
                    WriteLine("RESULT\tOK\t" + res.PartitionPath + "\t" + res.MountPoint);
                else if (res.MountPoint.Length > 0)
                    WriteLine("OK: Disk " + target.Number.ToString(CultureInfo.InvariantCulture) + " written; MSXMEDIA mounted at " + res.MountPoint);
                else
                    WriteLine("OK: Disk " + target.Number.ToString(CultureInfo.InvariantCulture) + " written; MSXMEDIA partition = " + res.PartitionPath);
                return 0;
            }
        }

        private static int RunWriteFile(string outPath, int diskMiB, WriteOptions opt, string imagePath)
        {
            using (ImageSource img = OpenImage(imagePath))
            {
                ImageLayout layout = ImageLayout.Read(img);
                WriteLine("Image: " + DescribeImage(img, layout));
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
