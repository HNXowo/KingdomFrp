using System;
using System.Net;
using System.Net.Sockets;
using System.Threading.Tasks;
using System.IO;
using System.Diagnostics;
using System.Threading;
using Il2CppInterop.Runtime.Attributes;
using BepInEx;
using BepInEx.Unity.IL2CPP;
using BepInEx.Logging;
using HarmonyLib;
using UnityEngine;

namespace KingdomFrp
{
    [BepInPlugin("kingdom.frp.direct", "Kingdom FRP", "0.3.2")]
    public sealed class Plugin : BasePlugin
    {
        internal static ManualLogSource LogSource;
        public override void Load()
        {
            LogSource = Log;
            var buildPath = Path.Combine(Paths.GameRootPath, "BuildInfo.txt");
            if (!File.Exists(buildPath))
            {
                Log.LogWarning("Cannot verify game revision: BuildInfo.txt is missing.");
                return;
            }
            var build = File.ReadAllLines(buildPath);
            if (Array.IndexOf(build, "Revision: 23537") < 0)
            {
                Log.LogWarning("FRP plugin requires game revision 23537.");
                return;
            }
            var harmony = new Harmony("kingdom.frp.direct");
            harmony.CreateClassProcessor(typeof(FrpPort)).Patch();
            // Some native game paths construct the transport after the router's first call.
            // A failed optional hook must not stop the UI or the router hook loading.
            try { harmony.CreateClassProcessor(typeof(FrpTransport)).Patch(); }
            catch (Exception e) { Log.LogWarning("Transport hook unavailable: " + e.Message); }
            AddComponent<RoomMenu>();
            Log.LogInfo("FRP menu loaded");
        }
    }

    [HarmonyPatch(typeof(UNetRouter), nameof(UNetRouter.ConnectToIP), typeof(string), typeof(int))]
    internal static class FrpPort
    {
        internal static JoinAttempt Current;

        static void Prefix(UNetRouter __instance, string __0, ref int __1)
        {
            var attempt = Current;
            if (attempt == null || !attempt.Matches(__0, Time.realtimeSinceStartup)) return;
            attempt.Router = __instance.Pointer;
            __1 = attempt.Port;
            Plugin.LogSource.LogInfo($"KingdomFrp router dispatch: {attempt.Address}:{__1}/udp");
        }
    }

    [HarmonyPatch(typeof(CustomNetworkConnection), MethodType.Constructor, typeof(ushort), typeof(string), typeof(bool))]
    internal static class FrpTransport
    {
        static void Prefix(ref ushort __0, string __1, bool __2, out JoinAttempt __state)
        {
            __state = null;
            var attempt = FrpPort.Current;
            if (__2 || attempt == null || !attempt.Matches(__1, Time.realtimeSinceStartup)) return;
            __state = attempt;
            __0 = attempt.Port;
        }

        static void Postfix(CustomNetworkConnection __instance, JoinAttempt __state)
        {
            if (__state == null) return;
            __state.Transport = __instance.Pointer;
            Plugin.LogSource.LogInfo($"KingdomFrp client transport: {__state.Address}:{__state.Port}/udp");
        }
    }

    public sealed class RoomMenu : MonoBehaviour
    {
        internal const ushort DefaultPort = 37200;
        public RoomMenu(IntPtr ptr) : base(ptr) { }

        Menu menu;
        RoomPanel panel;
        CustomNetworkConnection listener;
        IntPtr hostRouter;
        JoinAttempt joining;
        float nextCheck;
        Task<IPAddress[]> lookup;
        float lookupUntil;
        ushort lookupPort;
        ushort listeningPort;
        string notice = "";

        Process forwarder;
        RelayStatus relayStatus;
        string sessionConfig;
        readonly string profileFile = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "KingdomFrp", "host.json");

        [HideFromIl2Cpp]
        void StartForwarder()
        {
            var dir = Path.Combine(Paths.GameRootPath, "KingdomFrp");
            var config = Path.Combine(dir, "frpc.toml");
            string proxy;
            // Explicit TOML wins; do not silently replace its target or its public port.
            if (File.Exists(config))
            {
                proxy = RelayConfig.CheckTomlLocalPort(File.ReadAllText(config), listeningPort);
            }
            else if (File.Exists(profileFile))
            {
                var json = RelayConfig.RetargetLegacy(File.ReadAllText(profileFile), listeningPort, out proxy);
                sessionConfig = Path.Combine(Path.GetDirectoryName(profileFile), "room-" + Guid.NewGuid() + ".json");
                File.WriteAllText(sessionConfig, json);
                config = sessionConfig;
            }
            else
            {
                relayStatus = null;
                return;
            }

            var start = new ProcessStartInfo
            {
                FileName = Path.Combine(dir, "frp", "frpc.exe"),
                WorkingDirectory = dir,
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            };
            start.ArgumentList.Add("-c");
            start.ArgumentList.Add(config);
            var output = new RelayStatus(proxy);
            relayStatus = output;
            var process = new Process { StartInfo = start };
            forwarder = process;
            process.OutputDataReceived += (_, e) => output.Observe(e.Data);
            process.ErrorDataReceived += (_, e) => output.Observe(e.Data);
            if (!process.Start()) throw new InvalidOperationException("未能启动 frpc。");
            process.BeginOutputReadLine();
            process.BeginErrorReadLine();
        }

        void StopForwarder()
        {
            var process = forwarder;
            forwarder = null;
            try
            {
                if (process != null && !process.HasExited)
                {
                    process.Kill();
                    if (!process.WaitForExit(1000))
                        Plugin.LogSource.LogWarning("Timed out waiting for frpc to stop.");
                }
            }
            catch (Exception e) { Plugin.LogSource.LogWarning("Could not stop frpc: " + e.GetType().Name); }
            finally
            {
                process?.Dispose();
                var config = sessionConfig;
                sessionConfig = null;
                if (config != null)
                {
                    try { File.Delete(config); }
                    catch (Exception e) { Plugin.LogSource.LogWarning("Could not remove temporary FRP config: " + e.GetType().Name); }
                }
            }
        }

        void OnApplicationQuit() => StopForwarder();

        void OnDestroy()
        {
            StopForwarder();
            EndJoin();
            DropLookup();
            if (panel != null && panel.Root) panel.Root.SetActive(false);
        }

        void Update()
        {
            if (Time.realtimeSinceStartup < nextCheck) return;
            nextCheck = Time.realtimeSinceStartup + .2f;
            Run(Tick);
        }

        void Tick()
        {
            var router = NetworkBigBoss.UNetRouter;
            if (listener != null)
            {
                if (!OwnsHost(router))
                {
                    StopForwarder();
                    listener = null;
                    hostRouter = IntPtr.Zero;
                    notice = "房间已关闭。";
                }
                else if (forwarder != null && forwarder.HasExited)
                {
                    relayStatus?.Failed();
                    StopForwarder();
                    Plugin.LogSource.LogWarning("frpc exited; LAN room remains open.");
                }
            }

            if (lookup != null) FinishLookup();
            if (joining != null) WatchJoin(router, Time.realtimeSinceStartup);

            bool active = listener != null || joining != null;
            if (!Menu.IsMenuShown) { HidePanel(); return; }
            if (!menu) menu = UnityEngine.Object.FindObjectOfType<Menu>();
            // Keep room actions reachable from the pause menu, including after the native
            // Connect action closes its networking submenu.
            bool visible = menu && (active || lookup != null || menu.IsNetworkingPanelOpen());
            if (visible && panel == null)
            {
                var input = menu.rootNetConnectUI_ConnectIP;
                if (!input || !input.textComponent) return;
                panel = new RoomPanel(transform, input.textComponent.font,
                    () => Run(Confirm), CancelForm, () => Run(EndSession));
            }
            if (panel == null) return;
            if (!visible) { HidePanel(); return; }
            if (!panel.Root.activeSelf) panel.Root.SetActive(true);

            if (listener != null)
            {
                var status = "本地 UDP：" + listeningPort;
                status += "\n" + (relayStatus == null ? "未找到 FRP 配置；当前只监听本地 UDP。"
                    : relayStatus.State == RelayState.Ready ? "FRP 已注册代理；朋友请填公网映射端口。"
                    : relayStatus.State == RelayState.Failed ? "FRP 未就绪；请检查房主端转发配置和服务端。"
                    : "FRP 正在注册代理…");
                if (!string.IsNullOrEmpty(notice)) status += "\n" + notice;
                panel.ShowSession("关闭房间", status, true);
            }
            else if (joining != null)
            {
                panel.ShowSession(joining.Cancelled ? "正在取消" : joining.TransportActive ? "离开联机" : "取消加入",
                    joining.Cancelled ? "正在结束加入请求…" :
                    (joining.TransportActive ? "联机目标：" : "正在加入：") + joining.Address + ":" + joining.Port,
                    !joining.Cancelled);
            }
            else
            {
                bool busy = !router || router.isClient || router.host_hasClientConnected || lookup != null;
                panel.ShowIdle(!busy, notice);
            }
        }

        bool OwnsHost(UNetRouter router) =>
            router && router.Pointer == hostRouter && router.isHost && router.connection?.Pointer == listener?.Pointer;

        void Confirm()
        {
            if (panel.Hosting) Host();
            else if (panel.Joining) Join();
        }

        void CancelForm()
        {
            DropLookup();
            notice = "";
            panel.ResetView();
        }

        void DropLookup()
        {
            var task = lookup;
            lookup = null;
            // DNS cannot always be cancelled by the runtime. Observe abandoned failures
            // without letting a late result start another session.
            if (task != null)
                _ = task.ContinueWith(t => { _ = t.Exception; },
                    CancellationToken.None, TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously,
                    TaskScheduler.Default);
        }

        void HidePanel()
        {
            if (panel == null || !panel.Root.activeSelf) return;
            if (listener == null && joining == null) CancelForm();
            panel.Root.SetActive(false);
        }

        [HideFromIl2Cpp]
        void Run(Action action)
        {
            try { action(); }
            catch (Exception e)
            {
                Plugin.LogSource.LogError(e);
                notice = "操作失败：" + e.GetBaseException().Message;
                if (panel != null) panel.SetStatus(notice);
            }
        }

        void Host()
        {
            var router = NetworkBigBoss.UNetRouter;
            var boss = NetworkBigBoss.Instance;
            if (!router || !boss || router.isClient || router.host_hasClientConnected || joining != null || lookup != null || listener != null) return;

            var port = Endpoint.Port(panel.LocalPort.text);
            if (!boss.joinAvailable)
            {
                notice = "当前场景暂不可加入，请进入岛屿后再试。";
                return;
            }

            var socket = new CustomNetworkConnection(port, "0.0.0.0", true);
            bool attached = false;
            try
            {
                if (!socket.IsCreated || !socket._driver.Listening)
                    throw new InvalidOperationException($"无法监听 UDP {port}，请检查端口占用。");
                if (router.isHost || router.connection != null) router.Disconnect(null, true);
                router.connection = socket.Cast<INetworkConnection>();
                attached = true;
                router.intendedDisconnect = false;
                router.isHost = true;
                boss.Server_OnStart();
                listeningPort = port;
                listener = socket;
                hostRouter = router.Pointer;
                relayStatus = null;
                notice = "";
                try { StartForwarder(); }
                catch (Exception e)
                {
                    StopForwarder();
                    (relayStatus ??= new RelayStatus()).Failed();
                    // Configuration and FRP logs can contain authentication tokens.
                    Plugin.LogSource.LogWarning("FRP startup failed: " + e.GetType().Name);
                    if (e is FormatException) notice = e.Message;
                }
                Plugin.LogSource.LogInfo($"KingdomFrp host listening on 0.0.0.0:{port}/udp");
                panel.ShowSession("关闭房间", $"本地 UDP：{port}", true);
            }
            catch
            {
                StopForwarder();
                listener = null;
                hostRouter = IntPtr.Zero;
                if (attached) router.Disconnect(null, true);
                else if (socket.IsCreated) socket.Dispose();
                throw;
            }
        }

        void Join()
        {
            var router = NetworkBigBoss.UNetRouter;
            if (joining != null || lookup != null || listener != null || !menu || !menu.IsNetworkingPanelOpen() ||
                !router || router.isClient || router.host_hasClientConnected) return;

            var address = panel.Address.text.Trim();
            if (!Endpoint.ValidServer(address)) throw new FormatException("请输入有效的 IPv4 地址或域名。");
            var port = Endpoint.Port(panel.Port.text);
            panel.RememberJoin(address, port);
            if (IPAddress.TryParse(address, out var ip))
            {
                Connect(ip, port);
                return;
            }
            lookupPort = port;
            lookupUntil = Time.realtimeSinceStartup + 10;
            lookup = Dns.GetHostAddressesAsync(address);
            notice = "正在解析服务器地址…";
        }

        void FinishLookup()
        {
            if (!menu || !menu.IsNetworkingPanelOpen() || Time.realtimeSinceStartup >= lookupUntil)
            {
                DropLookup();
                notice = "地址解析已取消或超时，可以重试。";
                return;
            }
            if (!lookup.IsCompleted) return;
            var result = lookup;
            lookup = null;
            var ip = Array.Find(result.GetAwaiter().GetResult(), a => a.AddressFamily == AddressFamily.InterNetwork);
            if (ip == null) throw new FormatException("该域名没有 IPv4 地址。");
            Connect(ip, lookupPort);
        }

        [HideFromIl2Cpp]
        void Connect(IPAddress ip, ushort port)
        {
            var router = NetworkBigBoss.UNetRouter;
            if (!router || router.isClient || router.host_hasClientConnected) return;
            var attempt = new JoinAttempt(ip.ToString(), port, Time.realtimeSinceStartup + 45,
                router.Pointer, router.connection?.Pointer ?? IntPtr.Zero);
            joining = FrpPort.Current = attempt;
            try
            {
                menu.rootNetConnectUI_ConnectIP.text = attempt.Address;
                menu.OnButtonDirectConnect();
                panel.ShowSession("取消加入", "正在加入：" + attempt.Address + ":" + attempt.Port, true);
            }
            catch
            {
                // If native dispatch already happened, keep the attempt owned until the
                // next update can safely unwind the resulting connection.
                attempt.Cancelled = true;
                throw;
            }
        }

        [HideFromIl2Cpp]
        void WatchJoin(UNetRouter router, float now)
        {
            var attempt = joining;
            var pointer = router ? router.Pointer : IntPtr.Zero;
            var transport = router ? router.connection?.Pointer ?? IntPtr.Zero : IntPtr.Zero;
            var owned = attempt.Owns(pointer, transport, router && router.isClient);
            if (owned)
            {
                attempt.Transport = transport;
                attempt.TransportActive = true;
                if (!attempt.Cancelled) return;
                router.intendedDisconnect = true;
                router.Disconnect(null, true);
                EndJoin();
                notice = "已取消加入。";
                return;
            }
            if (attempt.TransportActive || now >= attempt.Until)
            {
                EndJoin();
                notice = attempt.Cancelled ? "已取消加入。" : attempt.TransportActive ? "联机已结束。" :
                    "加入未建立。请检查对方游戏版本、UDP 防火墙和 FRP 公网端口。";
            }
        }

        void EndJoin()
        {
            if (FrpPort.Current == joining) FrpPort.Current = null;
            joining = null;
        }

        void EndSession()
        {
            var router = NetworkBigBoss.UNetRouter;
            if (listener != null)
            {
                try
                {
                    if (OwnsHost(router))
                    {
                        router.intendedDisconnect = true;
                        router.Disconnect(null, true);
                    }
                }
                finally { StopForwarder(); }
                listener = null;
                hostRouter = IntPtr.Zero;
                notice = "房间已关闭。";
            }
            else if (joining != null)
            {
                var attempt = joining;
                var owned = router && attempt.Owns(router.Pointer, router.connection?.Pointer ?? IntPtr.Zero, router.isClient);
                if (owned)
                {
                    router.intendedDisconnect = true;
                    router.Disconnect(null, true);
                    EndJoin();
                    notice = "已离开联机。";
                }
                else
                {
                    // Guard a coroutine that has not created the transport yet; if it
                    // dispatches late, WatchJoin disconnects only the owned connection.
                    attempt.Cancelled = true;
                }
            }
            if (listener == null && joining == null) panel.ResetView();
        }
    }
}
