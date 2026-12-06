using System;
using System.Collections.Generic;
using System.IO;
using Unity.Mathematics;
using UnityEditor;
using UnityEditor.Rendering.HighDefinition;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;
using UnityEngine.Splines;
using Object = UnityEngine.Object;

/// <summary>
/// GameScene2 (volcano) rebuilt: one long ball path, lava dragon arena, procedural sky, particles and post-processing.
/// Steps (run separately): Assets (textures, materials, sky, volume profile), World (scene objects), Wire (director, dragon).
/// </summary>
public static class BV2
{
    const string Dir = "Assets/_Scenes/Level2";
    const string ScenePath = "Assets/_Scenes/GameScene2.unity";
    static readonly Vector3 VolcanoPos = new Vector3(0f, 0f, 300f);
    const float ConeR = 200f, ConeH = 135f, CraterR = 26f;
    const float BallY = 1.0f;

    // ====================================================================== entry points
    public static string All() { Assets(); World(); return Wire(); }

    public static string Assets()
    {
        Folders();
        MakeTextures();
        MakeMaterials();
        MakeSky();
        MakeProfile();
        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        return "assets ok";
    }

    // ====================================================================== math helpers
    static float Sm(float a, float b, float x) => Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(a, b, x));

    static float Hash(int x, int y, int z)
    {
        unchecked
        {
            int h = x * 374761393 + y * 668265263 + z * 1274126177;
            h = (h ^ (h >> 13)) * 1274126177;
            h ^= h >> 16;
            return (h & 0x7fffffff) / 2147483647f;
        }
    }

    static float VNoise(Vector3 p)
    {
        int x = Mathf.FloorToInt(p.x), y = Mathf.FloorToInt(p.y), z = Mathf.FloorToInt(p.z);
        float fx = p.x - x, fy = p.y - y, fz = p.z - z;
        fx = fx * fx * (3f - 2f * fx); fy = fy * fy * (3f - 2f * fy); fz = fz * fz * (3f - 2f * fz);
        float c000 = Hash(x, y, z), c100 = Hash(x + 1, y, z), c010 = Hash(x, y + 1, z), c110 = Hash(x + 1, y + 1, z);
        float c001 = Hash(x, y, z + 1), c101 = Hash(x + 1, y, z + 1), c011 = Hash(x, y + 1, z + 1), c111 = Hash(x + 1, y + 1, z + 1);
        float a = Mathf.Lerp(Mathf.Lerp(c000, c100, fx), Mathf.Lerp(c010, c110, fx), fy);
        float b = Mathf.Lerp(Mathf.Lerp(c001, c101, fx), Mathf.Lerp(c011, c111, fx), fy);
        return Mathf.Lerp(a, b, fz);
    }

    static float Fbm(Vector3 p, int oct)
    {
        float s = 0f, a = 0.5f, n = 0f;
        for (int i = 0; i < oct; i++) { s += VNoise(p) * a; n += a; p = p * 2.03f + new Vector3(7.1f, 3.7f, 5.3f); a *= 0.5f; }
        return s / n;
    }

    // tileable noise on a torus (for textures)
    static float TN(float u, float v, float freq, float off)
    {
        float a = u * Mathf.PI * 2f, b = v * Mathf.PI * 2f, r = freq * 0.16f;
        return Mathf.PerlinNoise(Mathf.Cos(a) * r + Mathf.Sin(b) * r + off, Mathf.Sin(a) * r + Mathf.Cos(b) * r + off * 1.7f);
    }

    // ====================================================================== the path (shared with the analysis lab)
    const float Sweep = 420f, R0 = 76f, R1 = 15f, Tpow = 1.35f, Rpow = 0.9f, WobAmp = 0.21f, WobN = 4.4f;

    public static Vector2 PathXZ(float u)
    {
        float th = (90f + Sweep * Mathf.Pow(u, Tpow)) * Mathf.Deg2Rad;
        float r = Mathf.Lerp(R0, R1, Mathf.Pow(u, Rpow));
        float fade = Sm(0.05f, 0.25f, u) * (1f - Sm(0.88f, 1f, u));
        r += WobAmp * r * Mathf.Sin(u * Mathf.PI * 2f * WobN) * fade;
        return new Vector2(Mathf.Cos(th) * r, Mathf.Sin(th) * r);
    }

    static List<Vector2> pathSamples;
    static List<Vector2> PathSamples()
    {
        if (pathSamples != null) return pathSamples;
        pathSamples = new List<Vector2>();
        for (int i = 0; i <= 600; i++) pathSamples.Add(PathXZ(i / 600f));
        return pathSamples;
    }

    static float DistToList(Vector2 p, List<Vector2> pts)
    {
        float best = float.MaxValue;
        foreach (var q in pts) { float d = (q - p).sqrMagnitude; if (d < best) best = d; }
        return Mathf.Sqrt(best);
    }

    // ====================================================================== terrain functions
    static float GroundY(float x, float z)
    {
        float r = Mathf.Sqrt(x * x + z * z);
        float dv = Mathf.Sqrt(x * x + (z - VolcanoPos.z) * (z - VolcanoPos.z));
        float m = Sm(105f, 330f, r) * Sm(ConeR + 30f, ConeR + 140f, dv);
        return m * (Mathf.PerlinNoise(x * 0.008f + 11f, z * 0.008f + 3f) * 24f + Mathf.PerlinNoise(x * 0.03f, z * 0.03f) * 5f);
    }

    static float ConeY(float x, float z)
    {
        float dx = x - VolcanoPos.x, dz = z - VolcanoPos.z;
        float r = Mathf.Sqrt(dx * dx + dz * dz);
        if (r >= ConeR) return 0f;
        float rr = Mathf.Max(r, CraterR);
        float h = ConeH * Mathf.Pow(1f - rr / ConeR, 1.35f);
        float ang = Mathf.Atan2(dz, dx);
        float g = Mathf.PerlinNoise(Mathf.Cos(ang) * 3.4f + 20f, Mathf.Sin(ang) * 3.4f + r * 0.011f);
        h += (g - 0.5f) * 0.26f * h * Sm(CraterR, CraterR + 34f, r);
        h += (Mathf.PerlinNoise(x * 0.045f + 3f, z * 0.045f) - 0.5f) * 11f * Sm(CraterR + 5f, CraterR + 55f, r) * (1f - Sm(ConeR * 0.78f, ConeR, r));
        if (r < CraterR) { float k = r / CraterR; h -= (1f - k * k) * 16f; }
        return Mathf.Max(0f, h);
    }

    static float MountY(float x, float z)
    {
        float r = Mathf.Sqrt(x * x + z * z);
        float m = Sm(520f, 780f, r) * (1f - Sm(1200f, 1500f, r));
        float n1 = 1f - Mathf.Abs(2f * Mathf.PerlinNoise(x * 0.0042f + 40f, z * 0.0042f + 9f) - 1f);
        float n2 = Mathf.PerlinNoise(x * 0.013f, z * 0.013f + 5f);
        float az = Mathf.Abs(Mathf.DeltaAngle(Mathf.Atan2(x, z) * Mathf.Rad2Deg, 0f));      // 0 = towards the volcano
        float openUp = 0.3f + 0.7f * Sm(10f, 55f, az);
        return m * openUp * (35f + n1 * n1 * 230f + n2 * 55f);
    }

    // ====================================================================== folders / textures
    static void Folders()
    {
        foreach (var f in new[] { "Materials", "Meshes", "Textures", "Shaders", "Sky" })
            if (!AssetDatabase.IsValidFolder(Dir + "/" + f)) AssetDatabase.CreateFolder(Dir, f);
    }

    static Texture2D WriteTex(string name, int w, int h, Func<float, float, Color> f, bool linear = false, bool normal = false, bool clamp = false)
    {
        var t = new Texture2D(w, h, TextureFormat.RGBA32, false, linear);
        var px = new Color[w * h];
        for (int y = 0; y < h; y++) for (int x = 0; x < w; x++) px[y * w + x] = f((x + 0.5f) / w, (y + 0.5f) / h);
        t.SetPixels(px); t.Apply();
        string path = Dir + "/Textures/" + name + ".png";
        File.WriteAllBytes(path, t.EncodeToPNG());
        Object.DestroyImmediate(t);
        AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
        var ti = (TextureImporter)AssetImporter.GetAtPath(path);
        ti.textureType = normal ? TextureImporterType.NormalMap : TextureImporterType.Default;
        ti.sRGBTexture = !linear && !normal;
        ti.mipmapEnabled = true;
        ti.wrapMode = clamp ? TextureWrapMode.Clamp : TextureWrapMode.Repeat;
        ti.alphaSource = TextureImporterAlphaSource.FromInput;
        ti.alphaIsTransparency = false;
        ti.SaveAndReimport();
        return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
    }

    static float BasaltH(float u, float v) => TN(u, v, 9f, 1f) * 0.5f + TN(u, v, 24f, 7f) * 0.3f + TN(u, v, 60f, 3f) * 0.2f;

    static void MakeTextures()
    {
        WriteTex("Basalt", 512, 512, (u, v) =>
        {
            float n = BasaltH(u, v);
            float crack = Mathf.SmoothStep(0.045f, 0f, Mathf.Abs(TN(u, v, 11f, 4f) - 0.5f));
            float k = 0.09f + 0.24f * n - crack * 0.07f;
            return new Color(k * 1.08f, k * 0.95f, k * 0.9f);
        });
        WriteTex("BasaltNormal", 512, 512, (u, v) =>
        {
            float e = 1f / 512f, s = 3.2f;
            float dx = (BasaltH(u - e, v) - BasaltH(u + e, v)) * s, dy = (BasaltH(u, v - e) - BasaltH(u, v + e)) * s;
            var n = new Vector3(dx, dy, 1f).normalized;
            return new Color(n.x * 0.5f + 0.5f, n.y * 0.5f + 0.5f, n.z * 0.5f + 0.5f, 1f);
        }, true, true);
        WriteTex("BasaltMask", 512, 512, (u, v) =>
        {
            float crack = Mathf.SmoothStep(0.05f, 0f, Mathf.Abs(TN(u, v, 11f, 4f) - 0.5f));
            float sm = 0.12f + 0.5f * Mathf.Pow(TN(u, v, 5f, 11f), 2.2f);
            return new Color(0f, 1f - crack * 0.6f, 1f, sm);
        }, true);

        WriteTex("Lava", 512, 512, (u, v) =>
        {
            const float g = 7f;
            float x = u * g, y = v * g;
            int ix = Mathf.FloorToInt(x), iy = Mathf.FloorToInt(y);
            float f1 = 9f, f2 = 9f;
            for (int dy = -1; dy <= 1; dy++)
                for (int dx = -1; dx <= 1; dx++)
                {
                    int cx = ix + dx, cy = iy + dy;
                    int wx = ((cx % 7) + 7) % 7, wy = ((cy % 7) + 7) % 7;
                    float px = cx + Hash(wx, wy, 1), py = cy + Hash(wx, wy, 2);
                    float d = Mathf.Sqrt((x - px) * (x - px) + (y - py) * (y - py));
                    if (d < f1) { f2 = f1; f1 = d; } else if (d < f2) f2 = d;
                }
            float edge = f2 - f1;
            float cracks = 1f - Mathf.SmoothStep(0f, 0.28f, edge);
            float heat = TN(u, v, 6f, 2f) * 0.6f + TN(u, v, 18f, 5f) * 0.4f;
            float glow = Mathf.Clamp01(cracks * 1.25f + (heat - 0.62f) * 1.1f);
            Color crust = new Color(0.05f, 0.018f, 0.014f) * (0.6f + 0.9f * heat);
            Color orange = new Color(1f, 0.2f, 0.02f), yellow = new Color(1f, 0.55f, 0.12f);
            Color hot = Color.Lerp(orange, yellow, Mathf.Clamp01((glow - 0.55f) * 2.2f));
            return Color.Lerp(crust, hot, Mathf.Pow(glow, 1.15f));
        });

        float RuneOn(float u, float v)
        {
            float x = (u - 0.5f) * 2f, y = (v - 0.5f) * 2f;
            float r = Mathf.Sqrt(x * x + y * y), th = Mathf.Atan2(y, x);
            float on = 0f;
            if (Mathf.Abs(r - 0.955f) < 0.014f || Mathf.Abs(r - 0.80f) < 0.01f || Mathf.Abs(r - 0.52f) < 0.008f || Mathf.Abs(r - 0.30f) < 0.012f) on = 1f;
            if (r > 0.83f && r < 0.93f)
            {
                float sector = (th + Mathf.PI) / (Mathf.PI * 2f) * 24f;
                int s = Mathf.FloorToInt(sector); float fs = sector - s;
                if (fs > 0.22f && fs < 0.78f)
                {
                    int cell = Mathf.Clamp(Mathf.FloorToInt((r - 0.83f) / 0.1f * 3f), 0, 2);
                    if (Hash(s, cell, 5) > 0.42f) on = 1f;
                }
            }
            if (r > 0.56f && r < 0.76f)
            {
                float sector = (th + Mathf.PI) / (Mathf.PI * 2f) * 8f;
                float fs = sector - Mathf.Floor(sector);
                if (Mathf.Abs(fs - 0.5f) < 0.035f * (1f + (r - 0.56f) * 6f)) on = 1f;
            }
            if (r < 0.26f)
            {
                float sector = (th + Mathf.PI) / (Mathf.PI * 2f) * 6f;
                float fs = sector - Mathf.Floor(sector);
                if (Mathf.Abs(fs - 0.5f) < 0.03f) on = 1f;
            }
            return on;
        }
        WriteTex("Runes", 1024, 1024, (u0, v0) =>
        {
            // 3x3 supersampling keeps the glyph edges smooth
            float acc = 0f;
            for (int sy = -1; sy <= 1; sy++) for (int sx = -1; sx <= 1; sx++) acc += RuneOn(u0 + sx / 3072f, v0 + sy / 3072f);
            Color c = new Color(1f, 0.45f, 0.1f) * (acc / 9f);
            c.a = 1f;
            return c;
        }, false, false, true);

        WriteTex("SoftDot", 128, 128, (u, v) =>
        {
            float x = u * 2f - 1f, y = v * 2f - 1f;
            float r = Mathf.Sqrt(x * x + y * y);
            float a = Mathf.Pow(Mathf.Clamp01(1f - r), 2.2f);
            return new Color(1f, 1f, 1f, a);
        }, false, false, true);

        WriteTex("SmokePuff", 256, 256, (u, v) =>
        {
            float x = u * 2f - 1f, y = v * 2f - 1f;
            float r = Mathf.Sqrt(x * x + y * y);
            float n = Fbm(new Vector3(u * 5f, v * 5f, 3.3f), 4);
            // the noise must never push the falloff past the quad border (that made hard-edged squares): window to 0 at r = 1
            float a = (1f - Sm(0.08f, 0.85f, r + (n - 0.5f) * 0.55f * (1f - r))) * (1f - Sm(0.62f, 0.98f, r));
            return new Color(1f, 1f, 1f, Mathf.Clamp01(a) * 0.95f);
        }, false, false, true);
    }

    // ====================================================================== materials
    static Material GetMat(string name, Shader shader)
    {
        string path = Dir + "/Materials/" + name + ".mat";
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (m == null) { m = new Material(shader); AssetDatabase.CreateAsset(m, path); }
        else m.shader = shader;
        return m;
    }

    static Material Lit(string name, Color c, float smooth, float metallic = 0f, Texture2D map = null, float tile = 1f, Texture2D normal = null, float normalScale = 1f, Texture2D mask = null)
    {
        var m = GetMat(name, Shader.Find("HDRP/Lit"));
        m.SetColor("_BaseColor", c);
        m.SetFloat("_Smoothness", smooth); m.SetFloat("_Metallic", metallic);
        m.SetTexture("_BaseColorMap", map);
        m.SetTextureScale("_BaseColorMap", new Vector2(tile, tile));
        m.SetTexture("_NormalMap", normal); m.SetFloat("_NormalScale", normalScale);
        m.SetTexture("_MaskMap", mask);
        if (mask != null) { m.SetFloat("_SmoothnessRemapMin", 0f); m.SetFloat("_SmoothnessRemapMax", smooth); m.SetFloat("_AORemapMin", 0f); m.SetFloat("_AORemapMax", 1f); }
        m.SetFloat("_UseEmissiveIntensity", 0f); m.SetColor("_EmissiveColor", Color.black);
        m.enableInstancing = true;
        HDMaterial.ValidateMaterial(m);
        EditorUtility.SetDirty(m);
        return m;
    }

    static Material Glow(string name, Color c, float nits, Texture2D map = null, float tile = 1f, Color? baseColor = null)
    {
        var m = Lit(name, baseColor ?? Color.black, 0.15f, 0f, null);
        m.SetFloat("_UseEmissiveIntensity", 1f); m.SetColor("_EmissiveColorLDR", c);
        m.SetColor("_EmissiveColor", c * nits);
        m.SetFloat("_EmissiveIntensityUnit", 0f); m.SetFloat("_EmissiveIntensity", nits);
        m.SetTexture("_EmissiveColorMap", map);
        if (map != null) { m.SetTexture("_BaseColorMap", map); m.SetTextureScale("_BaseColorMap", new Vector2(tile, tile)); }
        HDMaterial.ValidateMaterial(m);
        EditorUtility.SetDirty(m);
        return m;
    }

    static Material Fx(string name, string sprite, float nits, bool additive, float soft)
    {
        var m = GetMat(name, Shader.Find("Level2/LavaParticle"));
        m.SetTexture("_MainTex", AssetDatabase.LoadAssetAtPath<Texture2D>(Dir + "/Textures/" + sprite + ".png"));
        m.SetFloat("_Nits", nits); m.SetFloat("_Soft", soft);
        m.SetFloat("_SrcBlend", 5f); m.SetFloat("_DstBlend", additive ? 1f : 10f);
        m.renderQueue = 3000;
        EditorUtility.SetDirty(m);
        return m;
    }

    static Texture2D T(string name) => AssetDatabase.LoadAssetAtPath<Texture2D>(Dir + "/Textures/" + name + ".png");

    static void MakeMaterials()
    {
        Texture2D basalt = T("Basalt"), bn = T("BasaltNormal"), bm = T("BasaltMask");
        Lit("Ground", new Color(1f, 0.9f, 0.88f), 0.5f, 0f, basalt, 1f, bn, 1.1f, bm);
        Lit("Rock", new Color(0.8f, 0.72f, 0.7f), 0.45f, 0f, basalt, 3f, bn, 1.2f, bm);
        Lit("Mountain", new Color(0.5f, 0.42f, 0.42f), 0.25f, 0f, basalt, 1f, bn, 1f, bm);
        Lit("Crust", new Color(0.55f, 0.48f, 0.46f), 0.4f, 0f, basalt, 1.4f, bn, 1f, bm);
        Lit("Track", new Color(0.05f, 0.045f, 0.05f), 0.88f, 0.1f, basalt, 0.5f, bn, 0.6f, null);
        Lit("Obsidian", new Color(0.025f, 0.025f, 0.03f), 0.85f, 0.25f);
        Lit("PlatformStone", new Color(1f, 0.9f, 0.86f), 0.4f, 0f, basalt, 2f, bn, 0.35f, null);
        Glow("LavaSlope", new Color(1f, 0.62f, 0.4f), 2100f, T("Lava"), 1f);
        Lit("Crystal", new Color(0.03f, 0.028f, 0.045f), 0.96f, 0.5f);
        Glow("Lava", Color.white, 3400f, T("Lava"), 1f);
        Glow("LavaGlow", new Color(1f, 0.38f, 0.06f), 4200f);
        Glow("LavaHot", new Color(1f, 0.55f, 0.12f), 9000f);
        var ring = Glow("PlatformRing", Color.white, 4200f, T("Runes"), 1f);
        ring.SetColor("_BaseColor", new Color(0.09f, 0.07f, 0.065f)); ring.SetFloat("_Smoothness", 0.32f); ring.SetFloat("_Metallic", 0f);
        HDMaterial.ValidateMaterial(ring); EditorUtility.SetDirty(ring);
        Fx("FxAdd", "SoftDot", 3500f, true, 1.2f);
        Fx("FxEmber", "SoftDot", 9000f, true, 0.4f);
        Fx("FxFire", "SmokePuff", 4500f, true, 1.5f);
        Fx("FxSmoke", "SmokePuff", 2200f, false, 6f);
        Fx("FxAsh", "SoftDot", 1500f, false, 0.3f);
    }

    // ====================================================================== sky
    static Color SkyColor(Vector3 d)
    {
        // the volcano glow sits in the middle of the image (u = 0.5)
        Vector3 g = new Vector3(0f, 0f, -1f);
        Vector3 flat = new Vector3(d.x, 0f, d.z);
        float az = flat.sqrMagnitude > 1e-6f ? Mathf.Max(0f, Vector3.Dot(flat.normalized, g)) : 0f;
        float zone = Mathf.Pow(az, 3.2f);
        float el = d.y;

        Color zenith = new Color(0.014f, 0.011f, 0.022f), high = new Color(0.11f, 0.03f, 0.035f), low = new Color(0.5f, 0.12f, 0.045f), hot = new Color(2.4f, 0.58f, 0.12f);
        Color col = Color.Lerp(low, high, Mathf.Pow(Sm(0f, 0.75f, el), 0.7f));
        col = Color.Lerp(col, zenith, Sm(0.45f, 1f, el));
        float band = Mathf.Exp(-Mathf.Abs(el) * 4.2f);
        col += hot * band * (0.1f + 0.95f * zone);
        // glow of the plume above the volcano
        float plume = Mathf.Exp(-Mathf.Pow((el - 0.34f) * 2.8f, 2f)) * zone * 0.4f;
        col += new Color(1.2f, 0.28f, 0.07f) * plume;

        Vector3 q = d * 2.3f + new Vector3(3.1f, 1.7f, 9.2f);
        float c = Fbm(q, 5), c2 = Fbm(q * 2.4f + new Vector3(11f, 4f, 2f), 4);
        float dens = c * 0.72f + c2 * 0.34f;
        float cover = Sm(0.42f, 0.7f, dens) * Sm(-0.04f, 0.16f, el);
        float shifted = Fbm(q + new Vector3(0f, -0.45f, 0f), 5) * 0.72f + Fbm((q + new Vector3(0f, -0.45f, 0f)) * 2.4f + new Vector3(11f, 4f, 2f), 4) * 0.34f;
        float edge = Mathf.Clamp01((dens - shifted) * 7f + 0.18f);
        Color cloudDark = new Color(0.013f, 0.009f, 0.011f);
        Color cloudLit = hot * (0.28f + 0.95f * zone) * Mathf.Pow(1f - Mathf.Clamp01(el * 1.5f), 1.4f);
        Color cloud = Color.Lerp(cloudDark, cloudLit, Mathf.Clamp01(edge * 0.95f + 0.1f * (1f - el)));
        col = Color.Lerp(col, cloud, cover * 0.93f);

        if (el < 0f) col = Color.Lerp(col, new Color(0.06f, 0.02f, 0.014f), Mathf.Clamp01(-el * 6f));
        col.a = 1f;
        return col;
    }

    static void MakeSky()
    {
        const int W = 2048, H = 1024;
        var tex = new Texture2D(W, H, TextureFormat.RGBAFloat, false, true);
        var px = new Color[W * H];
        for (int y = 0; y < H; y++)
        {
            float theta = (y + 0.5f) / H * Mathf.PI;               // 0 = straight up
            for (int x = 0; x < W; x++)
            {
                float phi = (x + 0.5f) / W * Mathf.PI * 2f;         // u = 0.5  ->  phi = pi
                var d = new Vector3(Mathf.Sin(theta) * Mathf.Sin(phi), Mathf.Cos(theta), Mathf.Sin(theta) * Mathf.Cos(phi));
                px[(H - 1 - y) * W + x] = SkyColor(d);              // texture row 0 is the bottom
            }
        }
        tex.SetPixels(px); tex.Apply();
        string path = Dir + "/Sky/VolcanoSky.exr";
        File.WriteAllBytes(path, tex.EncodeToEXR(Texture2D.EXRFlags.CompressZIP));
        Object.DestroyImmediate(tex);
        AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
        var ti = (TextureImporter)AssetImporter.GetAtPath(path);
        ti.textureShape = TextureImporterShape.TextureCube;
        ti.generateCubemap = TextureImporterGenerateCubemap.AutoCubemap;
        ti.sRGBTexture = false;
        ti.mipmapEnabled = true;
        ti.textureCompression = TextureImporterCompression.Uncompressed;
        ti.maxTextureSize = 2048;
        ti.wrapMode = TextureWrapMode.Clamp;
        ti.SaveAndReimport();
    }

    // ====================================================================== post-processing profile
    static void MakeProfile()
    {
        const string profilePath = Dir + "/VolcanoVolume.asset";
        AssetDatabase.DeleteAsset(profilePath);
        var profile = ScriptableObject.CreateInstance<VolumeProfile>();
        AssetDatabase.CreateAsset(profile, profilePath);
        T Add<T>() where T : VolumeComponent { var c = profile.Add<T>(false); AssetDatabase.AddObjectToAsset(c, profile); return c; }

        Add<VisualEnvironment>().skyType.Override((int)SkyType.HDRI);
        var sky = Add<HDRISky>();
        sky.hdriSky.Override(AssetDatabase.LoadAssetAtPath<Cubemap>(Dir + "/Sky/VolcanoSky.exr"));
        sky.exposure.Override(11.2f);
        sky.rotation.Override(0f);

        var fog = Add<Fog>();
        fog.enabled.Override(true);
        fog.colorMode.Override(FogColorMode.ConstantColor);
        fog.color.Override(new Color(0.34f, 0.1f, 0.05f));
        fog.maxFogDistance.Override(2200f);
        fog.meanFreePath.Override(260f);
        fog.baseHeight.Override(0f);
        fog.maximumHeight.Override(90f);
        fog.enableVolumetricFog.Override(true);
        fog.albedo.Override(new Color(0.78f, 0.34f, 0.2f));
        fog.anisotropy.Override(0.55f);
        fog.globalLightProbeDimmer.Override(1f);
        fog.depthExtent.Override(520f);

        var exp = Add<Exposure>(); exp.mode.Override(ExposureMode.Fixed); exp.fixedExposure.Override(11.2f);
        Add<Tonemapping>().mode.Override(TonemappingMode.ACES);
        var bloom = Add<Bloom>();
        bloom.intensity.Override(0.38f); bloom.threshold.Override(0.85f); bloom.scatter.Override(0.78f);
        bloom.highQualityFiltering = true;
        bloom.tint.Override(new Color(1f, 0.82f, 0.65f));
        var col = Add<ColorAdjustments>();
        col.contrast.Override(14f); col.saturation.Override(12f); col.colorFilter.Override(new Color(1f, 0.97f, 0.94f));
        var wb = Add<WhiteBalance>(); wb.temperature.Override(8f); wb.tint.Override(-3f);
        var smh = Add<ShadowsMidtonesHighlights>();
        smh.shadows.Override(new Vector4(0.9f, 0.95f, 1.18f, -0.06f));
        smh.midtones.Override(new Vector4(1f, 0.97f, 0.95f, 0f));
        smh.highlights.Override(new Vector4(1.12f, 1.0f, 0.9f, 0.04f));
        var vig = Add<Vignette>(); vig.intensity.Override(0.34f); vig.smoothness.Override(0.55f); vig.color.Override(new Color(0.05f, 0.01f, 0.01f));
        var grain = Add<FilmGrain>(); grain.type.Override(FilmGrainLookup.Thin1); grain.intensity.Override(0.16f); grain.response.Override(0.8f);
        var ca = Add<ChromaticAberration>(); ca.intensity.Override(0.07f);
        var mb = Add<MotionBlur>(); mb.intensity.Override(0.15f);
        var ssao = Add<ScreenSpaceAmbientOcclusion>(); ssao.intensity.Override(0.85f); ssao.radius.Override(1.5f);
        var ssr = Add<ScreenSpaceReflection>(); ssr.enabled.Override(true);
        var gi = Add<GlobalIllumination>(); gi.enable.Override(true); gi.fullResolutionSS.Override(false);
        var cs = Add<ContactShadows>(); cs.enable.Override(true); cs.length.Override(0.25f);
        var flare = Add<ScreenSpaceLensFlare>(); flare.intensity.Override(0.18f); flare.tintColor.Override(new Color(1f, 0.7f, 0.5f));
        var sh = Add<HDShadowSettings>(); sh.maxShadowDistance.Override(260f);
        EditorUtility.SetDirty(profile);
    }

    // ====================================================================== mesh helpers
    static Mesh Save(Mesh m)
    {
        string path = Dir + "/Meshes/" + m.name + ".asset";
        AssetDatabase.DeleteAsset(path);
        AssetDatabase.CreateAsset(m, path);
        return AssetDatabase.LoadAssetAtPath<Mesh>(path);
    }

    static void AddTri(List<int> t, List<Vector3> v, int a, int b, int c, Vector3 desired)
    {
        Vector3 n = Vector3.Cross(v[b] - v[a], v[c] - v[a]);
        if (Vector3.Dot(n, desired) >= 0f) t.AddRange(new[] { a, b, c }); else t.AddRange(new[] { a, c, b });
    }

    class MB
    {
        public readonly List<Vector3> v = new List<Vector3>(), n = new List<Vector3>();
        public readonly List<Vector2> uv = new List<Vector2>();
        public readonly List<int>[] tris;
        public MB(int subs) { tris = new List<int>[subs]; for (int i = 0; i < subs; i++) tris[i] = new List<int>(); }
        static readonly Vector3[] FN = { Vector3.right, Vector3.left, Vector3.up, Vector3.down, Vector3.forward, Vector3.back };
        static readonly Vector3[] FU = { Vector3.up, Vector3.forward, Vector3.forward, Vector3.right, Vector3.right, Vector3.up };
        static readonly Vector3[] FV = { Vector3.forward, Vector3.up, Vector3.right, Vector3.forward, Vector3.up, Vector3.right };

        public void Box(Vector3 center, Quaternion rot, Vector3 size, int sub = 0)
        {
            for (int f = 0; f < 6; f++)
            {
                Vector3 nrm = FN[f], u = FU[f], w = FV[f];
                Vector3[] c = { nrm * 0.5f - u * 0.5f - w * 0.5f, nrm * 0.5f + u * 0.5f - w * 0.5f, nrm * 0.5f + u * 0.5f + w * 0.5f, nrm * 0.5f - u * 0.5f + w * 0.5f };
                int b = v.Count;
                for (int i = 0; i < 4; i++) { v.Add(center + rot * Vector3.Scale(c[i], size)); n.Add(rot * nrm); }
                uv.Add(new Vector2(0, 0)); uv.Add(new Vector2(1, 0)); uv.Add(new Vector2(1, 1)); uv.Add(new Vector2(0, 1));
                bool front = Vector3.Dot(Vector3.Cross(v[b + 1] - v[b], v[b + 2] - v[b]), rot * nrm) > 0f;
                if (front) tris[sub].AddRange(new[] { b, b + 1, b + 2, b, b + 2, b + 3 });
                else tris[sub].AddRange(new[] { b, b + 2, b + 1, b, b + 3, b + 2 });
            }
        }

        public void Tri(Vector3 a, Vector3 b, Vector3 c, Vector3 inside, int sub = 0)
        {
            Vector3 nrm = Vector3.Cross(b - a, c - a).normalized;
            if (Vector3.Dot(nrm, (a + b + c) / 3f - inside) < 0f) { Vector3 t = b; b = c; c = t; nrm = -nrm; }
            int i = v.Count;
            v.Add(a); v.Add(b); v.Add(c); n.Add(nrm); n.Add(nrm); n.Add(nrm);
            uv.Add(new Vector2(0, 0)); uv.Add(new Vector2(0, 1)); uv.Add(new Vector2(1, 0));
            tris[sub].AddRange(new[] { i, i + 1, i + 2 });
        }

        public Mesh ToMesh(string name)
        {
            var m = new Mesh { name = name, indexFormat = IndexFormat.UInt32 };
            m.SetVertices(v); m.SetNormals(n); m.SetUVs(0, uv);
            m.subMeshCount = tris.Length;
            for (int i = 0; i < tris.Length; i++) m.SetTriangles(tris[i], i);
            m.RecalculateBounds();
            return Save(m);
        }
    }

    // polar height-field mesh: ring radii + segments, y from f(x, z)
    static Mesh PolarMesh(string name, Vector3 center, float[] radii, int seg, Func<float, float, float> y, float uvScale)
    {
        var v = new List<Vector3>(); var uv = new List<Vector2>(); var t = new List<int>();
        for (int i = 0; i < radii.Length; i++)
            for (int j = 0; j <= seg; j++)
            {
                float a = (j % seg) * Mathf.PI * 2f / seg;
                float x = center.x + Mathf.Cos(a) * radii[i], z = center.z + Mathf.Sin(a) * radii[i];
                v.Add(new Vector3(x, y(x, z), z)); uv.Add(new Vector2(x, z) / uvScale);
            }
        for (int i = 0; i < radii.Length - 1; i++)
            for (int j = 0; j < seg; j++)
            {
                int a = i * (seg + 1) + j, b = a + 1, c = a + seg + 1, d = c + 1;
                AddTri(t, v, a, c, b, Vector3.up); AddTri(t, v, b, c, d, Vector3.up);
            }
        var m = new Mesh { name = name, indexFormat = IndexFormat.UInt32 };
        m.SetVertices(v); m.SetUVs(0, uv); m.SetTriangles(t, 0); m.RecalculateNormals(); m.RecalculateBounds();
        return Save(m);
    }

    static float[] Radii(float r0, float r1, int n, float power)
    {
        var r = new float[n + 1];
        for (int i = 0; i <= n; i++) r[i] = Mathf.Lerp(r0, r1, Mathf.Pow(i / (float)n, power));
        return r;
    }

    static Mesh RibbonMesh(string name, List<Vector3> pts, float width, float vScale, Func<int, float> widthMul = null)
    {
        var v = new List<Vector3>(); var uv = new List<Vector2>(); var t = new List<int>();
        float dist = 0f;
        for (int i = 0; i < pts.Count; i++)
        {
            Vector3 tan = pts[Mathf.Min(i + 1, pts.Count - 1)] - pts[Mathf.Max(i - 1, 0)]; tan.y = 0f; tan.Normalize();
            Vector3 side = Vector3.Cross(Vector3.up, tan);
            float w = width * 0.5f * (widthMul != null ? widthMul(i) : 1f);
            if (i > 0) dist += (pts[i] - pts[i - 1]).magnitude;
            v.Add(pts[i] - side * w); uv.Add(new Vector2(0f, dist * vScale));
            v.Add(pts[i] + side * w); uv.Add(new Vector2(1f, dist * vScale));
        }
        for (int i = 0; i < pts.Count - 1; i++)
        {
            int a = i * 2, b = a + 1, c = a + 2, d = a + 3;
            AddTri(t, v, a, b, c, Vector3.up); AddTri(t, v, b, d, c, Vector3.up);
        }
        var m = new Mesh { name = name, indexFormat = IndexFormat.UInt32 };
        m.SetVertices(v); m.SetUVs(0, uv); m.SetTriangles(t, 0); m.RecalculateNormals(); m.RecalculateBounds();
        return Save(m);
    }

    static List<Vector3> OffsetLine(List<Vector3> pts, float d, float dy)
    {
        var r = new List<Vector3>();
        for (int i = 0; i < pts.Count; i++)
        {
            Vector3 tan = pts[Mathf.Min(i + 1, pts.Count - 1)] - pts[Mathf.Max(i - 1, 0)]; tan.y = 0f; tan.Normalize();
            r.Add(pts[i] + Vector3.Cross(Vector3.up, tan) * d + Vector3.up * dy);
        }
        return r;
    }

    static Mesh RockMesh(int seed, float spikiness)
    {
        var rng = new System.Random(seed);
        // icosahedron, subdivided once, displaced
        float t = (1f + Mathf.Sqrt(5f)) / 2f;
        var verts = new List<Vector3> { new Vector3(-1, t, 0), new Vector3(1, t, 0), new Vector3(-1, -t, 0), new Vector3(1, -t, 0), new Vector3(0, -1, t), new Vector3(0, 1, t), new Vector3(0, -1, -t), new Vector3(0, 1, -t), new Vector3(t, 0, -1), new Vector3(t, 0, 1), new Vector3(-t, 0, -1), new Vector3(-t, 0, 1) };
        for (int i = 0; i < verts.Count; i++) verts[i] = verts[i].normalized;
        int[] f = { 0, 11, 5, 0, 5, 1, 0, 1, 7, 0, 7, 10, 0, 10, 11, 1, 5, 9, 5, 11, 4, 11, 10, 2, 10, 7, 6, 7, 1, 8, 3, 9, 4, 3, 4, 2, 3, 2, 6, 3, 6, 8, 3, 8, 9, 4, 9, 5, 2, 4, 11, 6, 2, 10, 8, 6, 7, 9, 8, 1 };
        var cache = new Dictionary<long, int>();
        int Mid(int a, int b)
        {
            long k = a < b ? ((long)a << 32) | (uint)b : ((long)b << 32) | (uint)a;
            if (cache.TryGetValue(k, out int idx)) return idx;
            verts.Add(((verts[a] + verts[b]) * 0.5f).normalized); cache[k] = verts.Count - 1; return verts.Count - 1;
        }
        var faces = new List<int>();
        for (int i = 0; i < f.Length; i += 3)
        {
            int a = f[i], b = f[i + 1], c = f[i + 2], ab = Mid(a, b), bc = Mid(b, c), ca = Mid(c, a);
            faces.AddRange(new[] { a, ab, ca, b, bc, ab, c, ca, bc, ab, bc, ca });
        }
        var disp = new Vector3[verts.Count];
        for (int i = 0; i < verts.Count; i++)
        {
            float n = Fbm(verts[i] * 1.6f + new Vector3(seed * 3.7f, 0, 0), 3);
            float rad = 0.62f + (float)rng.NextDouble() * 0.16f + n * 0.5f * (0.5f + spikiness);
            disp[i] = new Vector3(verts[i].x * rad, verts[i].y * rad * (0.75f + 0.5f * spikiness), verts[i].z * rad) * 2f;
        }
        var mb = new MB(1);
        for (int i = 0; i < faces.Count; i += 3) mb.Tri(disp[faces[i]], disp[faces[i + 1]], disp[faces[i + 2]], Vector3.zero);
        return mb.ToMesh("VRock_" + seed);
    }

    static Mesh CrystalMesh(int seed)
    {
        var rng = new System.Random(seed);
        var mb = new MB(1);
        int sides = 6; float h = 1f, r = 0.28f + (float)rng.NextDouble() * 0.1f;
        var ring0 = new Vector3[sides]; var ring1 = new Vector3[sides];
        for (int i = 0; i < sides; i++)
        {
            float a = i * Mathf.PI * 2f / sides + (float)rng.NextDouble() * 0.25f;
            ring0[i] = new Vector3(Mathf.Cos(a) * r, 0f, Mathf.Sin(a) * r);
            ring1[i] = new Vector3(Mathf.Cos(a) * r * 0.82f, h * 0.72f, Mathf.Sin(a) * r * 0.82f);
        }
        Vector3 apex = new Vector3((float)(rng.NextDouble() - 0.5) * 0.12f, h, (float)(rng.NextDouble() - 0.5) * 0.12f);
        Vector3 inside = new Vector3(0f, h * 0.4f, 0f);
        for (int i = 0; i < sides; i++)
        {
            int j = (i + 1) % sides;
            mb.Tri(ring0[i], ring0[j], ring1[j], inside); mb.Tri(ring0[i], ring1[j], ring1[i], inside);
            mb.Tri(ring1[i], ring1[j], apex, inside);
        }
        return mb.ToMesh("Crystal_" + seed);
    }

    // ====================================================================== scene helpers
    static GameObject Inst(string name, Mesh mesh, Material mat, Transform parent, Vector3 pos, Quaternion rot, Vector3 scale, bool cast = true)
    {
        var g = new GameObject(name);
        g.transform.SetParent(parent, false);
        g.transform.SetPositionAndRotation(pos, rot);
        g.transform.localScale = scale;
        g.AddComponent<MeshFilter>().sharedMesh = mesh;
        var r = g.AddComponent<MeshRenderer>();
        r.sharedMaterial = mat;
        if (!cast) r.shadowCastingMode = ShadowCastingMode.Off;
        return g;
    }

    static GameObject Prim(string name, PrimitiveType type, Transform parent, Vector3 pos, Vector3 scale, Material m, bool cast = true)
    {
        var g = GameObject.CreatePrimitive(type);
        Object.DestroyImmediate(g.GetComponent<Collider>());
        g.name = name;
        g.transform.SetParent(parent, false);
        g.transform.position = pos;
        g.transform.localScale = scale;
        var r = g.GetComponent<MeshRenderer>();
        r.sharedMaterial = m;
        if (!cast) r.shadowCastingMode = ShadowCastingMode.Off;
        return g;
    }

    static Light MakeLight(Transform parent, Vector3 worldPos, Color color, float lumen, float range, string name = "Light")
    {
        var g = new GameObject(name);
        g.transform.SetParent(parent, false);
        g.transform.position = worldPos;
        var hd = g.AddComponent<HDAdditionalLightData>();
        var l = g.GetComponent<Light>();
        l.type = LightType.Point; l.color = color; l.range = range; l.shadows = LightShadows.None;
        hd.SetIntensity(lumen, LightUnit.Lumen);
        return l;
    }

    // ---- particle systems
    static ParticleSystem NewPS(string name, Transform parent, Vector3 worldPos, Material mat)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.transform.position = worldPos;
        var ps = go.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var r = go.GetComponent<ParticleSystemRenderer>();
        r.renderMode = ParticleSystemRenderMode.Billboard;
        r.sharedMaterial = mat;
        r.shadowCastingMode = ShadowCastingMode.Off;
        r.receiveShadows = false;
        return ps;
    }

    static Gradient Grad(Color a, Color b, Color c, float aMid = 1f, float fadeIn = 0.1f, float fadeOut = 1f)
    {
        var g = new Gradient();
        g.SetKeys(new[] { new GradientColorKey(a, 0f), new GradientColorKey(b, 0.45f), new GradientColorKey(c, 1f) },
                  new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, fadeIn), new GradientAlphaKey(aMid, 0.6f), new GradientAlphaKey(0f, fadeOut) });
        return g;
    }

    static ParticleSystem Fire(string name, Transform parent, Vector3 pos, Material mat, float size, float rate, float life, float rise, bool world = true)
    {
        var ps = NewPS(name, parent, pos, mat);
        var main = ps.main;
        main.loop = true; main.playOnAwake = true;
        main.simulationSpace = world ? ParticleSystemSimulationSpace.World : ParticleSystemSimulationSpace.Local;
        main.startLifetime = new ParticleSystem.MinMaxCurve(life * 0.6f, life);
        main.startSpeed = new ParticleSystem.MinMaxCurve(0f, 0.8f);
        main.startSize = new ParticleSystem.MinMaxCurve(size * 0.6f, size);
        main.startRotation = new ParticleSystem.MinMaxCurve(0f, 6.28f);
        main.gravityModifier = -rise / 9.81f;
        main.maxParticles = 600;
        var em = ps.emission; em.rateOverTime = rate;
        var sh = ps.shape; sh.shapeType = ParticleSystemShapeType.Sphere; sh.radius = size * 0.3f;
        var col = ps.colorOverLifetime; col.enabled = true;
        col.color = Grad(new Color(1f, 0.92f, 0.55f), new Color(1f, 0.38f, 0.05f), new Color(0.35f, 0.05f, 0.02f), 0.7f, 0.12f);
        var sol = ps.sizeOverLifetime; sol.enabled = true;
        sol.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 0.5f), new Keyframe(0.3f, 1f), new Keyframe(1f, 0.15f)));
        ps.Play();
        return ps;
    }

    static ParticleSystem Fountain(string name, Transform parent, Vector3 pos, Material mat, float height, float size)
    {
        var ps = NewPS(name, parent, pos, mat);
        float speed = Mathf.Sqrt(2f * 9.81f * 0.55f * height);
        var main = ps.main;
        main.loop = true; main.playOnAwake = false;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.startLifetime = new ParticleSystem.MinMaxCurve(speed / 9.81f * 0.9f, speed / 9.81f * 1.5f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(speed * 0.6f, speed);
        main.startSize = new ParticleSystem.MinMaxCurve(size * 0.5f, size);
        main.startRotation = new ParticleSystem.MinMaxCurve(0f, 6.28f);
        main.gravityModifier = 0.55f;
        main.maxParticles = 1500;
        var em = ps.emission; em.rateOverTime = 150f;
        var sh = ps.shape; sh.shapeType = ParticleSystemShapeType.Cone; sh.angle = 14f; sh.radius = size * 0.6f;
        var col = ps.colorOverLifetime; col.enabled = true;
        col.color = Grad(new Color(1f, 0.95f, 0.6f), new Color(1f, 0.4f, 0.06f), new Color(0.3f, 0.04f, 0.02f), 0.9f, 0.05f);
        var sol = ps.sizeOverLifetime; sol.enabled = true;
        sol.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 0.8f), new Keyframe(0.5f, 1f), new Keyframe(1f, 0.3f)));
        return ps;
    }

    static ParticleSystem SmokeColumn(string name, Transform parent, Vector3 pos, Material mat, float size, float rate, float speed, float life)
    {
        var ps = NewPS(name, parent, pos, mat);
        var main = ps.main;
        main.loop = true; main.playOnAwake = false;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.startLifetime = new ParticleSystem.MinMaxCurve(life * 0.7f, life);
        main.startSpeed = new ParticleSystem.MinMaxCurve(speed * 0.7f, speed);
        main.startSize = new ParticleSystem.MinMaxCurve(size * 0.7f, size);
        main.startRotation = new ParticleSystem.MinMaxCurve(0f, 6.28f);
        main.gravityModifier = 0f;
        main.maxParticles = 600;
        var em = ps.emission; em.rateOverTime = rate;
        var sh = ps.shape; sh.shapeType = ParticleSystemShapeType.Cone; sh.angle = 9f; sh.radius = size * 0.35f;
        sh.rotation = new Vector3(-90f, 0f, 0f);
        var col = ps.colorOverLifetime; col.enabled = true;
        var g = new Gradient();
        // warm embers at the vent, cooling to a brown that still catches the glow of the volcano (pure dark made black polka dots)
        g.SetKeys(new[] { new GradientColorKey(new Color(1f, 0.42f, 0.12f), 0f), new GradientColorKey(new Color(0.55f, 0.22f, 0.11f), 0.2f), new GradientColorKey(new Color(0.24f, 0.12f, 0.09f), 1f) },
                  new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(0.7f, 0.12f), new GradientAlphaKey(0.42f, 0.65f), new GradientAlphaKey(0f, 1f) });
        col.color = g;
        var sol = ps.sizeOverLifetime; sol.enabled = true;
        sol.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 0.35f), new Keyframe(1f, 1.9f)));
        var noise = ps.noise; noise.enabled = true; noise.strength = 3.2f; noise.frequency = 0.08f; noise.scrollSpeed = 0.2f;
        var rot = ps.rotationOverLifetime; rot.enabled = true; rot.z = new ParticleSystem.MinMaxCurve(-0.3f, 0.3f);
        return ps;
    }

    // ====================================================================== scene
    public static string World()
    {
        Folders();
        EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
        pathSamples = null;

        // old level out
        var old = GameObject.Find("Level2");
        if (old != null) Object.DestroyImmediate(old);
        AssetDatabase.DeleteAsset(Dir + "/Meshes");
        AssetDatabase.CreateFolder(Dir, "Meshes");

        Transform root = new GameObject("Level2").transform;
        Material Mtl(string n) => AssetDatabase.LoadAssetAtPath<Material>(Dir + "/Materials/" + n + ".mat");

        var pathPts = PathSamples();
        var avoid = new List<Vector2>(pathPts);
        // lava river from the crater to the gate
        Vector2 gate = PathXZ(0f);
        var river = new List<Vector3>();
        for (int i = 0; i <= 90; i++)
        {
            float t = i / 90f;
            float z = Mathf.Lerp(VolcanoPos.z - CraterR - 2f, gate.y + 2f, t);
            float x = Mathf.Sin(t * 11f) * 14f * Mathf.Sin(t * Mathf.PI) * (0.4f + 0.6f * t) + Mathf.Lerp(0f, gate.x, t * t);
            float y = Mathf.Max(ConeY(x, z), GroundY(x, z)) + (t < 0.5f ? 0.55f : 0.25f);
            river.Add(new Vector3(x, y, z));
            avoid.Add(new Vector2(x, z));
        }

        BuildGround(root, Mtl, pathPts);
        BuildMountains(root, Mtl);
        BuildVolcano(root, Mtl, river);
        BuildPlatform(root, Mtl);
        BuildTrack(root, Mtl);
        BuildScenery(root, Mtl, avoid);
        BuildAtmosphere(root, Mtl);

        EditorSceneManager.MarkSceneDirty(root.gameObject.scene);
        EditorSceneManager.SaveScene(root.gameObject.scene);
        AssetDatabase.SaveAssets();
        return "world ok";
    }

    // ---------------------------------------------------------------- ground
    static void BuildGround(Transform root, Func<string, Material> Mtl, List<Vector2> pathPts)
    {
        var mesh = PolarMesh("Ground", Vector3.zero, Radii(0f, 1500f, 120, 2.1f), 140, GroundY, 8f);
        Inst("Ground", mesh, Mtl("Ground"), root, Vector3.zero, Quaternion.identity, Vector3.one, false);

        // glowing cracks on the plain
        var rng = new System.Random(5);
        for (int c = 0; c < 44; c++)
        {
            float a = (float)rng.NextDouble() * 6.283f, r = 22f + (float)rng.NextDouble() * 190f;
            Vector2 p = new Vector2(Mathf.Cos(a) * r, Mathf.Sin(a) * r);
            if (DistToList(p, pathPts) < 9f) continue;
            float dir = (float)rng.NextDouble() * 6.283f;
            var pts = new List<Vector3>();
            for (int i = 0; i < 16; i++)
            {
                pts.Add(new Vector3(p.x, GroundY(p.x, p.y) + 0.05f, p.y));
                dir += ((float)rng.NextDouble() - 0.5f) * 1.2f;
                p += new Vector2(Mathf.Cos(dir), Mathf.Sin(dir)) * 3.6f;
            }
            float w = 0.4f + (float)rng.NextDouble() * 1.3f;
            var cm = RibbonMesh("Crack_" + c, pts, w, 0.25f, i => Mathf.Sin(i / 15f * Mathf.PI) * 0.9f + 0.1f);
            Inst("Crack", cm, Mtl("Lava"), root, Vector3.zero, Quaternion.identity, Vector3.one, false);
            if (c % 6 == 0) MakeLight(root, pts[pts.Count / 2] + Vector3.up * 1.4f, new Color(1f, 0.4f, 0.1f), 14000f, 12f);
        }
    }

    static void BuildMountains(Transform root, Func<string, Material> Mtl)
    {
        var mesh = PolarMesh("Mountains", Vector3.zero, Radii(500f, 1500f, 56, 1f), 260, MountY, 90f);
        Inst("Mountains", mesh, Mtl("Mountain"), root, new Vector3(0f, -4f, 0f), Quaternion.identity, Vector3.one, false);
    }

    // ---------------------------------------------------------------- volcano
    static void BuildVolcano(Transform root, Func<string, Material> Mtl, List<Vector3> river)
    {
        var rs = new List<float> { 0f, 9f, 18f, CraterR - 4f, CraterR, CraterR + 5f };
        for (int i = 1; i <= 26; i++) rs.Add(CraterR + 5f + (ConeR - CraterR - 5f) * Mathf.Pow(i / 26f, 1.25f));
        var cone = PolarMesh("VolcanoCone", VolcanoPos, rs.ToArray(), 112, ConeY, 22f);
        Inst("Volcano", cone, Mtl("Rock"), root, Vector3.zero, Quaternion.identity, Vector3.one);

        // crater lava lake
        float lakeY = ConeY(VolcanoPos.x + 1f, VolcanoPos.z) + 0.6f;
        var lake = Prim("CraterLava", PrimitiveType.Cylinder, root, new Vector3(VolcanoPos.x, lakeY, VolcanoPos.z), new Vector3(CraterR * 1.85f, 0.3f, CraterR * 1.85f), Mtl("Lava"), false);
        lake.AddComponent<RiverFlow>();
        var rim = Prim("CraterGlow", PrimitiveType.Cylinder, root, new Vector3(VolcanoPos.x, lakeY + 0.2f, VolcanoPos.z), new Vector3(CraterR * 1.2f, 0.2f, CraterR * 1.2f), Mtl("LavaHot"), false);

        Vector3 crater = new Vector3(VolcanoPos.x, lakeY, VolcanoPos.z);
        MakeLight(root, crater + Vector3.up * 14f, new Color(1f, 0.4f, 0.1f), 6000000f, 700f, "CraterLight");
        MakeLight(root, crater + Vector3.up * 70f, new Color(1f, 0.32f, 0.08f), 3000000f, 400f, "PlumeLight");

        // lava streams down the slopes
        for (int s = 0; s < 16; s++)
        {
            float a = s * 0.39f + 0.2f;
            var pts = new List<Vector3>();
            float len = ConeR * (0.62f + (s % 4) * 0.1f);
            for (int i = 0; i <= 40; i++)
            {
                float r = CraterR + 2f + (len - CraterR) * i / 40f;
                float aa = a + 0.06f * Mathf.Sin(i * 0.55f + s);
                float x = VolcanoPos.x + Mathf.Cos(aa) * r, z = VolcanoPos.z + Mathf.Sin(aa) * r;
                pts.Add(new Vector3(x, ConeY(x, z) + 0.7f, z));
            }
            var sm = RibbonMesh("Stream_" + s, pts, 5.5f, 0.07f, i => Mathf.Max(0.12f, (0.6f + 0.4f * Mathf.Sin(i * 0.5f + s)) * (i > 30 ? (40 - i) / 10f : 1f)));
            var g = Inst("Stream", sm, Mtl("LavaSlope"), root, Vector3.zero, Quaternion.identity, Vector3.one, false);
            g.AddComponent<RiverFlow>();
        }

        // the lava river that feeds the path
        var rm = RibbonMesh("LavaRiver", river, 7.5f, 0.09f, i => 1f - 0.25f * (i / 90f));
        var rg = Inst("LavaRiver", rm, Mtl("Lava"), root, Vector3.zero, Quaternion.identity, Vector3.one, false);
        rg.AddComponent<RiverFlow>();
        var cm = RibbonMesh("RiverCrust", OffsetLine(river, 0f, -0.18f), 12.5f, 0.12f);
        Inst("RiverCrust", cm, Mtl("Crust"), root, Vector3.zero, Quaternion.identity, Vector3.one, false);
        for (int i = 8; i < 90; i += 16) MakeLight(root, river[i] + Vector3.up * 3f, new Color(1f, 0.4f, 0.08f), 220000f, 44f);

        // crater smoke column + eruption
        var smoke = SmokeColumn("CraterSmoke", root, crater + Vector3.up * 4f, Mtl("FxSmoke"), 46f, 14f, 14f, 22f);
        smoke.Play();
        var fire = Fire("CraterFire", root, crater + Vector3.up * 3f, Mtl("FxFire"), 30f, 14f, 3.4f, 5f);
        var fountain = Fountain("CraterFountain", root, crater + Vector3.up * 2f, Mtl("FxAdd"), 140f, 9f);
        var em = fountain.emission; em.rateOverTime = 260f;
        var bigSmoke = SmokeColumn("CraterEruptSmoke", root, crater + Vector3.up * 5f, Mtl("FxSmoke"), 62f, 30f, 28f, 20f);
        var eruptGo = new GameObject("CraterEruption");
        eruptGo.transform.SetParent(root, false);
        eruptGo.transform.position = crater;
        var er = eruptGo.AddComponent<Eruption>();
        var ball = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Prefabs+Colors/TargetBall.prefab");
        var so = new SerializedObject(er);
        so.FindProperty("fountain").objectReferenceValue = fountain;
        so.FindProperty("smoke").objectReferenceValue = bigSmoke;
        so.FindProperty("burstMesh").objectReferenceValue = ball.GetComponentInChildren<MeshFilter>().sharedMesh;
        so.FindProperty("burstMaterial").objectReferenceValue = ball.GetComponentInChildren<MeshRenderer>().sharedMaterial;
        so.FindProperty("firstDelay").floatValue = 12f;
        so.FindProperty("idleTime").vector2Value = new Vector2(14f, 22f);
        so.FindProperty("warnTime").floatValue = 3f;
        so.FindProperty("holdTime").floatValue = 5.5f;
        so.FindProperty("effectRange").floatValue = 420f;
        so.ApplyModifiedProperties();
    }

    // ---------------------------------------------------------------- platform
    static void BuildPlatform(Transform root, Func<string, Material> Mtl)
    {
        var plat = new GameObject("PlatformRoot").transform; plat.SetParent(root, false);
        Prim("PlatformStep", PrimitiveType.Cylinder, plat, new Vector3(0f, 0.12f, 0f), new Vector3(26.4f, 0.14f, 26.4f), Mtl("Obsidian"));
        Prim("PlatformEdge", PrimitiveType.Cylinder, plat, new Vector3(0f, 0.2f, 0f), new Vector3(24.4f, 0.08f, 24.4f), Mtl("LavaGlow"), false);
        Prim("Platform", PrimitiveType.Cylinder, plat, new Vector3(0f, 0.24f, 0f), new Vector3(23.6f, 0.08f, 23.6f), Mtl("PlatformStone"));

        // rune ring (flat disc, planar UV)
        var disc = new Mesh { name = "RuneDisc" };
        // a round fan (a square would poke out past the round platform); the texture's r = 1 sits at the rim
        const int discSeg = 96; const float discR = 11.4f;
        var v = new List<Vector3> { Vector3.zero };
        var duv = new List<Vector2> { new Vector2(0.5f, 0.5f) };
        for (int i = 0; i <= discSeg; i++)
        {
            float a = i / (float)discSeg * Mathf.PI * 2f, dx = Mathf.Cos(a) * discR, dz = Mathf.Sin(a) * discR;
            v.Add(new Vector3(dx, 0f, dz)); duv.Add(new Vector2(0.5f + dx / (2f * discR), 0.5f + dz / (2f * discR)));
        }
        disc.SetVertices(v); disc.SetUVs(0, duv);
        var dt = new List<int>();
        for (int i = 0; i < discSeg; i++) AddTri(dt, v, 0, i + 1, i + 2, Vector3.up);
        disc.SetTriangles(dt, 0); disc.RecalculateNormals(); disc.RecalculateBounds();
        var runes = Inst("Runes", Save(disc), Mtl("PlatformRing"), plat, new Vector3(0f, 0.335f, 0f), Quaternion.identity, Vector3.one, false);
        var spin = runes.AddComponent<Spin>();
        var ss = new SerializedObject(spin); ss.FindProperty("degreesPerSecond").vector3Value = new Vector3(0f, 2.5f, 0f); ss.ApplyModifiedProperties();
        Prim("PlatformCore", PrimitiveType.Cylinder, plat, new Vector3(0f, 0.32f, 0f), new Vector3(3.2f, 0.06f, 3.2f), Mtl("Obsidian"));

        MakeLight(root, new Vector3(0f, 1.4f, 0f), new Color(1f, 0.55f, 0.25f), 9000f, 14f, "PlatformLight");

        // braziers around the platform
        for (int i = 0; i < 8; i++)
        {
            float a = i * 45f * Mathf.Deg2Rad;
            Vector3 p = new Vector3(Mathf.Cos(a) * 12.9f, 0f, Mathf.Sin(a) * 12.9f);
            var b = new GameObject("Brazier").transform; b.SetParent(root, false); b.position = p;
            Prim("Pillar", PrimitiveType.Cylinder, b, p + new Vector3(0f, 0.7f, 0f), new Vector3(0.9f, 0.7f, 0.9f), Mtl("Obsidian"));
            Prim("Bowl", PrimitiveType.Sphere, b, p + new Vector3(0f, 1.5f, 0f), new Vector3(1.5f, 0.7f, 1.5f), Mtl("Obsidian"));
            Prim("Coals", PrimitiveType.Sphere, b, p + new Vector3(0f, 1.62f, 0f), new Vector3(1.15f, 0.34f, 1.15f), Mtl("LavaHot"), false);
            Fire("Flame", b, p + new Vector3(0f, 1.8f, 0f), Mtl("FxFire"), 1.5f, 22f, 1.1f, 2.4f);
            var l = MakeLight(b, p + new Vector3(0f, 2.4f, 0f), new Color(1f, 0.5f, 0.15f), 26000f, 20f);
            var tf = l.gameObject.AddComponent<TorchFlicker>();
            var so = new SerializedObject(tf); so.FindProperty("torchLight").objectReferenceValue = l; so.FindProperty("speed").floatValue = 6f; so.ApplyModifiedProperties();
        }
    }

    // ---------------------------------------------------------------- track (path under the balls) + gate + maw
    static void BuildTrack(Transform root, Func<string, Material> Mtl)
    {
        var go = new GameObject("Path_0");
        go.transform.SetParent(root, false);
        var container = go.AddComponent<SplineContainer>();
        while (container.Splines.Count > 0) container.RemoveSplineAt(0);
        var spline = new Spline();
        const int knots = 360;
        for (int i = 0; i <= knots; i++)
        {
            Vector2 p = PathXZ(i / (float)knots);
            spline.Add(new BezierKnot((float3)new Vector3(p.x, BallY, p.y)), TangentMode.AutoSmooth);
        }
        spline.Closed = false;
        container.AddSpline(spline);

        var tm = go.AddComponent<TargetManagement>();
        var so = new SerializedObject(tm);
        so.FindProperty("splineContainer").objectReferenceValue = container;
        so.FindProperty("targetBallPrefab").objectReferenceValue = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Prefabs+Colors/TargetBall.prefab");
        so.FindProperty("initialBallCount").intValue = 0;
        so.FindProperty("totalBallCount").intValue = 0;
        so.FindProperty("gapCloseSpeed").floatValue = 11f;
        so.FindProperty("spawnGrow").floatValue = 2.2f;
        so.ApplyModifiedProperties();

        var line = new List<Vector3>();
        for (int i = 0; i <= 700; i++) { Vector2 p = PathXZ(i / 700f); line.Add(new Vector3(p.x, 0.1f, p.y)); }
        Inst("TrackCrust", RibbonMesh("TrackCrust", OffsetLine(line, 0f, -0.05f), 6.6f, 0.2f), Mtl("Crust"), go.transform, Vector3.zero, Quaternion.identity, Vector3.one, false);
        Inst("Track", RibbonMesh("Track", line, 3.4f, 0.3f), Mtl("Track"), go.transform, Vector3.zero, Quaternion.identity, Vector3.one, false);
        foreach (float side in new[] { -1.85f, 1.85f })
            Inst("TrackEdge", RibbonMesh("TrackEdge" + side, OffsetLine(line, side, 0.03f), 0.5f, 0.14f), Mtl("Lava"), go.transform, Vector3.zero, Quaternion.identity, Vector3.one, false).AddComponent<RiverFlow>();

        // warm lights along the track
        for (int i = 14; i < 700; i += 36) MakeLight(go.transform, line[i] + Vector3.up * 2.6f, new Color(1f, 0.43f, 0.1f), 52000f, 24f);

        // ---- the gate (start): a lava ring between two obsidian pylons, in a pool of lava
        Vector2 g0 = PathXZ(0f), g1 = PathXZ(0.004f);
        Vector3 start = new Vector3(g0.x, 0f, g0.y);
        Vector3 fwd = new Vector3(g1.x - g0.x, 0f, g1.y - g0.y).normalized;
        Quaternion face = Quaternion.LookRotation(fwd);
        var gateRoot = new GameObject("Gate").transform; gateRoot.SetParent(go.transform, false);
        gateRoot.SetPositionAndRotation(start, face);
        var torus = Torus("GateRing", 3.7f, 0.42f, 40, 14);
        var ring = Inst("Ring", torus, Mtl("LavaHot"), gateRoot, start + Vector3.up * 3.7f, face, Vector3.one, false);
        var spin = ring.AddComponent<Spin>();
        var ss = new SerializedObject(spin); ss.FindProperty("degreesPerSecond").vector3Value = new Vector3(0f, 0f, 14f); ss.ApplyModifiedProperties();
        for (int s = -1; s <= 1; s += 2)
        {
            Vector3 p = start + face * new Vector3(5.3f * s, 0f, 0f);
            Prim("Pylon", PrimitiveType.Cube, gateRoot, p + Vector3.up * 3.2f, new Vector3(1.6f, 6.4f, 1.6f), Mtl("Obsidian")).transform.rotation = face;
            Prim("PylonGlow", PrimitiveType.Cube, gateRoot, p + Vector3.up * 5.6f, new Vector3(1.75f, 0.35f, 1.75f), Mtl("LavaHot"), false).transform.rotation = face;
            Fire("PylonFlame", gateRoot, p + Vector3.up * 6.6f, Mtl("FxFire"), 2.2f, 24f, 1.3f, 3f);
        }
        Prim("BirthPool", PrimitiveType.Cylinder, gateRoot, start + Vector3.up * 0.16f, new Vector3(8.5f, 0.04f, 8.5f), Mtl("LavaHot"), false);
        MakeLight(gateRoot, start + Vector3.up * 3.4f, new Color(1f, 0.45f, 0.1f), 420000f, 46f, "GateLight");
        Fire("GateFire", gateRoot, start + Vector3.up * 0.8f, Mtl("FxFire"), 4.2f, 18f, 1.8f, 2.2f);

        // ---- the maw (end): lava pit ringed with obsidian teeth, balls that get here cost a heart
        Vector2 e = PathXZ(1f);
        Vector3 end = new Vector3(e.x, 0f, e.y);
        var maw = new GameObject("Maw").transform; maw.SetParent(go.transform, false); maw.position = end;
        Prim("Pit", PrimitiveType.Cylinder, maw, end + Vector3.up * 0.14f, new Vector3(5.6f, 0.05f, 5.6f), Mtl("LavaHot"), false);
        Prim("PitRim", PrimitiveType.Cylinder, maw, end + Vector3.up * 0.1f, new Vector3(7.4f, 0.04f, 7.4f), Mtl("Crust"));
        var mb = new MB(1);
        for (int i = 0; i < 11; i++)
        {
            float a = i * Mathf.PI * 2f / 11f;
            Vector3 c = new Vector3(Mathf.Cos(a) * 3.1f, 0f, Mathf.Sin(a) * 3.1f);
            Vector3 lean = new Vector3(-Mathf.Cos(a), 0f, -Mathf.Sin(a)) * 0.7f;
            float h = 1.7f + (i % 3) * 0.7f;
            Vector3 inside = c + Vector3.up * 0.5f;
            Vector3 t = Vector3.Cross(Vector3.up, c.normalized) * 0.5f;
            mb.Tri(c - t, c + t, c + lean + Vector3.up * h, inside);
            mb.Tri(c - t, c + lean + Vector3.up * h, c + new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * 0.4f, inside);
            mb.Tri(c + t, c + new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * 0.4f, c + lean + Vector3.up * h, inside);
        }
        Inst("Teeth", mb.ToMesh("MawTeeth"), Mtl("Obsidian"), maw, end, Quaternion.identity, Vector3.one);
        Fire("MawFire", maw, end + Vector3.up * 0.5f, Mtl("FxFire"), 3.2f, 22f, 1.5f, 3f);
        MakeLight(maw, end + Vector3.up * 2.2f, new Color(1f, 0.25f, 0.06f), 170000f, 24f, "MawLight");
    }

    static Mesh Torus(string name, float R, float r, int seg, int tube)
    {
        var v = new List<Vector3>(); var t = new List<int>();
        for (int i = 0; i <= seg; i++)
            for (int j = 0; j <= tube; j++)
            {
                float a = i * Mathf.PI * 2f / seg, b = j * Mathf.PI * 2f / tube;
                Vector3 c = new Vector3(Mathf.Cos(a) * R, Mathf.Sin(a) * R, 0f);
                Vector3 n = new Vector3(Mathf.Cos(a) * Mathf.Cos(b), Mathf.Sin(a) * Mathf.Cos(b), Mathf.Sin(b));
                v.Add(c + n * r);
            }
        for (int i = 0; i < seg; i++)
            for (int j = 0; j < tube; j++)
            {
                int a = i * (tube + 1) + j, b = a + tube + 1;
                Vector3 outward = (v[a] - new Vector3(v[a].x, v[a].y, 0f).normalized * R);
                AddTri(t, v, a, b, a + 1, outward); AddTri(t, v, a + 1, b, b + 1, outward);
            }
        var m = new Mesh { name = name, indexFormat = IndexFormat.UInt32 };
        m.SetVertices(v); m.SetTriangles(t, 0); m.RecalculateNormals(); m.RecalculateBounds();
        return Save(m);
    }

    // ---------------------------------------------------------------- rocks, crystals, vents, pools
    static void BuildScenery(Transform root, Func<string, Material> Mtl, List<Vector2> avoid)
    {
        var rocks = new Mesh[7];
        for (int i = 0; i < rocks.Length; i++) rocks[i] = RockMesh(30 + i, i % 3 == 0 ? 0.6f : 0.2f);
        var crystals = new Mesh[4];
        for (int i = 0; i < crystals.Length; i++) crystals[i] = CrystalMesh(60 + i);

        var rocksRoot = new GameObject("Rocks").transform; rocksRoot.SetParent(root, false);
        var rng = new System.Random(8);
        Vector2 vol = new Vector2(VolcanoPos.x, VolcanoPos.z);
        int placed = 0, tries = 0;
        while (placed < 260 && tries++ < 12000)
        {
            int tier = placed < 90 ? 0 : placed < 180 ? 1 : 2;          // small near, medium, large far
            float a = (float)rng.NextDouble() * 6.283f;
            float r = tier == 0 ? 17f + (float)rng.NextDouble() * 85f : tier == 1 ? 60f + (float)rng.NextDouble() * 170f : 150f + (float)rng.NextDouble() * 330f;
            Vector2 p = new Vector2(Mathf.Cos(a) * r, Mathf.Sin(a) * r);
            if ((p - vol).magnitude < ConeR + 8f) continue;
            float s = tier == 0 ? 0.7f + (float)rng.NextDouble() * 1.5f : tier == 1 ? 2.5f + (float)rng.NextDouble() * 5f : 9f + (float)Math.Pow(rng.NextDouble(), 2) * 26f;
            if (DistToList(p, avoid) < (tier == 0 ? 7f : 10f + s * 0.5f)) continue;
            float y = GroundY(p.x, p.y) - s * 0.2f;
            var g = Inst("Rock", rocks[rng.Next(rocks.Length)], Mtl("Rock"), rocksRoot, new Vector3(p.x, y, p.y),
                         Quaternion.Euler((float)rng.NextDouble() * 12f, (float)rng.NextDouble() * 360f, (float)rng.NextDouble() * 12f),
                         new Vector3(s, s * (0.7f + (float)rng.NextDouble() * 0.7f), s), tier != 2);
            placed++;
        }

        // obsidian crystal clusters
        var cr = new GameObject("Crystals").transform; cr.SetParent(root, false);
        int clusters = 0; tries = 0;
        while (clusters < 26 && tries++ < 4000)
        {
            float a = (float)rng.NextDouble() * 6.283f, r = 32f + (float)rng.NextDouble() * 190f;
            Vector2 p = new Vector2(Mathf.Cos(a) * r, Mathf.Sin(a) * r);
            if ((p - vol).magnitude < ConeR + 8f || DistToList(p, avoid) < 14f) continue;
            int n = 3 + rng.Next(5);
            for (int i = 0; i < n; i++)
            {
                Vector2 q = p + new Vector2((float)(rng.NextDouble() - 0.5) * 7f, (float)(rng.NextDouble() - 0.5) * 7f);
                float h = (r > 90f ? 4f : 2.2f) + (float)rng.NextDouble() * (r > 90f ? 9f : 4f), w = h * (0.28f + (float)rng.NextDouble() * 0.2f);
                Inst("Crystal", crystals[rng.Next(crystals.Length)], Mtl("Crystal"), cr, new Vector3(q.x, GroundY(q.x, q.y) - 0.2f, q.y),
                     Quaternion.Euler((float)(rng.NextDouble() - 0.5) * 24f, (float)rng.NextDouble() * 360f, (float)(rng.NextDouble() - 0.5) * 24f), new Vector3(w, h, w));
            }
            if (clusters % 3 == 0) MakeLight(cr, new Vector3(p.x, 2.6f, p.y), new Color(1f, 0.38f, 0.1f), 40000f, 22f);
            clusters++;
        }

        // lava pools
        var pools = new GameObject("Pools").transform; pools.SetParent(root, false);
        int poolCount = 0; tries = 0;
        while (poolCount < 7 && tries++ < 3000)
        {
            float a = (float)rng.NextDouble() * 6.283f, r = 40f + (float)rng.NextDouble() * 200f;
            Vector2 p = new Vector2(Mathf.Cos(a) * r, Mathf.Sin(a) * r);
            if ((p - vol).magnitude < ConeR + 20f || DistToList(p, avoid) < 22f) continue;
            float rad = 7f + (float)rng.NextDouble() * 10f;
            var pts = new List<Vector3>();
            for (int i = 0; i <= 28; i++)
            {
                float t = i / 28f * Mathf.PI * 2f;
                float rr = rad * (0.78f + 0.3f * Mathf.PerlinNoise(Mathf.Cos(t) * 1.5f + poolCount * 9f, Mathf.Sin(t) * 1.5f));
                pts.Add(new Vector3(p.x + Mathf.Cos(t) * rr, GroundY(p.x, p.y) + 0.12f, p.y + Mathf.Sin(t) * rr));
            }
            var mb = new MB(1);
            Vector3 c = new Vector3(p.x, GroundY(p.x, p.y) + 0.12f, p.y);
            for (int i = 0; i < 28; i++) mb.Tri(c, pts[i + 1], pts[i], c - Vector3.up);
            Inst("Pool", mb.ToMesh("Pool_" + poolCount), Mtl("Lava"), pools, Vector3.zero, Quaternion.identity, Vector3.one, false).AddComponent<RiverFlow>();
            var rimMb = new MB(1);
            Inst("PoolRim", RibbonMesh("PoolRim_" + poolCount, pts, 2.6f, 0.2f), Mtl("Crust"), pools, Vector3.up * -0.02f, Quaternion.identity, Vector3.one, false);
            MakeLight(pools, c + Vector3.up * 3f, new Color(1f, 0.4f, 0.08f), 260000f, 50f);
            Fire("PoolFire", pools, c + Vector3.up * 0.4f, Mtl("FxFire"), 2.6f, 8f, 1.6f, 2.5f);
            poolCount++;
        }

        // vents with erupting lava fountains (away from the ball path)
        var vents = new GameObject("Vents").transform; vents.SetParent(root, false);
        var ball = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Prefabs+Colors/TargetBall.prefab");
        int ventCount = 0; tries = 0;
        while (ventCount < 7 && tries++ < 3000)
        {
            float a = (float)rng.NextDouble() * 6.283f, r = 34f + (float)rng.NextDouble() * 95f;
            Vector2 p = new Vector2(Mathf.Cos(a) * r, Mathf.Sin(a) * r);
            if ((p - vol).magnitude < ConeR + 20f || DistToList(p, avoid) < 16f) continue;
            Vector3 pos = new Vector3(p.x, GroundY(p.x, p.y), p.y);
            var vent = new GameObject("Vent_" + ventCount).transform; vent.SetParent(vents, false); vent.position = pos;
            Prim("Rim", PrimitiveType.Cylinder, vent, pos + Vector3.up * 0.12f, new Vector3(5.2f, 0.16f, 5.2f), Mtl("Crust"));
            Prim("Magma", PrimitiveType.Cylinder, vent, pos + Vector3.up * 0.26f, new Vector3(3.6f, 0.08f, 3.6f), Mtl("LavaHot"), false);
            var l = MakeLight(vent, pos + Vector3.up * 2.4f, new Color(1f, 0.42f, 0.1f), 60000f, 26f);
            var fountain = Fountain("Fountain", vent, pos + Vector3.up * 0.4f, Mtl("FxAdd"), 30f + (ventCount % 3) * 9f, 1.5f);
            var smoke = SmokeColumn("Smoke", vent, pos + Vector3.up * 1f, Mtl("FxSmoke"), 9f, 7f, 7f, 9f);
            var er = vent.gameObject.AddComponent<Eruption>();
            var so = new SerializedObject(er);
            so.FindProperty("fountain").objectReferenceValue = fountain;
            so.FindProperty("smoke").objectReferenceValue = smoke;
            so.FindProperty("glow").objectReferenceValue = l;
            so.FindProperty("glowIdle").floatValue = 30000f;
            so.FindProperty("glowWarn").floatValue = 520000f;
            so.FindProperty("burstMesh").objectReferenceValue = ball.GetComponentInChildren<MeshFilter>().sharedMesh;
            so.FindProperty("burstMaterial").objectReferenceValue = ball.GetComponentInChildren<MeshRenderer>().sharedMaterial;
            so.FindProperty("firstDelay").floatValue = 4f + ventCount * 2.8f;
            so.FindProperty("idleTime").vector2Value = new Vector2(9f, 15f);
            so.FindProperty("holdTime").floatValue = 3.2f;
            so.ApplyModifiedProperties();
            Fire("Ambient", vent, pos + Vector3.up * 0.5f, Mtl("FxFire"), 1.8f, 6f, 1.4f, 2f);
            ventCount++;
        }
    }

    // ---------------------------------------------------------------- lights, sky volume, embers, ash
    static void BuildAtmosphere(Transform root, Func<string, Material> Mtl)
    {
        // key light: the glow of the volcano, low and orange
        Light key = null;
        foreach (var l in Object.FindObjectsByType<Light>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            if (l.type == LightType.Directional && l.name == "Directional Light") key = l;
        if (key != null)
        {
            key.gameObject.SetActive(true);
            key.transform.rotation = Quaternion.LookRotation(new Vector3(-0.15f, -0.38f, -1f));
            key.useColorTemperature = false; key.color = new Color(1f, 0.5f, 0.24f);
            key.shadows = LightShadows.Soft;
            var hd = key.GetComponent<HDAdditionalLightData>();
            hd.SetIntensity(17000f, LightUnit.Lux);
            hd.angularDiameter = 14f;
            hd.useContactShadow.@override = true; hd.useContactShadow.useOverride = true;
        }
        // cold fill from behind the player so the dragon and the balls keep readable faces
        var fillGo = new GameObject("Sky Fill"); fillGo.transform.SetParent(root, false);
        fillGo.transform.rotation = Quaternion.LookRotation(new Vector3(0.2f, -0.45f, 1f));
        var fhd = fillGo.AddComponent<HDAdditionalLightData>();
        var fill = fillGo.GetComponent<Light>(); fill.type = LightType.Directional; fill.color = new Color(0.6f, 0.5f, 0.95f); fill.shadows = LightShadows.None;
        fhd.SetIntensity(4200f, LightUnit.Lux);
        fhd.angularDiameter = 40f;

        var volGo = new GameObject("Volcano Volume"); volGo.transform.SetParent(root, false);
        var vol = volGo.AddComponent<Volume>();
        vol.isGlobal = true; vol.priority = 10f;
        vol.sharedProfile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(Dir + "/VolcanoVolume.asset");

        var cam = Object.FindAnyObjectByType<Camera>();
        if (cam != null)
        {
            cam.farClipPlane = 6000f;
            var hdc = cam.GetComponent<HDAdditionalCameraData>();
            if (hdc != null) { hdc.clearColorMode = HDAdditionalCameraData.ClearColorMode.Sky; hdc.antialiasing = HDAdditionalCameraData.AntialiasingMode.SubpixelMorphologicalAntiAliasing; }
        }

        // embers drifting up everywhere, ash falling slowly
        var fx = new GameObject("Atmosphere").transform; fx.SetParent(root, false);
        var emb = NewPS("Embers", fx, new Vector3(0f, 0f, 60f), Mtl("FxEmber"));
        var m = emb.main; m.loop = true; m.playOnAwake = true; m.simulationSpace = ParticleSystemSimulationSpace.World;
        m.startLifetime = new ParticleSystem.MinMaxCurve(8f, 16f); m.startSpeed = new ParticleSystem.MinMaxCurve(0.5f, 2.5f);
        m.startSize = new ParticleSystem.MinMaxCurve(0.1f, 0.34f); m.gravityModifier = -0.12f; m.maxParticles = 3500;
        m.startColor = new ParticleSystem.MinMaxGradient(new Color(1f, 0.55f, 0.15f), new Color(1f, 0.85f, 0.4f));
        var e = emb.emission; e.rateOverTime = 220f;
        var sh = emb.shape; sh.shapeType = ParticleSystemShapeType.Box; sh.scale = new Vector3(300f, 4f, 300f);
        var col = emb.colorOverLifetime; col.enabled = true; col.color = Grad(Color.white, Color.white, new Color(1f, 0.4f, 0.15f), 1f, 0.08f, 1f);
        var noise = emb.noise; noise.enabled = true; noise.strength = 1.6f; noise.frequency = 0.25f; noise.scrollSpeed = 0.5f;
        var sol = emb.sizeOverLifetime; sol.enabled = true; sol.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 0.3f), new Keyframe(0.2f, 1f), new Keyframe(1f, 0.1f)));
        emb.Play();

        var ash = NewPS("AshFall", fx, new Vector3(0f, 38f, 60f), Mtl("FxAsh"));
        var am = ash.main; am.loop = true; am.playOnAwake = true; am.simulationSpace = ParticleSystemSimulationSpace.World;
        am.startLifetime = new ParticleSystem.MinMaxCurve(10f, 18f); am.startSpeed = 0f; am.startSize = new ParticleSystem.MinMaxCurve(0.1f, 0.3f);
        am.gravityModifier = 0.025f; am.maxParticles = 2400; am.startRotation = new ParticleSystem.MinMaxCurve(0f, 6.28f);
        am.startColor = new ParticleSystem.MinMaxGradient(new Color(0.55f, 0.3f, 0.2f, 0.85f), new Color(0.25f, 0.18f, 0.17f, 0.85f));
        var ae = ash.emission; ae.rateOverTime = 120f;
        var ash2 = ash.shape; ash2.shapeType = ParticleSystemShapeType.Box; ash2.scale = new Vector3(240f, 3f, 240f);
        var an = ash.noise; an.enabled = true; an.strength = 1.1f; an.frequency = 0.2f; an.scrollSpeed = 0.3f;
        ash.Play();
    }

    // ====================================================================== wiring
    public static string Wire()
    {
        EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
        var root = GameObject.Find("Level2").transform;
        var path = GameObject.Find("Path_0").GetComponent<TargetManagement>();
        Material Mtl(string n) => AssetDatabase.LoadAssetAtPath<Material>(Dir + "/Materials/" + n + ".mat");

        var dirGo = GameObject.Find("GameDirector");
        var gd = dirGo.GetComponent<GameDirector>();
        var so = new SerializedObject(gd);
        var paths = so.FindProperty("paths"); paths.arraySize = 1; paths.GetArrayElementAtIndex(0).objectReferenceValue = path;
        int[] balls = { 48, 74, 99999 }; float[] speed = { 2.2f, 2.6f, 2.1f }; int[] colors = { 4, 5, 4 };
        var waves = so.FindProperty("waves"); waves.arraySize = 3;
        for (int w = 0; w < 3; w++)
        {
            var el = waves.GetArrayElementAtIndex(w);
            var arr = el.FindPropertyRelative("ballsPerPath"); arr.arraySize = 1; arr.GetArrayElementAtIndex(0).intValue = balls[w];
            el.FindPropertyRelative("chainSpeed").floatValue = speed[w];
            el.FindPropertyRelative("colors").intValue = colors[w];
        }

        // the dragon
        var old = GameObject.Find("DragonBoss"); if (old != null) Object.DestroyImmediate(old);
        var dg = new GameObject("DragonBoss"); dg.transform.SetParent(root, false);
        var boss = dg.AddComponent<DragonBoss>();
        var crater = new GameObject("DragonEntrance").transform; crater.SetParent(root, false);
        float lakeY = ConeY(VolcanoPos.x + 1f, VolcanoPos.z) + 0.6f;
        crater.position = new Vector3(VolcanoPos.x, lakeY + 8f, VolcanoPos.z);
        var ball = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Prefabs+Colors/TargetBall.prefab");
        var bo = new SerializedObject(boss);
        void F(string n, float v) => bo.FindProperty(n).floatValue = v;
        void I(string n, int v) => bo.FindProperty(n).intValue = v;
        void B(string n, bool v) => bo.FindProperty(n).boolValue = v;
        I("activeWave", 3); F("appearDelay", 1.5f); B("endlessChain", true);
        F("maxHealth", 26f); F("damagePerCancelledBall", 1f);
        bo.FindProperty("healthBarName").stringValue = "LAVA DRAGON";
        bo.FindProperty("healthBarColor").colorValue = new Color(1f, 0.45f, 0.1f);
        F("shotInterval", 2.5f); F("shotIntervalRandom", 0.5f); I("ballsPerVolley", 1); B("escalate", true);
        F("volleyGap", 0.5f); F("chargeTime", 0.85f); F("ballSpeed", 9f); F("ballSize", 1.6f); F("ballWeave", 0f); F("enrage", 0.55f);
        I("heartsLostPerHit", 1); B("bombsDestroyBalls", true); I("healEvery", 6);
        I("scorePerBall", 100); I("defeatBonus", 2000);
        bo.FindProperty("ballMaterial").objectReferenceValue = ball.GetComponentInChildren<MeshRenderer>().sharedMaterial;
        F("orbitDistance", 46f); F("orbitHeight", 19f); F("orbitArc", 50f); F("orbitSpeed", 0.9f); F("bobAmount", 2.2f);
        F("modelScale", 2.8f); F("hitRadius", 6.5f);
        // lava dragon palette: lighter scales + strong glow so it reads against the burning sky
        bo.FindProperty("bodyColor").colorValue = new Color(0.075f, 0.045f, 0.04f);
        bo.FindProperty("scalesColor").colorValue = new Color(0.3f, 0.1f, 0.07f);
        bo.FindProperty("hornColor").colorValue = new Color(0.4f, 0.33f, 0.27f);
        F("glow", 4200f); F("bellyGlow", 1500f); F("eyeGlow", 12000f);
        B("fixedCenter", true); F("centerYaw", 0f);
        bo.FindProperty("entranceFrom").objectReferenceValue = crater;
        F("entranceTime", 3.6f);
        bo.FindProperty("fireMaterial").objectReferenceValue = Mtl("FxFire");
        F("lightLumen", 260000f);
        bo.ApplyModifiedProperties();
        so.FindProperty("boss").objectReferenceValue = boss;
        so.ApplyModifiedProperties();

        if (dirGo.GetComponent<ThreatIndicator>() == null) dirGo.AddComponent<ThreatIndicator>();
        var player = Object.FindAnyObjectByType<PlayerScript>();
        if (player != null)
        {
            var pso = new SerializedObject(player);
            pso.FindProperty("targetManagement").objectReferenceValue = path;
            // the chain is 15-76 m away: 20 m/s (default) took 3 s to arrive and needed huge leads
            pso.FindProperty("projectileSpeed").floatValue = 42f;
            pso.ApplyModifiedProperties();
        }

        EditorSceneManager.MarkSceneDirty(root.gameObject.scene);
        EditorSceneManager.SaveScene(root.gameObject.scene);
        AssetDatabase.SaveAssets();
        return "wired";
    }
}
