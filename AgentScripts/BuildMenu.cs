using System.Collections.Generic;
using UnityEditor;
using UnityEditor.Rendering.HighDefinition;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;
using Object = UnityEngine.Object;

/// <summary>Gradi teren glavnog menija: hram (zemlja) -> vulkan (brdo) -> svemir (visoko). Može da se pokrene ponovo.</summary>
public static class BuildMenu
{
    const string Dir = "Assets/Menu";

    static float SS(float a, float b, float x) => Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(a, b, x));
    static float H(float x, float z) =>
        SS(-8f, 16f, z) * (15f * SS(16f, 24f, x) + 22f * SS(36f, 44f, x)) + 0.35f * Mathf.PerlinNoise(x * 0.12f + 3f, z * 0.12f + 9f) * (1f - SS(10f, 14f, x) * 0f);

    public static string Go()
    {
        if (!AssetDatabase.IsValidFolder(Dir)) AssetDatabase.CreateFolder("Assets", "Menu");
        AssetDatabase.DeleteAsset(Dir + "/Meshes"); AssetDatabase.CreateFolder(Dir, "Meshes");
        if (!AssetDatabase.IsValidFolder(Dir + "/Materials")) AssetDatabase.CreateFolder(Dir, "Materials");

        var sc = EditorSceneManager.OpenScene("Assets/Scenes/MainMenu.unity", OpenSceneMode.Single);
        foreach (var n in new[] { "Canvas", "Svet", "MeniKontroler" }) { var o = GameObject.Find(n); if (o != null) Object.DestroyImmediate(o); }
        var cam = Object.FindAnyObjectByType<Camera>();
        var zaba = GameObject.Find("Zaba").transform;
        zaba.position = Vector3.zero; zaba.rotation = Quaternion.identity; zaba.localScale = Vector3.one * 2f;

        Transform svet = new GameObject("Svet").transform;
        BuildTerrain(svet);
        BuildTemple(svet);
        BuildPalms(svet);
        BuildVolcano(svet);
        BuildSpace(svet);
        BuildSkyClouds(svet);
        BuildAtmosphere(svet, cam);

        // ----- pozicije kamere, sidra za kartice i putanje skokova
        var poz = new GameObject("PozicijeKamere").transform; poz.SetParent(svet, false);
        var naslov = Marker("Naslov", poz, new Vector3(-7f, 3.4f, -23f)); naslov.rotation = Quaternion.LookRotation(new Vector3(-4f, 2.8f, 0f) - naslov.position);
        var izbor = Marker("Izbor", poz, new Vector3(22f, 46f, -105f)); izbor.rotation = Quaternion.LookRotation(new Vector3(22f, 14f, 12f) - izbor.position);
        var sidra = new[] { Marker("Sidro_Nivo1", poz, new Vector3(12f, 4f, 7f)), Marker("Sidro_Nivo2", poz, new Vector3(29f, 25f, 18f)), Marker("Sidro_Nivo3", poz, new Vector3(52f, 40f, 24f)) };

        var skokovi = new GameObject("PutanjeSkokova").transform; skokovi.SetParent(svet, false);
        var p1 = Route("Nivo1", skokovi, new[] { P(4.5f, -1f), P(9f, 0.5f), P(12f, 2.8f) });
        var p2 = Route("Nivo2", skokovi, new[] { P(10f, -1f), P(19f, 4f), P(25f, 8f), new Vector3(29f, H(29f, 12f) + 2.4f, 12.5f) });
        var p3 = Route("Nivo3", skokovi, new[] { P(10f, -1f), P(22f, 3f), P(34f, 5f), P(42f, 7f), new Vector3(52f, 44f, 24f) });

        var ctrlGo = new GameObject("MeniKontroler");
        var mc = ctrlGo.AddComponent<MenuController>();
        var so = new SerializedObject(mc);
        so.FindProperty("cam").objectReferenceValue = cam;
        so.FindProperty("zaba").objectReferenceValue = zaba;
        so.FindProperty("pozicijaNaslov").objectReferenceValue = naslov;
        so.FindProperty("fovNaslov").floatValue = 60f; so.FindProperty("fovIzbor").floatValue = 30f;
        so.FindProperty("pozicijaIzbor").objectReferenceValue = izbor;
        Fill(so.FindProperty("sidraNivoa"), sidra);
        Fill(so.FindProperty("putanja1"), p1); Fill(so.FindProperty("putanja2"), p2); Fill(so.FindProperty("putanja3"), p3);
        so.ApplyModifiedProperties();

        EditorSceneManager.MarkSceneDirty(sc);
        EditorSceneManager.SaveScene(sc);
        AssetDatabase.SaveAssets();
        return "meni gotov";
    }

    static Vector3 P(float x, float z) => new Vector3(x, H(x, z), z);
    static Transform Marker(string n, Transform parent, Vector3 pos) { var g = new GameObject(n); g.transform.SetParent(parent, false); g.transform.position = pos; return g.transform; }
    static Transform[] Route(string n, Transform parent, Vector3[] pts)
    {
        var root = new GameObject(n).transform; root.SetParent(parent, false);
        var r = new Transform[pts.Length];
        for (int i = 0; i < pts.Length; i++) r[i] = Marker("Tacka_" + (i + 1), root, pts[i]);
        return r;
    }
    static void Fill(SerializedProperty p, Transform[] t) { p.arraySize = t.Length; for (int i = 0; i < t.Length; i++) p.GetArrayElementAtIndex(i).objectReferenceValue = t[i]; }

    // ============================================================ teren
    static void BuildTerrain(Transform root)
    {
        const float x0 = -90f, x1 = 110f, z0 = -150f, z1 = 110f, cell = 2f;
        int nx = Mathf.RoundToInt((x1 - x0) / cell), nz = Mathf.RoundToInt((z1 - z0) / cell);
        var v = new List<Vector3>(); var uv = new List<Vector2>();
        for (int j = 0; j <= nz; j++) for (int i = 0; i <= nx; i++)
        {
            float x = x0 + i * cell, z = z0 + j * cell;
            v.Add(new Vector3(x, H(x, z), z)); uv.Add(new Vector2(x * 0.08f, z * 0.08f));
        }
        var sub = new List<int>[] { new List<int>(), new List<int>(), new List<int>() };
        for (int j = 0; j < nz; j++) for (int i = 0; i < nx; i++)
        {
            int a = j * (nx + 1) + i, b = a + 1, c = a + nx + 1, d = c + 1;
            float cx = (v[a].x + v[d].x) * 0.5f;
            var t = sub[cx < 16f ? 0 : cx < 40f ? 1 : 2];
            Tri(t, v, a, c, b); Tri(t, v, b, c, d);
        }
        var m = new Mesh { name = "Teren", indexFormat = IndexFormat.UInt32 };
        m.SetVertices(v); m.SetUVs(0, uv); m.subMeshCount = 3;
        for (int s = 0; s < 3; s++) m.SetTriangles(sub[s], s);
        m.RecalculateNormals(); m.RecalculateBounds();
        AssetDatabase.CreateAsset(m, Dir + "/Meshes/Teren.asset");
        var mats = new[] { L("Assets/Level1/Materials/Ground_Grass.mat"), L("Assets/Level2/Materials/Rock.mat"), L("Assets/Level3/Materials/Asteroid.mat") };
        Inst("Teren", m, mats, root, Vector3.zero, 0f, Vector3.one);
        var disc = GameObject.CreatePrimitive(PrimitiveType.Cylinder); Object.DestroyImmediate(disc.GetComponent<Collider>());
        disc.name = "DalekoTlo"; disc.transform.SetParent(root, false); disc.transform.position = new Vector3(0f, -0.6f, 0f); disc.transform.localScale = new Vector3(3000f, 0.5f, 3000f);
        disc.GetComponent<MeshRenderer>().sharedMaterial = mats[0];
    }

    static void Tri(List<int> t, List<Vector3> v, int a, int b, int c)
    {
        if (Vector3.Cross(v[b] - v[a], v[c] - v[a]).y >= 0f) t.AddRange(new[] { a, b, c }); else t.AddRange(new[] { a, c, b });
    }

    // ============================================================ nivo 1: hram + palme
    static void BuildTemple(Transform root)
    {
        var mesh = AssetDatabase.LoadAssetAtPath<Mesh>("Assets/Level1/Meshes/Temple.asset");
        var mats = new[] { L("Assets/Level1/Materials/Stone.mat"), L("Assets/Level1/Materials/DarkStone.mat") };
        Inst("Hram", mesh, mats, root, new Vector3(12f, H(12f, 10f) - 0.1f, 10f), 180f, Vector3.one * 1.2f);
        // topla svetlost kod stepenica
        MakeLight("HramSvetlo", root, new Vector3(12f, 3f, 1.5f), new Color(1f, 0.7f, 0.35f), 30000f, 14f);
    }

    static void BuildPalms(Transform root)
    {
        var palms = new List<Mesh>();
        for (int i = 100; i <= 105; i++) palms.Add(AssetDatabase.LoadAssetAtPath<Mesh>("Assets/Level1/Meshes/Palm_" + i + ".asset"));
        var mats = new[] { L("Assets/Level1/Materials/Trunk.mat"), L("Assets/Level1/Materials/Leaf.mat"), L("Assets/Level1/Materials/Coconut.mat") };
        var rng = new System.Random(4);
        var parent = new GameObject("Palme").transform; parent.SetParent(root, false);
        int placed = 0, tries = 0;
        while (placed < 26 && tries++ < 500)
        {
            float x = -24f + (float)rng.NextDouble() * 46f, z = 4f + (float)rng.NextDouble() * 34f;
            if (z < 9f && x > -8f && x < 17f) continue;                   // ne smeta žabi ni putu
            if (Vector2.Distance(new Vector2(x, z), new Vector2(12f, 10f)) < 8f) continue;   // ni hramu
            float s = 0.9f + (float)rng.NextDouble() * 0.7f;
            Inst("Palma", palms[rng.Next(palms.Count)], mats, parent, new Vector3(x, H(x, z) - 0.1f, z), (float)rng.NextDouble() * 360f, Vector3.one * s);
            placed++;
        }
    }

    // ============================================================ nivo 2: vulkan na brdu
    static void BuildVolcano(Transform root)
    {
        var cone = AssetDatabase.LoadAssetAtPath<Mesh>("Assets/Level2/Meshes/VolcanoCone.asset");
        // izvorna kupa je (poluprečnik 135, visina 100), centar u (0,0,250): vraćamo je u (0,0,0) pomeranjem pivota preko roditelja
        var holder = new GameObject("Vulkan").transform; holder.SetParent(root, false);
        float baseY = H(29f, 22f);
        holder.position = new Vector3(29f, baseY - 0.2f, 22f);
        var g = Inst("Kupa", cone, new[] { L("Assets/Level2/Materials/Rock.mat") }, holder, Vector3.zero, 0f, new Vector3(0.17f, 0.11f, 0.17f));
        g.transform.localPosition = new Vector3(0f, 0f, -250f * 0.17f);
        float craterY = 100f * Mathf.Pow(1f - 17f / 135f, 1.3f) * 0.11f;
        var lava = GameObject.CreatePrimitive(PrimitiveType.Cylinder); Object.DestroyImmediate(lava.GetComponent<Collider>());
        lava.name = "Lava"; lava.transform.SetParent(holder, false);
        lava.transform.localPosition = new Vector3(0f, craterY - 0.5f, 0f); lava.transform.localScale = new Vector3(5f, 0.2f, 5f);
        lava.GetComponent<MeshRenderer>().sharedMaterial = L("Assets/Level2/Materials/LavaGlow.mat");
        for (int i = 0; i < 6; i++)
        {
            var s = GameObject.CreatePrimitive(PrimitiveType.Sphere); Object.DestroyImmediate(s.GetComponent<Collider>());
            s.name = "Dim"; s.transform.SetParent(holder, false);
            s.transform.localPosition = new Vector3(Mathf.Sin(i * 1.7f) * 1.2f + i * 0.6f, craterY + 2f + i * 2.4f, Mathf.Cos(i * 2.1f));
            s.transform.localScale = Vector3.one * (2.4f + i * 0.7f);
            s.GetComponent<MeshRenderer>().sharedMaterial = L("Assets/Level2/Materials/Ash.mat");
        }
        MakeLight("LavaSvetlo", holder, holder.position + new Vector3(0f, craterY + 3f, 0f), new Color(1f, 0.4f, 0.1f), 200000f, 40f);
        // lava reka niz brdo ka žabi (ravne trake kao u nivou)
        var lavaMat = L("Assets/Level2/Materials/Lava.mat");
        var pts = new List<Vector3>();
        for (int i = 0; i <= 24; i++) { float t = i / 24f; float x = Mathf.Lerp(29f, 20f, t) + Mathf.Sin(t * 8f) * 1.2f, z = Mathf.Lerp(14f, 3f, t); pts.Add(new Vector3(x, H(x, z) + 0.15f, z)); }
        Ribbon("LavaReka", pts, 1.6f, lavaMat, root);
    }

    static void Ribbon(string name, List<Vector3> pts, float width, Material mat, Transform parent)
    {
        var v = new List<Vector3>(); var uv = new List<Vector2>(); var t = new List<int>();
        float dist = 0f;
        for (int i = 0; i < pts.Count; i++)
        {
            Vector3 tan = pts[Mathf.Min(i + 1, pts.Count - 1)] - pts[Mathf.Max(i - 1, 0)]; tan.y = 0f; tan.Normalize();
            Vector3 side = Vector3.Cross(Vector3.up, tan);
            if (i > 0) dist += (pts[i] - pts[i - 1]).magnitude;
            v.Add(pts[i] - side * width * 0.5f); uv.Add(new Vector2(0f, dist * 0.2f));
            v.Add(pts[i] + side * width * 0.5f); uv.Add(new Vector2(1f, dist * 0.2f));
        }
        for (int i = 0; i < pts.Count - 1; i++) { int a = i * 2, b = a + 1, c = a + 2, d = a + 3; Tri(t, v, a, b, c); Tri(t, v, b, d, c); }
        var m = new Mesh { name = name }; m.SetVertices(v); m.SetUVs(0, uv); m.SetTriangles(t, 0); m.RecalculateNormals(); m.RecalculateBounds();
        AssetDatabase.CreateAsset(m, Dir + "/Meshes/" + name + ".asset");
        Inst(name, m, new[] { mat }, parent, Vector3.zero, 0f, Vector3.one, false);
    }

    // ============================================================ nivo 3: svemir
    static void BuildSpace(Transform root)
    {
        var plat = GameObject.CreatePrimitive(PrimitiveType.Cylinder); Object.DestroyImmediate(plat.GetComponent<Collider>());
        plat.name = "SvemirskaPlatforma"; plat.transform.SetParent(root, false);
        plat.transform.position = new Vector3(52f, 37f, 24f); plat.transform.localScale = new Vector3(11f, 0.25f, 11f);
        plat.GetComponent<MeshRenderer>().sharedMaterial = L("Assets/Level3/Materials/Platform.mat");
        Inst("NeonPrsten", AssetDatabase.LoadAssetAtPath<Mesh>("Assets/Level3/Meshes/NeonRing.asset"), new[] { L("Assets/Level3/Materials/Neon.mat") }, root, new Vector3(52f, 37.4f, 24f), 0f, Vector3.one * 1.3f, false);
        MakeLight("NeonSvetlo", root, new Vector3(52f, 39.5f, 24f), new Color(0.4f, 0.8f, 1f), 120000f, 22f);

        var planet = GameObject.CreatePrimitive(PrimitiveType.Sphere); Object.DestroyImmediate(planet.GetComponent<Collider>());
        planet.name = "Planeta"; planet.transform.SetParent(root, false);
        planet.transform.position = new Vector3(66f, 58f, 50f); planet.transform.localScale = Vector3.one * 20f;
        planet.GetComponent<MeshRenderer>().sharedMaterial = L("Assets/Level3/Materials/Planet.mat");
        Inst("PlanetaPrsten", AssetDatabase.LoadAssetAtPath<Mesh>("Assets/Level3/Meshes/PlanetRing.asset"), new[] { L("Assets/Level3/Materials/PlanetRing.mat") },
             root, planet.transform.position, 0f, Vector3.one * 10f, false).transform.rotation = Quaternion.Euler(18f, 20f, 12f);

        var rng = new System.Random(2);
        var rocks = new List<Mesh>();
        for (int i = 50; i <= 54; i++) rocks.Add(AssetDatabase.LoadAssetAtPath<Mesh>("Assets/Level3/Meshes/Rock_" + i + ".asset"));
        for (int i = 0; i < 14; i++)
            Inst("Asteroid", rocks[rng.Next(rocks.Count)], new[] { L("Assets/Level3/Materials/Asteroid.mat") }, root,
                 new Vector3(44f + (float)rng.NextDouble() * 30f, 40f + (float)rng.NextDouble() * 22f, 10f + (float)rng.NextDouble() * 38f), (float)rng.NextDouble() * 360f,
                 Vector3.one * (0.8f + (float)rng.NextDouble() * 2.4f));
    }

    // ============================================================ nebo: plavo (pravo nebo) -> crveni oblaci -> crni (svemir)
    static void BuildSkyClouds(Transform root)
    {
        var parent = new GameObject("Oblaci").transform; parent.SetParent(root, false);
        var red = Mat("OblakCrveni", new Color(0.8f, 0.07f, 0.05f), 0.1f, new Color(0.9f, 0.12f, 0.06f), 2400f);
        var black = Mat("OblakCrni", new Color(0.005f, 0.005f, 0.01f), 0.05f, Color.black, 0f);
        var star = Mat("Zvezda", Color.black, 0f, Color.white, 9000f);
        float[,] r = { { 22f, 20f, 12f }, { 26f, 34f, 14f }, { 30f, 48f, 15f }, { 34f, 26f, 13f }, { 36f, 42f, 14f }, { 28f, 62f, 14f }, { 24f, 46f, 12f }, { 38f, 58f, 13f }, { 32f, 16f, 11f }, { 20f, 34f, 11f } };
        for (int i = 0; i < r.GetLength(0); i++) Blob("Crveni", parent, new Vector3(r[i, 0], r[i, 1], 62f), r[i, 2] * 2f, red);
        float[,] b = { { 44f, 22f, 14f }, { 50f, 38f, 16f }, { 56f, 54f, 17f }, { 62f, 26f, 15f }, { 66f, 44f, 17f }, { 72f, 62f, 18f }, { 76f, 30f, 15f }, { 82f, 50f, 17f }, { 90f, 36f, 16f }, { 96f, 60f, 18f }, { 48f, 62f, 15f }, { 58f, 74f, 17f }, { 70f, 82f, 18f }, { 86f, 78f, 18f }, { 100f, 44f, 16f } };
        for (int i = 0; i < b.GetLength(0); i++) Blob("Crni", parent, new Vector3(b[i, 0], b[i, 1], 62f), b[i, 2] * 2f, black);
        var rng = new System.Random(6);
        var mb = new List<Vector3>();
        for (int i = 0; i < 160; i++)
        {
            var s = GameObject.CreatePrimitive(PrimitiveType.Cube); Object.DestroyImmediate(s.GetComponent<Collider>());
            s.name = "Zvezdica"; s.transform.SetParent(parent, false);
            s.transform.position = new Vector3(42f + (float)rng.NextDouble() * 60f, 22f + (float)rng.NextDouble() * 60f, 38f);
            s.transform.localScale = Vector3.one * (0.25f + (float)rng.NextDouble() * 0.35f);
            s.GetComponent<MeshRenderer>().sharedMaterial = star;
        }
    }

    static void Blob(string name, Transform parent, Vector3 pos, float size, Material m)
    {
        var s = GameObject.CreatePrimitive(PrimitiveType.Sphere); Object.DestroyImmediate(s.GetComponent<Collider>());
        s.name = name; s.transform.SetParent(parent, false); s.transform.position = pos; s.transform.localScale = new Vector3(size, size * 0.85f, size * 0.8f);
        var r = s.GetComponent<MeshRenderer>(); r.sharedMaterial = m; r.shadowCastingMode = ShadowCastingMode.Off;
    }

    // ============================================================ svetlo, sky, kamera
    static void BuildAtmosphere(Transform root, Camera cam)
    {
        Light sun = null;
        foreach (var l in Object.FindObjectsByType<Light>(FindObjectsInactive.Include)) if (l.type == LightType.Directional) { sun = l; break; }
        if (sun != null)
        {
            sun.transform.rotation = Quaternion.Euler(48f, -28f, 0f);
            sun.useColorTemperature = true; sun.colorTemperature = 5800f; sun.color = Color.white; sun.shadows = LightShadows.Soft;
            sun.GetComponent<HDAdditionalLightData>().SetIntensity(26000f, LightUnit.Lux);
        }
        const string profilePath = Dir + "/MeniVolume.asset";
        AssetDatabase.DeleteAsset(profilePath);
        var profile = ScriptableObject.CreateInstance<VolumeProfile>();
        AssetDatabase.CreateAsset(profile, profilePath);
        T Add<T>() where T : VolumeComponent { var c = profile.Add<T>(false); AssetDatabase.AddObjectToAsset(c, profile); return c; }
        Add<VisualEnvironment>().skyType.Override((int)SkyType.Gradient);
        var sky = Add<GradientSky>();
        sky.top.Override(new Color(0.12f, 0.36f, 0.85f)); sky.middle.Override(new Color(0.45f, 0.7f, 1f)); sky.bottom.Override(new Color(0.8f, 0.9f, 1f));
        sky.gradientDiffusion.Override(1.2f); sky.exposure.Override(11.2f);
        var fog = Add<Fog>(); fog.enabled.Override(true); fog.colorMode.Override(FogColorMode.ConstantColor); fog.color.Override(new Color(0.65f, 0.8f, 0.95f));
        fog.meanFreePath.Override(420f);
        var exp = Add<Exposure>(); exp.mode.Override(ExposureMode.Fixed); exp.fixedExposure.Override(11.2f);
        Add<Tonemapping>().mode.Override(TonemappingMode.ACES);
        var bloom = Add<Bloom>(); bloom.intensity.Override(0.5f); bloom.threshold.Override(0.9f);
        var vig = Add<Vignette>(); vig.intensity.Override(0.25f);
        EditorUtility.SetDirty(profile);
        var go = new GameObject("MeniVolume"); go.transform.SetParent(root, false);
        var vol = go.AddComponent<Volume>(); vol.isGlobal = true; vol.priority = 20f; vol.sharedProfile = profile;
        cam.farClipPlane = 600f;
        var hdc = cam.GetComponent<HDAdditionalCameraData>();
        if (hdc != null) hdc.clearColorMode = HDAdditionalCameraData.ClearColorMode.Sky;
    }

    // ============================================================ pomoćne
    static Material L(string path) => AssetDatabase.LoadAssetAtPath<Material>(path);

    static Material Mat(string name, Color c, float smooth, Color emissive, float nits)
    {
        string path = Dir + "/Materials/" + name + ".mat";
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (m == null) { m = new Material(Shader.Find("HDRP/Lit")); AssetDatabase.CreateAsset(m, path); }
        m.SetColor("_BaseColor", c); m.SetFloat("_Smoothness", smooth);
        if (nits > 0f)
        {
            m.SetFloat("_UseEmissiveIntensity", 1f); m.SetColor("_EmissiveColorLDR", emissive);
            m.SetColor("_EmissiveColor", emissive * nits); m.SetFloat("_EmissiveIntensityUnit", 0f); m.SetFloat("_EmissiveIntensity", nits);
        }
        HDMaterial.ValidateMaterial(m); EditorUtility.SetDirty(m); return m;
    }

    static GameObject Inst(string name, Mesh mesh, Material[] mats, Transform parent, Vector3 pos, float yaw, Vector3 scale, bool cast = true)
    {
        var g = new GameObject(name);
        g.transform.SetParent(parent, false);
        g.transform.SetPositionAndRotation(pos, Quaternion.Euler(0f, yaw, 0f));
        g.transform.localScale = scale;
        g.AddComponent<MeshFilter>().sharedMesh = mesh;
        var r = g.AddComponent<MeshRenderer>(); r.sharedMaterials = mats;
        if (!cast) r.shadowCastingMode = ShadowCastingMode.Off;
        return g;
    }

    static void MakeLight(string name, Transform parent, Vector3 pos, Color color, float lumen, float range)
    {
        var g = new GameObject(name); g.transform.SetParent(parent, false); g.transform.position = pos;
        var hd = g.AddComponent<HDAdditionalLightData>();
        var l = g.GetComponent<Light>(); l.type = LightType.Point; l.color = color; l.range = range; l.shadows = LightShadows.None;
        hd.SetIntensity(lumen, LightUnit.Lumen);
    }
}




