using Avalonia;
using NMCInjector.Injection;

namespace NMCInjector;

internal static class Program
{
    [STAThread]
    public static int Main(string[] args)
    {
        if (args.Length == 2 && args[0] == "--inject")
        {
            return Inject(args[1]);
        }

        return BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
    }

    public static AppBuilder BuildAvaloniaApp()
    {
        return AppBuilder.Configure<App>()
            .UsePlatformDetect()
            .LogToTrace();
    }

    private static int Inject(string pluginDll)
    {
        try
        {
            Console.WriteLine(new LiveInjector().Inject(pluginDll));
            return 0;
        }
        catch (Exception exception)
        {
            Console.WriteLine($"Injection failed: {exception.Message}");
            return 1;
        }
    }
}
