using System;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;
using Il2CppInterop.Runtime;

namespace KingdomFrp
{
    // This canvas is only active while the game's networking menu is open.
    internal sealed class RoomPanel
    {
        const string LastAddress = "KingdomFrp.LastJoinAddress";
        const string LastPort = "KingdomFrp.LastJoinPort";
        internal readonly GameObject Root;
        internal readonly InputField Address, Port, LocalPort;
        internal readonly Button Host, Join, Confirm;
        readonly RectTransform choices, actions, session;
        readonly Text sessionTitle;
        readonly Button sessionButton;
        bool inSession;
        readonly Text status;
        readonly RectTransform fields, hostFields, panel;
        readonly Font font;

        internal RoomPanel(Transform parent, Font menuFont, Action confirm, Action cancel, Action endSession)
        {
            font = menuFont;
            Root = new GameObject("Kingdom FRP", Il2CppType.Of<RectTransform>());
            Root.transform.SetParent(parent, false);
            var canvas = Root.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 31000;
            var scaler = Root.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1280, 720);
            scaler.matchWidthOrHeight = 0.5f;
            Root.AddComponent<GraphicRaycaster>();

            panel = Rect(Root.transform, "Room", 0, 0, 300, 208);
            panel.anchorMin = panel.anchorMax = panel.pivot = new Vector2(1, 1);
            panel.anchoredPosition = new Vector2(-12, -12);
            panel.gameObject.AddComponent<Image>().color = new Color(.09f, .12f, .15f, .98f);
            choices = Rect(panel, "Choices", 0, 0, 300, 52);
            Host = ButtonAt(choices, "建房", 12, 10, ShowHost);
            Join = ButtonAt(choices, "加入", 153, 10, ShowJoin);
            actions = Rect(panel, "Form actions", 0, 76, 300, 44);
            Confirm = ButtonAt(actions, "确认", 12, 0, confirm);
            ButtonAt(actions, "取消", 153, 0, cancel);
            session = Rect(panel, "Session actions", 0, 0, 300, 52);
            sessionButton = ButtonAt(session, "关闭房间", 12, 10, endSession, out sessionTitle);
            fields = Rect(panel, "Join details", 12, 8, 276, 62);
            Label(fields, "IP", 0, 0, 180, 24, 15);
            Label(fields, "端口", 191, 0, 85, 24, 15);
            Address = Input(fields, "IP", 0, 25, 182, 253);
            Port = Input(fields, "Port", 191, 25, 85, 5);
            Port.contentType = InputField.ContentType.IntegerNumber;
            hostFields = Rect(panel, "Host details", 12, 8, 276, 62);
            Label(hostFields, "本地端口 (UDP)", 0, 0, 276, 24, 15);
            LocalPort = Input(hostFields, "Local port", 0, 25, 276, 5);
            LocalPort.contentType = InputField.ContentType.IntegerNumber;
            LocalPort.text = RoomMenu.DefaultPort.ToString();
            status = Label(panel, "", 12, 0, 276, 95, 15);
            status.alignment = TextAnchor.UpperLeft;
            ResetView();
        }

        internal bool Joining => fields.gameObject.activeSelf;
        internal bool Hosting => hostFields.gameObject.activeSelf;

        internal void ResetView()
        {
            inSession = false;
            fields.gameObject.SetActive(false);
            hostFields.gameObject.SetActive(false);
            SetStatus("");
        }

        internal void ShowHost()
        {
            fields.gameObject.SetActive(false);
            hostFields.gameObject.SetActive(true);
            SetStatus("");
            LocalPort.ActivateInputField();
        }

        internal void ShowJoin()
        {
            Address.text = PlayerPrefs.GetString(LastAddress, string.Empty);
            Port.text = PlayerPrefs.GetString(LastPort, string.Empty);
            hostFields.gameObject.SetActive(false);
            fields.gameObject.SetActive(true);
            SetStatus("");
            Address.ActivateInputField();
        }

        internal void RememberJoin(string address, ushort port)
        {
            try
            {
                PlayerPrefs.SetString(LastAddress, address);
                PlayerPrefs.SetString(LastPort, port.ToString(System.Globalization.CultureInfo.InvariantCulture));
                PlayerPrefs.Save();
            }
            catch (Exception e)
            {
                Plugin.LogSource.LogWarning("无法保存上次连接的地址：" + e.Message);
            }
        }

        internal void ShowIdle(bool enabled, string message)
        {
            if (inSession) ResetView();
            Host.interactable = Join.interactable = Confirm.interactable = enabled;
            SetStatus(message);
        }

        internal void ShowSession(string title, string message, bool enabled)
        {
            if (!inSession)
            {
                fields.gameObject.SetActive(false);
                hostFields.gameObject.SetActive(false);
                inSession = true;
            }
            sessionTitle.text = title;
            sessionButton.interactable = enabled;
            SetStatus(message);
        }

        internal void SetStatus(string value)
        {
            bool editing = Joining || Hosting;
            choices.gameObject.SetActive(!inSession && !editing);
            actions.gameObject.SetActive(!inSession && editing);
            session.gameObject.SetActive(inSession);
            var y = editing ? 116 : 50;
            status.text = value;
            status.rectTransform.anchoredPosition = new Vector2(12, -y);
            panel.sizeDelta = new Vector2(300, y + (value.Length == 0 ? 6 : inSession ? 100 : 54));
        }

        InputField Input(Transform parent, string name, int x, int y, int width, int limit)
        {
            var r = Rect(parent, name, x, y, width, 36);
            var bg = r.gameObject.AddComponent<Image>();
            bg.color = new Color(.22f, .26f, .28f);
            var input = r.gameObject.AddComponent<InputField>();
            input.targetGraphic = bg;
            input.textComponent = Label(r, "", 6, 0, width - 12, 36, 16);
            input.lineType = InputField.LineType.SingleLine;
            input.characterLimit = limit;
            return input;
        }
        static RectTransform Rect(Transform parent, string name, float x, float y, float width, float height)
        {
            var go = new GameObject(name, Il2CppType.Of<RectTransform>());
            var r = go.GetComponent<RectTransform>();
            r.SetParent(parent, false);
            r.anchorMin = r.anchorMax = r.pivot = new Vector2(0, 1);
            r.sizeDelta = new Vector2(width, height);
            r.anchoredPosition = new Vector2(x, -y);
            return r;
        }

        Text Label(Transform parent, string value, int x, int y, int w, int h, int size)
        {
            var text = Rect(parent, "Label", x, y, w, h).gameObject.AddComponent<Text>();
            text.font = font;
            text.fontSize = size;
            text.color = Color.white;
            text.alignment = TextAnchor.MiddleLeft;
            text.raycastTarget = false;
            text.text = value;
            return text;
        }

        Button ButtonAt(Transform group, string title, int x, int y, Action action) =>
            ButtonAt(group, title, x, y, action, out _);

        Button ButtonAt(Transform group, string title, int x, int y, Action action, out Text label)
        {
            var r = Rect(group, title, x, y, 135, 36);
            var bg = r.gameObject.AddComponent<Image>();
            bg.color = new Color(.23f, .38f, .39f);
            var button = r.gameObject.AddComponent<Button>();
            button.targetGraphic = bg;
            label = Label(r, title, 0, 0, 135, 36, 17);
            label.alignment = TextAnchor.MiddleCenter;
            button.onClick.AddListener((UnityAction)action);
            return button;
        }
    }
}

