using System;
using System.Text;

namespace MSXCore.WinStaller
{
    internal static class ImageWriter
    {
        public static void WriteLayout(ImageSource image, ImageLayout layout, WritePlan plan, IBlockTarget target,
            Action<int, string> report, Func<bool> cancelled)
        {
            if (plan == null || !plan.Valid) throw new InvalidOperationException(plan == null ? "Invalid write plan" : plan.Error);
            if (report == null) report = delegate(int p, string m) { };
            if (cancelled == null) cancelled = delegate() { return false; };

            if (cancelled()) throw new OperationCanceledException("Cancelled before writing");

            report(0, "Writing partition table...");
            byte[] mbr = PartitionTable.BuildMbr(layout.BaseMbr, plan.MsxStartSector, plan.MsxSectors,
                plan.PersistStartSector, plan.PersistSectors);
            target.Write(0, mbr, 0, mbr.Length);

            long msxOffset = plan.MsxStartSector * 512L;
            long msxBytes = plan.MsxSectors * 512L;

            if (msxOffset > 512)
            {
                report(1, "Writing ISO / EFI area (" + Util.FormatMiB(msxOffset / 1048576.0) + ")...");
                CopyRange(image, target, 512, 512, msxOffset - 512, 2, 35, "Writing ISO / EFI area...", report, cancelled);
            }
            if (cancelled()) throw new OperationCanceledException("Cancelled");

            report(35, "Building FAT32 MSXMEDIA partition (" + Util.FormatMiB(plan.MsxMiB) + ")...");
            FatNode tree = Assets.BuildMsxMediaTree();
            Fat32Builder.Build(target, msxOffset, msxBytes, "MSXMEDIA", tree);
            report(70, "FAT32 MSXMEDIA partition written");
            if (cancelled()) throw new OperationCanceledException("Cancelled");

            if (plan.PersistSectors > 0)
            {
                report(70, "Building ext2 persistence partition (" + Util.FormatMiB(plan.PersistMiB) + ")...");
                byte[] content = Encoding.ASCII.GetBytes("/ union\n");
                Ext2Builder.Build(target, plan.PersistStartSector * 512L, plan.PersistSectors * 512L,
                    "msxpersistence", content);
                report(80, "ext2 persistence partition written");
            }

            report(82, "Flushing write cache...");
            target.Flush();
            report(88, "Write cache flushed");
        }

        private static void CopyRange(ImageSource image, IBlockTarget target, long srcOffset, long dstOffset,
            long length, int startPct, int endPct, string label, Action<int, string> report, Func<bool> cancelled)
        {
            const int Chunk = 2 * 1024 * 1024;
            byte[] buf = new byte[Chunk];
            long done = 0;
            int lastPct = -1;
            while (done < length)
            {
                if (cancelled()) throw new OperationCanceledException("Cancelled during copy");
                int n = (int)Math.Min((long)Chunk, length - done);
                image.Read(srcOffset + done, buf, n);
                target.Write(dstOffset + done, buf, 0, n);
                done += n;
                int pct = startPct + (int)((endPct - startPct) * done / length);
                if (pct != lastPct)
                {
                    lastPct = pct;
                    report(pct, label + " " + Util.FormatMiB(done / 1048576.0) + " / " + Util.FormatMiB(length / 1048576.0));
                }
            }
        }
    }
}
