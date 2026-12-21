using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using Microsoft.Win32;
using Microsoft.Win32.SafeHandles;

namespace BinhaiRun;

// A previous release offered a Save As dialog for individual DER leaf certificates.
// There is no ownership manifest. Only remove byte-for-byte copies of WDP's own
// loopback server certificates directly inside this application's former export folder.
internal static class LegacyCertificateCleanup
{
    private const string Marker = "LegacyPortalCopiesChecked103";
    private const uint ReadAttributes = 0x80, Delete = 0x10000, ReadData = 0x80000000;
    private const uint NoFollow = 0x00200000, OpenDirectory = 0x02000000, OpenExisting = 3;

    [StructLayout(LayoutKind.Sequential)]
    private struct FileInfo
    {
        internal uint Attributes;
        internal System.Runtime.InteropServices.ComTypes.FILETIME Created, Accessed, Written;
        internal uint Volume, SizeHigh, SizeLow, Links, IndexHigh, IndexLow;
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern SafeFileHandle CreateFile(string name, uint access, FileShare share,
        IntPtr attributes, uint disposition, uint flags, IntPtr template);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GetFileInformationByHandle(SafeFileHandle file, out FileInfo info);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GetFileInformationByHandleEx(SafeFileHandle file, int kind,
        [Out] byte[] info, uint length);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool SetFileInformationByHandle(SafeFileHandle file, int kind,
        ref int info, uint length);

    internal static void RunOnce()
    {
        try
        {
            using var settings = Registry.CurrentUser.CreateSubKey(PortalOptions.ProfileKey);
            if (settings == null || settings.GetValue(Marker) is int value && value == 1) return;
            string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            CleanDirectory(local);
            // Never remove certificates that the user places here after migrating.
            settings.SetValue(Marker, 1, RegistryValueKind.DWord);
        }
        catch (Exception) { /* Migration is optional. A failure must not block startup. */ }
    }

    private static List<byte[]> LoopbackCertificates()
    {
        var allowed = new List<byte[]>();
        using var store = new X509Store("Windows Web Management", StoreLocation.LocalMachine);
        store.Open(OpenFlags.ReadOnly | OpenFlags.OpenExistingOnly);
        foreach (X509Certificate2 certificate in store.Certificates)
        {
            using (certificate)
            {
                string name = certificate.GetNameInfo(X509NameType.SimpleName, false);
                if (!String.Equals(name, "localhost", StringComparison.OrdinalIgnoreCase) &&
                    name != "127.0.0.1" && name != "::1") continue;
                if (certificate.SubjectName.RawData.SequenceEqual(certificate.IssuerName.RawData) ||
                    certificate.Extensions.OfType<X509BasicConstraintsExtension>().Any(x => x.CertificateAuthority))
                    continue;
                if (certificate.Extensions.OfType<X509EnhancedKeyUsageExtension>()
                        .Any(ext => ext.EnhancedKeyUsages.Cast<Oid>().Any(oid => oid.Value == "1.3.6.1.5.5.7.3.1")))
                    allowed.Add(certificate.RawData);
            }
        }
        return allowed;
    }

    private static void DeleteHandle(SafeFileHandle handle)
    {
        int remove = 1;
        SetFileInformationByHandle(handle, 4, ref remove, sizeof(int)); // FileDispositionInfo
    }

    private static void RemoveKnownCopy(string file, List<byte[]> allowed)
    {
        if (!String.Equals(Path.GetExtension(file), ".cer", StringComparison.OrdinalIgnoreCase)) return;
        const FileAttributes skip = FileAttributes.ReparsePoint | FileAttributes.Directory |
            FileAttributes.System | FileAttributes.ReadOnly | FileAttributes.Hidden;
        if ((File.GetAttributes(file) & skip) != 0) return;
        using var handle = CreateFile(file, ReadData | Delete, FileShare.Read, IntPtr.Zero,
            OpenExisting, NoFollow, IntPtr.Zero);
        if (handle.IsInvalid || !GetFileInformationByHandle(handle, out var info) ||
            info.Links != 1 || ((FileAttributes)info.Attributes & skip) != 0 ||
            info.SizeHigh != 0 || info.SizeLow == 0 || info.SizeLow > 1024 * 1024 ||
            !allowed.Any(x => x.Length == info.SizeLow)) return;

        // Fail closed on alternate data streams, or filesystems that cannot enumerate them.
        byte[] streams = new byte[2048];
        if (!GetFileInformationByHandleEx(handle, 7, streams, (uint)streams.Length) ||
            BitConverter.ToUInt32(streams, 0) != 0 || BitConverter.ToUInt32(streams, 4) != 14 ||
            System.Text.Encoding.Unicode.GetString(streams, 24, 14) != "::$DATA") return;

        using var input = new FileStream(handle, FileAccess.Read);
        using var reader = new BinaryReader(input);
        byte[] der = reader.ReadBytes((int)info.SizeLow);
        if (der.Length == info.SizeLow && allowed.Any(x => x.SequenceEqual(der))) DeleteHandle(handle);
    }

    internal static void CleanDirectory(string localRoot)
    {
        if (string.IsNullOrWhiteSpace(localRoot) || !Path.IsPathRooted(localRoot) ||
            localRoot.StartsWith(@"\\", StringComparison.Ordinal)) return;
        var held = new List<SafeFileHandle>();
        try
        {
            var folder = new DirectoryInfo(Path.Combine(localRoot, "BinhaiRun", "Certificates"));
            if (!folder.Exists || new DriveInfo(folder.Root.FullName).DriveType != DriveType.Fixed) return;
            var dirs = new Stack<DirectoryInfo>();
            for (var p = folder; p != null && p.Parent != null; p = p.Parent) dirs.Push(p);
            // Pin every ancestor without delete sharing. Validate and delete through
            // the same handles so a renamed path cannot replace a checked object.
            foreach (var dir in dirs)
            {
                var handle = CreateFile(dir.FullName, ReadAttributes | (dir == folder ? Delete : 0u),
                    FileShare.Read | FileShare.Write, IntPtr.Zero, OpenExisting, OpenDirectory | NoFollow, IntPtr.Zero);
                held.Add(handle);
                if (handle.IsInvalid || !GetFileInformationByHandle(handle, out var info) ||
                    ((FileAttributes)info.Attributes & (FileAttributes.Directory | FileAttributes.ReparsePoint)) != FileAttributes.Directory)
                    return;
            }
            List<byte[]> allowed = null;
            foreach (string file in Directory.EnumerateFiles(folder.FullName, "*.cer", SearchOption.TopDirectoryOnly))
            {
                allowed ??= LoopbackCertificates();
                if (allowed.Count == 0) return;
                try { RemoveKnownCopy(file, allowed); }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
            if (held.Count != 0 && !Directory.EnumerateFileSystemEntries(folder.FullName).Any())
            {
                // Empty directories can themselves carry named data streams. On NTFS
                // only ERROR_HANDLE_EOF proves there are no streams on this directory.
                var directory = held[held.Count - 1];
                byte[] streams = new byte[2048];
                const int NoStreams = 38;
                if (!GetFileInformationByHandleEx(directory, 7, streams, (uint)streams.Length) &&
                    Marshal.GetLastWin32Error() == NoStreams)
                    DeleteHandle(directory);
            }
        }
        catch (Exception) { /* Unknown, unavailable or protected entries stay untouched. */ }
        finally { foreach (var handle in held) handle.Dispose(); }
    }
}
