using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Text;

namespace usbtmclib.Win;

[SupportedOSPlatform("windows")]
internal sealed class UsbtmcDeviceWin : UsbtmcDevice
{
    private const int ChunkSize = 4096;                 // размер одного MSG_IN-чанка
    private IntPtr _device = Native.InvalidHandle;
    private IntPtr _default = IntPtr.Zero;
    private IntPtr _tmc = IntPtr.Zero;
    private byte _bTag;                                 // 0 — передач ещё не было; по спеке 1..255
    private bool _disposed;

    public UsbtmcDeviceWin(UsbtmcDeviceInfo info, uint timeoutMs = 3000) : base(info)
    {
        if (string.IsNullOrEmpty(info.DevicePath))
            throw new UsbtmcException("DevicePath не задан для Windows-устройства.");
        try
        {
            _device = Native.CreateFile(info.DevicePath, Native.GENERIC_READ | Native.GENERIC_WRITE, 0, IntPtr.Zero,
                Native.OPEN_EXISTING, Native.FILE_ATTRIBUTE_NORMAL | Native.FILE_FLAG_OVERLAPPED, IntPtr.Zero);
            if (_device == Native.InvalidHandle)
                throw new UsbtmcException($"CreateFile failed: {Marshal.GetLastWin32Error()}");

            if (!Native.WinUsb_Initialize(_device, out _default))
                throw new UsbtmcException($"WinUsb_Initialize failed: {Marshal.GetLastWin32Error()}");

            _tmc = _default;
            if (info.AssociatedInterfaceIndex >= 0 &&
                !Native.WinUsb_GetAssociatedInterface(_default, (byte)info.AssociatedInterfaceIndex, out _tmc))
                throw new UsbtmcException($"WinUsb_GetAssociatedInterface failed: {Marshal.GetLastWin32Error()}");

            SetTimeout(info.BulkOutEndpoint, timeoutMs);
            SetTimeout(info.BulkInEndpoint, timeoutMs);
        }
        catch { Dispose(); throw; }
    }

    protected override void WriteCore(string scpi) =>
        WritePayload(Encoding.ASCII.GetBytes(scpi ?? ""));

    protected override void WriteCore(byte[] data) =>
        WritePayload(data ?? Array.Empty<byte>());

    // DEV_DEP_MSG_OUT (MsgID = 1)
    private void WritePayload(byte[] payload)
    {
        _bTag = (byte)(_bTag >= 255 ? 1 : _bTag + 1);
        int total = (12 + payload.Length + 3) & ~3;     // выравнивание до 4 байт
        var buf = new byte[total];
        buf[0] = 1;
        buf[1] = _bTag;
        buf[2] = (byte)~_bTag;
        BitConverter.GetBytes((uint)payload.Length).CopyTo(buf, 4);
        buf[8] = 0x01;                                  // EOM = 1
        Buffer.BlockCopy(payload, 0, buf, 12, payload.Length);

        if (!Native.WinUsb_WritePipe(_tmc, _info.BulkOutEndpoint, buf, (uint)buf.Length, out uint written, IntPtr.Zero)
            || written != buf.Length)
            throw new UsbtmcException($"WinUsb_WritePipe failed: {Marshal.GetLastWin32Error()}");
    }

    // REQUEST_DEV_DEP_MSG_IN (MsgID = 2), многочастные ответы (EOM = 0)
    protected override byte[] ReadCore(int maxBytes)
    {
        if (_bTag == 0) 
            throw new UsbtmcException("Сначала отправьте команду через Write().");
        using var ms = new MemoryStream();
        while (true)
        {
            var req = new byte[12];
            req[0] = 2;
            req[1] = _bTag;
            req[2] = (byte)~_bTag;
            BitConverter.GetBytes((uint)ChunkSize).CopyTo(req, 4);

            if (!Native.WinUsb_WritePipe(_tmc, _info.BulkOutEndpoint, req, 12, out _, IntPtr.Zero))
                throw new UsbtmcException($"MSG_IN request failed: {Marshal.GetLastWin32Error()}");

            var buf = new byte[ChunkSize + 15];         // 12 заголовок + до 3 байт выравнивания
            if (!Native.WinUsb_ReadPipe(_tmc, _info.BulkInEndpoint, buf, (uint)buf.Length, out uint read, IntPtr.Zero))
            {
                int err = Marshal.GetLastWin32Error();
                if (err == 121)                         // ERROR_SEM_TIMEOUT
                {
                    Native.WinUsb_AbortPipe(_tmc, _info.BulkInEndpoint);
                    throw new UsbtmcException("Таймаут Bulk IN: устройство не ответило.");
                }
                throw new UsbtmcException($"WinUsb_ReadPipe failed: {err}");
            }

            if (read < 12) 
                throw new UsbtmcException($"Короткий пакет USBTMC: {read} байт.");
            if (buf[0] != 2) 
                throw new UsbtmcException($"Ожидался MsgID=2, получен {buf[0]}.");
            if (buf[1] != _bTag || buf[2] != (byte)~_bTag) 
                throw new UsbtmcException("Несоответствие bTag.");

            uint size = BitConverter.ToUInt32(buf, 4);
            if (size > read - 12) 
                throw new UsbtmcException("TransferSize больше полученных данных.");

            ms.Write(buf, 12, (int)size);
            if (ms.Length > maxBytes) 
                throw new UsbtmcException("Ответ больше maxBytes: увеличьте буфер.");
            if ((buf[8] & 0x01) != 0) 
                break;            // EOM = 1
            if (size == 0) 
                throw new UsbtmcException("Пустой чанк без EOM.");
        }
        return ms.ToArray();
    }

    private void SetTimeout(byte pipeId, uint ms)
    {
        uint value = ms;
        if (!Native.WinUsb_SetPipePolicy(_tmc, pipeId, Native.PIPE_TRANSFER_TIMEOUT, sizeof(uint), ref value))
            throw new UsbtmcException($"WinUsb_SetPipePolicy failed: {Marshal.GetLastWin32Error()}");
    }

    public override void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        if (_tmc != IntPtr.Zero && _tmc != _default) Native.WinUsb_Free(_tmc);
        if (_default != IntPtr.Zero) Native.WinUsb_Free(_default);
        if (_device != Native.InvalidHandle) Native.CloseHandle(_device);
        _tmc = _default = IntPtr.Zero;
        _device = Native.InvalidHandle;
    }
}