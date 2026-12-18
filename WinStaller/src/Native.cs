using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using Microsoft.Win32.SafeHandles;

namespace MSXCore.WinStaller
{
    internal interface IBlockTarget
    {
        void Write(long offset, byte[] buffer, int index, int count);
        void Flush();
    }

    internal static class Native
    {
        public const uint GENERIC_READ = 0x80000000;
        public const uint GENERIC_WRITE = 0x40000000;
        public const uint FILE_SHARE_READ = 0x00000001;
        public const uint FILE_SHARE_WRITE = 0x00000002;
        public const uint FILE_SHARE_DELETE = 0x00000004;
        public const uint OPEN_EXISTING = 3;
        public const uint FILE_ATTRIBUTE_NORMAL = 0x00000080;

        public const uint IOCTL_DISK_GET_LENGTH_INFO = 0x0007405C;
        public const uint IOCTL_DISK_UPDATE_PROPERTIES = 0x00070140;
        public const uint IOCTL_VOLUME_GET_VOLUME_DISK_EXTENTS = 0x00560000;
        public const uint FSCTL_LOCK_VOLUME = 0x00090018;
        public const uint FSCTL_DISMOUNT_VOLUME = 0x00090020;

        private const int ERROR_NO_MORE_FILES = 18;
        private static readonly IntPtr InvalidHandleValue = new IntPtr(-1);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        public static extern SafeFileHandle CreateFileW(string lpFileName, uint dwDesiredAccess, uint dwShareMode,
            IntPtr lpSecurityAttributes, uint dwCreationDisposition, uint dwFlagsAndAttributes, IntPtr hTemplateFile);

        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool WriteFile(SafeFileHandle hFile, byte[] lpBuffer, uint nNumberOfBytesToWrite,
            out uint lpNumberOfBytesWritten, IntPtr lpOverlapped);

        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool SetFilePointerEx(SafeFileHandle hFile, long liDistanceToMove, out long lpNewFilePointer,
            uint dwMoveMethod);

        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool FlushFileBuffers(SafeFileHandle hFile);

        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool DeviceIoControl(SafeFileHandle hDevice, uint dwIoControlCode, IntPtr lpInBuffer,
            uint nInBufferSize, IntPtr lpOutBuffer, uint nOutBufferSize, out uint lpBytesReturned, IntPtr lpOverlapped);

        [DllImport("kernel32.dll", SetLastError = true, EntryPoint = "DeviceIoControl")]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool DeviceIoControlOut(SafeFileHandle hDevice, uint dwIoControlCode, IntPtr lpInBuffer,
            uint nInBufferSize, byte[] lpOutBuffer, uint nOutBufferSize, out uint lpBytesReturned, IntPtr lpOverlapped);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern IntPtr FindFirstVolumeW(StringBuilder lpszVolumeName, uint cchBufferLength);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool FindNextVolumeW(IntPtr hFindVolume, StringBuilder lpszVolumeName, uint cchBufferLength);

        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool FindVolumeClose(IntPtr hFindVolume);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool SetProcessDPIAware();

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        public static extern void SHChangeNotify(int wEventId, uint uFlags, string dwItem1, string dwItem2);

        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool AttachConsole(int dwProcessId);

        public static SafeFileHandle OpenPhysicalDisk(int diskNumber)
        {
            string path = @"\\.\PhysicalDrive" + diskNumber;
            SafeFileHandle h = CreateFileW(path, GENERIC_READ | GENERIC_WRITE,
                FILE_SHARE_READ | FILE_SHARE_WRITE, IntPtr.Zero, OPEN_EXISTING, 0, IntPtr.Zero);
            if (h.IsInvalid)
            {
                int err = Marshal.GetLastWin32Error();
                h.Dispose();
                throw new IOException("Cannot open " + path + ": " + new Win32Exception(err).Message +
                    " (error " + err + ")");
            }
            return h;
        }

        public static long GetDiskLength(SafeFileHandle disk)
        {
            byte[] outBuf = new byte[8];
            uint returned;
            if (!DeviceIoControlOut(disk, IOCTL_DISK_GET_LENGTH_INFO, IntPtr.Zero, 0, outBuf, 8, out returned, IntPtr.Zero))
            {
                int err = Marshal.GetLastWin32Error();
                throw new IOException("Cannot query disk size: " + new Win32Exception(err).Message + " (error " + err + ")");
            }
            return BitConverter.ToInt64(outBuf, 0);
        }

        public static bool UpdateDiskProperties(SafeFileHandle disk)
        {
            uint returned;
            return DeviceIoControl(disk, IOCTL_DISK_UPDATE_PROPERTIES, IntPtr.Zero, 0, IntPtr.Zero, 0, out returned, IntPtr.Zero);
        }

        public static List<uint> GetVolumeDisks(SafeFileHandle volume)
        {
            List<uint> result = new List<uint>();
            byte[] buf = new byte[8 + 512 * 24];
            uint returned;
            if (!DeviceIoControlOut(volume, IOCTL_VOLUME_GET_VOLUME_DISK_EXTENTS, IntPtr.Zero, 0, buf,
                (uint)buf.Length, out returned, IntPtr.Zero))
            {
                int err = Marshal.GetLastWin32Error();
                if (err == 234 && returned > buf.Length)
                {
                    buf = new byte[returned + 64];
                    if (!DeviceIoControlOut(volume, IOCTL_VOLUME_GET_VOLUME_DISK_EXTENTS, IntPtr.Zero, 0, buf,
                        (uint)buf.Length, out returned, IntPtr.Zero))
                        return result;
                }
                else
                {
                    return result;
                }
            }
            if (buf.Length < 8) return result;
            int count = BitConverter.ToInt32(buf, 0);
            for (int i = 0; i < count; i++)
            {
                // DISK_EXTENT: DiskNumber (4) + padding (4) + StartingOffset (8) + ExtentLength (8)
                int off = 8 + i * 24;
                if (off + 24 > buf.Length) break;
                result.Add(BitConverter.ToUInt32(buf, off));
            }
            return result;
        }

        public static void NotifyDriveAdded(string letter)
        {
            try
            {
                SHChangeNotify(0x00000100 /* SHCNE_DRIVEADD */, 0x0005 /* SHCNF_PATHW */, letter + ":\\", null);
            }
            catch { }
        }

        public static List<SafeFileHandle> LockVolumes(int diskNumber, Action<string> log)
        {
            List<SafeFileHandle> held = new List<SafeFileHandle>();
            IntPtr find = IntPtr.Zero;
            bool ok = false;
            try
            {
                StringBuilder sb = new StringBuilder(260);
                find = FindFirstVolumeW(sb, (uint)sb.Capacity);
                if (find == InvalidHandleValue)
                {
                    find = IntPtr.Zero;
                    return held;
                }
                ok = true;
                do
                {
                    string vol = sb.ToString();
                    // CreateFileW requires the volume GUID path without the trailing backslash.
                    string openPath = (vol.Length > 3 && vol.EndsWith("\\", StringComparison.Ordinal))
                        ? vol.Substring(0, vol.Length - 1) : vol;
                    SafeFileHandle vh = CreateFileW(openPath, GENERIC_READ | GENERIC_WRITE,
                        FILE_SHARE_READ | FILE_SHARE_WRITE | FILE_SHARE_DELETE, IntPtr.Zero, OPEN_EXISTING, 0, IntPtr.Zero);
                    if (vh.IsInvalid)
                    {
                        vh.Dispose();
                        continue;
                    }
                    bool onDisk = false;
                    try
                    {
                        onDisk = GetVolumeDisks(vh).Contains((uint)diskNumber);
                    }
                    catch { }
                    if (!onDisk)
                    {
                        vh.Dispose();
                        continue;
                    }

                    bool locked = false;
                    int lockErr = 0;
                    for (int i = 0; i < 25; i++)
                    {
                        uint dummy;
                        if (DeviceIoControl(vh, FSCTL_LOCK_VOLUME, IntPtr.Zero, 0, IntPtr.Zero, 0, out dummy, IntPtr.Zero))
                        {
                            locked = true;
                            break;
                        }
                        lockErr = Marshal.GetLastWin32Error();
                        Thread.Sleep(160);
                    }
                    if (!locked)
                    {
                        if (lockErr == 1 || lockErr == 50)
                        {
                            // No filesystem or volume driver does not support locking: nothing mounted to flush.
                            log("Skipping volume " + vol.TrimEnd('\\') + " (lock not supported)");
                            vh.Dispose();
                            continue;
                        }
                        vh.Dispose();
                        throw new IOException("Could not lock volume " + vol.TrimEnd('\\') +
                            ". Close any program using the drive and try again. " + new Win32Exception(lockErr).Message);
                    }
                    uint dummy2;
                    if (!DeviceIoControl(vh, FSCTL_DISMOUNT_VOLUME, IntPtr.Zero, 0, IntPtr.Zero, 0, out dummy2, IntPtr.Zero))
                        log("Warning: could not dismount " + vol.TrimEnd('\\') + " (volume is locked)");
                    held.Add(vh);
                    log("Locked volume " + vol.TrimEnd('\\'));
                } while (FindNextVolumeW(find, sb, (uint)sb.Capacity));

                int lastErr = Marshal.GetLastWin32Error();
                if (lastErr != ERROR_NO_MORE_FILES && lastErr != 0)
                    log("Warning: volume enumeration ended with error " + lastErr);
            }
            finally
            {
                if (find != IntPtr.Zero && ok) FindVolumeClose(find);
            }
            return held;
        }
    }

    internal sealed class DiskBlockTarget : IBlockTarget, IDisposable
    {
        private readonly SafeFileHandle handle;
        private readonly byte[] stage = new byte[4 * 1024 * 1024];
        private long position = -1;
        public long BytesWritten { get; private set; }

        public DiskBlockTarget(SafeFileHandle handle)
        {
            this.handle = handle;
        }

        public void Write(long offset, byte[] buffer, int index, int count)
        {
            if (count <= 0) return;
            if (offset != position)
            {
                long newPos;
                if (!Native.SetFilePointerEx(handle, offset, out newPos, 0))
                {
                    int err = Marshal.GetLastWin32Error();
                    throw new IOException("Seek failed at offset " + offset + ": " + new Win32Exception(err).Message);
                }
                position = offset;
            }
            int done = 0;
            while (done < count)
            {
                int chunk = Math.Min(count - done, stage.Length);
                Buffer.BlockCopy(buffer, index + done, stage, 0, chunk);
                uint written;
                if (!Native.WriteFile(handle, stage, (uint)chunk, out written, IntPtr.Zero) || written != (uint)chunk)
                {
                    int err = Marshal.GetLastWin32Error();
                    throw new IOException("Write failed at offset " + (offset + done) + ": " +
                        new Win32Exception(err).Message + " (error " + err + ")");
                }
                done += chunk;
                position += chunk;
                BytesWritten += chunk;
            }
        }

        public void Flush()
        {
            if (!Native.FlushFileBuffers(handle))
            {
                int err = Marshal.GetLastWin32Error();
                throw new IOException("Flush failed: " + new Win32Exception(err).Message + " (error " + err + ")");
            }
        }

        public bool UpdateProperties()
        {
            return Native.UpdateDiskProperties(handle);
        }

        public void Dispose()
        {
            // The handle is owned by the caller.
        }
    }

    internal sealed class FileBlockTarget : IBlockTarget, IDisposable
    {
        private readonly FileStream fs;
        public FileBlockTarget(string path, long length)
        {
            fs = new FileStream(path, FileMode.Create, FileAccess.ReadWrite, FileShare.Read);
            fs.SetLength(length);
        }
        public void Write(long offset, byte[] buffer, int index, int count)
        {
            fs.Seek(offset, SeekOrigin.Begin);
            fs.Write(buffer, index, count);
        }
        public void Flush()
        {
            fs.Flush(true);
        }
        public void Dispose()
        {
            fs.Dispose();
        }
    }
}
