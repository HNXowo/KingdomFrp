# KingdomFrp

《王国：两位君主》局域网与 FRP 联机 Mod，适用于 Windows x64、游戏 2.4.3（BuildInfo.txt 中 Revision 23537）。**不适用于其他游戏版本。** 如果游戏更新了，先对版本；不要删除版本检查。

## 安装与还原

1. 双方先退出游戏，确认游戏版本一致。
2. 下载 [联机包](https://github.com/HNXowo/KingdomFrp/releases/latest/download/KingdomFrp-2.4.3-Windows-x64.zip)，解压到游戏根目录（`KingdomTwoCrowns.exe` 所在的文件夹）。
3. 已装旧版可以先备份 `BepInEx/plugins/KingdomFrp/KingdomFrp.dll`，以便还原。保留已有的 `frpc.toml` 和存档。

## 联机

- 同一局域网：房主进入岛屿，在暂停菜单的「联机」建房。默认本地 UDP 端口是 `37200`。朋友填房主电脑在这个局域网里的 IPv4 和该端口。
- 不在同一局域网：仅建房不会自动提供公网入口。有现成 FRP 的房主，检查游戏目录下 `KingdomFrp/frpc.toml`（可参照 `frpc.example.toml`）。`type` 要是 `udp`，`localPort` 要等于房主建房端口；朋友填 `frps` 机器的公网地址和 `remotePort`，不是 FRP 控制端口 `serverPort`。FRP 服务器防火墙或安全组要允许这个映射 UDP 端口。已有手动运行的代理不需要再让游戏起一个；避免重复注册同一个公网端口。
- 房主在暂停菜单点「关闭房间」。加入方可点「取消加入」或「离开联机」。加入请求已经交给游戏但尚未创建连接时，取消会等游戏回收或请求超时，以免迟到的连接被误当作下一次加入。
- 「FRP 已注册代理」只表示 FRP 代理已启动，不保证朋友已经连到游戏。排查时先让两台电脑在局域网内试，再用不同网络试公网映射。失败时保留双方 `BepInEx/LogOutput.log` 中的 `KingdomFrp` 行，分享前可遮住公网地址，不要发送 FRP token。

## 验证范围

云端编译使用了发布包中的运行库，以及按 0.3.1 DLL 的签名复原的游戏接口声明。已验证连接状态逻辑和 FRP UDP 回环，未做 Windows 双机实测。源码在 `KingdomFrp/`；如果有游戏启动后生成的 `BepInEx/interop`，可用 `KingdomFrp/build.ps1 -GameDir <游戏目录>` 对实际游戏互操作程序集重新编译。
