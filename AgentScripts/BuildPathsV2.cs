using System.Collections.Generic;
using Unity.Mathematics;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Splines;

/// <summary>
/// GameScene3 ball paths v2 (only the geometry of existing path objects changes; counts, speeds, colours untouched).
/// Path_0 / Path_1: longer inward spirals (wave 1 / 2).  Path_2 + Path_4: a double helix (DNA) wrapped round one long spiral axis (wave 3).
/// </summary>
public static class BuildPathsV2
{
    static float Sm(float a, float b, float x) => Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(a, b, x));

    // ---------------------------------------------------------------- wave 1 + 2: long single spirals
    static Vector3 Spiral(int k, float u)
    {
        float dir = k == 0 ? 1f : -1f;
        float a0 = (k == 0 ? 50f : 135f) * Mathf.Deg2Rad;
        float angle = a0 + dir * u * 300f * Mathf.Deg2Rad;
        float wobble = 2.4f * Mathf.Sin(u * Mathf.PI * 2f * 3.2f + k * 2f) * Sm(0f, 0.12f, u) * (1f - Sm(0.85f, 1f, u));
        float radius = Mathf.Lerp(36f, 4.4f, u) + wobble;
        float h0 = k == 0 ? 11f : -3f;
        float height = Mathf.Lerp(h0, 1.7f, Sm(0f, 1f, u))
                     + 3.4f * Mathf.Sin(u * Mathf.PI * 2f * 2.6f + k * 1.9f) * (1f - Sm(0.78f, 1f, u)) * Sm(0f, 0.1f, u);
        return new Vector3(Mathf.Cos(angle) * radius, height, Mathf.Sin(angle) * radius);
    }

    // ---------------------------------------------------------------- wave 3: double helix round a spiral axis
    const float Twists = 3f;           // how many times the two strands wind round each other
    const float SplitFrom = 0.80f;     // from here the two strands unwind and go their own ways
    static Vector3 Axis(float u, out Vector3 radialIn, out float angleOut)
    {
        float angle = (128f - u * 285f) * Mathf.Deg2Rad;                       // clockwise: left -> front -> right -> right-back
        float radius = Mathf.Lerp(35f, 8.6f, Mathf.Pow(u, 0.9f)) + 1.8f * Mathf.Sin(u * Mathf.PI * 2f * 2f);
        float height = Mathf.Lerp(Mathf.Lerp(9f, 6.3f, Sm(0.15f, 0.65f, u)), 2.4f, Sm(0.72f, 1f, u)) + 1.3f * Mathf.Sin(u * Mathf.PI * 2f * 2.5f + 1f) * (1f - Sm(0.7f, 1f, u));
        radialIn = new Vector3(-Mathf.Cos(angle), 0f, -Mathf.Sin(angle));      // towards the player
        angleOut = angle;
        return new Vector3(Mathf.Cos(angle) * radius, height, Mathf.Sin(angle) * radius);
    }

    // helix phase follows the distance travelled along the axis, so the twist stays even even when the spiral tightens
    const int Tab = 2000;
    const float Pitch = 12.5f;
    static float[] cum;
    static float AxisLen(float u)
    {
        if (cum == null)
        {
            cum = new float[Tab + 1];
            Vector3 prev = Axis(0f, out _, out _);
            for (int i = 1; i <= Tab; i++)
            {
                Vector3 q = Axis(i / (float)Tab, out _, out _);
                cum[i] = cum[i - 1] + Vector3.Distance(prev, q);
                prev = q;
            }
        }
        float f = Mathf.Clamp01(u) * Tab; int i0 = Mathf.Min((int)f, Tab - 1);
        return Mathf.Lerp(cum[i0], cum[i0 + 1], f - i0);
    }

    public static Vector3 Strand(int s, float u)
    {
        Vector3 axis = Axis(u, out Vector3 inward, out float angle);
        // far apart at the start (two portals ~10 apart), they wind round each other a few times in the middle,
        // and end far apart again, side by side (one nearer to the player, one farther)
        float a = Mathf.PI * 0.25f;
        float twist = Sm(0.12f, 0.88f, u) * (Mathf.PI * 2f * Twists - a);
        float ph = a + twist + (s == 0 ? 0f : Mathf.PI);
        float amp = 3.6f + 4.4f * (1f - Sm(0.12f, 0.42f, u)) + 1.9f * Sm(0.8f, 1f, u);
        Vector3 p = axis + inward * (Mathf.Cos(ph) * amp * 0.9f) + Vector3.up * (Mathf.Sin(ph) * amp * 0.95f);
        if (p.y < 1.3f) p.y = Mathf.Lerp(p.y, 1.3f, 0.9f);
        return p;
    }
    static Vector3 Point(int k, float u) => k <= 1 ? Spiral(k, u) : Strand(k == 2 ? 0 : 1, u);

    public static string Go()
    {
        var scene = EditorSceneManager.OpenScene("Assets/_Scenes/GameScene3.unity", OpenSceneMode.Single);
        string report = "";
        foreach (int k in new[] { 0, 1, 2, 4 })
        {
            GameObject go = GameObject.Find("Path_" + k);
            var container = go.GetComponent<SplineContainer>();
            while (container.Splines.Count > 0) container.RemoveSplineAt(0);
            var spline = new Spline();
            int steps = k <= 1 ? 140 : 360;
            for (int i = 0; i <= steps; i++) spline.Add(new BezierKnot((float3)container.transform.InverseTransformPoint(Point(k, i / (float)steps))), TangentMode.AutoSmooth);
            container.AddSpline(spline);
            EditorUtility.SetDirty(container);

            int rings = k <= 1 ? 420 : 900; const int sides = 6;
            var pts = new List<Vector3>();
            for (int i = 0; i <= rings; i++) pts.Add(Point(k, i / (float)rings) + Vector3.down * 0.62f);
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
            Transform track = go.transform.Find("Track");
            Mesh m = track.GetComponent<MeshFilter>().sharedMesh;
            m.Clear(); m.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            m.SetVertices(verts); m.SetTriangles(tris, 0); m.RecalculateNormals(); m.RecalculateBounds();
            EditorUtility.SetDirty(m);
            var mc = track.GetComponent<MeshCollider>(); if (mc != null) { mc.sharedMesh = null; mc.sharedMesh = m; }

            Vector3 start = Point(k, 0f), tangent2 = (Point(k, 0.01f) - start).normalized;
            Transform portal = go.transform.Find("Portal"); portal.position = start; portal.rotation = Quaternion.LookRotation(tangent2);
            go.transform.Find("PortalLight").position = start + tangent2 * 3f;
            report += "Path_" + k + "=" + spline.GetLength().ToString("F0") + "m  ";
        }
        AssetDatabase.SaveAssets();
        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        return report;
    }
}
