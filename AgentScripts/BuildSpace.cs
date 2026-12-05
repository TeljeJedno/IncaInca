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

/// <summary>Creates GameScene3: a space level with 3 ball paths, waves and coin rounds. Re-runnable.</summary>
public static class BuildSpace
{
    const string Dir = "Assets/Level3";
    const string ScenePath = "Assets/Scenes/GameScene3.unity";
    static readonly Color[] PathColors =
    {
        new Color(0.2f, 0.9f, 1f), new Color(1f, 0.25f, 0.8f), new Color(1f, 0.7f, 0.2f)
    };

    // ============================================================ entry
    public static string All()
    {
        EnsureFolder("Assets", "Level3");
        EnsureFolder(Dir, "Materials"); EnsureFolder(Dir, "Meshes"); EnsureFolder(Dir, "Textures");

        if (!System.IO.File.Exists(ScenePath))
            AssetDatabase.CopyAsset("Assets/Scenes/GameScene1.unity", ScenePath);
        EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);

        // strip everything that belongs to the jungle level
        foreach (var n in new[] { "Level1", "BallPath", "Plane", "Level3", "GameDirector", "Fill Light" })
        {
            var g = GameObject.Find(n);
            if (g != null) Object.DestroyImmediate(g);
        }
        var es = GameObject.Find("EventSystem");
        if (es != null) { var tm = es.GetComponent<TargetManagement>(); if (tm != null) Object.DestroyImmediate(tm); }

        Transform root = new GameObject("Level3").transform;
        var M = MakeMaterials();

        BuildSkyObjects(root, M);
        BuildPlatform(root, M);
        var managers = new TargetManagement[3];
        for (int k = 0; k < 3; k++) managers[k] = BuildPath(root, M, k);
        GameObject coin = MakeCoinPrefab(M);
        BuildDirector(root, managers, coin);
        BuildLightingAndPost(root);

        // make sure the scene can be reloaded by the "restart" click
        var scenes = new List<EditorBuildSettingsScene>(EditorBuildSettings.scenes);
        if (!scenes.Exists(s => s.path == ScenePath)) { scenes.Add(new EditorBuildSettingsScene(ScenePath, true)); EditorBuildSettings.scenes = scenes.ToArray(); }

        EditorSceneManager.MarkSceneDirty(root.gameObject.scene);
        EditorSceneManager.SaveScene(root.gameObject.scene);
        AssetDatabase.SaveAssets();
        return "GameScene3 built";
    }

    // ============================================================ paths
    static float Smooth(float a, float b, float x) => Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(a, b, x));

    static Vector3 PathPoint(int k, float u)
    {
        float a0 = (50f + 85f * k) * Mathf.Deg2Rad;          // paths start closer together, in front of the player
        float angle = a0 + u * 200f * Mathf.Deg2Rad;
        float wobble = 2.0f * Mathf.Sin(u * Mathf.PI * 2f * 2.3f + k * 2f) * Smooth(0f, 0.12f, u) * (1f - Smooth(0.82f, 1f, u));
        float radius = Mathf.Lerp(36f, 4.2f, u) + wobble;      // and much nearer to the player
        float h0 = new[] { 11f, -3f, 5f }[k];
        float height = Mathf.Lerp(h0, 1.7f, Smooth(0f, 1f, u))
                     + 3.2f * Mathf.Sin(u * Mathf.PI * 2f * 1.7f + k * 1.9f) * (1f - Smooth(0.75f, 1f, u)) * Smooth(0f, 0.1f, u);
        return new Vector3(Mathf.Cos(angle) * radius, height, Mathf.Sin(angle) * radius);
    }

    static TargetManagement BuildPath(Transform root, Mats M, int k)
    {
        var go = new GameObject("Path_" + k);
        go.transform.SetParent(root, false);
        var container = go.AddComponent<SplineContainer>();
        while (container.Splines.Count > 0) container.RemoveSplineAt(0);
        var spline = new Spline();
        const int steps = 48;
        for (int i = 0; i <= steps; i++)
            spline.Add(new BezierKnot((float3)PathPoint(k, i / (float)steps)), TangentMode.AutoSmooth);
        spline.Closed = false;
        container.AddSpline(spline);

        var tm = go.AddComponent<TargetManagement>();
        var so = new SerializedObject(tm);
        so.FindProperty("splineContainer").objectReferenceValue = container;
        so.FindProperty("targetBallPrefab").objectReferenceValue = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs+Colors/TargetBall.prefab");
        so.FindProperty("initialBallCount").intValue = 0;
        so.FindProperty("totalBallCount").intValue = 0;
        so.FindProperty("ballSpacing").floatValue = 1f;
        so.FindProperty("ballRadius").floatValue = 0.5f;
        so.FindProperty("chainSpeed").floatValue = 2f;
        so.FindProperty("appendMissedProjectiles").boolValue = true;
        so.FindProperty("gapCloseSpeed").floatValue = 11f;
        so.ApplyModifiedProperties();

        // glowing track under the balls
        var mb = new MB(1);
        const int rings = 220, sides = 6;
        float length = 0f;
        var pts = new List<Vector3>();
        for (int i = 0; i <= rings; i++) pts.Add(PathPoint(k, i / (float)rings) + Vector3.down * 0.62f);
        var verts = new List<Vector3>(); var tris = new List<int>();
        for (int i = 0; i <= rings; i++)
        {
            Vector3 t = (pts[Mathf.Min(i + 1, rings)] - pts[Mathf.Max(i - 1, 0)]).normalized;
            Vector3 side = Vector3.Cross(Vector3.up, t).normalized;
            Vector3 up = Vector3.Cross(t, side).normalized;
            for (int j = 0; j < sides; j++)
            {
                float a = j * Mathf.PI * 2f / sides;
                verts.Add(pts[i] + (side * Mathf.Cos(a) + up * Mathf.Sin(a)) * 0.09f);
            }
            if (i > 0) length += (pts[i] - pts[i - 1]).magnitude;
        }
        for (int i = 0; i < rings; i++)
            for (int j = 0; j < sides; j++)
            {
                int a = i * sides + j, b = i * sides + (j + 1) % sides, c = a + sides, d = b + sides;
                Vector3 center = pts[i];
                Vector3 outward = verts[a] - center;
                if (Vector3.Dot(Vector3.Cross(verts[b] - verts[a], verts[c] - verts[a]), outward) > 0f)
                { tris.AddRange(new[] { a, b, c, b, d, c }); }
                else { tris.AddRange(new[] { a, c, b, b, c, d }); }
            }
        var track = new Mesh { name = "Track_" + k, indexFormat = IndexFormat.UInt32 };
        track.SetVertices(verts); track.SetTriangles(tris, 0);
        track.RecalculateNormals(); track.RecalculateBounds();
        track = SaveMesh(track);
        Inst("Track", track, new[] { M.track[k] }, go.transform, Vector3.zero, Quaternion.identity, Vector3.one, false);

        // portal ring at the start of the path
        Vector3 start = PathPoint(k, 0f);
        Vector3 tangent = (PathPoint(k, 0.01f) - start).normalized;
        var portal = Inst("Portal", MakePortalMesh(k), new[] { M.portal[k] }, go.transform, start, Quaternion.LookRotation(tangent), Vector3.one, false);
        portal.AddComponent<Spin>();
        var spin = new SerializedObject(portal.GetComponent<Spin>());
        spin.FindProperty("degreesPerSecond").vector3Value = new Vector3(0f, 0f, 35f);
        spin.ApplyModifiedProperties();
        MakeLight("PortalLight", go.transform, start + tangent * 3f, PathColors[k], 60000f, 40f);
        return tm;
    }

    static Mesh MakePortalMesh(int k)
    {
        var mb = new MB(1);
        int n = 20;
        for (int i = 0; i < n; i++)
        {
            float a = i * Mathf.PI * 2f / n;
            Quaternion r = Quaternion.Euler(0f, 0f, a * Mathf.Rad2Deg);
            mb.Box(r * new Vector3(0f, 3.4f, 0f), r, new Vector3(0.7f, 1.4f + (i % 2) * 0.8f, 0.7f), 0);
        }
        return mb.ToMesh("Portal_" + k);
    }

    // ============================================================ space scenery
    static void BuildSkyObjects(Transform root, Mats M)
    {
        var rng = new System.Random(11);

        // stars + nebula dust: thousands of tiny emissive boxes on a huge sphere (no cubemap needed)
        var mb = new MB(6); // 0 white stars, 1 warm stars, 2..5 dust colours
        for (int i = 0; i < 2600; i++)
        {
            Vector3 d = RandDir(rng);
            float s = 1.2f + (float)Math.Pow(rng.NextDouble(), 3) * 4f;
            mb.Box(d * 900f, UnityEngine.Random.rotation, new Vector3(s, s, s), rng.NextDouble() < 0.18 ? 1 : 0);
        }
        int dust = 0, tries = 0;
        while (dust < 16000 && tries++ < 400000)
        {
            Vector3 d = RandDir(rng);
            float n1 = Mathf.PerlinNoise(d.x * 2.4f + 7f, d.y * 2.4f + d.z * 2.4f + 3f);
            float n2 = Mathf.PerlinNoise(d.z * 5f + 11f, d.x * 5f + d.y * 2f);
            float density = n1 * 0.75f + n2 * 0.25f;
            if (density < 0.56f || rng.NextDouble() > (density - 0.5f) * 3f) continue;
            float hue = Mathf.PerlinNoise(d.x * 1.3f + 20f, d.z * 1.3f + d.y);
            int sub = hue < 0.3f ? 2 : hue < 0.55f ? 3 : hue < 0.8f ? 4 : 5;
            float s = 1.8f + (float)rng.NextDouble() * 3.2f;
            mb.Box(d * (860f + (float)rng.NextDouble() * 60f), UnityEngine.Random.rotation, new Vector3(s, s, s), sub);
            dust++;
        }
        var starMesh = mb.ToMesh("StarField");
        Inst("StarField", starMesh, new[] { M.starWhite, M.starWarm, M.dust[0], M.dust[1], M.dust[2], M.dust[3] }, root, Vector3.zero, Quaternion.identity, Vector3.one, false);

        // ringed gas giant
        Vector3 planetPos = new Vector3(-380f, 110f, 450f);
        var planet = Prim("Planet", PrimitiveType.Sphere, root, planetPos, Vector3.one * 150f, M.planet);
        planet.AddComponent<Spin>();
        var ring = Inst("PlanetRing", MakeAnnulus("PlanetRing", 1.35f, 2.3f, 96, true), new[] { M.ring }, root, planetPos,
                        Quaternion.Euler(18f, 20f, 12f), Vector3.one * 75f, false);
        Prim("Moon", PrimitiveType.Sphere, root, new Vector3(300f, 40f, 330f), Vector3.one * 55f, M.moon);

        // asteroid field
        var rocks = new Mesh[5];
        for (int i = 0; i < rocks.Length; i++) rocks[i] = MakeRock(50 + i, 0.75f);
        Transform field = new GameObject("Asteroids").transform;
        field.SetParent(root, false);
        for (int i = 0; i < 110; i++)
        {
            Vector3 d = RandDir(rng);
            float r = 75f + (float)rng.NextDouble() * 190f;
            Vector3 p = d * r; p.y *= 0.55f;
            float s = 2f + (float)Math.Pow(rng.NextDouble(), 2) * 16f;
            var a = Inst("Asteroid", rocks[rng.Next(rocks.Length)], new[] { M.rock }, field, p, UnityEngine.Random.rotation, new Vector3(s, s * 0.8f, s));
            var sp = new SerializedObject(a.AddComponent<Spin>());
            sp.FindProperty("degreesPerSecond").vector3Value = new Vector3((float)rng.NextDouble() * 6f, (float)rng.NextDouble() * 6f, (float)rng.NextDouble() * 4f);
            sp.ApplyModifiedProperties();
        }
    }

    static Vector3 RandDir(System.Random rng)
    {
        float z = (float)(rng.NextDouble() * 2 - 1), a = (float)(rng.NextDouble() * Mathf.PI * 2);
        float r = Mathf.Sqrt(1f - z * z);
        return new Vector3(r * Mathf.Cos(a), z, r * Mathf.Sin(a));
    }

    static void BuildPlatform(Transform root, Mats M)
    {
        Prim("Platform", PrimitiveType.Cylinder, root, new Vector3(0f, -0.3f, 0f), new Vector3(13f, 0.3f, 13f), M.metal);
        Inst("NeonRing", MakeAnnulus("NeonRing", 5.9f, 6.3f, 72, false), new[] { M.neon }, root, new Vector3(0f, 0.02f, 0f), Quaternion.identity, Vector3.one, false);
        Inst("InnerRing", MakeAnnulus("InnerRing", 2.4f, 2.55f, 72, false), new[] { M.neon }, root, new Vector3(0f, 0.02f, 0f), Quaternion.identity, Vector3.one, false);
        var chunk = MakeRock(777, 1.3f);
        Inst("IslandRock", chunk, new[] { M.rock }, root, new Vector3(0f, -5.5f, 0f), Quaternion.Euler(180f, 0f, 0f), new Vector3(13f, 9f, 13f));
        MakeLight("PlatformGlow", root, new Vector3(0f, 0.8f, 0f), new Color(0.4f, 0.8f, 1f), 9000f, 12f);
    }

    // ============================================================ coin + director
    static GameObject MakeCoinPrefab(Mats M)
    {
        var rootGo = new GameObject("Coin");
        rootGo.AddComponent<Coin>();
        var disc = Prim("Disc", PrimitiveType.Cylinder, rootGo.transform, Vector3.zero, new Vector3(0.9f, 0.06f, 0.9f), M.gold);
        disc.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
        var rim = Prim("Rim", PrimitiveType.Cylinder, rootGo.transform, Vector3.zero, new Vector3(1.0f, 0.045f, 1.0f), M.goldDark);
        rim.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
        rim.transform.localPosition = new Vector3(0f, 0f, 0.001f);
        string path = Dir + "/Coin.prefab";
        var prefab = PrefabUtility.SaveAsPrefabAsset(rootGo, path);
        Object.DestroyImmediate(rootGo);
        return prefab;
    }

    static void BuildDirector(Transform root, TargetManagement[] managers, GameObject coin)
    {
        var go = new GameObject("GameDirector");
        var gd = go.AddComponent<GameDirector>();
        var so = new SerializedObject(gd);

        var paths = so.FindProperty("paths");
        paths.arraySize = managers.Length;
        for (int i = 0; i < managers.Length; i++) paths.GetArrayElementAtIndex(i).objectReferenceValue = managers[i];

        int[][] balls = { new[] { 40, 0, 0 }, new[] { 36, 36, 0 }, new[] { 34, 34, 34 } };
        float[] speed = { 2.2f, 2.6f, 3.0f };   // base speed; each chain also surges/calms (see TargetManagement pacing)
        int[] colors = { 4, 5, 5 };
        var waves = so.FindProperty("waves");
        waves.arraySize = 3;
        for (int w = 0; w < 3; w++)
        {
            var el = waves.GetArrayElementAtIndex(w);
            var arr = el.FindPropertyRelative("ballsPerPath");
            arr.arraySize = 3;
            for (int i = 0; i < 3; i++) arr.GetArrayElementAtIndex(i).intValue = balls[w][i];
            el.FindPropertyRelative("chainSpeed").floatValue = speed[w];
            el.FindPropertyRelative("colors").intValue = colors[w];
        }
        so.FindProperty("coinPrefab").objectReferenceValue = coin;
        so.ApplyModifiedProperties();

        var player = Object.FindAnyObjectByType<PlayerScript>();
        if (player != null)
        {
            var pso = new SerializedObject(player);
            pso.FindProperty("targetManagement").objectReferenceValue = managers[0];
            pso.ApplyModifiedProperties();
        }
    }

    // ============================================================ lights + post
    static void BuildLightingAndPost(Transform root)
    {
        Light sun = null;
        foreach (var l in Object.FindObjectsByType<Light>(FindObjectsInactive.Include))
            if (l.type == LightType.Directional) { sun = l; break; }
        Vector3 toPlanet = new Vector3(-380f, 110f, 450f).normalized;
        if (sun != null)
        {
            sun.gameObject.SetActive(true);
            sun.transform.rotation = Quaternion.LookRotation(-toPlanet);
            sun.useColorTemperature = true; sun.colorTemperature = 7500f; sun.color = Color.white;
            sun.shadows = LightShadows.Soft;
            sun.GetComponent<HDAdditionalLightData>().SetIntensity(30000f, LightUnit.Lux);
        }

        var fillGo = new GameObject("Fill Light");
        fillGo.transform.SetParent(root, false);
        fillGo.transform.rotation = Quaternion.LookRotation(new Vector3(0.5f, -0.25f, 0.8f));
        var hd = fillGo.AddComponent<HDAdditionalLightData>();
        var fill = fillGo.GetComponent<Light>();
        fill.type = LightType.Directional; fill.color = new Color(0.45f, 0.35f, 1f); fill.shadows = LightShadows.None;
        hd.SetIntensity(9000f, LightUnit.Lux);

        const string profilePath = Dir + "/SpaceVolume.asset";
        AssetDatabase.DeleteAsset(profilePath);
        var profile = ScriptableObject.CreateInstance<VolumeProfile>();
        AssetDatabase.CreateAsset(profile, profilePath);
        T Add<T>() where T : VolumeComponent { var c = profile.Add<T>(false); AssetDatabase.AddObjectToAsset(c, profile); return c; }

        Add<VisualEnvironment>().skyType.Override(0); // no sky: the camera clear colour + star geometry is the "skybox"
        var fog = Add<Fog>(); fog.enabled.Override(false);
        var exp = Add<Exposure>(); exp.mode.Override(ExposureMode.Fixed); exp.fixedExposure.Override(11.2f);
        Add<Tonemapping>().mode.Override(TonemappingMode.ACES);
        var bloom = Add<Bloom>(); bloom.intensity.Override(0.7f); bloom.threshold.Override(0.85f); bloom.scatter.Override(0.72f);
        var col = Add<ColorAdjustments>(); col.contrast.Override(14f); col.saturation.Override(16f);
        var vig = Add<Vignette>(); vig.intensity.Override(0.3f); vig.smoothness.Override(0.5f);
        Add<ChromaticAberration>().intensity.Override(0.06f);
        Add<ScreenSpaceAmbientOcclusion>().intensity.Override(0.8f);
        EditorUtility.SetDirty(profile);

        var go = new GameObject("Space Volume");
        go.transform.SetParent(root, false);
        var vol = go.AddComponent<Volume>();
        vol.isGlobal = true; vol.priority = 10f; vol.sharedProfile = profile;

        var cam = Object.FindAnyObjectByType<Camera>();
        if (cam != null)
        {
            cam.farClipPlane = 3000f;
            var hdc = cam.GetComponent<HDAdditionalCameraData>();
            if (hdc != null)
            {
                hdc.clearColorMode = HDAdditionalCameraData.ClearColorMode.Color;
                hdc.backgroundColorHDR = new Color(0.004f, 0.003f, 0.014f);
                hdc.antialiasing = HDAdditionalCameraData.AntialiasingMode.SubpixelMorphologicalAntiAliasing;
            }
        }
    }

    // ============================================================ materials
    class Mats
    {
        public Material starWhite, starWarm, planet, ring, moon, rock, metal, neon, gold, goldDark;
        public Material[] dust = new Material[4], track = new Material[3], portal = new Material[3];
    }

    static Material Mat(string name, Color c, float smooth, float metallic = 0f, Texture2D map = null)
    {
        string path = Dir + "/Materials/" + name + ".mat";
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (m == null) { m = new Material(Shader.Find("HDRP/Lit")); AssetDatabase.CreateAsset(m, path); }
        m.SetColor("_BaseColor", c);
        m.SetFloat("_Smoothness", smooth);
        m.SetFloat("_Metallic", metallic);
        m.SetTexture("_BaseColorMap", map);
        m.enableInstancing = true;
        HDMaterial.ValidateMaterial(m);
        EditorUtility.SetDirty(m);
        return m;
    }

    static Material Glow(string name, Color c, float nits, Color? baseColor = null)
    {
        var m = Mat(name, baseColor ?? c * 0.15f, 0.2f);
        m.SetFloat("_UseEmissiveIntensity", 1f);
        m.SetColor("_EmissiveColorLDR", c);
        m.SetColor("_EmissiveColor", c * nits);
        m.SetFloat("_EmissiveIntensityUnit", 0f);
        m.SetFloat("_EmissiveIntensity", nits);
        HDMaterial.ValidateMaterial(m);
        EditorUtility.SetDirty(m);
        return m;
    }

    static Texture2D Tex(string name, int w, int h, Func<int, int, Color> f)
    {
        var t = new Texture2D(w, h, TextureFormat.RGBA32, false);
        for (int y = 0; y < h; y++) for (int x = 0; x < w; x++) t.SetPixel(x, y, f(x, y));
        t.Apply();
        string path = Dir + "/Textures/" + name + ".png";
        System.IO.File.WriteAllBytes(path, t.EncodeToPNG());
        Object.DestroyImmediate(t);
        AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
        return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
    }

    static Mats MakeMaterials()
    {
        var M = new Mats();
        // gas giant: horizontal bands with swirling noise (seamless around the equator)
        var planetTex = Tex("Planet", 512, 256, (x, y) =>
        {
            float u = x / 512f, v = y / 256f, th = u * Mathf.PI * 2f;
            float n = Mathf.PerlinNoise(Mathf.Cos(th) * 2.5f + 10f, Mathf.Sin(th) * 2.5f + v * 9f);
            float band = 0.5f + 0.5f * Mathf.Sin(v * Mathf.PI * 11f + n * 3.2f);
            Color a = new Color(0.86f, 0.55f, 0.30f), b = new Color(0.97f, 0.88f, 0.70f), c = new Color(0.55f, 0.30f, 0.22f);
            Color col = Color.Lerp(Color.Lerp(a, b, band), c, Mathf.SmoothStep(0.55f, 0.85f, n) * 0.6f);
            return col;
        });
        var ringTex = Tex("PlanetRing", 256, 8, (x, y) =>
        {
            float u = x / 256f;
            float n = Mathf.PerlinNoise(u * 38f, 3f);
            float gap = Mathf.SmoothStep(0.30f, 0.34f, Mathf.Abs(Mathf.Sin(u * 17f)));
            float k = 0.45f + 0.55f * n * gap;
            return new Color(0.82f * k, 0.72f * k, 0.55f * k);
        });
        var moonTex = Tex("Moon", 256, 128, (x, y) =>
        {
            float u = x / 256f, v = y / 128f, th = u * Mathf.PI * 2f;
            float n = Mathf.PerlinNoise(Mathf.Cos(th) * 4f + 5f, Mathf.Sin(th) * 4f + v * 8f);
            float k = 0.45f + 0.4f * n;
            return new Color(0.62f * k + 0.1f, 0.64f * k + 0.1f, 0.72f * k + 0.1f);
        });

        M.planet = Mat("Planet", Color.white, 0.08f, 0f, planetTex);
        M.ring = Mat("PlanetRing", Color.white, 0.05f, 0f, ringTex);
        M.moon = Mat("Moon", Color.white, 0.05f, 0f, moonTex);
        M.rock = Mat("Asteroid", new Color(0.35f, 0.34f, 0.42f), 0.15f);
        M.metal = Mat("Platform", new Color(0.13f, 0.14f, 0.2f), 0.75f, 0.7f);
        M.neon = Glow("Neon", new Color(0.3f, 0.85f, 1f), 4500f);
        M.gold = Mat("CoinGold", new Color(1f, 0.78f, 0.2f), 0.85f, 1f);
        M.gold.SetFloat("_UseEmissiveIntensity", 1f);
        M.gold.SetColor("_EmissiveColorLDR", new Color(1f, 0.7f, 0.15f));
        M.gold.SetColor("_EmissiveColor", new Color(1f, 0.7f, 0.15f) * 600f);
        M.gold.SetFloat("_EmissiveIntensityUnit", 0f); M.gold.SetFloat("_EmissiveIntensity", 600f);
        HDMaterial.ValidateMaterial(M.gold);
        M.goldDark = Mat("CoinRim", new Color(0.75f, 0.5f, 0.1f), 0.6f, 1f);
        M.starWhite = Glow("StarWhite", new Color(0.9f, 0.95f, 1f), 9000f, Color.black);
        M.starWarm = Glow("StarWarm", new Color(1f, 0.8f, 0.55f), 8000f, Color.black);
        Color[] dust = { new Color(0.45f, 0.2f, 0.9f), new Color(0.15f, 0.4f, 1f), new Color(0.95f, 0.2f, 0.65f), new Color(0.1f, 0.7f, 0.8f) };
        for (int i = 0; i < 4; i++) M.dust[i] = Glow("Dust" + i, dust[i], 800f, Color.black);
        for (int k = 0; k < 3; k++)
        {
            M.track[k] = Glow("Track" + k, PathColors[k], 3500f);
            M.portal[k] = Glow("Portal" + k, PathColors[k], 6000f);
        }
        return M;
    }

    // ============================================================ mesh helpers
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
            v.Add(a); v.Add(b); v.Add(c);
            n.Add(nrm); n.Add(nrm); n.Add(nrm);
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
            return SaveMesh(m);
        }
    }

    static Mesh SaveMesh(Mesh m)
    {
        string path = Dir + "/Meshes/" + m.name + ".asset";
        AssetDatabase.DeleteAsset(path);
        AssetDatabase.CreateAsset(m, path);
        return AssetDatabase.LoadAssetAtPath<Mesh>(path);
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
                float th = Mathf.PI * i / lat, ph = 2f * Mathf.PI * j / lon;
                float rad = 0.5f * (0.78f + (float)rng.NextDouble() * 0.44f);
                if (i == 0 || i == lat) rad = 0.45f;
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

    // flat ring in the XZ plane; uv.x runs from inner to outer radius
    static Mesh MakeAnnulus(string name, float inner, float outer, int segs, bool doubleSided)
    {
        var v = new List<Vector3>(); var uv = new List<Vector2>(); var t = new List<int>();
        for (int i = 0; i <= segs; i++)
        {
            float a = i * Mathf.PI * 2f / segs;
            Vector3 d = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
            v.Add(d * inner); uv.Add(new Vector2(0f, 0f));
            v.Add(d * outer); uv.Add(new Vector2(1f, 1f));
        }
        for (int i = 0; i < segs; i++)
        {
            int a = i * 2, b = a + 1, c = a + 2, d = a + 3;
            Vector3 up = Vector3.Cross(v[c] - v[a], v[b] - v[a]);
            bool upFacing = up.y > 0f;
            if (upFacing) t.AddRange(new[] { a, c, b, b, c, d }); else t.AddRange(new[] { a, b, c, b, d, c });
            if (doubleSided)
            {
                if (upFacing) t.AddRange(new[] { a, b, c, b, d, c }); else t.AddRange(new[] { a, c, b, b, c, d });
            }
        }
        var m = new Mesh { name = name, indexFormat = IndexFormat.UInt32 };
        m.SetVertices(v); m.SetUVs(0, uv); m.SetTriangles(t, 0);
        m.RecalculateNormals(); m.RecalculateBounds();
        return SaveMesh(m);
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
        g.transform.localPosition = pos;
        g.transform.localScale = scale;
        g.GetComponent<MeshRenderer>().sharedMaterial = m;
        return g;
    }

    static Light MakeLight(string name, Transform parent, Vector3 worldPos, Color color, float lumen, float range)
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

    static void EnsureFolder(string parent, string name)
    {
        if (!AssetDatabase.IsValidFolder(parent + "/" + name)) AssetDatabase.CreateFolder(parent, name);
    }
}

