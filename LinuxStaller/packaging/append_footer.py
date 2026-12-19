#!/usr/bin/env python3
"""Append the MSXCore ISO/EFI slice and the MSXCORE-IMG-V1 footer to an apphost.

Same binary format as the Windows WinStaller (WinStaller/build.ps1):
  [apphost bytes][ISO/EFI slice bytes][64-byte footer]
  footer: magic(16) + imageOffset(u64 LE) + imageSize(u64 LE) + sha256(slice)(32)
"""
import hashlib
import os
import struct
import sys

FOOTER_SIZE = 64
MAGIC = b"MSXCORE-IMG-V1\x00\x00"


def fail(msg):
    sys.stderr.write("append_footer: ERROR: " + msg + "\n")
    sys.exit(1)


def main():
    if len(sys.argv) != 3:
        sys.stderr.write("Usage: append_footer.py <apphost> <image.img>\n")
        return 2
    apphost = sys.argv[1]
    image = sys.argv[2]
    if not os.path.isfile(apphost):
        fail("apphost not found: " + apphost)
    if not os.path.isfile(image):
        fail("image not found: " + image)

    image_len = os.path.getsize(image)
    if image_len < 1024:
        fail("image is too small")
    with open(image, "rb") as f:
        mbr = f.read(512)
    if mbr[510] != 0x55 or mbr[511] != 0xAA:
        fail("image MBR signature (55 AA) not found")
    off = 446 + 2 * 16
    part_type = mbr[off + 4]
    start_lba = struct.unpack_from("<I", mbr, off + 8)[0]
    sectors = struct.unpack_from("<I", mbr, off + 12)[0]
    if part_type != 0x0C:
        fail("image partition 3 is not FAT32 LBA (0x0C): 0x%02X" % part_type)
    if start_lba < 1 or sectors == 0:
        fail("invalid partition 3 geometry in image MBR")
    slice_len = start_lba * 512
    if slice_len >= image_len:
        fail("ISO/EFI slice does not fit before the end of the image")
    end_bytes = (start_lba + sectors) * 512
    if end_bytes != image_len:
        print("Note: image length %d differs from partition 3 end %d" % (image_len, end_bytes))

    digest = hashlib.sha256()
    remaining = slice_len
    with open(image, "rb") as f:
        while remaining > 0:
            chunk = f.read(min(4 * 1024 * 1024, remaining))
            if not chunk:
                fail("unexpected end of image while hashing")
            digest.update(chunk)
            remaining -= len(chunk)
    hash_bytes = digest.digest()

    core_len = os.path.getsize(apphost)
    with open(image, "rb") as src, open(apphost, "ab") as dst:
        remaining = slice_len
        while remaining > 0:
            chunk = src.read(min(4 * 1024 * 1024, remaining))
            if not chunk:
                fail("unexpected end of image while copying")
            dst.write(chunk)
            remaining -= len(chunk)
        footer = bytearray(FOOTER_SIZE)
        footer[0:16] = MAGIC
        struct.pack_into("<Q", footer, 16, core_len)
        struct.pack_into("<Q", footer, 24, slice_len)
        footer[32:64] = hash_bytes
        dst.write(footer)
        dst.flush()

    print("Image: ISO/EFI slice %d bytes (%.1f MiB) + base MSXMEDIA %d MiB (rebuilt at install time)"
          % (slice_len, slice_len / 1048576.0, sectors * 512 // 1048576))
    print("Slice SHA-256: " + digest.hexdigest())
    print("Appended to %s: core %d + slice %d + footer 64 = %d bytes"
          % (apphost, core_len, slice_len, os.path.getsize(apphost)))
    return 0


if __name__ == "__main__":
    sys.exit(main())
