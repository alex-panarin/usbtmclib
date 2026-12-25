using System.Runtime.InteropServices;

namespace usbtmclib;

/// <summary>Однократное разрешение текущей платформы.</summary>
internal static class UsbtmcPlatform
{
    private static readonly Lazy<IUsbtmcPlatform> _current = new(Resolve);
    public static IUsbtmcPlatform Current => _current.Value;

    private static IUsbtmcPlatform Resolve()
    {
        if (OperatingSystem.IsWindows()) return new Win.UsbtmcFinderWin();
        if (OperatingSystem.IsLinux()) return new Nix.UsbtmcFinderNix();

        throw new PlatformNotSupportedException(
            $"USBTMC поддерживается только в Windows и Linux (обнаружено: {RuntimeInformation.OSDescription}).");
    }
}