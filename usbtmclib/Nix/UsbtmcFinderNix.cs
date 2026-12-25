using System.Globalization;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Text;

namespace usbtmclib.Nix;

[SupportedOSPlatform("linux")]
internal sealed class UsbtmcFinderNix : IUsbtmcPlatform
{
    private const string SysClass = "/sys/class/usbmisc";

    public UsbtmcDevice Open(UsbtmcDeviceInfo info, uint timeoutMs)
        => new UsbtmcDeviceNix(info, timeoutMs);

    public IReadOnlyList<UsbtmcDeviceInfo> Enumerate()
    {
        var list = new List<UsbtmcDeviceInfo>();
        if (!Directory.Exists(SysClass)) return list;

        foreach (var entry in Directory.EnumerateFileSystemEntries(SysClass, "usbtmc*"))
        {
            var info = TryRead(entry);
            if (info is not null) list.Add(info);
        }
        list.Sort((a, b) => string.CompareOrdinal(a.DevicePath, b.DevicePath));
        return list;
    }

    [DllImport("libc", SetLastError = true)]
    private static extern IntPtr realpath([MarshalAs(UnmanagedType.LPUTF8Str)] string path,
                                          [In, Out] byte[] resolved);

    private static string? RealPath(string path)
    {
        var buf = new byte[4096];                       // PATH_MAX
        if (realpath(path, buf) == IntPtr.Zero) return null;
        int len = Array.IndexOf(buf, (byte)0);
        return Encoding.UTF8.GetString(buf, 0, len < 0 ? buf.Length : len);
    }

    private static UsbtmcDeviceInfo? TryRead(string entry)
    {
        string iface = entry + "/device";               // НЕ нормализовать для чтения атрибутов
        string? ifaceReal = RealPath(iface);
        if (ifaceReal is null) return null;
        string? dev = Path.GetDirectoryName(ifaceReal);
        if (dev is null) return null;

        try
        {
            if (Hex(iface + "/bInterfaceClass") != 0xFE) return null;
            if (Hex(iface + "/bInterfaceSubClass") != 0x03) return null;
            byte protocol = (byte)Hex(iface + "/bInterfaceProtocol");

            return new UsbtmcDeviceInfo
            {
                DevicePath = "/dev/" + Path.GetFileName(entry),
                Vid = (ushort)Hex(dev + "/idVendor"),
                Pid = (ushort)Hex(dev + "/idProduct"),
                Manufacturer = Str(dev + "/manufacturer"),
                Product = Str(dev + "/product"),
                SerialNumber = Str(dev + "/serial"),
                Bus = Dec(dev + "/busnum"),
                Address = Dec(dev + "/devnum"),
                InterfaceNumber = (byte)Hex(iface + "/bInterfaceNumber"),
                IsUsb488 = protocol == 0x01,
            };
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or FormatException)
        {
            return null;
        }
    }

    private static int Hex(string p) =>
        int.Parse(File.ReadAllText(p).Trim(), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
    private static int Dec(string p) =>
        int.Parse(File.ReadAllText(p).Trim(), CultureInfo.InvariantCulture);
    private static string Str(string p)
    {
        try { return File.ReadAllText(p).Trim(); } catch { return ""; }
    }
}