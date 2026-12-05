using System;
using System.Collections.Generic;
using Unity.Mathematics;
using UnityEditor;
using UnityEditor.Rendering.HighDefinition;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;
using UnityEngine.Splines;
using UnityEngine.UI;
using Object = UnityEngine.Object;

/// <summary>
/// Builds the whole look of Level 1 (terrain, temples, jungle, river, ball path, sky, fog, lighting, UI polish).
/// Re-runnable: it deletes and rebuilds its own objects every time.
/// </summary>
public static class BuildLevel1
{
    // ------------------------------------------------------------ layout
    const float LapRadius = 20.5f;
    const float EntryRadius = 23.5f;
    const float LapHeight = 4.5f;
    const float EndRadius = 3f;
    const float EndHeight = 1.1f;
    const float SpiralTurns = 2f;
    const float StartAngle = 90f;      // degrees, 90 = in front of the player (+Z)
    const float StepDegrees = 7.5f;
    const float TempleRadius = 27f;
    const int TempleCount = 6;
    const float RiverHalfWidth = 1.3f;
    const float RiverStartU = 1.12f;
    const string Dir = "Assets/Level1";

    // ============================================================ entry
    public static string Go()
    {
        EditorSceneManager.OpenScene("Assets/Scenes/GameScene1.unity", OpenSceneMode.Single);
        string r = All();
        EditorSceneManager.SaveScene(EditorSceneManager.GetActiveScene());
        return r;
    }

    public static string All()
    {
        EnsureFolder("Assets", "Level1");
        EnsureFolder(Dir, "Materials");
        EnsureFolder(Dir, "Meshes");
        EnsureFolder(Dir, "Textures");

        GameObject old = GameObject.Find("Level1");
        if (old != null) Object.DestroyImmediate(old);
        Transform root = new GameObject("Level1").transform;

        var tex = MakeTextures();
        var mats = MakeMaterials(tex);

        BuildGround(root, mats);
        BuildTemples(root, mats);
        BuildTowers(root, mats);
        BuildJungle(root, mats);
        List<Vector3> riverPoints = BuildRiver(root, mats);
        BuildRiverProps(root, mats, riverPoints);
        BuildPlayerPlatform(root, mats);
        BuildDistantScenery(root, mats);
        string pathInfo = BuildPath();
        BuildDirector();
        BuildAtmosphere(root);
        PolishBalls();
        PolishUI();

        EditorSceneManager.MarkSceneDirty(root.gameObject.scene);
        AssetDatabase.SaveAssets();
        return pathInfo;
    }

    // ============================================================ path
    // u = number of turns travelled along the path
    static float Smooth(float a, float b, float x) => Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(a, b, x));

    const float TowerRise = 7.6f;
    static readonly float[] TowerU = { 0.25f, 5f / 12f, 7f / 12f, 0.75f };

    static float TowerLift(float u)
    {
        float best = 0f;
        foreach (float t in TowerU)
            best = Mathf.Max(best, Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.1f, 0.028f, Mathf.Abs(u - t))));
        return best;
    }

    static Mesh MakeTower()
    {
        var mb = new MB(2); // 0 stone, 1 dark; local +Z = direction of the ball path
        float[] w = { 8.6f, 7.6f, 6.9f };
        float[] y0 = { 0f, 3f, 8f }, y1 = { 3f, 8f, 13.6f };
        for (int i = 0; i < 3; i++)
        {
            mb.Box(new Vector3(0f, (y0[i] + y1[i]) * 0.5f, 0f), Quaternion.identity, new Vector3(w[i], y1[i] - y0[i], w[i]), 0);
            mb.Box(new Vector3(0f, y1[i] - 0.12f, 0f), Quaternion.identity, new Vector3(w[i] + 0.55f, 0.24f, w[i] + 0.55f), 1);
            for (int side = 0; side < 4; side++)
            {
                Quaternion q = Quaternion.Euler(0f, side * 90f, 0f);
                foreach (float off in new[] { -w[i] * 0.3f, w[i] * 0.3f })
                    mb.Box(q * new Vector3(off, (y0[i] + y1[i]) * 0.5f, w[i] * 0.5f), q, new Vector3(0.55f, (y1[i] - y0[i]) * 0.55f, 0.16f), 1);
            }
        }
        // crown: crenellations + roof
        for (int i = 0; i < 8; i++)
        {
            float a = i * Mathf.PI * 2f / 8f;
            mb.Box(new Vector3(Mathf.Cos(a) * 3.2f, 14.2f, Mathf.Sin(a) * 3.2f), Quaternion.Euler(0f, -a * Mathf.Rad2Deg, 0f), new Vector3(1.1f, 1f, 1.1f), 0);
        }
        mb.Box(new Vector3(0f, 14.1f, 0f), Quaternion.identity, new Vector3(6.3f, 0.9f, 6.3f), 1);
        mb.Box(new Vector3(0f, 15.0f, 0f), Quaternion.identity, new Vector3(4.2f, 0.9f, 4.2f), 0);
        // dark doorways where the balls vanish into / appear from the top chamber
        foreach (float s in new[] { -1f, 1f })
        {
            float z = s * (w[2] * 0.5f + 0.02f);
            float h = LapHeight + TowerRise;
            mb.Box(new Vector3(0f, h, z), Quaternion.identity, new Vector3(2.3f, 2.6f, 0.06f), 1);
            mb.Box(new Vector3(-1.5f, h, z + s * 0.06f), Quaternion.identity, new Vector3(0.6f, 3f, 0.3f), 0);
            mb.Box(new Vector3(1.5f, h, z + s * 0.06f), Quaternion.identity, new Vector3(0.6f, 3f, 0.3f), 0);
            mb.Box(new Vector3(0f, h + 1.6f, z + s * 0.06f), Quaternion.identity, new Vector3(3.6f, 0.55f, 0.34f), 0);
        }
        return mb.ToMesh("Inca_Tower");
    }

    static void BuildTowers(Transform root, Mats M)
    {
        Transform parent = new GameObject("Towers").transform;
        parent.SetParent(root, false);
        Mesh mesh = MakeTower();
        foreach (float u in TowerU)
        {
            float a = (StartAngle + u * 360f) * Mathf.Deg2Rad;
            Vector3 pos = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * LapRadius;
            Vector3 tangent = new Vector3(-Mathf.Sin(a), 0f, Mathf.Cos(a));
            Inst("Tower", mesh, new[] { M.stone, M.darkStone }, parent, pos, Mathf.Atan2(tangent.x, tangent.z) * Mathf.Rad2Deg, Vector3.one);
        }
    }

    static void BuildDirector()
    {
        var old = GameObject.Find("GameDirector");
        if (old != null) Object.DestroyImmediate(old);
        var manager = Object.FindAnyObjectByType<TargetManagement>();
        var go = new GameObject("GameDirector");
        var so = new SerializedObject(go.AddComponent<GameDirector>());
        var paths = so.FindProperty("paths"); paths.arraySize = 1; paths.GetArrayElementAtIndex(0).objectReferenceValue = manager;
        int[] balls = { 60, 80, 100 }; float[] speed = { 2.2f, 2.6f, 3.0f }; int[] colors = { 4, 5, 5 };
        var waves = so.FindProperty("waves"); waves.arraySize = 3;
        for (int w = 0; w < 3; w++)
        {
            var el = waves.GetArrayElementAtIndex(w);
            var arr = el.FindPropertyRelative("ballsPerPath"); arr.arraySize = 1; arr.GetArrayElementAtIndex(0).intValue = balls[w];
            el.FindPropertyRelative("chainSpeed").floatValue = speed[w];
            el.FindPropertyRelative("colors").intValue = colors[w];
        }
        so.FindProperty("coinPrefab").objectReferenceValue = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Level3/Coin.prefab");
        so.ApplyModifiedProperties();

        var mso = new SerializedObject(manager);
        mso.FindProperty("totalBallCount").intValue = 0;
        mso.FindProperty("appendMissedProjectiles").boolValue = true;
        mso.FindProperty("gapCloseSpeed").floatValue = 11f;
        mso.ApplyModifiedProperties();
    }

    static Vector3 PathPoint(float u)
    {
        float angle = (StartAngle + u * 360f) * Mathf.Deg2Rad;
        float radius, height;

        if (u <= 1f)
        {
            // the lap swoops towards every temple (they sit at multiples of 1/6 turn) and bobs gently;
            // it climbs each Inca tower, disappears into its top chamber and comes out the other side
            float lift = TowerLift(u);
            float swoop = 1.2f * Mathf.Cos(2f * Mathf.PI * 6f * u) * (1f - Smooth(0.88f, 1f, u)) * (1f - lift);
            radius = Mathf.Lerp(EntryRadius, LapRadius + swoop, Smooth(0f, 0.1f, u));
            height = LapHeight + 0.7f * Mathf.Sin(2f * Mathf.PI * 3f * u) * (1f - lift) + TowerRise * lift;
        }
        else
        {
            float s = (u - 1f) / SpiralTurns;
            float wobble = 0.6f * Mathf.Sin(2f * Mathf.PI * 3.3f * u) * Smooth(0f, 0.12f, s) * (1f - Smooth(0.8f, 1f, s));
            radius = Mathf.Lerp(LapRadius, EndRadius, s) + wobble;
            float bob = 0.12f * Mathf.Sin(2f * Mathf.PI * 9f * u) * Smooth(0.3f, 0.5f, u - 1f);
            height = Mathf.Lerp(LapHeight, EndHeight, Smooth(0f, 0.4f, u - 1f)) + bob;
        }
        return new Vector3(Mathf.Cos(angle) * radius, height, Mathf.Sin(angle) * radius);
    }

    static string BuildPath()
    {
        var container = Object.FindAnyObjectByType<SplineContainer>();
        container.gameObject.name = "BallPath";
        container.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
        while (container.Splines.Count > 0) container.RemoveSplineAt(0);

        float totalTurns = 1f + SpiralTurns;
        int steps = Mathf.RoundToInt(totalTurns * 360f / StepDegrees);
        var spline = new Spline();
        for (int i = 0; i <= steps; i++)
            spline.Add(new BezierKnot((float3)PathPoint(i / (float)steps * totalTurns)), TangentMode.AutoSmooth);
        spline.Closed = false;
        container.AddSpline(spline);
        EditorUtility.SetDirty(container);

        var manager = Object.FindAnyObjectByType<TargetManagement>();
        var so = new SerializedObject(manager);
        so.FindProperty("splineContainer").objectReferenceValue = container;
        so.FindProperty("splineIndex").intValue = 0;
        so.FindProperty("initialBallCount").intValue = 0;
        so.FindProperty("totalBallCount").intValue = 70;
        so.FindProperty("chainSpeed").floatValue = 2f;
        so.ApplyModifiedProperties();

        return $"knots={steps + 1}, closed={container.Splines[0].Closed}, length={container.CalculateLength(0):F1}";
    }

    // ============================================================ textures
    struct Tex { public Texture2D grass, sand, stone, stoneN, waterColor, waterN, mud; }

    static float Hash(int x, int y, int seed)
    {
        unchecked
        {
            int h = x * 374761393 + y * 668265263 + seed * 1442695041;
            h = (h ^ (h >> 13)) * 1274126177;
            h ^= h >> 16;
            return (h & 0x7fffffff) / (float)0x7fffffff;
        }
    }

    // periodic value noise: x,y in [0,1), lattice px*py
    static float VN(float x, float y, int px, int py, int seed)
    {
        float fx = x * px, fy = y * py;
        int ix = Mathf.FloorToInt(fx), iy = Mathf.FloorToInt(fy);
        float tx = fx - ix, ty = fy - iy;
        tx = tx * tx * (3f - 2f * tx);
        ty = ty * ty * (3f - 2f * ty);
        float a = Hash(ix % px, iy % py, seed), b = Hash((ix + 1) % px, iy % py, seed);
        float c = Hash(ix % px, (iy + 1) % py, seed), d = Hash((ix + 1) % px, (iy + 1) % py, seed);
        return Mathf.Lerp(Mathf.Lerp(a, b, tx), Mathf.Lerp(c, d, tx), ty);
    }

    static float FBM(float x, float y, int px, int py, int oct, int seed)
    {
        float sum = 0f, amp = 0.5f, tot = 0f;
        for (int o = 0; o < oct; o++)
        {
            sum += amp * VN(x, y, px << o, py << o, seed + o * 31);
            tot += amp;
            amp *= 0.5f;
        }
        return sum / tot;
    }

    static float[,] HeightMap(int w, int h, Func<float, float, float> f)
    {
        var map = new float[w, h];
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
                map[x, y] = f(x / (float)w, y / (float)h);
        return map;
    }

    static Texture2D SaveColor(string name, int w, int h, Func<int, int, Color> f, bool srgb = true)
    {
        var t = new Texture2D(w, h, TextureFormat.RGBA32, false);
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
                t.SetPixel(x, y, f(x, y));
        t.Apply();
        return Import(name, t, false, srgb);
    }

    static Texture2D SaveNormal(string name, float[,] height, float strength)
    {
        int w = height.GetLength(0), h = height.GetLength(1);
        var t = new Texture2D(w, h, TextureFormat.RGBA32, false);
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                float dx = height[(x + 1) % w, y] - height[(x - 1 + w) % w, y];
                float dy = height[x, (y + 1) % h] - height[x, (y - 1 + h) % h];
                var n = new Vector3(-dx * strength, -dy * strength, 1f).normalized;
                t.SetPixel(x, y, new Color(n.x * 0.5f + 0.5f, n.y * 0.5f + 0.5f, n.z * 0.5f + 0.5f, 1f));
            }
        t.Apply();
        return Import(name, t, true, false);
    }

    static Texture2D Import(string name, Texture2D t, bool normal, bool srgb)
    {
        string path = Dir + "/Textures/" + name + ".png";
        System.IO.File.WriteAllBytes(path, t.EncodeToPNG());
        Object.DestroyImmediate(t);
        AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
        var imp = (TextureImporter)AssetImporter.GetAtPath(path);
        imp.textureType = normal ? TextureImporterType.NormalMap : TextureImporterType.Default;
        imp.sRGBTexture = srgb && !normal;
        imp.wrapMode = TextureWrapMode.Repeat;
        imp.anisoLevel = 8;
        imp.mipmapEnabled = true;
        imp.SaveAndReimport();
        return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
    }

    static Tex MakeTextures()
    {
        var T = new Tex();
        const int S = 256;

        // grass: two greens + fine speckle
        T.grass = SaveColor("Grass", S, S, (x, y) =>
        {
            float u = x / (float)S, v = y / (float)S;
            float n = FBM(u, v, 4, 4, 5, 3);
            float speck = VN(u, v, 64, 64, 9);
            Color c = Color.Lerp(new Color(0.16f, 0.32f, 0.12f), new Color(0.30f, 0.46f, 0.18f), n);
            return c * (0.88f + 0.24f * speck);
        });

        // sand / packed earth
        T.sand = SaveColor("Sand", S, S, (x, y) =>
        {
            float u = x / (float)S, v = y / (float)S;
            float n = FBM(u, v, 5, 5, 5, 11);
            float speck = VN(u, v, 96, 96, 4);
            Color c = Color.Lerp(new Color(0.62f, 0.55f, 0.42f), new Color(0.80f, 0.74f, 0.58f), n);
            return c * (0.9f + 0.2f * speck);
        });

        // mud (river banks)
        T.mud = SaveColor("Mud", S, S, (x, y) =>
        {
            float u = x / (float)S, v = y / (float)S;
            float n = FBM(u, v, 6, 6, 5, 21);
            Color c = Color.Lerp(new Color(0.34f, 0.26f, 0.18f), new Color(0.56f, 0.45f, 0.32f), n);
            return c;
        });

        // stone blocks: 2 x 4 blocks per tile with mortar lines and a running bond
        const int rows = 4, cols = 2;
        Func<float, float, float> blockHeight = (u, v) =>
        {
            float row = v * rows;
            int ri = Mathf.FloorToInt(row);
            float fy = row - ri;
            float cu = u * cols + (ri % 2 == 0 ? 0f : 0.5f);
            float fx = cu - Mathf.Floor(cu);
            float edge = Mathf.Min(Mathf.Min(fx, 1f - fx) * 0.5f, Mathf.Min(fy, 1f - fy));
            float groove = Mathf.Clamp01(edge / 0.035f);
            float grain = FBM(u, v, 8, 8, 4, 5) * 0.25f;
            return groove * 0.8f + grain;
        };
        var sh = HeightMap(S, S, blockHeight);
        T.stone = SaveColor("Stone", S, S, (x, y) =>
        {
            float u = x / (float)S, v = y / (float)S;
            float row = v * rows;
            int ri = Mathf.FloorToInt(row);
            float cu = u * cols + (ri % 2 == 0 ? 0f : 0.5f);
            float id = Hash(Mathf.FloorToInt(cu) % (cols * 2), ri, 77);
            float groove = Mathf.Clamp01(sh[x, y] / 0.8f);
            Color baseC = Color.Lerp(new Color(0.55f, 0.47f, 0.36f), new Color(0.76f, 0.66f, 0.50f), FBM(u, v, 6, 6, 4, 8));
            baseC *= 0.82f + 0.3f * id;
            return Color.Lerp(baseC * 0.45f, baseC, Mathf.SmoothStep(0.15f, 0.9f, groove));
        });
        T.stoneN = SaveNormal("StoneNormal", sh, 5f);

        // water: streaks that stretch along the flow (V), foam crests
        var wh = HeightMap(S, S, (u, v) =>
            0.55f * FBM(u, v, 6, 2, 4, 40) + 0.45f * FBM(u, v, 14, 5, 3, 50));
        T.waterN = SaveNormal("WaterNormal", wh, 3.5f);
        T.waterColor = SaveColor("WaterColor", S, S, (x, y) =>
        {
            float u = x / (float)S;
            float h = wh[x, y];
            Color deep = new Color(0.02f, 0.20f, 0.42f);
            Color shallow = new Color(0.14f, 0.55f, 0.72f);
            Color c = Color.Lerp(deep, shallow, Mathf.SmoothStep(0.25f, 0.8f, h));
            float edge = Mathf.Clamp01(Mathf.Min(u, 1f - u) / 0.18f);        // lighter near the banks
            c = Color.Lerp(new Color(0.40f, 0.72f, 0.74f), c, edge);
            float foam = Mathf.SmoothStep(0.70f, 0.86f, h) * 0.55f + (1f - edge) * Mathf.SmoothStep(0.45f, 0.7f, h) * 0.4f;
            return Color.Lerp(c, Color.white, Mathf.Clamp01(foam));
        });
        return T;
    }

    // ============================================================ materials
    struct Mats { public Material grass, sand, stone, darkStone, trunk, leaf, coconut, water, mud, rock, hill, mountain, torch, flame, plaza, gold; }

    static Material Mat(string name, Color c, float smooth, Texture2D baseMap = null, Texture2D normal = null, Vector2? tiling = null)
    {
        string path = Dir + "/Materials/" + name + ".mat";
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (m == null)
        {
            m = new Material(Shader.Find("HDRP/Lit"));
            AssetDatabase.CreateAsset(m, path);
        }
        m.SetColor("_BaseColor", c);
        m.SetFloat("_Smoothness", smooth);
        m.SetFloat("_Metallic", 0f);
        m.SetTexture("_BaseColorMap", baseMap);
        m.SetTexture("_NormalMap", normal);
        m.SetFloat("_NormalScale", 1f);
        if (tiling.HasValue) m.SetTextureScale("_BaseColorMap", tiling.Value);
        m.enableInstancing = true;
        HDMaterial.ValidateMaterial(m);
        EditorUtility.SetDirty(m);
        return m;
    }

    static void Triplanar(Material m, float worldTile)
    {
        m.SetFloat("_UVBase", 5f);
        m.SetFloat("_UVDetail", 0f);
        m.SetFloat("_TexWorldScale", 1f / worldTile);
        m.SetFloat("_ObjectSpaceUVMapping", 0f);
        HDMaterial.ValidateMaterial(m);
        EditorUtility.SetDirty(m);
    }

    static void Emissive(Material m, Color c, float nits)
    {
        m.SetFloat("_UseEmissiveIntensity", 1f);
        m.SetColor("_EmissiveColorLDR", c);
        m.SetColor("_EmissiveColor", c * nits);
        m.SetFloat("_EmissiveIntensityUnit", 0f);
        m.SetFloat("_EmissiveIntensity", nits);
        HDMaterial.ValidateMaterial(m);
        EditorUtility.SetDirty(m);
    }

    static Mats MakeMaterials(Tex t)
    {
        var M = new Mats();
        M.grass = Mat("Ground_Grass", Color.white, 0.05f, t.grass, null, new Vector2(160f, 160f));
        M.sand = Mat("Ground_Sand", Color.white, 0.05f, t.sand, null, new Vector2(40f, 40f));
        M.plaza = Mat("Plaza_Rim", new Color(0.55f, 0.45f, 0.30f), 0.05f, t.sand, null, new Vector2(40f, 40f));
        M.stone = Mat("Stone", Color.white, 0.12f, t.stone, t.stoneN);
        Triplanar(M.stone, 4f);
        M.darkStone = Mat("StoneDark", new Color(0.30f, 0.25f, 0.20f), 0.1f, t.stone, t.stoneN);
        Triplanar(M.darkStone, 4f);
        M.gold = Mat("Gold", new Color(0.85f, 0.63f, 0.18f), 0.75f);
        M.gold.SetFloat("_Metallic", 0.9f);
        M.trunk = Mat("Trunk", new Color(0.62f, 0.48f, 0.32f), 0.1f, t.mud);
        M.leaf = Mat("Leaf", new Color(0.18f, 0.48f, 0.16f), 0.3f);
        M.coconut = Mat("Coconut", new Color(0.20f, 0.13f, 0.08f), 0.2f);
        M.water = Mat("River", Color.white, 0.96f, t.waterColor, t.waterN, new Vector2(1f, 1f));
        M.water.SetFloat("_NormalScale", 0.8f);
        M.mud = Mat("RiverBank", new Color(0.86f, 0.92f, 0.70f), 0.25f, t.mud, null, new Vector2(1f, 4f));
        M.rock = Mat("Rock", new Color(0.46f, 0.43f, 0.38f), 0.2f, t.stone, t.stoneN);
        Triplanar(M.rock, 3f);
        M.hill = Mat("Hill", new Color(0.24f, 0.42f, 0.20f), 0.05f);
        M.mountain = Mat("Mountain", new Color(0.30f, 0.38f, 0.34f), 0.05f);
        M.torch = Mat("TorchPole", new Color(0.25f, 0.17f, 0.10f), 0.1f);
        M.flame = Mat("Flame", new Color(1f, 0.55f, 0.15f), 0.2f);
        Emissive(M.flame, new Color(1f, 0.5f, 0.12f), 700f);
        return M;
    }

    // ============================================================ mesh builder
    class MB
    {
        public readonly List<Vector3> v = new List<Vector3>(), n = new List<Vector3>();
        public readonly List<Vector2> uv = new List<Vector2>();
        public readonly List<int>[] tris;
        public MB(int subs) { tris = new List<int>[subs]; for (int i = 0; i < subs; i++) tris[i] = new List<int>(); }

        static readonly Vector3[] FN = { Vector3.right, Vector3.left, Vector3.up, Vector3.down, Vector3.forward, Vector3.back };
        static readonly Vector3[] FU = { Vector3.up, Vector3.forward, Vector3.forward, Vector3.right, Vector3.right, Vector3.up };
        static readonly Vector3[] FV = { Vector3.forward, Vector3.up, Vector3.right, Vector3.forward, Vector3.up, Vector3.right };

        public void Box(Vector3 center, Quaternion rot, Vector3 size, int sub)
        {
            for (int f = 0; f < 6; f++)
            {
                Vector3 nrm = FN[f], u = FU[f], w = FV[f];
                Vector3[] c =
                {
                    nrm * 0.5f - u * 0.5f - w * 0.5f, nrm * 0.5f + u * 0.5f - w * 0.5f,
                    nrm * 0.5f + u * 0.5f + w * 0.5f, nrm * 0.5f - u * 0.5f + w * 0.5f
                };
                int b = v.Count;
                for (int i = 0; i < 4; i++)
                {
                    v.Add(center + rot * Vector3.Scale(c[i], size));
                    n.Add(rot * nrm);
                }
                uv.Add(new Vector2(0, 0)); uv.Add(new Vector2(1, 0)); uv.Add(new Vector2(1, 1)); uv.Add(new Vector2(0, 1));
                // face order check: make front faces clockwise (Unity convention) w.r.t. the normal
                Vector3 e1 = v[b + 1] - v[b], e2 = v[b + 2] - v[b];
                bool ccw = Vector3.Dot(Vector3.Cross(e1, e2), rot * nrm) > 0f;
                if (ccw) { tris[sub].AddRange(new[] { b, b + 1, b + 2, b, b + 2, b + 3 }); }
                else { tris[sub].AddRange(new[] { b, b + 2, b + 1, b, b + 3, b + 2 }); }
            }
        }

        // flat-shaded triangle whose normal points away from 'inside'
        public void Tri(Vector3 a, Vector3 b, Vector3 c, Vector3 inside, int sub)
        {
            Vector3 nrm = Vector3.Cross(b - a, c - a).normalized;
            Vector3 centroid = (a + b + c) / 3f;
            if (Vector3.Dot(nrm, centroid - inside) < 0f) { Vector3 t = b; b = c; c = t; nrm = -nrm; }
            int i = v.Count;
            v.Add(a); v.Add(b); v.Add(c); // cross(b-a, c-a) points outward = front face in Unity
            n.Add(nrm); n.Add(nrm); n.Add(nrm);
            uv.Add(new Vector2(0, 0)); uv.Add(new Vector2(0, 1)); uv.Add(new Vector2(1, 0));
            tris[sub].AddRange(new[] { i, i + 1, i + 2 });
        }

        public Mesh ToMesh(string name)
        {
            var m = new Mesh { name = name, indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
            m.SetVertices(v);
            m.SetNormals(n);
            m.SetUVs(0, uv);
            m.subMeshCount = tris.Length;
            for (int i = 0; i < tris.Length; i++) m.SetTriangles(tris[i], i);
            m.RecalculateBounds();
            m.RecalculateTangents();
            string path = Dir + "/Meshes/" + name + ".asset";
            AssetDatabase.DeleteAsset(path);
            AssetDatabase.CreateAsset(m, path);
            return AssetDatabase.LoadAssetAtPath<Mesh>(path);
        }
    }

    static GameObject Inst(string name, Mesh mesh, Material[] mats, Transform parent, Vector3 pos, float yaw, Vector3 scale, bool cast = true)
    {
        var g = new GameObject(name);
        g.transform.SetParent(parent, false);
        g.transform.SetPositionAndRotation(pos, Quaternion.Euler(0f, yaw, 0f));
        g.transform.localScale = scale;
        g.AddComponent<MeshFilter>().sharedMesh = mesh;
        var r = g.AddComponent<MeshRenderer>();
        r.sharedMaterials = mats;
        if (!cast) r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        GameObjectUtility.SetStaticEditorFlags(g, StaticEditorFlags.BatchingStatic | StaticEditorFlags.ContributeGI | StaticEditorFlags.ReflectionProbeStatic);
        return g;
    }

    static GameObject Prim(string name, PrimitiveType type, Transform parent, Vector3 pos, Vector3 scale, Material m)
    {
        var g = GameObject.CreatePrimitive(type);
        Object.DestroyImmediate(g.GetComponent<Collider>());
        g.name = name;
        g.transform.SetParent(parent, false);
        g.transform.localPosition = pos;
        g.transform.localScale = scale;
        g.GetComponent<MeshRenderer>().sharedMaterial = m;
        return g;
    }

    // ============================================================ ground
    static void BuildGround(Transform root, Mats M)
    {
        GameObject plane = GameObject.Find("Plane");
        if (plane != null)
        {
            plane.transform.localScale = Vector3.one * 120f;
            plane.GetComponent<MeshRenderer>().sharedMaterial = M.grass;
        }

        // sand courtyard with a darker rim
        Prim("PlazaRim", PrimitiveType.Cylinder, root, new Vector3(0f, 0.012f, 0f), new Vector3(92f, 0.012f, 92f), M.plaza);
        Prim("Plaza", PrimitiveType.Cylinder, root, new Vector3(0f, 0.02f, 0f), new Vector3(86f, 0.01f, 86f), M.sand);
    }

    // ============================================================ temples
    static Mesh MakeTemple(bool entry)
    {
        var mb = new MB(2); // 0 stone, 1 dark
        float[] widths = { 10f, 7.5f, 5f };
        const float tier = 2.5f;
        for (int i = 0; i < 3; i++)
        {
            float w = widths[i];
            mb.Box(new Vector3(0f, tier * i + tier * 0.5f, 0f), Quaternion.identity, new Vector3(w, tier, w), 0);
            // cornice on top of each tier
            mb.Box(new Vector3(0f, tier * (i + 1) - 0.12f, 0f), Quaternion.identity, new Vector3(w + 0.5f, 0.24f, w + 0.5f), 1);
            // carved niches on all four sides
            for (int side = 0; side < 4; side++)
            {
                Quaternion q = Quaternion.Euler(0f, side * 90f, 0f);
                foreach (float off in new[] { -w * 0.27f, w * 0.27f })
                    mb.Box(q * new Vector3(off, tier * i + tier * 0.5f, w * 0.5f), q, new Vector3(w * 0.12f + 0.3f, tier * 0.5f, 0.16f), 1);
            }
        }
        // corner pillars on tier 0
        foreach (var sx in new[] { -1f, 1f })
            foreach (var sz in new[] { -1f, 1f })
                mb.Box(new Vector3(sx * 4.75f, 1.45f, sz * 4.75f), Quaternion.identity, new Vector3(0.7f, 2.9f, 0.7f), 1);

        // shrine on top
        mb.Box(new Vector3(0f, tier * 3f + 0.9f, 0f), Quaternion.identity, new Vector3(2.6f, 1.8f, 2.6f), 0);
        mb.Box(new Vector3(0f, tier * 3f + 0.45f, 1.31f), Quaternion.identity, new Vector3(1.0f, 0.9f, 0.1f), 1); // shrine door
        mb.Box(new Vector3(0f, tier * 3f + 2.0f, 0f), Quaternion.identity, new Vector3(3.6f, 0.4f, 3.6f), 1);
        mb.Box(new Vector3(0f, tier * 3f + 2.35f, 0f), Quaternion.identity, new Vector3(2.4f, 0.3f, 2.4f), 0);

        if (entry)
        {
            // low stairs up to the first tier and a framed doorway at lap height
            for (int s = 0; s < 4; s++)
                mb.Box(new Vector3(0f, 0.3f + s * 0.6f, widths[0] * 0.5f + 1.5f - s * 0.75f), Quaternion.identity, new Vector3(3.4f, 0.6f, 0.75f), 0);
            mb.Box(new Vector3(0f, LapHeight - 0.15f, widths[1] * 0.5f), Quaternion.identity, new Vector3(2.4f, 2.7f, 0.5f), 1);
            mb.Box(new Vector3(-1.45f, LapHeight - 0.15f, widths[1] * 0.5f + 0.1f), Quaternion.identity, new Vector3(0.5f, 3.1f, 0.6f), 0);
            mb.Box(new Vector3(1.45f, LapHeight - 0.15f, widths[1] * 0.5f + 0.1f), Quaternion.identity, new Vector3(0.5f, 3.1f, 0.6f), 0);
            mb.Box(new Vector3(0f, LapHeight + 1.5f, widths[1] * 0.5f + 0.1f), Quaternion.identity, new Vector3(3.4f, 0.5f, 0.6f), 0);
        }
        else
        {
            // grand staircase straight up the front
            const int steps = 12;
            for (int s = 0; s < steps; s++)
            {
                float top = (s + 1) * (tier * 3f / steps);
                float front = 6.4f - s * 0.38f;
                float back = 2.2f;
                mb.Box(new Vector3(0f, top * 0.5f, (front + back) * 0.5f), Quaternion.identity, new Vector3(3.2f, top, front - back), 0);
            }
            mb.Box(new Vector3(-1.75f, 3.6f, 3.9f), Quaternion.Euler(-45f, 0f, 0f), new Vector3(0.3f, 0.3f, 7.4f), 1);
            mb.Box(new Vector3(1.75f, 3.6f, 3.9f), Quaternion.Euler(-45f, 0f, 0f), new Vector3(0.3f, 0.3f, 7.4f), 1);
        }
        return mb.ToMesh(entry ? "Temple_Entry" : "Temple");
    }

    static void BuildTemples(Transform root, Mats M)
    {
        Transform parent = new GameObject("Temples").transform;
        parent.SetParent(root, false);
        Mesh entryMesh = MakeTemple(true), mesh = MakeTemple(false);
        var mats = new[] { M.stone, M.darkStone };

        for (int k = 0; k < TempleCount; k++)
        {
            float a = (StartAngle + k * 360f / TempleCount) * Mathf.Deg2Rad;
            Vector3 pos = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * TempleRadius;
            Quaternion rot = Quaternion.LookRotation(-pos.normalized, Vector3.up); // local +Z faces the player
            var t = Inst(k == 0 ? "Temple_Entry" : "Temple_" + k, k == 0 ? entryMesh : mesh, mats, parent, pos, rot.eulerAngles.y, Vector3.one);

            // torches flank the front of every temple
            foreach (float side in new[] { -3.2f, 3.2f })
                BuildTorch(t.transform, new Vector3(side, 0f, k == 0 ? 7.2f : 7.4f), M);

            if (k == 0)
            {
                // warm glow spilling out of the doorway
                var l = MakeLight("DoorLight", t.transform, new Vector3(0f, LapHeight, 4.2f), new Color(1f, 0.6f, 0.25f), 9000f, 14f);
                l.gameObject.AddComponent<TorchFlicker>();
            }
        }
    }

    static Light MakeLight(string name, Transform parent, Vector3 localPos, Color color, float lumen, float range)
    {
        var g = new GameObject(name);
        g.transform.SetParent(parent, false);
        g.transform.localPosition = localPos;
        var hd = g.AddComponent<HDAdditionalLightData>();
        var l = g.GetComponent<Light>();
        l.type = LightType.Point;
        l.color = color;
        l.range = range;
        l.shadows = LightShadows.None;
        hd.SetIntensity(lumen, LightUnit.Lumen);
        return l;
    }

    static void BuildTorch(Transform parent, Vector3 localPos, Mats M)
    {
        var torch = new GameObject("Torch").transform;
        torch.SetParent(parent, false);
        torch.localPosition = localPos;
        Prim("Pole", PrimitiveType.Cube, torch, new Vector3(0f, 0.8f, 0f), new Vector3(0.18f, 1.6f, 0.18f), M.torch);
        Prim("Bowl", PrimitiveType.Cube, torch, new Vector3(0f, 1.65f, 0f), new Vector3(0.5f, 0.2f, 0.5f), M.darkStone);
        var flame = Prim("Flame", PrimitiveType.Cube, torch, new Vector3(0f, 2.0f, 0f), new Vector3(0.3f, 0.6f, 0.3f), M.flame);
        flame.transform.localRotation = Quaternion.Euler(0f, 45f, 0f);
        var l = MakeLight("Light", torch, new Vector3(0f, 2.1f, 0f), new Color(1f, 0.55f, 0.2f), 2600f, 10f);

        var f = torch.gameObject.AddComponent<TorchFlicker>();
        var so = new SerializedObject(f);
        so.FindProperty("torchLight").objectReferenceValue = l;
        so.FindProperty("flame").objectReferenceValue = flame.transform;
        so.ApplyModifiedProperties();
    }

    // ============================================================ jungle
    static Mesh MakePalm(int seed)
    {
        var rng = new System.Random(seed);
        var mb = new MB(3); // 0 trunk, 1 leaf, 2 coconuts
        float height = 5f + (float)rng.NextDouble() * 3f;
        int segs = 8;
        float bendDir = (float)rng.NextDouble() * 360f;
        float bend = 2f + (float)rng.NextDouble() * 3.5f;
        Vector3 axis = Quaternion.Euler(0f, bendDir, 0f) * Vector3.right;
        Quaternion rot = Quaternion.identity;
        Vector3 pos = Vector3.zero;
        for (int i = 0; i < segs; i++)
        {
            float t = i / (float)(segs - 1);
            float thick = Mathf.Lerp(0.55f, 0.28f, t);
            float len = height / segs;
            rot = Quaternion.AngleAxis(bend, axis) * rot;
            mb.Box(pos + rot * Vector3.up * len * 0.5f, rot, new Vector3(thick, len * 1.06f, thick), 0);
            pos += rot * Vector3.up * len;
        }

        int fronds = 13 + rng.Next(3);
        for (int f = 0; f < fronds; f++)
        {
            float yaw = f * 360f / fronds + (float)rng.NextDouble() * 18f;
            Quaternion r = Quaternion.Euler(0f, yaw, 0f);
            Vector3 p = pos;
            float segLen = 1.15f + (float)rng.NextDouble() * 0.3f;
            for (int k = 0; k < 4; k++)
            {
                r = r * Quaternion.Euler(0f, 0f, 24f - k * 26f);
                float width = Mathf.Lerp(1.5f, 0.35f, k / 3f);
                mb.Box(p + r * Vector3.right * segLen * 0.5f, r, new Vector3(segLen, 0.05f, width), 1);
                p += r * Vector3.right * segLen;
            }
        }
        for (int c = 0; c < 3; c++)
        {
            float ang = c * 120f * Mathf.Deg2Rad;
            mb.Box(pos + new Vector3(Mathf.Cos(ang) * 0.3f, -0.3f, Mathf.Sin(ang) * 0.3f), Quaternion.Euler(0f, c * 40f, 0f), new Vector3(0.3f, 0.3f, 0.3f), 2);
        }
        return mb.ToMesh("Palm_" + seed);
    }

    static Mesh MakeGrass(int seed)
    {
        var rng = new System.Random(seed);
        var mb = new MB(1);
        int blades = 9;
        for (int i = 0; i < blades; i++)
        {
            float h = 0.45f + (float)rng.NextDouble() * 0.55f;
            float a = (float)rng.NextDouble() * Mathf.PI * 2f;
            float r = (float)rng.NextDouble() * 0.25f;
            Vector3 b = new Vector3(Mathf.Cos(a) * r, 0f, Mathf.Sin(a) * r);
            Quaternion q = Quaternion.Euler((float)(rng.NextDouble() * 24 - 12), (float)rng.NextDouble() * 360f, (float)(rng.NextDouble() * 24 - 12));
            mb.Box(b + q * Vector3.up * h * 0.5f, q, new Vector3(0.07f, h, 0.02f), 0);
        }
        return mb.ToMesh("Grass_" + seed);
    }

    static Mesh MakeRock(int seed, float flatten)
    {
        var rng = new System.Random(seed);
        var mb = new MB(1);
        int lat = 5, lon = 8;
        var P = new Vector3[lat + 1, lon];
        for (int i = 0; i <= lat; i++)
            for (int j = 0; j < lon; j++)
            {
                float th = Mathf.PI * i / lat;
                float ph = 2f * Mathf.PI * j / lon;
                float rad = 0.5f * (0.78f + (float)rng.NextDouble() * 0.44f);
                if (i == 0 || i == lat) rad = 0.5f * 0.9f;
                P[i, j] = new Vector3(Mathf.Sin(th) * Mathf.Cos(ph), Mathf.Cos(th) * flatten, Mathf.Sin(th) * Mathf.Sin(ph)) * rad * 2f;
            }
        for (int i = 0; i < lat; i++)
            for (int j = 0; j < lon; j++)
            {
                int j2 = (j + 1) % lon;
                mb.Tri(P[i, j], P[i + 1, j], P[i + 1, j2], Vector3.zero, 0);
                mb.Tri(P[i, j], P[i + 1, j2], P[i, j2], Vector3.zero, 0);
            }
        return mb.ToMesh("Rock_" + seed);
    }

    static Mesh MakeMountain(int seed)
    {
        var rng = new System.Random(seed);
        var mb = new MB(1);
        int n = 9;
        var baseRing = new Vector3[n];
        var midRing = new Vector3[n];
        for (int i = 0; i < n; i++)
        {
            float a = i * Mathf.PI * 2f / n + (float)rng.NextDouble() * 0.2f;
            float r0 = 1f + (float)rng.NextDouble() * 0.5f;
            float r1 = 0.62f + (float)rng.NextDouble() * 0.4f;
            baseRing[i] = new Vector3(Mathf.Cos(a) * r0, 0f, Mathf.Sin(a) * r0);
            midRing[i] = new Vector3(Mathf.Cos(a) * r1, 0.4f + (float)rng.NextDouble() * 0.2f, Mathf.Sin(a) * r1);
        }
        Vector3 apex = new Vector3((float)(rng.NextDouble() - 0.5) * 0.5f, 0.95f, (float)(rng.NextDouble() - 0.5) * 0.3f);
        Vector3 inside = new Vector3(0f, 0.3f, 0f);
        for (int i = 0; i < n; i++)
        {
            int j = (i + 1) % n;
            mb.Tri(baseRing[i], baseRing[j], midRing[j], inside, 0);
            mb.Tri(baseRing[i], midRing[j], midRing[i], inside, 0);
            mb.Tri(midRing[i], midRing[j], apex, inside, 0);
        }
        return mb.ToMesh("Mountain_" + seed);
    }

    static void BuildJungle(Transform root, Mats M)
    {
        Transform trees = new GameObject("Jungle").transform;
        trees.SetParent(root, false);
        var palms = new Mesh[6];
        for (int i = 0; i < palms.Length; i++) palms[i] = MakePalm(100 + i);
        var palmMats = new[] { M.trunk, M.leaf, M.coconut };

        var rng = new System.Random(7);
        var temples = new List<Vector3>();
        for (int k = 0; k < TempleCount; k++)
        {
            float a = (StartAngle + k * 360f / TempleCount) * Mathf.Deg2Rad;
            temples.Add(new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * TempleRadius);
        }

        int placed = 0, tries = 0;
        while (placed < 260 && tries++ < 6000)
        {
            // dense near the temples, thinning out into the distance
            float t = (float)rng.NextDouble();
            float r = 25f + t * t * 150f;
            float a = (float)(rng.NextDouble() * Mathf.PI * 2f);
            Vector3 pos = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * r;

            bool blocked = false;
            foreach (Vector3 tc in temples)
                if ((tc - pos).sqrMagnitude < 11f * 11f) { blocked = true; break; }
            if (blocked) continue;

            float s = 0.8f + (float)rng.NextDouble() * 0.7f;
            Inst("Palm", palms[rng.Next(palms.Length)], palmMats, trees, pos, (float)rng.NextDouble() * 360f, new Vector3(s, s, s));
            placed++;
        }
    }

    // ============================================================ river
    static List<Vector3> BuildRiver(Transform root, Mats M)
    {
        float endU = 1f + SpiralTurns + 0.015f;
        int samples = Mathf.CeilToInt((endU - RiverStartU) * 360f / 3f);

        var centers = new List<Vector3>();
        var sides = new List<Vector3>();
        var lengths = new List<float>();
        float acc = 0f;
        for (int i = 0; i <= samples; i++)
        {
            float u = Mathf.Lerp(RiverStartU, endU, i / (float)samples);
            Vector3 p = PathPoint(u);
            Vector3 ahead = PathPoint(u + 0.001f);
            Vector3 tan = new Vector3(ahead.x - p.x, 0f, ahead.z - p.z).normalized;
            Vector3 c = new Vector3(p.x, 0f, p.z);
            if (i > 0) acc += (c - centers[i - 1]).magnitude;
            centers.Add(c);
            sides.Add(Vector3.Cross(Vector3.up, tan));
            lengths.Add(acc);
        }

        // width tapers in at the source and the river ends in a rounded pool next to the player
        Func<int, float> width = i =>
        {
            float t = i / (float)samples;
            float w = RiverHalfWidth * (0.55f + 0.45f * Mathf.SmoothStep(0f, 1f, t / 0.12f));
            return w * (1f + 0.12f * Mathf.Sin(t * 40f));
        };

        const float waterY = 0.1f;
        // ---- water
        var wmb = new MB(1);
        var wv = new List<Vector3>(); var wuv = new List<Vector2>(); var wt = new List<int>();
        for (int i = 0; i <= samples; i++)
        {
            float w = width(i);
            wv.Add(centers[i] - sides[i] * w + Vector3.up * waterY); wuv.Add(new Vector2(0f, lengths[i] / 6f));
            wv.Add(centers[i] + sides[i] * w + Vector3.up * waterY); wuv.Add(new Vector2(1f, lengths[i] / 6f));
        }
        for (int i = 0; i < samples; i++)
        {
            int a = i * 2, b = a + 1, c = a + 2, d = a + 3;
            AddQuadUp(wt, wv, a, b, c, d);
        }
        var water = new Mesh { name = "RiverWater", indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
        water.SetVertices(wv); water.SetUVs(0, wuv); water.SetTriangles(wt, 0);
        water.RecalculateNormals(); water.RecalculateTangents(); water.RecalculateBounds();
        water = SaveMesh(water);

        // ---- banks: a cross-section profile swept along the river on both sides
        var bv = new List<Vector3>(); var buv = new List<Vector2>(); var bt = new List<int>();
        float[] off = { 2.6f, 1.5f, 0.5f, 0.0f };           // distance from the water edge, outwards
        float[] hgt = { 0.02f, 0.2f, 0.16f, waterY - 0.03f };   // bank profile height
        int prof = off.Length;
        for (int side = -1; side <= 1; side += 2)
        {
            int baseIdx = bv.Count;
            for (int i = 0; i <= samples; i++)
                for (int k = 0; k < prof; k++)
                {
                    float d = width(i) + off[k];
                    bv.Add(centers[i] + sides[i] * (side * d) + Vector3.up * hgt[k]);
                    buv.Add(new Vector2(k / (float)(prof - 1), lengths[i] / 6f));
                }
            for (int i = 0; i < samples; i++)
                for (int k = 0; k < prof - 1; k++)
                {
                    int a = baseIdx + i * prof + k, b = a + 1, c = a + prof, d = c + 1;
                    AddQuadUp(bt, bv, a, b, c, d);
                }
        }
        var banks = new Mesh { name = "RiverBanks", indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
        banks.SetVertices(bv); banks.SetUVs(0, buv); banks.SetTriangles(bt, 0);
        banks.RecalculateNormals(); banks.RecalculateTangents(); banks.RecalculateBounds();
        banks = SaveMesh(banks);

        Transform riverRoot = new GameObject("River").transform;
        riverRoot.SetParent(root, false);
        var wgo = Inst("Water", water, new[] { M.water }, riverRoot, Vector3.zero, 0f, Vector3.one, false);
        wgo.AddComponent<RiverFlow>();
        Inst("Banks", banks, new[] { M.mud }, riverRoot, Vector3.zero, 0f, Vector3.one);
        return centers;
    }

    static Mesh SaveMesh(Mesh m)
    {
        string path = Dir + "/Meshes/" + m.name + ".asset";
        AssetDatabase.DeleteAsset(path);
        AssetDatabase.CreateAsset(m, path);
        return AssetDatabase.LoadAssetAtPath<Mesh>(path);
    }

    // quad a b / c d with a,b on the near row, c,d on the far row; wound so the normal points up
    static void AddQuadUp(List<int> tris, List<Vector3> v, int a, int b, int c, int d)
    {
        Vector3 n = Vector3.Cross(v[c] - v[a], v[b] - v[a]);
        if (n.y >= 0f) { tris.Add(a); tris.Add(c); tris.Add(b); tris.Add(b); tris.Add(c); tris.Add(d); }
        else { tris.Add(a); tris.Add(b); tris.Add(c); tris.Add(b); tris.Add(d); tris.Add(c); }
    }

    static void BuildRiverProps(Transform root, Mats M, List<Vector3> river)
    {
        Transform props = new GameObject("Props").transform;
        props.SetParent(root, false);
        var rng = new System.Random(21);

        var rocks = new Mesh[5];
        for (int i = 0; i < rocks.Length; i++) rocks[i] = MakeRock(300 + i, 0.85f);
        var grass = new Mesh[4];
        for (int i = 0; i < grass.Length; i++) grass[i] = MakeGrass(400 + i);

        // rocks hugging the river banks
        for (int i = 0; i < river.Count; i += 2)
        {
            if (rng.NextDouble() > 0.5) continue;
            Vector3 c = river[i];
            if (c.magnitude < 9f) continue; // keep the area around the player clear
            Vector3 radial = new Vector3(c.x, 0f, c.z).normalized;
            Vector3 p = c + radial * ((rng.NextDouble() < 0.5 ? -1f : 1f) * (RiverHalfWidth + 0.5f + (float)rng.NextDouble() * 2.2f));
            float s = 0.35f + (float)rng.NextDouble() * 0.9f;
            Inst("Rock", rocks[rng.Next(rocks.Length)], new[] { M.rock }, props, p + Vector3.up * 0.05f,
                 (float)rng.NextDouble() * 360f, new Vector3(s * 1.3f, s, s * 1.2f));
        }

        // grass tufts everywhere except right on the river
        int placed = 0, tries = 0;
        while (placed < 700 && tries++ < 8000)
        {
            float a = (float)(rng.NextDouble() * Mathf.PI * 2f);
            float r = 3f + (float)Math.Sqrt(rng.NextDouble()) * 70f;
            Vector3 p = new Vector3(Mathf.Cos(a) * r, 0.02f, Mathf.Sin(a) * r);
            bool tooClose = false;
            foreach (Vector3 c in river)
                if ((c - p).sqrMagnitude < (RiverHalfWidth + 2.2f) * (RiverHalfWidth + 2.2f)) { tooClose = true; break; }
            if (tooClose) continue;
            float s = 0.8f + (float)rng.NextDouble() * 1.2f;
            Inst("Grass", grass[rng.Next(grass.Length)], new[] { M.leaf }, props, p, (float)rng.NextDouble() * 360f, new Vector3(s, s, s), false);
            placed++;
        }
    }

    static void BuildPlayerPlatform(Transform root, Mats M)
    {
        Prim("PlayerPlatform", PrimitiveType.Cylinder, root, new Vector3(0f, 0.08f, 0f), new Vector3(3.2f, 0.08f, 3.2f), M.darkStone);
        Prim("PlayerPlatformRim", PrimitiveType.Cylinder, root, new Vector3(0f, 0.05f, 0f), new Vector3(3.7f, 0.05f, 3.7f), M.stone);
    }

    static void BuildDistantScenery(Transform root, Mats M)
    {
        Transform far = new GameObject("Distant").transform;
        far.SetParent(root, false);
        var rng = new System.Random(5);

        var hillMesh = MakeRock(900, 0.35f);
        for (int i = 0; i < 26; i++)
        {
            float a = i * Mathf.PI * 2f / 26f + (float)rng.NextDouble() * 0.2f;
            float r = 170f + (float)rng.NextDouble() * 120f;
            float w = 70f + (float)rng.NextDouble() * 80f;
            Inst("Hill", hillMesh, new[] { M.hill }, far, new Vector3(Mathf.Cos(a), -2f, Mathf.Sin(a)) * r, (float)rng.NextDouble() * 360f,
                 new Vector3(w, 30f + (float)rng.NextDouble() * 30f, w), false);
        }

        var mountains = new Mesh[4];
        for (int i = 0; i < mountains.Length; i++) mountains[i] = MakeMountain(700 + i);
        for (int i = 0; i < 20; i++)
        {
            float a = i * Mathf.PI * 2f / 20f + (float)rng.NextDouble() * 0.25f;
            float r = 480f + (float)rng.NextDouble() * 200f;
            float w = 230f + (float)rng.NextDouble() * 170f;
            float h = 80f + (float)rng.NextDouble() * 120f;
            Inst("Mountain", mountains[rng.Next(mountains.Length)], new[] { M.mountain }, far,
                 new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * r, (float)rng.NextDouble() * 360f, new Vector3(w, h, w), false);
        }
    }

    // ============================================================ sky / fog / light / post
    static void BuildAtmosphere(Transform root)
    {
        // --- HDRP asset: allow volumetric clouds and SSR
        var asset = GraphicsSettings.currentRenderPipeline as HDRenderPipelineAsset;
        if (asset != null)
        {
            var aso = new SerializedObject(asset);
            var cloudSupport = aso.FindProperty("m_RenderPipelineSettings.supportVolumetricClouds");
            var ssr = aso.FindProperty("m_RenderPipelineSettings.supportSSR");
            if (cloudSupport != null) cloudSupport.boolValue = true;
            if (ssr != null) ssr.boolValue = true;
            aso.ApplyModifiedProperties();
            EditorUtility.SetDirty(asset);
        }

        // --- sun
        Light sun = null;
        foreach (var l in Object.FindObjectsByType<Light>(FindObjectsInactive.Include))
            if (l.type == LightType.Directional) { sun = l; break; }
        if (sun != null)
        {
            sun.gameObject.SetActive(true);
            sun.transform.rotation = Quaternion.Euler(33f, 232f, 0f);   // low golden sun, front-right of the player
            sun.useColorTemperature = true;
            sun.colorTemperature = 5600f;
            sun.color = new Color(1f, 0.93f, 0.82f);
            sun.shadows = LightShadows.Soft;
            var hd = sun.GetComponent<HDAdditionalLightData>();
            if (hd != null)
            {
                hd.SetIntensity(95000f, LightUnit.Lux);
                hd.angularDiameter = 3f;
                hd.volumetricDimmer = 1f;
            }
        }

        // --- volume profile
        const string profilePath = Dir + "/Level1Volume.asset";
        AssetDatabase.DeleteAsset(profilePath);
        var profile = ScriptableObject.CreateInstance<VolumeProfile>();
        AssetDatabase.CreateAsset(profile, profilePath);

        T Add<T>() where T : VolumeComponent
        {
            var c = profile.Add<T>(false);
            AssetDatabase.AddObjectToAsset(c, profile);
            return c;
        }

        var env = Add<VisualEnvironment>();
        env.skyType.Override((int)SkyType.PhysicallyBased);
        env.skyAmbientMode.Override(SkyAmbientMode.Dynamic);

        var sky = Add<PhysicallyBasedSky>();
        sky.groundTint.Override(new Color(0.30f, 0.34f, 0.22f));
        sky.horizonTint.Override(new Color(0.95f, 0.93f, 0.9f));
        sky.zenithTint.Override(new Color(0.55f, 0.75f, 1f));
        sky.horizonZenithShift.Override(0.1f);
        sky.aerosolDensity.Override(0.09f);
        sky.colorSaturation.Override(1.1f);
        sky.exposure.Override(2.2f);

        var clouds = Add<VolumetricClouds>();
        clouds.enable.Override(true);
        clouds.cloudPreset = VolumetricClouds.CloudPresets.Sparse;
        clouds.densityMultiplier.Override(0.7f);

        var fog = Add<Fog>();
        fog.enabled.Override(true);
        fog.colorMode.Override(FogColorMode.SkyColor);
        fog.tint.Override(new Color(0.88f, 0.93f, 1f));
        fog.mipFogNear.Override(30f);
        fog.mipFogFar.Override(700f);
        fog.mipFogMaxMip.Override(0.75f);
        fog.meanFreePath.Override(150f);
        fog.baseHeight.Override(0f);
        fog.maximumHeight.Override(90f);
        fog.enableVolumetricFog.Override(true);
        fog.albedo.Override(new Color(0.92f, 0.94f, 1f));
        fog.depthExtent.Override(300f);
        fog.anisotropy.Override(0.55f);

        var exp = Add<Exposure>();
        exp.mode.Override(ExposureMode.Automatic);
        exp.limitMin.Override(8f);
        exp.limitMax.Override(14f);
        exp.compensation.Override(0.2f);

        var tone = Add<Tonemapping>();
        tone.mode.Override(TonemappingMode.ACES);

        var bloom = Add<Bloom>();
        bloom.intensity.Override(0.22f);
        bloom.threshold.Override(0.9f);
        bloom.scatter.Override(0.65f);

        var col = Add<ColorAdjustments>();
        col.contrast.Override(12f);
        col.saturation.Override(10f);
        col.postExposure.Override(0f);

        var wb = Add<WhiteBalance>();
        wb.temperature.Override(4f);

        var vig = Add<Vignette>();
        vig.intensity.Override(0.28f);
        vig.smoothness.Override(0.45f);

        var ao = Add<ScreenSpaceAmbientOcclusion>();
        ao.intensity.Override(1.0f);

        var shadows = Add<HDShadowSettings>();
        shadows.maxShadowDistance.Override(180f);

        EditorUtility.SetDirty(profile);

        GameObject old = GameObject.Find("Level Volume");
        if (old != null) Object.DestroyImmediate(old);
        var go = new GameObject("Level Volume");
        go.transform.SetParent(root, false);
        var vol = go.AddComponent<Volume>();
        vol.isGlobal = true;
        vol.priority = 10f;
        vol.sharedProfile = profile;

        var cam = Object.FindAnyObjectByType<Camera>();
        if (cam != null)
        {
            cam.farClipPlane = 2500f;
            var hdc = cam.GetComponent<HDAdditionalCameraData>();
            if (hdc != null) hdc.antialiasing = HDAdditionalCameraData.AntialiasingMode.SubpixelMorphologicalAntiAliasing;
        }
    }

    // ============================================================ balls
    static void PolishBalls()
    {
        foreach (var path in new[] { "Assets/Prefabs+Colors/TargetBall.prefab", "Assets/Prefabs+Colors/Projektil.prefab" })
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (prefab == null) continue;
            foreach (var r in prefab.GetComponentsInChildren<Renderer>())
            {
                var m = r.sharedMaterial;
                if (m == null || AssetDatabase.GetAssetPath(m) == "") continue;
                m.SetFloat("_Smoothness", 0.88f);
                m.SetFloat("_Metallic", 0.05f);
                HDMaterial.ValidateMaterial(m);
                EditorUtility.SetDirty(m);
            }
        }
    }

    // ============================================================ UI
    static void PolishUI()
    {
        var round = AssetDatabase.GetBuiltinExtraResource<Sprite>("UI/Skin/Knob.psd");
        var panelSprite = AssetDatabase.GetBuiltinExtraResource<Sprite>("UI/Skin/UISprite.psd");

        var panel = GameObject.Find("NextBallsPanel");
        if (panel != null)
        {
            var img = panel.GetComponent<Image>();
            img.sprite = panelSprite; img.type = Image.Type.Sliced;
            img.color = new Color(0.07f, 0.05f, 0.03f, 0.6f);
            foreach (var slot in new[] { "LeftBall", "RightBall" })
            {
                var s = panel.transform.Find(slot);
                if (s == null) continue;
                var bg = s.GetComponent<Image>();
                bg.sprite = panelSprite; bg.type = Image.Type.Sliced;
                bg.color = new Color(1f, 0.9f, 0.7f, 0.14f);
                var ball = s.Find("Image");
                if (ball != null)
                {
                    var bi = ball.GetComponent<Image>();
                    bi.sprite = round; bi.type = Image.Type.Simple; bi.preserveAspect = true;
                    if (ball.GetComponent<Shadow>() == null)
                    {
                        var sh = ball.gameObject.AddComponent<Shadow>();
                        sh.effectColor = new Color(0f, 0f, 0f, 0.5f);
                        sh.effectDistance = new Vector2(2f, -3f);
                    }
                }
            }
        }

        var canvas = Object.FindAnyObjectByType<Canvas>();
        if (canvas != null && canvas.transform.Find("Crosshair") == null)
        {
            var go = new GameObject("Crosshair", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            go.transform.SetParent(canvas.transform, false);
            var rt = (RectTransform)go.transform;
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = Vector2.zero;
            rt.sizeDelta = new Vector2(8f, 8f);
            var im = go.GetComponent<Image>();
            im.sprite = round;
            im.color = new Color(1f, 1f, 1f, 0.9f);
            im.raycastTarget = false;
            var sh = go.AddComponent<Shadow>();
            sh.effectColor = new Color(0f, 0f, 0f, 0.6f);
            sh.effectDistance = new Vector2(1f, -1f);
        }
    }

    static void EnsureFolder(string parent, string name)
    {
        if (!AssetDatabase.IsValidFolder(parent + "/" + name))
            AssetDatabase.CreateFolder(parent, name);
    }
}




