using System.Globalization;
using System.Text;

namespace usbtmclib;

/// <summary>
/// Единый интерфейс устройства. Блокировка (Gate) и кодирование SCPI живут здесь,
/// платформы реализуют только примитивы WriteCore/ReadCore — поведение идентично на Windows и Linux.
/// </summary>
public abstract class UsbtmcDevice : IDisposable
{
    public const int DefaultMaxMessage = 64 * 1024;        // буфер обычного сообщения
    public const int DefaultMaxBlock = 16 * 1024 * 1024;   // буфер #-блока

    protected readonly UsbtmcDeviceInfo _info;
    protected readonly object Gate = new();                // сериализует транзакции

    protected UsbtmcDevice(UsbtmcDeviceInfo info)
    {
        _info = info ?? throw new ArgumentNullException(nameof(info));
    }

    public UsbtmcDeviceInfo Info => _info;

    // ---- платформенные примитивы (вызываются строго под Gate) ----
    protected abstract void WriteCore(string scpi);
    protected abstract void WriteCore(byte[] data);
    protected abstract byte[] ReadCore(int maxBytes);

    // ---- запись ----
    public void Write(string scpi) { lock (Gate) WriteCore(scpi); }
    public void Write(byte[] data) { lock (Gate) WriteCore(data); }

    // ---- чтение ----
    public byte[] ReadBytes(int maxBytes = DefaultMaxMessage)
    {
        lock (Gate) return ReadCore(maxBytes);
    }

    public string Read(int maxBytes = DefaultMaxMessage)
    {
        lock (Gate) return Decode(ReadCore(maxBytes));
    }

    // ---- транзакции (атомарны на обеих платформах) ----
    public string Query(string scpi, int maxBytes = DefaultMaxMessage)
    {
        lock (Gate) 
        { 
            WriteCore(scpi); 
            return Decode(ReadCore(maxBytes)); 
        }
    }

    public byte[] QueryBytes(string scpi, int maxBytes = DefaultMaxMessage)
    {
        lock (Gate) 
        { 
            WriteCore(scpi); 
            return ReadCore(maxBytes); 
        }
    }

    // ---- IEEE 488.2 definite-length block: "#<d><len><data>" ----
    public byte[] ReadDefiniteBlock(int maxBytes = DefaultMaxBlock)
    {
        lock (Gate) return ReadDefiniteBlockCore(maxBytes);
    }

    public byte[] QueryDefiniteBlock(string scpi, int maxBytes = DefaultMaxBlock)
    {
        lock (Gate)
        {
            WriteCore(scpi); 
            return ReadDefiniteBlockCore(maxBytes);
        }
    }

    private byte[] ReadDefiniteBlockCore(int maxBytes)
    {
        byte[] msg = ReadCore(maxBytes);
        if (msg.Length < 2 || msg[0] != (byte)'#')
            throw new UsbtmcException("ответ не является #-блоком");
        int digits = msg[1] - '0';
        if (digits is < 1 or > 9)
            throw new UsbtmcException("некорректный заголовок блока");
        if (msg.Length < 2 + digits)
            throw new UsbtmcException("усечённый заголовок блока");
        int len = int.Parse(Encoding.ASCII.GetString(msg, 2, digits), CultureInfo.InvariantCulture);
        int headerLen = 2 + digits;
        if (msg.Length < headerLen + len)
            throw new UsbtmcException("усечённые данные блока (увеличьте maxBytes)");
        var res = new byte[len];
        Array.Copy(msg, headerLen, res, 0, len);
        return res;
    }

    private static string Decode(byte[] data) =>
        Encoding.ASCII.GetString(data).TrimEnd('\n', '\r');

    public abstract void Dispose();
}