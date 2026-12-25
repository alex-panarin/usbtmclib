using System.Globalization;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Text;

namespace usbtmclib.Win;

[SupportedOSPlatform("windows")]
internal sealed class UsbtmcFinderWin : IUsbtmcPlatform
{
    public UsbtmcDevice Open(UsbtmcDeviceInfo info, uint timeoutMs)
        => new UsbtmcDeviceWin(info, timeoutMs);

    public IReadOnlyList<UsbtmcDeviceInfo> Enumerate()
    {
        var result = new List<UsbtmcDeviceInfo>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        Guid guid = Native.GuidUsbDeviceInterface;

        IntPtr set = Native.SetupDiGetClassDevs(ref guid, IntPtr.Zero, IntPtr.Zero,
            Native.DIGCF_PRESENT | Native.DIGCF_DEVICEINTERFACE);
        if (set == Native.InvalidHandle)
            throw new UsbtmcException($"SetupDiGetClassDevs failed: {Marshal.GetLastWin32Error()}");

        try
        {
            var data = new Native.SP_DEVICE_INTERFACE_DATA
            {
                cbSize = (uint)Marshal.SizeOf(typeof(Native.SP_DEVICE_INTERFACE_DATA))
            };
            for (uint i = 0; Native.SetupDiEnumDeviceInterfaces(set, IntPtr.Zero, ref guid, i, ref data); i++)
            {
                var path = GetDevicePath(set, ref data);
                if (path == null) continue;
                var info = Probe(path);
                if (info == null) continue;
                string key = $"{info.Vid:X4}:{info.Pid:X4}:{info.SerialNumber}:{info.InterfaceNumber}";
                if (seen.Add(key))
                    result.Add(info);
            }
        }
        finally
        {
            Native.SetupDiDestroyDeviceInfoList(set);
        }
        return result;
    }

    private static string? GetDevicePath(IntPtr set, ref Native.SP_DEVICE_INTERFACE_DATA data)
    {
        uint required = 0;
        Native.SetupDiGetDeviceInterfaceDetail(set, ref data, IntPtr.Zero, 0, ref required, IntPtr.Zero);
        if (required == 0)
            return null;
        IntPtr buf = Marshal.AllocHGlobal((int)required);
        try
        {
            // cbSize: 8 на x64, 6 на x86 (выравнивание). Строка всегда со смещения 4.
            Marshal.WriteInt32(buf, IntPtr.Size == 8 ? 8 : 6);
            if (!Native.SetupDiGetDeviceInterfaceDetail(set, ref data, buf, required, ref required, IntPtr.Zero))
                return null;
            return Marshal.PtrToStringUni(IntPtr.Add(buf, 4));
        }
        finally { Marshal.FreeHGlobal(buf); }
    }

    private static UsbtmcDeviceInfo? Probe(string path)
    {
        if (!TryParseHex(path, "vid_", out ushort vid) || !TryParseHex(path, "pid_", out ushort pid))
            return null;
        IntPtr device = Native.CreateFile(path, Native.GENERIC_READ | Native.GENERIC_WRITE, 0, IntPtr.Zero,
            Native.OPEN_EXISTING, Native.FILE_ATTRIBUTE_NORMAL | Native.FILE_FLAG_OVERLAPPED, IntPtr.Zero);
        if (device == Native.InvalidHandle)
            return null;
        IntPtr def = IntPtr.Zero, tmc = IntPtr.Zero;
        try
        {
            if (!Native.WinUsb_Initialize(device, out def)) return null; // драйвер не WinUSB — пропускаем

            var desc = new Native.USB_INTERFACE_DESCRIPTOR();
            int assocIndex = -1;
            if (Native.WinUsb_QueryInterfaceSettings(def, 0, ref desc) && IsUsbtmc(desc))
            {
                tmc = def;
            }
            else
            {
                // Составное устройство (CDC + USBTMC и т.п.): перебираем ассоциированные интерфейсы
                for (byte i = 0; Native.WinUsb_GetAssociatedInterface(def, i, out IntPtr assoc); i++)
                {
                    var d = new Native.USB_INTERFACE_DESCRIPTOR();
                    if (Native.WinUsb_QueryInterfaceSettings(assoc, 0, ref d) && IsUsbtmc(d))
                    { tmc = assoc; desc = d; assocIndex = i; break; }
                    Native.WinUsb_Free(assoc);
                }
                if (tmc == IntPtr.Zero) return null;
            }

            byte bulkIn = 0, bulkOut = 0, intIn = 0;
            ushort mpsIn = 0, mpsOut = 0;
            for (byte i = 0; i < desc.bNumEndpoints; i++)
            {
                var pipe = new Native.WINUSB_PIPE_INFORMATION();
                if (!Native.WinUsb_QueryPipe(tmc, 0, i, ref pipe)) continue;
                bool isIn = (pipe.PipeId & 0x80) != 0;
                if (pipe.PipeType == Native.USBD_PIPE_TYPE_BULK)
                {
                    if (isIn) { bulkIn = pipe.PipeId; mpsIn = pipe.MaximumPacketSize; }
                    else { bulkOut = pipe.PipeId; mpsOut = pipe.MaximumPacketSize; }
                }
                else if (pipe.PipeType == Native.USBD_PIPE_TYPE_INTERRUPT && isIn)
                    intIn = pipe.PipeId;
            }
            if (bulkIn == 0 || bulkOut == 0) return null;

            string? manufacturer = null, product = null, serial = null;
            var devDesc = new byte[18];
            if (Native.WinUsb_GetDescriptor(def, 0x01, 0, 0, devDesc, (uint)devDesc.Length, out uint got) && got >= 18)
            {
                manufacturer = ReadStringDescriptor(def, devDesc[14]);
                product = ReadStringDescriptor(def, devDesc[15]);
                serial = ReadStringDescriptor(def, devDesc[16]);
            }
            if (string.IsNullOrEmpty(serial))
            {
                var parts = path.Split('#');
                if (parts.Length >= 3)
                    serial = parts[2];
            }

            return new UsbtmcDeviceInfo
            {
                DevicePath = path,
                Vid = vid,
                Pid = pid,
                SerialNumber = serial ?? string.Empty,
                Manufacturer = manufacturer ?? string.Empty,
                Product = product ?? string.Empty,
                InterfaceNumber = desc.bInterfaceNumber,
                IsUsb488 = desc.bInterfaceProtocol == 0x01,
                AssociatedInterfaceIndex = assocIndex,
                BulkInEndpoint = bulkIn,
                BulkOutEndpoint = bulkOut,
                InterruptInEndpoint = intIn,
                BulkInMaxPacketSize = mpsIn,
                BulkOutMaxPacketSize = mpsOut,
                Capabilities = TryGet(tmc, desc.bInterfaceNumber)
            };
        }
        catch
        {
            return null;
        }
        finally
        {
            if (tmc != IntPtr.Zero && tmc != def) Native.WinUsb_Free(tmc);
            if (def != IntPtr.Zero) Native.WinUsb_Free(def);
            Native.CloseHandle(device);
        }
    }

    // Класс-специфичный запрос GET_CAPABILITIES (bRequest = 0x07)
    private static UsbtmcCapabilities? TryGet(IntPtr handle, byte interfaceNumber)
    {
        var setup = new Native.WINUSB_SETUP_PACKET
        {
            RequestType = 0xA1,        // IN | Class | Interface
            Request = 0x07,
            Value = 0,
            Index = interfaceNumber,
            Length = 24
        };
        var buf = new byte[24];
        if (!Native.WinUsb_ControlTransfer(handle, setup, buf, (uint)buf.Length, out uint got, IntPtr.Zero)
            || got < 6 || buf[0] != 0x01)
            return null;
        return new UsbtmcCapabilities(buf);
    }

    private static bool IsUsbtmc(Native.USB_INTERFACE_DESCRIPTOR d) =>
        d.bInterfaceClass == 0xFE && d.bInterfaceSubClass == 0x03;

    private static bool TryParseHex(string s, string marker, out ushort value)
    {
        value = 0;
        int i = s.IndexOf(marker, StringComparison.OrdinalIgnoreCase);
        if (i < 0 || i + marker.Length + 4 > s.Length)
            return false;
        return ushort.TryParse(s.Substring(i + marker.Length, 4),
            NumberStyles.HexNumber, CultureInfo.InvariantCulture, out value);
    }

    private static string? ReadStringDescriptor(IntPtr handle, byte index)
    {
        if (index == 0)
            return null;
        var buf = new byte[256];
        if (!Native.WinUsb_GetDescriptor(handle, 0x03, index, 0x0409, buf, (uint)buf.Length, out uint len) || len < 2)
            return null;
        int strLen = buf[0];
        if (strLen < 2 || strLen > len)
            return null;
        return Encoding.Unicode.GetString(buf, 2, strLen - 2);
    }
}