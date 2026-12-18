using System;
using System.IO;
using System.Reflection;
using System.Text;

namespace MSXCore.WinStaller
{
    internal static class Assets
    {
        public static byte[] Read(string resourceName)
        {
            Assembly asm = Assembly.GetExecutingAssembly();
            using (Stream s = asm.GetManifestResourceStream(resourceName))
            {
                if (s == null)
                    throw new InvalidOperationException("Embedded resource not found: " + resourceName);
                using (MemoryStream ms = new MemoryStream())
                {
                    byte[] buf = new byte[8192];
                    int n;
                    while ((n = s.Read(buf, 0, buf.Length)) > 0) ms.Write(buf, 0, n);
                    return ms.ToArray();
                }
            }
        }

        public static FatNode BuildMsxMediaTree()
        {
            // Matches tools/make-usb-img.sh: folders + SYSBIOS example (RainBIOS MSX1)
            FatNode rom = FatNode.Dir("ROM");
            FatNode cas = FatNode.Dir("CAS");
            FatNode dsk = FatNode.Dir("DSK");
            FatNode utiles = FatNode.Dir("UTILES");

            FatNode machines = FatNode.Dir("machines",
                FatNode.File("RainBIOS_MSX1.xml", Read("RainBIOS_MSX1.xml")));
            FatNode systemroms = FatNode.Dir("systemroms",
                FatNode.File("rainbios_msx1.rom", Read("rainbios_msx1.rom")));
            FatNode sysbios = FatNode.Dir("SYSBIOS",
                machines,
                systemroms,
                FatNode.File("LEEME.txt", Read("SYSBIOS_LEEME.txt")),
                FatNode.File("README.txt", Read("SYSBIOS_README.txt")),
                FatNode.File("RainBIOS-LICENSES.txt", Read("RainBIOS-LICENSES.txt")));

            return FatNode.Dir("",
                rom, cas, dsk, utiles, sysbios,
                FatNode.File("LEEME.TXT", Read("LEEME.TXT")));
        }
    }
}
