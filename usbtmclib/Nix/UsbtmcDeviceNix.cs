using System.Buffers;
using System.Runtime.Versioning;
using System.Text;

namespace usbtmclib.Nix;

[SupportedOSPlatform("linux")]
internal sealed class UsbtmcDeviceNix : UsbtmcDevice
{
    private readonly FileStream _io;

    // timeoutMs принимается для единого API; на Linux таймаут задаёт драйвер usbtmc (~5 с по умолчанию).
    public UsbtmcDeviceNix(UsbtmcDeviceInfo info, uint timeoutMs = 3000) : base(info)
    {
        if (string.IsNullOrEmpty(info.DevicePath))
            throw new UsbtmcException("DevicePath не задан для Linux-устройства.");

        // bufferSize: 1 — отключает буферизацию FileStream (никакого read-ahead)
        _io = new FileStream(info.DevicePath, FileMode.Open, FileAccess.ReadWrite,
                             FileShare.ReadWrite, bufferSize: 1, useAsync: false);
    }

    protected override void WriteCore(string scpi)
    {
        scpi ??= "";
        byte[] bytes = Encoding.ASCII.GetBytes(scpi.EndsWith('\n') ? scpi : scpi + "\n");
        _io.Write(bytes, 0, bytes.Length);
    }

    protected override void WriteCore(byte[] data)
    {
        data ??= Array.Empty<byte>();
        _io.Write(data, 0, data.Length);
    }

    // Один read() драйвера = одно сообщение USBTMC (до EOM или TermChar).
    protected override byte[] ReadCore(int maxBytes)
    {
        byte[] buf = ArrayPool<byte>.Shared.Rent(maxBytes);
        try
        {
            int n = _io.Read(buf, 0, maxBytes);
            if (n == maxBytes)
                throw new UsbtmcException("Сообщение не поместилось в буфер: увеличьте maxBytes.");
            var res = new byte[n];
            Array.Copy(buf, res, n);
            return res;
        }
        catch (IOException ex)
        {
            // чаще всего ETIMEDOUT: драйвер не дождался ответа
            throw new UsbtmcException("read failed (вероятно таймаут драйвера usbtmc)", ex);
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buf);
        }
    }

    public override void Dispose() => _io.Dispose();
}