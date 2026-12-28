# NEXUS Launcher

Windows launcher for NEXUS VISUAL 0.1.2.

## Target
- Minecraft 1.21.11
- Fabric Loader (latest compatible release)
- Offline nickname profile (no Microsoft sign-in)
- Shared Minecraft data root: `%APPDATA%\.minecraft`
- Isolated NEXUS instance: `%APPDATA%\.minecraft\instances\NEXUS-1.21.11-Fabric`
- NEXUS mods: `instances\NEXUS-1.21.11-Fabric\mods`
- NEXUS resource packs: `instances\NEXUS-1.21.11-Fabric\resourcepacks`
- Modrinth search and compatible Fabric 1.21.11 mod installation
- Resource pack search and local Java resource-pack import

## Build
Requires .NET 8 SDK on Windows:

```powershell
dotnet publish .\NexusLauncher.csproj -c Release -r win-x64 --self-contained true /p:PublishSingleFile=true
```

The GitHub Actions workflow builds a Windows x64 single-file executable and uploads it as an artifact.

## Notes
The launcher does not delete existing worlds, options, screenshots, resource packs, or other mods. It replaces only its own NEXUS VISUAL file when the verified upstream build changes. Offline profiles do not authenticate with Mojang/Microsoft and cannot join servers that require an authenticated premium account. The player must still use Minecraft in accordance with the game's license and applicable server rules.

The current launcher downloads the client JAR from the public repository. Do not treat this as paid-license protection: anyone with access to the public file URL can download it.


## Instance isolation
NEXUS uses its own CmlLib Minecraft root under `%APPDATA%\.minecraft\instances\NEXUS-1.21.11-Fabric`. Its mods, resource packs, configs, options, screenshots, assets, libraries and version files are isolated from the default `.minecraft` profile. The main window has direct buttons to open the NEXUS instance and its `mods` folder.

## Modrinth browser
The in-launcher browser queries the Modrinth API and filters mods for Fabric + Minecraft 1.21.11. It selects a compatible version and installs required version-pinned dependencies into the NEXUS instance only. Resource packs are installed to the NEXUS `resourcepacks` directory.

Java Edition resource packs need a `pack.mcmeta` file. Bedrock Edition `.mcpack` packs generally use a different format and are not compatible with Minecraft Java; the local importer accepts a `.mcpack` file only when it is actually a Java resource-pack archive containing `pack.mcmeta`.
