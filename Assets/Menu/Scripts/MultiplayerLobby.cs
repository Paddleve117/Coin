using System;
using UnityEngine;
using UnityEngine.UI;

namespace Coin.Menu
{
    [RequireComponent(typeof(CanvasGroup))]
    internal sealed class MultiplayerLobby : MonoBehaviour
    {
        private const float TableX = 430f;
        private const float TableWidth = 995f;
        private const float RowTop = 292f;
        private const float RowSpacing = 75f;

        private static readonly Color Ink = new Color32(31, 34, 31, 255);
        private static readonly Color Muted = new Color32(110, 109, 100, 255);
        private static readonly Color Red = new Color32(189, 75, 50, 255);
        private static readonly Color MenuFocus = new Color32(36, 58, 52, 255);
        private static readonly Color PaperWhite = new Color32(248, 245, 235, 255);
        private static readonly Color Surface = new Color32(193, 188, 174, 97);
        private static readonly Color SurfaceHover = new Color32(175, 168, 152, 147);
        private static readonly Color RowFill = new Color32(202, 197, 182, 70);
        private static readonly Color RowHover = new Color32(180, 173, 155, 138);
        private static readonly Color Rule = new Color32(133, 129, 116, 83);
        private static readonly Color LobbyGreen = new Color32(91, 158, 79, 255);

        private static readonly Room[] SampleRooms =
        {
            new("测试房间 A", "大厅中", "1 / 2", 23, true, LobbyGreen),
            new("杭州联机测试", "对局中", "2 / 2", 78, false, Red),
            new("CoinFall Dev Room", "大厅中", "3 / 8", 35, false, LobbyGreen),
            new("房主：Shop III", "可观战", "2 / 8", 62, true, new Color32(143, 143, 135, 255))
        };

        [SerializeField] private Font bodyFont;
        [SerializeField] private Font boldFont;
        [SerializeField] private Font displayFont;
        [SerializeField] private Sprite roundedPanel;
        [SerializeField] private Sprite menuArrow;

        private readonly Button[] rows = new Button[SampleRooms.Length];
        private Text serverCount;
        private Text emptyList;
        private Text feedback;
        private InputField search;
        private string selectedRoom;
        private float feedbackUntil;

        internal Button FirstOption { get; private set; }
        internal Button Back { get; private set; }

        internal void Build()
        {
            RectTransform page = (RectTransform)transform;
            BuildSidebar(page);
            BuildSearchBar(page);
            BuildRoomList(page);
            BuildActions(page);
            ResetView();
        }

        internal void ResetView()
        {
            selectedRoom = null;
            search.SetTextWithoutNotify(string.Empty);
            FilterRooms(string.Empty);
            feedback.text = string.Empty;
            feedbackUntil = 0f;
        }

        private void BuildSidebar(RectTransform page)
        {
            var kicker = Label(page, "Kicker", "A  G A M E  O F  M O M E N T U M .", 21, Muted,
                new Rect(68, 38, 355, 44));
            kicker.rectTransform.localScale = new Vector3(1.12f, 1, 1);
            var title = Label(page, "Title First Line", "SERVER", 73, Ink,
                new Rect(65, 115, 366, 83), displayFont);
            title.rectTransform.localScale = new Vector3(0.94f, 1, 1);
            title = Label(page, "Title Second Line", "BROWSER.", 73, Ink,
                new Rect(65, 186, 380, 83), displayFont);
            title.rectTransform.localScale = new Vector3(0.94f, 1, 1);
            Panel(page, "Red Accent", new Rect(68, 297, 50, 8), Red);
            Label(page, "Build Caption", "D E V E L O P M E N T  B U I L D  /  0 . 1", 18, Muted,
                new Rect(68, 756, 345, 41));

            var sidebar = Place(page, "Sidebar", new Rect(45, 355, 350, 125));
            var navigation = sidebar.gameObject.AddComponent<MenuNavigation>();
            FirstOption = SidebarOption(sidebar, navigation, "LAN", "局域网 / LAN", 0, Muted);
            FirstOption.onClick.AddListener(() => ShowFeedback("模拟：正在浏览局域网房间"));
            Back = SidebarOption(sidebar, navigation, "Back", "返回", 65, Ink);
        }

        private Button SidebarOption(RectTransform parent, MenuNavigation navigation,
            string name, string caption, int top, Color textColor)
        {
            const float width = 322f;
            const float height = 49f;
            var button = HitTarget(parent, name, new Rect(0, top, width, height));
            var root = (RectTransform)button.transform;
            var highlight = Panel(root, "Highlight", new Rect(0, 0, width, height), MenuFocus, roundedPanel);
            highlight.rectTransform.pivot = new Vector2(0.5f, 0.5f);
            highlight.rectTransform.anchoredPosition = new Vector2(width * 0.5f, -height * 0.5f);
            var label = Label(root, "Label", caption, 24, textColor, new Rect(23, 0, 246, height));
            var arrow = Panel(root, "Arrow", new Rect(width - 32, 17, 15, 15), PaperWhite, menuArrow);
            button.gameObject.AddComponent<MenuOption>()
                .Configure(navigation, highlight, arrow, label, boldFont, textColor, PaperWhite);
            return button;
        }

        private void BuildSearchBar(RectTransform page)
        {
            serverCount = Label(page, "Server Count", string.Empty, 21, Muted, new Rect(445, 143, 229, 41));
            serverCount.supportRichText = true;
            var refresh = AnimatedButton(page, "Refresh", new Rect(677, 143, 139, 41), Surface, SurfaceHover);
            Label(refresh.visual, "Label", "刷新", 21, Ink, new Rect(69, 0, 59, 41));
            LobbyIcon.Draw(Place(refresh.visual, "Refresh Icon", new Rect(26, 9, 23, 23)),
                LobbyIcon.Shape.Refresh, Muted);
            refresh.button.onClick.AddListener(() =>
            {
                FilterRooms(search.text);
                ShowFeedback("模拟：已刷新本地房间列表");
            });
            Panel(page, "Search Divider", new Rect(857, 150, 1, 26), Rule);

            var searchBackground = Panel(page, "Search", new Rect(897, 143, 365, 41), Surface, roundedPanel);
            searchBackground.pixelsPerUnitMultiplier = 0.65f;
            searchBackground.raycastTarget = true;
            LobbyIcon.Draw(Place(searchBackground.rectTransform, "Search Icon", new Rect(15, 9, 24, 24)),
                LobbyIcon.Shape.Search, Muted);
            var searchArea = new Rect(50, 0, 304, 41);
            var value = Label(searchBackground.rectTransform, "Value", string.Empty, 20, Ink, searchArea);
            var prompt = Label(searchBackground.rectTransform, "Placeholder", "搜索服务器名称…", 20,
                new Color32(116, 115, 107, 255), searchArea);
            search = searchBackground.gameObject.AddComponent<InputField>();
            search.targetGraphic = searchBackground;
            search.textComponent = value;
            search.placeholder = prompt;
            search.lineType = InputField.LineType.SingleLine;
            search.characterLimit = 64;
            search.onValueChanged.AddListener(FilterRooms);
        }

        private void BuildRoomList(RectTransform page)
        {
            Label(page, "Name Header", "名称", 21, Muted, new Rect(464, 221, 200, 44));
            Label(page, "Status Header", "状态", 21, Muted, new Rect(838, 221, 122, 44));
            Label(page, "Players Header", "人数", 21, Muted, new Rect(1022, 221, 96, 44));
            Label(page, "Ping Header", "延迟", 21, Muted, new Rect(1156, 221, 95, 44));
            Panel(page, "Header Rule", new Rect(TableX, 268, TableWidth, 1.5f), Rule);
            Panel(page, "Footer Rule", new Rect(TableX, 643, TableWidth, 1.5f), Rule);

            for (int i = 0; i < SampleRooms.Length; i++)
            {
                Room room = SampleRooms[i];
                var row = AnimatedButton(page, $"Room {i + 1}", new Rect(TableX, RowTop + i * RowSpacing,
                    TableWidth, 61), RowFill, RowHover, 1.015f);
                rows[i] = row.button;
                if (room.Locked)
                    LobbyIcon.Draw(Place(row.visual, "Lock", new Rect(25, 19, 22, 23)), LobbyIcon.Shape.Lock, Muted);

                Label(row.visual, "Name", room.Name, 25, Ink, new Rect(69, 0, 321, 61), boldFont);
                LobbyIcon.Draw(Place(row.visual, "Status Dot", new Rect(389, 24, 13, 13)),
                    LobbyIcon.Shape.Dot, room.StatusColor);
                Label(row.visual, "Status", room.Status, 21, Muted, new Rect(414, 0, 136, 61));
                Label(row.visual, "Players", room.Players, 22, Ink, new Rect(595, 0, 104, 61));
                Label(row.visual, "Ping", $"{room.Ping}ms", 22, Ink, new Rect(728, 0, 123, 61));
                Label(row.visual, "Join", "加入", 21, Red, new Rect(904, 0, 50, 61));
                LobbyIcon.Draw(Place(row.visual, "Join Arrow", new Rect(951, 23, 15, 15)),
                    LobbyIcon.Shape.Chevron, Red);
                row.button.onClick.AddListener(() =>
                {
                    selectedRoom = room.Name;
                    ShowFeedback($"模拟：已点击加入 {room.Name}");
                });
            }

            emptyList = Label(page, "Empty List", "未找到匹配的房间", 21, Muted, new Rect(464, 305, 400, 35));
            feedback = Label(page, "Feedback", string.Empty, 19, Muted, new Rect(451, 597, 895, 36));
        }

        private void BuildActions(RectTransform page)
        {
            var join = ActionButton(page, "Join Server", "加入服务器", new Rect(677, 689, 261, 63), true);
            join.onClick.AddListener(() => ShowFeedback(selectedRoom == null
                ? "模拟：请先选择一个房间"
                : $"模拟：已点击加入 {selectedRoom}"));
            var direct = ActionButton(page, "Direct Connect", "直接连接", new Rect(961, 689, 218, 63));
            direct.onClick.AddListener(() => ShowFeedback("模拟：已点击直接连接"));
            var create = ActionButton(page, "Create Server", "创建服务器", new Rect(1199, 689, 226, 63));
            create.onClick.AddListener(() => ShowFeedback("模拟：已点击创建服务器"));
        }

        private void FilterRooms(string query)
        {
            int matchCount = 0;
            string term = query.Trim();
            for (int i = 0; i < SampleRooms.Length; i++)
            {
                Room room = SampleRooms[i];
                Button row = rows[i];
                bool match = room.Name.IndexOf(term, StringComparison.OrdinalIgnoreCase) >= 0;
                row.gameObject.SetActive(match);
                if (match)
                {
                    var rect = (RectTransform)row.transform;
                    rect.anchoredPosition = new Vector2(TableX, -RowTop - matchCount * RowSpacing);
                    matchCount++;
                }
                else if (selectedRoom == room.Name)
                {
                    selectedRoom = null;
                }
            }

            serverCount.text = $"发现 <color=#222522>{matchCount}</color> 个服务器";
            emptyList.gameObject.SetActive(matchCount == 0);
        }

        private void ShowFeedback(string message)
        {
            feedback.text = message;
            feedbackUntil = Time.unscaledTime + 2.4f;
        }

        private void Update()
        {
            if (feedbackUntil > 0f && Time.unscaledTime >= feedbackUntil)
            {
                feedback.text = string.Empty;
                feedbackUntil = 0f;
            }
        }

        private Button ActionButton(RectTransform parent, string name, string caption, Rect bounds, bool primary = false)
        {
            var control = AnimatedButton(parent, name, bounds, primary ? Red : Surface,
                primary ? new Color32(164, 52, 32, 255) : SurfaceHover);
            Label(control.visual, "Label", caption, 24, primary ? PaperWhite : Ink,
                new Rect(Vector2.zero, bounds.size), boldFont, TextAnchor.MiddleCenter);
            return control.button;
        }

        private (Button button, RectTransform visual) AnimatedButton(RectTransform parent, string name, Rect bounds,
            Color fill, Color hover, float hoverScale = 1.035f)
        {
            var button = HitTarget(parent, name, bounds);
            var visual = Place((RectTransform)button.transform, "Visual", new Rect(Vector2.zero, bounds.size));
            visual.pivot = new Vector2(0.5f, 0.5f);
            visual.anchoredPosition = new Vector2(bounds.width, -bounds.height) * 0.5f;
            var background = Panel(visual, "Background", new Rect(Vector2.zero, bounds.size), fill, roundedPanel);
            background.pixelsPerUnitMultiplier = 0.65f;
            button.gameObject.AddComponent<MenuButtonMotion>().Configure(visual, background, hover, hoverScale);
            return (button, visual);
        }

        private static Button HitTarget(RectTransform parent, string name, Rect bounds)
        {
            // The visual can shrink independently of the stable pointer target.
            var target = Panel(parent, name, bounds, Color.clear);
            target.raycastTarget = true;
            target.canvasRenderer.cullTransparentMesh = false;
            var button = target.gameObject.AddComponent<Button>();
            button.targetGraphic = target;
            button.transition = Selectable.Transition.None;
            return button;
        }

        private static RectTransform Place(RectTransform parent, string name, Rect bounds)
        {
            var rect = (RectTransform)new GameObject(name, typeof(RectTransform)).transform;
            rect.SetParent(parent, false);
            rect.anchorMin = rect.anchorMax = rect.pivot = Vector2.up;
            rect.anchoredPosition = new Vector2(bounds.x, -bounds.y);
            rect.sizeDelta = bounds.size;
            return rect;
        }

        private static Image Panel(RectTransform parent, string name, Rect bounds, Color color, Sprite sprite = null)
        {
            var image = Place(parent, name, bounds).gameObject.AddComponent<Image>();
            image.color = color;
            image.sprite = sprite;
            image.type = sprite != null && sprite.border != Vector4.zero ? Image.Type.Sliced : Image.Type.Simple;
            image.raycastTarget = false;
            return image;
        }

        private Text Label(RectTransform parent, string name, string content, int size, Color color, Rect bounds,
            Font font = null, TextAnchor anchor = TextAnchor.MiddleLeft)
        {
            var label = Place(parent, name, bounds).gameObject.AddComponent<Text>();
            label.font = font != null ? font : bodyFont;
            label.fontSize = size;
            label.color = color;
            label.alignment = anchor;
            label.supportRichText = false;
            label.horizontalOverflow = HorizontalWrapMode.Overflow;
            label.verticalOverflow = VerticalWrapMode.Overflow;
            label.raycastTarget = false;
            label.text = content;
            return label;
        }

        private readonly struct Room
        {
            internal readonly string Name;
            internal readonly string Status;
            internal readonly string Players;
            internal readonly int Ping;
            internal readonly bool Locked;
            internal readonly Color StatusColor;

            internal Room(string name, string status, string players, int ping, bool locked, Color statusColor)
            {
                Name = name;
                Status = status;
                Players = players;
                Ping = ping;
                Locked = locked;
                StatusColor = statusColor;
            }
        }
    }
}
