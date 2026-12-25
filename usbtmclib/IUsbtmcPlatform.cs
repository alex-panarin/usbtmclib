namespace usbtmclib;

/// <summary>Контракт платформенной реализации: поиск + открытие устройства.</summary>
internal interface IUsbtmcPlatform
{
    IReadOnlyList<UsbtmcDeviceInfo> Enumerate();
    UsbtmcDevice Open(UsbtmcDeviceInfo info, uint timeoutMs);
}
