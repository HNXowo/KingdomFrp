# KingdomFrp

[简体中文](README.zh-CN.md)

Play two-player **Kingdom Two Crowns** over a LAN or a UDP tunnel using the game's own co-op synchronization. The mod adds two buttons to the in-game networking menu. The host picks a local port, and the other player joins by address and port. The game UI added by this version is in Chinese.

**Compatibility:** Mod 0.3.0 targets the Windows x64 IL2CPP build of Kingdom Two Crowns **2.4.3, revision 23537**. Both players install the same mod. The host runs the campaign and keeps the save.

## Install

If you have the complete Windows package, extract it beside `KingdomTwoCrowns.exe` and launch the game normally. The first launch may take longer while BepInEx generates interop assemblies.

For a manual installation, install BepInEx 6 Unity IL2CPP x64 build 753 and the KingdomMod Cpp2IL and Il2CppInterop compatibility patches, then place the prebuilt DLL at `BepInEx/plugins/KingdomFrp/KingdomFrp.dll`. [BepInEx loader](https://builds.bepinex.dev/projects/bepinex_be/753/BepInEx-Unity.IL2CPP-win-x64-6.0.0-be.753%2B0d275a4.zip) · [Compatibility patches](https://github.com/abevol/KingdomMod/releases/tag/2.4.3) · [Plugin DLL](prebuilt/KingdomFrp.dll)

## Host or join

Enter an island, pause the game, and open its networking menu.

| Action | What to enter |
| --- | --- |
| **建房 · Host** | Choose a local UDP port. It defaults to `37200` and can be changed. Select **确认** to listen. The port appears in the panel. |
| **加入 · Join** | Enter the host's IPv4 address or IPv4-resolvable hostname, then enter the port. The port field opens empty every time. Select **确认** to connect. |

**取消** takes you back to the two buttons. On a LAN, use the host's LAN IP and listening port.

## Using frp over the internet

The host needs a reachable frp server or a tunnel provider that supports UDP. For example, if the game listens on `37200` and the provider assigns public UDP port `41000`, point the tunnel at `127.0.0.1:37200` on the host PC. The guest enters the **public server address** and **41000** in the game. Only the host needs a tunnel client.

The sample files use the same port on both sides. Replace the example server and token and adjust the port mapping for your service. You can run frpc separately. To have the mod launch it, put `frp/frpc.exe` and your `frpc.toml` under the game's `KingdomFrp` folder. [Client example](frpc.example.toml) · [Server example](frps.example.toml) · [frp downloads](https://github.com/fatedier/frp/releases/tag/v0.72.0)

## Build from source

Install a .NET SDK and launch the game once with the patched loader to generate `BepInEx/interop`. From this repository, run the following in PowerShell, substituting your game directory.

```powershell
.\build.ps1 -GameDir 'D:\Games\Kingdom Two Crowns'
```

The script compiles against your installed game assemblies and writes the DLL directly to `BepInEx/plugins/KingdomFrp/`. For diagnostics, check `BepInEx/LogOutput.log`.

## Verification

Local tests covered the host and join forms, confirmation and cancellation, the empty join-port field, and a game transport handshake on a custom UDP port. A separate local test exercised a real frpc/frps relay with different public and local ports. A full campaign between two PCs over the public internet still needs testing.
