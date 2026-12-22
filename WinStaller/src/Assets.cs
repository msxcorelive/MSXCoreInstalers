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
            // Matches the MSXCore MSXMEDIA layout: ROM/CAS/DSK/UTILES, SYSBIOS
            // (machines, extensions, systemroms, README and RainBIOS example),
            // LOCALDISK and the top-level README.TXT/LEEME.TXT.
            FatNode rom = FatNode.Dir("ROM");
            FatNode cas = FatNode.Dir("CAS");
            FatNode dsk = FatNode.Dir("DSK");
            FatNode utiles = FatNode.Dir("UTILES");
            FatNode localdisk = FatNode.Dir("LOCALDISK");

            FatNode machines = FatNode.Dir("machines",
                FatNode.File("RainBIOS_MSX1.xml", Read("RainBIOS_MSX1.xml")));
            FatNode extensions = FatNode.Dir("extensions");
            FatNode systemroms = FatNode.Dir("systemroms",
                FatNode.File("rainbios_msx1.rom", Read("rainbios_msx1.rom")));
            FatNode sysbios = FatNode.Dir("SYSBIOS",
                machines,
                extensions,
                systemroms,
                FatNode.File("README.TXT", Read("SYSBIOS_README.txt")),
                FatNode.File("RainBIOS-LICENSES.txt", Read("RainBIOS-LICENSES.txt")));

            return FatNode.Dir("",
                rom, cas, dsk, utiles, sysbios, localdisk,
                FatNode.File("README.TXT", Read("MSXMEDIA_README.TXT")),
                FatNode.File("LEEME.TXT", Read("MSXMEDIA_LEEME.TXT")));
        }
    }
}
