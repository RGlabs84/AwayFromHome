// Diagnostic only - not part of the shipped bundle pipeline.
//
// Writes the BAKED textures (the ones KeeperStoneBundleBuilder actually put in the bundle) back out
// as PNGs so they can be looked at outside Unity. Every appearance argument on this asset so far has
// been conducted against the SOURCE .glb or against a log line, neither of which shows what the
// player is actually being shown. This closes that gap.
//
// The textures are DXT-compressed and not CPU-readable, so they are blitted through a RenderTexture
// and read back - which means this MUST run with a graphics device (no -nographics), exactly like
// BuildKit. Under -nographics it would silently write blank PNGs, which is the same trap that cost
// this project 1.1.0.
//
//   Unity -batchmode -quit -projectPath <proj> -executeMethod KeeperStoneTextureDump.Dump
//
using System.IO;
using UnityEditor;
using UnityEngine;

public static class KeeperStoneTextureDump
{
    const string GenRoot = "Assets/KeeperStoneKit/Textures";

    [MenuItem("AwayFromHome/Dump Baked Textures")]
    public static void Dump()
    {
        if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null)
        {
            Debug.LogError("[Dump] NO GRAPHICS DEVICE - readback would return blank. Re-run without -nographics.");
            return;
        }

        string outDir = Path.Combine(Directory.GetParent(Application.dataPath).FullName, "TextureDump");
        Directory.CreateDirectory(outDir);

        foreach (string suffix in new[] { "_albedo", "_normal" })
        {
            string path = $"{GenRoot}/keeperstone{suffix}.asset";
            var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
            if (tex == null) { Debug.LogError($"[Dump] missing {path}"); continue; }

            // Linear for the normal map, sRGB for the albedo - reading a normal map through an sRGB
            // target would gamma-bend it on the way out and misrepresent what actually shipped.
            bool linear = suffix == "_normal";
            var rt = RenderTexture.GetTemporary(tex.width, tex.height, 0, RenderTextureFormat.ARGB32,
                linear ? RenderTextureReadWrite.Linear : RenderTextureReadWrite.sRGB);
            Graphics.Blit(tex, rt);
            var prev = RenderTexture.active;
            RenderTexture.active = rt;
            var flat = new Texture2D(tex.width, tex.height, TextureFormat.RGBA32, false, linear);
            flat.ReadPixels(new Rect(0, 0, tex.width, tex.height), 0, 0);
            flat.Apply(false, false);
            RenderTexture.active = prev;
            RenderTexture.ReleaseTemporary(rt);

            string outPath = Path.Combine(outDir, $"shipped{suffix}.png");
            File.WriteAllBytes(outPath, flat.EncodeToPNG());
            Debug.Log($"[Dump] {path} -> {outPath}  ({tex.width}x{tex.height}, format={tex.format})");
            Object.DestroyImmediate(flat);
        }

        // The mesh matters as much as the maps: a normal map is inert without tangents, and the
        // handedness stored in tangent.w is the one thing a texture dump cannot show.
        var mesh = AssetDatabase.LoadAssetAtPath<Mesh>("Assets/KeeperStoneKit/Meshes/keeperstone.asset");
        if (mesh != null)
        {
            var t = mesh.tangents;
            int negW = 0, zero = 0;
            for (int i = 0; i < t.Length; i++)
            {
                if (t[i].w < 0f) negW++;
                if (t[i].sqrMagnitude < 0.0001f) zero++;
            }
            Debug.Log($"[Dump] mesh: verts={mesh.vertexCount} tangents={t.Length} " +
                      $"tangent.w<0={negW} ({(t.Length > 0 ? 100f * negW / t.Length : 0f):0.0}%) degenerate={zero} " +
                      $"uv={mesh.uv.Length} normals={mesh.normals.Length} bounds={mesh.bounds}");
        }
        Debug.Log("[Dump] DONE");
    }
}
