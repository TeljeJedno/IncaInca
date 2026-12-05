using System.Collections.Generic;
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
/// Rebuilds the world of GameScene1: spiral river (editable spline) that springs from a hill, a ball path that
/// follows the river 10 m inside it and passes THROUGH gate temples / towers, background temples and Queen Palms,
/// and a pond with a lily pad in the centre for the player. Re-runnable. Entry: BuildLevel1Remake.Go
/// </summary>
public static class BuildLevel1Remake
{
    const string ScenePath = "Assets/_Scenes/GameScene1.unity";
    const string Mats = "Assets/_Scenes/Level1/Materials/";
    const string MeshDir = "Assets/_Scenes/Level1/Meshes/";
    const string PalmGlb = "Assets/models/Queen Palm Tree by Poly by Google - ficLBIjGliK.glb";
    const string RockGlb = "Assets/models/Rock1.glb";
    const string CobbleGlb = "Assets/models/Cobblestone1.glb";

    // ---- layout (polar around the player at the origin; angle in degrees, x = cos, z = sin)
    const float PhiB = 90f;            // entry temple angle (straight ahead of the player)
    const int MainCount = 7;           // main temples in a ring around the river
    const float RingR = 36f;           // radius of that ring (path lap goes through the temples)
    const float SpiralR0 = 30f;        // river / path spiral start radius (inside the ring)
    const float RiverEndR = 6.2f;
    const float PathEndR = 3f;
    const float SpiralTurns = 2f;      // river turns around the player
    const float SpiralPitch = (SpiralR0 - RiverEndR) / SpiralTurns;
    const float PondR = 8f;
    const float LapH = 4.5f, EndH = 1.1f;
    const float RiverHalf = 0.75f;
    const float HillR = 40f, HillH = 22f, HillDist = 100f;
    static readonly float ThetaG = PhiB - 360f / (2f * MainCount);   // gap between two temples where the river enters
    static readonly float SpiralStart = ThetaG + 18f;                // angle where the spiral proper begins
    static readonly float SpringR = HillDist - 7f;

    static Vector2 Dir(float deg) => new Vector2(Mathf.Cos(deg * Mathf.Deg2Rad), Mathf.Sin(deg * Mathf.Deg2Rad));
    static float EndAngleDeg => SpiralStart + 360f * SpiralTurns;
    static Vector2 HillC => Dir(ThetaG) * HillDist;
    static float SpiralRadius(float deg) => SpiralR0 - SpiralPitch * (deg - SpiralStart) / 360f;

    static float HillY(float x, float z)
    {
        float d = (new Vector2(x, z) - HillC).magnitude / HillR;
        if (d >= 1f) return 0f;
        float bell = Mathf.Pow(0.5f + 0.5f * Mathf.Cos(Mathf.PI * d), 1.3f);
        float n = 1f + 0.10f * Mathf.Sin(x * 0.19f + 1.3f) * Mathf.Cos(z * 0.23f) + 0.06f * Mathf.Sin(x * 0.41f) * Mathf.Sin(z * 0.37f);
        return HillH * bell * n;
    }

    // ------------------------------------------------------------------ river centre line (xz)
    // hill spring -> straight through the gap between two temples -> bend -> spiral (2 turns) -> pond
    static List<Vector2> RiverLine(float step, float hillStep = -1f)
    {
        var pts = new List<Vector2>();
        float rs = hillStep > 0f ? hillStep : 3f;
        for (float r = SpringR; r > 35f; r -= (r > 60f ? rs : 6f)) pts.Add(Dir(ThetaG) * r);
        pts.Add(Dir(ThetaG + 2f) * 33.4f);
        pts.Add(Dir(ThetaG + 8f) * 31.6f);
        float end = SpiralStart + 360f * SpiralTurns;
        for (float a = SpiralStart; a < end; a += step) pts.Add(Dir(a) * SpiralRadius(a));
        pts.Add(Dir(end) * RiverEndR);
        return pts;
    }

    // ------------------------------------------------------------------ ball path (xz + arc length)
    // lap through the temples on the ring, a bend past the gap, then along the river (over it) to the player
    class PathPt { public Vector2 p; public float arc; public Vector2 tan; }
    static List<PathPt> BuildPathPoints(out float total, out float blendEndArc)
    {
        var list = new List<PathPt>();
        float blendStart = ThetaG + 360f - 16f, blendEnd = SpiralStart + 360f;
        float endAngle = blendEnd + 360f * (SpiralR0 - PathEndR) / SpiralPitch;
        float arc = 0f; Vector2 prev = Vector2.zero; blendEndArc = 0f;
        bool blendDone = false;
        for (float a = PhiB; a <= endAngle + 0.001f; a += 0.5f)
        {
            float r;
            if (a < blendStart) r = RingR;
            else if (a < blendEnd) r = Mathf.Lerp(RingR, SpiralR0, Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(blendStart, blendEnd, a)));
            else r = SpiralR0 - SpiralPitch * (a - blendEnd) / 360f;
            Vector2 p = Dir(a) * r;
            if (list.Count > 0) arc += (p - prev).magnitude;
            if (!blendDone && a >= blendEnd) { blendDone = true; blendEndArc = arc; }
            list.Add(new PathPt { p = p, arc = arc });
            prev = p;
        }
        for (int i = 0; i < list.Count; i++)
        {
            Vector2 a = list[Mathf.Max(0, i - 1)].p, b = list[Mathf.Min(list.Count - 1, i + 1)].p;
            list[i].tan = (b - a).normalized;
        }
        total = arc;
        return list;
    }

    static PathPt PathAt(List<PathPt> pts, float arc)
    {
        for (int i = 1; i < pts.Count; i++)
            if (pts[i].arc >= arc)
            {
                float t = Mathf.InverseLerp(pts[i - 1].arc, pts[i].arc, arc);
                return new PathPt { p = Vector2.Lerp(pts[i - 1].p, pts[i].p, t), arc = arc, tan = Vector2.Lerp(pts[i - 1].tan, pts[i].tan, t).normalized };
            }
        return pts[pts.Count - 1];
    }
    static float MinDist(List<Vector2> pts, Vector2 p)
    {
        float best = float.MaxValue;
        foreach (var q in pts) best = Mathf.Min(best, (q - p).magnitude);
        return best;
    }

    // ------------------------------------------------------------------ entry
    public static string Go()
    {
        EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
        GameObject rootGo = GameObject.Find("Level1");
        Transform root = rootGo.transform;
        foreach (string n in new[] { "Temples", "Towers", "Jungle", "River", "Props", "PlayerPlatform", "PlayerPlatformRim", "Plaza", "PlazaRim", "Hill", "Palms", "Rocks", "Decor", "Pond", "Structures" })
        {
            Transform t = root.Find(n);
            while (t != null) { Object.DestroyImmediate(t.gameObject); t = root.Find(n); }
        }

        var river2 = RiverLine(1f);

        BuildGround(root);
        BuildHill(root);
        BuildRiver(root);
        float total, blendEnd;
        var path = BuildPathPoints(out total, out blendEnd);
        var main = BuildStructures(root);
        BuildPathSpline(path, total, blendEnd);
        BuildPond(root);
        var decor = BuildDecor(root, river2);
        BuildPalms(root, river2, main, decor, path);        BuildRocks(root, river2);
        PlacePlayer();
        Atmosphere(root);

        EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
        EditorSceneManager.SaveScene(EditorSceneManager.GetActiveScene());
        AssetDatabase.SaveAssets();
        return $"pathLength={total:F0} main={main.Count} decor={decor.Count} palms={root.Find("Palms").childCount}";
    }

    // ------------------------------------------------------------------ small helpers
    static Material Mat(string n) => AssetDatabase.LoadAssetAtPath<Material>(Mats + n + ".mat");

    static Material PadMat()
    {
        string path = Mats + "LilyPad.mat";
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (m == null) { m = new Material(Shader.Find("HDRP/Lit")); AssetDatabase.CreateAsset(m, path); }
        m.SetColor("_BaseColor", new Color(0.28f, 0.62f, 0.24f));
        m.SetFloat("_Smoothness", 0.5f);
        HDMaterial.ValidateMaterial(m);
        EditorUtility.SetDirty(m);
        return m;
    }

    static Material LotusMat()
    {
        string path = Mats + "Lotus.mat";
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (m == null) { m = new Material(Shader.Find("HDRP/Lit")); AssetDatabase.CreateAsset(m, path); }
        m.SetColor("_BaseColor", new Color(0.95f, 0.42f, 0.62f));
        m.SetFloat("_Smoothness", 0.35f);
        HDMaterial.ValidateMaterial(m);
        EditorUtility.SetDirty(m);
        return m;
    }

    static Transform Group(Transform root, string name)
    {
        var t = new GameObject(name).transform;
        t.SetParent(root, false);
        return t;
    }

    static GameObject Glb(string path, Transform parent, Vector3 pos, float yaw, float scale, string name, bool collider = true)
    {
        var src = AssetDatabase.LoadAssetAtPath<GameObject>(path);
        var g = (GameObject)PrefabUtility.InstantiatePrefab(src, parent);
        g.name = name;
        g.transform.SetPositionAndRotation(pos, Quaternion.Euler(0f, yaw, 0f));
        g.transform.localScale = Vector3.one * scale;
        if (collider)
        {
            var mf = g.GetComponentInChildren<MeshFilter>();
            if (mf != null && mf.GetComponent<Collider>() == null) mf.gameObject.AddComponent<MeshCollider>().sharedMesh = mf.sharedMesh;
        }
        return g;
    }

    static GameObject MeshObj(string name, Mesh mesh, Material[] mats, Transform parent, Vector3 pos, float yaw, float scale, bool collider = true)
    {
        var g = new GameObject(name);
        g.transform.SetParent(parent, false);
        g.transform.SetPositionAndRotation(pos, Quaternion.Euler(0f, yaw, 0f));
        g.transform.localScale = Vector3.one * scale;
        g.AddComponent<MeshFilter>().sharedMesh = mesh;
        g.AddComponent<MeshRenderer>().sharedMaterials = mats;
        if (collider) g.AddComponent<MeshCollider>().sharedMesh = mesh;
        return g;
    }

    static Mesh SaveMesh(Mesh m, string file)
    {
        string path = MeshDir + file + ".asset";
        AssetDatabase.DeleteAsset(path);
        AssetDatabase.CreateAsset(m, path);
        return AssetDatabase.LoadAssetAtPath<Mesh>(path);
    }

    static void QuadUp(List<int> tris, List<Vector3> v, int a, int b, int c, int d)
    {
        Vector3 n = Vector3.Cross(v[c] - v[a], v[b] - v[a]);
        if (n.y >= 0f) { tris.Add(a); tris.Add(c); tris.Add(b); tris.Add(b); tris.Add(c); tris.Add(d); }
        else { tris.Add(a); tris.Add(b); tris.Add(c); tris.Add(b); tris.Add(d); tris.Add(c); }
    }

    // ------------------------------------------------------------------ ground
    static void BuildGround(Transform root)
    {
        Prim("PlazaRim", root, new Vector3(0f, 0.012f, 0f), 119f, Mat("Plaza_Rim"));
        Prim("Plaza", root, new Vector3(0f, 0.02f, 0f), 112f, Mat("Ground_Sand"));
    }

    static void Prim(string name, Transform parent, Vector3 pos, float diameter, Material m)
    {
        var g = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        g.name = name;
        g.transform.SetParent(parent, false);
        g.transform.localPosition = pos;
        g.transform.localScale = new Vector3(diameter, 0.01f, diameter);
        g.GetComponent<MeshRenderer>().sharedMaterial = m;
    }

    // ------------------------------------------------------------------ hill
    static void BuildHill(Transform root)
    {
        const int rings = 56, segs = 96;
        var v = new List<Vector3>(); var uv = new List<Vector2>(); var tris = new List<int>();
        Vector2 c = HillC;
        for (int i = 0; i <= rings; i++)
            for (int j = 0; j < segs; j++)
            {
                float rho = HillR * i / rings, a = j * Mathf.PI * 2f / segs;
                float x = c.x + Mathf.Cos(a) * rho, z = c.y + Mathf.Sin(a) * rho;
                v.Add(new Vector3(x, HillY(x, z) + 0.02f, z));
                uv.Add(new Vector2(x / 1200f + 0.5f, z / 1200f + 0.5f));
            }
        for (int i = 0; i < rings; i++)
            for (int j = 0; j < segs; j++)
            {
                int j2 = (j + 1) % segs;
                QuadUp(tris, v, i * segs + j, i * segs + j2, (i + 1) * segs + j, (i + 1) * segs + j2);
            }
        var m = new Mesh { name = "SourceHill", indexFormat = IndexFormat.UInt32 };
        m.SetVertices(v); m.SetUVs(0, uv); m.SetTriangles(tris, 0);
        m.RecalculateNormals(); m.RecalculateTangents(); m.RecalculateBounds();
        m = SaveMesh(m, "SourceHill");
        MeshObj("Hill", m, new[] { Mat("Ground_Grass") }, root, Vector3.zero, 0f, 1f);
    }

    // ------------------------------------------------------------------ river
    static void BuildRiver(Transform root)
    {
        var go = new GameObject("River");
        go.transform.SetParent(root, false);
        var container = go.AddComponent<SplineContainer>();
        while (container.Splines.Count > 0) container.RemoveSplineAt(0);

        var spline = new Spline();
        var pts = RiverLine(12f, 2.5f);
        foreach (var p in pts)
            spline.Add(new BezierKnot(new float3(p.x, HillY(p.x, p.y) + 0.12f + Mathf.Min(0.4f, HillY(p.x, p.y) * 0.05f), p.y)), TangentMode.AutoSmooth);
        container.AddSpline(spline);

        var river = go.AddComponent<RiverSpline>();
        var so = new SerializedObject(river);
        so.FindProperty("waterMaterial").objectReferenceValue = Mat("River");
        so.FindProperty("bankMaterial").objectReferenceValue = Mat("RiverBank");
        so.FindProperty("width").floatValue = 1.5f;
        so.ApplyModifiedProperties();
        river.Rebuild();
    }

    // ------------------------------------------------------------------ meshes for temples / towers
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
                Vector3[] c = { nrm * 0.5f - u * 0.5f - w * 0.5f, nrm * 0.5f + u * 0.5f - w * 0.5f, nrm * 0.5f + u * 0.5f + w * 0.5f, nrm * 0.5f - u * 0.5f + w * 0.5f };
                int b = v.Count;
                for (int i = 0; i < 4; i++) { v.Add(center + rot * Vector3.Scale(c[i], size)); n.Add(rot * nrm); }
                uv.Add(new Vector2(0, 0)); uv.Add(new Vector2(1, 0)); uv.Add(new Vector2(1, 1)); uv.Add(new Vector2(0, 1));
                bool ccw = Vector3.Dot(Vector3.Cross(v[b + 1] - v[b], v[b + 2] - v[b]), rot * nrm) > 0f;
                if (ccw) tris[sub].AddRange(new[] { b, b + 1, b + 2, b, b + 2, b + 3 });
                else tris[sub].AddRange(new[] { b, b + 2, b + 1, b, b + 3, b + 2 });
            }
        }
        public Mesh ToMesh(string name)
        {
            var m = new Mesh { name = name, indexFormat = IndexFormat.UInt32 };
            m.SetVertices(v); m.SetNormals(n); m.SetUVs(0, uv);
            m.subMeshCount = tris.Length;
            for (int i = 0; i < tris.Length; i++) m.SetTriangles(tris[i], i);
            m.RecalculateBounds(); m.RecalculateTangents();
            return SaveMesh(m, name);
        }
    }

    // temple whose middle tier has a doorway on BOTH sides (local +-Z) at path height: the ball path runs through it
    static Mesh MakeGateTemple()
    {
        var mb = new MB(2);
        float[] widths = { 10f, 7.5f, 5f };
        const float tier = 2.5f;
        for (int i = 0; i < 3; i++)
        {
            float w = widths[i];
            mb.Box(new Vector3(0f, tier * i + tier * 0.5f, 0f), Quaternion.identity, new Vector3(w, tier, w), 0);
            mb.Box(new Vector3(0f, tier * (i + 1) - 0.12f, 0f), Quaternion.identity, new Vector3(w + 0.5f, 0.24f, w + 0.5f), 1);
            for (int side = 0; side < 4; side++)
            {
                Quaternion q = Quaternion.Euler(0f, side * 90f, 0f);
                foreach (float off in new[] { -w * 0.27f, w * 0.27f })
                    mb.Box(q * new Vector3(off, tier * i + tier * 0.5f, w * 0.5f), q, new Vector3(w * 0.12f + 0.3f, tier * 0.5f, 0.16f), 1);
            }
        }
        foreach (var sx in new[] { -1f, 1f })
            foreach (var sz in new[] { -1f, 1f })
                mb.Box(new Vector3(sx * 4.75f, 1.45f, sz * 4.75f), Quaternion.identity, new Vector3(0.7f, 2.9f, 0.7f), 1);
        mb.Box(new Vector3(0f, tier * 3f + 0.9f, 0f), Quaternion.identity, new Vector3(2.6f, 1.8f, 2.6f), 0);
        mb.Box(new Vector3(0f, tier * 3f + 2.0f, 0f), Quaternion.identity, new Vector3(3.6f, 0.4f, 3.6f), 1);
        mb.Box(new Vector3(0f, tier * 3f + 2.35f, 0f), Quaternion.identity, new Vector3(2.4f, 0.3f, 2.4f), 0);
        foreach (float s in new[] { -1f, 1f })
        {
            float z = s * widths[1] * 0.5f;
            mb.Box(new Vector3(0f, LapH - 0.15f, z), Quaternion.identity, new Vector3(2.4f, 2.7f, 0.5f), 1);
            mb.Box(new Vector3(-1.45f, LapH - 0.15f, z + s * 0.1f), Quaternion.identity, new Vector3(0.5f, 3.1f, 0.6f), 0);
            mb.Box(new Vector3(1.45f, LapH - 0.15f, z + s * 0.1f), Quaternion.identity, new Vector3(0.5f, 3.1f, 0.6f), 0);
            mb.Box(new Vector3(0f, LapH + 1.5f, z + s * 0.1f), Quaternion.identity, new Vector3(3.4f, 0.5f, 0.6f), 0);
        }
        return mb.ToMesh("Temple_Gate");
    }

    // ------------------------------------------------------------------ main temples: a ring around the river, the path runs through them
    static List<Vector2> BuildStructures(Transform root)
    {
        var parent = Group(root, "Structures");
        var list = new List<Vector2>();
        Mesh gate = MakeGateTemple();
        var mats = new[] { Mat("Stone"), Mat("StoneDark") };
        for (int k = 0; k < MainCount; k++)
        {
            float a = PhiB + k * 360f / MainCount;
            Vector2 p = Dir(a) * RingR;
            Vector2 tan = new Vector2(-Mathf.Sin(a * Mathf.Deg2Rad), Mathf.Cos(a * Mathf.Deg2Rad));   // travel direction (counter-clockwise)
            MeshObj(k == 0 ? "Temple_Entry" : "Temple_" + k, gate, mats, parent, new Vector3(p.x, 0f, p.y), Mathf.Atan2(tan.x, tan.y) * Mathf.Rad2Deg, 1f);
            list.Add(p);

            if (k == 0)
            {
                var l = new GameObject("DoorLight");
                l.transform.SetParent(parent, false);
                l.transform.position = new Vector3(p.x + tan.x * 4.4f, LapH, p.y + tan.y * 4.4f);
                var hd = l.AddComponent<HDAdditionalLightData>();
                var light = l.GetComponent<Light>();
                light.type = LightType.Point; light.color = new Color(1f, 0.6f, 0.25f); light.range = 14f; light.shadows = LightShadows.None;
                hd.SetIntensity(9000f, LightUnit.Lumen);
                l.AddComponent<TorchFlicker>();
            }
        }
        return list;
    }

    // ------------------------------------------------------------------ ball path spline
    static void BuildPathSpline(List<PathPt> path, float total, float blendEndArc)
    {
        var container = Object.FindAnyObjectByType<SplineContainer>();
        foreach (var c in Object.FindObjectsByType<SplineContainer>(FindObjectsInactive.Include))
            if (c.name == "BallPath") container = c;
        container.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
        while (container.Splines.Count > 0) container.RemoveSplineAt(0);

        var spline = new Spline();
        for (float arc = 0f; arc < total; arc += 4f)
            spline.Add(new BezierKnot((float3)PathVec(path, arc, total, blendEndArc)), TangentMode.AutoSmooth);
        spline.Add(new BezierKnot((float3)PathVec(path, total, total, blendEndArc)), TangentMode.AutoSmooth);
        container.AddSpline(spline);
        EditorUtility.SetDirty(container);

        var manager = Object.FindAnyObjectByType<TargetManagement>();
        var so = new SerializedObject(manager);
        so.FindProperty("splineContainer").objectReferenceValue = container;
        so.FindProperty("splineIndex").intValue = 0;
        so.ApplyModifiedProperties();
    }

    static Vector3 PathVec(List<PathPt> path, float arc, float total, float blendEndArc)
    {
        PathPt p = PathAt(path, arc);
        float descend = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(blendEndArc, total, arc));
        float h = Mathf.Lerp(LapH, EndH, descend) + 0.25f * Mathf.Sin(arc * 0.09f) * Mathf.Clamp01((arc - blendEndArc) / 20f) * (1f - descend);
        return new Vector3(p.p.x, h, p.p.y);
    }
    // ------------------------------------------------------------------ pond + lily pad
    static void BuildPond(Transform root)
    {
        var parent = Group(root, "Pond");
        const int segs = 64;

        // water disc
        var wv = new List<Vector3>(); var wuv = new List<Vector2>(); var wt = new List<int>();
        wv.Add(new Vector3(0f, 0.1f, 0f)); wuv.Add(Vector2.zero);
        for (int j = 0; j < segs; j++)
        {
            float a = j * Mathf.PI * 2f / segs;
            wv.Add(new Vector3(Mathf.Cos(a) * PondR, 0.1f, Mathf.Sin(a) * PondR));
            wuv.Add(new Vector2(Mathf.Cos(a) * PondR / 6f, Mathf.Sin(a) * PondR / 6f));
        }
        for (int j = 0; j < segs; j++) { int a = 1 + j, b = 1 + (j + 1) % segs; wt.AddRange(new[] { 0, b, a }); }
        var water = new Mesh { name = "PondWater", indexFormat = IndexFormat.UInt32 };
        water.SetVertices(wv); water.SetUVs(0, wuv); water.SetTriangles(wt, 0);
        water.RecalculateNormals(); water.RecalculateTangents(); water.RecalculateBounds();
        water = SaveMesh(water, "PondWater");
        // fix winding if needed (normal must point up)
        if (water.normals[0].y < 0f) { var t = water.triangles; for (int i = 0; i < t.Length; i += 3) { int x = t[i + 1]; t[i + 1] = t[i + 2]; t[i + 2] = x; } water.triangles = t; water.RecalculateNormals(); water.RecalculateTangents(); EditorUtility.SetDirty(water); }
        var wgo = MeshObj("PondWater", water, new[] { Mat("River") }, parent, Vector3.zero, 0f, 1f, false);
        wgo.GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;
        wgo.AddComponent<MeshCollider>().sharedMesh = water;
        wgo.AddComponent<RiverFlow>();

        // bank ring
        float[] radius = { PondR - 0.1f, PondR + 0.4f, PondR + 1.6f, PondR + 3.6f };
        float[] height = { 0.07f, 0.17f, 0.14f, 0.025f };
        var bv = new List<Vector3>(); var buv = new List<Vector2>(); var bt = new List<int>();
        for (int k = 0; k < radius.Length; k++)
            for (int j = 0; j <= segs; j++)
            {
                float a = j * Mathf.PI * 2f / segs;
                float ad = Mathf.Abs(Mathf.DeltaAngle(a * Mathf.Rad2Deg, EndAngleDeg)); float open = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(10f, 26f, ad)); bv.Add(new Vector3(Mathf.Cos(a) * radius[k], Mathf.Lerp(0.02f, height[k], open), Mathf.Sin(a) * radius[k]));
                buv.Add(new Vector2(k / 3f, j / (float)segs * 6f));
            }
        for (int k = 0; k < radius.Length - 1; k++)
            for (int j = 0; j < segs; j++)
            {
                int a = k * (segs + 1) + j;
                QuadUp(bt, bv, a, a + 1, a + segs + 1, a + segs + 2);
            }
        var banks = new Mesh { name = "PondBanks", indexFormat = IndexFormat.UInt32 };
        banks.SetVertices(bv); banks.SetUVs(0, buv); banks.SetTriangles(bt, 0);
        banks.RecalculateNormals(); banks.RecalculateTangents(); banks.RecalculateBounds();
        banks = SaveMesh(banks, "PondBanks");
        MeshObj("PondBanks", banks, new[] { Mat("RiverBank") }, parent, Vector3.zero, 0f, 1f);

        // lily pads (player stands on the big one)
        Mesh pad = MakePad();
        var leaf = PadMat();
        MeshObj("LilyPad_Player", pad, new[] { leaf }, parent, Vector3.zero, 20f, 1f);
        var rng = new System.Random(5);
        var lotus = LotusMat();
        var sph = Resources.GetBuiltinResource<Mesh>("Sphere.fbx");
        for (int i = 0; i < 9; i++)
        {
            float a = (float)(rng.NextDouble() * Mathf.PI * 2.0), r = 3.6f + (float)rng.NextDouble() * (PondR - 5.2f);
            float s = 0.35f + (float)rng.NextDouble() * 0.4f;
            Vector3 pos = new Vector3(Mathf.Cos(a) * r, 0f, Mathf.Sin(a) * r);
            MeshObj("LilyPad", pad, new[] { leaf }, parent, pos, (float)rng.NextDouble() * 360f, s, false);
            if (i % 3 == 0)
                MeshObj("Lotus", sph, new[] { lotus }, parent, pos + new Vector3(0.1f, 0.2f, 0.05f) * s, 0f, 0.45f * s + 0.12f, false).transform.localScale = new Vector3(0.16f, 0.1f, 0.16f) * (s + 0.5f);
        }
    }

    static Mesh MakePad()
    {
        const int segs = 40;
        const float r = 2.4f;
        var v = new List<Vector3>(); var uv = new List<Vector2>(); var t = new List<int>();
        v.Add(new Vector3(0f, 0.17f, 0f)); uv.Add(new Vector2(0.5f, 0.5f));
        float start = 25f, end = 335f;    // 50 degree notch
        for (int j = 0; j <= segs; j++)
        {
            float a = Mathf.Lerp(start, end, j / (float)segs) * Mathf.Deg2Rad;
            v.Add(new Vector3(Mathf.Cos(a) * r, 0.2f, Mathf.Sin(a) * r));
            uv.Add(new Vector2(Mathf.Cos(a) * 0.5f + 0.5f, Mathf.Sin(a) * 0.5f + 0.5f));
        }
        for (int j = 0; j < segs; j++) t.AddRange(new[] { 0, 2 + j, 1 + j });
        var m = new Mesh { name = "LilyPad" };
        m.SetVertices(v); m.SetUVs(0, uv); m.SetTriangles(t, 0);
        m.RecalculateNormals(); m.RecalculateTangents(); m.RecalculateBounds();
        if (m.normals[0].y < 0f) { var tr = m.triangles; for (int i = 0; i < tr.Length; i += 3) { int x = tr[i + 1]; tr[i + 1] = tr[i + 2]; tr[i + 2] = x; } m.triangles = tr; m.RecalculateNormals(); m.RecalculateTangents(); }
        return SaveMesh(m, "LilyPad");
    }

    static void PlacePlayer()
    {
        var p = Object.FindAnyObjectByType<PlayerScript>();
        p.transform.SetPositionAndRotation(new Vector3(0f, 1.63f, 0f), Quaternion.Euler(0f, 0f, 0f));
    }

    // ------------------------------------------------------------------ background temples / towers (behind the main ring)
    // tower of stacked floors; each floor shrinks or grows at random, so every variant looks different
    static Mesh MakeTowerVariant(int seed, float baseW)
    {
        var r = new System.Random(seed);
        var mb = new MB(2);
        int floors = 3 + r.Next(5);
        float w = baseW, y = 0f;
        for (int i = 0; i < floors; i++)
        {
            float h = 2.0f + (float)r.NextDouble() * 1.6f;
            if (i > 0) w = Mathf.Clamp(w * (0.7f + (float)r.NextDouble() * 0.47f), baseW * 0.55f, baseW * 1.15f);
            mb.Box(new Vector3(0f, y + h * 0.5f, 0f), Quaternion.identity, new Vector3(w, h, w), 0);
            mb.Box(new Vector3(0f, y + h - 0.1f, 0f), Quaternion.identity, new Vector3(w + 0.45f, 0.2f, w + 0.45f), 1);
            for (int side = 0; side < 4; side++)
            {
                Quaternion q = Quaternion.Euler(0f, side * 90f, 0f);
                mb.Box(q * new Vector3(0f, y + h * 0.55f, w * 0.5f), q, new Vector3(w * 0.28f, h * 0.38f, 0.14f), 1);
            }
            y += h;
        }
        mb.Box(new Vector3(0f, y + 0.5f, 0f), Quaternion.identity, new Vector3(w * 0.55f, 1f, w * 0.55f), 0);
        mb.Box(new Vector3(0f, y + 1.1f, 0f), Quaternion.identity, new Vector3(w * 0.75f, 0.25f, w * 0.75f), 1);
        return mb.ToMesh("Tower_V" + seed);
    }

    static List<Vector2> BuildDecor(Transform root, List<Vector2> river)
    {
        var parent = Group(root, "Decor");
        Mesh temple = AssetDatabase.LoadAssetAtPath<Mesh>(MeshDir + "Temple.asset");
        var towers = new Mesh[8]; for (int i = 0; i < towers.Length; i++) towers[i] = MakeTowerVariant(11 + i, 3.2f + (i % 4) * 0.7f);
        var mats = new[] { Mat("Stone"), Mat("StoneDark") };
        var rng = new System.Random(3);
        var placed = new List<Vector2>();

        System.Action<Vector2, bool> put = (p, isTower) =>
        {
            if ((p - HillC).magnitude < HillR + 16f) return;
            if (MinDist(river, p) < (isTower ? 8f : 16f)) return;
            foreach (var q in placed) if ((q - p).magnitude < (isTower ? 14f : 22f)) return;
            placed.Add(p);
            float yaw = Mathf.Atan2(-p.x, -p.y) * Mathf.Rad2Deg;   // face the centre
            if (isTower) MeshObj("BgTower", towers[rng.Next(towers.Length)], mats, parent, new Vector3(p.x, 0f, p.y), yaw + 90f * rng.Next(4), 0.9f + (float)rng.NextDouble() * 0.7f);
            else MeshObj("BgTemple", temple, mats, parent, new Vector3(p.x, 0f, p.y), yaw, 1.3f);
        };

        // first row: right behind each main temple
        for (int k = 0; k < MainCount; k++)
            put(Dir(PhiB + k * 360f / MainCount + (float)(rng.NextDouble() * 6 - 3)) * (68f + (float)rng.NextDouble() * 6f), false);
        // second row: between them, further out, with towers mixed in
        for (int k = 0; k < MainCount; k++)
            put(Dir(PhiB + (k + 0.5f) * 360f / MainCount) * (92f + (float)rng.NextDouble() * 12f), k % 2 == 1);
        // a few more scattered far away
        for (int i = 0; i < 40 && placed.Count < 22; i++)
            put(Dir((float)(rng.NextDouble() * 360.0)) * (110f + (float)rng.NextDouble() * 50f), rng.Next(3) == 0);

        // two towers flank the river where it runs in from the hill
        Vector2 rdir = Dir(ThetaG);
        Vector2 side = new Vector2(-rdir.y, rdir.x);
        foreach (float rr in new[] { 47f, 60f })
            for (int s = -1; s <= 1; s += 2)
            {
                Vector2 p = rdir * rr + side * (s * 3.9f);
                Mesh m = towers[rng.Next(towers.Length)];
                MeshObj("RiverTower", m, mats, parent, new Vector3(p.x, HillY(p.x, p.y) - 0.1f, p.y), Mathf.Atan2(-rdir.x, -rdir.y) * Mathf.Rad2Deg, 0.85f + (float)rng.NextDouble() * 0.5f);
                placed.Add(p);
            }
        // towers sprinkled over the map
        for (int i = 0; i < 300 && placed.Count < 70; i++)
        {
            float rr = 52f + (float)rng.NextDouble() * 100f;
            Vector2 p = Dir((float)(rng.NextDouble() * 360.0)) * rr;
            if ((p - HillC).magnitude < HillR + 6f) continue;
            if (MinDist(river, p) < 8f) continue;
            put(p, true);
        }
        return placed;
    }

    // ------------------------------------------------------------------ palms (dense forest behind the temples)
    static void BuildPalms(Transform root, List<Vector2> river, List<Vector2> main, List<Vector2> decor, List<PathPt> path)
    {
        var parent = Group(root, "Palms");
        var pathXZ = new List<Vector2>();
        foreach (var p in path) pathXZ.Add(p.p);

        var rng = new System.Random(7);
        int placed = 0, tries = 0;
        while (placed < 800 && tries++ < 120000)
        {
            float t = (float)rng.NextDouble();
            float r = 47f + Mathf.Pow(t, 0.8f) * 125f;
            float a = (float)(rng.NextDouble() * 360.0);
            Vector2 p = Dir(a) * r;

            float hd = (p - HillC).magnitude;
            if (hd < 9f) continue;
            if (hd < HillR && HillY(p.x, p.y) > 11f) continue;           // keep the hill top clean
            if (MinDist(river, p) < 5.5f) continue;
            if (r < 75f && MinDist(pathXZ, p) < 4.5f) continue;
            bool bad = false;
            foreach (var s in main) if ((s - p).magnitude < 9.5f) { bad = true; break; }
            if (bad) continue;
            foreach (var q in decor) if ((q - p).magnitude < 13f) { bad = true; break; }
            if (bad) continue;

            float scale = 0.38f + (float)rng.NextDouble() * 0.32f;
            Glb(PalmGlb, parent, new Vector3(p.x, HillY(p.x, p.y), p.y), (float)rng.NextDouble() * 360f, scale, "Palm", r < 85f);
            placed++;
        }
    }
    // ------------------------------------------------------------------ rocks: spring cave, river banks, hill, pond rim
    static void BuildRocks(Transform root, List<Vector2> river)
    {
        var parent = Group(root, "Rocks");
        var rng = new System.Random(21);

        // stone mouth around the spring
        Vector2 spring = Dir(ThetaG) * SpringR;
        Vector2 outward = Dir(ThetaG);                 // away from the player
        Vector2 side = new Vector2(-outward.y, outward.x);
        for (int i = 0; i < 11; i++)
        {
            float lateral = Mathf.Lerp(-4f, 4f, i / 10f);
            float back = 1.6f + Mathf.Abs(lateral) * 0.3f + (float)rng.NextDouble();
            Vector2 p = spring + outward * back + side * lateral;
            Glb(RockGlb, parent, new Vector3(p.x, HillY(p.x, p.y) - 0.3f, p.y), (float)rng.NextDouble() * 360f, 2.6f + (float)rng.NextDouble() * 1.8f, "SpringRock");
        }
        Vector2 top = spring + outward * 3f;
        Glb(RockGlb, parent, new Vector3(top.x, HillY(top.x, top.y) + 1.3f, top.y), 30f, 5f, "SpringRock");

        // boulders on the hill
        for (int i = 0; i < 26; i++)
        {
            float a = (float)(rng.NextDouble() * Mathf.PI * 2.0), d = 8f + (float)rng.NextDouble() * (HillR - 12f);
            Vector2 p = HillC + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * d;
            if (MinDist(river, p) < 5f) continue;
            Glb(RockGlb, parent, new Vector3(p.x, HillY(p.x, p.y) - 0.2f, p.y), (float)rng.NextDouble() * 360f, 1.3f + (float)rng.NextDouble() * 2.4f, "Boulder");
        }

        // rocks beside the water
        for (int i = 6; i < river.Count - 6; i += 4)
        {
            if (rng.NextDouble() > 0.45) continue;
            Vector2 tan = (river[i + 1] - river[i - 1]).normalized;
            Vector2 n = new Vector2(-tan.y, tan.x);
            float off = (rng.NextDouble() < 0.5 ? -1f : 1f) * (RiverHalf * 1.2f + 0.8f + (float)rng.NextDouble() * 1.8f);
            Vector2 p = river[i] + n * off;
            if (p.magnitude < PondR + 3f) continue;
            Glb(RockGlb, parent, new Vector3(p.x, HillY(p.x, p.y) - 0.1f, p.y), (float)rng.NextDouble() * 360f, 0.5f + (float)rng.NextDouble() * 0.8f, "Rock");
        }

        // cobblestones around the pond
        for (int i = 0; i < 26; i++)
        {
            float a = i * 360f / 26f;
            Vector2 p = Dir(a) * (PondR + 4.2f);
            if (MinDist(river, p) < 4f) continue;
            Glb(CobbleGlb, parent, new Vector3(p.x, 0.05f, p.y), -a + 90f, 1f, "Cobble");
        }
    }

    // ------------------------------------------------------------------ fog and light
    static void Atmosphere(Transform root)
    {
        var vol = root.Find("Level Volume").GetComponent<Volume>();
        var profile = vol.sharedProfile;
        if (profile.TryGet(out Fog fog))
        {
            fog.enabled.Override(true);
            fog.meanFreePath.Override(260f);
            fog.baseHeight.Override(0f);
            fog.maximumHeight.Override(55f);
            fog.enableVolumetricFog.Override(true);
            fog.albedo.Override(new Color(0.78f, 0.82f, 0.7f));
            fog.anisotropy.Override(0.55f);
            fog.depthExtent.Override(220f);
            EditorUtility.SetDirty(profile);
        }
    }
}
