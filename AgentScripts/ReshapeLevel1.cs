using System.Collections.Generic;
using Unity.Mathematics;
using UnityEditor;
using UnityEngine;
using UnityEngine.Splines;

/// <summary>
/// GameScene1, only the existing templenewtexture model: shrinks the hand-made river, moves the ring temples (incl. the two guides)
/// right up to it, and rebuilds the ball path: through the UPPER window of every ring temple, dipping down between them,
/// then along the river to the player.
/// </summary>
public static class ReshapeLevel1
{
    const bool ReshapeRiver = false;   // already done once; do not shrink again
    const float Wobble = 0.15f;        // ~5% crookedness of the ring
    const float RiverScale = 0.6f;     // how much the spiral shrinks (about the player)
    const float RiverWidth = 1.1f;     // RiverSpline.width (the river object is also scaled 0.74)
    const float Hwin = 10.5f, Hlow = 2.7f, Hend = 1.1f;

    static Vector2 XZ(Vector3 v) => new Vector2(v.x, v.z);
    static float MinDist(List<Vector2> pts, Vector2 p) { float b = float.MaxValue; foreach (var q in pts) b = Mathf.Min(b, (q - p).magnitude); return b; }
    static float Ang(Vector2 p) => Mathf.Atan2(p.y, p.x) * Mathf.Rad2Deg;
    static Vector2 Dir(float deg) => new Vector2(Mathf.Cos(deg * Mathf.Deg2Rad), Mathf.Sin(deg * Mathf.Deg2Rad));

    static List<Vector2> SampleRiver(SplineContainer rc)
    {
        Spline rs = rc.Splines[0];
        float len = rs.GetLength();
        int n = Mathf.CeilToInt(len);
        var list = new List<Vector2>();
        for (int i = 0; i <= n; i++)
        {
            float t = rs.ConvertIndexUnit(len * i / n, PathIndexUnit.Distance, PathIndexUnit.Normalized);
            list.Add(XZ(rc.transform.TransformPoint((Vector3)SplineUtility.EvaluatePosition(rs, t))));
        }
        return list;
    }

    public static string Go()
    {
        Transform root = GameObject.Find("Level1").transform;

        // ---------------------------------------------------------------- 1. river: pull the spiral in, thinner
        GameObject rv = GameObject.Find("River");
        var rc = rv.GetComponent<SplineContainer>();
        Spline rs = rc.Splines[0];
        for (int i = 8; ReshapeRiver && i < rs.Count; i++)
        {
            Vector3 w = rc.transform.TransformPoint(rs[i].Position);
            float f = Mathf.Lerp(1f, RiverScale, Mathf.SmoothStep(0f, 1f, (i - 7f) / 6f));
            Vector3 loc = rc.transform.InverseTransformPoint(new Vector3(w.x * f, w.y, w.z * f));
            BezierKnot k = rs[i]; k.Position = loc;
            rs.SetKnot(i, k);
            rs.SetTangentMode(i, TangentMode.AutoSmooth);
        }
        if (ReshapeRiver) {
        var so0 = new SerializedObject(rv.GetComponent<RiverSpline>());
        so0.FindProperty("width").floatValue = RiverWidth;
        so0.ApplyModifiedProperties();
        rv.GetComponent<RiverSpline>().Rebuild(); }
        var river = SampleRiver(rc);

        // ---------------------------------------------------------------- 2. ring temples next to the river
        var rng = new System.Random(8);
        var ring = new List<Transform>();
        var ringP = new List<Vector2>(); var ringHw = new List<float>();
        for (int k = 0; k < 8; k++)
        {
            float a = 90f + 45f * k;
            Transform t = root.Find("Temple_Ring" + k);
            bool guide = false;
            if (t == null)   // slots 2 and 6 are the hand-placed temples
            {
                foreach (Transform c in root)
                    if (c.name.StartsWith("templenewtexture") && Mathf.Abs(Mathf.DeltaAngle(Ang(XZ(c.position)), a)) < 8f) t = c;
                guide = true;
            }
            float sx = guide ? 1f : 0.95f + (float)rng.NextDouble() * 0.2f;
            float sz = guide ? 1f : 0.8f + (float)rng.NextDouble() * 0.15f;
            Vector2 pos = Vector2.zero;
            float aj = guide ? a : a + ((float)rng.NextDouble() * 2f - 1f) * 360f / 8f * 0.3f;      // crooked: angle off by up to ~9 deg
            float extra = (float)rng.NextDouble() * Wobble * 2f * 18f;                              // and pushed out by up to ~1.8 m
            for (float r = 8f; r < 45f; r += 0.25f)
            {
                Vector2 p = Dir(aj) * r + (guide ? new Vector2(0f, 0.5f) : Vector2.zero);
                if (MinDist(river, p) < 4f * sx + 3.2f) continue;
                bool bad = false;
                foreach (var q in ringP) if ((q - p).magnitude < 10.5f) bad = true;
                if (bad) continue;
                pos = p + Dir(aj) * extra; break;
            }
            a = aj;
            t.position = new Vector3(pos.x, 0f, pos.y);
            if (!guide) { t.rotation = Quaternion.Euler(0f, -a, 0f); t.localScale = new Vector3(sx, 1f, sz); }
            ring.Add(t); ringP.Add(pos); ringHw.Add(4.1f * sz);
        }

        // ---------------------------------------------------------------- 3. ball path
        var ang = new List<float>(); var rad = new List<float>(); var plat = new List<float>();
        for (int k = 0; k < 8; k++)
        {
            float a = Ang(ringP[k]);
            if (k > 0) while (a < ang[k - 1]) a += 360f;
            ang.Add(a); rad.Add(ringP[k].magnitude);
        }
        ang.Add(ang[0] + 360f); rad.Add(rad[0]);
        for (int k = 0; k < 9; k++) plat.Add((ringHw[k % 8] + 0.6f) / rad[k] * Mathf.Rad2Deg);

        System.Func<float, float> R = a =>
        {
            int k = 0; while (k < 7 && a > ang[k + 1]) k++;
            float lo = ang[k] + plat[k], hi = ang[k + 1] - plat[k + 1];
            float u = Mathf.InverseLerp(lo, hi, a);
            float sway = Mathf.Sin(Mathf.PI * Mathf.Clamp01(u)) * ((k % 2 == 0) ? 1f : -0.7f) * Wobble * 0.5f * (rad[k] + rad[k + 1]);   // bows in/out between temples
            return Mathf.Lerp(rad[k], rad[k + 1], Mathf.SmoothStep(0f, 1f, u)) + sway;
        };

        // where the ring (after the last temple) runs into the river
        float joinA = 0f, best = float.MaxValue; int joinJ = 0;
        for (float a = ang[7] + plat[7] + 3f; a < ang[8] - plat[8] - 3f; a += 0.5f)
        {
            Vector2 p = Dir(a) * R(a);
            for (int j = 0; j < river.Count; j++)
            {
                float d = (river[j] - p).magnitude;
                if (d < best) { best = d; joinA = a; joinJ = j; }
            }
        }

        var pts = new List<Vector3>();
        for (float a = ang[0]; a <= joinA - 5f; a += 0.5f) { Vector2 p = Dir(a) * R(a); pts.Add(new Vector3(p.x, 0f, p.y)); }
        int riverStart = pts.Count;
        for (int j = joinJ + 3; j < river.Count; j += 2) pts.Add(new Vector3(river[j].x, 0f, river[j].y));
        Vector2 endXZ = river[river.Count - 1].normalized * 2.5f;
        pts.Add(new Vector3(endXZ.x, 0f, endXZ.y));

        var arcs = new List<float> { 0f }; float total = 0f;
        for (int i = 1; i < pts.Count; i++) { total += (pts[i] - pts[i - 1]).magnitude; arcs.Add(total); }

        // arc position of each temple centre -> window plateau, dip in between
        var sC = new List<float>();
        for (int k = 0; k < 8; k++)
        {
            int bi = 0; float bd = float.MaxValue;
            for (int i = 0; i < riverStart; i++) { float d = (XZ(pts[i]) - ringP[k]).magnitude; if (d < bd) { bd = d; bi = i; } }
            sC.Add(arcs[bi]);
        }
        float sJ = arcs[riverStart];
        for (int i = 0; i < pts.Count; i++)
        {
            float s = arcs[i], h = Hwin;
            if (i >= riverStart)
            {
                float d = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(sJ, total, s));
                h = Mathf.Lerp(Hlow, Hend, d) + 0.2f * Mathf.Sin(s * 0.09f) * Mathf.Clamp01((s - sJ) / 15f) * (1f - d);
            }
            else
            {
                int k = 0; while (k < 7 && s > sC[k + 1]) k++;
                float e0 = sC[k] + ringHw[k];
                float e1 = (k < 7) ? sC[k + 1] - ringHw[k + 1] : sJ;
                if (s <= e0) h = Hwin;
                else if (k < 7) { float t = Mathf.InverseLerp(e0, e1, s); h = Hlow + (Hwin - Hlow) * (0.5f + 0.5f * Mathf.Cos(2f * Mathf.PI * Mathf.Clamp01(t))); }
                else { float t = Mathf.InverseLerp(e0, e1, s); h = Hlow + (Hwin - Hlow) * (0.5f + 0.5f * Mathf.Cos(Mathf.PI * Mathf.Clamp01(t))); }
            }
            pts[i] = new Vector3(pts[i].x, h, pts[i].z);
        }

        SplineContainer bp = GameObject.Find("BallPath").GetComponent<SplineContainer>();
        bp.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
        while (bp.Splines.Count > 0) bp.RemoveSplineAt(0);
        var sp = new Spline();
        float next = 0f;
        for (int i = 0; i < pts.Count; i++)
            if (arcs[i] >= next || i == pts.Count - 1) { sp.Add(new BezierKnot((float3)pts[i]), TangentMode.AutoSmooth); next = arcs[i] + 2.5f; }
        bp.AddSpline(sp);
        EditorUtility.SetDirty(bp);

        var tm = Object.FindAnyObjectByType<TargetManagement>();
        var so = new SerializedObject(tm);
        so.FindProperty("splineContainer").objectReferenceValue = bp;
        so.FindProperty("splineIndex").intValue = 0;
        so.ApplyModifiedProperties();

        var scene = root.gameObject.scene;
        UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(scene);
        UnityEditor.SceneManagement.EditorSceneManager.SaveScene(scene);
        return "pathLen=" + sp.GetLength().ToString("F0") + " riverLen=" + rs.GetLength().ToString("F0") + " join@" + joinA.ToString("F0") + " gap=" + best.ToString("F1")
             + " ring=" + string.Join(" ", ringP.ConvertAll(v => "(" + v.x.ToString("F0") + "," + v.y.ToString("F0") + ")"));
    }
}
