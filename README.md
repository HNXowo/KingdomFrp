# KingdomFrp

《王国：两位君主》局域网与 FRP 联机 Mod，适用于 Windows 64 位游戏 2.4.3。

## 安装

双方[下载联机包](https://github.com/HNXowo/KingdomFrp/releases/latest/download/KingdomFrp-2.4.3-Windows-x64.zip)，解压到游戏根目录（`KingdomTwoCrowns.exe` 所在的文件夹），然后正常启动游戏。

## 联机

进入岛屿后，打开暂停菜单里的「联机」。

- **建房**：本地 UDP 端口默认是 `37200`，可以修改。点「确认」建房。使用 FRP 时，将 UDP 隧道转发到这个端口。
- **加入**：填写房主的局域网 IP 和端口，或 FRP 服务器的公网地址和映射端口，点「确认」。首次打开时两栏为空，下次会自动填入上一次确认的地址和端口。点「取消」会放弃本次编辑。
