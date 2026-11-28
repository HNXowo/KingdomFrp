# KingdomFrp · 王国：两位君主直连 Mod

[English](README.md)

在局域网或 UDP 穿透隧道上玩《王国：两位君主》的双人战役。Mod 在游戏联机菜单中添加「建房」和「加入」，沿用游戏原有的双人同步。房主运行游戏并保存战役。

**适配版本**：Mod 0.3.0，Windows x64，游戏 2.4.3（Revision 23537，IL2CPP）。双方安装同一个包。

## 安装

如果你拿到的是完整 Windows 安装包，把它解压到 `KingdomTwoCrowns.exe` 所在目录，然后正常启动游戏。首次启动时 BepInEx 会生成互操作程序集，可能需要稍等。

手动安装时，先安装 BepInEx 6 Unity IL2CPP x64 build 753 和 KingdomMod 的 Cpp2IL、Il2CppInterop 兼容补丁，再把编译好的 DLL 放到 `BepInEx/plugins/KingdomFrp/KingdomFrp.dll`。[BepInEx 加载器](https://builds.bepinex.dev/projects/bepinex_be/753/BepInEx-Unity.IL2CPP-win-x64-6.0.0-be.753%2B0d275a4.zip) · [兼容补丁](https://github.com/abevol/KingdomMod/releases/tag/2.4.3) · [Mod DLL](prebuilt/KingdomFrp.dll)

## 建房和加入

进入岛屿后，打开暂停菜单里的「联机」。

| 操作 | 填写内容 |
| --- | --- |
| **建房** | 本地 UDP 端口默认 `37200`，可以修改。点「确认」开始监听，面板会显示实际端口。 |
| **加入** | 填写房主提供的 IPv4 或可解析到 IPv4 的域名，再填端口。端口框每次打开都为空，点「确认」连接。 |

点「取消」回到两个入口。局域网联机时，填写房主的局域网 IP 和监听端口。

## 通过 FRP 公网联机

房主需要可访问的 frps 或支持 UDP 的穿透服务。例如，游戏监听 `37200`，服务商分配的公网 UDP 端口是 `41000`，房主就在本机把隧道转发到 `127.0.0.1:37200`。朋友在「加入」里填写**公网服务器地址**和 **41000**。加入方只需要游戏和 Mod。

示例配置的本地端口和公网端口相同。按服务商提供的信息修改服务器地址、令牌和映射端口。可以独立运行 frpc，也可以把 `frp/frpc.exe` 和自己的 `frpc.toml` 放在游戏目录的 `KingdomFrp` 文件夹下，让 Mod 在建房时启动它。[客户端配置示例](frpc.example.toml) · [服务端配置示例](frps.example.toml) · [frp 下载](https://github.com/fatedier/frp/releases/tag/v0.72.0)

## 从源码编译

安装 .NET SDK，用打好兼容补丁的加载器启动一次游戏，生成 `BepInEx/interop`。在项目目录打开 PowerShell，替换命令中的游戏路径后运行。

```powershell
.\build.ps1 -GameDir 'D:\Games\Kingdom Two Crowns'
```

脚本引用本机游戏程序集编译，并把 DLL 直接写入 `BepInEx/plugins/KingdomFrp/`。加载和连接日志位于 `BepInEx/LogOutput.log`。

## 验证范围

已在本机测试建房与加入表单、确认与取消、加入端口框留空，以及自定义 UDP 端口握手。另一次测试通过真实的 frpc 和 frps 完成了本机握手，本地端口和映射端口不同。两台电脑通过公网完成整场战役仍待实测。
