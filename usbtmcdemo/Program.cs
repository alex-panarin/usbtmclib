using usbtmclib;

namespace usbtmcdemo
{
    internal class Program
    {
        static void Main(string[] args)
        {
            Console.WriteLine("=== USBTMC demo ===");
            try
            {
                var devices = UsbtmcFinder.Enumerate();
                if (devices.Count == 0)
                {
                    Console.WriteLine("Устройства USBTMC не найдены.");
                    return;
                }

                Console.WriteLine("Найденные устройства:");
                for (int i = 0; i < devices.Count; i++)
                    Console.WriteLine($"  [{i}] {devices[i]}");

                int idx = 0;
                if (devices.Count > 1)
                {
                    Console.Write($"Выберите устройство [0..{devices.Count - 1}]: ");
                    if (!int.TryParse(Console.ReadLine(), out idx) || idx < 0 || idx >= devices.Count)
                    {
                        Console.WriteLine("Неверный индекс.");
                        return;
                    }
                }

                using var dev = UsbtmcFinder.GetDevice(devices[idx], timeoutMs: 3000);
                Console.WriteLine($"Открыто: {dev.Info}");

                // Текстовый запрос
                string idn = dev.Query("*IDN?");
                Console.WriteLine($"*IDN? -> {idn}");

                //// Команда без ответа
                //dev.Write("*RST");

                Console.WriteLine($"Выставили режим MODE:SQR:2.5:2");
                dev.Write(":MODE:SQR:2.5:2");

                Console.WriteLine($"Получили режим: {dev.Query(":MODE?")}");

                // Пример бинарного #-блока
                // byte[] png = dev.QueryDefiniteBlock(":DISPlay:DATA? PNG");
                // File.WriteAllBytes("screen.png", png);
                // Console.WriteLine($"Сохранено {png.Length} байт.");

                Console.WriteLine("Готово.");
            }
            catch (UsbtmcException ex)
            {
                Console.WriteLine($"Ошибка USBTMC: {ex.Message}");
            }
            catch (PlatformNotSupportedException ex)
            {
                Console.WriteLine(ex.Message);
            }
        }
    }
}
