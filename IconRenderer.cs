using System;
using UnityEngine;
using UnityEngine.Rendering;

namespace AwayFromHome
{
    // Bakes a build-menu icon by photographing the Keeper Stone's own mesh at registration time.
    //
    // Why render rather than ship a PNG: the icon has to match whatever the bundle currently holds. An
    // authored PNG is a second asset to keep in sync with the mesh, and it silently goes stale the first
    // time the art is regenerated. This cannot.
    //
    // It photographs a BARE MeshFilter+MeshRenderer built from scratch - never an Instantiate of the
    // prefab. Instantiating the real thing would wake its ZNetView and spawn a live networked entity at
    // world origin, the same trap KeeperStone's cloning notes describe.
    //
    // THE ALPHA TRAP. The obvious implementation - clear to transparent, render, read back RGBA - yields
    // a completely blank icon in Valheim, which is exactly what v1.0.0 shipped. Valheim renders DEFERRED,
    // and in the built-in deferred path the alpha channel of the target carries lighting data, not
    // coverage: geometry draws correctly in RGB while alpha comes back 0, so every pixel reads as
    // transparent and the tile is empty. The Sprite exists (afh_diag says icon=set) and shows nothing.
    //
    // So coverage is DERIVED rather than trusted. The mesh is photographed twice, once on opaque black
    // and once on opaque white, and alpha comes from the difference. For a pixel of colour C with true
    // coverage a:  black pass = C*a,  white pass = C*a + (1-a),  so  white - black = 1-a  and the
    // arithmetic is exact for opaque, transparent and partial pixels alike. Colour is then recovered by
    // unpremultiplying the black pass. This needs nothing from the render pipeline except that it draw
    // the same geometry twice, which is the one thing it is guaranteed to do.
    public static class IconRenderer
    {
        // 30 is Valheim's own "skybox/effects" scratch layer in practice; what matters is only that the
        // camera and the light both restrict themselves to it, so nothing in the live scene is
        // photographed and nothing in the scene is lit by our light.
        private const int Layer = 30;
        private const int Size = 128;

        // Below this fraction of visibly-covered pixels the render is treated as having drawn nothing at
        // all (wrong framing, culled, or a shader that no-opped) rather than as a legitimately small icon.
        private const float MinCoverage = 0.02f;
        // A silhouette that came back essentially black means the game shader ran but had none of the
        // scene globals it wanted. Recognisable shape, unusable picture - worth a second attempt unlit.
        private const float MinLuminance = 0.02f;

        // Reported by afh_diag: "the icon is blank" is otherwise indistinguishable from "the icon is fine
        // and the menu is wrong", and only one of those is worth debugging.
        public static float LastCoverage { get; private set; }
        public static float LastLuminance { get; private set; }
        public static string LastPath { get; private set; } = "not attempted";

        public static Sprite Render(Mesh mesh, Material material)
        {
            // A dedicated server has no graphics device; RenderTexture work there either no-ops or
            // throws, and a headless box has no build menu to need an icon for anyway.
            if (mesh == null) { LastPath = "no mesh"; return null; }
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null) { LastPath = "headless - skipped"; return null; }

            // Preferred: the piece's real material, so the icon matches the thing in world.
            Sprite sprite = TryRender(mesh, material, "piece material");
            if (sprite != null) return sprite;

            // Fallback: an unlit material owes the scene nothing - no lights, no fog, no globals - so it
            // draws even when the game shader will not. Flatter, but a flat mushroom beats an empty tile.
            Material unlit = BuildUnlitMaterial(material);
            if (unlit != null)
            {
                sprite = TryRender(mesh, unlit, "unlit fallback");
                if (sprite != null) return sprite;
            }

            return null;
        }

        private static Material BuildUnlitMaterial(Material source)
        {
            // Shaders not referenced by any shipped asset are stripped from a built player, so none of
            // these is guaranteed to exist. Try in descending order of how much we want it.
            foreach (string name in new[] { "Unlit/Texture", "Legacy Shaders/Diffuse", "Sprites/Default", "Standard" })
            {
                Shader s = Shader.Find(name);
                if (s == null) continue;

                var m = new Material(s) { name = "AFH_IconFallback" };
                // Carry the albedo across if the real material had one, so the fallback is still the
                // right colour rather than plain white.
                if (source != null)
                {
                    foreach (string prop in new[] { "_MainTex", "_BaseMap", "_MainTexture", "_BaseColorTexture" })
                    {
                        if (!source.HasProperty(prop)) continue;
                        Texture t = source.GetTexture(prop);
                        if (t == null) continue;
                        if (m.HasProperty("_MainTex")) m.SetTexture("_MainTex", t);
                        else if (m.HasProperty("_BaseMap")) m.SetTexture("_BaseMap", t);
                        break;
                    }
                }
                return m;
            }
            return null;
        }

        private static Sprite TryRender(Mesh mesh, Material material, string label)
        {
            if (material == null) return null;

            GameObject camGo = null, modelGo = null, lightGo = null;
            RenderTexture rt = null;
            RenderTexture prevActive = RenderTexture.active;
            Texture2D onBlack = null, onWhite = null;

            try
            {
                Bounds b = mesh.bounds;
                float radius = Mathf.Max(b.extents.magnitude, 0.01f);

                modelGo = new GameObject("AFH_IconModel") { layer = Layer };
                modelGo.AddComponent<MeshFilter>().sharedMesh = mesh;
                MeshRenderer mr = modelGo.AddComponent<MeshRenderer>();
                mr.sharedMaterial = material;
                mr.shadowCastingMode = ShadowCastingMode.Off;
                mr.receiveShadows = false;
                // Park it far from the world so nothing real ends up in frame, with the mesh's own centre
                // landing exactly on the pivot we aim at.
                modelGo.transform.position = new Vector3(0f, 20000f, 0f) - b.center;
                // Three-quarter view: straight-on would flatten the caps into the stalk.
                modelGo.transform.rotation = Quaternion.Euler(0f, 30f, 0f);

                lightGo = new GameObject("AFH_IconLight") { layer = Layer };
                Light light = lightGo.AddComponent<Light>();
                light.type = LightType.Directional;
                light.intensity = 1.25f;
                light.cullingMask = 1 << Layer;   // never light the real scene
                lightGo.transform.rotation = Quaternion.Euler(35f, -35f, 0f);

                Vector3 pivot = new Vector3(0f, 20000f, 0f);

                camGo = new GameObject("AFH_IconCam") { layer = Layer };
                Camera cam = camGo.AddComponent<Camera>();
                cam.orthographic = true;
                cam.orthographicSize = radius * 1.05f;
                cam.cullingMask = 1 << Layer;     // never photograph the real scene
                cam.clearFlags = CameraClearFlags.SolidColor;
                cam.nearClipPlane = 0.01f;
                cam.farClipPlane = radius * 8f;
                cam.enabled = false;              // we drive it manually with Render()
                // Forward, explicitly. The deferred path is what poisons the alpha channel; the two-pass
                // difference below survives it either way, but forward also keeps the colour honest.
                cam.renderingPath = RenderingPath.Forward;
                cam.allowHDR = false;
                cam.allowMSAA = false;
                // Looking slightly down on it, the angle a build menu tile reads best at.
                camGo.transform.position = pivot + Quaternion.Euler(12f, 0f, 0f) * new Vector3(0f, 0f, -radius * 3f);
                camGo.transform.LookAt(pivot);

                rt = RenderTexture.GetTemporary(Size, Size, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
                cam.targetTexture = rt;

                onBlack = Shoot(cam, rt, Color.black);
                onWhite = Shoot(cam, rt, Color.white);

                Texture2D composed = Compose(onBlack, onWhite);
                if (composed == null)
                {
                    Plugin.Log.LogWarning($"AwayFromHome: icon render via {label} drew {LastCoverage:P1} coverage at {LastLuminance:F3} luminance - rejecting it.");
                    return null;
                }

                LastPath = label;
                Plugin.Log.LogInfo($"AwayFromHome: rendered the Keeper Stone's icon via {label} ({LastCoverage:P1} coverage, {LastLuminance:F2} luminance).");

                var sprite = Sprite.Create(composed, new Rect(0, 0, Size, Size), new Vector2(0.5f, 0.5f));
                // The icon is built once, during registration, and must outlive every scene change after
                // it. An ordinary Texture2D/Sprite is destroyed on load, which leaves Piece.m_icon holding
                // a live Sprite whose texture is gone - a blank tile that still reports icon=set.
                sprite.hideFlags = HideFlags.HideAndDontSave;
                return sprite;
            }
            catch (Exception ex)
            {
                Plugin.Log.LogError($"AwayFromHome: rendering the Keeper Stone's icon via {label} failed (non-fatal). Reason: {ex}");
                return null;
            }
            finally
            {
                RenderTexture.active = prevActive;
                if (rt != null) RenderTexture.ReleaseTemporary(rt);
                if (onBlack != null) UnityEngine.Object.DestroyImmediate(onBlack);
                if (onWhite != null) UnityEngine.Object.DestroyImmediate(onWhite);
                if (camGo != null) UnityEngine.Object.DestroyImmediate(camGo);
                if (modelGo != null) UnityEngine.Object.DestroyImmediate(modelGo);
                if (lightGo != null) UnityEngine.Object.DestroyImmediate(lightGo);
            }
        }

        // One exposure against a known opaque backdrop. Opaque on purpose: a transparent clear is what
        // the deferred path cannot report back honestly.
        private static Texture2D Shoot(Camera cam, RenderTexture rt, Color background)
        {
            cam.backgroundColor = new Color(background.r, background.g, background.b, 1f);
            cam.Render();

            RenderTexture.active = rt;
            var tex = new Texture2D(Size, Size, TextureFormat.RGBA32, false, false);
            tex.ReadPixels(new Rect(0, 0, Size, Size), 0, 0);
            tex.Apply(false, false);
            return tex;
        }

        // Recovers colour and coverage from the two exposures. Returns null when the result is not worth
        // showing, so the caller can try a different material rather than install a blank tile.
        private static Texture2D Compose(Texture2D onBlack, Texture2D onWhite)
        {
            if (onBlack == null || onWhite == null) return null;

            Color[] blk = onBlack.GetPixels();
            Color[] wht = onWhite.GetPixels();
            if (blk.Length != wht.Length) return null;

            var outPx = new Color[blk.Length];
            int covered = 0;
            float lumaSum = 0f;

            for (int i = 0; i < blk.Length; i++)
            {
                // white - black == 1 - alpha, averaged over the channels to shrug off dither and any
                // one-channel compression artefact.
                float diff = ((wht[i].r - blk[i].r) + (wht[i].g - blk[i].g) + (wht[i].b - blk[i].b)) / 3f;
                float alpha = Mathf.Clamp01(1f - diff);

                if (alpha <= 0.004f) { outPx[i] = new Color(0f, 0f, 0f, 0f); continue; }

                // The black pass already holds colour premultiplied by coverage; undo that.
                Color c = blk[i] / alpha;
                outPx[i] = new Color(Mathf.Clamp01(c.r), Mathf.Clamp01(c.g), Mathf.Clamp01(c.b), alpha);

                if (alpha > 0.05f)
                {
                    covered++;
                    lumaSum += 0.2126f * outPx[i].r + 0.7152f * outPx[i].g + 0.0722f * outPx[i].b;
                }
            }

            LastCoverage = (float)covered / blk.Length;
            LastLuminance = covered > 0 ? lumaSum / covered : 0f;

            if (LastCoverage < MinCoverage) return null;    // nothing drew
            if (LastLuminance < MinLuminance) return null;  // drew, but as a black silhouette

            var tex = new Texture2D(Size, Size, TextureFormat.RGBA32, false, false)
            {
                name = "AFH_KeeperStone_icon",
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
                hideFlags = HideFlags.HideAndDontSave
            };
            tex.SetPixels(outPx);
            tex.Apply(false, false);
            return tex;
        }
    }
}
