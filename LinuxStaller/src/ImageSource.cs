using System;
using System.IO;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;

namespace MSXCore.Staller
{
    internal abstract class ImageSource : IDisposable
    {
        public abstract long Length { get; }
        public abstract string DisplayName { get; }
        public abstract string Sha256Hex { get; }
        public abstract void Read(long offset, byte[] buffer, int count);
        public virtual void Dispose() { }
    }

    internal sealed class EmbeddedImageSource : ImageSource
    {
        public const int FooterSize = 64;
        public static readonly byte[] Magic = Encoding.ASCII.GetBytes("MSXCORE-IMG-V1\0\0");

        private readonly FileStream stream;
        private readonly long dataOffset;
        private readonly long dataLength;
        private readonly string sha;

        private EmbeddedImageSource(FileStream stream, long dataOffset, long dataLength, string sha)
        {
            this.stream = stream;
            this.dataOffset = dataOffset;
            this.dataLength = dataLength;
            this.sha = sha;
        }

#if MSX_PRODUCT_MODERN
        public const string Architecture = "modern-amd64";
        public const string ProductName = "MSXCore Modern";
        public static string ImageFileName { get { return "msxcore-modern-amd64.img"; } }
#elif MSX_IMAGE_X86
        public const string Architecture = "x86";
        public const string ProductName = "MSXCore Live";
        public static string ImageFileName { get { return "msxcore-live-x86.img"; } }
#else
        public const string Architecture = "amd64";
        public const string ProductName = "MSXCore Live";
        public static string ImageFileName { get { return "msxcore-live-amd64.img"; } }
#endif

        public override long Length { get { return dataLength; } }
        public override string DisplayName { get { return ImageFileName + " (embedded ISO/EFI)"; } }
        public override string Sha256Hex { get { return sha; } }

        public override void Read(long offset, byte[] buffer, int count)
        {
            if (offset < 0 || count < 0 || offset + count > dataLength)
                throw new IOException("Embedded image read out of range");
            stream.Seek(dataOffset + offset, SeekOrigin.Begin);
            int done = 0;
            while (done < count)
            {
                int n = stream.Read(buffer, done, count - done);
                if (n <= 0) throw new EndOfStreamException("Unexpected end of embedded image");
                done += n;
            }
        }

        public override void Dispose()
        {
            stream.Dispose();
        }

        public static EmbeddedImageSource TryOpen()
        {
            string exePath;
            try { exePath = ProcessPath(); }
            catch { return null; }
            FileStream fs = null;
            try
            {
                fs = new FileStream(exePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                if (fs.Length < FooterSize) { fs.Dispose(); return null; }
                fs.Seek(-FooterSize, SeekOrigin.End);
                byte[] footer = new byte[FooterSize];
                int got = 0;
                while (got < FooterSize)
                {
                    int n = fs.Read(footer, got, FooterSize - got);
                    if (n <= 0) break;
                    got += n;
                }
                if (got != FooterSize) { fs.Dispose(); return null; }
                for (int i = 0; i < Magic.Length; i++)
                {
                    if (footer[i] != Magic[i]) { fs.Dispose(); return null; }
                }
                long dataOffset = BitConverter.ToInt64(footer, 16);
                long dataLength = BitConverter.ToInt64(footer, 24);
                if (dataOffset < 0 || dataLength <= 0 || dataOffset + dataLength + FooterSize > fs.Length)
                {
                    fs.Dispose();
                    return null;
                }
                byte[] hash = new byte[32];
                Buffer.BlockCopy(footer, 32, hash, 0, 32);
                StringBuilder sb = new StringBuilder(64);
                for (int i = 0; i < hash.Length; i++) sb.Append(hash[i].ToString("x2"));
                return new EmbeddedImageSource(fs, dataOffset, dataLength, sb.ToString());
            }
            catch
            {
                if (fs != null) fs.Dispose();
                return null;
            }
        }

        public static string ProcessPath()
        {
            // On .NET (Core) Linux, Assembly.Location is the managed .dll, while
            // Environment.ProcessPath is the real apphost (where build-appimage.sh
            // appends the image + footer).
            try
            {
                string p = Environment.ProcessPath;
                if (!string.IsNullOrEmpty(p) && File.Exists(p)) return p;
            }
            catch { }
            try
            {
                string p = Assembly.GetExecutingAssembly().Location;
                if (!string.IsNullOrEmpty(p) && File.Exists(p)) return p;
            }
            catch { }
            return System.Diagnostics.Process.GetCurrentProcess().MainModule.FileName;
        }
    }

    internal sealed class ExternalImageSource : ImageSource
    {
        private readonly FileStream stream;
        private readonly string path;

        public ExternalImageSource(string path)
        {
            this.path = path;
            stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        }

        public override long Length { get { return stream.Length; } }
        public override string DisplayName { get { return Path.GetFileName(path) + " (external)"; } }
        public override string Sha256Hex { get { return ""; } }

        public override void Read(long offset, byte[] buffer, int count)
        {
            if (offset < 0 || count < 0 || offset + count > stream.Length)
                throw new IOException("Image read out of range");
            stream.Seek(offset, SeekOrigin.Begin);
            int done = 0;
            while (done < count)
            {
                int n = stream.Read(buffer, done, count - done);
                if (n <= 0) throw new EndOfStreamException("Unexpected end of image file");
                done += n;
            }
        }

        public override void Dispose()
        {
            stream.Dispose();
        }
    }

    internal sealed class ImageLayout
    {
        public long ImageBytes;
        public long MsxStartSector;
        public long BaseMsxSectors;
        public byte[] BaseMbr;

        public long IsoBytes { get { return MsxStartSector * 512L; } }
        public int BaseMsxMiB { get { return (int)(BaseMsxSectors / 2048L); } }

        public static ImageLayout Read(ImageSource image)
        {
            if (image.Length < PartitionTable.MbrSize)
                throw new InvalidOperationException("Image is too small");
            byte[] mbr = new byte[PartitionTable.MbrSize];
            image.Read(0, mbr, mbr.Length);
            PartitionEntry[] entries = PartitionTable.Parse(mbr);
            PartitionEntry data = entries[2];
            if (data.Sectors == 0 || data.StartLba == 0)
                throw new InvalidOperationException("Partition 3 (MSXMEDIA) not found in the image MBR");
            if (data.Type != PartitionTable.TypeFat32Lba)
                throw new InvalidOperationException("Partition 3 in the image is not FAT32 LBA (type 0x0C)");

            if (data.StartLba < (PartitionTable.MbrSize / 512))
                throw new InvalidOperationException("Partition 3 start sector is invalid");
            if (data.Sectors == 0 || (data.Sectors % 2048L) != 0)
                throw new InvalidOperationException("Partition 3 size in the image MBR is invalid");

            ImageLayout layout = new ImageLayout();
            layout.ImageBytes = image.Length;
            layout.BaseMbr = mbr;
            layout.MsxStartSector = data.StartLba;
            layout.BaseMsxSectors = data.Sectors;
            // The embedded image contains only the ISO/EFI area (up to MSXMEDIA);
            // the default MSXMEDIA partition size comes from the MBR.
            if ((long)data.StartLba * 512L > image.Length)
                throw new InvalidOperationException("Image does not contain the full ISO/EFI area");
            return layout;
        }
    }
}
