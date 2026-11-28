using System;
using System.Net;
using System.Net.Sockets;
using System.Threading.Tasks;
using System.IO;
using BepInEx;
using BepInEx.Unity.IL2CPP;
using BepInEx.Logging;
using HarmonyLib;
using UnityEngine;

namespace KingdomFrp
{
    [BepInPlugin("kingdom.frp.direct", "Kingdom FRP", "0.3.1")]
    public sealed class Plugin : BasePlugin
    {
        internal static ManualLogSource LogSource;
        public override void Load()
        {
            LogSource = Log;
            var build = File.ReadAllLines(Path.Combine(Paths.GameRootPath, "BuildInfo.txt"));
            if (Array.IndexOf(build, "Revision: 23537") < 0)
            {
                Log.LogWarning("FRP plugin requires game revision 23537.");
                return;
            }
            new Harmony("kingdom.frp.direct").PatchAll(typeof(Plugin).Assembly);
            AddComponent<RoomMenu>();
            Log.LogInfo("FRP menu loaded");
        }
    }

    [HarmonyPatch(typeof(UNetRouter), nameof(UNetRouter.ConnectToIP), typeof(string), typeof(int))]
    internal static class FrpPort
    {
        internal static string Address;
        internal static int Port;
        internal static float Until;
        static void Prefix(string __0, ref int __1)
        {
            if (Address != __0 || Time.realtimeSinceStartup > Until) return;
            __1 = Port;
            Address = null;
            Plugin.LogSource.LogInfo($"Joining FRP endpoint {__0}:{__1}/udp");
        }
    }

    public sealed class RoomMenu : MonoBehaviour
    {
        internal const ushort DefaultPort = 37200;
        ushort listeningPort;
        public RoomMenu(IntPtr ptr) : base(ptr) { }
        Menu menu;
        RoomPanel panel;
        CustomNetworkConnection listener;
        float nextCheck;
        bool pending;
        System.Diagnostics.Process forwarder;


        string sessionConfig;
        readonly string profileFile = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "KingdomFrp", "host.json");
        Task<IPAddress[]> lookup;
        float lookupUntil;
        ushort lookupPort;

        void StartForwarder()
        {
            var dir = Path.Combine(Paths.GameRootPath, "KingdomFrp");
            var config = Path.Combine(dir, "frpc.toml");

            if (File.Exists(profileFile))
            {
                var profile = System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(profileFile));
                if (profile["serverAddr"] == null) return;
                config = profileFile;
                // Settings saved by 0.2 contain one UDP proxy. Retarget that proxy for this session.
                var proxy = profile["proxies"][0];
                if ((int)proxy["localPort"] != listeningPort)
                {
                    proxy["localPort"] = (int)listeningPort;
                    sessionConfig = Path.Combine(Path.GetDirectoryName(profileFile), Guid.NewGuid() + ".json");
                    File.WriteAllText(sessionConfig, profile.ToJsonString());
                    config = sessionConfig;
                }
            }
            if (!File.Exists(config)) return;
            var start = new System.Diagnostics.ProcessStartInfo {
                FileName = Path.Combine(dir, "frp", "frpc.exe"),
                WorkingDirectory = dir,

                UseShellExecute = false,
                CreateNoWindow = true
            };
            start.ArgumentList.Add("-c");
            start.ArgumentList.Add(config);
            forwarder = System.Diagnostics.Process.Start(start);

        }

        void StopForwarder()
        {
            try { if (forwarder != null && !forwarder.HasExited) { forwarder.Kill(); forwarder.WaitForExit(1000); } }
            catch (InvalidOperationException) { }
            finally
            {
                forwarder?.Dispose();
                forwarder = null;
                if (sessionConfig != null)
                {
                    try { File.Delete(sessionConfig); }
                    catch (IOException e) { Plugin.LogSource.LogWarning(e.Message); }
                    sessionConfig = null;
                }
            }
        }

        void OnApplicationQuit() => StopForwarder();

        void Update()
        {
            if (Time.realtimeSinceStartup < nextCheck) return;
            nextCheck = Time.realtimeSinceStartup + .2f;
            if (lookup != null) Run(FinishLookup);
            if (pending && (FrpPort.Address == null || Time.realtimeSinceStartup > FrpPort.Until))
            {
                pending = false;
                if (FrpPort.Address != null && panel != null)
                    panel.SetStatus("加入请求已超时，请重新打开联机菜单。");
                FrpPort.Address = null;
            }
            if (listener != null)
            {
                var active = NetworkBigBoss.UNetRouter;
                if (!active || !active.isHost || active.connection?.Pointer != listener.Pointer)
                {
                    StopForwarder();
                    listener = null;
                    if (panel != null) panel.SetStatus("房间已关闭。");
                }
                else if (forwarder != null && forwarder.HasExited)
                {
                    Plugin.LogSource.LogWarning("Saved FRP forwarder exited. The UDP room is still listening.");
                    StopForwarder();
                }
            }
            if (!Menu.IsMenuShown)
            {
                HidePanel();
                return;
            }
            if (!menu) menu = UnityEngine.Object.FindObjectOfType<Menu>();
            bool visible = menu && menu.IsNetworkingPanelOpen();
            if (visible && panel == null)
            {
                var input = menu.rootNetConnectUI_ConnectIP;
                if (!input || !input.textComponent) return;
                panel = new RoomPanel(transform, input.textComponent.font,
                    () => Run(Confirm), Cancel);
            }
            if (panel == null) return;
            if (!visible) { HidePanel(); return; }
            if (!panel.Root.activeSelf) panel.Root.SetActive(true);
            var router = NetworkBigBoss.UNetRouter;
            bool mine = listener != null && router && router.isHost &&
                        router.connection?.Pointer == listener.Pointer;

            bool busy = !router || router.isClient || router.host_hasClientConnected || pending || lookup != null;
            panel.Host.interactable = panel.Join.interactable = panel.Confirm.interactable = !mine && !busy;
            if (mine) panel.SetStatus("端口：" + listeningPort + " (UDP)");
        }

        void Confirm()
        {
            if (panel.Hosting) Host();
            else if (panel.Joining) Join();
        }

        void Cancel()
        {
            lookup = null;
            panel.ResetView();
        }

        void HidePanel()
        {
            if (panel == null || !panel.Root.activeSelf) return;
            Cancel();
            panel.Root.SetActive(false);
        }

        [Il2CppInterop.Runtime.Attributes.HideFromIl2Cpp]
        void Run(Action action)
        {
            try { action(); }
            catch (Exception e)
            {
                FrpPort.Address = null;
                pending = false;
                Plugin.LogSource.LogError(e);
                panel.SetStatus("操作失败：" + e.GetBaseException().Message);
            }
        }

        void Host()
        {
            var router = NetworkBigBoss.UNetRouter;
            var boss = NetworkBigBoss.Instance;
            if (!router || !boss || router.isClient || router.host_hasClientConnected || pending || listener != null) return;

            var port = Endpoint.Port(panel.LocalPort.text);
            if (!boss.joinAvailable)
            {
                panel.SetStatus("当前场景暂不可加入，请进入岛屿后再试。");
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
                panel.ResetView();
                panel.SetStatus("端口：" + listeningPort + " (UDP)");
                // An existing relay profile is optional. A failed relay must not tear down the room.
                try { StartForwarder(); }
                catch (Exception e) { StopForwarder(); Plugin.LogSource.LogWarning("FRP forwarder: " + e.Message); }
                Plugin.LogSource.LogInfo($"FRP host listening on 0.0.0.0:{port}/udp");
            }
            catch
            {
                StopForwarder();
                if (attached) router.Disconnect(null, true);
                else if (socket.IsCreated) socket.Dispose();
                throw;
            }
        }

        void Join()
        {
            if (pending || lookup != null || listener != null || !menu.IsNetworkingPanelOpen()) return;

            var address = panel.Address.text.Trim();
            if (!Endpoint.ValidServer(address)) throw new FormatException("请输入有效的 IP 地址。");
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
            panel.SetStatus("正在解析服务器地址…");
        }

        void FinishLookup()
        {
            if (!menu || !menu.IsNetworkingPanelOpen() || Time.realtimeSinceStartup > lookupUntil)
            {
                lookup = null;
                panel.SetStatus("地址解析已取消或超时，可以重试。");
                return;
            }
            if (!lookup.IsCompleted) return;
            var result = lookup;
            lookup = null;
            var ip = Array.Find(result.GetAwaiter().GetResult(), a => a.AddressFamily == AddressFamily.InterNetwork);
            if (ip == null) throw new FormatException("该域名没有 IPv4 地址。");
            Connect(ip, lookupPort);
        }

        [Il2CppInterop.Runtime.Attributes.HideFromIl2Cpp]
        void Connect(IPAddress ip, ushort port)
        {
            FrpPort.Port = port;
            FrpPort.Address = ip.ToString();
            FrpPort.Until = Time.realtimeSinceStartup + 45;
            pending = true;
            // The game's networking coroutine sets up the handshake and campaign transition.
            menu.rootNetConnectUI_ConnectIP.text = FrpPort.Address;
            menu.OnButtonDirectConnect();
            panel.ResetView();
            panel.SetStatus("正在请求加入 " + panel.Address.text);
        }
    }
}
