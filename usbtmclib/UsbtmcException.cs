namespace usbtmclib;

/// <summary>Единое исключение библиотеки USBTMC (вместо Win32Exception/IOException и т.п.).</summary>
public class UsbtmcException : Exception
{
    public UsbtmcException(string message) : base(message) { }
    public UsbtmcException(string message, Exception innerException) : base(message, innerException) { }
}