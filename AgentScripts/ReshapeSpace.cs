using System.Collections.Generic;
using Unity.Mathematics;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Splines;

/// <summary>GameScene3: longer, wilder ball paths; path 0 sweeps right over the player's head. Only moves existing path objects.</summary>
public static class ReshapeSpace
{
    static float Smooth(float a, float b, float x) => Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(a, b, x));

    // ORIGINAL paths (as built by BuildSpace) - set UseOriginal=false to get the longer, wilder ones back
    public static Vector3 PathPoint(int k, float u)
    {
        float a0 = (50f + 85f * k) * Mathf.Deg2Rad;
        float angle = a0 + u * 200f * Mathf.Deg2Rad;
        float wobble = 2.0f * Mathf.Sin(u * Mathf.PI * 2f * 2.3f + k * 2f) * Smooth(0f, 0.12f, u) * (1f - Smooth(0.82f, 1f, u));
        float radius = Mathf.Lerp(36f, 4.2f, u) + wobble;
        float h0 = new[] { 11f, -3f, 5f }[k];
        float height = Mathf.Lerp(h0, 1.7f, Smooth(0f, 1f, u))
                     + 3.2f * Mathf.Sin(u * Mathf.PI * 2f * 1.7f + k * 1.9f) * (1f - Smooth(0.75f, 1f, u)) * Smooth(0f, 0.1f, u);
        return new Vector3(Mathf.Cos(angle) * radius, height, Mathf.Sin(angle) * radius);
    }
    public static string Go()
    {
        var scene = EditorSceneManager.OpenScene("Assets/_Scenes/GameScene3.unity", OpenSceneMode.Single);
        string report = "";
        for (int k = 0; k < 3; k++)
        {
            GameObject go = GameObject.Find("Path_" + k);
            var container = go.GetComponent<SplineContainer>();
            while (container.Splines.Count > 0) container.RemoveSplineAt(0);
            var spline = new Spline();
            const int steps = 48;
            for (int i = 0; i <= steps; i++) spline.Add(new BezierKnot((float3)PathPoint(k, i / (float)steps)), TangentMode.AutoSmooth);
            container.AddSpline(spline);
            EditorUtility.SetDirty(container);

            // glowing track
            const int rings = 220, sides = 6;
            var pts = new List<Vector3>();
            for (int i = 0; i <= rings; i++) pts.Add(PathPoint(k, i / (float)rings) + Vector3.down * 0.62f);
            var verts = new List<Vector3>(); var tris = new List<int>();
            for (int i = 0; i <= rings; i++)
            {
                Vector3 t = (pts[Mathf.Min(i + 1, rings)] - pts[Mathf.Max(i - 1, 0)]).normalized;
                Vector3 side = Vector3.Cross(Vector3.up, t).normalized;
                Vector3 up = Vector3.Cross(t, side).normalized;
                for (int j = 0; j < sides; j++) { float a = j * Mathf.PI * 2f / sides; verts.Add(pts[i] + (side * Mathf.Cos(a) + up * Mathf.Sin(a)) * 0.09f); }
            }
            for (int i = 0; i < rings; i++)
                for (int j = 0; j < sides; j++)
                {
                    int a = i * sides + j, b = i * sides + (j + 1) % sides, c = a + sides, d = b + sides;
                    if (Vector3.Dot(Vector3.Cross(verts[b] - verts[a], verts[c] - verts[a]), verts[a] - pts[i]) > 0f) tris.AddRange(new[] { a, b, c, b, d, c });
                    else tris.AddRange(new[] { a, c, b, b, c, d });
                }
            var mf = go.transform.Find("Track").GetComponent<MeshFilter>();
            Mesh m = mf.sharedMesh;
            m.Clear(); m.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            m.SetVertices(verts); m.SetTriangles(tris, 0); m.RecalculateNormals(); m.RecalculateBounds();
            EditorUtility.SetDirty(m);

            // portal + light at the new start
            Vector3 start = PathPoint(k, 0f), tangent = (PathPoint(k, 0.01f) - start).normalized;
            Transform portal = go.transform.Find("Portal"); portal.position = start; portal.rotation = Quaternion.LookRotation(tangent);
            Transform light = go.transform.Find("PortalLight"); light.position = start + tangent * 3f;
            report += "path" + k + "=" + spline.GetLength().ToString("F0") + "m ";
        }
        AssetDatabase.SaveAssets();
        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        return report;
    }
}
