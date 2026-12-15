using System.Diagnostics;

namespace NMCInjector.Injection;

internal static class ProtonInjector
{
    public static string Inject(string pluginDll)
    {
        string helper = Path.Combine(AppContext.BaseDirectory, "wine-helper", "NMCInjector.exe");

        if (!File.Exists(helper))
        {
            throw new FileNotFoundException("The Wine helper is missing.");
        }

        var (wine, protonFiles, environment) = FindGame();

        var start = new ProcessStartInfo(wine)
        {
            UseShellExecute = false,
            RedirectStandardOutput = true
        };

        start.ArgumentList.Add(helper);
        start.ArgumentList.Add("--inject");
        start.ArgumentList.Add("Z:" + Path.GetFullPath(pluginDll).Replace('/', '\\'));

        start.Environment.Clear();

        foreach (var (key, value) in environment)
        {
            start.Environment[key] = value;
        }

        start.Environment.Remove("LD_PRELOAD");
        start.Environment["LD_LIBRARY_PATH"] = $"{protonFiles}/lib64:{protonFiles}/lib";
        start.Environment["WINEDEBUG"] = "-all";

        using Process process = Process.Start(start)
            ?? throw new InvalidOperationException("Could not start Wine.");

        Task<string> output = process.StandardOutput.ReadToEndAsync();

        if (!process.WaitForExit(30000))
        {
            process.Kill();
            throw new TimeoutException("The Wine helper did not finish within 30 seconds.");
        }

        string text = output.Wait(2000) ? output.Result.Trim() : "";

        return text.Length > 0
            ? text
            : $"The Wine helper exited with code {process.ExitCode} and no message.";
    }

    private static (string Wine, string ProtonFiles, Dictionary<string, string> Environment) FindGame()
    {
        foreach (string directory in Directory.EnumerateDirectories("/proc"))
        {
            if (!int.TryParse(Path.GetFileName(directory), out _))
            {
                continue;
            }

            try
            {
                if (!File.ReadAllText($"{directory}/cmdline").Contains("Gorilla Tag.exe"))
                {
                    continue;
                }

                var environment = File.ReadAllText($"{directory}/environ")
                    .Split('\0')
                    .Select(entry => entry.Split('=', 2))
                    .Where(parts => parts.Length == 2)
                    .GroupBy(parts => parts[0])
                    .ToDictionary(group => group.Key, group => group.First()[1]);

                if (!environment.ContainsKey("WINEPREFIX"))
                {
                    continue;
                }

                foreach (string line in File.ReadLines($"{directory}/maps"))
                {
                    int slash = line.IndexOf('/');
                    int files = line.IndexOf("/files/lib", StringComparison.Ordinal);

                    if (slash < 0 || files < 0 || !line.EndsWith("/ntdll.so"))
                    {
                        continue;
                    }

                    string protonFiles = line[slash..files] + "/files";

                    if (protonFiles.StartsWith("/run/host/"))
                    {
                        protonFiles = protonFiles["/run/host".Length..];
                    }

                    foreach (string name in new[] { "wine64", "wine" })
                    {
                        string wine = $"{protonFiles}/bin/{name}";

                        if (File.Exists(wine))
                        {
                            return (wine, protonFiles, environment);
                        }
                    }
                }
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
            }
        }

        throw new InvalidOperationException("Could not find Gorilla Tag running under Proton.");
    }
}
