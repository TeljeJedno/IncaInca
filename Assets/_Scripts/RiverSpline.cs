using System.Collections.Generic;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Splines;

/// <summary>
/// Builds a river (water ribbon + banks) along a spline. Edit the spline (move knots in the Scene view)
/// and the river mesh rebuilds itself, in the editor and at runtime.
/// </summary>
[ExecuteAlways, RequireComponent(typeof(SplineContainer))]
public class RiverSpline : MonoBehaviour
{
    [SerializeField] int splineIndex = 0;
    [Tooltip("Full water width in meters (multiplied by the curve below).")]
    [SerializeField] float width = 2.6f;
    [Tooltip("Width multiplier from source (0) to mouth (1).")]
    [SerializeField] AnimationCurve widthOverLength = new AnimationCurve(
        new Keyframe(0f, 0.35f), new Keyframe(0.1f, 1f), new Keyframe(0.9f, 1f), new Keyframe(1f, 1.9f));
    [SerializeField] float stepLength = 1f;
    [Tooltip("Meters of river per texture repeat.")]
    [SerializeField] float uvLength = 6f;
    [SerializeField] Material waterMaterial;
    [SerializeField] Material bankMaterial;
    [SerializeField] float flowSpeed = 0.18f;

    // bank cross-section: distance from the water edge and height relative to the water surface
    static readonly float[] BankOffset = { 2.6f, 1.5f, 0.5f, 0f };
    static readonly float[] BankHeight = { -0.08f, 0.1f, 0.06f, -0.03f };

    SplineContainer container;
    MeshFilter waterFilter, bankFilter;

    void OnEnable()
    {
        Spline.Changed += OnSplineChanged;
        Rebuild();
    }

    void OnDisable() => Spline.Changed -= OnSplineChanged;

#if UNITY_EDITOR
    // mesh work is not allowed inside OnValidate, so defer it
    void OnValidate() => UnityEditor.EditorApplication.delayCall += () => { if (this != null) Rebuild(); };
#endif

    void OnSplineChanged(Spline changed, int knot, SplineModification mod)
    {
        if (this == null) return;
        if (container == null) container = GetComponent<SplineContainer>();
        if (container != null && splineIndex < container.Splines.Count && container.Splines[splineIndex] == changed) Rebuild();
    }

    MeshFilter Part(string partName, Material mat, bool flow)
    {
        Transform t = transform.Find(partName);
        if (t == null)
        {
            var go = new GameObject(partName);
            go.transform.SetParent(transform, false);
            go.AddComponent<MeshFilter>();
            go.AddComponent<MeshRenderer>();
            t = go.transform;
        }
        var r = t.GetComponent<MeshRenderer>();
        r.sharedMaterial = mat;
        if (flow)
        {
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            var f = t.GetComponent<RiverFlow>();
            if (f == null) f = t.gameObject.AddComponent<RiverFlow>();
        }
        return t.GetComponent<MeshFilter>();
    }

    public void Rebuild()
    {
        if (!isActiveAndEnabled) return;
        container = GetComponent<SplineContainer>();
        if (container == null || splineIndex >= container.Splines.Count) return;
        Spline spline = container.Splines[splineIndex];
        if (spline.Count < 2) return;

        float length = spline.GetLength();
        int n = Mathf.Max(2, Mathf.CeilToInt(length / Mathf.Max(0.2f, stepLength)));

        var center = new Vector3[n + 1];
        var side = new Vector3[n + 1];
        var half = new float[n + 1];
        var dist = new float[n + 1];
        for (int i = 0; i <= n; i++)
        {
            float d = length * i / n;
            float t = spline.ConvertIndexUnit(d, PathIndexUnit.Distance, PathIndexUnit.Normalized);
            center[i] = (Vector3)SplineUtility.EvaluatePosition(spline, t);
            Vector3 tan = (Vector3)SplineUtility.EvaluateTangent(spline, t);
            tan.y = 0f;
            side[i] = Vector3.Cross(Vector3.up, tan.normalized);
            half[i] = 0.5f * width * widthOverLength.Evaluate(i / (float)n);
            dist[i] = d;
        }

        // ---- water
        var wv = new List<Vector3>(); var wuv = new List<Vector2>(); var wt = new List<int>();
        for (int i = 0; i <= n; i++)
        {
            wv.Add(center[i] - side[i] * half[i]); wuv.Add(new Vector2(0f, dist[i] / uvLength));
            wv.Add(center[i] + side[i] * half[i]); wuv.Add(new Vector2(1f, dist[i] / uvLength));
        }
        for (int i = 0; i < n; i++) AddQuadUp(wt, wv, i * 2, i * 2 + 1, i * 2 + 2, i * 2 + 3);

        // ---- banks
        var bv = new List<Vector3>(); var buv = new List<Vector2>(); var bt = new List<int>();
        int prof = BankOffset.Length;
        for (int s = -1; s <= 1; s += 2)
        {
            int baseIdx = bv.Count;
            for (int i = 0; i <= n; i++)
                for (int k = 0; k < prof; k++)
                {
                    bv.Add(center[i] + side[i] * (s * (half[i] + BankOffset[k])) + Vector3.up * BankHeight[k]);
                    buv.Add(new Vector2(k / (float)(prof - 1), dist[i] / uvLength));
                }
            for (int i = 0; i < n; i++)
                for (int k = 0; k < prof - 1; k++)
                {
                    int a = baseIdx + i * prof + k;
                    AddQuadUp(bt, bv, a, a + 1, a + prof, a + prof + 1);
                }
        }

        waterFilter = Part("Water", waterMaterial, true);
        bankFilter = Part("Banks", bankMaterial, false);
        Assign(waterFilter, "RiverWater", wv, wuv, wt);
        Assign(bankFilter, "RiverBanks", bv, buv, bt);
        var flow = waterFilter.GetComponent<RiverFlow>();
        if (flow != null) flow.SetSpeed(flowSpeed);
    }

    static void Assign(MeshFilter filter, string meshName, List<Vector3> v, List<Vector2> uv, List<int> tris)
    {
        var mesh = new Mesh { name = meshName, indexFormat = UnityEngine.Rendering.IndexFormat.UInt32, hideFlags = HideFlags.DontSave };
        mesh.SetVertices(v);
        mesh.SetUVs(0, uv);
        mesh.SetTriangles(tris, 0);
        mesh.RecalculateNormals();
        mesh.RecalculateTangents();
        mesh.RecalculateBounds();
        Mesh old = filter.sharedMesh;
        filter.sharedMesh = mesh;
        if (old != null && (old.hideFlags & HideFlags.DontSave) != 0) DestroyImmediate(old);
    }

    // quad a b / c d (a,b near row, c,d far row), wound so the normal points up
    static void AddQuadUp(List<int> tris, List<Vector3> v, int a, int b, int c, int d)
    {
        Vector3 n = Vector3.Cross(v[c] - v[a], v[b] - v[a]);
        if (n.y >= 0f) { tris.Add(a); tris.Add(c); tris.Add(b); tris.Add(b); tris.Add(c); tris.Add(d); }
        else { tris.Add(a); tris.Add(b); tris.Add(c); tris.Add(b); tris.Add(d); tris.Add(c); }
    }
}
