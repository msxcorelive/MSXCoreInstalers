using System;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace MSXCore.Staller
{
    internal static class LibC
    {
        public const int O_RDONLY = 0;
        public const int O_WRONLY = 1;
        public const int O_RDWR = 2;
        public const int O_CLOEXEC = 0x80000;
        public const int O_EXCL = 0x80;

        public const int EPERM = 1;
        public const int ENOENT = 2;
        public const int EACCES = 13;
        public const int EBUSY = 16;
        public const int EROFS = 30;

        public const ulong BLKRRPART = 0x125F;
        public const ulong BLKFLSBUF = 0x1261;

        [DllImport("libc", SetLastError = true)]
        private static extern int open([MarshalAs(UnmanagedType.LPUTF8Str)] string pathname, int flags);

        [DllImport("libc", SetLastError = true)]
        private static extern int close(int fd);

        [DllImport("libc", SetLastError = true)]
        private static extern int fsync(int fd);

        [DllImport("libc", SetLastError = true)]
        private static extern int ioctl(int fd, ulong request, IntPtr arg);

        [DllImport("libc", SetLastError = true)]
        private static extern int umount2([MarshalAs(UnmanagedType.LPUTF8Str)] string target, int flags);

        [DllImport("libc", SetLastError = true)]
        private static extern int swapoff([MarshalAs(UnmanagedType.LPUTF8Str)] string path);

        [DllImport("libc", SetLastError = true)]
        private static extern int mount([MarshalAs(UnmanagedType.LPUTF8Str)] string source,
            [MarshalAs(UnmanagedType.LPUTF8Str)] string target,
            [MarshalAs(UnmanagedType.LPUTF8Str)] string fstype, ulong flags,
            [MarshalAs(UnmanagedType.LPUTF8Str)] string data);

        [DllImport("libc", SetLastError = true)]
        private static extern int umount([MarshalAs(UnmanagedType.LPUTF8Str)] string target);

        [DllImport("libc")]
        private static extern uint geteuid();

        [DllImport("libc")]
        private static extern uint getuid();

        [DllImport("libc")]
        private static extern uint getgid();

        [DllImport("libc")]
        private static extern IntPtr strerror(int errnum);

        [DllImport("libc", SetLastError = true)]
        private static extern IntPtr realpath([MarshalAs(UnmanagedType.LPUTF8Str)] string path, IntPtr resolved);

        [DllImport("libc")]
        private static extern void free(IntPtr ptr);

        [DllImport("libc", SetLastError = true)]
        private static extern nint pwrite(int fd, IntPtr buf, nuint count, long offset);

        public const int EINTR = 4;

        public static long PWrite(int fd, byte[] buffer, int index, int count, long offset)
        {
            System.Runtime.InteropServices.GCHandle pinned = System.Runtime.InteropServices.GCHandle.Alloc(buffer, System.Runtime.InteropServices.GCHandleType.Pinned);
            try
            {
                IntPtr p = IntPtr.Add(pinned.AddrOfPinnedObject(), index);
                return (long)pwrite(fd, p, (nuint)count, offset);
            }
            finally
            {
                pinned.Free();
            }
        }

        /// <summary>Resolves symlinks (like /sys/class/block/sda) to the canonical path; null if missing.</summary>
        public static string RealPath(string path)
        {
            try
            {
                IntPtr p = realpath(path, IntPtr.Zero);
                if (p == IntPtr.Zero) return null;
                try { return Marshal.PtrToStringUTF8(p); }
                finally { free(p); }
            }
            catch { return null; }
        }

        public static uint GetEuid()
        {
            try { return geteuid(); } catch { return 1; }
        }

        public static int GetUid()
        {
            try { return (int)getuid(); } catch { return -1; }
        }

        public static int GetGid()
        {
            try { return (int)getgid(); } catch { return -1; }
        }

        public static string ErrorText(int errno)
        {
            try
            {
                IntPtr p = strerror(errno);
                if (p != IntPtr.Zero)
                {
                    string s = Marshal.PtrToStringUTF8(p);
                    if (!string.IsNullOrEmpty(s)) return s;
                }
            }
            catch { }
            return "errno " + errno;
        }

        public static int LastErrno()
        {
            return Marshal.GetLastPInvokeError();
        }

        /// <summary>Opens a block device exclusively. Throws IOException with errno text on failure.</summary>
        public static SafeFileHandle OpenExclusive(string path)
        {
            int fd = open(path, O_RDWR | O_EXCL | O_CLOEXEC);
            if (fd < 0)
            {
                int err = LastErrno();
                throw new System.IO.IOException("Cannot open " + path + " exclusively: " + ErrorText(err) +
                    (err == EBUSY ? " (device is mounted or in use)" : "") + " [errno " + err + "]");
            }
            return new SafeFileHandle((IntPtr)fd, true);
        }

        public static int Fsync(int fd)
        {
            return fsync(fd);
        }

        public static int BlkRrPart(int fd)
        {
            return ioctl(fd, BLKRRPART, IntPtr.Zero);
        }

        public static int BlkFlushBuf(int fd)
        {
            return ioctl(fd, BLKFLSBUF, IntPtr.Zero);
        }

        public static int Umount(string mountPoint)
        {
            return umount2(mountPoint, 0);
        }

        public static int SwapOff(string devicePath)
        {
            return swapoff(devicePath);
        }

        public static int Mount(string source, string target, string fstype, ulong flags, string data)
        {
            return mount(source, target, fstype, flags, data);
        }

        public static int UmountLazy(string target)
        {
            return umount(target);
        }
    }
}
