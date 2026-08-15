using System;
using System.Linq;
using UnityEngine;

namespace AwayFromHome
{
    // The ADMIN panel. Regular players have no menu at all any more - they place a Keeper Stone and read
    // it by looking at it (KeeperStoneHover). This exists for the one job the stone cannot do: seeing
    // every stone on the server at once, including ones nobody can walk to, and removing them.
    //
    // Built on AFHUITheme so it reads as part of the same family as TortalPortal's windows. Every write
    // is a request through SiteRegistry - the server re-checks admin rights itself and is free to say no.
    public class KeeperUIManager : MonoBehaviour
    {
        private static KeeperUIManager _instance;

        private bool _isVisible;
        private Vector2 _scroll;

        private float _statusUntil;
        private string _statusText = "";
        private bool _statusOk;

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

        // ---- input-focus reporting (mirrors TortalPortal's InputFocusPatch pair) ----
        //
        // THREE DIFFERENT CLAIMS, and collapsing them into one is what made the leash panel feel broken.
        // The distinction is VikingOS's (BarrkUI/Layout/LayoutEditor.cs, UIFocus.SetWantsCursor /
        // SetBlocksGameInput / SetHasTextFocus), learned there the hard way over seven versions, and it is
        // worth restating here because two of the three look interchangeable and are not:
        //
        //   WantsCursor      - free the mouse from the camera so a pointer exists at all.
        //   BlocksGameInput  - stand the GAME down: no movement, no attacking, no mouse-look.
        //   IsTextInputActive- somebody is literally typing into a field.
        //
        // Freeing the CURSOR is not taking the INPUT. That is the whole bug: a drag is a held left mouse
        // button and IMGUI is invisible to the game, so with only the cursor freed, dragging the leash
        // slider also swung the hammer and turned the camera - reported on VikingOS in exactly those
        // words, "constantly attacking and moving". Consuming the IMGUI event cannot fix it either, because
        // IMGUI events and ZInput are two independent readings of the same physical button.
        //
        // The one gate both of vanilla's readers agree on is Chat.HasFocus(): Player.TakeInput and
        // PlayerController.TakeInput each open with it. So BlocksGameInput is what InputFocusPatch reports
        // through, and it switches off movement, attacking and mouse-look together.
        //
        // IsTextInputActive stays FALSE, deliberately, and is not folded into the above. Neither window
        // has a text field - the leash is a slider precisely so it would not need one - and claiming text
        // focus would jam the "stand down while typing" gates that our own keybind has to pass through.
        // Same reasoning VikingOS gives for not calling SetHasTextFocus from its editor.
        //
        // KNOWN AND ACCEPTED SIDE EFFECT: standing the game down also silences vanilla's own Tab and M,
        // since InventoryGui.Update and Minimap.Update both open with !Chat.HasFocus(). VikingOS relays
        // those keys back because arranging the inventory IS its workflow. Here they are two small,
        // deliberately transient panels, and a Tab that does nothing for the few seconds you are setting a
        // leash is a fair trade for not swinging an axe while you drag it.
        public static bool BlocksGameInput() =>
            _instance != null && (_instance._isVisible || _instance._leashVisible);

        public static bool IsTextInputActive() => false;
        public static bool WantsCursor() => _instance != null && (_instance._isVisible || _instance._leashVisible);

        // ---- the leash panel ----
        //
        // Deliberately a SLIDER and not a typed number. A leash is a distance the player is looking at
        // on the ground while they set it - the ring is drawn the whole time this panel is open - so
        // dragging until it looks right is the actual task, and a text field would mean capturing the
        // keyboard (with all of InputFocusPatch's chat/movement leakage to get right) to serve a worse
        // interaction. Nothing here writes a ZDO: the change goes to the server, which owns the rule.
        private bool _leashVisible;
        private ZDOID _leashSite = ZDOID.None;

        // HALF-EXTENTS IN HERE, FULL WIDTHS ON THE SCREEN. The pen is stored and enforced as "how far may
        // an animal get from the stone", which keeps a circle's radius and a box's reach directly
        // comparable against one server cap. Players do not think in half-extents - a pen is "twenty
        // metres across" - so the sliders below are labelled and driven in full width and halved on the
        // way in. The conversion happens in exactly one place, at the slider, and nothing else in the mod
        // ever sees a full width.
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
            _instance._leashVisible = true;
        }

        public static void HideLeashPanel()
        {
            if (_instance == null) return;
            _instance._leashVisible = false;
            _instance._leashSite = ZDOID.None;
        }

        /// <summary>The stone whose leash panel is open, so its outline can stay drawn while it is.</summary>
        public static ZDOID LeashPanelSite => _instance != null && _instance._leashVisible ? _instance._leashSite : ZDOID.None;

        /// <summary>
        /// The pen currently on the sliders - what the outline should draw while the player drags. Takes
        /// the centre from the caller rather than storing one, because the only caller is the stone's own
        /// ring and it already knows where it is standing.
        /// </summary>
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

                // "&& nothing of ours is open" is load-bearing now. The moment BlocksGameInput started
                // reporting through Chat.HasFocus, this guard began returning true for OUR OWN windows -
                // so an open panel silently skipped its own Escape handling and could not be closed by
                // any means except the Cancel button. The guard exists to keep our keybind out of the
                // player's chat, not to lock us out of our own panels.
                bool ours = _isVisible || _leashVisible;
                if (Chat.instance != null && Chat.instance.HasFocus() && !ours) return;

                // The same stand-downs vanilla applies to its own hotkeys, so F7 typed into the console,
                // a sign, or the main menu does not open the admin panel behind them.
                if (!ours && (Console.IsVisible() || TextInput.IsVisible() || Menu.IsVisible())) return;

                if (Input.GetKeyDown(Configuration.menuKey.Value))
                {
                    // Non-admins get nothing. Silently ignoring the key would look like a broken
                    // keybind, so say why once rather than leaving them pressing it.
                    if (!Configuration.IsAdmin)
                    {
                        if (!_isVisible && Player.m_localPlayer != null)
                        {
                            Player.m_localPlayer.Message(MessageHud.MessageType.Center,
                                "Away From Home: place a Keeper Stone to mark a site - the panel is for admins.");
                        }
                        return;
                    }
                    _isVisible = !_isVisible;
                }

                if (_isVisible && Input.GetKeyDown(KeyCode.Escape)) _isVisible = false;

                // Escape closes the leash panel too, and walking away from the stone closes it as well -
                // a panel that stays up while the player is 40m away is a panel they have to hunt for a
                // Cancel button to dismiss.
                if (_leashVisible)
                {
                    if (Input.GetKeyDown(KeyCode.Escape)) HideLeashPanel();
                    else
                    {
                        ZDO stone = ZDOMan.instance?.GetZDO(_leashSite);

                        // WALKING AWAY CLOSES THE PANEL, but "away" has to be measured against the pen
                        // being edited rather than against a fixed 8m as it was. Setting a 40m box means
                        // walking the fence line to check the outline sits on it - which is the entire
                        // reason the outline is drawn live - and a panel that slams shut eight metres from
                        // the stone makes that impossible. Sixteen metres of slack past the pen's own
                        // furthest corner is enough to stand outside a pen and look back into it.
                        float allow = LeashPanelPen(Vector3.zero).OuterRadius + 16f;

                        if (stone == null || !stone.IsValid() ||
                            Vector3.Distance(stone.GetPosition(), Player.m_localPlayer.transform.position) > allow)
                            HideLeashPanel();
                    }
                }

                // Losing admin mid-session (a reconnect, or being removed from the list) has to close
                // the window, not just hide its contents.
                if (_isVisible && !Configuration.IsAdmin) _isVisible = false;
            }
            catch (Exception ex)
            {
                Plugin.Log.LogError($"AwayFromHome: menu Update failed (non-fatal). Reason: {ex}");
            }
        }

        private void OnGUI()
        {
            if (Player.m_localPlayer == null) return;

            if (_leashVisible)
            {
                try
                {
                    AFHUITheme.EnsureBuilt();
                    DrawLeashPanel();
                }
                catch (Exception ex)
                {
                    _leashVisible = false;
                    Plugin.Log.LogError($"AwayFromHome: the leash panel failed (non-fatal, closing it). Reason: {ex}");
                }
            }

            if (!_isVisible) return;

            try
            {
                AFHUITheme.EnsureBuilt();

                float w = 620f, h = 480f;
                Rect win = new Rect((Screen.width - w) * 0.5f, (Screen.height - h) * 0.5f, w, h);

                AFHUITheme.DrawWindow(win, "Away From Home — Keeper Stones");
                DrawHeader(win);
                DrawBody(win);
                DrawFooter(win);
            }
            catch (Exception ex)
            {
                Plugin.Log.LogError($"AwayFromHome: menu OnGUI failed (non-fatal, closing the menu). Reason: {ex}");
                _isVisible = false;
            }
        }

        private void DrawHeader(Rect win)
        {
            Rect body = AFHUITheme.Body(win);
            Rect row = new Rect(body.x, body.y, body.width, 28f);

            GUI.Label(new Rect(row.x, row.y, row.width - 90f, row.height),
                "Every Keeper Stone standing on this server.", AFHUITheme.Note);

            Rect closeBtn = new Rect(win.xMax - AFHUITheme.Band - AFHUITheme.Pad - 70f, row.y, 70f, row.height);
            if (GUI.Button(closeBtn, "CLOSE", AFHUITheme.Button)) _isVisible = false;
        }

        private void DrawBody(Rect win)
        {
            Rect body = AFHUITheme.Body(win);
            Rect area = new Rect(body.x, body.y + 34f, body.width, body.height - 34f);
            AFHUITheme.DrawInset(area);

            var all = SiteRegistry.GetAllKnownSites();
            float rowH = 30f;
            float contentH = Mathf.Max(area.height, all.Count * rowH + 8f);
            Rect viewport = new Rect(area.x + 4f, area.y + 4f, area.width - 8f, area.height - 8f);
            Rect content = new Rect(0, 0, viewport.width - 16f, contentH);

            _scroll = GUI.BeginScrollView(viewport, _scroll, content);
            float y = 4f;

            // Snapshotted: RequestAdminRemove triggers a re-scan, which can replace the list the server
            // is publishing while this loop is still walking it.
            var rows = all.ToList();
            foreach (var s in rows)
            {
                Rect row = new Rect(0, y, content.width, rowH);
                bool active = KeeperManager.ActiveSiteId != ZDOID.None && s.Id == KeeperManager.ActiveSiteId;
                if (active) AFHUITheme.DrawSelection(row);

                string owner = string.IsNullOrEmpty(s.OwnerName) ? "unknown" : s.OwnerName;
                float dist = Vector3.Distance(Player.m_localPlayer.transform.position, s.Pos);

                GUI.Label(new Rect(row.x + 6f, row.y, 150f, row.height), owner, AFHUITheme.Key);
                GUI.Label(new Rect(row.x + 160f, row.y, row.width - 160f - 200f, row.height),
                    active ? $"{s.Label}  <color=#87D278>({KeeperManager.ActivePhase})</color>" : s.Label,
                    AFHUITheme.Row);
                GUI.Label(new Rect(row.xMax - 196f, row.y, 100f, row.height), $"{dist:0}m away", AFHUITheme.Key);

                if (GUI.Button(new Rect(row.xMax - 84f, row.y + 2f, 80f, row.height - 4f), "REMOVE", AFHUITheme.Button))
                {
                    SiteRegistry.RequestAdminRemove(s.Id);
                }

                y += rowH;
            }

            if (rows.Count == 0)
            {
                GUI.Label(new Rect(4f, 4f, content.width - 8f, 40f),
                    "No Keeper Stones standing anywhere on this server yet.", AFHUITheme.Note);
            }
            GUI.EndScrollView();
        }

        // LAID OUT WITH A RUNNING CURSOR, not with hardcoded offsets, because the first version got this
        // wrong in a way arithmetic makes obvious in hindsight: the window was 210 tall, so AFHUITheme.Body
        // returned 210 - 2*Band - TitleHeight - FooterHeight = 90 usable pixels, while the content wanted
        // ~160 and the buttons were anchored to `body.height - 34`. The buttons landed ON TOP of the
        // slider. Flowing every control from one `y` that each block advances means the window can never
        // disagree with itself again, and the height below is derived from the content rather than guessed.
        // LAID OUT WITH A RUNNING CURSOR, not with hardcoded offsets, because the first version got this
        // wrong in a way arithmetic makes obvious in hindsight: the window was 210 tall, so AFHUITheme.Body
        // returned 210 - 2*Band - TitleHeight - FooterHeight = 90 usable pixels, while the content wanted
        // ~160 and the buttons were anchored to `body.height - 34`. The buttons landed ON TOP of the
        // slider. Flowing every control from one `y` that each block advances means the window can never
        // disagree with itself again, and the height below is derived from the content rather than guessed.
        //
        // That mattered before and it matters far more now, because the panel's height CHANGES WITH THE
        // SHAPE: a circle needs one slider, a square two, a rectangle three. A guessed constant would be
        // wrong for two of the three the moment anybody pressed a shape button.
        private void DrawLeashPanel()
        {
            const float lineH = 20f, valueH = 26f, sliderH = 24f, buttonH = 30f, shapeH = 26f, gap = 8f;

            // Rotation is offered for a square as well as a rectangle. A square pen is still a pen someone
            // built at whatever angle the ground allowed, and a leash box sitting 30 degrees off the fence
            // is exactly as wrong as one of the wrong size.
            int sliders = _penShape == PenShape.Rectangle ? 3 : (_penShape == PenShape.Square ? 2 : 1);

            float content = (lineH * 2f) + gap                       // description
                          + shapeH + gap                             // shape buttons
                          + sliders * (valueH + sliderH + gap)       // one label+slider per dimension
                          + lineH + (gap * 2f)                       // server maximum note
                          + buttonH;                                 // apply / cancel
            float h = content + (2f * AFHUITheme.Band) + AFHUITheme.TitleHeight + AFHUITheme.FooterHeight;
            float w = 480f;

            Rect win = new Rect((Screen.width - w) * 0.5f, Screen.height * 0.52f, w, h);

            AFHUITheme.DrawWindow(win, "Keeper Stone — leash");
            Rect body = AFHUITheme.Body(win);

            // The cap bounds how far from the stone the pen may reach, so it is a HALF-extent limit. A
            // full width may therefore be twice it - a 40m cap allows an 80m-wide box, whose furthest
            // point from the stone is still 40m along each axis.
            float cap = Configuration.maxLeashMeters.Value;
            float y = body.y;

            GUI.Label(new Rect(body.x, y, body.width, lineH * 2f),
                "How far animals may get from this stone before the keeper walks them back. The outline on the ground is this pen - stand the stone in the MIDDLE of it.",
                AFHUITheme.Note);
            y += lineH * 2f + gap;

            y = DrawShapeRow(body, y, shapeH, cap) + gap;

            if (_penShape == PenShape.Circle)
            {
                y = DrawDimension(body, y, valueH, sliderH, gap, "radius", ref _penHalfX, 1f, cap);
            }
            else
            {
                // FULL widths on screen, halved into the model. The 2f multiplier below and the 0.5f in
                // DrawDimension are the entire conversion, and they live next to each other on purpose.
                y = DrawDimension(body, y, valueH, sliderH, gap,
                    _penShape == PenShape.Square ? "side" : "width", ref _penHalfX, 0.5f, cap * 2f);

                if (_penShape == PenShape.Rectangle)
                    y = DrawDimension(body, y, valueH, sliderH, gap, "depth", ref _penHalfZ, 0.5f, cap * 2f);
                else
                    _penHalfZ = _penHalfX;   // a square is one number; never let the second one drift

                y = DrawRotation(body, y, valueH, sliderH, gap);
            }

            GUI.Label(new Rect(body.x, y, body.width, lineH),
                $"server maximum {cap:0.#} m from the stone", AFHUITheme.Note);
            y += lineH + (gap * 2f);

            float bw = (body.width - gap) * 0.5f;
            if (GUI.Button(new Rect(body.x, y, bw, buttonH), "Apply", AFHUITheme.Primary))
            {
                SiteRegistry.RequestSetLeash(_leashSite, (int)_penShape, _penHalfX, _penHalfZ, _penYaw);
                HideLeashPanel();
            }
            if (GUI.Button(new Rect(body.x + bw + gap, y, bw, buttonH), "Cancel", AFHUITheme.Button))
            {
                HideLeashPanel();
            }
        }

        // Three buttons, not a dropdown. IMGUI has no dropdown worth the name, and three mutually exclusive
        // choices are one row - the player can see all of them and what is currently selected without
        // clicking anything, which is the whole point of a panel they are only in for ten seconds.
        private float DrawShapeRow(Rect body, float y, float shapeH, float cap)
        {
            const float split = 4f;                                  // the two gaps between three buttons
            float bw = (body.width - split * 2f) / 3f;
            DrawShapeButton(new Rect(body.x, y, bw, shapeH), PenShape.Circle, "Circle", cap);
            DrawShapeButton(new Rect(body.x + bw + split, y, bw, shapeH), PenShape.Square, "Square", cap);
            DrawShapeButton(new Rect(body.x + (bw + split) * 2f, y, bw, shapeH), PenShape.Rectangle, "Rectangle", cap);
            return y + shapeH;
        }

        private void DrawShapeButton(Rect r, PenShape shape, string label, float cap)
        {
            // The selected shape is drawn in the accent style the Apply button uses. DrawSelection was
            // tried first and is not used: it paints a highlight the button then covers completely, so it
            // cost a draw call to show nothing.
            bool selected = _penShape == shape;
            if (!GUI.Button(r, label, selected ? AFHUITheme.Primary : AFHUITheme.Button)) return;
            if (selected) return;

            // CHANGING SHAPE MUST NOT SILENTLY RESIZE THE PEN, which is what carrying nothing across would
            // do - press Square on a 12m circle, get a 0m pen, and watch every animal on the site teleport
            // to the stone. The half-extent is the one number every shape has, so it is what carries: a
            // 12m-radius circle becomes a 24m square, which is the box that circle fits inside. Depth
            // follows the width unless the player has already set one.
            _penShape = shape;
            if (_penHalfX <= 0f) _penHalfX = Mathf.Min(Configuration.livestockLeashMeters.Value, cap);
            if (shape != PenShape.Rectangle || _penHalfZ <= 0f) _penHalfZ = _penHalfX;
            if (shape == PenShape.Circle) _penYaw = 0f;
        }

        /// <summary>
        /// One labelled slider driving a half-extent. <paramref name="toHalf"/> is what the slider's value
        /// is multiplied by to get the stored half-extent: 1 for a circle's radius, 0.5 for a full width.
        /// </summary>
        private float DrawDimension(Rect body, float y, float valueH, float sliderH, float gap,
                                    string label, ref float half, float toHalf, float sliderMax)
        {
            float shown = half / toHalf;

            GUI.Label(new Rect(body.x, y, body.width, valueH),
                shown <= 0f ? "No leash on this stone" : $"{label}  {shown:0.#} m", AFHUITheme.Value);
            y += valueH;

            // Vertically centred in its own band - GUI.HorizontalSlider draws a thin thumb wherever the
            // rect's middle is, so giving it a bare 20px rect put the grab area above where it looked.
            shown = GUI.HorizontalSlider(new Rect(body.x, y + (sliderH - 12f) * 0.5f, body.width, 12f), shown, 0f, sliderMax);

            // Snapped to sensible steps. A leash of 11.7382m is not a thing anybody wants to set, and the
            // outline cannot show the difference anyway.
            shown = Mathf.Round(shown * 2f) * 0.5f;
            half = shown * toHalf;

            return y + sliderH + gap;
        }

        private float DrawRotation(Rect body, float y, float valueH, float sliderH, float gap)
        {
            GUI.Label(new Rect(body.x, y, body.width, valueH), $"rotation  {_penYaw:0} deg", AFHUITheme.Value);
            y += valueH;

            // 0-180, not 0-360. A rectangle turned 200 degrees is the same rectangle as one turned 20, so
            // the upper half of a full-circle slider would be dead travel that only makes the useful half
            // harder to hit.
            _penYaw = GUI.HorizontalSlider(new Rect(body.x, y + (sliderH - 12f) * 0.5f, body.width, 12f), _penYaw, 0f, 180f);
            _penYaw = Mathf.Round(_penYaw / 5f) * 5f;

            return y + sliderH + gap;
        }

        private void DrawFooter(Rect win)
        {
            Rect line = AFHUITheme.FooterLine(win);

            if (Time.unscaledTime < _statusUntil && !string.IsNullOrEmpty(_statusText))
            {
                GUIStyle style = new GUIStyle(AFHUITheme.Footer);
                style.normal.textColor = _statusOk ? AFHUITheme.GoodColour : AFHUITheme.BadColour;
                GUI.Label(line, _statusText, style);
                return;
            }

            string text = KeeperManager.ActiveSiteId != ZDOID.None
                ? $"Keeper: holding {KeeperManager.ActiveSiteLabel} ({KeeperManager.ActiveSiteOwner}) - {KeeperManager.ActivePhase}"
                : "Keeper: idle";
            GUI.Label(line, text, AFHUITheme.Footer);
        }
    }
}
