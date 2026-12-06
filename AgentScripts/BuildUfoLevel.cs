using System.Collections.Generic;
using Unity.Mathematics;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Splines;

/// <summary>GameScene3 -> UFO level: 5 paths (adds Path_3 + Path_4), 5 single-path waves, UfoBoss. Existing Path_0..2 are untouched.</summary>
public static class BuildUfoLevel
{
    static float Smooth(float a, float b, float x) => Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(a, b, x));
    static readonly float[] A0 = { 50f, 135f, 220f, 283f, 346f };
    static readonly float[] H0 = { 11f, -3f, 5f, 8f, -6f };
    static readonly Color[] NewColors = { new Color(0.5f, 1f, 0.3f), new Color(1f, 0.35f, 0.25f) };

    static Vector3 PathPoint(int k, float u)
    {
        float angle = (A0[k] + u * 200f) * Mathf.Deg2Rad;
        float wobble = 2.0f * Mathf.Sin(u * Mathf.PI * 2f * 2.3f + k * 2f) * Smooth(0f, 0.12f, u) * (1f - Smooth(0.82f, 1f, u));
        float radius = Mathf.Lerp(36f, 4.2f, u) + wobble;
        float height = Mathf.Lerp(H0[k], 1.7f, Smooth(0f, 1f, u))
                     + 3.2f * Mathf.Sin(u * Mathf.PI * 2f * 1.7f + k * 1.9f) * (1f - Smooth(0.75f, 1f, u)) * Smooth(0f, 0.1f, u);
        return new Vector3(Mathf.Cos(angle) * radius, height, Mathf.Sin(angle) * radius);
    }

    static Material CopyMat(Material src, string name, Color c, float nits)
    {
        string path = AssetDatabase.GetAssetPath(src);
        string dst = System.IO.Path.GetDirectoryName(path).Replace('\\', '/') + "/" + name + ".mat";
        AssetDatabase.DeleteAsset(dst);
        AssetDatabase.CopyAsset(path, dst);
        var m = AssetDatabase.LoadAssetAtPath<Material>(dst);
        m.color = c * 0.15f;
        m.SetColor("_EmissiveColorLDR", c);
        m.SetColor("_EmissiveColor", c * nits);
        EditorUtility.SetDirty(m);
        return m;
    }

    public static string Go()
    {
        var scene = EditorSceneManager.OpenScene("Assets/_Scenes/GameScene3.unity", OpenSceneMode.Single);
        GameObject src = GameObject.Find("Path_0");
        Transform parent = src.transform.parent;

        for (int k = 3; k < 5; k++)
        {
            var old = GameObject.Find("Path_" + k); if (old != null) Object.DestroyImmediate(old);
            GameObject go = Object.Instantiate(src, parent);
            go.name = "Path_" + k;

            var container = go.GetComponent<SplineContainer>();
            while (container.Splines.Count > 0) container.RemoveSplineAt(0);
            var spline = new Spline();
            for (int i = 0; i <= 48; i++) spline.Add(new BezierKnot((float3)PathPoint(k, i / 48f)), TangentMode.AutoSmooth);
            container.AddSpline(spline);
            var tmSo = new SerializedObject(go.GetComponent<TargetManagement>());
            tmSo.FindProperty("splineContainer").objectReferenceValue = container;
            tmSo.ApplyModifiedProperties();

            // glowing track
            const int rings = 220, sides = 6;
            var pts = new List<Vector3>();
            for (int i = 0; i <= rings; i++) pts.Add(PathPoint(k, i / (float)rings) + Vector3.down * 0.62f);
            var verts = new List<Vector3>(); var tris = new List<int>();
            for (int i = 0; i <= rings; i++)
            {
                Vector3 t = (pts[Mathf.Min(i + 1, rings)] - pts[Mathf.Max(i - 1, 0)]).normalized;
                Vector3 side = Vector3.Cross(Vector3.up, t).normalized, up = Vector3.Cross(t, side).normalized;
                for (int j = 0; j < sides; j++) { float a = j * Mathf.PI * 2f / sides; verts.Add(pts[i] + (side * Mathf.Cos(a) + up * Mathf.Sin(a)) * 0.09f); }
            }
            for (int i = 0; i < rings; i++)
                for (int j = 0; j < sides; j++)
                {
                    int a = i * sides + j, b = i * sides + (j + 1) % sides, c = a + sides, d = b + sides;
                    if (Vector3.Dot(Vector3.Cross(verts[b] - verts[a], verts[c] - verts[a]), verts[a] - pts[i]) > 0f) tris.AddRange(new[] { a, b, c, b, d, c });
                    else tris.AddRange(new[] { a, c, b, b, c, d });
                }
            var mesh = new Mesh { name = "Track_" + k, indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
            mesh.SetVertices(verts); mesh.SetTriangles(tris, 0); mesh.RecalculateNormals(); mesh.RecalculateBounds();
            string meshPath = "Assets/_Scenes/Level3/Meshes/Track_" + k + ".asset";
            AssetDatabase.DeleteAsset(meshPath);
            AssetDatabase.CreateAsset(mesh, meshPath);

            Transform track = go.transform.Find("Track"), portal = go.transform.Find("Portal"), light = go.transform.Find("PortalLight");
            track.GetComponent<MeshFilter>().sharedMesh = mesh;
            track.GetComponent<MeshCollider>().sharedMesh = mesh;
            Color col = NewColors[k - 3];
            track.GetComponent<MeshRenderer>().sharedMaterial = CopyMat(track.GetComponent<MeshRenderer>().sharedMaterial, "Track" + k, col, 3500f);
            portal.GetComponent<MeshRenderer>().sharedMaterial = CopyMat(portal.GetComponent<MeshRenderer>().sharedMaterial, "Portal" + k, col, 6000f);
            light.GetComponent<Light>().color = col;

            Vector3 start = PathPoint(k, 0f), tangent = (PathPoint(k, 0.01f) - start).normalized;
            portal.position = start; portal.rotation = Quaternion.LookRotation(tangent);
            light.position = start + tangent * 3f;
        }

        // ---- director: 5 paths, 5 waves (one path each)
        var gd = Object.FindAnyObjectByType<GameDirector>();
        var so = new SerializedObject(gd);
        var paths = so.FindProperty("paths");
        paths.arraySize = 5;
        for (int k = 0; k < 5; k++) paths.GetArrayElementAtIndex(k).objectReferenceValue = GameObject.Find("Path_" + k).GetComponent<TargetManagement>();
        int[] balls = { 36, 40, 44, 48, 52 };
        float[] speed = { 2.2f, 2.4f, 2.6f, 2.8f, 3.0f };
        int[] colors = { 4, 4, 5, 5, 5 };
        var waves = so.FindProperty("waves");
        waves.arraySize = 5;
        for (int w = 0; w < 5; w++)
        {
            var el = waves.GetArrayElementAtIndex(w);
            var arr = el.FindPropertyRelative("ballsPerPath");
            arr.arraySize = 5;
            for (int i = 0; i < 5; i++) arr.GetArrayElementAtIndex(i).intValue = i == w ? balls[w] : 0;
            el.FindPropertyRelative("chainSpeed").floatValue = speed[w];
            el.FindPropertyRelative("colors").intValue = colors[w];
        }
        so.ApplyModifiedProperties();

        // ---- the UFO show
        var oldUfo = GameObject.Find("UfoBoss"); if (oldUfo != null) Object.DestroyImmediate(oldUfo);
        var go2 = new GameObject("UfoBoss");
        var ub = go2.AddComponent<UfoBoss>();
        var player = Object.FindAnyObjectByType<PlayerScript>();
        var prefab = (GameObject)new SerializedObject(player).FindProperty("projectilePrefab").objectReferenceValue;
        var ubSo = new SerializedObject(ub);
        ubSo.FindProperty("fxMaterial").objectReferenceValue = prefab.GetComponentInChildren<MeshRenderer>().sharedMaterial;
        foreach (Transform t in Object.FindObjectsByType<Transform>(FindObjectsInactive.Include))
            if (t.parent == null && t.name.StartsWith("UFO")) ubSo.FindProperty("ufo").objectReferenceValue = t;
        ubSo.ApplyModifiedProperties();

        AssetDatabase.SaveAssets();
        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        return "ok paths=" + paths.arraySize + " waves=" + waves.arraySize;
    }
}
