// BryceSetup: installs Bryce 3D (1997) or Bryce 4 (1999) from YOUR OWN disc image on Windows 10/11.
// It contains no MetaCreations code or data: everything comes from the ISO you pick, and Bryce 4
// is registered with the serial check that ships on that same disc.
// Build: csc /platform:x86 /target:winexe /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:Microsoft.CSharp.dll BryceSetup.cs
//   (x86 because Bryce 4's serial checker, MCSetup.dll on the disc, is 32-bit)
// Usage: BryceSetup.exe                         pick an ISO and install
//        BryceSetup.exe --unpack <disc folder> <out folder>   unpack only (testing)
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Windows.Forms;

static class Bin
{
    public static int U16(byte[] b, int o) { return b[o] | b[o + 1] << 8; }
    public static int U32(byte[] b, int o) { return b[o] | b[o + 1] << 8 | b[o + 2] << 16 | b[o + 3] << 24; }
    public static string CStr(byte[] b, int o)
    {
        int e = o; while (b[e] != 0) e++;
        return Encoding.GetEncoding(1252).GetString(b, o, e - o);
    }

    // Archive names come from the disc: refuse anything that could land outside the install folder.
    public static string SafeJoin(string root, string dir, string name)
    {
        string rel = Path.Combine(dir.Replace('/', '\\'), name).TrimStart('\\');
        if (rel.Contains("..") || rel.Contains(":") || Path.IsPathRooted(rel)) throw new InvalidDataException("unsafe path in archive: " + rel);
        return Path.Combine(root, rel);
    }
}

// InstallShield 5 cabinet (data1.hdr + data1.cab), as on the Bryce 4 disc.
// Layout from twogood/unshield (MIT): lib/libunshield.c, lib/file.c.
static class IS5
{
    public static int Unpack(string disc, string stem, string outDir)
    {
        byte[] hdr = File.ReadAllBytes(Path.Combine(disc, stem + ".hdr"));
        byte[] cab = File.ReadAllBytes(Path.Combine(disc, stem + ".cab"));
        if (Bin.U32(hdr, 0) != 0x28635349) throw new InvalidDataException(stem + ".hdr is not an InstallShield 5 header");
        int desc = Bin.U32(hdr, 12), p = desc + 0xc;
        int ftOff = Bin.U32(hdr, p), dirCount = Bin.U32(hdr, p + 16), fileCount = Bin.U32(hdr, p + 28);
        int baseOff = desc + ftOff;
        var dirs = new string[dirCount];
        for (int i = 0; i < dirCount; i++) dirs[i] = Bin.CStr(hdr, baseOff + Bin.U32(hdr, baseOff + 4 * i));
        int written = 0;
        using (var md5 = MD5.Create())
            for (int i = 0; i < fileCount; i++)
            {
                int q = baseOff + Bin.U32(hdr, baseOff + 4 * (dirCount + i));
                int nameOff = Bin.U32(hdr, q), dirIdx = Bin.U16(hdr, q + 4), flags = Bin.U16(hdr, q + 8);
                int expanded = Bin.U32(hdr, q + 10), compressed = Bin.U32(hdr, q + 14), dataOff = Bin.U32(hdr, q + 0x26);
                if ((flags & 8) != 0 || dataOff == 0) continue; // invalid entry
                if ((flags & 3) != 0) throw new InvalidDataException("split or obfuscated files are not supported");
                byte[] data;
                if ((flags & 4) != 0)
                {
                    var outBuf = new MemoryStream(expanded);
                    int pos = dataOff, end = dataOff + compressed;
                    while (pos < end) // chunks: u16 length + raw deflate data
                    {
                        int n = Bin.U16(cab, pos); pos += 2;
                        using (var z = new DeflateStream(new MemoryStream(cab, pos, n), CompressionMode.Decompress))
                            z.CopyTo(outBuf);
                        pos += n;
                    }
                    data = outBuf.ToArray();
                }
                else { data = new byte[expanded]; Buffer.BlockCopy(cab, dataOff, data, 0, expanded); }
                byte[] want = new byte[16]; Buffer.BlockCopy(hdr, q + 0x2a, want, 0, 16);
                if (data.Length != expanded || !Same(md5.ComputeHash(data), want))
                    throw new InvalidDataException("checksum failed for " + Bin.CStr(hdr, baseOff + nameOff) + ": the disc image may be damaged");
                string path = Bin.SafeJoin(outDir, dirs[dirIdx], Bin.CStr(hdr, baseOff + nameOff));
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                File.WriteAllBytes(path, data);
                written++;
            }
        return written;
    }

    static bool Same(byte[] a, byte[] b) { for (int i = 0; i < 16; i++) if (a[i] != b[i]) return false; return true; }
}

// InstallShield 3 archive (data.1), as on the Bryce 3D disc. Single-part archives only.
// Header/directory layout: magic 0x8C655D13, 0x3A-byte header at offset 5, then dir and file tables.
static class IS3
{
    public static int Unpack(string archive, string outDir, string stripTopDir)
    {
        byte[] a = File.ReadAllBytes(archive);
        if ((uint)Bin.U32(a, 0) != 0x8C655D13 || a[4] != 0x3A) throw new InvalidDataException("not an InstallShield 3 archive");
        int flags = Bin.U16(a, 10), numFiles = Bin.U16(a, 12);
        int dirsOff = Bin.U32(a, 41), numDirs = Bin.U16(a, 49), filesOff = Bin.U32(a, 51);
        if ((flags & 3) != 0) throw new InvalidDataException("multi-part archives are not supported");
        var dirs = new string[numDirs];
        for (int i = 0, p = dirsOff; i < numDirs; i++)
        {
            int entrySize = Bin.U16(a, p + 2), nameLen = Bin.U16(a, p + 4);
            dirs[i] = Encoding.GetEncoding(1252).GetString(a, p + 6, nameLen);
            p += entrySize;
        }
        int written = 0;
        for (int i = 0, p = filesOff; i < numFiles; i++)
        {
            int dirId = Bin.U16(a, p + 1), size = Bin.U32(a, p + 3), packed = Bin.U32(a, p + 7), dataOff = Bin.U32(a, p + 11);
            int entrySize = Bin.U16(a, p + 23), fflags = Bin.U16(a, p + 25), nameLen = a[p + 29];
            string name = Encoding.GetEncoding(1252).GetString(a, p + 30, nameLen);
            p += entrySize;
            if ((fflags & 0x20) != 0) continue; // deleted entry
            byte[] data;
            if ((fflags & 0x10) != 0) { data = new byte[size]; Buffer.BlockCopy(a, dataOff, data, 0, size); } // stored
            else data = Explode.Run(a, dataOff, packed, size);
            string dir = dirs[dirId].Replace('/', '\\');
            if (stripTopDir != null && (dir == stripTopDir || dir.StartsWith(stripTopDir + "\\", StringComparison.OrdinalIgnoreCase)))
                dir = dir.Substring(stripTopDir.Length).TrimStart('\\');
            string path = Bin.SafeJoin(outDir, dir, name);
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllBytes(path, data);
            written++;
        }
        return written;
    }
}

// PKWARE Data Compression Library "explode" (also called TTCOMP).
// Port of explode_ttcomp from ostrich/setup30 (MIT License, Copyright (c) 2026 contributors).
static class Explode
{
    static readonly int[] ChCode = { 1168, 4064, 2016, 3040, 992, 3552, 1504, 2528, 480, 184, 98, 3808, 1760, 34, 2784, 736, 3296, 1248, 2272, 224, 3936, 1888, 2912, 864, 3424, 1376, 4672, 2400, 352, 3680, 1632, 2656, 15, 592, 56, 608, 80, 3168, 912, 216, 66, 2, 88, 432, 124, 41, 60, 152, 92, 9, 28, 108, 44, 76, 24, 12, 116, 232, 104, 1120, 144, 52, 176, 1808, 2144, 49, 84, 17, 33, 23, 20, 168, 40, 1, 784, 304, 62, 100, 30, 46, 36, 1296, 14, 54, 22, 68, 48, 200, 464, 208, 272, 72, 1552, 336, 96, 136, 4000, 7, 38, 6, 58, 27, 26, 42, 10, 11, 528, 4, 19, 50, 3, 29, 18, 400, 13, 21, 5, 25, 8, 120, 240, 112, 656, 1040, 16, 1952, 2976, 928, 576, 7232, 3136, 5184, 1088, 6208, 2112, 4160, 64, 8064, 3968, 6016, 1920, 7040, 2944, 4992, 896, 7552, 3456, 5504, 1408, 6528, 2432, 4480, 384, 7808, 3712, 5760, 1664, 6784, 2688, 4736, 640, 7296, 3200, 5248, 1152, 6272, 2176, 4224, 128, 7936, 3840, 5888, 1792, 6912, 2816, 4864, 3488, 1440, 2464, 416, 3744, 1696, 2720, 672, 3232, 1184, 2208, 160, 3872, 1824, 2848, 800, 3360, 1312, 2336, 288, 3616, 1568, 2592, 544, 3104, 1056, 2080, 32, 4032, 1984, 3008, 960, 3520, 1472, 2496, 448, 3776, 1728, 2752, 704, 3264, 1216, 2240, 192, 3904, 1856, 2880, 832, 768, 3392, 7424, 3328, 5376, 1344, 1280, 6400, 2304, 2368, 4352, 256, 7680, 3584, 320, 5632, 1536, 6656, 3648, 1600, 2624, 2560, 4608, 512, 7168, 3072, 5120, 1024, 6144, 2048, 4096, 0 };
    static readonly int[] ChBits = { 11, 12, 12, 12, 12, 12, 12, 12, 12, 8, 7, 12, 12, 7, 12, 12, 12, 12, 12, 12, 12, 12, 12, 12, 12, 12, 13, 12, 12, 12, 12, 12, 4, 10, 8, 12, 10, 12, 10, 8, 7, 7, 8, 9, 7, 6, 7, 8, 7, 6, 7, 7, 7, 7, 8, 7, 7, 8, 8, 12, 11, 7, 9, 11, 12, 6, 7, 6, 6, 5, 7, 8, 8, 6, 11, 9, 6, 7, 6, 6, 7, 11, 6, 6, 6, 7, 9, 8, 9, 9, 11, 8, 11, 9, 12, 8, 12, 5, 6, 6, 6, 5, 6, 6, 6, 5, 11, 7, 5, 6, 5, 5, 6, 10, 5, 5, 5, 5, 8, 7, 8, 8, 10, 11, 11, 12, 12, 12, 13, 13, 13, 13, 13, 13, 13, 13, 13, 13, 13, 13, 13, 13, 13, 13, 13, 13, 13, 13, 13, 13, 13, 13, 13, 13, 13, 13, 13, 13, 13, 13, 13, 13, 13, 13, 13, 13, 13, 13, 13, 13, 13, 13, 13, 13, 13, 13, 12, 12, 12, 12, 12, 12, 12, 12, 12, 12, 12, 12, 12, 12, 12, 12, 12, 12, 12, 12, 12, 12, 12, 12, 12, 12, 12, 12, 12, 12, 12, 12, 12, 12, 12, 12, 12, 12, 12, 12, 12, 12, 12, 12, 12, 12, 12, 12, 13, 12, 13, 13, 13, 12, 13, 13, 13, 12, 13, 13, 13, 13, 12, 13, 13, 13, 12, 12, 12, 13, 13, 13, 13, 13, 13, 13, 13, 13, 13, 13 };
    static readonly int[] LenCode = { 5, 3, 1, 6, 10, 2, 12, 20, 4, 24, 8, 48, 16, 32, 64, 0 };
    static readonly int[] LenBits = { 3, 2, 3, 3, 4, 4, 4, 5, 5, 5, 5, 6, 6, 6, 7, 7 };
    static readonly int[] LenBase = { 2, 3, 4, 5, 6, 7, 8, 9, 10, 12, 16, 24, 40, 72, 136, 264 };
    static readonly int[] ExLenBits = { 0, 0, 0, 0, 0, 0, 0, 0, 1, 2, 3, 4, 5, 6, 7, 8 };
    static readonly int[] OffsCode = { 3, 13, 5, 25, 9, 17, 1, 62, 30, 46, 14, 54, 22, 38, 6, 58, 26, 42, 10, 50, 18, 34, 66, 2, 124, 60, 92, 28, 108, 44, 76, 12, 116, 52, 84, 20, 100, 36, 68, 4, 120, 56, 88, 24, 104, 40, 72, 8, 240, 112, 176, 48, 208, 80, 144, 16, 224, 96, 160, 32, 192, 64, 128, 0 };
    static readonly int[] OffsBits = { 2, 4, 4, 5, 5, 5, 5, 6, 6, 6, 6, 6, 6, 6, 6, 6, 6, 6, 6, 6, 6, 6, 7, 7, 7, 7, 7, 7, 7, 7, 7, 7, 7, 7, 7, 7, 7, 7, 7, 7, 7, 7, 7, 7, 7, 7, 7, 7, 8, 8, 8, 8, 8, 8, 8, 8, 8, 8, 8, 8, 8, 8, 8, 8 };

    // Decode tables indexed by the low 8/13 bits of the bit buffer (codes are prefix-free, LSB first).
    static readonly int[] LenTab = Table(LenCode, LenBits, 8), OffsTab = Table(OffsCode, OffsBits, 8), ChTab = Table(ChCode, ChBits, 13);
    static int[] Table(int[] code, int[] bits, int width)
    {
        var t = new int[1 << width];
        for (int i = 0; i < code.Length; i++)
            for (int v = code[i]; v < t.Length; v += 1 << bits[i]) t[v] = i;
        return t;
    }

    public static byte[] Run(byte[] d, int start, int length, int size)
    {
        int end = start + length;
        int type = d[start], dictBits = d[start + 1];
        if (type > 1 || dictBits < 4 || dictBits > 6) throw new InvalidDataException("not PKWARE-compressed data");
        int dictSize = 64 << dictBits; // 4 -> 1024, 5 -> 2048, 6 -> 4096
        var dict = new byte[dictSize];
        int dictPtr = 0, dictFill = 0;
        var outp = new byte[size]; int n = 0;
        int rd = start + 2;
        long buf = 0; int bitNum = 0;
        while (n < size)
        {
            while (bitNum < 16) { if (rd >= end) throw new InvalidDataException("compressed data ended early"); buf |= (long)d[rd++] << bitNum; bitNum += 8; }
            if ((buf & 1) != 0)
            {
                buf >>= 1; bitNum--;
                int i = LenTab[buf & 0xFF];
                buf >>= LenBits[i]; bitNum -= LenBits[i];
                int len = LenBase[i] + (int)(buf & ((1 << ExLenBits[i]) - 1));
                buf >>= ExLenBits[i]; bitNum -= ExLenBits[i];
                if (len == 519) break; // end marker
                while (bitNum < 14) { if (rd >= end) throw new InvalidDataException("compressed data ended early"); buf |= (long)d[rd++] << bitNum; bitNum += 8; }
                int j = OffsTab[buf & 0xFF];
                buf >>= OffsBits[j]; bitNum -= OffsBits[j];
                int back;
                if (len == 2) { back = (j << 2) + (int)(buf & 3); buf >>= 2; bitNum -= 2; }
                else { back = (j << dictBits) + (int)(buf & ((1 << dictBits) - 1)); buf >>= dictBits; bitNum -= dictBits; }
                if (dictFill == 0) throw new InvalidDataException("bad compressed data");
                int from = dictPtr - 1 - back;
                for (int k = 0; k < len && n < size; k++)
                {
                    while (from < 0) from += dictFill;
                    while (from >= dictFill) from -= dictFill;
                    byte v = dict[from++];
                    dict[dictPtr] = v; dictPtr = (dictPtr + 1) % dictSize;
                    if (dictFill < dictSize) dictFill++;
                    outp[n++] = v;
                }
            }
            else
            {
                byte v;
                if (type == 0) { v = (byte)((buf >> 1) & 0xFF); buf >>= 9; bitNum -= 9; }
                else { buf >>= 1; bitNum--; int c = ChTab[buf & 0x1FFF]; v = (byte)c; buf >>= ChBits[c]; bitNum -= ChBits[c]; }
                dict[dictPtr] = v; dictPtr = (dictPtr + 1) % dictSize;
                if (dictFill < dictSize) dictFill++;
                outp[n++] = v;
            }
        }
        if (n != size) throw new InvalidDataException("size mismatch after decompression");
        return outp;
    }
}

// Bryce 4's registration: the disc's own MCSetup.dll checks the serial and writes Bryce4.dta,
// exactly as the 1999 installer did. MCSerialCheck(product "BF", name, serial) returns -1 if valid.
static class Serial4
{
    [UnmanagedFunctionPointer(CallingConvention.StdCall, CharSet = CharSet.Ansi)] delegate int Check(string product, string name, string serial);
    [UnmanagedFunctionPointer(CallingConvention.StdCall, CharSet = CharSet.Ansi)] delegate int Write(string path);
    [DllImport("kernel32", CharSet = CharSet.Unicode, SetLastError = true)] static extern IntPtr LoadLibrary(string path);
    [DllImport("kernel32", CharSet = CharSet.Ansi)] static extern IntPtr GetProcAddress(IntPtr mod, string name);

    public static bool Register(string mcsetupDll, string name, string serial, string dtaPath)
    {
        IntPtr mod = LoadLibrary(mcsetupDll);
        if (mod == IntPtr.Zero) throw new IOException("could not load the disc's serial checker (MCSetup.dll)");
        var check = (Check)Marshal.GetDelegateForFunctionPointer(GetProcAddress(mod, "MCSerialCheck"), typeof(Check));
        var write = (Write)Marshal.GetDelegateForFunctionPointer(GetProcAddress(mod, "MCSerialWrite"), typeof(Write));
        if (check("BF", name, serial) != -1) return false; // the DLL has already shown why
        write(dtaPath);
        return new FileInfo(dtaPath).Length > 0;
    }
}

static class Setup
{
    static readonly string Programs = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs");

    [STAThread]
    static int Main(string[] args)
    {
        if (args.Length == 3 && args[0] == "--unpack") { Console.WriteLine(Unpack(args[1], args[2])); return 0; }
        Application.EnableVisualStyles();
        if (args.Length == 2 && args[0] == "--preview") return Preview(args[1]);
        // check before the long unpack, not after it
        if (!File.Exists(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "BryceScale.exe")))
        {
            BryceWindow.Ask("BryceScale is missing", "Keep BryceSetup.exe and BryceScale.exe together in the same folder (unzip the whole download), then run Setup again.", "OK");
            return 2;
        }
        string iso = null;
        try
        {
            if (BryceWindow.Ask("Bryce Setup", "Installs Bryce 3D or Bryce 4 from an image of your own disc, full screen with BryceScale.\n\nPick your disc image (.iso) next. Run Setup again with the other disc to install the other version.", "Choose disc image", "Cancel") != 0)
                return 1;
            using (var dlg = new OpenFileDialog { Title = "Pick your Bryce 3D or Bryce 4 disc image", Filter = "Disc images (*.iso)|*.iso" })
                if (dlg.ShowDialog() != DialogResult.OK) return 1;
                else iso = dlg.FileName;
            string drive = Mount(iso);
            int result;
            try { result = Install(drive, iso); }
            finally { Dismount(iso); }
            // start Bryce only after Setup has let go of the disc, so BryceScale mounts it and keeps it while Bryce runs
            if (startAfter != null) Process.Start(startAfter);
            return result;
        }
        catch (Exception e) // tell the user plainly; nothing outside the install folder is touched
        {
            BryceWindow.Ask("Setup stopped", e.Message, "OK");
            return 2;
        }
    }

    static string Kind(string disc)
    {
        if (File.Exists(Path.Combine(disc, "data1.hdr")) && File.Exists(Path.Combine(disc, "data1.cab"))) return "Bryce 4";
        if (File.Exists(Path.Combine(disc, "data.1")) && File.ReadAllText(Path.Combine(disc, "setup.ini")).Contains("Bryce3D")) return "Bryce 3D";
        return null;
    }

    static string Unpack(string disc, string target)
    {
        string kind = Kind(disc);
        if (kind == "Bryce 4") return kind + ": " + IS5.Unpack(disc, "data1", target) + " files";
        if (kind == "Bryce 3D") return kind + ": " + IS3.Unpack(Path.Combine(disc, "data.1"), target, "prog") + " files";
        throw new InvalidDataException("this is not a Bryce 3D or Bryce 4 disc");
    }

    static ProcessStartInfo startAfter;

    static int Install(string disc, string iso)
    {
        string kind = Kind(disc);
        if (kind == null) throw new InvalidDataException("this is not a Bryce 3D or Bryce 4 disc");
        string target = Path.Combine(Programs, kind);
        if (Directory.Exists(target) && BryceWindow.Ask(kind + " is already installed", "Install it again over the old copy? Your own scenes and renders are not in that folder and stay as they are.", "Install again", "Cancel") != 0)
            return 1;
        BryceWindow.Busy("Installing " + kind, "Unpacking " + kind + " from your disc image. This takes under a minute.", () => Unpack(disc, target));
        string exe = Path.Combine(target, kind == "Bryce 4" ? "Bryce4.exe" : "Bryce 3D.exe");
        if (!File.Exists(exe)) throw new FileNotFoundException("unpacking finished but " + Path.GetFileName(exe) + " is missing");
        // Bryce asks for its CD (Bryce 4's final check, the content libraries): BryceScale mounts this image while Bryce runs
        File.WriteAllText(Path.Combine(target, "disc.txt"), iso);

        if (kind == "Bryce 4" && !RegisterBryce4(disc, target))
            BryceWindow.Ask("Not registered", "Bryce 4 is installed but not registered, so it will close on start. Run Setup again when you have your serial number.", "OK");

        // BryceScale sits next to this setup program; shortcuts start Bryce through it
        string scaleDir = Path.Combine(Programs, "BryceScale");
        Directory.CreateDirectory(scaleDir);
        string scale = Path.Combine(scaleDir, "BryceScale.exe");
        File.Copy(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "BryceScale.exe"), scale, true);
        foreach (var folder in new[] { Environment.SpecialFolder.Programs, Environment.SpecialFolder.DesktopDirectory })
            Shortcut(Path.Combine(Environment.GetFolderPath(folder), kind + ".lnk"), scale, "\"" + exe + "\"", exe);

        if (BryceWindow.Ask(kind + " is installed", "Shortcuts are on your desktop and in the Start menu. Keep your .iso where it is: Bryce reads its disc from it while it runs.", "Start " + kind, "Close") == 0)
            startAfter = new ProcessStartInfo(scale, "\"" + exe + "\"") { WorkingDirectory = scaleDir };
        return 0;
    }

    static bool RegisterBryce4(string disc, string target)
    {
        string tmp = Path.Combine(Path.GetTempPath(), "BryceSetup-" + Guid.NewGuid().ToString("N"));
        try
        {
            IS5.Unpack(disc, "_user1", tmp); // the setup helper files on the disc, including MCSetup.dll
            for (bool again = false; ; again = true)
            {
                string name, serial;
                if (!AskSerial(again, out name, out serial)) return false;
                if (Serial4.Register(Path.Combine(tmp, "MCSetup.dll"), name, serial, Path.Combine(target, "Bryce4.dta"))) return true;
            }
        }
        finally { try { Directory.Delete(tmp, true); } catch (IOException) { } catch (UnauthorizedAccessException) { } } // DLL may still be loaded
    }

    static bool AskSerial(bool again, out string name, out string serial)
    {
        string text = again ? "That serial number was not accepted. Check it against your box or CD sleeve and try again."
                            : "Bryce 4 needs your name and the serial number from your box or CD sleeve. It is checked on this PC only.";
        using (var f = new BryceWindow("Register Bryce 4", text, "Register", "Skip"))
        {
            var t1 = f.AddField("Your name", Environment.UserName, 31);
            var t2 = f.AddField("Serial number", "", 31);
            f.Shown += (s, e) => t2.Focus();
            f.ShowDialog();
            name = t1.Text.Trim(); serial = t2.Text.Trim();
            return f.Choice == 0 && name.Length > 0 && serial.Length > 0;
        }
    }

    // --preview <folder>: each Setup window drawn to a PNG (for checking the look without installing)
    static int Preview(string folder)
    {
        var windows = new[] {
            new BryceWindow("Bryce Setup", "Installs Bryce 3D or Bryce 4 from an image of your own disc, full screen with BryceScale.\n\nPick your disc image (.iso) next. Run Setup again with the other disc to install the other version.", "Choose disc image", "Cancel"),
            new BryceWindow("Installing Bryce 4", "Unpacking Bryce 4 from your disc image. This takes under a minute.") { Working = true },
            new BryceWindow("Register Bryce 4", "Bryce 4 needs your name and the serial number from your box or CD sleeve. It is checked on this PC only.", "Register", "Skip"),
            new BryceWindow("Bryce 4 is installed", "Shortcuts are on your desktop and in the Start menu. Keep your .iso where it is: Bryce reads its disc from it while it runs.", "Start Bryce 4", "Close") };
        windows[2].AddField("Your name", "Sam", 31); windows[2].AddField("Serial number", "", 31);
        for (int i = 0; i < windows.Length; i++)
        {
            var w = windows[i];
            w.StartPosition = FormStartPosition.Manual; w.Location = new Point(-3000, -3000); w.ShowInTaskbar = false;
            w.Show(); Application.DoEvents();
            using (var bmp = new Bitmap(w.Width, w.Height)) { w.DrawToBitmap(bmp, new Rectangle(Point.Empty, w.Size)); bmp.Save(Path.Combine(folder, "setup" + i + ".png")); }
            w.Close();
        }
        return 0;
    }

    static void Shortcut(string lnk, string target, string arguments, string icon)
    {
        dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
        dynamic s = shell.CreateShortcut(lnk);
        s.TargetPath = target; s.Arguments = arguments; s.IconLocation = icon + ",0";
        s.WorkingDirectory = Path.GetDirectoryName(target);
        s.Save();
    }

    // Windows 8+ can mount an ISO itself. The path is passed as a PowerShell single-quoted string.
    static string Mount(string iso)
    {
        string letter = PowerShell("(Mount-DiskImage -ImagePath '" + iso.Replace("'", "''") + "' -PassThru | Get-Volume).DriveLetter").Trim();
        if (letter.Length != 1) throw new IOException("Windows could not open the disc image");
        return letter + ":\\";
    }

    static void Dismount(string iso) { PowerShell("Dismount-DiskImage -ImagePath '" + iso.Replace("'", "''") + "' | Out-Null"); }

    static string PowerShell(string command)
    {
        var psi = new ProcessStartInfo("powershell.exe", "-NoProfile -NonInteractive -Command -") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true, RedirectStandardOutput = true };
        using (var p = Process.Start(psi))
        {
            p.StandardInput.WriteLine(command); p.StandardInput.Close();
            string output = p.StandardOutput.ReadToEnd(); p.WaitForExit();
            return output;
        }
    }
}
