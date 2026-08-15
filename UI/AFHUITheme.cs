using System;
using UnityEngine;

namespace AwayFromHome
{
    // Look and feel for the keeper menu - ported from TortalPortal's TortalUITheme (also carried into
    // Fatty), so Away From Home's window reads as part of the same family rather than a bolted-on plugin
    // UI. Every pixel is generated at runtime (the mod ships no AssetBundle), embossed once against one
    // fixed light so every edge and mirrored corner agrees on where the light is.
    //
    // Trimmed relative to the source: no live UITextScale/FontSizeDelta dial (this menu is one simple
    // list+form, not a multi-window system worth an extra two config entries for), so TextScale/font
    // delta are fixed constants rather than read from config. The gold accent colour is still live -
    // Configuration.uiGoldColour - because that one is nearly free to keep.
    internal static class AFHUITheme
    {
        public static Color GoldDeep = new Color(0.26f, 0.17f, 0.05f, 1f);
        public static Color Gold = new Color(0.80f, 0.62f, 0.26f, 1f);
        public static Color GoldBright = new Color(1.00f, 0.94f, 0.72f, 1f);
        public static readonly Color Parchment = new Color(0.90f, 0.86f, 0.75f, 1f);
        public static readonly Color Muted = new Color(0.60f, 0.56f, 0.48f, 1f);
        public static readonly Color BadColour = new Color(0.88f, 0.30f, 0.26f, 1f);
        public static readonly Color GoodColour = new Color(0.53f, 0.82f, 0.47f, 1f);

        private static Color _builtGold = new Color(0.80f, 0.62f, 0.26f, 1f);

        private const float TextScale = 1f;
        private const int FontDelta = 0;

        public const float Band = 18f;
        public const float Pad = 22f;
        public const float TitleHeight = 54f;
        public const float FooterHeight = 30f;

        private const int CornerTile = 84;
        private const float Overhang = 10f;
        private const float CornerExtent = CornerTile - Overhang;
        private const int CrestW = 56;
        private const int CrestH = 34;
        private const float CrestOverhang = 8f;

        private const float OuterMid = 4.4f, OuterHalf = 2.7f;
        private const float InnerMid = 12.4f, InnerHalf = 1.6f;
        private const float BendCentre = 32f;

        public static GUIStyle Title, SubTitle, Header, Key, Value, Note, Footer, Button, Primary, Row, Field;

        private static Texture2D _railTop, _railBottom, _railLeft, _railRight;
        private static Texture2D _cornerTL, _cornerTR, _cornerBL, _cornerBR;
        private static Texture2D _crestTop, _crestBottom, _diamond, _dot;
        private static Texture2D _panel, _white;
        private static Texture2D _btnNormal, _btnHover, _btnActive;
        private static Texture2D _rowNormal, _rowHover, _rowActive, _selection;
        private static Texture2D _fieldTex;

        public static void EnsureBuilt()
        {
            Color wantedGold = Configuration.uiGoldColour != null ? Configuration.uiGoldColour.Value : _builtGold;
            if (_railTop != null && wantedGold != _builtGold)
            {
                DestroyTextures();
            }

            if (_railTop != null) return;

            _builtGold = wantedGold;
            Gold = new Color(wantedGold.r, wantedGold.g, wantedGold.b, 1f);
            if (Mathf.Approximately(Gold.r, 0.80f) && Mathf.Approximately(Gold.g, 0.62f) && Mathf.Approximately(Gold.b, 0.26f))
            {
                GoldDeep = new Color(0.26f, 0.17f, 0.05f, 1f);
                GoldBright = new Color(1.00f, 0.94f, 0.72f, 1f);
            }
            else
            {
                GoldDeep = new Color(Gold.r * 0.325f, Gold.g * 0.274f, Gold.b * 0.192f, 1f);
                GoldBright = Color.Lerp(Gold, Color.white, 0.72f);
            }

            _railTop = BuildRail(Edge.Top);
            _railBottom = BuildRail(Edge.Bottom);
            _railLeft = BuildRail(Edge.Left);
            _railRight = BuildRail(Edge.Right);

            _cornerTL = BuildCorner(false, false);
            _cornerTR = BuildCorner(true, false);
            _cornerBL = BuildCorner(false, true);
            _cornerBR = BuildCorner(true, true);

            _crestTop = BuildCrest(false);
            _crestBottom = BuildCrest(true);
            _diamond = BuildDiamond(14);
            _dot = BuildDot(24);

            _panel = BuildPanel(64);
            _white = BuildSolid(Color.white);

            _btnNormal = BuildPatch(new Color(0.100f, 0.085f, 0.065f, 0.95f), GoldDeep);
            _btnHover = BuildPatch(new Color(0.190f, 0.150f, 0.090f, 0.97f), Gold);
            _btnActive = BuildPatch(new Color(0.300f, 0.230f, 0.110f, 0.98f), GoldBright);

            _rowNormal = BuildPatch(Color.clear, Color.clear);
            _rowHover = BuildPatch(new Color(Gold.r, Gold.g, Gold.b, 0.10f), new Color(Gold.r, Gold.g, Gold.b, 0.45f));
            _rowActive = BuildPatch(new Color(Gold.r, Gold.g, Gold.b, 0.20f), Gold);
            _selection = BuildSolid(new Color(Gold.r, Gold.g, Gold.b, 0.15f));

            _fieldTex = BuildPatch(new Color(0.03f, 0.03f, 0.025f, 0.95f), GoldDeep);

            BuildStyles();
        }

        private static void DestroyTextures()
        {
            Texture2D[] all =
            {
                _railTop, _railBottom, _railLeft, _railRight,
                _cornerTL, _cornerTR, _cornerBL, _cornerBR,
                _crestTop, _crestBottom, _diamond, _dot,
                _panel, _white,
                _btnNormal, _btnHover, _btnActive,
                _rowNormal, _rowHover, _rowActive, _selection,
                _fieldTex
            };
            foreach (Texture2D t in all)
            {
                if (t != null) UnityEngine.Object.Destroy(t);
            }

            _railTop = _railBottom = _railLeft = _railRight = null;
            _cornerTL = _cornerTR = _cornerBL = _cornerBR = null;
            _crestTop = _crestBottom = _diamond = _dot = null;
            _panel = _white = null;
            _btnNormal = _btnHover = _btnActive = null;
            _rowNormal = _rowHover = _rowActive = _selection = null;
            _fieldTex = null;
            Title = null;
        }

        // ---- window chrome ----

        public static void DrawWindow(Rect win, string title)
        {
            EnsureBuilt();

            GUI.DrawTexture(new Rect(win.x + 1f, win.y + 1f, win.width - 2f, win.height - 2f), _panel, ScaleMode.StretchToFill);
            DrawFrame(win);

            Rect titleRect = new Rect(win.x + CornerExtent, win.y + Band + 8f, win.width - 2f * CornerExtent, TitleHeight - 20f);
            DrawShadowed(titleRect, title.ToUpperInvariant(), Title);

            DrawRule(new Rect(win.x + Band + Pad, win.y + Band + TitleHeight - 12f, win.width - 2f * (Band + Pad), 1f));
        }

        public static Rect Body(Rect win)
        {
            return new Rect(
                win.x + Band + Pad,
                win.y + Band + TitleHeight,
                win.width - 2f * (Band + Pad),
                win.height - 2f * Band - TitleHeight - FooterHeight);
        }

        public static Rect FooterLine(Rect win)
        {
            return new Rect(win.x + Band + Pad, win.yMax - Band - FooterHeight, win.width - 2f * (Band + Pad), 18f);
        }

        private static void DrawFrame(Rect r)
        {
            float spanX = r.width - 2f * CornerExtent;
            float spanY = r.height - 2f * CornerExtent;

            GUI.DrawTexture(new Rect(r.x + CornerExtent, r.y, spanX, Band), _railTop);
            GUI.DrawTexture(new Rect(r.x + CornerExtent, r.yMax - Band, spanX, Band), _railBottom);
            GUI.DrawTexture(new Rect(r.x, r.y + CornerExtent, Band, spanY), _railLeft);
            GUI.DrawTexture(new Rect(r.xMax - Band, r.y + CornerExtent, Band, spanY), _railRight);

            float far = CornerTile - Overhang;
            GUI.DrawTexture(new Rect(r.x - Overhang, r.y - Overhang, CornerTile, CornerTile), _cornerTL);
            GUI.DrawTexture(new Rect(r.xMax - far, r.y - Overhang, CornerTile, CornerTile), _cornerTR);
            GUI.DrawTexture(new Rect(r.x - Overhang, r.yMax - far, CornerTile, CornerTile), _cornerBL);
            GUI.DrawTexture(new Rect(r.xMax - far, r.yMax - far, CornerTile, CornerTile), _cornerBR);

            float cx = r.center.x - CrestW * 0.5f;
            GUI.DrawTexture(new Rect(cx, r.y - CrestOverhang, CrestW, CrestH), _crestTop);
            GUI.DrawTexture(new Rect(cx, r.yMax + CrestOverhang - CrestH, CrestW, CrestH), _crestBottom);

            DrawOutline(new Rect(r.x + Band, r.y + Band, r.width - 2f * Band, r.height - 2f * Band),
                        new Color(Gold.r, Gold.g, Gold.b, 0.45f), 1f);
        }

        // ---- primitives ----

        public static void DrawOutline(Rect r, Color c, float t)
        {
            Color prev = GUI.color;
            GUI.color = c;
            GUI.DrawTexture(new Rect(r.x, r.y, r.width, t), _white);
            GUI.DrawTexture(new Rect(r.x, r.yMax - t, r.width, t), _white);
            GUI.DrawTexture(new Rect(r.x, r.y, t, r.height), _white);
            GUI.DrawTexture(new Rect(r.xMax - t, r.y, t, r.height), _white);
            GUI.color = prev;
        }

        public static void DrawFill(Rect r, Color c)
        {
            Color prev = GUI.color;
            GUI.color = c;
            GUI.DrawTexture(r, _white);
            GUI.color = prev;
        }

        public static void DrawInset(Rect r)
        {
            DrawFill(r, new Color(0f, 0f, 0f, 0.45f));
            DrawOutline(r, new Color(Gold.r, Gold.g, Gold.b, 0.32f), 1f);
        }

        public static void DrawSelection(Rect r)
        {
            GUI.DrawTexture(r, _selection);
        }

        public static void DrawDot(Rect r, Color c)
        {
            Color prev = GUI.color;
            GUI.color = c;
            GUI.DrawTexture(r, _dot, ScaleMode.ScaleToFit);
            GUI.color = prev;
        }

        public static void DrawRule(Rect r)
        {
            DrawFill(r, new Color(Gold.r, Gold.g, Gold.b, 0.40f));
            const float d = 14f;
            GUI.DrawTexture(new Rect(r.center.x - d * 0.5f, r.y - d * 0.5f + 0.5f, d, d), _diamond);
        }

        public static void DrawShadowed(Rect r, string text, GUIStyle style)
        {
            Color prev = style.normal.textColor;
            style.normal.textColor = new Color(0f, 0f, 0f, 0.7f);
            GUI.Label(new Rect(r.x + 1.5f, r.y + 1.5f, r.width, r.height), text, style);
            style.normal.textColor = prev;
            GUI.Label(r, text, style);
        }

        // ---- styles ----

        private static void BuildStyles()
        {
            Font font = FindFont();

            Title = Text(font, Pt(25), FontStyle.Bold, GoldBright, TextAnchor.MiddleCenter);
            SubTitle = Text(font, Pt(18), FontStyle.Bold, Gold, TextAnchor.MiddleLeft);
            Header = Text(font, Pt(13), FontStyle.Bold, Gold, TextAnchor.MiddleLeft);
            Key = Text(font, Pt(13), FontStyle.Normal, Muted, TextAnchor.MiddleLeft);
            Value = Text(font, Pt(13), FontStyle.Bold, Parchment, TextAnchor.MiddleLeft);
            Note = Text(font, Pt(13), FontStyle.Italic, Muted, TextAnchor.MiddleCenter);
            Note.wordWrap = true;
            Footer = Text(font, Pt(11), FontStyle.Normal, Muted, TextAnchor.MiddleCenter);

            Button = Patch(font, Pt(13), FontStyle.Bold, TextAnchor.MiddleCenter, _btnNormal, _btnHover, _btnActive);
            Button.padding = new RectOffset(12, 12, 6, 6);

            Primary = Patch(font, Pt(16), FontStyle.Bold, TextAnchor.MiddleCenter, _btnNormal, _btnHover, _btnActive);
            Primary.padding = new RectOffset(12, 12, 8, 8);
            Primary.normal.textColor = Gold;

            Row = Patch(font, Pt(14), FontStyle.Normal, TextAnchor.MiddleLeft, _rowNormal, _rowHover, _rowActive);
            Row.padding = new RectOffset(12, 12, 4, 4);
            Row.normal.textColor = Parchment;

            Field = new GUIStyle
            {
                font = font,
                fontSize = Pt(13),
                alignment = TextAnchor.MiddleLeft,
                padding = new RectOffset(8, 8, 4, 4),
                border = new RectOffset(3, 3, 3, 3),
                clipping = TextClipping.Clip
            };
            Field.normal.background = _fieldTex;
            Field.focused.background = _fieldTex;
            Field.hover.background = _fieldTex;
            Field.active.background = _fieldTex;
            Field.normal.textColor = Parchment;
            Field.focused.textColor = GoldBright;
            Field.hover.textColor = Parchment;
            Field.active.textColor = Parchment;
        }

        private static int Pt(int designSize) => Mathf.Max(8, Mathf.RoundToInt(designSize * TextScale) + FontDelta);

        private static GUIStyle Text(Font font, int size, FontStyle fs, Color colour, TextAnchor anchor)
        {
            GUIStyle s = new GUIStyle
            {
                font = font,
                fontSize = size,
                fontStyle = fs,
                alignment = anchor,
                richText = true,
                wordWrap = false,
                clipping = TextClipping.Clip
            };
            s.normal.textColor = colour;
            return s;
        }

        private static GUIStyle Patch(Font font, int size, FontStyle fs, TextAnchor anchor, Texture2D normal, Texture2D hover, Texture2D active)
        {
            GUIStyle s = new GUIStyle
            {
                font = font,
                fontSize = size,
                fontStyle = fs,
                alignment = anchor,
                richText = true,
                wordWrap = false,
                border = new RectOffset(3, 3, 3, 3),
                clipping = TextClipping.Clip
            };
            s.normal.background = normal;
            s.hover.background = hover;
            s.active.background = active;
            s.focused.background = normal;
            s.normal.textColor = Parchment;
            s.hover.textColor = GoldBright;
            s.active.textColor = GoldBright;
            s.focused.textColor = Parchment;
            return s;
        }

        private static Font FindFont()
        {
            Font[] all = Resources.FindObjectsOfTypeAll<Font>();
            string[] preferred = { "AveriaSerifLibre", "Norsebold", "Norse" };

            foreach (string want in preferred)
            {
                foreach (Font f in all)
                {
                    if (f != null && f.name.IndexOf(want, StringComparison.OrdinalIgnoreCase) >= 0) return f;
                }
            }
            return null;
        }

        // ---- ornament ----

        private enum Edge { Top, Bottom, Left, Right }

        private static Texture2D BuildRail(Edge edge)
        {
            bool horizontal = edge == Edge.Top || edge == Edge.Bottom;
            int w = horizontal ? 4 : (int)Band;
            int h = horizontal ? (int)Band : 4;
            Painter p = new Painter(w, h);

            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    float across;
                    switch (edge)
                    {
                        case Edge.Top: across = y; break;
                        case Edge.Bottom: across = h - 1 - y; break;
                        case Edge.Left: across = x; break;
                        default: across = w - 1 - x; break;
                    }
                    p.RailPixel(x, y, Mathf.Abs(across - OuterMid), OuterHalf);
                    p.RailPixel(x, y, Mathf.Abs(across - InnerMid), InnerHalf);
                }
            }

            return p.Bake();
        }

        private static Texture2D BuildCorner(bool mirrorX, bool mirrorY)
        {
            Painter p = new Painter(CornerTile, CornerTile) { MirrorX = mirrorX, MirrorY = mirrorY };

            p.RailElbow(OuterMid + Overhang, OuterHalf, BendCentre);
            p.RailElbow(InnerMid + Overhang, InnerHalf, BendCentre);

            p.Lozenge(11f, 11f, 4.5f);
            p.Taper(new Vector2(13.5f, 13.5f), new Vector2(19.3f, 19.3f), 1.2f, 2.2f);
            p.Lozenge(36f, 36f, 3.4f);

            for (int pass = 0; pass < 2; pass++)
            {
                p.Transpose = pass == 1;
                p.Taper(new Vector2(38.5f, 35f), new Vector2(47f, 32f), 1.4f, 0.45f);
                p.Spiral(new Vector2(50f, 31f), 1.3f, 0.33f, 0f, 6.8f, 5.371f, 0.55f, 2.4f);
                p.Bezier(new Vector2(56f, 36f), new Vector2(68f, 41f), new Vector2(78f, 30f), 2.2f, 0.35f);
                p.Spiral(new Vector2(76f, 32f), 0.9f, 0.32f, 0f, 4.6f, 1.0f, 1.1f, 0.3f);
                p.Disc(58f, 34f, 1.8f);
            }
            p.Transpose = false;

            return p.Bake();
        }

        private static Texture2D BuildCrest(bool flip)
        {
            Painter p = new Painter(CrestW, CrestH) { MirrorY = flip };
            const float mid = CrestW * 0.5f;

            p.Disc(mid, 2.5f, 1.8f);
            p.Lozenge(mid, 9f, 6.5f);
            p.Taper(new Vector2(mid, 14f), new Vector2(mid, 24f), 2.2f, 1.2f);
            p.Spiral(new Vector2(mid - 11f, 25f), 1.2f, 0.33f, 0f, 5.4f, 2.6f, 2.0f, 0.35f);
            p.Spiral(new Vector2(mid + 11f, 25f), 1.2f, 0.33f, 0f, 5.4f, 2.6f, 2.0f, 0.35f, true);
            p.Bezier(new Vector2(mid - 5f, 19f), new Vector2(mid - 15f, 24f), new Vector2(mid - 24f, 16f), 1.6f, 0.3f);
            p.Bezier(new Vector2(mid + 5f, 19f), new Vector2(mid + 15f, 24f), new Vector2(mid + 24f, 16f), 1.6f, 0.3f);
            p.Disc(mid - 25f, 14f, 1.5f);
            p.Disc(mid + 25f, 14f, 1.5f);

            return p.Bake();
        }

        private static Texture2D BuildDot(int size)
        {
            Texture2D tex = New(size, size, TextureWrapMode.Clamp, UnityEngine.FilterMode.Bilinear);
            Color[] px = new Color[size * size];
            float mid = (size - 1) * 0.5f;
            float r = size * 0.42f;

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float hit = 0f;
                    for (int sy = 0; sy < 2; sy++)
                    {
                        for (int sx = 0; sx < 2; sx++)
                        {
                            float dx = x + (sx + 0.5f) * 0.5f - 0.5f - mid;
                            float dy = y + (sy + 0.5f) * 0.5f - 0.5f - mid;
                            if (Mathf.Sqrt(dx * dx + dy * dy) <= r) hit += 0.25f;
                        }
                    }
                    px[y * size + x] = new Color(1f, 1f, 1f, hit);
                }
            }

            tex.SetPixels(px);
            tex.Apply(false);
            return tex;
        }

        private static Texture2D BuildDiamond(int size)
        {
            Painter p = new Painter(size, size);
            float mid = (size - 1) * 0.5f;
            p.Lozenge(mid, mid, size * 0.36f);
            return p.Bake();
        }

        private static Texture2D BuildPanel(int size)
        {
            Texture2D tex = New(size, size, TextureWrapMode.Clamp, UnityEngine.FilterMode.Bilinear);
            Color[] px = new Color[size * size];
            float mid = (size - 1) * 0.5f;

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float nx = (x - mid) / mid, ny = (y - mid) / mid;
                    float v = Mathf.Clamp01(1f - 0.55f * Mathf.Sqrt(0.6f * (nx * nx + ny * ny)));
                    px[y * size + x] = new Color(0.055f * v + 0.020f, 0.048f * v + 0.017f, 0.038f * v + 0.013f, 0.955f);
                }
            }

            tex.SetPixels(px);
            tex.Apply(false);
            return tex;
        }

        private static Texture2D BuildPatch(Color fill, Color border)
        {
            const int s = 12;
            Texture2D tex = New(s, s, TextureWrapMode.Clamp, UnityEngine.FilterMode.Point);
            Color[] px = new Color[s * s];

            for (int y = 0; y < s; y++)
            {
                for (int x = 0; x < s; x++)
                {
                    int edge = Mathf.Min(Mathf.Min(x, y), Mathf.Min(s - 1 - x, s - 1 - y));
                    px[y * s + x] = edge == 0 ? border : fill;
                }
            }

            tex.SetPixels(px);
            tex.Apply(false);
            return tex;
        }

        private static Texture2D BuildSolid(Color c)
        {
            Texture2D tex = New(1, 1, TextureWrapMode.Clamp, UnityEngine.FilterMode.Point);
            tex.SetPixel(0, 0, c);
            tex.Apply(false);
            return tex;
        }

        private static Texture2D New(int w, int h, TextureWrapMode wrap, UnityEngine.FilterMode filter)
        {
            return new Texture2D(w, h, TextureFormat.RGBA32, false)
            {
                wrapMode = wrap,
                filterMode = filter,
                hideFlags = HideFlags.HideAndDontSave
            };
        }

        // ---- the painter ----

        private sealed class Painter
        {
            public bool MirrorX, MirrorY, Transpose;

            private readonly int _w, _h;
            private readonly float[] _a;
            private readonly float[] _z;

            public Painter(int w, int h)
            {
                _w = w;
                _h = h;
                _a = new float[w * h];
                _z = new float[w * h];
            }

            private void Put(float fx, float fy, float a, float z)
            {
                if (a <= 0f) return;

                if (Transpose) { float t = fx; fx = fy; fy = t; }
                int x = Mathf.RoundToInt(fx);
                int y = Mathf.RoundToInt(fy);
                if (MirrorX) x = _w - 1 - x;
                if (MirrorY) y = _h - 1 - y;
                if (x < 0 || y < 0 || x >= _w || y >= _h) return;

                int i = y * _w + x;
                if (a > _a[i]) _a[i] = a;
                if (z > _z[i]) _z[i] = z;
            }

            public void Disc(float cx, float cy, float r)
            {
                if (r <= 0f) return;
                int x0 = Mathf.FloorToInt(cx - r - 1f), x1 = Mathf.CeilToInt(cx + r + 1f);
                int y0 = Mathf.FloorToInt(cy - r - 1f), y1 = Mathf.CeilToInt(cy + r + 1f);

                for (int y = y0; y <= y1; y++)
                {
                    for (int x = x0; x <= x1; x++)
                    {
                        float dx = x - cx, dy = y - cy;
                        float d = Mathf.Sqrt(dx * dx + dy * dy);
                        float a = Mathf.Clamp01(r + 0.5f - d);
                        if (a <= 0f) continue;
                        Put(x, y, a, Mathf.Sqrt(Mathf.Max(0f, 1f - (d / r) * (d / r))));
                    }
                }
            }

            public void Lozenge(float cx, float cy, float r)
            {
                int x0 = Mathf.FloorToInt(cx - r - 1f), x1 = Mathf.CeilToInt(cx + r + 1f);
                int y0 = Mathf.FloorToInt(cy - r - 1f), y1 = Mathf.CeilToInt(cy + r + 1f);

                for (int y = y0; y <= y1; y++)
                {
                    for (int x = x0; x <= x1; x++)
                    {
                        float d = Mathf.Abs(x - cx) + Mathf.Abs(y - cy);
                        float a = Mathf.Clamp01(r + 0.5f - d);
                        if (a <= 0f) continue;
                        Put(x, y, a, Mathf.Sqrt(Mathf.Max(0f, 1f - (d / r) * (d / r))));
                    }
                }
            }

            public void Taper(Vector2 a, Vector2 b, float w0, float w1)
            {
                int steps = Mathf.Max(8, Mathf.CeilToInt(Vector2.Distance(a, b) * 3f));
                for (int i = 0; i <= steps; i++)
                {
                    float t = i / (float)steps;
                    Vector2 p = Vector2.Lerp(a, b, t);
                    Disc(p.x, p.y, Mathf.Lerp(w0, w1, t));
                }
            }

            public void Bezier(Vector2 a, Vector2 b, Vector2 c, float w0, float w1)
            {
                int steps = Mathf.Max(16, Mathf.CeilToInt((Vector2.Distance(a, b) + Vector2.Distance(b, c)) * 3f));
                for (int i = 0; i <= steps; i++)
                {
                    float t = i / (float)steps;
                    float u = 1f - t;
                    Vector2 p = u * u * a + 2f * u * t * b + t * t * c;
                    Disc(p.x, p.y, Mathf.Lerp(w0, w1, t));
                }
            }

            public void Spiral(Vector2 eye, float r0, float growth, float t0, float t1, float phase, float w0, float w1, bool mirror = false)
            {
                int steps = Mathf.Max(48, Mathf.CeilToInt((t1 - t0) * 40f));
                for (int i = 0; i <= steps; i++)
                {
                    float k = i / (float)steps;
                    float t = Mathf.Lerp(t0, t1, k);
                    float r = r0 * Mathf.Exp(growth * t);
                    float ang = t + phase;
                    float dx = Mathf.Cos(ang) * r;
                    float dy = Mathf.Sin(ang) * r;
                    if (mirror) dx = -dx;
                    Disc(eye.x + dx, eye.y + dy, Mathf.Lerp(w0, w1, k));
                }
            }

            public void RailPixel(int x, int y, float d, float half)
            {
                float a = Mathf.Clamp01(half + 0.5f - d);
                if (a <= 0f) return;
                Put(x, y, a, Mathf.Sqrt(Mathf.Max(0f, 1f - (d / half) * (d / half))));
            }

            public void RailElbow(float mid, float half, float centre)
            {
                float r = centre - mid;

                for (int y = 0; y < _h; y++)
                {
                    for (int x = 0; x < _w; x++)
                    {
                        float d;
                        if (x <= centre && y <= centre)
                        {
                            float dx = x - centre, dy = y - centre;
                            d = Mathf.Abs(Mathf.Sqrt(dx * dx + dy * dy) - r);
                        }
                        else if (y <= centre) d = Mathf.Abs(y - mid);
                        else if (x <= centre) d = Mathf.Abs(x - mid);
                        else d = Mathf.Min(Mathf.Abs(y - mid), Mathf.Abs(x - mid));

                        RailPixel(x, y, d, half);
                    }
                }
            }

            public Texture2D Bake()
            {
                Texture2D tex = New(_w, _h, TextureWrapMode.Clamp, UnityEngine.FilterMode.Bilinear);
                Color[] px = new Color[_w * _h];

                for (int y = 0; y < _h; y++)
                {
                    for (int x = 0; x < _w; x++)
                    {
                        int i = y * _w + x;
                        float a = _a[i];
                        int o = (_h - 1 - y) * _w + x;

                        if (a <= 0f) { px[o] = Color.clear; continue; }

                        float s = (Z(x - 1, y) - Z(x + 1, y)) + (Z(x, y - 1) - Z(x, y + 1));
                        float shade = Mathf.Clamp01(0.42f + 0.50f * s + 0.18f * _z[i]);
                        Color c = shade < 0.5f
                            ? Color.Lerp(GoldDeep, Gold, shade * 2f)
                            : Color.Lerp(Gold, GoldBright, (shade - 0.5f) * 2f);

                        px[o] = new Color(c.r, c.g, c.b, a);
                    }
                }

                tex.SetPixels(px);
                tex.Apply(false);
                return tex;
            }

            private float Z(int x, int y)
            {
                return _z[Mathf.Clamp(y, 0, _h - 1) * _w + Mathf.Clamp(x, 0, _w - 1)];
            }
        }
    }
}
