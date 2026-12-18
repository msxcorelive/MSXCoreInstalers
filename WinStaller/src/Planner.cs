using System;

namespace MSXCore.WinStaller
{
    internal sealed class WriteOptions
    {
        public bool CustomMsx;
        public int MsxMiB;
        public bool Persistence;
        public WriteOptions Clone()
        {
            WriteOptions o = new WriteOptions();
            o.CustomMsx = CustomMsx;
            o.MsxMiB = MsxMiB;
            o.Persistence = Persistence;
            return o;
        }
    }

    internal sealed class WritePlan
    {
        public bool Valid;
        public string Error = "";
        public long DiskSectors;
        public long MsxStartSector;
        public long MsxSectors;
        public long PersistStartSector;
        public long PersistSectors;
        public long TotalEndSector;
        public bool RebuildMsx;
        public int MsxMiB;
        public double PersistMiB;
        public double IsoMiB;
        public double DiskMiB;
        public double TotalUsedMiB;
    }

    internal static class Planner
    {
        public const int MinMsxMiB = 128;
        public const int MaxMsxMiB = 32768;       // FAT32 limit used by Windows for formatting
        public const long MinPersistenceMiB = 64;

        public static WritePlan Compute(ImageLayout layout, long diskBytes, WriteOptions options)
        {
            WritePlan p = new WritePlan();
            p.MsxStartSector = layout.MsxStartSector;
            p.DiskSectors = diskBytes / 512L;
            p.IsoMiB = layout.IsoBytes / 1048576.0;
            p.DiskMiB = diskBytes / 1048576.0;

            if (p.DiskSectors <= layout.MsxStartSector)
            {
                p.Error = "The device is smaller than the image ISO area (" + p.IsoMiB.ToString("0") + " MiB)";
                return p;
            }

            if (options.CustomMsx)
            {
                if (options.MsxMiB < MinMsxMiB || options.MsxMiB > MaxMsxMiB)
                {
                    p.Error = "MSXMEDIA size must be between " + MinMsxMiB + " and " + MaxMsxMiB + " MiB";
                    return p;
                }
                p.MsxMiB = options.MsxMiB;
                p.MsxSectors = (long)options.MsxMiB * 2048L;
                p.RebuildMsx = true;
            }
            else
            {
                p.MsxMiB = layout.BaseMsxMiB;
                p.MsxSectors = layout.BaseMsxSectors;
                p.RebuildMsx = true;
            }

            long availableAfterMsx = p.DiskSectors - layout.MsxStartSector - p.MsxSectors;
            if (availableAfterMsx < 0)
            {
                double neededMiB = (layout.MsxStartSector + p.MsxSectors) / 2048.0;
                p.Error = "Device too small: the layout needs at least " + neededMiB.ToString("0") +
                    " MiB (ISO " + p.IsoMiB.ToString("0") + " MiB + MSXMEDIA " + p.MsxMiB + " MiB)";
                return p;
            }

            if (options.Persistence)
            {
                long availMiB = availableAfterMsx / 2048L;
                long minAvailMiB = (MinPersistenceMiB * 100L + 29L) / 30L; // ceil(64 MiB / 0.30)
                if (availMiB < minAvailMiB)
                {
                    p.Error = "Not enough space for persistence: after MSXMEDIA only " + availMiB +
                        " MiB remain; at least ~" + minAvailMiB + " MiB are needed so the 30% partition has " +
                        MinPersistenceMiB + " MiB";
                    return p;
                }
                // 30% of the space left after MSXMEDIA, rounded down to whole MiB.
                long persistMiB = (availMiB * 30L) / 100L;
                if (persistMiB < MinPersistenceMiB)
                {
                    p.Error = "Persistence partition would be smaller than " + MinPersistenceMiB + " MiB";
                    return p;
                }
                p.PersistSectors = persistMiB * 2048L;
                p.PersistStartSector = layout.MsxStartSector + p.MsxSectors;
                p.PersistMiB = persistMiB;
            }

            p.TotalEndSector = layout.MsxStartSector + p.MsxSectors + p.PersistSectors;
            if (p.TotalEndSector > p.DiskSectors)
            {
                p.Error = "The layout does not fit on the device";
                return p;
            }

            p.TotalUsedMiB = p.TotalEndSector / 2048.0;
            p.Valid = true;
            return p;
        }
    }
}
