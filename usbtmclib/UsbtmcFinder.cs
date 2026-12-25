namespace usbtmclib;

/// <summary>Тонкий фасад: о платформах не знает, делегирует UsbtmcPlatform.Current.</summary>
public static class UsbtmcFinder
{
    public static IReadOnlyList<UsbtmcDeviceInfo> Enumerate()
        => UsbtmcPlatform.Current.Enumerate();

    public static UsbtmcDevice GetDevice(UsbtmcDeviceInfo deviceInfo, uint timeoutMs = 3000)
    {
        if (deviceInfo is null) 
            throw new ArgumentNullException(nameof(deviceInfo));
        return UsbtmcPlatform.Current.Open(deviceInfo, timeoutMs);
    }
}