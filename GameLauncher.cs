using System.Diagnostics;

namespace NMCInjector;

public static class GameLauncher
{
    private const string SteamUrl = "steam://run/1533390";

    public static void Launch()
    {
        ProcessStartInfo start = OperatingSystem.IsWindows()
            ? new ProcessStartInfo(SteamUrl) { UseShellExecute = true }
            : new ProcessStartInfo("xdg-open", SteamUrl);

        Process.Start(start);
    }
}
