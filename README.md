# NotMonk Client Injector

Downloads the latest NotMonk.Client release and injects it into a running Gorilla Tag (Windows, or Linux through Proton). BepInEx must be installed.

```
dotnet build NMCInjector.sln
dotnet run --project NMCInjector/NMCInjector.csproj
```

Build on the machine's own OS. On Linux, set the Steam launch options to `WINEDLLOVERRIDES="winhttp=n,b" %command%`.

Uses SharpMonoInjector (MIT). Nothing here hides from anti-cheat.
