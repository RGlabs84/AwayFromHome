using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace AwayFromHome
{
    // The Keeper Stone: the buildable that IS a site. Placing one registers the ground it stands on;
    // destroying it unregisters. There is no add/remove command and no registry file - the piece's own
    // ZDO is the record, which is why this replaced the v0.0.1 menu entirely.
    //
    // Registered WITHOUT Jotunn, matching 10 of the 14 shipping mods in this stable (Runic markets
    // "No Jotunn required" as a feature) and following Runic\Core\PrefabCloner.cs, which already solved
    // the three traps this path has:
    //
    //   1. ZNetScene.m_prefabs is read EXACTLY ONCE, inside ZNetScene.Awake, to build m_namedPrefabs.
    //      Appending to m_prefabs afterwards registers nothing - m_namedPrefabs must be written directly.
    //   2. Object.Instantiate at runtime produces a LIVE object: ZNetView.Awake reaches CreateNewZDO and
    //      spawns a real networked entity at world origin. The only safe clone is one instantiated
    //      DIRECTLY INTO an already-inactive parent. (ZNetView.m_forceDisableInit is not an alternative -
    //      it destroys the ZNetView.)
    //   3. m_namedPrefabs.Add throws on a duplicate hash, and an exception inside ZNetScene.Awake also
    //      skips the ZDOMan.m_onZDODestroyed hookup and the "SpawnObject" RPC registration - a bricked
    //      scene, not a missing piece. Collisions are checked, never risked.
    //
    // MUST RUN ON THE SERVER TOO. If a dedicated server cannot resolve a prefab hash,
    // ZNetScene.CreateObjectsSorted does not skip the object - it calls ZDOMan.DestroyZDO and the ZDO is
    // gone permanently. A client-only install would silently eat players' Keeper Stones.
    public static class KeeperStone
    {
        public const string PrefabName = "AFH_KeeperStone";   // no '(' and no space - see IsNameSafe
        public const string DisplayName = "Keeper Stone";   // English, for logs; players see NameToken
        public const string NameToken = "$afh_stone_name";
        private const string DonorPrefab = "sign_notext";     // Piece + ZNetView + WearNTear, zero behaviour components to strip
        private const string BundleName = "awayfromhome_kit";
        private const string MeshAsset = "keeperstone";
        private const string AlbedoAsset = "keeperstone_albedo";
        private const string NormalAsset = "keeperstone_normal";
        private const string EmissiveAsset = "keeperstone_emissive";
        private const string HolderName = "AwayFromHome_PrefabContainer";

        // The authored mesh is ~1.90 units tall, and a Valheim unit is roughly a metre - so 1.0 puts the
        // caps a little above head height, which is the intent for a waypost you spot across a field.
        // Kept as one named constant because "the stone is the wrong size" is the single most likely
        // thing to need tuning after seeing it in world.
        private const float StoneScale = 1.0f;

        // How far to lift the mesh so it SITS on the ground instead of being centred in it.
        //
        // Derived from the mesh, never hard-coded - that is the whole point. A Valheim piece's origin is
        // the point placed on the terrain surface, and this mesh is authored around its own CENTRE
        // (bounds.center is exactly (0,0,0)), so drawn unmodified precisely half of it is underground.
        // Guessing the number failed twice in both directions: 0 buried it to the caps, 1.5 floated it.
        // The correct lift is simply however far the mesh's lowest point sits below its own origin, which
        // for this mesh works out at 0.95 - and which stays correct on its own if the art is ever
        // regenerated at a different height or with a different pivot.
        private static float GroundOffset =>
            IsAlive(_mesh) ? -_mesh.bounds.min.y * StoneScale : 0f;

        public static int PrefabHash { get; private set; }

        private static GameObject _holder;
        private static GameObject _clone;
        private static AssetBundle _bundle;
        private static Mesh _mesh;
        private static Texture2D _albedo;
        private static Texture2D _normal;
        private static Texture2D _emissive;

        private static bool IsAlive(UnityEngine.Object o) => !ReferenceEquals(o, null) && o != null;

        // Inactive BEFORE anything is parented to it: a child parented to an active object runs its
        // Awake immediately, and deactivating afterwards is far too late.
        private static GameObject Holder
        {
            get
            {
                if (IsAlive(_holder)) return _holder;
                _holder = new GameObject(HolderName);
                _holder.SetActive(false);
                UnityEngine.Object.DontDestroyOnLoad(_holder);
                return _holder;
            }
        }

        /// <summary>
        /// The inactive, DontDestroyOnLoad parent everything this mod pre-builds hangs from. Exposed so
        /// other files (KeeperStoneRing's harvested ring template) can park a clone somewhere it will not
        /// wake, render, or be swept up by a scene change, instead of each inventing its own holder.
        /// </summary>
        public static GameObject PrefabHolder => Holder;

        /// <summary>
        /// No graphics device - a dedicated server. Used only to caption log lines whose "failure" is
        /// the expected outcome there, never to change what the mod actually does.
        /// </summary>
        private static bool Headless =>
            SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null;

        // ---- asset bundle ----

        private static bool LoadBundle()
        {
            if (IsAlive(_bundle)) return true;
            try
            {
                Assembly asm = Assembly.GetExecutingAssembly();
                string res = asm.GetManifestResourceNames().FirstOrDefault(n => n.EndsWith(BundleName, StringComparison.Ordinal));
                if (res == null)
                {
                    Plugin.Log.LogError($"AwayFromHome: embedded asset bundle '{BundleName}' not found in the assembly. The Keeper Stone cannot be built.");
                    return false;
                }
                using (Stream s = asm.GetManifestResourceStream(res))
                {
                    _bundle = AssetBundle.LoadFromStream(s);
                }
                if (!IsAlive(_bundle)) { Plugin.Log.LogError("AwayFromHome: asset bundle failed to load."); return false; }

                _mesh = _bundle.LoadAsset<Mesh>(MeshAsset);
                _albedo = _bundle.LoadAsset<Texture2D>(AlbedoAsset);
                _normal = _bundle.LoadAsset<Texture2D>(NormalAsset);
                _emissive = _bundle.LoadAsset<Texture2D>(EmissiveAsset);
                if (!IsAlive(_mesh)) { Plugin.Log.LogError($"AwayFromHome: mesh '{MeshAsset}' missing from the bundle."); return false; }
                if (!IsAlive(_albedo)) Plugin.Log.LogWarning($"AwayFromHome: albedo '{AlbedoAsset}' missing from the bundle - the stone will use the donor's own texture.");
                // Both are enhancements, not requirements - the stone renders without either.
                if (!IsAlive(_normal)) Plugin.Log.LogWarning($"AwayFromHome: normal map '{NormalAsset}' missing from the bundle - the stone will render flat. Rebuild the bundle.");
                // Expected, not a fault: the generated emissive map is empty, so the builder deliberately
                // does not ship it (see ShipEmissive in KeeperStoneBundleBuilder). RuneGlow detects the
                // absence and switches the pulse OFF - dimming an unmasked glow was tried and rejected,
                // because it lights the whole model rather than the rune cuts and reads as a stone made
                // of blue light. The mushroom keeps its own colour instead.
                if (!IsAlive(_emissive)) Plugin.Log.LogInfo($"AwayFromHome: no emissive mask in the bundle - the rune pulse stays off, so the stone shows its own colours.");
                return true;
            }
            catch (Exception ex)
            {
                Plugin.Log.LogError($"AwayFromHome: loading the asset bundle failed. Reason: {ex}");
                return false;
            }
        }

        // ---- registration ----

        private static bool ObjectDbReady()
        {
            // Probing a known vanilla item, not a null check: ObjectDB.Awake fires FIRST for the
            // main-menu DB, whose m_items is empty. Latching on that gives an ObjectDB with no items.
            return ObjectDB.instance != null && ObjectDB.instance.GetItemPrefab("Wood") != null;
        }

        // Re-entrant and idempotent by design. ObjectDB.Awake and ZNetScene.Awake have no guaranteed
        // order, so every hook calls this and it works out for itself what is possible yet.
        public static void TryRegister()
        {
            try
            {
                if (ZNetScene.instance == null || !ObjectDbReady()) return;

                // Not part of the Keeper Stone, but it wants exactly the same moment: both ZNetScene and
                // ObjectDB populated, and re-entrant so it does not matter which hook gets here first.
                BlastFurnaceOres.Apply();

                if (!EnsureClone()) return;
                // 1.0.19: the store template goes on BEFORE the prefab is listed in ZNetScene, so a mod that scans the
                // prefab list for containers (Wonderland's vacuum) finds the stone the first time it looks.
                KeeperStore.EnsureTemplate(_clone);
                ApplyCost();   // every pass: the clone outlives a world, and the next world's ObjectDB may know other items
                RegisterInZNetScene();
                AddToHammer();

                // Both of these copy art off prefabs that only exist once ZNetScene is populated, which is
                // exactly here. Both are cosmetic and both fail soft: no chest look means plainer slots,
                // no ring template means no leash circle, and neither stops the stone keeping a site.
                KeeperStore.HarvestChestLook();
                KeeperStoneRing.HarvestTemplate();
            }
            catch (Exception ex)
            {
                Plugin.Log.LogError($"AwayFromHome: registering the Keeper Stone failed (the mod keeps working, the piece will be missing). Reason: {ex}");
            }
        }

        private static bool EnsureClone()
        {
            if (IsAlive(_clone)) return true;
            if (!LoadBundle()) return false;

            GameObject donor = ZNetScene.instance.GetPrefab(DonorPrefab);
            if (!IsAlive(donor))
            {
                Plugin.Log.LogError($"AwayFromHome: donor prefab '{DonorPrefab}' not found - cannot build the Keeper Stone.");
                return false;
            }

            if (PrefabName.IndexOf('(') >= 0 || PrefabName.IndexOf(' ') >= 0)
            {
                // ItemDrop.GetPrefabName truncates at the first '(' or ' ' while ZNetScene and ObjectDB
                // hash the whole string, so the two registers would disagree.
                Plugin.Log.LogError($"AwayFromHome: prefab name '{PrefabName}' contains '(' or a space - refusing to register.");
                return false;
            }

            // Instantiate straight into the inactive holder so nothing wakes up. Rename immediately:
            // Unity appends "(Clone)", and the prefab hash is taken from the GameObject's name.
            _clone = UnityEngine.Object.Instantiate(donor, Holder.transform, false);
            _clone.name = PrefabName;
            PrefabHash = PrefabName.GetStableHashCode();

            SwapVisual(_clone);
            ConfigurePiece(_clone);
            ApplyCost();
            return true;
        }

        // Replaces the donor's mesh and texture, keeping the donor's MATERIAL as the base - that is
        // Valheim's own shader, so the stone lights, fogs and takes weather exactly like vanilla and can
        // never render pink from a pipeline mismatch. (Avalor's builder documents the same reasoning.)
        private static void SwapVisual(GameObject go)
        {
            // DonorPrefab is sign_notext, whose only renderer is safe to take by position. If this ever
            // changes donors, take that seriously first: LetItGrow's donors (wood_pole2, piece_chest_wood)
            // gained a snow-cap child as their FIRST MeshRenderer in 1.0, so picking "the first renderer"
            // silently painted their clone with the snow shell's vertex-extrusion shader instead of the
            // real material - shredded geometry, no error. Select by shader name (keep Custom/Piece,
            // reject "Valheim/Snow Mesh"), never by hierarchy order, the moment DonorPrefab changes.
            MeshFilter mf = go.GetComponentInChildren<MeshFilter>(true);
            MeshRenderer mr = go.GetComponentInChildren<MeshRenderer>(true);
            if (!IsAlive(mf) || !IsAlive(mr))
            {
                Plugin.Log.LogWarning("AwayFromHome: donor has no MeshFilter/MeshRenderer - the Keeper Stone will look like a sign.");
                return;
            }

            // THE DONOR IS A FLAT PLANK. sign_notext's renderer child carries a non-uniform localScale
            // (and its own offset/rotation) that squashes a unit shape into a signboard - inheriting it
            // flattens our mesh into a pancake, which is exactly what it looked like in game. Reset the
            // whole local transform so the mesh is drawn at its authored 0.87 x 1.90 x 0.83 size.
            Plugin.Log.LogInfo($"AwayFromHome: donor renderer transform was pos={mf.transform.localPosition} rot={mf.transform.localEulerAngles} scale={mf.transform.localScale} (resetting).");
            mf.sharedMesh = _mesh;
            mf.transform.localPosition = new Vector3(0f, GroundOffset, 0f);
            Plugin.Log.LogInfo($"AwayFromHome: mesh bounds min.y={_mesh.bounds.min.y:0.00}, so lifting the stone {GroundOffset:0.00}m to stand its base on the ground.");
            mf.transform.localRotation = Quaternion.identity;
            mf.transform.localScale = Vector3.one * StoneScale;
            go.transform.localScale = Vector3.one;

            if (IsAlive(_albedo) || IsAlive(_normal) || IsAlive(_emissive))
            {
                Material m = new Material(mr.sharedMaterial) { name = "AFH_KeeperStone_mat" };

                string bound = Bind(m, _albedo, "_MainTex", "_MainTexture", "_BaseMap", "_BaseColorTexture");
                // Valheim's piece shaders use the standard built-in names, but which ones exist varies by
                // shader, so every slot is probed and what actually landed is logged - a normal map bound
                // to nothing looks identical to no normal map at all, and only the log tells them apart.
                bound += Bind(m, _normal, "_BumpMap", "_NormalMap", "_NormalTex");
                bound += Bind(m, _emissive, "_EmissionMap", "_EmissiveTex", "_EmissionTex");

                if (IsAlive(_normal) && m.HasProperty("_BumpScale")) m.SetFloat("_BumpScale", 1f);
                if (IsAlive(_emissive))
                {
                    // Without the keyword the built-in pipeline strips the emission pass entirely and
                    // RuneGlow's _EmissionColor writes go nowhere.
                    m.EnableKeyword("_EMISSION");
                    if (m.HasProperty("_EmissionColor")) m.SetColor("_EmissionColor", Color.white);
                }

                NeutraliseDonorSurface(m);

                mr.sharedMaterials = new[] { m };
                // On a headless server every one of these binds "fails", and none of it means anything:
                // with no graphics device Valheim's shaders do not load, the donor material falls back to
                // Hidden/InternalErrorShader, and that fallback declares NO properties at all - so every
                // HasProperty check misses and the line reads as a total binding failure on a server that
                // is not drawing anything in the first place. Labelled here rather than left to the
                // reader, because this exact line has been mistaken for the cause of an appearance bug.
                Plugin.Log.LogInfo(
                    $"AwayFromHome: Keeper Stone material '{m.shader?.name}' bound:{(string.IsNullOrEmpty(bound) ? " NOTHING - none of the expected texture slots exist on this shader" : bound)}" +
                    (Headless ? " (no graphics device - shaders do not load headlessly, so this says nothing about how a client renders the stone)" : ""));
                DumpMaterial(m);
            }

            // The bundled mesh is authored around its own origin; the donor's collider is a sign's.
            // Rebuild the box collider from the real bounds so placement and hit detection match what
            // the player sees.
            BoxCollider box = go.GetComponentInChildren<BoxCollider>(true);
            if (IsAlive(box) && IsAlive(_mesh))
            {
                // Same flattening trap as the renderer: a collider sitting on a squashed transform gives
                // a hitbox the shape of a sign no matter what numbers go into center/size.
                box.transform.localScale = Vector3.one;
                box.size = _mesh.bounds.size * StoneScale;

                // The hitbox has to follow the mesh up. If the collider happens to live on the SAME
                // transform as the renderer it has already been moved by the localPosition above and
                // adding the offset again would put it at double height; only a collider on some other
                // transform needs it folded into its centre.
                Vector3 centre = _mesh.bounds.center * StoneScale;
                if (box.transform != mf.transform) centre += new Vector3(0f, GroundOffset, 0f);
                box.center = centre;
            }

            go.AddComponent<RuneGlow>();
            if (go.GetComponent<KeeperStoneHover>() == null) go.AddComponent<KeeperStoneHover>();

            // The centrepiece components, added here beside the others rather than on the donor, so the
            // whole of what makes a Keeper Stone a Keeper Stone is visible in one place. KeeperStore
            // deliberately builds its Container from Start rather than being a prefab component - see the
            // header of KeeperStore.cs for the three silent failures that arrangement exists to avoid.
            if (go.GetComponent<KeeperStore>() == null) go.AddComponent<KeeperStore>();
            if (go.GetComponent<KeeperFeeder>() == null) go.AddComponent<KeeperFeeder>();
            if (go.GetComponent<KeeperSupply>() == null) go.AddComponent<KeeperSupply>();
            if (go.GetComponent<KeeperStoneRing>() == null) go.AddComponent<KeeperStoneRing>();
        }

        // Writes one texture into the first property the shader actually has, and reports which. Returns
        // "" when there was nothing to bind or nowhere to put it, so the caller's summary line reads as
        // the full truth about what this material ended up carrying.
        private static string Bind(Material m, Texture2D tex, params string[] props)
        {
            if (!IsAlive(tex)) return "";
            foreach (string prop in props)
            {
                if (!m.HasProperty(prop)) continue;
                m.SetTexture(prop, tex);
                return $" {prop}={tex.name}";
            }
            return $" [{tex.name} HAS NOWHERE TO GO - tried {string.Join("/", props)}]";
        }

        // THE STONE WAS COMING OUT GLASSY AND PALE, AND THIS IS WHY.
        //
        // The material is cloned from the donor so it keeps Valheim's own shader - but a clone keeps the
        // donor's ENTIRE surface description, not just its shader. sign_notext is a varnished wooden
        // signboard: it carries its own metallic/gloss settings and, on most Valheim piece shaders, its
        // own gloss MAP. Only the albedo, normal and emission slots were being overwritten, so every stone
        // was being lit as though it were varnished wood, with the sign's gloss map sampled through a
        // totem's completely unrelated UVs. Grey-blue albedo + high specular + arbitrary gloss patches is
        // exactly the pale, wet, faceted look that kept getting reported as "blue/grey crap" - and no
        // amount of editing the ALBEDO could ever have fixed it, which is why removing the tint did not.
        //
        // Cleared rather than replaced. The generated metallicRoughness map could be bound instead, but
        // glTF packs roughness in G / metalness in B while Unity's built-in pipeline wants smoothness in
        // alpha - a different repack per shader, and a wrong guess here is what produced this bug in the
        // first place. A matte, non-metallic stone is both correct for the object and impossible to get
        // subtly wrong.
        private static void NeutraliseDonorSurface(Material m)
        {
            try
            {
                // Every gloss/spec map name in use across Valheim's piece shaders and the built-in
                // pipeline. Anything still holding the DONOR's texture is describing the wrong object.
                string[] leftoverMaps =
                {
                    "_MetallicGlossMap", "_MetalGlossMap", "_SpecGlossMap", "_GlossMap",
                    "_OcclusionMap", "_ParallaxMap", "_DetailAlbedoMap", "_DetailNormalMap", "_DetailMask",
                    "_StyleTex", "_PaintMask", "_MossTex"
                };
                var cleared = new List<string>();
                foreach (string prop in leftoverMaps)
                {
                    if (!m.HasProperty(prop) || m.GetTexture(prop) == null) continue;
                    m.SetTexture(prop, null);
                    cleared.Add(prop);
                }

                // Matte stone. Smoothness stays slightly above zero so wet weather still reads on it -
                // a dead-flat zero looks like paper under Valheim's rain.
                var set = new List<string>();
                foreach (string prop in new[] { "_Metallic", "_MetalGloss", "_Metallicness" })
                    if (m.HasProperty(prop)) { m.SetFloat(prop, 0f); set.Add(prop + "=0"); }
                foreach (string prop in new[] { "_Glossiness", "_Smoothness", "_Gloss" })
                    if (m.HasProperty(prop)) { m.SetFloat(prop, 0.15f); set.Add(prop + "=0.15"); }

                // THE DONOR'S TINT. Custom/Piece multiplies _Color into _MainTex, so whatever colour
                // sign_notext was authored with silently re-tints our albedo. The glTF material declares
                // no baseColorFactor, which in glTF means white - so white is not a preference here, it is
                // literally what the asset specifies. Cloning a donor material and never resetting this is
                // the one remaining way the shipped texture could reach the screen recoloured.
                foreach (string prop in new[] { "_Color", "_BaseColor", "_TintColor" })
                    if (m.HasProperty(prop)) { m.SetColor(prop, Color.white); set.Add(prop + "=white"); }

                // VALHEIM'S PER-PIECE VALUE NOISE, and it is a real modification rather than a setting.
                // Custom/Piece samples _NoiseTex in world space and multiplies _ValueNoise worth of it into
                // the albedo. It exists so a wall of identical wooden panels does not read as tiled, and on
                // a vanilla piece it is invisibly correct. On a one-off hand-textured monument it is just a
                // dirty mottle laid over artwork that already has its own variation - the donor ships it at
                // 0.3, and it applies to every texel we bind. Zeroed so the stone shows the authored
                // texture and nothing else.
                foreach (string prop in new[] { "_ValueNoise", "_ValueNoiseVertex" })
                    if (m.HasProperty(prop)) { m.SetFloat(prop, 0f); set.Add(prop + "=0"); }

                // THE DONOR'S TEXTURE TILING, and this is the one the property dump could never show.
                // Every texture slot carries a hidden scale/offset pair (_MainTex_ST and friends) that the
                // shader applies to the mesh UVs before sampling. It is not a declared shader property, so
                // DumpMaterial's walk of the property table never listed it, and SetTexture does not touch
                // it - the clone keeps whatever sign_notext was authored with. A sign's plank texture is
                // TILED across a flat board; this asset is a single fragmented atlas mapped 1:1 onto 12,222
                // verts. Any scale other than (1,1) or offset other than (0,0) slides every UV island onto
                // the wrong part of the atlas, and with an atlas this fragmented the result is not a
                // stretched texture, it is confetti: hard-edged blue, cream and black patches scattered over
                // every surface, cap and stem alike - which is exactly what the in-world reports described
                // while the mesh, the UVs and the texture were all being proven byte-perfect. The glTF
                // material declares no KHR_texture_transform, so identity is what the asset specifies. The
                // old values are logged BEFORE the reset so a client log states what the donor had.
                var tiling = new List<string>();
                foreach (string prop in new[] { "_MainTex", "_BumpMap", "_EmissionMap", "_MetallicTex", "_MetallicGlossMap" })
                {
                    if (!m.HasProperty(prop)) continue;
                    Vector2 scale = m.GetTextureScale(prop), offset = m.GetTextureOffset(prop);
                    if (scale != Vector2.one || offset != Vector2.zero)
                        tiling.Add($"{prop} was scale={scale} offset={offset}");
                    m.SetTextureScale(prop, Vector2.one);
                    m.SetTextureOffset(prop, Vector2.zero);
                }
                set.Add(tiling.Count == 0
                    ? "texture tiling already identity"
                    : "texture tiling reset to identity (" + string.Join("; ", tiling.ToArray()) + ")");

                Plugin.Log.LogInfo(
                    $"AwayFromHome: neutralised the donor's surface - cleared [{(cleared.Count == 0 ? "nothing" : string.Join(", ", cleared.ToArray()))}], " +
                    $"set [{(set.Count == 0 ? "nothing" : string.Join(", ", set.ToArray()))}].");
            }
            catch (Exception ex)
            {
                Plugin.Log.LogWarning($"AwayFromHome: could not neutralise the donor surface (non-fatal, the stone may look glossy). Reason: {ex}");
            }
        }

        // Lists what the shader ACTUALLY offers, because every log this project has to debug from comes
        // off a HEADLESS SERVER, where the shader resolves to Hidden/InternalErrorShader and has none of
        // the real properties. That made "keeperstone_albedo HAS NOWHERE TO GO" look like a binding bug
        // when it is only ever an artefact of running with -nographics. This line is the one that tells
        // us what a real client sees, so appearance problems can be diagnosed from a client log instead
        // of by guessing at shader names.
        private static void DumpMaterial(Material m)
        {
            try
            {
                Shader sh = m.shader;
                if (sh == null) return;

                var textures = new List<string>();
                var numbers = new List<string>();
                // Colours were missing from this dump for the whole of 1.0.x, and their absence is exactly
                // what let the donor's _Color tint go unnoticed: the log proved _MainTex was bound and said
                // nothing about what got multiplied over it, so every appearance report was diagnosed
                // against a picture of the material with the tint cropped out.
                var colours = new List<string>();
                int count = sh.GetPropertyCount();
                for (int i = 0; i < count; i++)
                {
                    string name = sh.GetPropertyName(i);
                    switch (sh.GetPropertyType(i))
                    {
                        case UnityEngine.Rendering.ShaderPropertyType.Texture:
                            // The scale/offset ride along with each slot, and they were the last thing
                            // left unprinted - see NeutraliseDonorSurface for what that cost.
                            textures.Add($"{name}={(m.GetTexture(name) != null ? m.GetTexture(name).name : "-")}" +
                                         $"[st {m.GetTextureScale(name)}/{m.GetTextureOffset(name)}]");
                            break;
                        case UnityEngine.Rendering.ShaderPropertyType.Float:
                        case UnityEngine.Rendering.ShaderPropertyType.Range:
                            numbers.Add($"{name}={m.GetFloat(name):0.##}");
                            break;
                        case UnityEngine.Rendering.ShaderPropertyType.Color:
                        case UnityEngine.Rendering.ShaderPropertyType.Vector:
                            colours.Add($"{name}={m.GetColor(name)}");
                            break;
                    }
                }

                Plugin.Log.LogInfo($"AwayFromHome: shader '{sh.name}' textures: {string.Join(", ", textures.ToArray())}");
                Plugin.Log.LogInfo($"AwayFromHome: shader '{sh.name}' scalars: {string.Join(", ", numbers.ToArray())}");
                Plugin.Log.LogInfo($"AwayFromHome: shader '{sh.name}' colours: {string.Join(", ", colours.ToArray())}");
            }
            catch (Exception ex)
            {
                Plugin.Log.LogWarning($"AwayFromHome: could not dump the Keeper Stone material (non-fatal, diagnostics only). Reason: {ex}");
            }
        }

        // ---- the cost (1.0.17: the server's KeeperStoneCost setting, no longer fixed here) ----

        // Hud.SetupPieceInfo draws one requirement per slot of Hud.m_requirementItems, and vanilla's own pieces go to
        // four materials plus a crafting-station slot (the forge). Four is therefore known to fit; a fifth would be
        // drawn by nothing and charged all the same.
        public const int MaxCostEntries = 4;
        private const int MaxCostAmount = 999;

        // What was last applied and said, so the three registration hooks and ZNet.Start do not repeat one log line.
        private static string _costSaid;

        /// <summary>
        /// Splits a KeeperStoneCost value ("Mushroom:10,Stone:10") into item names and amounts. Pure text: it does not
        /// ask the game whether an item exists (BuildCost does), so the store-page generator and the tests can read a
        /// value the same way. Everything it leaves out is named in <paramref name="problems"/>.
        /// </summary>
        public static List<KeyValuePair<string, int>> ParseCost(string text, List<string> problems)
        {
            var parts = new List<KeyValuePair<string, int>>();
            if (string.IsNullOrWhiteSpace(text)) return parts;

            foreach (string raw in text.Split(','))
            {
                string entry = raw.Trim();
                if (entry.Length == 0) continue;

                int colon = entry.LastIndexOf(':');
                string name = colon > 0 ? entry.Substring(0, colon).Trim() : "";
                string count = colon > 0 ? entry.Substring(colon + 1).Trim() : "";
                if (name.Length == 0 || !int.TryParse(count, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out int amount))
                {
                    problems?.Add($"'{entry}' is not written Name:amount");
                    continue;
                }
                if (amount < 1)
                {
                    problems?.Add($"'{entry}' has an amount below 1");
                    continue;
                }
                if (parts.Any(p => string.Equals(p.Key, name, StringComparison.Ordinal)))
                {
                    problems?.Add($"'{name}' is listed twice (the first one counts)");
                    continue;
                }
                if (parts.Count >= MaxCostEntries)
                {
                    problems?.Add($"'{entry}' is past the {MaxCostEntries} items the build panel can show");
                    continue;
                }
                if (amount > MaxCostAmount)
                {
                    problems?.Add($"'{entry}' is over {MaxCostAmount} (charged as {MaxCostAmount})");
                    amount = MaxCostAmount;
                }
                parts.Add(new KeyValuePair<string, int>(name, amount));
            }
            return parts;
        }

        private static Piece.Requirement[] BuildCost(string text, List<string> problems)
        {
            var reqs = new List<Piece.Requirement>();
            foreach (KeyValuePair<string, int> part in ParseCost(text, problems))
            {
                GameObject prefab = ObjectDB.instance.GetItemPrefab(part.Key);
                ItemDrop drop = IsAlive(prefab) ? prefab.GetComponent<ItemDrop>() : null;
                if (!IsAlive(drop))
                {
                    problems?.Add($"'{part.Key}' is not an item this game knows (prefab names are case-sensitive)");
                    continue;
                }
                reqs.Add(new Piece.Requirement { m_resItem = drop, m_amount = part.Value, m_recover = true });
            }
            return reqs.ToArray();
        }

        private static string DescribeCost(Piece.Requirement[] reqs) =>
            reqs.Length == 0 ? "nothing" : string.Join(", ", reqs.Select(r => $"{r.m_amount} {r.m_resItem.gameObject.name}").ToArray());

        /// <summary>
        /// Puts the server's KeeperStoneCost on the Keeper Stone: the hammer's prefab, and every stone standing in a
        /// loaded zone, so what a stone gives back when it is taken down is always the cost that is set at that moment.
        /// </summary>
        /// <remarks>
        /// Re-entrant, and called from every place the answer can change: when the stone is first built
        /// (ConfigurePiece), on each registration pass and at ZNet.Start (another mod's items may only be in ObjectDB
        /// by then), and from the setting's own SettingChanged, which fires when the server's value arrives on a
        /// client, when an admin edits it live, and when a client leaves and gets its own value back.
        ///
        /// A VALUE WITH NOTHING USABLE IN IT FALLS BACK TO THE DEFAULT, never to an empty list: an empty m_resources
        /// is a free piece, and a typo in a config file must not be the way a server finds that out.
        /// </remarks>
        public static void ApplyCost()
        {
            try
            {
                if (!IsAlive(_clone) || !ObjectDbReady()) return;
                Piece prefabPiece = _clone.GetComponent<Piece>();
                if (!IsAlive(prefabPiece)) return;

                string text = Configuration.keeperStoneCost != null ? Configuration.keeperStoneCost.Value : Configuration.DefaultKeeperStoneCost;
                var problems = new List<string>();
                Piece.Requirement[] reqs = BuildCost(text, problems);
                bool fellBack = reqs.Length == 0;
                if (fellBack) reqs = BuildCost(Configuration.DefaultKeeperStoneCost, null);

                prefabPiece.m_resources = reqs;

                // Stones already standing carry their own copy of the array, taken when they were instantiated.
                int standing = 0;
                foreach (Piece piece in Piece.s_allPieces)
                {
                    if (!IsAlive(piece) || piece == prefabPiece) continue;
                    if (Utils.GetPrefabName(piece.gameObject) != PrefabName) continue;
                    piece.m_resources = reqs;
                    standing++;
                }

                string said = text + "|" + DescribeCost(reqs) + "|" + string.Join(";", problems.ToArray());
                if (said == _costSaid) return;
                _costSaid = said;

                foreach (string problem in problems)
                    Plugin.Log.LogWarning($"AwayFromHome: KeeperStoneCost: {problem}.");
                if (fellBack)
                    Plugin.Log.LogWarning($"AwayFromHome: KeeperStoneCost '{text}' has no usable entry - charging the default instead ({DescribeCost(reqs)}).");
                Plugin.Log.LogInfo($"AwayFromHome: a Keeper Stone costs {DescribeCost(reqs)}" + (standing > 0 ? $" ({standing} standing stone(s) updated)." : "."));

                // The hammer hides a piece until the player has picked up every material once. A cost that has just
                // become one the local player already knows should show the stone now, not at their next pickup.
                if (Player.m_localPlayer != null) Player.m_localPlayer.UpdateKnownRecipesList();
            }
            catch (Exception ex)
            {
                Plugin.Log.LogError($"AwayFromHome: setting the Keeper Stone's cost failed (the stone keeps the cost it had). Reason: {ex}");
            }
        }

        private static void ConfigurePiece(GameObject go)
        {
            Piece p = go.GetComponent<Piece>();
            if (!IsAlive(p)) p = go.AddComponent<Piece>();

            // 9L: tokens, translated by Valheim. m_name is also the known-piece key; AFHLocalizationPatches counts the
            // 1.0.15 English name as known, so nobody gets a second "New piece" popup.
            p.m_name = NameToken;
            p.m_description = "$afh_stone_desc";
            p.m_enabled = true;
            p.m_category = Piece.PieceCategory.Misc;
            // 1.0's hammer menu filters by m_usage (a bitfield), not m_category - a clone inherits its
            // donor's tags (sign_notext's, not Crafting), so without this the stone doesn't list under
            // any tab a player would think to check. Found by LetItGrow hitting the same thing on their
            // own clones. Client-side menu grouping only, no ZDO/network effect - no floor bump.
            p.m_usage = Piece.UsageTagFlags.Crafting;

            // No crafting station on purpose. The whole point is marking a REMOTE outpost you have
            // walked away from, and a workbench requirement would mean it could only be placed inside an
            // established base - the one place it is least needed. Surtling cores already gate it to
            // mid-game on their own.
            p.m_craftingStation = null;
            p.m_dlc = "";

            // 1.0.17: the cost is the server's KeeperStoneCost setting (was fixed here as 10 Mushroom, 10 MushroomYellow,
            // 5 SurtlingCore). Empty until ApplyCost fills it a few lines down, never left that way.
            p.m_resources = new Piece.Requirement[0];

            p.m_groundPiece = true;
            p.m_allowedInDungeons = false;
            p.m_canRotate = true;

            // The donor's own icon comes across with the clone, which is worse than having none: the
            // stone sits in a 49-tile Misc grid wearing a SIGN's picture, so it is registered, filtered
            // in, visible - and completely unfindable. Render a real one from the actual mesh.
            Sprite icon = IconRenderer.Render(_mesh, _clone.GetComponentInChildren<MeshRenderer>(true)?.sharedMaterial);
            if (IsAlive(icon)) p.m_icon = icon;
            // Headless is the ORDINARY case for this line, not the alarming one: rendering an icon needs a
            // camera and a render target, and a dedicated server has neither - nor a build menu to show
            // the icon in. Said out loud because the bare warning has twice sent someone looking for a
            // fault in a server log that was working perfectly.
            else if (Headless)
                Plugin.Log.LogInfo("AwayFromHome: no build-menu icon rendered, which is expected with no graphics device - a dedicated server has no build menu to draw one in. Clients render their own.");
            else
                Plugin.Log.LogWarning("AwayFromHome: could not render a build-menu icon - the Keeper Stone will wear the donor's sign icon.");
        }

        private static void RegisterInZNetScene()
        {
            ZNetScene zs = ZNetScene.instance;
            if (zs == null || zs.m_namedPrefabs == null) return;

            GameObject existing;
            if (zs.m_namedPrefabs.TryGetValue(PrefabHash, out existing))
            {
                if (IsAlive(existing) && existing != _clone)
                {
                    Plugin.Log.LogError($"AwayFromHome: prefab hash collision on '{PrefabName}' - another mod or vanilla object owns it. Refusing to overwrite.");
                }
                return; // already ours: a re-entrant pass, nothing to do
            }

            zs.m_namedPrefabs[PrefabHash] = _clone;
            if (!zs.m_prefabs.Contains(_clone)) zs.m_prefabs.Add(_clone);
            Plugin.Log.LogInfo($"AwayFromHome: registered '{PrefabName}' (hash {PrefabHash}) in ZNetScene.");
        }

        private static void AddToHammer()
        {
            GameObject hammer = ObjectDB.instance.GetItemPrefab("Hammer");
            if (!IsAlive(hammer)) return;
            ItemDrop drop = hammer.GetComponent<ItemDrop>();
            PieceTable table = drop?.m_itemData?.m_shared?.m_buildPieces;
            if (table == null) return;
            if (table.m_pieces.Contains(_clone)) return;

            table.m_pieces.Add(_clone);
            Plugin.Log.LogInfo($"AwayFromHome: added '{DisplayName}' to the hammer's build table.");
        }
    }

    // ObjectDB.Awake fires for the main-menu DB first (empty m_items), so nothing may latch "done" on
    // it. CopyOtherDB is the joining-client path and re-runs the registers, so it has to re-assert too.
    [HarmonyPatch]
    public static class KeeperStoneRegistrationPatch
    {
        [HarmonyPatch(typeof(ObjectDB), "Awake")]
        [HarmonyPostfix]
        public static void ObjectDB_Awake_Postfix() => KeeperStone.TryRegister();

        [HarmonyPatch(typeof(ObjectDB), nameof(ObjectDB.CopyOtherDB))]
        [HarmonyPostfix]
        public static void ObjectDB_CopyOtherDB_Postfix() => KeeperStone.TryRegister();

        [HarmonyPatch(typeof(ZNetScene), "Awake")]
        [HarmonyPostfix]
        public static void ZNetScene_Awake_Postfix() => KeeperStone.TryRegister();
    }
}
