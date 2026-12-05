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
using Object = UnityEngine.Object;

/// <summary>Creates GameScene2: a volcano level (2 lava-river ball paths, timed eruptions that hide the balls). Re-runnable.</summary>
public static class BuildVolcano
{
    const string Dir = "Assets/Level2";
    const string ScenePath = "Assets/Scenes/GameScene2.unity";
    static readonly Vector3 VolcanoPos = new Vector3(0f, 0f, 250f);
    const float ConeR = 135f, ConeH = 100f, CraterR = 17f;

    class Mats { public Material ground, rock, lava, lavaGlow, ash, ashGlow, ember, obsidian, ring, crust; }

    public static string All()
    {
        EnsureFolder("Assets", "Level2"); AssetDatabase.DeleteAsset(Dir + "/Meshes"); EnsureFolder(Dir, "Materials"); EnsureFolder(Dir, "Meshes"); EnsureFolder(Dir, "Textures");
        if (!System.IO.File.Exists(ScenePath)) AssetDatabase.CopyAsset("Assets/Scenes/GameScene3.unity", ScenePath);
        EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
        foreach (var n in new[] { "Level3", "Level2", "GameDirector", "Fill Light" })
        {
            var g = GameObject.Find(n);
            if (g != null) Object.DestroyImmediate(g);
        }

        Transform root = new GameObject("Level2").transform;
        var M = MakeMaterials();
        var pathPts = new List<Vector3>();
        for (int k = 0; k < 2; k++) for (int i = 0; i <= 60; i++) pathPts.Add(PathPoint(k, i / 60f));

        BuildGroundAndPlatform(root, M);
        BuildVolcanoCone(root, M);
        BuildRocks(root, M, pathPts);
        BuildEmbers(root, M);
        var managers = new TargetManagement[2];
        for (int k = 0; k < 2; k++) managers[k] = BuildPath(root, M, k);
        BuildVents(root, M);
        BuildDirector(managers);
        BuildAtmosphere(root);

        // scene order: MainMenu, Inka (1), Volcano (2), Space (3)
        string[] order = { "Assets/Scenes/MainMenu.unity", "Assets/Scenes/GameScene1.unity", ScenePath, "Assets/Scenes/GameScene3.unity" };
        var list = new List<EditorBuildSettingsScene>();
        foreach (var p in order) if (System.IO.File.Exists(p)) list.Add(new EditorBuildSettingsScene(p, true));
        foreach (var s in EditorBuildSettings.scenes) if (!Array.Exists(order, o => o == s.path)) list.Add(s);
        EditorBuildSettings.scenes = list.ToArray();

        EditorSceneManager.MarkSceneDirty(root.gameObject.scene);
        EditorSceneManager.SaveScene(root.gameObject.scene);
        AssetDatabase.SaveAssets();
        return "GameScene2 built";
    }

    // ============================================================ path
    static float Smooth(float a, float b, float x) => Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(a, b, x));

    static Vector3 PathPoint(int k, float u)
    {
        float angle = (70f + 58f * k + u * 215f) * Mathf.Deg2Rad;
        float wob = 2.6f * Mathf.Sin(u * Mathf.PI * 2f * 2.6f + k * 2.1f) * Smooth(0f, 0.1f, u) * (1f - Smooth(0.85f, 1f, u));
        float radius = Mathf.Lerp(62f, 5f, Mathf.Pow(u, 0.92f)) + wob;
        float height = 1.3f + 0.3f * Mathf.Sin(u * Mathf.PI * 2f * 5f + k) * Smooth(0f, 0.1f, u);
        return new Vector3(Mathf.Cos(angle) * radius, height, Mathf.Sin(angle) * radius);
    }

    static float ConeHeight(float r)
    {
        if (r >= ConeR) return 0f;
        float rr = Mathf.Max(r, CraterR);
        float h = ConeH * Mathf.Pow(1f - rr / ConeR, 1.3f);
        if (r < CraterR) h -= (1f - r / CraterR) * 9f;
        return h;
    }

    static TargetManagement BuildPath(Transform root, Mats M, int k)
    {
        var go = new GameObject("Path_" + k);
        go.transform.SetParent(root, false);
        var container = go.AddComponent<SplineContainer>();
        while (container.Splines.Count > 0) container.RemoveSplineAt(0);
        var spline = new Spline();
        for (int i = 0; i <= 48; i++) spline.Add(new BezierKnot((float3)PathPoint(k, i / 48f)), TangentMode.AutoSmooth);
        spline.Closed = false;
        container.AddSpline(spline);

        var tm = go.AddComponent<TargetManagement>();
        var so = new SerializedObject(tm);
        so.FindProperty("splineContainer").objectReferenceValue = container;
        so.FindProperty("targetBallPrefab").objectReferenceValue = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs+Colors/TargetBall.prefab");
        so.FindProperty("initialBallCount").intValue = 0;
        so.FindProperty("totalBallCount").intValue = 0;
        so.FindProperty("appendMissedProjectiles").boolValue = true;
        so.FindProperty("gapCloseSpeed").floatValue = 11f;
        so.ApplyModifiedProperties();

        // lava river under the balls: from the volcano down the slope, then along the ball path
        var pts = new List<Vector3>();
        Vector3 start = PathPoint(k, 0f);
        Vector3 toStart = new Vector3(start.x - VolcanoPos.x, 0f, start.z - VolcanoPos.z).normalized;
        Vector3 side = Vector3.Cross(Vector3.up, toStart);
        for (int i = 0; i <= 40; i++)
        {
            float t = i / 40f;
            Vector3 p = Vector3.Lerp(VolcanoPos + toStart * (CraterR + 3f), start, t);
            p += side * Mathf.Sin(t * 9f + k * 2f) * 4f * Mathf.Sin(t * Mathf.PI);
            float r = new Vector2(p.x - VolcanoPos.x, p.z - VolcanoPos.z).magnitude;
            p.y = Mathf.Max(ConeHeight(r), 0f) + 0.45f;
            pts.Add(p);
        }
        pts.RemoveAt(pts.Count - 1);
        for (int i = 0; i <= 200; i++) pts.Add(PathPoint(k, i / 200f) + Vector3.down * 1.0f);
        Ribbon("Lava", pts, 3.4f, 0.16f, M.lava, go.transform, 0.18f);
        Ribbon("Crust", pts, 6.2f, 0.07f, M.crust, go.transform, 0.12f);

        // mouth where balls come out: a spinning ring of embers + light
        Vector3 tangent = (PathPoint(k, 0.01f) - start).normalized;
        var mb = new MB(1);
        for (int i = 0; i < 18; i++)
        {
            Quaternion r = Quaternion.Euler(0f, 0f, i * 20f);
            mb.Box(r * new Vector3(0f, 3.3f, 0f), r, new Vector3(0.6f, 1.2f + (i % 2) * 0.9f, 0.6f), 0);
        }
        var portal = Inst("Mouth", mb.ToMesh("Mouth_" + k), new[] { M.lavaGlow }, go.transform, start + Vector3.up * 0.4f, Quaternion.LookRotation(tangent), Vector3.one, false);
        portal.AddComponent<Spin>();
        var spin = new SerializedObject(portal.GetComponent<Spin>());
        spin.FindProperty("degreesPerSecond").vector3Value = new Vector3(0f, 0f, 30f);
        spin.ApplyModifiedProperties();
        MakeLight(go.transform, start + tangent * 3f + Vector3.up * 2f, new Color(1f, 0.45f, 0.1f), 90000f, 30f);
        for (int i = 1; i <= 4; i++) MakeLight(go.transform, PathPoint(k, i * 0.2f) + Vector3.up * 2.5f, new Color(1f, 0.4f, 0.08f), 40000f, 14f);
        return tm;
    }

    // ============================================================ scenery
    static void BuildGroundAndPlatform(Transform root, Mats M)
    {
        Prim("Ground", PrimitiveType.Cylinder, root, new Vector3(0f, -0.5f, 0f), new Vector3(1000f, 0.5f, 1000f), M.ground);
        Prim("PlatformRing", PrimitiveType.Cylinder, root, Vector3.zero, new Vector3(11.8f, 0.01f, 11.8f), M.ring);
        Prim("Platform", PrimitiveType.Cylinder, root, Vector3.zero, new Vector3(11f, 0.02f, 11f), M.obsidian);
        Prim("PlatformInner", PrimitiveType.Cylinder, root, new Vector3(0f, 0.02f, 0f), new Vector3(4.6f, 0.01f, 4.6f), M.ring);
        Prim("PlatformCore", PrimitiveType.Cylinder, root, new Vector3(0f, 0.025f, 0f), new Vector3(4.2f, 0.01f, 4.2f), M.obsidian);
        MakeLight(root, new Vector3(0f, 1.2f, 0f), new Color(1f, 0.5f, 0.2f), 7000f, 10f);

        // glowing cracks in the ground
        var rng = new System.Random(5);
        for (int c = 0; c < 16; c++)
        {
            float a = (float)rng.NextDouble() * 6.28f, r = 20f + (float)rng.NextDouble() * 110f;
            Vector3 p = new Vector3(Mathf.Cos(a) * r, 0.05f, Mathf.Sin(a) * r);
            float dir = (float)rng.NextDouble() * 6.28f;
            var pts = new List<Vector3>();
            for (int i = 0; i < 14; i++)
            {
                pts.Add(p);
                dir += ((float)rng.NextDouble() - 0.5f) * 1.1f;
                p += new Vector3(Mathf.Cos(dir), 0f, Mathf.Sin(dir)) * 3.5f;
            }
            Ribbon("Crack", pts, 0.5f + (float)rng.NextDouble() * 0.7f, 0.05f, M.lava, root, 0.3f);
        }
    }

    static void BuildVolcanoCone(Transform root, Mats M)
    {
        float[] rs = { 0f, 6f, 12f, CraterR, 21f, 28f, 38f, 50f, 64f, 80f, 98f, 116f, ConeR };
        const int seg = 44;
        var P = new Vector3[rs.Length, seg + 1];
        for (int i = 0; i < rs.Length; i++)
            for (int j = 0; j <= seg; j++)
            {
                float a = (j % seg) * Mathf.PI * 2f / seg;
                float jitter = i > 3 && i < rs.Length - 1 ? (Mathf.PerlinNoise(Mathf.Cos(a) * 3f + 9f, Mathf.Sin(a) * 3f + i * 0.7f) - 0.5f) * 5f : 0f;
                P[i, j] = VolcanoPos + new Vector3(Mathf.Cos(a) * rs[i], ConeHeight(rs[i]) + jitter, Mathf.Sin(a) * rs[i]);
            }
        var v = new List<Vector3>(); var uv = new List<Vector2>(); var t = new List<int>();
        for (int i = 0; i < rs.Length; i++) for (int j = 0; j <= seg; j++) { v.Add(P[i, j]); uv.Add(new Vector2(j / 4f, rs[i] / 12f)); }
        for (int i = 0; i < rs.Length - 1; i++)
            for (int j = 0; j < seg; j++)
            {
                int a = i * (seg + 1) + j, b = a + 1, c = a + seg + 1, d = c + 1;
                AddTri(t, v, a, c, b, Vector3.up + Vector3.zero, true); AddTri(t, v, b, c, d, Vector3.up, true);
            }
        var m = new Mesh { name = "VolcanoCone", indexFormat = IndexFormat.UInt32 };
        m.SetVertices(v); m.SetUVs(0, uv); m.SetTriangles(t, 0); m.RecalculateNormals(); m.RecalculateBounds();
        Inst("Volcano", Save(m), new[] { M.rock }, root, Vector3.zero, Quaternion.identity, Vector3.one);

        // crater lava lake + rim glow
        Prim("CraterLava", PrimitiveType.Cylinder, root, VolcanoPos + new Vector3(0f, ConeHeight(CraterR) - 5f, 0f), new Vector3(CraterR * 1.9f, 0.5f, CraterR * 1.9f), M.lavaGlow);
        MakeLight(root, VolcanoPos + new Vector3(0f, ConeHeight(CraterR) + 8f, 0f), new Color(1f, 0.4f, 0.1f), 2500000f, 400f);

        // lava streams running down the slopes
        for (int s = 0; s < 9; s++)
        {
            float a = s * 0.7f + 0.3f;
            var pts = new List<Vector3>();
            float len = 70f + (s % 3) * 18f;
            for (int i = 0; i <= 26; i++)
            {
                float r = CraterR + 3f + (len - CraterR) * i / 26f;
                float aa = a + 0.07f * Mathf.Sin(i * 0.6f + s);
                pts.Add(VolcanoPos + new Vector3(Mathf.Cos(aa) * r, ConeHeight(r) + 2.2f, Mathf.Sin(aa) * r));
            }
            Ribbon("Stream", pts, 4.5f, 0f, M.lava, root, 0.1f, false);
        }

        // smoke plume above the crater
        Vector3 top = VolcanoPos + new Vector3(0f, ConeHeight(CraterR), 0f);
        var rng = new System.Random(3);
        for (int i = 0; i < 12; i++)
        {
            float h = 30f + i * 22f, sc = 36f + i * 7f + (float)rng.NextDouble() * 14f;
            Prim("Smoke", PrimitiveType.Sphere, root, top + new Vector3((float)(rng.NextDouble() - 0.5) * 24f + i * 5f, h, (float)(rng.NextDouble() - 0.5) * 24f), Vector3.one * sc, i < 2 ? M.lava : M.ash);
        }
    }

    static void BuildRocks(Transform root, Mats M, List<Vector3> avoid)
    {
        var rocks = new Mesh[5];
        for (int i = 0; i < rocks.Length; i++) rocks[i] = MakeRock(20 + i);
        Transform parent = new GameObject("Rocks").transform; parent.SetParent(root, false);
        var rng = new System.Random(8);
        int placed = 0, tries = 0;
        while (placed < 150 && tries++ < 5000)
        {
            bool far = placed > 55;
            float a = (float)rng.NextDouble() * 6.28f;
            float r = far ? 75f + (float)rng.NextDouble() * 110f : 14f + (float)rng.NextDouble() * 55f;
            Vector3 p = new Vector3(Mathf.Cos(a) * r, 0f, Mathf.Sin(a) * r);
            if (new Vector2(p.x - VolcanoPos.x, p.z - VolcanoPos.z).magnitude < ConeR) continue;
            bool bad = false;
            foreach (var q in avoid) if ((new Vector2(q.x, q.z) - new Vector2(p.x, p.z)).sqrMagnitude < (far ? 49f : 64f)) { bad = true; break; }
            if (bad) continue;
            float s = far ? 8f + (float)Math.Pow(rng.NextDouble(), 2) * 22f : 1.5f + (float)rng.NextDouble() * 4.5f;
            Inst("Rock", rocks[rng.Next(rocks.Length)], new[] { M.rock }, parent, p + Vector3.down * s * 0.12f,
                 Quaternion.Euler(0f, (float)rng.NextDouble() * 360f, 0f), new Vector3(s, s * (0.7f + (float)rng.NextDouble() * 0.6f), s));
            placed++;
        }
    }

    static void BuildEmbers(Transform root, Mats M)
    {
        var rng = new System.Random(77);
        var mb = new MB(1);
        for (int i = 0; i < 700; i++)
        {
            float a = (float)rng.NextDouble() * 6.28f, r = 5f + (float)rng.NextDouble() * 95f;
            float s = 0.07f + (float)rng.NextDouble() * 0.16f;
            mb.Box(new Vector3(Mathf.Cos(a) * r, 0.8f + (float)Math.Pow(rng.NextDouble(), 1.6) * 38f, Mathf.Sin(a) * r), UnityEngine.Random.rotation, Vector3.one * s, 0);
        }
        var go = Inst("Embers", mb.ToMesh("Embers"), new[] { M.ember }, root, Vector3.zero, Quaternion.identity, Vector3.one, false);
        var spin = new SerializedObject(go.AddComponent<Spin>());
        spin.FindProperty("degreesPerSecond").vector3Value = new Vector3(0f, 1.2f, 0f);
        spin.ApplyModifiedProperties();
    }

    // ============================================================ eruptions
    static void BuildVents(Transform root, Mats M)
    {
        var ball = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs+Colors/TargetBall.prefab");
        Mesh bm = ball.GetComponentInChildren<MeshFilter>().sharedMesh;
        Material bmat = ball.GetComponentInChildren<MeshRenderer>().sharedMaterial;
        Transform parent = new GameObject("Vents").transform; parent.SetParent(root, false);
        float[,] spots = { { 62f, 17f }, { 118f, 21f }, { 170f, 16f }, { 225f, 20f }, { 272f, 17f }, { 330f, 21f } };
        for (int i = 0; i < 6; i++)
        {
            float a = spots[i, 0] * Mathf.Deg2Rad, r = spots[i, 1];
            Vector3 pos = new Vector3(Mathf.Cos(a) * r, 0f, Mathf.Sin(a) * r);
            var vent = new GameObject("Vent_" + i); vent.transform.SetParent(parent, false); vent.transform.position = pos;
            Prim("Rim", PrimitiveType.Cylinder, vent.transform, new Vector3(0f, 0.12f, 0f), new Vector3(3.8f, 0.14f, 3.8f), M.rock);
            Prim("Magma", PrimitiveType.Cylinder, vent.transform, new Vector3(0f, 0.2f, 0f), new Vector3(2.7f, 0.1f, 2.7f), M.lavaGlow);
            var plume = new GameObject("Plume").transform; plume.SetParent(vent.transform, false);
            float[,] blobs = { { 0f, 2.5f, 0f, 3.4f }, { .4f, 5.6f, .3f, 4.4f }, { -.5f, 9f, -.3f, 5.2f }, { .3f, 13f, .4f, 5.8f }, { -.2f, 17.5f, -.2f, 6.4f }, { 0f, 22f, 0f, 7f }, { -.6f, 26.5f, .5f, 6.4f } };
            for (int b = 0; b < 7; b++)
                Prim("Blob", PrimitiveType.Sphere, plume, new Vector3(blobs[b, 0], blobs[b, 1], blobs[b, 2]), Vector3.one * blobs[b, 3], b < 2 ? M.lava : M.ash);
            var l = MakeLight(vent.transform, pos + Vector3.up * 1.6f, new Color(1f, 0.4f, 0.1f), 8000f, 16f);

            var er = vent.AddComponent<Eruption>();
            var so = new SerializedObject(er);
            so.FindProperty("plume").objectReferenceValue = plume;
            so.FindProperty("glow").objectReferenceValue = l;
            so.FindProperty("burstMesh").objectReferenceValue = bm;
            so.FindProperty("burstMaterial").objectReferenceValue = bmat;
            so.FindProperty("firstDelay").floatValue = 5f + i * 2.5f;
            so.FindProperty("idleTime").vector2Value = new Vector2(11f, 17f);
            so.ApplyModifiedProperties();
        }
    }

    static void BuildDirector(TargetManagement[] managers)
    {
        var go = new GameObject("GameDirector");
        var so = new SerializedObject(go.AddComponent<GameDirector>());
        var paths = so.FindProperty("paths"); paths.arraySize = 2;
        for (int i = 0; i < 2; i++) paths.GetArrayElementAtIndex(i).objectReferenceValue = managers[i];
        int[][] balls = { new[] { 46, 0 }, new[] { 40, 40 }, new[] { 38, 38 } };
        float[] speed = { 2.3f, 2.7f, 3.1f }; int[] colors = { 4, 5, 5 };
        var waves = so.FindProperty("waves"); waves.arraySize = 3;
        for (int w = 0; w < 3; w++)
        {
            var el = waves.GetArrayElementAtIndex(w);
            var arr = el.FindPropertyRelative("ballsPerPath"); arr.arraySize = 2;
            for (int i = 0; i < 2; i++) arr.GetArrayElementAtIndex(i).intValue = balls[w][i];
            el.FindPropertyRelative("chainSpeed").floatValue = speed[w];
            el.FindPropertyRelative("colors").intValue = colors[w];
        }
        so.FindProperty("coinPrefab").objectReferenceValue = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Level3/Coin.prefab");
        so.ApplyModifiedProperties();
        var player = Object.FindAnyObjectByType<PlayerScript>();
        if (player != null)
        {
            var pso = new SerializedObject(player);
            pso.FindProperty("targetManagement").objectReferenceValue = managers[0];
            pso.ApplyModifiedProperties();
        }
    }

    // ============================================================ atmosphere
    static void BuildAtmosphere(Transform root)
    {
        Light sun = null;
        foreach (var l in Object.FindObjectsByType<Light>(FindObjectsInactive.Include)) if (l.type == LightType.Directional) { sun = l; break; }
        if (sun != null)
        {
            sun.gameObject.SetActive(true);
            sun.transform.rotation = Quaternion.LookRotation(new Vector3(-0.25f, -0.4f, -1f));   // glow from the volcano side
            sun.useColorTemperature = true; sun.colorTemperature = 3600f; sun.color = Color.white;
            sun.shadows = LightShadows.Soft;
            sun.GetComponent<HDAdditionalLightData>().SetIntensity(14000f, LightUnit.Lux);
        }
        var fillGo = new GameObject("Fill Light"); fillGo.transform.SetParent(root, false);
        fillGo.transform.rotation = Quaternion.LookRotation(new Vector3(0.3f, -0.5f, 1f));
        var hd = fillGo.AddComponent<HDAdditionalLightData>();
        var fill = fillGo.GetComponent<Light>(); fill.type = LightType.Directional; fill.color = new Color(1f, 0.55f, 0.35f); fill.shadows = LightShadows.None;
        hd.SetIntensity(5000f, LightUnit.Lux);

        const string profilePath = Dir + "/VolcanoVolume.asset";
        AssetDatabase.DeleteAsset(profilePath);
        var profile = ScriptableObject.CreateInstance<VolumeProfile>();
        AssetDatabase.CreateAsset(profile, profilePath);
        T Add<T>() where T : VolumeComponent { var c = profile.Add<T>(false); AssetDatabase.AddObjectToAsset(c, profile); return c; }

        Add<VisualEnvironment>().skyType.Override((int)SkyType.Gradient);
        var sky = Add<GradientSky>();
        sky.top.Override(new Color(0.05f, 0.03f, 0.06f)); sky.middle.Override(new Color(0.42f, 0.12f, 0.06f)); sky.bottom.Override(new Color(0.85f, 0.28f, 0.07f));
        sky.gradientDiffusion.Override(1.4f); sky.exposure.Override(11.2f);
        var fog = Add<Fog>();
        fog.enabled.Override(true); fog.colorMode.Override(FogColorMode.ConstantColor); fog.color.Override(new Color(0.26f, 0.08f, 0.04f));
        fog.meanFreePath.Override(190f); fog.maximumHeight.Override(70f);
        var exp = Add<Exposure>(); exp.mode.Override(ExposureMode.Fixed); exp.fixedExposure.Override(11.2f);
        Add<Tonemapping>().mode.Override(TonemappingMode.ACES);
        var bloom = Add<Bloom>(); bloom.intensity.Override(0.8f); bloom.threshold.Override(0.8f); bloom.scatter.Override(0.75f);
        var col = Add<ColorAdjustments>(); col.contrast.Override(12f); col.saturation.Override(10f);
        var vig = Add<Vignette>(); vig.intensity.Override(0.32f); vig.smoothness.Override(0.5f);
        Add<ScreenSpaceAmbientOcclusion>().intensity.Override(0.9f);
        EditorUtility.SetDirty(profile);

        var go = new GameObject("Volcano Volume"); go.transform.SetParent(root, false);
        var vol = go.AddComponent<Volume>(); vol.isGlobal = true; vol.priority = 10f; vol.sharedProfile = profile;

        var cam = Object.FindAnyObjectByType<Camera>();
        if (cam != null)
        {
            cam.farClipPlane = 4000f;
            var hdc = cam.GetComponent<HDAdditionalCameraData>();
            if (hdc != null) { hdc.clearColorMode = HDAdditionalCameraData.ClearColorMode.Sky; hdc.antialiasing = HDAdditionalCameraData.AntialiasingMode.SubpixelMorphologicalAntiAliasing; }
        }
    }

    // ============================================================ materials
    static Material Mat(string name, Color c, float smooth, float metallic = 0f, Texture2D map = null, float tile = 1f)
    {
        string path = Dir + "/Materials/" + name + ".mat";
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (m == null) { m = new Material(Shader.Find("HDRP/Lit")); AssetDatabase.CreateAsset(m, path); }
        m.SetColor("_BaseColor", c); m.SetFloat("_Smoothness", smooth); m.SetFloat("_Metallic", metallic);
        m.SetTexture("_BaseColorMap", map); m.SetTextureScale("_BaseColorMap", new Vector2(tile, tile));
        m.enableInstancing = true;
        HDMaterial.ValidateMaterial(m);
        EditorUtility.SetDirty(m);
        return m;
    }

    static Material Glow(string name, Color c, float nits, Texture2D map = null, Color? baseColor = null)
    {
        var m = Mat(name, baseColor ?? c * 0.12f, 0.15f, 0f, map);
        m.SetFloat("_UseEmissiveIntensity", 1f); m.SetColor("_EmissiveColorLDR", c);
        m.SetColor("_EmissiveColor", c * nits);
        m.SetFloat("_EmissiveIntensityUnit", 0f); m.SetFloat("_EmissiveIntensity", nits);
        if (map != null) m.SetTexture("_EmissiveColorMap", map);
        HDMaterial.ValidateMaterial(m);
        EditorUtility.SetDirty(m);
        return m;
    }

    static Texture2D Tex(string name, int n, Func<float, float, Color> f)
    {
        var t = new Texture2D(n, n, TextureFormat.RGBA32, false);
        for (int y = 0; y < n; y++) for (int x = 0; x < n; x++) t.SetPixel(x, y, f(x / (float)n, y / (float)n));
        t.Apply();
        string path = Dir + "/Textures/" + name + ".png";
        System.IO.File.WriteAllBytes(path, t.EncodeToPNG());
        Object.DestroyImmediate(t);
        AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
        return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
    }

    // seamless-ish tileable perlin (wraps via sampling on a torus)
    static float TN(float u, float v, float freq, float off)
    {
        float a = u * Mathf.PI * 2f, b = v * Mathf.PI * 2f, r = freq * 0.16f;
        return Mathf.PerlinNoise(Mathf.Cos(a) * r + Mathf.Sin(b) * r + off, Mathf.Sin(a) * r + Mathf.Cos(b) * r + off * 1.7f);
    }

    static Mats MakeMaterials()
    {
        var M = new Mats();
        var basalt = Tex("Basalt", 256, (u, v) =>
        {
            float n = TN(u, v, 9f, 1f) * 0.6f + TN(u, v, 24f, 7f) * 0.4f;
            float crack = Mathf.SmoothStep(0.03f, 0.0f, Mathf.Abs(TN(u, v, 12f, 4f) - 0.5f));
            float k = 0.1f + 0.18f * n - crack * 0.07f;
            return new Color(k * 1.05f, k * 0.95f, k * 0.92f);
        });
        var lavaTex = Tex("Lava", 256, (u, v) =>
        {
            float n = TN(u, v, 8f, 3f) * 0.65f + TN(u, v, 20f, 9f) * 0.35f;
            float crack = Mathf.SmoothStep(0.16f, 0.0f, Mathf.Abs(n - 0.5f));
            float k = Mathf.Clamp01(0.4f + crack * 1.2f);
            return Color.Lerp(new Color(0.25f, 0.05f, 0.01f), Color.Lerp(new Color(1f, 0.3f, 0.04f), new Color(1f, 0.85f, 0.3f), crack), k);
        });
        M.ground = Mat("Ground", new Color(0.13f, 0.11f, 0.11f), 0.1f, 0f, basalt, 70f);
        M.rock = Mat("Rock", new Color(0.8f, 0.76f, 0.76f), 0.12f, 0f, basalt, 2f);
        M.crust = Mat("Crust", new Color(0.35f, 0.3f, 0.3f), 0.1f, 0f, basalt, 1f);
        M.lava = Glow("Lava", Color.white, 3200f, lavaTex, Color.black);
        M.lavaGlow = Glow("LavaGlow", new Color(1f, 0.38f, 0.06f), 4200f, null, Color.black);
        M.ash = Glow("Ash", new Color(0.5f, 0.13f, 0.06f), 520f, null, new Color(0.12f, 0.1f, 0.1f));
        M.ashGlow = Glow("AshGlow", new Color(1f, 0.25f, 0.05f), 900f, null, new Color(0.1f, 0.07f, 0.07f));
        M.ember = Glow("Ember", new Color(1f, 0.55f, 0.15f), 3500f, null, Color.black);
        M.obsidian = Mat("Obsidian", new Color(0.04f, 0.04f, 0.05f), 0.9f, 0.3f);
        M.ring = Glow("PlatformRing", new Color(1f, 0.45f, 0.1f), 5000f, null, Color.black);
        return M;
    }

    // ============================================================ mesh helpers
    static Mesh Save(Mesh m)
    {
        string path = Dir + "/Meshes/" + m.name + ".asset";
        AssetDatabase.DeleteAsset(path);
        AssetDatabase.CreateAsset(m, path);
        return AssetDatabase.LoadAssetAtPath<Mesh>(path);
    }

    // triangle (a,b,c) emitted so its front face looks along 'desired'; 'outward' = use per-triangle direction away from the cone axis
    static void AddTri(List<int> t, List<Vector3> v, int a, int b, int c, Vector3 desired, bool cone = false)
    {
        Vector3 n = Vector3.Cross(v[b] - v[a], v[c] - v[a]);
        Vector3 want = desired;
        if (cone) { Vector3 cen = (v[a] + v[b] + v[c]) / 3f - VolcanoPos; want = new Vector3(cen.x, 0.35f * new Vector2(cen.x, cen.z).magnitude, cen.z); }
        if (Vector3.Dot(n, want) >= 0f) t.AddRange(new[] { a, b, c }); else t.AddRange(new[] { a, c, b });
    }

    static void Ribbon(string name, List<Vector3> pts, float width, float lift, Material mat, Transform parent, float vScale, bool cast = false)
    {
        var v = new List<Vector3>(); var uv = new List<Vector2>(); var t = new List<int>();
        float dist = 0f;
        for (int i = 0; i < pts.Count; i++)
        {
            Vector3 tan = (pts[Mathf.Min(i + 1, pts.Count - 1)] - pts[Mathf.Max(i - 1, 0)]); tan.y = 0f; tan.Normalize();
            Vector3 side = Vector3.Cross(Vector3.up, tan);
            float w = width * 0.5f * (i < 2 ? 0.6f : 1f);
            if (i > 0) dist += (pts[i] - pts[i - 1]).magnitude;
            v.Add(pts[i] - side * w + Vector3.up * lift); uv.Add(new Vector2(0f, dist * vScale));
            v.Add(pts[i] + side * w + Vector3.up * lift); uv.Add(new Vector2(1f, dist * vScale));
        }
        for (int i = 0; i < pts.Count - 1; i++)
        {
            int a = i * 2, b = a + 1, c = a + 2, d = a + 3;
            AddTri(t, v, a, b, c, Vector3.up); AddTri(t, v, b, d, c, Vector3.up);
        }
        var m = new Mesh { name = name + "_" + UnityEngine.Random.Range(0, 1000000), indexFormat = IndexFormat.UInt32 };
        m.SetVertices(v); m.SetUVs(0, uv); m.SetTriangles(t, 0); m.RecalculateNormals(); m.RecalculateBounds();
        var g = Inst(name, Save(m), new[] { mat }, parent, Vector3.zero, Quaternion.identity, Vector3.one, cast);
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

        public void Box(Vector3 center, Quaternion rot, Vector3 size, int sub)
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

        public void Tri(Vector3 a, Vector3 b, Vector3 c, Vector3 inside, int sub)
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

    static Mesh MakeRock(int seed)
    {
        var rng = new System.Random(seed);
        var mb = new MB(1);
        int lat = 5, lon = 8;
        var P = new Vector3[lat + 1, lon];
        for (int i = 0; i <= lat; i++)
            for (int j = 0; j < lon; j++)
            {
                float th = Mathf.PI * i / lat, ph = 2f * Mathf.PI * j / lon;
                float rad = 0.5f * (0.72f + (float)rng.NextDouble() * 0.5f);
                if (i == 0 || i == lat) rad = 0.4f;
                P[i, j] = new Vector3(Mathf.Sin(th) * Mathf.Cos(ph), Mathf.Cos(th) * 0.9f, Mathf.Sin(th) * Mathf.Sin(ph)) * rad * 2f;
            }
        for (int i = 0; i < lat; i++)
            for (int j = 0; j < lon; j++)
            {
                int j2 = (j + 1) % lon;
                mb.Tri(P[i, j], P[i + 1, j], P[i + 1, j2], Vector3.zero, 0);
                mb.Tri(P[i, j], P[i + 1, j2], P[i, j2], Vector3.zero, 0);
            }
        return mb.ToMesh("VRock_" + seed);
    }

    // ============================================================ scene helpers
    static GameObject Inst(string name, Mesh mesh, Material[] mats, Transform parent, Vector3 pos, Quaternion rot, Vector3 scale, bool cast = true)
    {
        var g = new GameObject(name);
        g.transform.SetParent(parent, false);
        g.transform.SetPositionAndRotation(pos, rot);
        g.transform.localScale = scale;
        g.AddComponent<MeshFilter>().sharedMesh = mesh;
        var r = g.AddComponent<MeshRenderer>();
        r.sharedMaterials = mats;
        if (!cast) r.shadowCastingMode = ShadowCastingMode.Off;
        return g;
    }

    static GameObject Prim(string name, PrimitiveType type, Transform parent, Vector3 pos, Vector3 scale, Material m)
    {
        var g = GameObject.CreatePrimitive(type);
        Object.DestroyImmediate(g.GetComponent<Collider>());
        g.name = name;
        g.transform.SetParent(parent, false);
        g.transform.position = parent.position + pos;
        g.transform.localScale = scale;
        g.GetComponent<MeshRenderer>().sharedMaterial = m;
        return g;
    }

    static Light MakeLight(Transform parent, Vector3 worldPos, Color color, float lumen, float range)
    {
        var g = new GameObject("Light");
        g.transform.SetParent(parent, false);
        g.transform.position = worldPos;
        var hd = g.AddComponent<HDAdditionalLightData>();
        var l = g.GetComponent<Light>();
        l.type = LightType.Point; l.color = color; l.range = range; l.shadows = LightShadows.None;
        hd.SetIntensity(lumen, LightUnit.Lumen);
        return l;
    }

    static void EnsureFolder(string parent, string name)
    {
        if (!AssetDatabase.IsValidFolder(parent + "/" + name)) AssetDatabase.CreateFolder(parent, name);
    }
}




