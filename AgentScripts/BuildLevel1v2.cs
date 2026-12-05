using System.Collections.Generic;
using Unity.Mathematics;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Splines;
using Object = UnityEngine.Object;

/// <summary>
/// Builds Assets/_Scenes/GameScene1v2.unity from GameScene1: same player, ball path, UI and sky,
/// but a regular spiral river (spline-driven) that springs from a hill, Queen Palms and glb rocks.
/// Re-runnable. Entry: BuildLevel1v2.Go
/// </summary>
public static class BuildLevel1v2
{
    const string Src = "Assets/_Scenes/GameScene1.unity";
    const string Dst = "Assets/_Scenes/GameScene1v2.unity";
    const string Mats = "Assets/_Scenes/Level1/Materials/";
    const string PalmGlb = "Assets/models/Queen Palm Tree by Poly by Google - ficLBIjGliK.glb";
    const string RockGlb = "Assets/models/Rock1.glb";
    const string CobbleGlb = "Assets/models/Cobblestone1.glb";
    const string MeshDir = "Assets/_Scenes/Level1v2/Meshes";

    // layout
    const float HillDist = 66f, HillRadius = 30f, HillHeight = 21f;
    const float SpringR = 63f, EndR = 7f;
    const float RiverHalf = 1.3f;
    const float TowerRadius = 20.5f;
    static readonly float[] TowerAngle = { 180f, 240f, 300f, 360f };

    static float phi, turns;

    // ---------------------------------------------------------------- geometry
    static Vector2 Dir(float deg) => new Vector2(Mathf.Cos(deg * Mathf.Deg2Rad), Mathf.Sin(deg * Mathf.Deg2Rad));
    static Vector2 HillCenter => Dir(phi) * HillDist;

    static float HillY(float x, float z)
    {
        float d = (new Vector2(x, z) - HillCenter).magnitude / HillRadius;
        if (d >= 1f) return 0f;
        return HillHeight * Mathf.Pow(0.5f + 0.5f * Mathf.Cos(Mathf.PI * d), 1.4f);
    }

    // s in [0,1]: 0 = spring on the hill, 1 = pool next to the player. Regular spiral after a short straight run down the hill.
    static Vector2 RiverXZ(float s, float ph, float t)
    {
        const float ramp = 0.3f;
        float r = Mathf.Lerp(SpringR, EndR, s);
        float h = s < ramp ? s * s / (2f * ramp) : ramp * 0.5f + (s - ramp);
        float angle = ph + 360f * t * h / (1f - ramp * 0.5f);
        return Dir(angle) * r;
    }

    static List<Vector2> RiverPolyline(float ph, float t, int n)
    {
        var l = new List<Vector2>();
        for (int i = 0; i <= n; i++) l.Add(RiverXZ(i / (float)n, ph, t));
        return l;
    }

    static float MinDist(List<Vector2> pts, Vector2 p)
    {
        float best = float.MaxValue;
        foreach (var q in pts) best = Mathf.Min(best, (q - p).magnitude);
        return best;
    }

    static void ChooseRiver()
    {
        var fixedObjs = new List<(Vector2 p, float rad)> { (new Vector2(0f, 27f), 8f) };
        foreach (float a in TowerAngle) fixedObjs.Add((Dir(a) * TowerRadius, 6.5f));
        float best = float.MinValue;
        for (float ph = 0f; ph < 360f; ph += 3f)
            foreach (float t in new[] { 3.0f, 3.4f, 3.8f, 4.2f })
            {
                var pts = RiverPolyline(ph, t, 500);
                float score = float.MaxValue;
                foreach (var o in fixedObjs) score = Mathf.Min(score, MinDist(pts, o.p) - o.rad);
                if (score > best) { best = score; phi = ph; turns = t; }
            }
        Debug.Log($"[Level1v2] river phase {phi}, turns {turns}, clearance {best:F1}");
    }

    // ---------------------------------------------------------------- helpers
    static Material Mat(string n) => AssetDatabase.LoadAssetAtPath<Material>(Mats + n + ".mat");

    static GameObject Glb(string path, Transform parent, Vector3 pos, float yaw, float scale, string name)
    {
        var src = AssetDatabase.LoadAssetAtPath<GameObject>(path);
        var g = (GameObject)PrefabUtility.InstantiatePrefab(src, parent);
        g.name = name;
        g.transform.SetPositionAndRotation(pos, Quaternion.Euler(0f, yaw, 0f));
        g.transform.localScale = Vector3.one * scale;
        return g;
    }

    static Transform Group(Transform root, string name)
    {
        var old = root.Find(name);
        if (old != null) Object.DestroyImmediate(old.gameObject);
        var t = new GameObject(name).transform;
        t.SetParent(root, false);
        return t;
    }

    static float AngleDiff(float a, float b) => Mathf.Abs(Mathf.DeltaAngle(a, b));

    // ---------------------------------------------------------------- entry
    public static string Go()
    {
        AssetDatabase.DeleteAsset(Dst);
        AssetDatabase.CopyAsset(Src, Dst);
        EditorSceneManager.OpenScene(Dst, OpenSceneMode.Single);

        ChooseRiver();

        GameObject rootGo = GameObject.Find("Level1");
        rootGo.name = "World";
        Transform root = rootGo.transform;
        foreach (string n in new[] { "Jungle", "River", "Props", "Towers", "Hill", "Palms", "Rocks", "BackgroundTowers" })
        {
            var t = root.Find(n);
            if (t != null) Object.DestroyImmediate(t.gameObject);
        }

        if (!AssetDatabase.IsValidFolder("Assets/_Scenes/Level1v2")) AssetDatabase.CreateFolder("Assets/_Scenes", "Level1v2");
        if (!AssetDatabase.IsValidFolder(MeshDir)) AssetDatabase.CreateFolder("Assets/_Scenes/Level1v2", "Meshes");

        BuildHill(root);
        List<Vector2> riverPts = BuildRiver(root);
        var ballPath = SamplePath();
        var towers = BuildTowers(root);
        var temples = BuildTemples(root, riverPts);
        BuildPalms(root, riverPts, ballPath, towers, temples);
        BuildRocks(root, riverPts);
        BuildCobbles(root);

        AddToBuildSettings();
        EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
        EditorSceneManager.SaveScene(EditorSceneManager.GetActiveScene());
        AssetDatabase.SaveAssets();
        return $"phase={phi} turns={turns} palms={root.Find("Palms").childCount}";
    }

    // ---------------------------------------------------------------- hill (river source)
    static void BuildHill(Transform root)
    {
        const int rings = 48, segs = 80;
        var v = new List<Vector3>(); var uv = new List<Vector2>(); var tris = new List<int>();
        Vector2 c = HillCenter;
        for (int i = 0; i <= rings; i++)
            for (int j = 0; j < segs; j++)
            {
                float rho = HillRadius * i / rings, a = j * Mathf.PI * 2f / segs;
                float x = c.x + Mathf.Cos(a) * rho, z = c.y + Mathf.Sin(a) * rho;
                v.Add(new Vector3(x, HillY(x, z) + 0.02f, z));
                uv.Add(new Vector2(x / 1200f + 0.5f, z / 1200f + 0.5f));   // same mapping as the ground plane
            }
        for (int i = 0; i < rings; i++)
            for (int j = 0; j < segs; j++)
            {
                int j2 = (j + 1) % segs;
                int a = i * segs + j, b = i * segs + j2, cc = (i + 1) * segs + j, d = (i + 1) * segs + j2;
                // up-facing winding
                if (i == 0) { tris.AddRange(new[] { a, d, cc }); }
                else { tris.AddRange(new[] { a, b, cc, b, d, cc }); }
            }
        var m = new Mesh { name = "SourceHill", indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
        m.SetVertices(v); m.SetUVs(0, uv); m.SetTriangles(tris, 0);
        m.RecalculateNormals(); m.RecalculateTangents(); m.RecalculateBounds();
        string path = MeshDir + "/SourceHill.asset";
        AssetDatabase.DeleteAsset(path);
        AssetDatabase.CreateAsset(m, path);

        var go = new GameObject("Hill");
        go.transform.SetParent(root, false);
        go.AddComponent<MeshFilter>().sharedMesh = AssetDatabase.LoadAssetAtPath<Mesh>(path);
        go.AddComponent<MeshRenderer>().sharedMaterial = Mat("Ground_Grass");
    }

    // ---------------------------------------------------------------- river (spline)
    static List<Vector2> BuildRiver(Transform root)
    {
        var go = new GameObject("River");
        go.transform.SetParent(root, false);
        var container = go.AddComponent<SplineContainer>();
        while (container.Splines.Count > 0) container.RemoveSplineAt(0);

        var spline = new Spline();
        int knots = 62;
        for (int i = 0; i <= knots; i++)
        {
            // denser knots on the steep part at the source
            float u = i / (float)knots;
            float s = u < 0.25f ? (u / 0.25f) * 0.2f : 0.2f + (u - 0.25f) / 0.75f * 0.8f;
            Vector2 p = RiverXZ(s, phi, turns);
            spline.Add(new BezierKnot(new float3(p.x, HillY(p.x, p.y) + 0.15f, p.y)), TangentMode.AutoSmooth);
        }
        container.AddSpline(spline);

        var river = go.AddComponent<RiverSpline>();
        var so = new SerializedObject(river);
        so.FindProperty("waterMaterial").objectReferenceValue = Mat("River");
        so.FindProperty("bankMaterial").objectReferenceValue = Mat("RiverBank");
        so.ApplyModifiedProperties();
        river.Rebuild();
        return RiverPolyline(phi, turns, 500);
    }

    // ---------------------------------------------------------------- ball path (already copied from level 1)
    static List<Vector2> SamplePath()
    {
        var res = new List<Vector2>();
        var container = Object.FindAnyObjectByType<SplineContainer>(FindObjectsInactive.Include);
        foreach (var c in Object.FindObjectsByType<SplineContainer>(FindObjectsInactive.Include))
            if (c.name == "BallPath") container = c;
        for (int i = 0; i <= 400; i++)
        {
            Vector3 p = container.EvaluatePosition(0, i / 400f);
            res.Add(new Vector2(p.x, p.z));
        }
        return res;
    }

    // ---------------------------------------------------------------- towers
    static List<Vector2> BuildTowers(Transform root)
    {
        var all = new List<Vector2>();
        var mesh = AssetDatabase.LoadAssetAtPath<Mesh>("Assets/_Scenes/Level1/Meshes/Inca_Tower.asset");
        var mats = new[] { Mat("Stone"), Mat("StoneDark") };
        var lap = Group(root, "Towers");
        foreach (float a in TowerAngle)
        {
            Vector2 p = Dir(a) * TowerRadius;
            Vector2 tan = new Vector2(-Mathf.Sin(a * Mathf.Deg2Rad), Mathf.Cos(a * Mathf.Deg2Rad));
            MakeTower(lap, mesh, mats, new Vector3(p.x, 0f, p.y), Mathf.Atan2(tan.x, tan.y) * Mathf.Rad2Deg, 1f);
            all.Add(p);
        }

        // background towers, away from the hill
        var bg = Group(root, "BackgroundTowers");
        var rng = new System.Random(11);
        int placed = 0;
        for (int k = 0; k < 40 && placed < 9; k++)
        {
            float a = k * 360f / 40f + 4f;
            if (AngleDiff(a, phi) < 40f) continue;
            if (k % 4 != 0 && k % 4 != 2) continue;
            float r = 70f + (float)rng.NextDouble() * 22f;
            Vector2 p = Dir(a) * r;
            float scale = 1.15f + (float)rng.NextDouble() * 0.35f;
            MakeTower(bg, mesh, mats, new Vector3(p.x, 0f, p.y), a + 90f + (float)rng.NextDouble() * 40f, scale);
            all.Add(p);
            placed++;
        }
        return all;
    }

    static void MakeTower(Transform parent, Mesh mesh, Material[] mats, Vector3 pos, float yaw, float scale)
    {
        var g = new GameObject("Tower");
        g.transform.SetParent(parent, false);
        g.transform.SetPositionAndRotation(pos, Quaternion.Euler(0f, yaw, 0f));
        g.transform.localScale = Vector3.one * scale;
        g.AddComponent<MeshFilter>().sharedMesh = mesh;
        g.AddComponent<MeshRenderer>().sharedMaterials = mats;
    }

    // ---------------------------------------------------------------- temples: entry stays, the rest sit in the gaps between river arms
    static List<Vector2> BuildTemples(Transform root, List<Vector2> river)
    {
        var placed = new List<Vector2> { new Vector2(0f, 27f) };
        Transform parent = root.Find("Temples");
        for (int k = 1; k <= 5; k++)
        {
            Transform t = parent.Find("Temple_" + k);
            if (t == null) continue;
            float a = 90f + 60f * k;
            if (AngleDiff(a, phi) < 35f) { Object.DestroyImmediate(t.gameObject); continue; }

            float bestR = 27f, bestScore = float.MinValue;
            for (float r = 24f; r <= 44f; r += 0.5f)
            {
                Vector2 p = Dir(a) * r;
                float score = MinDist(river, p);
                foreach (var o in placed) if ((o - p).magnitude < 16f) score -= 100f;
                if ((p - HillCenter).magnitude < HillRadius + 6f) score -= 100f;
                foreach (float ta in TowerAngle) if ((Dir(ta) * TowerRadius - p).magnitude < 14f) score -= 100f;
                if (score > bestScore) { bestScore = score; bestR = r; }
            }
            Vector2 pos = Dir(a) * bestR;
            t.position = new Vector3(pos.x, 0f, pos.y);
            t.rotation = Quaternion.LookRotation(new Vector3(-pos.x, 0f, -pos.y), Vector3.up);
            placed.Add(pos);
        }
        return placed;
    }

    // ---------------------------------------------------------------- palms
    static void BuildPalms(Transform root, List<Vector2> river, List<Vector2> path, List<Vector2> towers, List<Vector2> temples)
    {
        var parent = Group(root, "Palms");
        var rng = new System.Random(7);
        int placed = 0, tries = 0;
        while (placed < 230 && tries++ < 20000)
        {
            float t = (float)rng.NextDouble();
            float r = 9f + t * t * 120f;
            float a = (float)(rng.NextDouble() * 360.0);
            Vector2 p = Dir(a) * r;

            if ((p - HillCenter).magnitude < HillRadius + 1f) continue;
            if (MinDist(river, p) < RiverHalf * 1.9f + 3.5f) continue;
            if (MinDist(path, p) < 3.5f) continue;
            bool bad = false;
            foreach (var q in towers) if ((q - p).magnitude < 8f) { bad = true; break; }
            if (bad) continue;
            foreach (var q in temples) if ((q - p).magnitude < 11f) { bad = true; break; }
            if (bad) continue;

            float scale = 0.38f + (float)rng.NextDouble() * 0.26f;
            Glb(PalmGlb, parent, new Vector3(p.x, 0f, p.y), (float)rng.NextDouble() * 360f, scale, "Palm");
            placed++;
        }
    }

    // ---------------------------------------------------------------- rocks: spring cave + banks + hill
    static void BuildRocks(Transform root, List<Vector2> river)
    {
        var parent = Group(root, "Rocks");
        var rng = new System.Random(21);

        // stone mouth where the river leaves the hill
        Vector2 spring = RiverXZ(0f, phi, turns);
        Vector2 outward = Dir(phi);
        Vector2 side = new Vector2(-outward.y, outward.x);
        for (int i = 0; i < 9; i++)
        {
            float k = i / 8f;
            float lateral = Mathf.Lerp(-3.2f, 3.2f, k);
            float back = 1.2f + Mathf.Abs(lateral) * 0.25f + (float)rng.NextDouble() * 0.8f;
            Vector2 p = spring + outward * back + side * lateral;
            float s = 2.4f + (float)rng.NextDouble() * 1.6f;
            Glb(RockGlb, parent, new Vector3(p.x, HillY(p.x, p.y) - 0.3f, p.y), (float)rng.NextDouble() * 360f, s, "SpringRock");
        }
        Vector2 top = spring + outward * 2.5f;
        Glb(RockGlb, parent, new Vector3(top.x, HillY(top.x, top.y) + 1.2f, top.y), 30f, 4.4f, "SpringRock");

        // rocks beside the water
        for (int i = 6; i < river.Count - 6; i += 3)
        {
            if (rng.NextDouble() > 0.45) continue;
            Vector2 c = river[i];
            Vector2 tan = (river[i + 1] - river[i - 1]).normalized;
            Vector2 n = new Vector2(-tan.y, tan.x);
            float off = (rng.NextDouble() < 0.5 ? -1f : 1f) * (RiverHalf * 1.2f + 0.7f + (float)rng.NextDouble() * 2.2f);
            Vector2 p = c + n * off;
            if (p.magnitude < 6f) continue;
            float s = 0.5f + (float)rng.NextDouble() * 0.9f;
            Glb(RockGlb, parent, new Vector3(p.x, HillY(p.x, p.y) - 0.1f, p.y), (float)rng.NextDouble() * 360f, s, "Rock");
        }

        // a few boulders on the hillside
        for (int i = 0; i < 14; i++)
        {
            float a = (float)(rng.NextDouble() * Mathf.PI * 2.0), d = 6f + (float)rng.NextDouble() * (HillRadius - 9f);
            Vector2 p = HillCenter + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * d;
            if (MinDist(river, p) < 5f) continue;
            float s = 1.2f + (float)rng.NextDouble() * 2.2f;
            Glb(RockGlb, parent, new Vector3(p.x, HillY(p.x, p.y) - 0.2f, p.y), (float)rng.NextDouble() * 360f, s, "Boulder");
        }
    }

    // ---------------------------------------------------------------- cobblestones around the player platform
    static void BuildCobbles(Transform root)
    {
        var parent = Group(root, "Cobbles");
        const int count = 16;
        for (int i = 0; i < count; i++)
        {
            float a = i * 360f / count;
            Vector2 p = Dir(a) * 3.1f;
            Glb(CobbleGlb, parent, new Vector3(p.x, 0.05f, p.y), -a + 90f, 1f, "Cobble");
        }
    }

    static void AddToBuildSettings()
    {
        var list = new List<EditorBuildSettingsScene>(EditorBuildSettings.scenes);
        foreach (var s in list) if (s.path == Dst) return;
        list.Add(new EditorBuildSettingsScene(Dst, true));
        EditorBuildSettings.scenes = list.ToArray();
    }
}
