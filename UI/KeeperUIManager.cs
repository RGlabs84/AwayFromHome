using System;
using System.Linq;
using SharedUI;
using UnityEngine;

namespace AwayFromHome
{
    // The two windows: the ADMIN panel (every Keeper Stone on the server, F7) and the LEASH panel (Shift+E on a stone).
    //
    // 1.0.16: brought up to Let It Grow's menu system (Farming/ScarecrowUI.cs there), on the SAME shared theme it compiles in
    // (libs-Tools/SharedUI/GiltFrameTheme.cs, linked by AwayFromHome.csproj; the old local copy AFHUITheme is gone). From
    // Let It Grow: each panel is a real GUI.Window you drag by any empty part, it opens where you left it (two LOCAL config
    // entries, written once on mouse-up because a ConfigEntry setter rewrites the .cfg), every draw clamps it onto the
    // screen, a body taller than the screen scrolls instead of running off the bottom, controls are laid out by GUILayout
    // (no hand-placed pixel offsets, so a longer language reflows instead of clipping), every control has a floating
    // tooltip, and a vanilla menu opening (pause, inventory, a container) closes them. The window title shrinks to fit a long
    // translation (9L). Nothing here writes a ZDO: every change is a request to the server, which owns the rule.
    public class KeeperUIManager : MonoBehaviour
    {
        private static KeeperUIManager _instance;

        private static readonly Color GoodColour = new Color(0.53f, 0.82f, 0.47f, 1f);
        private static readonly Color BadColour = new Color(0.88f, 0.30f, 0.26f, 1f);

        private bool _isVisible;
        private Vector2 _scroll;

        private float _statusUntil;
        private string _statusText = "";
        private bool _statusOk;

        private const float AdminWidth = 660f, AdminHeight = 500f;
        private Rect _adminRect = new Rect(-1f, -1f, AdminWidth, AdminHeight);
        private const float LeashWidth = 500f;
        private Rect _leashRect = new Rect(-1f, -1f, LeashWidth, 600f);
        private Vector2 _leashScroll;
        private bool _adminDirty, _leashDirty;

        public static void Init()
        {
            if (_instance != null) return;
            GameObject go = new GameObject("AwayFromHome.KeeperUIManager");
            _instance = go.AddComponent<KeeperUIManager>();
            DontDestroyOnLoad(go);
            SiteRegistry.OnReply += OnServerReply;
        }

        private static void OnServerReply()
        {
            if (_instance == null) return;
            _instance._statusText = SiteRegistry.LastReply;
            _instance._statusOk = SiteRegistry.LastReplyOk;
            _instance._statusUntil = Time.unscaledTime + 6f;
        }

        // ---- input-focus reporting (InputFocusPatch reads these) ----
        //
        // THREE DIFFERENT CLAIMS (VikingOS's UIFocus distinction): WantsCursor frees the mouse; BlocksGameInput stands the game
        // down (Player.TakeInput and PlayerController.TakeInput both open with Chat.HasFocus, which InputFocusPatch answers
        // through), so dragging a slider does not also swing the hammer and turn the camera; IsTextInputActive stays false -
        // neither window has a text field, and claiming text focus would jam our own keybind's stand-down gates.
        public static bool BlocksGameInput() =>
            _instance != null && (_instance._isVisible || _instance._leashVisible);

        public static bool IsTextInputActive() => false;

        // Rule 8b: the Esc that closed one of ours must not also open the pause menu (InputFocusPatch.Menu_Show_Prefix).
        private int _escClosedFrame = -10;
        public static bool SwallowsEscape() =>
            _instance != null && (_instance._isVisible || _instance._leashVisible || Time.frameCount - _instance._escClosedFrame <= 1);

        // Rule 11: an action that adds or removes controls (close, apply, remove) is queued in the window callback and run
        // at the start of the next OnGUI, on ANY event (never Repaint-only). Rule 10b: the callback runs after OnGUI returns,
        // so the queue is read at the top of OnGUI, never reset before GUI.Window and read after.
        private Action _queued;
        private void Queue(Action a) => _queued += a;
        public static bool WantsCursor() => _instance != null && (_instance._isVisible || _instance._leashVisible);

        // ---- the leash panel ----
        //
        // HALF-EXTENTS IN HERE, FULL WIDTHS ON THE SCREEN. The pen is stored and enforced as "how far may an animal get from
        // the stone"; players think "a pen twenty metres across", so a box's sliders are full widths, halved at the slider
        // and nowhere else. The outline on the ground is drawn live from these values while the panel is open.
        private bool _leashVisible;
        private ZDOID _leashSite = ZDOID.None;
        private PenShape _penShape = PenShape.Circle;
        private float _penHalfX;
        private float _penHalfZ;
        private float _penYaw;

        public static void ShowLeashPanel(ZDOID site, PenArea current)
        {
            if (_instance == null) return;
            _instance._leashSite = site;
            _instance._penShape = current.Shape;
            _instance._penHalfX = current.HalfX;
            _instance._penHalfZ = current.HalfZ;
            _instance._penYaw = current.Yaw;
            _instance._leashScroll = Vector2.zero;
            _instance._leashRect.x = -1f;           // re-read the saved spot (rule 3)
            _instance.CloseAdmin();                 // rule 10: one window of this mod at a time
            _instance._leashVisible = true;
        }

        public static void HideLeashPanel()
        {
            if (_instance == null) return;
            _instance.SaveLeashPosition();
            _instance._leashVisible = false;
            _instance._leashSite = ZDOID.None;
        }

        /// <summary>The stone whose leash panel is open, so its outline can stay drawn while it is.</summary>
        public static ZDOID LeashPanelSite => _instance != null && _instance._leashVisible ? _instance._leashSite : ZDOID.None;

        /// <summary>The pen currently on the sliders - what the outline draws while the player drags.</summary>
        public static PenArea LeashPanelPen(Vector3 centre)
        {
            if (_instance == null) return PenArea.None;
            return new PenArea(_instance._penShape, centre, _instance._penHalfX, _instance._penHalfZ, _instance._penYaw);
        }

        private void Update()
        {
            try
            {
                if (Player.m_localPlayer == null || ZNet.instance == null) return;

                // "&& nothing of ours is open" is load-bearing: BlocksGameInput reports through Chat.HasFocus, so without it an
                // open panel would skip its own Escape handling.
                bool ours = _isVisible || _leashVisible;
                if (Chat.instance != null && Chat.instance.HasFocus() && !ours) return;
                if (!ours && (Console.IsVisible() || TextInput.IsVisible() || Menu.IsVisible())) return;

                // Let It Grow's rule: a vanilla menu coming up (pause, inventory, a container) closes ours, so a click can never
                // land in both at once.
                // Rule 12: a dead player (or one in a cutscene) has no business with a menu: close, which frees the input.
                if (ours && (Player.m_localPlayer.IsDead() || Player.m_localPlayer.InCutscene()))
                {
                    CloseAdmin();
                    HideLeashPanel();
                    return;
                }
                if (ours && (InventoryGui.IsVisible() || Menu.IsVisible() || Minimap.IsOpen()))
                {
                    CloseAdmin();
                    HideLeashPanel();
                    return;
                }

                if (Input.GetKeyDown(Configuration.menuKey.Value))
                {
                    if (!Configuration.IsAdmin)
                    {
                        if (!_isVisible && Player.m_localPlayer != null)
                            Player.m_localPlayer.Message(MessageHud.MessageType.Center, AFHText.L("$afh_msg_adminpanel"));
                        return;
                    }
                    if (_isVisible) CloseAdmin(); else OpenAdmin();
                }

                if (_isVisible && Input.GetKeyDown(KeyCode.Escape)) { CloseAdmin(); _escClosedFrame = Time.frameCount; }

                // Escape closes the leash panel too, and walking away from the stone closes it: "away" measured against the
                // pen being edited plus 16 m, so the player can walk a 40 m fence line to check the outline sits on it.
                if (_leashVisible)
                {
                    if (Input.GetKeyDown(KeyCode.Escape)) { HideLeashPanel(); _escClosedFrame = Time.frameCount; }
                    else
                    {
                        ZDO stone = ZDOMan.instance?.GetZDO(_leashSite);
                        float allow = LeashPanelPen(Vector3.zero).OuterRadius + 16f;
                        if (stone == null || !stone.IsValid() ||
                            Vector3.Distance(stone.GetPosition(), Player.m_localPlayer.transform.position) > allow)
                            HideLeashPanel();
                    }
                }

                // Losing admin mid-session (a reconnect, or removed from the list) closes the window, not just its contents.
                if (_isVisible && !Configuration.IsAdmin) CloseAdmin();
            }
            catch (Exception ex)
            {
                Plugin.Log.LogError($"AwayFromHome: menu Update failed (non-fatal). Reason: {ex}");
            }
        }

        // Open/close handles (the F7 key and the in-game test use them). Every open re-reads the saved spot (rule 3).
        public static bool IsAdminOpen => _instance != null && _instance._isVisible;
        public static bool IsLeashOpen => _instance != null && _instance._leashVisible;
        public static Rect AdminRect => _instance != null ? _instance._adminRect : default;
        public static Rect LeashRect => _instance != null ? _instance._leashRect : default;

        public static void OpenAdmin()
        {
            if (_instance == null) return;
            HideLeashPanel();                       // rule 10: one window of this mod at a time
            _instance._adminRect.x = -1f;
            _instance._isVisible = true;
        }

        public static void CloseAdminWindow() { if (_instance != null) _instance.CloseAdmin(); }

        private void CloseAdmin()
        {
            SaveAdminPosition();
            _isVisible = false;
        }

        private void OnGUI()
        {
            if (_queued != null)
            {
                Action run = _queued;
                _queued = null;
                try { run(); }
                catch (Exception ex) { Plugin.Log.LogError($"AwayFromHome: a menu action failed (non-fatal). Reason: {ex}"); }
            }
            if (Player.m_localPlayer == null) return;
            if (!_isVisible && !_leashVisible) return;

            try
            {
                GiltFrameTheme.EnsureBuilt(Configuration.uiGoldColour.Value);
            }
            catch (Exception ex)
            {
                Plugin.Log.LogError($"AwayFromHome: building the menu theme failed (non-fatal, closing the menus). Reason: {ex}");
                _isVisible = _leashVisible = false;
                return;
            }

            if (_leashVisible)
            {
                try
                {
                    _leashRect.width = LeashWidth;
                    _leashRect.height = Mathf.Min(LeashDesignHeight(), Mathf.Max(220f, Screen.height));
                    if (_leashRect.x < 0f) { _leashRect.x = Saved(Configuration.leashWindowX, (Screen.width - LeashWidth) * 0.5f); _leashRect.y = Saved(Configuration.leashWindowY, Screen.height * 0.40f); }
                    _leashDirty |= MoveWindow("AwayFromHome_Leash", ref _leashRect, DrawLeashWindow);
                    if (_leashDirty && !Input.GetMouseButton(0)) SaveLeashPosition();
                }
                catch (Exception ex)
                {
                    _leashVisible = false;
                    Plugin.Log.LogError($"AwayFromHome: the leash panel failed (non-fatal, closing it). Reason: {ex}");
                }
            }

            if (_isVisible)
            {
                try
                {
                    _adminRect.width = AdminWidth;
                    _adminRect.height = Mathf.Min(AdminHeight, Mathf.Max(220f, Screen.height));
                    if (_adminRect.x < 0f) { _adminRect.x = Saved(Configuration.adminWindowX, (Screen.width - AdminWidth) * 0.5f); _adminRect.y = Saved(Configuration.adminWindowY, (Screen.height - AdminHeight) * 0.5f); }
                    _adminDirty |= MoveWindow("AwayFromHome_Admin", ref _adminRect, DrawAdminWindow);
                    if (_adminDirty && !Input.GetMouseButton(0)) SaveAdminPosition();
                }
                catch (Exception ex)
                {
                    Plugin.Log.LogError($"AwayFromHome: menu OnGUI failed (non-fatal, closing the menu). Reason: {ex}");
                    _isVisible = false;
                }
            }
        }

        // ---- window plumbing (Let It Grow's ScarecrowUI shape) ----

        private static float Saved(BepInEx.Configuration.ConfigEntry<float> e, float fallback) => e != null && e.Value >= 0f ? e.Value : fallback;

        /// <summary>Draws a themed, draggable window kept on the screen; true when the player moved it.</summary>
        private static bool MoveWindow(string id, ref Rect rect, GUI.WindowFunction draw)
        {
            Clamp(ref rect);
            Rect before = rect;
            // Blank style: GiltFrameTheme paints the fill, frame and title; none of Unity's default chrome shows underneath.
            rect = GUI.Window(id.GetHashCode(), rect, draw, GUIContent.none, GUIStyle.none);
            bool moved = rect.x != before.x || rect.y != before.y;
            Clamp(ref rect);
            return moved;
        }

        private static void Clamp(ref Rect r)
        {
            r.x = Mathf.Clamp(r.x, 0f, Mathf.Max(0f, Screen.width - r.width));
            r.y = Mathf.Clamp(r.y, 0f, Mathf.Max(0f, Screen.height - r.height));
        }

        private void SaveAdminPosition()
        {
            if (!_adminDirty) return;
            _adminDirty = false;
            Store(Configuration.adminWindowX, _adminRect.x);
            Store(Configuration.adminWindowY, _adminRect.y);
        }

        private void SaveLeashPosition()
        {
            if (!_leashDirty) return;
            _leashDirty = false;
            Store(Configuration.leashWindowX, _leashRect.x);
            Store(Configuration.leashWindowY, _leashRect.y);
        }

        private static void Store(BepInEx.Configuration.ConfigEntry<float> e, float v)
        {
            if (e == null) return;
            v = Mathf.Round(v);
            if (e.Value != v) e.Value = v;
        }

        // The theme draws the title at 25 pt between the corner ornaments (about 150 px of the width). A translated title
        // that would not fit is drawn smaller rather than cut at both ends (seen: Russian "Камень хранителя - привязь").
        private static void DrawWindowFitted(Rect win, string title)
        {
            GUIStyle t = GiltFrameTheme.Title;
            int size = t.fontSize;
            float room = win.width - 160f;
            string shown = (title ?? "").ToUpperInvariant();
            while (t.fontSize > 12 && t.CalcSize(new GUIContent(shown)).x > room) t.fontSize--;
            try { GiltFrameTheme.DrawWindow(win, title); }
            finally { t.fontSize = size; }
        }

        // A floating tooltip at the cursor, last in the window (GUI.tooltip is set only after the hovered control drew),
        // kept inside the window and flipped above the cursor when there is no room below. Let It Grow's, as is.
        // 1.0.19: GUI.tooltip is IMGUI's ONE global string, not the window's. Nothing ever cleared it, so with the mouse
        // still, a closed window's tip was drawn by the next window (seen in the test client: the leash window's tip over
        // the admin window). Each window now clears it first (BeginWindowTip), so a tip is drawn only when a control set it
        // in this window's own pass; that also covers a window opening or closing. LastTipDrawn is for the autotest (U14).
        private static GUIStyle _tooltipStyle;
        internal static string LastTipDrawn;
        internal static int LastTipFrame = -1;

        private static void BeginWindowTip() => GUI.tooltip = string.Empty;

        private static void DrawFloatingTooltip(Rect win)
        {
            if (string.IsNullOrEmpty(GUI.tooltip)) return;
            if (Event.current.type == EventType.Repaint) { LastTipDrawn = GUI.tooltip; LastTipFrame = Time.frameCount; }
            if (_tooltipStyle == null)
            {
                Texture2D bg = new Texture2D(1, 1);
                bg.SetPixel(0, 0, new Color(0.10f, 0.08f, 0.05f, 0.97f));
                bg.Apply();
                _tooltipStyle = new GUIStyle(GiltFrameTheme.Note)
                {
                    wordWrap = true,
                    alignment = TextAnchor.UpperLeft,
                    padding = new RectOffset(9, 9, 7, 7),
                    normal = { background = bg, textColor = new Color(0.92f, 0.87f, 0.74f, 1f) },
                };
            }
            GUIContent content = new GUIContent(GUI.tooltip);
            float width = Mathf.Min(300f, win.width - 24f);
            float height = _tooltipStyle.CalcHeight(content, width);
            Vector2 mouse = Event.current.mousePosition;
            Rect box = new Rect(mouse.x + 16f, mouse.y + 24f, width, height);
            if (box.xMax > win.width - 8f) box.x = Mathf.Max(8f, win.width - 8f - width);
            if (box.yMax > win.height - 8f) box.y = mouse.y - height - 10f;
            GUI.Label(box, content, _tooltipStyle);
        }

        private static GUIContent C(string text, string tipToken = null) =>
            new GUIContent(text, tipToken != null ? AFHText.L(tipToken) : null);

        // ---- the admin window ----

        private void DrawAdminWindow(int id)
        {
            BeginWindowTip();
            Rect win = new Rect(0f, 0f, _adminRect.width, _adminRect.height);
            DrawWindowFitted(win, AFHText.L("$afh_ui_title"));
            Rect body = GiltFrameTheme.Body(win);

            // Top to bottom, every height measured from THIS language's words: a note, the list (the only part that
            // scrolls), the keeper's status (word-wrapped), the Close button (rule 6), and the hint footer.
            string every = AFHText.L("$afh_ui_every");
            float noteH = GiltFrameTheme.Note.CalcHeight(new GUIContent(every), body.width);
            GUI.Label(new Rect(body.x, body.y, body.width, noteH), every, GiltFrameTheme.Note);

            string status = AdminStatus(out Color statusColour);
            GUIStyle statusStyle = new GUIStyle(GiltFrameTheme.Note) { wordWrap = true };
            statusStyle.normal.textColor = statusColour;
            float statusH = statusStyle.CalcHeight(new GUIContent(status), body.width);
            string closeText = AFHText.L("$afh_ui_close");
            float closeH = GiltFrameTheme.Button.CalcHeight(new GUIContent(closeText), body.width) + 8f;

            Rect listArea = new Rect(body.x, body.y + noteH + 6f, body.width, body.height - noteH - 6f - statusH - 6f - closeH - 6f);
            GiltFrameTheme.DrawInset(listArea);
            DrawSiteList(new Rect(listArea.x + 4f, listArea.y + 4f, listArea.width - 8f, listArea.height - 8f));

            GUI.Label(new Rect(body.x, listArea.yMax + 6f, body.width, statusH), status, statusStyle);
            if (GUI.Button(new Rect(body.x, body.yMax - closeH, body.width, closeH - 4f), C(closeText, "$afh_tip_close"), GiltFrameTheme.Button))
                Queue(CloseAdmin);

            DrawHint(win);
            DrawFloatingTooltip(win);
            GUI.DragWindow(new Rect(0f, 0f, win.width, win.height));
        }

        // The server's last reply for a few seconds (green / red), otherwise what the keeper is doing.
        private string AdminStatus(out Color colour)
        {
            if (Time.unscaledTime < _statusUntil && !string.IsNullOrEmpty(_statusText))
            {
                colour = _statusOk ? GoodColour : BadColour;
                return _statusText;
            }
            colour = GiltFrameTheme.Muted;
            return KeeperManager.ActiveSiteId != ZDOID.None
                ? AFHText.L("$afh_ui_holding", KeeperManager.ActiveSiteLabel,
                    KeeperManager.ActiveSiteOwner == "unknown" ? AFHText.L("$afh_ui_unknown") : KeeperManager.ActiveSiteOwner,
                    AFHText.Phase(KeeperManager.ActivePhase))
                : AFHText.L("$afh_ui_idle");
        }

        // Rule 6: the footer says how the window works ("Esc closes · drag by any empty part to move").
        private static void DrawHint(Rect win)
        {
            GUI.Label(GiltFrameTheme.FooterLine(win), AFHText.L("$afh_ui_hint"), GiltFrameTheme.Footer);
        }
        private void DrawSiteList(Rect viewport)
        {
            // Snapshotted: RequestAdminRemove triggers a re-scan, which can replace the published list mid-loop.
            var rows = SiteRegistry.GetAllKnownSites().ToList();
            GUILayout.BeginArea(viewport);
            _scroll = GUILayout.BeginScrollView(_scroll, false, false, GUIStyle.none, GUI.skin.verticalScrollbar, GUIStyle.none);
            if (rows.Count == 0)
                GUILayout.Label(AFHText.L("$afh_ui_none"), GiltFrameTheme.Note);

            string removeText = AFHText.L("$afh_ui_remove");
            foreach (var s in rows)
            {
                bool active = KeeperManager.ActiveSiteId != ZDOID.None && s.Id == KeeperManager.ActiveSiteId;
                string owner = string.IsNullOrEmpty(s.OwnerName) ? AFHText.L("$afh_ui_unknown") : s.OwnerName;
                float dist = Vector3.Distance(Player.m_localPlayer.transform.position, s.Pos);

                Rect row = GUILayoutUtility.GetRect(viewport.width - 20f, 30f, GUILayout.ExpandWidth(true));
                if (active && Event.current.type == EventType.Repaint) GiltFrameTheme.DrawSelection(row);

                // Columns from the measured widths of THIS language's words: the remove button and the distance take what
                // they need, the place and its phase take the rest - nothing is a fixed pixel slot a longer word overruns.
                float removeW = GiltFrameTheme.Button.CalcSize(new GUIContent(removeText)).x + 16f;
                string away = AFHText.L("$afh_ui_away", dist.ToString("0"));
                float awayW = GiltFrameTheme.Key.CalcSize(new GUIContent(away)).x + 10f;
                float ownerW = Mathf.Min(160f, row.width * 0.28f);
                float midW = row.width - ownerW - awayW - removeW - 18f;

                GUI.Label(new Rect(row.x + 6f, row.y, ownerW, row.height), owner, GiltFrameTheme.Key);
                GUI.Label(new Rect(row.x + 6f + ownerW, row.y, midW, row.height),
                    active ? $"{s.Label}  <color=#87D278>({AFHText.Phase(KeeperManager.ActivePhase)})</color>" : s.Label, GiltFrameTheme.Row);
                GUI.Label(new Rect(row.xMax - removeW - awayW - 6f, row.y, awayW, row.height), away, GiltFrameTheme.Key);
                if (GUI.Button(new Rect(row.xMax - removeW - 2f, row.y + 2f, removeW, row.height - 4f), C(removeText, "$afh_tip_remove"), GiltFrameTheme.Button))
                {
                    ZDOID remove = s.Id;
                    Queue(() => SiteRegistry.RequestAdminRemove(remove));
                }
            }
            GUILayout.EndScrollView();
            GUILayout.EndArea();
        }

        // ---- the leash window ----

        // Tall enough for the tallest shape (a rectangle: three dimensions) with the help text wrapped at this width; a
        // shorter screen gets a scrolling body instead (see OnGUI).
        private float LeashDesignHeight()
        {
            float w = LeashWidth - 2f * (GiltFrameTheme.Band + GiltFrameTheme.Pad);
            float help = GiltFrameTheme.Note.CalcHeight(new GUIContent(AFHText.L("$afh_leash_help")), w);
            int dims = _penShape == PenShape.Rectangle ? 3 : (_penShape == PenShape.Square ? 2 : 1);
            float content = help + 10f + 32f + 8f + dims * 62f + 2f * 24f + 12f + 36f;
            return content + 2f * GiltFrameTheme.Band + GiltFrameTheme.TitleHeight + GiltFrameTheme.FooterHeight + 12f;
        }

        private void DrawLeashWindow(int id)
        {
            BeginWindowTip();
            Rect win = new Rect(0f, 0f, _leashRect.width, _leashRect.height);
            DrawWindowFitted(win, AFHText.L("$afh_leash_title"));
            Rect body = GiltFrameTheme.Body(win);

            // The cap bounds how far from the stone the pen may reach, so it is a HALF-extent limit: a full width may be
            // twice it (a 40 m cap allows an 80 m box whose furthest point along each axis is still 40 m).
            float cap = Configuration.maxLeashMeters.Value;

            GUILayout.BeginArea(body);
            float buttonsH = GiltFrameTheme.Primary.CalcHeight(new GUIContent("Ag"), 100f) + 10f;
            _leashScroll = GUILayout.BeginScrollView(_leashScroll, false, false, GUIStyle.none, GUI.skin.verticalScrollbar,
                GUIStyle.none, GUILayout.Height(Mathf.Max(40f, body.height - buttonsH)));

            GUILayout.Label(AFHText.L("$afh_leash_help"), GiltFrameTheme.Note);
            GUILayout.Space(6f);

            GUILayout.BeginHorizontal();
            DrawShapeButton(PenShape.Circle, "$afh_shape_circle", cap);
            DrawShapeButton(PenShape.Square, "$afh_shape_square", cap);
            DrawShapeButton(PenShape.Rectangle, "$afh_shape_rectangle", cap);
            GUILayout.EndHorizontal();
            GUILayout.Space(6f);

            if (_penShape == PenShape.Circle)
            {
                DrawDimension("$afh_leash_radius", ref _penHalfX, 1f, cap);
            }
            else
            {
                // FULL widths on screen, halved into the model: the 2f here and the toHalf in DrawDimension are the whole
                // conversion, side by side on purpose.
                DrawDimension(_penShape == PenShape.Square ? "$afh_leash_side" : "$afh_leash_width", ref _penHalfX, 0.5f, cap * 2f);
                if (_penShape == PenShape.Rectangle) DrawDimension("$afh_leash_depth", ref _penHalfZ, 0.5f, cap * 2f);
                else _penHalfZ = _penHalfX;   // a square is one number; never let the second one drift
                DrawRotation();
            }

            PenArea preview = LeashPanelPen(Vector3.zero);
            if (!preview.IsNone)
                GUILayout.Label(AFHText.L("$afh_leash_reach", AFHText.N(preview.OuterRadius)), GiltFrameTheme.Note);
            GUILayout.Label(AFHText.L("$afh_leash_max", AFHText.N(cap)), GiltFrameTheme.Note);

            GUILayout.EndScrollView();
            GUILayout.FlexibleSpace();

            GUILayout.BeginHorizontal();
            if (GUILayout.Button(C(AFHText.L("$afh_leash_apply"), "$afh_tip_apply"), GiltFrameTheme.Primary))
            {
                ZDOID site = _leashSite; PenShape shape = _penShape; float hx = _penHalfX, hz = _penHalfZ, yaw = _penYaw;
                Queue(() => { SiteRegistry.RequestSetLeash(site, (int)shape, hx, hz, yaw); HideLeashPanel(); });
            }
            if (GUILayout.Button(C(AFHText.L("$afh_leash_cancel"), "$afh_tip_cancel"), GiltFrameTheme.Button))
                Queue(HideLeashPanel);
            GUILayout.EndHorizontal();
            GUILayout.EndArea();

            DrawHint(win);
            DrawFloatingTooltip(win);
            GUI.DragWindow(new Rect(0f, 0f, win.width, win.height));
        }

        // Three buttons, not a dropdown: three mutually exclusive choices are one row the player reads at a glance. Each is
        // as wide as a third of the row, and a translated word too long for it is drawn smaller rather than cut.
        private void DrawShapeButton(PenShape shape, string token, float cap)
        {
            bool selected = _penShape == shape;
            GUIStyle style = selected ? GiltFrameTheme.Primary : GiltFrameTheme.Button;
            string label = AFHText.L(token);
            float w = (LeashWidth - 2f * (GiltFrameTheme.Band + GiltFrameTheme.Pad) - 12f) / 3f;
            int size = style.fontSize;
            while (style.fontSize > 10 && style.CalcSize(new GUIContent(label)).x > w - 6f) style.fontSize--;
            bool pressed;
            try { pressed = GUILayout.Button(C(label, "$afh_tip_shape"), style, GUILayout.Width(w)); }
            finally { style.fontSize = size; }
            if (!pressed || selected) return;
            // Queued (rule 11): a new shape draws a different number of rows, and this event's Layout pass has already
            // counted the old ones.
            Queue(() => SetShape(shape, cap));
        }

        private void SetShape(PenShape shape, float cap)
        {
            // CHANGING SHAPE MUST NOT SILENTLY RESIZE THE PEN (a 0 m pen teleports every animal to the stone). The
            // half-extent every shape has is what carries: a 12 m-radius circle becomes the 24 m square it fits inside.
            _penShape = shape;
            if (_penHalfX <= 0f) _penHalfX = Mathf.Min(Configuration.livestockLeashMeters.Value, cap);
            if (shape != PenShape.Rectangle || _penHalfZ <= 0f) _penHalfZ = _penHalfX;
            if (shape == PenShape.Circle) _penYaw = 0f;
        }

        /// <summary>One dimension: its value, then a slider for the big moves and -/+ for half a metre either way (Let It
        /// Grow's stepper, kept beside the slider because this panel previews locally, so dragging costs nothing).
        /// <paramref name="toHalf"/> turns the shown value into the stored half-extent: 1 for a radius, 0.5 for a width.</summary>
        private static void DrawDimension(string token, ref float half, float toHalf, float max)
        {
            float shown = half / toHalf;
            string tip = "$afh_tip_size";
            GUILayout.Label(C(shown <= 0f ? AFHText.L("$afh_leash_off") : $"{AFHText.L(token)}  {AFHText.N(shown)} m", tip), GiltFrameTheme.Value);
            GUILayout.BeginHorizontal();
            if (GUILayout.Button(C("-", tip), GiltFrameTheme.Button, GUILayout.Width(30f))) shown -= 0.5f;
            GUILayout.BeginVertical();
            GUILayout.Space(9f);
            shown = GUILayout.HorizontalSlider(shown, 0f, max);
            GUILayout.EndVertical();
            if (GUILayout.Button(C("+", tip), GiltFrameTheme.Button, GUILayout.Width(30f))) shown += 0.5f;
            GUILayout.EndHorizontal();
            // Snapped to half metres: nobody wants 11.7382 m, and the outline cannot show the difference anyway.
            shown = Mathf.Clamp(Mathf.Round(shown * 2f) * 0.5f, 0f, max);
            half = shown * toHalf;
            GUILayout.Space(4f);
        }

        // 0-180 in 5 degree steps; a box turned 200 degrees is the box turned 20, so it wraps instead of clamping.
        private void DrawRotation()
        {
            string tip = "$afh_tip_rotation";
            GUILayout.Label(C($"{AFHText.L("$afh_leash_rotation")}  {_penYaw:0}°", tip), GiltFrameTheme.Value);
            GUILayout.BeginHorizontal();
            if (GUILayout.Button(C("-", tip), GiltFrameTheme.Button, GUILayout.Width(30f))) _penYaw = Mathf.Repeat(_penYaw - 5f, 180f);
            GUILayout.BeginVertical();
            GUILayout.Space(9f);
            _penYaw = GUILayout.HorizontalSlider(_penYaw, 0f, 180f);
            GUILayout.EndVertical();
            if (GUILayout.Button(C("+", tip), GiltFrameTheme.Button, GUILayout.Width(30f))) _penYaw = Mathf.Repeat(_penYaw + 5f, 180f);
            GUILayout.EndHorizontal();
            _penYaw = Mathf.Repeat(Mathf.Round(_penYaw / 5f) * 5f, 180f);
            GUILayout.Space(4f);
        }
    }
}
