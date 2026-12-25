namespace usbtmclib;

/// <summary>Платформенно-независимое описание найденного устройства USBTMC.</summary>
public sealed class UsbtmcDeviceInfo
{
    public string? DevicePath { get; internal set; }          // \\?\usb#... или /dev/usbtmcN
    public ushort Vid { get; internal set; }
    public ushort Pid { get; internal set; }
    public string? SerialNumber { get; internal set; }
    public string? Manufacturer { get; internal set; }
    public string? Product { get; internal set; }
    public int Bus { get; internal set; }                     // Linux: busnum; 0 = неизвестно
    public int Address { get; internal set; }                 // Linux: devnum; 0 = неизвестно
    public byte InterfaceNumber { get; internal set; }
    public bool IsUsb488 { get; internal set; }               // bInterfaceProtocol == 1
    public byte BulkInEndpoint { get; internal set; }
    public byte BulkOutEndpoint { get; internal set; }
    public byte InterruptInEndpoint { get; internal set; }    // 0, если нет (SRQ у USB488)
    public ushort BulkInMaxPacketSize { get; internal set; }
    public ushort BulkOutMaxPacketSize { get; internal set; }
    public UsbtmcCapabilities? Capabilities { get; internal set; }
    internal int AssociatedInterfaceIndex { get; set; } = -1; // -1 = интерфейс по умолчанию

    public override string ToString() =>
        $"{Product ?? "USBTMC device"} | VID=0x{Vid:X4} PID=0x{Pid:X4} | SN={SerialNumber ?? "?"} | " +
        $"IF={InterfaceNumber}{(IsUsb488 ? " (USB488)" : "")} | EP OUT=0x{BulkOutEndpoint:X2}, IN=0x{BulkInEndpoint:X2}";
}

/// <summary>Результат класс-специфичного запроса GET_CAPABILITIES.</summary>
public sealed class UsbtmcCapabilities
{
    public byte[] Raw { get; }
    internal UsbtmcCapabilities(byte[] raw) { Raw = raw; }

    public ushort BcdUsbtmc => (ushort)(Raw[2] | Raw[3] << 8);
    public bool ListenOnly => (Raw[4] & 0x01) != 0;
    public bool TalkOnly => (Raw[4] & 0x02) != 0;
    public bool IndicatorPulse => (Raw[4] & 0x04) != 0;
    public bool TermCharSupported => (Raw[5] & 0x01) != 0;
    // Поля USB488 (актуальны при IsUsb488)
    public bool Is4882 => (Raw[14] & 0x01) != 0;
    public bool SrqSupported => (Raw[15] & 0x01) != 0;   // SR1
    public bool RemoteLocal => (Raw[15] & 0x02) != 0;    // RL1
    public bool DeviceTrigger => (Raw[15] & 0x04) != 0;  // DT1
}