using System.Collections.Generic;
using Unity.Mathematics;
using UnityEditor;
using UnityEngine;
using UnityEngine.Splines;

/// <summary>
/// GameScene1: uses ONLY the templenewtexture model. The two temples placed by hand (+ the hand-shaped river) are the guides:
/// more temples go on a ring around the river, the rest is scattered over the map (random widths), then the ball path is rebuilt
/// (lap through the ring temples, then along the river to the player).
/// </summary>
public static class PlaceTemples1
{
    const float PathH = 2.7f, EndH = 1.1f;
    static Vector2 XZ(Vector3 v) => new Vector2(v.x, v.z);
    static float MinDist(List<Vector2> pts, Vector2 p) { float b = float.MaxValue; foreach (var q in pts) b = Mathf.Min(b, (q - p).magnitude); return b; }
    static float Ang(Vector2 p) => Mathf.Atan2(p.y, p.x) * Mathf.Rad2Deg;
    static Vector2 Dir(float deg) => new Vector2(Mathf.Cos(deg * Mathf.Deg2Rad), Mathf.Sin(deg * Mathf.Deg2Rad));

    public static string Go()
    {
        GameObject lvl = GameObject.Find("Level1");
        Transform root = lvl.transform;

        // remove temples this script placed earlier (re-run safe); the two hand-placed ones are called exactly "templenewtexture" / "templenewtexture (1)"
        for (int i = root.childCount - 1; i >= 0; i--)
            if (root.GetChild(i).name.StartsWith("Temple_")) Object.DestroyImmediate(root.GetChild(i).gameObject);

        var guides = new List<Transform>();
        foreach (Transform c in root) if (c.name.StartsWith("templenewtexture")) guides.Add(c);
        GameObject src = PrefabUtility.GetCorrespondingObjectFromSource(guides[0].gameObject);
        if (src == null) src = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/models/templenewtexture.glb");

        // ---- river centre line (world, 1 m steps)
        var rc = GameObject.Find("River").GetComponent<SplineContainer>();
        Spline rs = rc.Splines[0];
        float len = rs.GetLength();
        int n = Mathf.CeilToInt(len);
        var river = new List<Vector2>(); var riverY = new List<float>();
        for (int i = 0; i <= n; i++)
        {
            float t = rs.ConvertIndexUnit(len * i / n, PathIndexUnit.Distance, PathIndexUnit.Normalized);
            Vector3 w = rc.transform.TransformPoint((Vector3)SplineUtility.EvaluatePosition(rs, t));
            river.Add(XZ(w)); riverY.Add(w.y);
        }

        // hill footprint to keep clear
        Bounds hb = default; bool hbSet = false;
        foreach (var r in GameObject.Find("Hill").GetComponentsInChildren<Renderer>()) { if (!hbSet) { hb = r.bounds; hbSet = true; } else hb.Encapsulate(r.bounds); }
        float hillR = Mathf.Max(hb.extents.x, hb.extents.z) + 12f;
        Vector2 hillC = XZ(hb.center);

        var placed = new List<Vector2>();                       // every temple centre
        var scales = new List<float>();
        var ring = new List<Vector2>();                         // ring temples, in path order
        var rng = new System.Random(21);

        Transform Make(string name, Vector2 p, float yaw, Vector3 scale)
        {
            var g = (GameObject)PrefabUtility.InstantiatePrefab(src, root);
            g.name = name;
            g.transform.SetPositionAndRotation(new Vector3(p.x, 0f, p.y), Quaternion.Euler(0f, yaw, 0f));
            g.transform.localScale = scale;
            return g.transform;
        }

        // ---- ring around the river: 8 temples every 45 deg starting straight ahead (+z); the guides sit at 0 and 180 deg
        float a0 = 90f;
        for (int k = 0; k < 8; k++)
        {
            float a = a0 + 45f * k;
            Vector2 pos = Vector2.zero; bool done = false;
            foreach (var g in guides)
                if (Mathf.Abs(Mathf.DeltaAngle(Ang(XZ(g.position)), a)) < 6f) { pos = XZ(g.position); done = true; ring.Add(pos); placed.Add(pos); scales.Add(1f); }
            if (done) continue;
            for (float r = 25f; r < 40f && !done; r += 0.5f)
            {
                Vector2 p = Dir(a) * r;
                if (MinDist(river, p) < 8.5f) continue;
                pos = p; done = true;
            }
            float sx = 0.9f + (float)rng.NextDouble() * 0.3f, sz = 0.9f + (float)rng.NextDouble() * 0.3f;
            Make("Temple_Ring" + k, pos, -a, new Vector3(sx, 1f, sz));
            ring.Add(pos); placed.Add(pos); scales.Add(Mathf.Max(sx, sz));
        }

        // ---- the rest: scattered over the map with random widths
        int far = 0;
        for (int i = 0; i < 6000 && far < 36; i++)
        {
            float r = 42f + (float)rng.NextDouble() * 110f;
            Vector2 p = Dir((float)(rng.NextDouble() * 360.0)) * r;
            if ((p - hillC).magnitude < hillR) continue;
            if (MinDist(river, p) < 16f) continue;
            bool bad = false;
            foreach (var q in placed) if ((q - p).magnitude < 18f) { bad = true; break; }
            if (bad) continue;
            float sx = 0.8f + (float)rng.NextDouble() * 0.7f, sz = 0.8f + (float)rng.NextDouble() * 0.7f, sy = 0.9f + (float)rng.NextDouble() * 0.35f;
            Make("Temple_Far" + far, p, Mathf.Atan2(-p.x, -p.y) * Mathf.Rad2Deg + 90f * rng.Next(4), new Vector3(sx, sy, sz));
            placed.Add(p); scales.Add(Mathf.Max(sx, sz)); far++;
        }

        // ---- colliders on every temple (paint splash on hit) + clear palms that stand inside them
        foreach (Transform c in root)
            if (c.name.StartsWith("Temple_") || c.name.StartsWith("templenewtexture"))
                foreach (var mf in c.GetComponentsInChildren<MeshFilter>())
                    if (mf.GetComponent<Collider>() == null) mf.gameObject.AddComponent<MeshCollider>().sharedMesh = mf.sharedMesh;
        int removed = 0;
        Transform palms = root.Find("Palms");
        if (palms != null)
            for (int i = palms.childCount - 1; i >= 0; i--)
            {
                Vector2 pp = XZ(palms.GetChild(i).position);
                for (int k = 0; k < placed.Count; k++)
                    if ((placed[k] - pp).magnitude < 6.5f * scales[k]) { Object.DestroyImmediate(palms.GetChild(i).gameObject); removed++; break; }
            }

        // ---- ball path: lap through the ring temples (ccw), then along the river down to the player
        var pts = new List<Vector3>();
        var ang = new List<float>();
        for (int k = 0; k < ring.Count; k++)
        {
            float a = Ang(ring[k]);
            if (k > 0) while (a < ang[k - 1]) a += 360f;
            ang.Add(a);
        }
        const float plateau = 13f;
        float lastA = ang[ang.Count - 1];
        float rLast = ring[ring.Count - 1].magnitude;

        // where does the ring, continued past the last temple, meet the river?
        float joinA = lastA + 40f; int joinJ = 0; float best = float.MaxValue;
        for (float a = lastA + plateau + 4f; a < lastA + 75f; a += 0.5f)
        {
            Vector2 p = Dir(a) * rLast;
            for (int j = 0; j < river.Count; j++)
            {
                float d = (river[j] - p).magnitude;
                if (d < best) { best = d; joinA = a; joinJ = j; }
            }
        }
        float ringEnd = joinA - 7f;
        for (float a = ang[0]; a <= ringEnd; a += 1f)
        {
            int k = 0; while (k < ang.Count - 1 && a > ang[k + 1] - plateau) k++;
            float r;
            if (k >= ang.Count - 1) r = rLast;
            else
            {
                float s = Mathf.InverseLerp(ang[k] + plateau, ang[k + 1] - plateau, a);
                r = Mathf.Lerp(ring[k].magnitude, ring[k + 1].magnitude, Mathf.SmoothStep(0f, 1f, s));
            }
            Vector2 p = Dir(a) * r;
            pts.Add(new Vector3(p.x, PathH, p.y));
        }
        int riverStart = pts.Count;
        for (int j = joinJ + 4; j < river.Count; j += 2) pts.Add(new Vector3(river[j].x, PathH, river[j].y));
        Vector2 endXZ = river[river.Count - 1].normalized * 3f;
        pts.Add(new Vector3(endXZ.x, EndH, endXZ.y));

        // heights: level through the temples, gentle descent along the river
        float total = 0f; var arcs = new List<float> { 0f };
        for (int i = 1; i < pts.Count; i++) { total += (pts[i] - pts[i - 1]).magnitude; arcs.Add(total); }
        float descStart = arcs[riverStart];
        for (int i = riverStart; i < pts.Count; i++)
        {
            float d = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(descStart, total, arcs[i]));
            float bob = 0.25f * Mathf.Sin(arcs[i] * 0.09f) * Mathf.Clamp01((arcs[i] - descStart) / 20f) * (1f - d);
            pts[i] = new Vector3(pts[i].x, Mathf.Lerp(PathH, EndH, d) + bob, pts[i].z);
        }

        SplineContainer bp = null;
        foreach (var c in Object.FindObjectsByType<SplineContainer>(FindObjectsInactive.Include)) if (c.name == "BallPath") bp = c;
        bp.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
        while (bp.Splines.Count > 0) bp.RemoveSplineAt(0);
        var sp = new Spline();
        float nextArc = 0f;
        for (int i = 0; i < pts.Count; i++)
            if (arcs[i] >= nextArc || i == pts.Count - 1) { sp.Add(new BezierKnot((float3)pts[i]), TangentMode.AutoSmooth); nextArc = arcs[i] + 4f; }
        bp.AddSpline(sp);
        EditorUtility.SetDirty(bp);

        var tm = Object.FindAnyObjectByType<TargetManagement>();
        var so = new SerializedObject(tm);
        so.FindProperty("splineContainer").objectReferenceValue = bp;
        so.FindProperty("splineIndex").intValue = 0;
        so.ApplyModifiedProperties();

        UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(lvl.scene);
        UnityEditor.SceneManagement.EditorSceneManager.SaveScene(lvl.scene);
        return "ring=" + ring.Count + " far=" + far + " palmsRemoved=" + removed + " pathLen=" + total.ToString("F0") + " join@" + joinA.ToString("F0") + " gap=" + best.ToString("F1") + " ringPos=" + string.Join(" ", ring.ConvertAll(v => "(" + v.x.ToString("F0") + "," + v.y.ToString("F0") + ")"));
    }
}
