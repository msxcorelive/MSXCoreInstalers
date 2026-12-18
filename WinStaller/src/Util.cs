using System;
using System.Globalization;
using System.Text;

namespace MSXCore.WinStaller
{
    internal static class Util
    {
        public static void U16(byte[] b, int off, int v)
        {
            b[off] = (byte)(v & 0xFF);
            b[off + 1] = (byte)((v >> 8) & 0xFF);
        }

        public static void U32(byte[] b, int off, uint v)
        {
            b[off] = (byte)(v & 0xFF);
            b[off + 1] = (byte)((v >> 8) & 0xFF);
            b[off + 2] = (byte)((v >> 16) & 0xFF);
            b[off + 3] = (byte)((v >> 24) & 0xFF);
        }

        public static void U64(byte[] b, int off, ulong v)
        {
            U32(b, off, (uint)(v & 0xFFFFFFFF));
            U32(b, off + 4, (uint)(v >> 32));
        }

        public static byte[] AsciiPadded(string s, int length)
        {
            byte[] r = new byte[length];
            if (s != null)
            {
                byte[] src = Encoding.ASCII.GetBytes(s);
                Array.Copy(src, 0, r, 0, Math.Min(src.Length, length));
            }
            return r;
        }

        public static string FormatMiB(double mib)
        {
            if (mib >= 1024.0)
                return (mib / 1024.0).ToString("0.00", CultureInfo.InvariantCulture) + " GiB";
            return mib.ToString("0.#", CultureInfo.InvariantCulture) + " MiB";
        }

        public static string FormatBytes(double bytes)
        {
            return FormatMiB(bytes / 1048576.0);
        }
    }
}
