using System.Diagnostics;
using SharpMonoInjector;

namespace NMCInjector.Injection;

public sealed class LiveInjector
{
    private static string RequestFile => Path.Combine(Path.GetTempPath(), "nmc-inject.txt");
    private static string ResultFile => Path.Combine(Path.GetTempPath(), "nmc-inject-result.txt");

    public string Inject(string pluginDll)
    {
        if (!OperatingSystem.IsWindows())
        {
            return OperatingSystem.IsLinux()
                ? ProtonInjector.Inject(pluginDll)
                : throw new PlatformNotSupportedException("Live injection needs Windows or Linux.");
        }

        string loaderPath = Path.Combine(AppContext.BaseDirectory, "NMCInjector.Loader.dll");

        if (!File.Exists(loaderPath))
        {
            throw new FileNotFoundException("NMCInjector.Loader.dll is missing next to the app. Download it with on the GitHub repository.");
        }

        using Process game = Process.GetProcesses().FirstOrDefault(p =>
                p.ProcessName.Equals("Gorilla Tag", StringComparison.OrdinalIgnoreCase) ||
                p.ProcessName.Equals("GorillaTag", StringComparison.OrdinalIgnoreCase))
            ?? throw new InvalidOperationException("Gorilla Tag is not running.");

        File.Delete(ResultFile);
        File.WriteAllText(RequestFile, Path.GetFullPath(pluginDll));

        using (var injector = new Injector(game.Id))
        {
            injector.Inject(File.ReadAllBytes(loaderPath), "NMCInjector.Loader", "Loader", "Load");
        }

        for (int i = 0; i < 50; i++)
        {
            Thread.Sleep(100);

            if (File.Exists(ResultFile))
            {
                try
                {
                    return File.ReadAllText(ResultFile);
                }
                catch (IOException)
                {
                }
            }
        }

        return "Injected, but the game did not report back. Check BepInEx/LogOutput.log.";
    }
}
