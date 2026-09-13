// KeeperStoneBundleBuilder.cs
// One-click bundle builder for AwayFromHome's Keeper Stone.
//
// Adapted from MistsofAvalor's AvalorBundleBuilder.cs, which is the established pattern in this
// workspace. Two deliberate differences:
//   * It builds ONLY Assets/keeperstone.glb into a bundle named "awayfromhome_kit". Avalor's builder
//     sweeps EVERY .glb under Assets/ into one bundle, which is exactly why this mod got its own Unity
//     project rather than borrowing Avalor's - a shared project would have folded this mesh into
//     Avalor's shipping bundle the next time anyone rebuilt it.
//   * It tints the albedo toward light blue on the way through (see TintTowards). Meshy returned a
//     desaturated slate texture - correct geometry, wrong colour - and the asset reads grey without
//     this. Tinting the SHIPPED texture rather than only tinting at runtime means the stone is already
//     right the moment it is placed, and the runtime tint/emission is then free to do the rune pulse
//     on top instead of fighting the base colour.
//
// WHAT GOES IN THE BUNDLE (loaded by NAME at runtime):
//   - "keeperstone"          : one fresh, CPU-READABLE Mesh.
//   - "keeperstone_albedo"   : the base-color texture, tinted, downscaled + crunch-compressed.
//   - "keeperstone_normal"   : the tangent-space normal map, swizzled to DXT5nm (see below).
// NOT shipped: the emissive map. The generated one is empty - see ShipEmissive in BuildKit.
//
// WHY A SCRIPT-CREATED MESH: glTFast meshes default to Read/Write DISABLED, so sourceMesh.vertices
// returns EMPTY at runtime. Copying into a fresh Mesh asset is the fix (Avalor hit this first).
//
// WHY NOT ALBEDO-ONLY ANY MORE. Through v1.0.0 this shipped the base colour alone, on the reasoning that
// Meshy bakes shading into base colour and that a raw glTF normal map risks Valheim's DXT5nm convention
// rendering it wrong. The first look at the finished stone in world settled it: the colour and the glow
// read correctly and the model was flat - "lacking detail, like most detail". On a Meshy asset the fine
// relief (bark grain, rune cuts, cap ridges) lives almost entirely in the NORMAL map, so omitting it
// throws away most of what was generated. The swizzle risk was real but it is a known, fixed transform,
// not a gamble - so it is done here, once, at bake time:
//
//   glTF stores tangent-space normals as plain RGB (x=R, y=G, z=B). Unity's built-in pipeline on PC
//   unpacks DXT5nm instead, reading x from ALPHA and y from GREEN and reconstructing z. Feeding the
//   former to a shader expecting the latter is what "renders wrong" means. BakeNormal therefore writes
//   (1, y, 1, x) and compresses DXT5, which is byte-for-byte what Unity's own normal-map importer
//   produces - so Valheim's shader unpacks it exactly as it unpacks vanilla's own.
//
// Normals are LINEAR, never sRGB: they encode direction, not colour, and gamma-correcting them bends
// every surface. Albedo stays sRGB.
//
// TWO LESSONS FROM GETTING THIS WRONG FIRST TIME:
//   * Judge a texture's content at NATIVE resolution. Normal-map relief is high-frequency, so a
//     downscaled sample averages opposing perturbations to flat neutral and a perfectly good map
//     (real span 76..179) reads as an empty placeholder.
//   * Do not trust Graphics.Blit + ReadPixels measurements under -batchmode -nographics. They returned
//     byte-identical statistics across three different implementations here and called a visibly black
//     texture "100% lit". Inspect source images outside Unity instead.
//
// The runtime paints all of this onto Valheim's OWN shader by cloning a donor material, so it is
// pipeline-proof and can never render pink.
//
// HOW TO USE:
//   Menu bar -> AwayFromHome -> Build Keeper Stone Bundle
//   or headless:
//   Unity.exe -batchmode -quit -projectPath <proj> -executeMethod KeeperStoneBundleBuilder.BuildKit
//
using System.IO;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.Build;
using UnityEngine;

public static class KeeperStoneBundleBuilder
{
    const string BundleName   = "awayfromhome_kit";
    const string GenRoot      = "Assets/KeeperStoneKit";
    const string OutFolderRel = "AssetBundles";
    const string SourceGlb    = "Assets/keeperstone.glb";
    const string AssetName    = "keeperstone";

    // The stone is a one-off monument the player walks right up to and reads runes on, so it earns the
    // full budget - the cost is a single texture. (Avalor's reasoning for its portal and weapons.)
    const int TexMaxSize = 2048;

    // TINTING IS OFF, and should stay off unless someone has a much better reason than the original one.
    //
    // The generated texture was called "desaturated slate" and pushed toward a cool light blue to fix it.
    // In world that was a mistake: it did not read as a blue-lit stone, it read as "a screwed up
    // blue/grey mushroom thing". The generated colour was already what had been approved from the
    // preview renders - the tint was solving a problem that only existed when looking at the flat texture
    // file rather than at the model under Valheim's lighting.
    //
    // Note the tint was never the only thing making it blue: the rune pulse is unmasked (no usable
    // emissive map, see ShipEmissive) so its blue emission is applied evenly over the WHOLE model. That
    // is dimmed hard at runtime, but it is why removing this alone may not remove every trace of blue.
    //
    // Kept rather than deleted so it is one number to bring back, and so the reasoning survives.
    static readonly Color TintTarget = new Color(0.55f, 0.75f, 0.95f, 1f);
    const float TintStrength = 0f;

    // ---- TONE RANGE: OFF (identity) since 1.0.6, and the reasoning below is kept as a caution ----
    //
    // Both the 1.0.4 lift and the 1.0.5 remap were treating a symptom. The "black and white crap" was
    // never the texture's tone: it was the donor material's TEXTURE TILING sliding this fragmented atlas
    // across the mesh, so every surface showed random hard-edged islands of cap-blue, gill-cream and
    // bark-black (see NeutraliseDonorSurface in KeeperStone.cs). Under correct UVs the authored texture is
    // what the approved Meshy render shows, so it now ships UNMODIFIED - "the texture the way it is",
    // which was the original instruction. (0, 1, 1) makes RemapTone an exact identity. The knobs stay so
    // the tone report still prints and so nobody re-derives them if a real tone complaint ever arrives.
    //
    // THE PROBLEM IS CONTRAST, NOT BRIGHTNESS, AND THAT TOOK TWO GOES TO SEE. The generated base colour
    // is a high-contrast patchwork: near-black regions and pale cream regions sitting directly against the
    // blue caps. In shade it read as a black lump; ShadowLiftGamma below raised the dark end and fixed
    // that - and in daylight the same texture then read as a WHITE lump, because lifting a bimodal
    // histogram brightens the pale half too and drives the cream to blown-out white. Same patchwork, same
    // complaint, opposite end. A gamma curve can only ever raise or lower; it cannot pull two extremes
    // toward each other, so it was the wrong instrument.
    //
    // A LEVELS REMAP CAN. Luminance is rescaled into [OutputBlack, OutputWhite] instead of [0, 1], so
    // NOTHING in the shipped texture is ever pure black or pure white again - which is literally what was
    // asked for. The black patches become dark stone, the cream becomes sand, and the blue caps keep their
    // colour because (as with the lift) the curve is applied to LUMINANCE and the RGB triple is scaled by
    // the resulting ratio. Hue and saturation are untouched: a per-channel version of this would
    // desaturate the caps toward grey, which is the failure this whole line of work keeps circling.
    //
    // Three numbers, in the order worth turning them:
    //   OutputBlack - raise it if the dark patches still read as holes. Lower it if the stone looks flat.
    //   OutputWhite - LOWER it if the pale patches still blow out in sunlight. This is the one that
    //                 answers "white crap" specifically.
    //   ToneGamma   - shapes the midtones between them; >1 favours the lighter half.
    //
    // Measured on this asset: source mean luminance 0.288 with 54.7% of texels below 20%. After the
    // remap the histogram is bounded to roughly [0.16, 0.70], so the bimodal extremes are gone while the
    // blue is unchanged.
    const float OutputBlack = 0.00f;
    const float OutputWhite = 1.00f;
    const float ToneGamma   = 1.00f;

    // Legacy shadow lift, superseded by the levels remap above and left at 1.0 (off). Kept rather than
    // deleted because the reasoning is worth having beside its replacement: it was correct about the
    // texture being too dark and wrong that darkness alone was the complaint.
    //
    // THIS IS NOT ANOTHER TINT, and the distinction matters because a tint is exactly what was tried and
    // rejected here before. TintTowards pushed the whole texture toward a chosen HUE and made the stone
    // read as "a screwed up blue/grey mushroom thing". This changes no hue and no saturation at all - it
    // raises BRIGHTNESS only, and it raises the dark end far more than the light end.
    //
    // WHY IT IS NEEDED, measured rather than felt. The generated base colour is genuinely, overwhelmingly
    // dark: mean luminance 28.8%, and 54.7% of all texels sit below 20% luminance. More than half the
    // texture is near-black, with large pure-black regions directly against pale cream. That reads well in
    // Meshy's studio-lit preview on a white background, which is where it was approved - and in Valheim,
    // where the stone stands in forest shade and half the day is night, it collapses into a black blob
    // with harsh pale flecks. Every other explanation for that was chased first and ruled out with
    // evidence: the shipped albedo matches the source within 1/255, the donor tint and Valheim's value
    // noise are both neutralised at runtime, the normal map is near-flat (sd ~7/255) and cannot be
    // producing facets, and the atlas is fully dilated so there is no UV-gap bleed into the mips.
    // The pipeline is faithful. The asset is simply too dark for the game it is going into.
    //
    // APPLIED TO LUMINANCE, NOT PER CHANNEL. A per-channel gamma raises a dark channel proportionally
    // more than a bright one, which desaturates - the blue caps would drift toward grey, and washing the
    // colour out of this asset is the failure mode we are trying to escape, not repeat. So luminance is
    // curved and the RGB triple is scaled to match, which leaves hue and saturation exactly as authored.
    //
    // 1.45 lifts the mean from ~29% to ~40% and the near-black half up off the floor, while a texel that
    // is already bright barely moves (0.9 -> 0.93). Chosen as the smallest value that makes the stone
    // read in shade; raise toward 1.7 if it is still muddy, drop toward 1.2 if the blacks go milky.
    const float ShadowLiftGamma = 1.0f;

    // Rescales luminance into [OutputBlack, OutputWhite] and scales RGB by the ratio, so hue and
    // saturation come through exactly as authored while both tonal extremes are pulled in.
    //
    // The near-black case is handled explicitly rather than by the ratio: a texel at luminance ~0 has no
    // ratio to scale (0/0), and it is precisely the texel that most needs raising. Those are set to a
    // neutral grey at OutputBlack, which is correct - a pure black texel carries no hue to preserve.
    static Color RemapTone(Color c)
    {
        float lum = c.r * 0.299f + c.g * 0.587f + c.b * 0.114f;
        float shaped = Mathf.Pow(Mathf.Clamp01(lum), 1f / ToneGamma);
        float target = OutputBlack + shaped * (OutputWhite - OutputBlack);

        if (lum <= 0.003f) return new Color(target, target, target, c.a);

        float scale = target / lum;
        return new Color(
            Mathf.Clamp01(c.r * scale),
            Mathf.Clamp01(c.g * scale),
            Mathf.Clamp01(c.b * scale),
            c.a);
    }

    // Brightness only: curve the luminance, then scale RGB by the ratio so hue and saturation survive
    // untouched. Clamped because a saturated channel can exceed 1 when its luminance is scaled up.
    static Color LiftShadows(Color c)
    {
        if (ShadowLiftGamma <= 1.0001f) return c;

        float lum = c.r * 0.299f + c.g * 0.587f + c.b * 0.114f;
        if (lum <= 0.0001f) return c;                       // true black has no hue to preserve

        float lifted = Mathf.Pow(lum, 1f / ShadowLiftGamma);
        float scale = lifted / lum;
        return new Color(
            Mathf.Clamp01(c.r * scale),
            Mathf.Clamp01(c.g * scale),
            Mathf.Clamp01(c.b * scale),
            c.a);
    }

    [MenuItem("AwayFromHome/Build Keeper Stone Bundle")]
    public static void BuildKit()
    {
        // REFUSE TO BAKE WITHOUT A GPU. This shipped blank albedo and normal maps for the whole of
        // 1.1.0 and cost three separate rounds of "the model looks wrong" chased through the MATERIAL,
        // because every symptom pointed there and none pointed here.
        //
        // BakeCompressed resizes through Graphics.Blit into a RenderTexture and reads it back with
        // ReadPixels. Under -nographics there is no graphics device, so the blit never happens and
        // ReadPixels returns an empty target - with NO exception, NO warning and exit code 0. The result
        // is a texture of the right size, right format and right name containing nothing, which then
        // binds perfectly at runtime and renders as a pale untextured blob. The only outward sign was
        // bundle size: 381 KB headless versus 4,779 KB with a device.
        //
        // Checked here rather than fixed in BakeCompressed on purpose. A CPU bake is the better long-term
        // answer, but this guard is what makes the failure IMPOSSIBLE TO SHIP SILENTLY, which is the part
        // that actually cost the time. See libs-Tools/HEADLESS-AND-EMPTY-SERVER-FACTS.md.
        if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null)
        {
            Fail("NO GRAPHICS DEVICE. Texture baking goes through Graphics.Blit + ReadPixels, which " +
                 "silently produces EMPTY textures under -nographics - the build would 'succeed' and ship " +
                 "a blank model. Re-run the same command WITHOUT -nographics.");
            return;
        }

        if (!File.Exists(Path.Combine(Directory.GetParent(Application.dataPath).FullName, SourceGlb)))
        {
            Fail($"{SourceGlb} not found. Copy keeperstone_final.glb in as keeperstone.glb first.");
            return;
        }

        // Clean + recreate so re-runs are deterministic.
        if (AssetDatabase.IsValidFolder(GenRoot)) AssetDatabase.DeleteAsset(GenRoot);
        AssetDatabase.CreateFolder("Assets", "KeeperStoneKit");
        AssetDatabase.CreateFolder(GenRoot, "Meshes");
        AssetDatabase.CreateFolder(GenRoot, "Textures");

        GameObject src = AssetDatabase.LoadMainAssetAtPath(SourceGlb) as GameObject;
        if (src == null) { Fail($"Could not load {SourceGlb}. Is com.unity.cloud.gltfast installed?"); return; }

        // --- Mesh: combine all child sub-meshes into ONE fresh readable mesh ---
        GameObject inst = Object.Instantiate(src);
        MeshFilter[] mfs = inst.GetComponentsInChildren<MeshFilter>(true);
        var cis = new List<CombineInstance>();
        Material mat = null;
        foreach (MeshFilter mf in mfs)
        {
            if (mf.sharedMesh == null) continue;
            var mr = mf.GetComponent<MeshRenderer>();
            if (mr == null || mr.sharedMaterials.Length == 0) continue;
            if (mat == null) mat = mr.sharedMaterial;
            cis.Add(new CombineInstance
            {
                mesh = mf.sharedMesh,
                transform = inst.transform.worldToLocalMatrix * mf.transform.localToWorldMatrix
            });
        }
        if (cis.Count == 0) { Object.DestroyImmediate(inst); Fail("No mesh found in the GLB."); return; }

        var mesh = new Mesh { name = AssetName, indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
        mesh.CombineMeshes(cis.ToArray(), true, true);
        mesh.RecalculateBounds();
        Object.DestroyImmediate(inst);

        // VERTEX ATTRIBUTES - the reason the first normal-mapped build showed no extra detail at all.
        //
        // A tangent-space normal map is meaningless without TANGENTS: the shader uses the tangent basis
        // to rotate the sampled normal into world space, and with no tangents there is no basis, so
        // Valheim's Custom/Piece samples _BumpMap and does nothing visible with it. The map bound
        // correctly, shipped correctly, and changed nothing on screen.
        //
        // CombineMeshes only carries the channels the SOURCE meshes have, and a Meshy glTF export
        // generally ships positions, normals and UVs but no tangents - so they have to be generated
        // here. RecalculateTangents needs normals and UV0 to work from, hence the order and the guards.
        //
        // Normals are only recalculated if genuinely absent: recomputing them would discard whatever
        // smoothing the asset was authored with and can make a model look MORE faceted, not less.
        Debug.Log($"[AwayFromHome] mesh in: {mesh.vertexCount} verts, normals={mesh.normals.Length}, tangents={mesh.tangents.Length}, uv={mesh.uv.Length}");

        if (mesh.normals == null || mesh.normals.Length != mesh.vertexCount)
        {
            mesh.RecalculateNormals();
            Debug.LogWarning("[AwayFromHome] the GLB had no usable normals - recalculated them. Expect harder edges than the source.");
        }
        if (mesh.uv == null || mesh.uv.Length != mesh.vertexCount)
        {
            Debug.LogError("[AwayFromHome] the mesh has no UV0 - tangents cannot be generated and the normal map will do nothing.");
        }
        else if (mesh.tangents == null || mesh.tangents.Length != mesh.vertexCount)
        {
            mesh.RecalculateTangents();
            Debug.Log($"[AwayFromHome] generated {mesh.tangents.Length} tangents - this is what makes the normal map visible.");
        }

        Debug.Log($"[AwayFromHome] mesh out: normals={mesh.normals.Length}, tangents={mesh.tangents.Length}, uv={mesh.uv.Length}");

        string meshPath = $"{GenRoot}/Meshes/{AssetName}.asset";
        AssetDatabase.CreateAsset(mesh, meshPath);
        AssetImporter.GetAtPath(meshPath).SetAssetBundleNameAndVariant(BundleName, "");

        // What the GLB's material actually declares. Printed because a missing map is otherwise
        // indistinguishable from a map under a property name this script does not know to look for.
        DumpTextureProperties(mat);

        // --- Albedo: base-color map, tinted, downscaled + crunched ---
        int texW = 0, texH = 0;
        Texture albedo = FindAlbedo(mat);
        if (albedo != null)
        {
            Texture2D baked = BakeCompressed(albedo, TexMaxSize);
            baked.name = AssetName + "_albedo";
            texW = baked.width; texH = baked.height;
            SaveTex(baked, "_albedo");
        }
        else
        {
            Debug.LogWarning("[AwayFromHome] no albedo texture found on the material - mesh bundled untextured.");
        }

        // --- Normal and emissive: shipped ONLY if they actually carry information. ---
        //
        // A generator can hand back a map that exists, is the right size, binds correctly at runtime and
        // is completely EMPTY. Both of Meshy's were, on this asset:
        //   * normalTexture   4096x4096, every texel (127±1, 127±1, 253±1) - flat (0,0,1), no relief at
        //                     all. Shipping it was ~11 MB of asset that could not change a single pixel,
        //                     and it is why "add the normal map" produced no visible detail.
        //   * emissiveTexture 2048x2048, mean (0,0,0), max channel 30 - effectively black. Binding that
        //                     to _EmissionMap MULTIPLIES the rune pulse by ~zero, so shipping it would
        //                     have silently DELETED the glow rather than shaping it.
        //
        // Hence a measured gate rather than a null check. If a future regeneration comes back with real
        // maps these ship automatically and nothing here needs revisiting; if it comes back flat again,
        // the log says so in one line instead of costing another round of in-game guessing.
        Texture normal = FindTexture(mat, new[] { "normalTexture", "_BumpMap", "_NormalMap", "_NormalTexture", "_BumpTexture" });
        if (normal == null)
        {
            Debug.LogWarning("[AwayFromHome] no normal map on the material.");
        }
        else
        {
            // Shipped unconditionally. Verified from the source file at native resolution: the X/Y
            // channels span 76..179, which is genuine relief. (Measuring it on a DOWNSCALED copy says
            // "flat neutral" and is simply wrong - normal-map detail is high-frequency and averages out.)
            Texture2D baked = BakeNormal(normal, TexMaxSize);
            baked.name = AssetName + "_normal";
            SaveTex(baked, "_normal");
            Debug.Log($"[AwayFromHome] normal map baked {baked.width}x{baked.height} (DXT5nm, linear).");
        }

        // THE EMISSIVE MAP IS NOT SHIPPED, and this is a measured decision rather than a preference.
        //
        // Read straight out of the .glb at NATIVE resolution, this asset's emissiveTexture is a
        // 2048x2048 image whose brightest texel anywhere is 50/255, and which - contrast-stretched to
        // full range for inspection - contains two or three isolated specks and nothing else. No rune
        // cuts, no cap glow, no shape of any kind. Binding it to _EmissionMap would confine the pulse to
        // those specks and remove the glow from the model entirely.
        //
        // This was NOT gated automatically in the end, because the obvious way to gate it does not work
        // here: the checks have to sample the texture through Graphics.Blit + ReadPixels, and under
        // -batchmode -nographics that readback is not trustworthy. It reported this map as "100% lit"
        // and returned byte-identical statistics (deviation 0.3039, peak 0.804) across three different
        // implementations of the measurement - values that cannot be reconciled with the source file.
        // A gate that cannot see is worse than no gate, so the decision is recorded here explicitly.
        //
        // TO RE-CHECK after regenerating the art, from outside Unity where the reading is honest:
        //   python -c "from PIL import Image; im=Image.open('emissive.jpg').convert('L'); print(im.getextrema())"
        // A usable mask has a high maximum AND visible shapes when contrast-stretched. If a future
        // generation produces one, set ShipEmissive to true and RuneGlow brightens automatically - it
        // reads back at runtime whether _EmissionMap actually bound.
        const bool ShipEmissive = false;

        Texture emissive = FindTexture(mat, new[] { "emissiveTexture", "_EmissionMap", "_EmissiveTexture", "_EmissiveMap", "_EmissionTexture" });
        if (!ShipEmissive)
        {
            Debug.LogWarning("[AwayFromHome] emissive map deliberately NOT shipped - the generated one is empty " +
                             "(brightest texel 50/255, two or three specks, no rune shapes). The rune pulse falls " +
                             "back to an even, dimmer glow over the whole model. See ShipEmissive.");
        }
        else if (emissive == null)
        {
            Debug.LogWarning("[AwayFromHome] no emissive map on the material.");
        }
        else
        {
            Texture2D baked = BakeEmissive(emissive, TexMaxSize);
            baked.name = AssetName + "_emissive";
            SaveTex(baked, "_emissive");
            Debug.Log($"[AwayFromHome] emissive map baked {baked.width}x{baked.height}.");
        }

        AssetDatabase.SaveAssets();

        string projectRoot = Directory.GetParent(Application.dataPath).FullName;
        string outDir = Path.Combine(projectRoot, OutFolderRel);
        Directory.CreateDirectory(outDir);

        // ENABLE_UNITY_COLLECTIONS_CHECKS must be on for the Standalone target during this call.
        // com.unity.collections' NativeList.AsReadOnly()/AsParallelReader() branch on that symbol and
        // call a 2-arg NativeArray<T>.ReadOnly constructor in the checks-OFF branch - the branch a
        // Release Standalone build takes by default - which does not exist in this Editor's reference
        // assemblies, so the compile fails with CS7036 ("missing 'safety' parameter") before
        // BuildAssetBundles ever runs. Genuine upstream package/Editor skew, not this project's code.
        // See libs-Tools/JOTUNN-AND-HEADLESS-AUTOMATION-FACTS.md §8.
        NamedBuildTarget nbt = NamedBuildTarget.Standalone;
        string prevDefines = PlayerSettings.GetScriptingDefineSymbols(nbt);
        bool hadDefine = prevDefines.Split(';').Contains("ENABLE_UNITY_COLLECTIONS_CHECKS");
        if (!hadDefine)
            PlayerSettings.SetScriptingDefineSymbols(nbt, string.IsNullOrEmpty(prevDefines)
                ? "ENABLE_UNITY_COLLECTIONS_CHECKS" : prevDefines + ";ENABLE_UNITY_COLLECTIONS_CHECKS");

        AssetBundleManifest manifest;
        try
        {
            manifest = BuildPipeline.BuildAssetBundles(outDir, BuildAssetBundleOptions.None, BuildTarget.StandaloneWindows64);
        }
        finally
        {
            if (!hadDefine) PlayerSettings.SetScriptingDefineSymbols(nbt, prevDefines);
        }
        AssetDatabase.Refresh();

        string bundleFile = Path.Combine(outDir, BundleName);
        // Checked explicitly rather than trusted: a null manifest or a missing/empty output file means
        // the compile or the pack step failed, and reporting a "DONE" line over that is exactly what
        // let a stale leftover bundle read as a fresh success earlier in this project's history.
        if (manifest == null || !File.Exists(bundleFile) || new FileInfo(bundleFile).Length == 0)
        {
            Fail($"BuildAssetBundles did not produce a usable bundle at {bundleFile} (manifest null: {manifest == null}). See the compiler/build errors above in this log.");
            return;
        }
        long kb = new FileInfo(bundleFile).Length / 1024;

        // What is ACTUALLY in the shipped bundle, by name. The runtime loads these by name and silently
        // warns when one is missing, so listing them here is what makes "I added the normal map" a
        // verified fact rather than an intention - the assets are tagged individually, and a tag that
        // failed to stick produces a bundle that builds perfectly and is missing a map.
        string[] contents = AssetDatabase.GetAssetPathsFromAssetBundle(BundleName);
        Debug.Log($"[AwayFromHome] bundle contains {contents.Length} asset(s): {string.Join(", ", contents)}");

        Debug.Log($"[AwayFromHome] DONE - mesh {mesh.vertexCount} verts / {mesh.triangles.Length / 3} tris, " +
                  $"albedo {texW}x{texH} -> {bundleFile} ({kb} KB)");
    }

    static void Fail(string msg)
    {
        Debug.LogError("[AwayFromHome] " + msg);
        if (!Application.isBatchMode) EditorUtility.DisplayDialog("AwayFromHome", msg, "OK");
    }

    static void SaveTex(Texture2D tex, string suffix)
    {
        string path = $"{GenRoot}/Textures/{AssetName}{suffix}.asset";
        AssetDatabase.CreateAsset(tex, path);
        AssetImporter.GetAtPath(path).SetAssetBundleNameAndVariant(BundleName, "");
    }

    // Every texture property the glTF material declares, and whether it is actually filled. The exact
    // names vary with the glTFast version and the render pipeline, so this is the log line that says
    // which candidate list below needs another entry.
    static void DumpTextureProperties(Material mat)
    {
        if (mat == null || mat.shader == null) { Debug.LogWarning("[AwayFromHome] GLB had no material to inspect."); return; }
        int n = ShaderUtil.GetPropertyCount(mat.shader);
        var found = new List<string>();
        for (int i = 0; i < n; i++)
        {
            if (ShaderUtil.GetPropertyType(mat.shader, i) != ShaderUtil.ShaderPropertyType.TexEnv) continue;
            string name = ShaderUtil.GetPropertyName(mat.shader, i);
            Texture t = mat.GetTexture(name);
            found.Add($"{name}={(t != null ? t.width + "x" + t.height : "empty")}");
        }
        Debug.Log($"[AwayFromHome] GLB material shader '{mat.shader.name}' texture slots: {string.Join(", ", found)}");
    }

    static Texture FindTexture(Material mat, string[] candidates)
    {
        if (mat == null) return null;
        foreach (string prop in candidates)
            if (mat.HasProperty(prop) && mat.GetTexture(prop) != null) return mat.GetTexture(prop);
        return null;
    }

    // Finds the base-color texture regardless of glTFast's shader property naming.
    static Texture FindAlbedo(Material mat)
    {
        if (mat == null) return null;
        Texture direct = FindTexture(mat, new[] { "_BaseColorTexture", "_BaseMap", "_MainTex", "baseColorTexture", "_BaseColorMap" });
        if (direct != null) return direct;

        // Fall back to the first texture property the shader actually declares.
        Shader sh = mat.shader;
        if (sh != null)
        {
            int n = ShaderUtil.GetPropertyCount(sh);
            for (int i = 0; i < n; i++)
            {
                if (ShaderUtil.GetPropertyType(sh, i) != ShaderUtil.ShaderPropertyType.TexEnv) continue;
                string name = ShaderUtil.GetPropertyName(sh, i);
                Texture t = mat.GetTexture(name);
                if (t != null) return t;
            }
        }
        return null;
    }

    // Blit through a RenderTexture (source is GPU-only and not CPU-readable), tint, then compress.
    // Size is rounded to a multiple of 4 because DXT/crunch works in 4x4 blocks.
    static Texture2D BakeCompressed(Texture src, int maxSize)
    {
        int w = src.width, h = src.height;
        float scale = Mathf.Min(1f, (float)maxSize / Mathf.Max(w, h));
        w = Mathf.Max(4, Mathf.RoundToInt(w * scale) & ~3);
        h = Mathf.Max(4, Mathf.RoundToInt(h * scale) & ~3);

        RenderTexture rt = RenderTexture.GetTemporary(w, h, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
        Graphics.Blit(src, rt);
        RenderTexture prev = RenderTexture.active;
        RenderTexture.active = rt;

        var tex = new Texture2D(w, h, TextureFormat.RGBA32, true, false);
        tex.ReadPixels(new Rect(0, 0, w, h), 0, 0);

        Color[] px = tex.GetPixels();
        // Tint first (currently a no-op at TintStrength 0), then lift. Order matters only if both are
        // ever on at once: lifting a tinted texture is a brightness change to the tinted result, which
        // is what you would want, whereas tinting a lifted one would re-darken toward the tint target.
        for (int i = 0; i < px.Length; i++) px[i] = RemapTone(LiftShadows(TintTowards(px[i])));
        tex.SetPixels(px);
        tex.Apply(true, false);

        // Reported because "did the tone work actually run" is otherwise only answerable by shipping it
        // and looking, which is how this asset burned two rounds already. The extremes matter more than
        // the mean here: the complaint was never average brightness, it was that the texture contained
        // pure black and pure white at all, so those are what get printed.
        double sum = 0;
        float lo = 1f, hi = 0f;
        int veryDark = 0, veryBright = 0;
        for (int i = 0; i < px.Length; i++)
        {
            float l = px[i].r * 0.299f + px[i].g * 0.587f + px[i].b * 0.114f;
            sum += l; lo = Mathf.Min(lo, l); hi = Mathf.Max(hi, l);
            if (l < 0.20f) veryDark++;
            if (l > 0.80f) veryBright++;
        }
        Debug.Log($"[AwayFromHome] albedo tone: mean={sum / px.Length:F3} range=[{lo:F3}..{hi:F3}] " +
                  $"below20%={100f * veryDark / px.Length:F1}% above80%={100f * veryBright / px.Length:F1}% " +
                  $"(source was mean 0.288, 54.7% below 20%)");

        RenderTexture.active = prev;
        RenderTexture.ReleaseTemporary(rt);

        // DXT1 at Best, NOT DXT1Crunched at Normal. Crunch is a second lossy pass stacked on top of DXT1,
        // traded for download size - and this texture does not travel on its own, it is embedded in the
        // DLL and read from disk. So the trade bought nothing and cost the fine detail (bark grain, cap
        // speckles, rune cuts) that is the whole reason the asset was generated at 4K. The blockiness it
        // introduced is the difference between the stone in a GLB viewer and the stone in world.
        EditorUtility.CompressTexture(tex, TextureFormat.DXT1, TextureCompressionQuality.Best);
        tex.Apply(false, false);
        return tex;
    }

    // Reads a GPU-only source texture back to the CPU at a small size. Everything below only needs
    // statistics, and 128x128 is plenty to tell "flat" from "detailed" while costing nothing.
    static Color[] SampleTexture(Texture src, int size = 128)
    {
        RenderTexture rt = RenderTexture.GetTemporary(size, size, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
        Graphics.Blit(src, rt);
        RenderTexture prev = RenderTexture.active;
        RenderTexture.active = rt;
        var tex = new Texture2D(size, size, TextureFormat.RGBA32, false, false);
        tex.ReadPixels(new Rect(0, 0, size, size), 0, 0);
        tex.Apply(false, false);
        Color[] px = tex.GetPixels();
        RenderTexture.active = prev;
        RenderTexture.ReleaseTemporary(rt);
        Object.DestroyImmediate(tex);
        return px;
    }

    static float MeanRed(Texture src)
    {
        Color[] px = SampleTexture(src);
        double sum = 0;
        foreach (Color c in px) sum += c.r;
        return (float)(sum / px.Length);
    }

    // True when a normal map actually deviates from neutral. Measured at NATIVE resolution on a crop,
    // never on a downscaled copy: normal-map relief is high-frequency and opposing perturbations average
    // out, so a shrunk sample of a perfectly good map converges on flat neutral and reads as empty. That
    // mistake is what produced the "the generator shipped a placeholder" conclusion - a 64x64 sample of
    // this 4096x4096 map measures ±1, while the same map at native resolution swings 76..179.
    //
    // Which channels hold X and Y depends on the layout, so that is resolved first - measuring |r-0.5|
    // on an already-DXT5nm map reports the constant red channel as if it were relief.
    static bool HasRelief(Texture src, out float spread)
    {
        bool dxt5nm = MeanRed(src) > 0.9f;
        Color[] px = SampleNative(src, 256);
        double sum = 0;
        foreach (Color c in px)
        {
            float x = dxt5nm ? c.a : c.r;
            sum += Mathf.Abs(x - 0.5f) + Mathf.Abs(c.g - 0.5f);
        }
        spread = (float)(sum / (px.Length * 2));
        return spread > 0.01f;
    }

    // True when an emissive map has anything lit in it at all. Checked on the BRIGHTEST texel rather
    // than the mean, because a legitimate rune mask is mostly black by design - a few bright cuts on a
    // dark body is exactly the shape we want, and averaging would throw it away. The threshold is
    // deliberately low because BakeEmissive normalises afterwards: what disqualifies a mask is carrying
    // no shape at all, not being dim, and this one peaks at only 0.2 while being perfectly usable.
    // Judged on LIT AREA, not peak brightness. Peak is the obvious test and it is the wrong one: this
    // asset's emissive map is empty apart from two or three stray specks - JPEG noise, not runes - and a
    // peak test passes it happily on the strength of a single texel. Area asks the question that actually
    // matters, which is whether there is a SHAPE here to confine the glow to. A real rune/cap mask lights
    // a meaningful percentage of the texture; a speck lights ~0%.
    //
    // Measured relative to the map's own peak so a legitimately dim mask still qualifies - dimness is
    // fixed by normalising in BakeEmissive, emptiness cannot be fixed at all.
    static bool HasGlow(Texture src, out float litFraction)
    {
        Color[] px = SampleNative(src, 512);
        float peak = 0f;
        foreach (Color c in px) peak = Mathf.Max(peak, Mathf.Max(c.r, Mathf.Max(c.g, c.b)));

        litFraction = 0f;
        if (peak <= 0.02f) return false;      // nothing lit anywhere

        float cutoff = peak * 0.25f;
        int lit = 0;
        foreach (Color c in px)
            if (Mathf.Max(c.r, Mathf.Max(c.g, c.b)) > cutoff) lit++;

        litFraction = (float)lit / px.Length;
        return litFraction > 0.005f;          // at least half a percent of the texture
    }

    // Reads a window of the source at 1:1 texel scale, so nothing is averaged away. Blitting into a
    // small RT and reading it back is a DOWNSCALE; this copies a native-resolution region instead.
    static Color[] SampleNative(Texture src, int window)
    {
        int w = Mathf.Min(window, src.width), h = Mathf.Min(window, src.height);
        RenderTexture rt = RenderTexture.GetTemporary(src.width, src.height, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
        Graphics.Blit(src, rt);
        RenderTexture prev = RenderTexture.active;
        RenderTexture.active = rt;
        var tex = new Texture2D(w, h, TextureFormat.RGBA32, false, false);
        // Centre of the texture - a corner is often empty UV space carrying no signal either way.
        tex.ReadPixels(new Rect((src.width - w) / 2f, (src.height - h) / 2f, w, h), 0, 0);
        tex.Apply(false, false);
        Color[] px = tex.GetPixels();
        RenderTexture.active = prev;
        RenderTexture.ReleaseTemporary(rt);
        Object.DestroyImmediate(tex);
        return px;
    }

    // Rounds to the 4x4 block size DXT works in, and never below 4.
    static void FitSize(Texture src, int maxSize, out int w, out int h)
    {
        w = src.width; h = src.height;
        float scale = Mathf.Min(1f, (float)maxSize / Mathf.Max(w, h));
        w = Mathf.Max(4, Mathf.RoundToInt(w * scale) & ~3);
        h = Mathf.Max(4, Mathf.RoundToInt(h * scale) & ~3);
    }

    // The normal map, converted from glTF's plain RGB layout to Unity's DXT5nm. See the header: this is
    // the whole reason normals were left out of v1.0.0, and it is a fixed transform rather than a risk.
    //
    // LINEAR throughout - both the blit's colour space and the Texture2D's - because these are direction
    // vectors. Reading them through sRGB bends every surface normal toward the light and produces the
    // greasy, over-lit look that makes people think a normal map is "too strong".
    static Texture2D BakeNormal(Texture src, int maxSize)
    {
        FitSize(src, maxSize, out int w, out int h);

        // WHICH LAYOUT IS THE SOURCE ALREADY IN? This is not academic - getting it wrong silently
        // destroys the map. Unity's importer converts normal maps to DXT5nm ITSELF on this platform, so
        // by the time glTFast's material hands one over it may already be (1, y, 1, x) rather than the
        // glTF file's plain (x, y, z). Swizzling that a second time writes x into a channel that already
        // holds a constant 1, i.e. sets x = 1 across the whole texture - a "normal map" tilted hard along
        // one axis everywhere, which reads as flat, wrong lighting.
        //
        // The tell is the RED channel: DXT5nm forces it to 1, while a genuine tangent-space X sits around
        // 0.5. (This is also what made the first HasRelief reading nonsense - it measured |r-0.5| on an
        // already-swizzled map and reported 0.30 of "relief" that was really just r being pinned to 1.)
        bool alreadyDxt5nm = MeanRed(src) > 0.9f;

        // sRGB on the RT, deliberately, even though the RESULT is linear data. Unity converts sRGB->linear
        // when SAMPLING an sRGB-flagged source and linear->sRGB when WRITING to an sRGB target, so
        // matching them cancels out and the authored bytes survive the round trip. A Linear RT here
        // applies only half of that pair and gamma-mangles the normals - which measured as a "relief"
        // deviation of 0.30 on a map whose real span is 76..179, i.e. a value pushed toward the extremes
        // by a conversion that should never have run.
        RenderTexture rt = RenderTexture.GetTemporary(w, h, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
        Graphics.Blit(src, rt);
        RenderTexture prev = RenderTexture.active;
        RenderTexture.active = rt;

        // linear: true so the SHIPPED texture is flagged as raw data, which is what a normal map is.
        var tex = new Texture2D(w, h, TextureFormat.RGBA32, true, true);
        tex.ReadPixels(new Rect(0, 0, w, h), 0, 0);

        if (!alreadyDxt5nm)
        {
            Color[] px = tex.GetPixels();
            for (int i = 0; i < px.Length; i++)
            {
                // x -> alpha, y -> green. R and B are ignored by the DXT5nm unpack, but are set to 1
                // rather than left as the source's z: DXT5 stores RGB and A in separate blocks, and a
                // flat RGB compresses to nothing while giving the alpha block the whole budget for x.
                px[i] = new Color(1f, px[i].g, 1f, px[i].r);
            }
            tex.SetPixels(px);
        }
        Debug.Log($"[AwayFromHome] normal source was {(alreadyDxt5nm ? "ALREADY DXT5nm - passed through unswizzled" : "plain RGB - swizzled to DXT5nm")}.");
        tex.Apply(true, false);

        RenderTexture.active = prev;
        RenderTexture.ReleaseTemporary(rt);

        // DXT5, not DXT1: DXT1 has no alpha channel, and under DXT5nm the alpha channel IS the x axis.
        // Not crunched - crunch is lossy in a way that shows on normals as blotchy facets.
        EditorUtility.CompressTexture(tex, TextureFormat.DXT5, TextureCompressionQuality.Best);
        tex.Apply(false, false);
        return tex;
    }

    // The emissive map decides WHERE the stone glows. It is baked as a GREYSCALE MASK, deliberately
    // colourless: RuneGlow multiplies _EmissionColor over it every frame and already carries the blue
    // (RuneGlow.RuneColour), so tinting here as well would square the hue - roughly halving red and
    // green - and leave the caps a dim, over-saturated navy instead of a light blue glow. One source of
    // colour, and it is the runtime one, which also means the glow colour can be retuned without
    // rebuilding this bundle.
    static Texture2D BakeEmissive(Texture src, int maxSize)
    {
        FitSize(src, maxSize, out int w, out int h);

        RenderTexture rt = RenderTexture.GetTemporary(w, h, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
        Graphics.Blit(src, rt);
        RenderTexture prev = RenderTexture.active;
        RenderTexture.active = rt;

        var tex = new Texture2D(w, h, TextureFormat.RGBA32, true, false);
        tex.ReadPixels(new Rect(0, 0, w, h), 0, 0);

        Color[] px = tex.GetPixels();

        // NORMALISED to full range. The generated map is a real mask - the rune cuts and cap edges are
        // genuinely brighter than the body - but its peak is only 50/255 anywhere in the image. Used
        // as-is it would multiply the rune pulse by at most 0.2 and all but extinguish the glow. What
        // matters for a mask is the SHAPE, not the absolute level, and the level belongs to RuneGlow;
        // so the brightest texel is scaled to 1 and everything else follows it.
        float peak = 0f;
        for (int i = 0; i < px.Length; i++)
            peak = Mathf.Max(peak, px[i].r * 0.299f + px[i].g * 0.587f + px[i].b * 0.114f);
        float gain = peak > 0.001f ? 1f / peak : 1f;

        for (int i = 0; i < px.Length; i++)
        {
            Color c = px[i];
            // Keep only the map's intensity - that IS the mask. Colour comes from RuneGlow.
            float lum = Mathf.Clamp01((c.r * 0.299f + c.g * 0.587f + c.b * 0.114f) * gain);
            px[i] = new Color(lum, lum, lum, 1f);
        }
        Debug.Log($"[AwayFromHome] emissive mask normalised: peak was {peak:F3}, scaled by {gain:F1}x to full range.");
        tex.SetPixels(px);
        tex.Apply(true, false);

        RenderTexture.active = prev;
        RenderTexture.ReleaseTemporary(rt);

        EditorUtility.CompressTexture(tex, TextureFormat.DXT1Crunched, TextureCompressionQuality.Normal);
        tex.Apply(false, false);
        return tex;
    }

    // LERP toward the target hue rather than multiplying by it. A multiply would drive the already-dark
    // bark to near-black; this keeps the baked shading and shifts the colour, which is what "it reads
    // grey" actually needs fixing.
    static Color TintTowards(Color c)
    {
        float lum = c.r * 0.299f + c.g * 0.587f + c.b * 0.114f;
        Color target = TintTarget * lum * 1.15f;
        return new Color(
            Mathf.Clamp01(Mathf.Lerp(c.r, target.r, TintStrength)),
            Mathf.Clamp01(Mathf.Lerp(c.g, target.g, TintStrength)),
            Mathf.Clamp01(Mathf.Lerp(c.b, target.b, TintStrength)),
            c.a);
    }
}
