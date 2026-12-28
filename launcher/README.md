# NEXUS Launcher

Windows launcher for NEXUS VISUAL 0.1.2.

## Target
- Minecraft 1.21.11
- Fabric Loader (latest compatible release)
- Offline nickname profile (no Microsoft sign-in)
- Default game directory: `%APPDATA%\.minecraft`
- Mod installed to `mods/nexus-visual-0.1.2.jar`

## Build
Requires .NET 8 SDK on Windows:

```powershell
dotnet publish .\NexusLauncher.csproj -c Release -r win-x64 --self-contained true /p:PublishSingleFile=true
```

The GitHub Actions workflow builds a Windows x64 single-file executable and uploads it as an artifact.

## Notes
The launcher does not delete existing worlds, options, screenshots, resource packs, or other mods. It replaces only its own NEXUS VISUAL file when the verified upstream build changes. Offline profiles do not authenticate with Mojang/Microsoft and cannot join servers that require an authenticated premium account. The player must still use Minecraft in accordance with the game's license and applicable server rules.

The current launcher downloads the client JAR from the public repository. Do not treat this as paid-license protection: anyone with access to the public file URL can download it.
