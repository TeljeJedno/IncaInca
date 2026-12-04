using System.Collections.Generic;
using Unity.Mathematics;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Splines;

/// <summary>Builds Level 1 in the open scene: temples, palm trees, river and the open ball spline.</summary>
public static class BuildLevel1
{
    // Path layout (world units)
    const float PathRadius = 20f;     // radius of the high circular lap
    const float EntryRadius = 23.5f;  // the entry temple's doorway
    const float LapHeight = 4.5f;     // height of the first lap
    const float EndRadius = 3f;       // where the spiral ends (next to the player)
    const float EndHeight = 1.2f;     // height of the low spiral ("river")
    const float SpiralTurns = 2.5f;
    const float StartAngle = 90f;     // degrees; 90 = in front of the player (+Z)
    const float StepDegrees = 15f;

    const float TempleRadius = 27f;
    const int TempleCount = 6;

    public static string All()
    {
        EnsureFolder("Assets", "Level1");
        EnsureFolder("Assets/Level1", "Materials");

        Material stone = Mat("Stone", new Color32(0xB8, 0xA2, 0x7A, 0xFF), 0.15f);
        Material darkStone = Mat("DarkStone", new Color32(0x5A, 0x4A, 0x36, 0xFF), 0.1f);
        Material trunk = Mat("Trunk", new Color32(0x6B, 0x4A, 0x2B, 0xFF), 0.1f);
        Material leaf = Mat("Leaf", new Color32(0x2F, 0x7D, 0x32, 0xFF), 0.2f);
        Material water = Mat("River", new Color32(0x2B, 0x8F, 0xC9, 0xFF), 0.9f);

        GameObject old = GameObject.Find("Level1");
        if (old != null) Object.DestroyImmediate(old);
        Transform root = new GameObject("Level1").transform;

        GameObject plane = GameObject.Find("Plane");
        if (plane != null) plane.transform.localScale = Vector3.one * 7f;

        // ---------------- temples
        Transform templesRoot = new GameObject("Temples").transform;
        templesRoot.SetParent(root, false);
        var templeCenters = new List<Vector3>();
        for (int k = 0; k < TempleCount; k++)
        {
            float a = (StartAngle + k * 360f / TempleCount) * Mathf.Deg2Rad;
            Vector3 pos = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * TempleRadius;
            templeCenters.Add(pos);
            BuildTemple(k == 0 ? "Temple_Entry" : "Temple_" + k, templesRoot, pos, k == 0, stone, darkStone);
        }

        // ---------------- palm trees
        Transform treesRoot = new GameObject("Trees").transform;
        treesRoot.SetParent(root, false);
        var rng = new System.Random(7);
        int placed = 0, tries = 0;
        while (placed < 32 && tries++ < 1000)
        {
            float a = (float)(rng.NextDouble() * Mathf.PI * 2f);
            float r = 24f + (float)rng.NextDouble() * 10f;
            Vector3 pos = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * r;

            bool blocked = false;
            foreach (Vector3 t in templeCenters)
                if ((t - pos).sqrMagnitude < 10f * 10f) { blocked = true; break; }
            if (blocked) continue;

            BuildPalm("Palm_" + placed, treesRoot, pos, 3.5f + (float)rng.NextDouble() * 2.5f, rng, trunk, leaf);
            placed++;
        }

        // ---------------- spline (open path)
        var container = Object.FindFirstObjectByType<SplineContainer>();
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

        // ---------------- river (ribbon on the floor under the spiral part)
        BuildRiver(root, water);

        // ---------------- wire the manager
        var manager = Object.FindFirstObjectByType<TargetManagement>();
        var so = new SerializedObject(manager);
        so.FindProperty("splineContainer").objectReferenceValue = container;
        so.FindProperty("splineIndex").intValue = 0;
        so.FindProperty("initialBallCount").intValue = 0;   // balls pour out of the entry temple
        so.FindProperty("totalBallCount").intValue = 70;
        so.FindProperty("chainSpeed").floatValue = 2f;
        so.ApplyModifiedProperties();

        EditorSceneManager.MarkSceneDirty(root.gameObject.scene);
        return $"trees={placed}, knots={steps + 1}, closed={container.Splines[0].Closed}, length={container.CalculateLength(0):F1}";
    }

    // u = number of turns travelled along the path
    static Vector3 PathPoint(float u)
    {
        float angle = (StartAngle + u * 360f) * Mathf.Deg2Rad;
        float radius, height;

        if (u <= 1f)
        {
            // one full lap; the first bit blends from the doorway (outer) onto the lap radius
            radius = Mathf.Lerp(EntryRadius, PathRadius, Mathf.SmoothStep(0f, 1f, u / 0.1f));
            height = LapHeight;
        }
        else
        {
            // descend quickly, then spiral inwards towards the player
            float s = (u - 1f) / SpiralTurns;
            radius = Mathf.Lerp(PathRadius, EndRadius, s);
            height = Mathf.Lerp(LapHeight, EndHeight, Mathf.SmoothStep(0f, 1f, (u - 1f) / 0.3f));
        }
        return new Vector3(Mathf.Cos(angle) * radius, height, Mathf.Sin(angle) * radius);
    }

    static void BuildTemple(string name, Transform parent, Vector3 pos, bool entry, Material stone, Material dark)
    {
        Transform t = new GameObject(name).transform;
        t.SetParent(parent, false);
        t.position = pos;
        t.rotation = Quaternion.LookRotation(-pos.normalized, Vector3.up); // local +Z faces the player

        float[] widths = { 10f, 7.5f, 5f };
        const float tier = 2.5f;
        for (int i = 0; i < widths.Length; i++)
            Block("Tier" + i, t, new Vector3(0f, tier * i + tier * 0.5f, 0f), new Vector3(widths[i], tier, widths[i]), stone);

        // accent band + shrine on top
        Block("Band", t, new Vector3(0f, tier + 0.1f, 0f), new Vector3(10.4f, 0.3f, 10.4f), dark);
        Block("Shrine", t, new Vector3(0f, tier * 3f + 0.9f, 0f), new Vector3(2.6f, 1.8f, 2.6f), dark);
        Block("Roof", t, new Vector3(0f, tier * 3f + 2.0f, 0f), new Vector3(3.4f, 0.4f, 3.4f), stone);

        // stairs on the front of the first tier
        for (int s = 0; s < 4; s++)
            Block("Step" + s, t, new Vector3(0f, 0.3f + s * 0.6f, widths[0] * 0.5f + 1.5f - s * 0.75f), new Vector3(3f, 0.6f, 0.75f), stone);

        if (entry)
        {
            // doorway the balls roll out of (tier 2 front face, at lap height)
            Block("Doorway", t, new Vector3(0f, LapHeight - 0.2f, widths[1] * 0.5f), new Vector3(2.6f, 2.8f, 0.5f), dark);
        }
    }

    static void BuildPalm(string name, Transform parent, Vector3 pos, float height, System.Random rng, Material trunk, Material leaf)
    {
        Transform t = new GameObject(name).transform;
        t.SetParent(parent, false);
        t.position = pos;
        t.rotation = Quaternion.Euler(0f, (float)rng.NextDouble() * 360f, 0f);

        Transform stem = Block("Trunk", t, new Vector3(0f, height * 0.5f, 0f), new Vector3(0.5f, height, 0.5f), trunk).transform;
        stem.localRotation = Quaternion.Euler((float)(rng.NextDouble() * 10 - 5), 0f, (float)(rng.NextDouble() * 10 - 5));

        Transform crown = new GameObject("Crown").transform;
        crown.SetParent(t, false);
        crown.localPosition = new Vector3(0f, height, 0f);
        for (int i = 0; i < 6; i++)
        {
            Transform arm = new GameObject("Arm" + i).transform;
            arm.SetParent(crown, false);
            arm.localRotation = Quaternion.Euler(0f, i * 60f, 0f);
            Block("Leaf", arm, new Vector3(1.5f, 0f, 0f), new Vector3(3.2f, 0.12f, 0.8f), leaf)
                .transform.localRotation = Quaternion.Euler(0f, 0f, -18f);
        }
        Block("Top", crown, new Vector3(0f, 0.2f, 0f), new Vector3(0.7f, 0.7f, 0.7f), leaf);
    }

    static void BuildRiver(Transform root, Material water)
    {
        const float halfWidth = 1.3f;
        const float floorY = 0.04f;
        float startU = 1.15f;
        float endU = 1f + SpiralTurns;
        int samples = Mathf.CeilToInt((endU - startU) * 360f / 5f);

        var verts = new List<Vector3>();
        var tris = new List<int>();
        for (int i = 0; i <= samples; i++)
        {
            float u = Mathf.Lerp(startU, endU, i / (float)samples);
            Vector3 p = PathPoint(u);
            Vector3 ahead = PathPoint(u + 0.002f);
            Vector3 tan = new Vector3(ahead.x - p.x, 0f, ahead.z - p.z).normalized;
            Vector3 side = Vector3.Cross(Vector3.up, tan);
            verts.Add(new Vector3(p.x, floorY, p.z) - side * halfWidth); // left
            verts.Add(new Vector3(p.x, floorY, p.z) + side * halfWidth); // right
        }
        for (int i = 0; i < samples; i++)
        {
            int a = i * 2, b = a + 1, c = a + 2, d = a + 3;
            AddQuad(tris, verts, a, b, c, d);
        }

        var mesh = new Mesh { name = "RiverMesh" };
        mesh.SetVertices(verts);
        mesh.SetTriangles(tris, 0);
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();

        const string meshPath = "Assets/Level1/RiverMesh.asset";
        AssetDatabase.DeleteAsset(meshPath);
        AssetDatabase.CreateAsset(mesh, meshPath);

        var go = new GameObject("River");
        go.transform.SetParent(root, false);
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        go.AddComponent<MeshRenderer>().sharedMaterial = water;
    }

    // quad a(left0) b(right0) c(left1) d(right1), wound so the normal points up
    static void AddQuad(List<int> tris, List<Vector3> v, int a, int b, int c, int d)
    {
        Vector3 n = Vector3.Cross(v[c] - v[a], v[b] - v[a]);
        if (n.y >= 0f) { tris.Add(a); tris.Add(c); tris.Add(b); tris.Add(b); tris.Add(c); tris.Add(d); }
        else           { tris.Add(a); tris.Add(b); tris.Add(c); tris.Add(b); tris.Add(d); tris.Add(c); }
    }

    static GameObject Block(string name, Transform parent, Vector3 localPos, Vector3 size, Material m)
    {
        var g = GameObject.CreatePrimitive(PrimitiveType.Cube);
        Object.DestroyImmediate(g.GetComponent<Collider>());
        g.name = name;
        g.transform.SetParent(parent, false);
        g.transform.localPosition = localPos;
        g.transform.localScale = size;
        g.GetComponent<MeshRenderer>().sharedMaterial = m;
        return g;
    }

    static void EnsureFolder(string parent, string name)
    {
        if (!AssetDatabase.IsValidFolder(parent + "/" + name))
            AssetDatabase.CreateFolder(parent, name);
    }

    static Material Mat(string name, Color c, float smoothness)
    {
        string path = "Assets/Level1/Materials/" + name + ".mat";
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (m == null)
        {
            m = new Material(Shader.Find("HDRP/Lit"));
            AssetDatabase.CreateAsset(m, path);
        }
        m.SetColor("_BaseColor", c);
        m.SetFloat("_Smoothness", smoothness);
        EditorUtility.SetDirty(m);
        return m;
    }
}
