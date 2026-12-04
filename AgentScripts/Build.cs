using Unity.Mathematics;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Splines;

public static class Build
{
    public static string All(float radius, float height)
    {
        var container = Object.FindFirstObjectByType<SplineContainer>();
        var manager = Object.FindFirstObjectByType<TargetManagement>();
        var player = Object.FindFirstObjectByType<PlayerScript>();
        var ballPrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs+Colors/TargetBall.prefab");

        Undo.RecordObject(container.gameObject, "Build ball path");
        Undo.RecordObject(container.transform, "Build ball path");
        container.gameObject.name = "BallPath";
        container.transform.position = new Vector3(0f, height, 0f);
        container.transform.rotation = Quaternion.identity;

        while (container.Splines.Count > 0) container.RemoveSplineAt(0);

        // Closed circle made of 4 Bezier knots (handle length 0.5523 * r gives a near-perfect circle).
        var spline = new Spline();
        float k = 0.5523f * radius;
        for (int i = 0; i < 4; i++)
        {
            float a = i * Mathf.PI * 0.5f;
            var pos = new float3(Mathf.Cos(a) * radius, 0f, Mathf.Sin(a) * radius);
            var dir = new float3(-Mathf.Sin(a), 0f, Mathf.Cos(a));
            spline.Add(new BezierKnot(pos, -dir * k, dir * k, quaternion.identity), TangentMode.Broken);
        }
        spline.Closed = true;
        container.AddSpline(spline);
        EditorUtility.SetDirty(container);

        var so = new SerializedObject(manager);
        so.FindProperty("splineContainer").objectReferenceValue = container;
        so.FindProperty("splineIndex").intValue = 0;
        so.FindProperty("targetBallPrefab").objectReferenceValue = ballPrefab;
        so.FindProperty("ballSpacing").floatValue = 1f;
        so.FindProperty("ballRadius").floatValue = 0.5f;
        so.FindProperty("initialBallCount").intValue = 20;
        so.FindProperty("totalBallCount").intValue = 40;
        so.ApplyModifiedProperties();

        var pso = new SerializedObject(player);
        pso.FindProperty("projectileRadius").floatValue = 0.29f;
        pso.ApplyModifiedProperties();

        EditorSceneManager.MarkSceneDirty(container.gameObject.scene);
        return $"splines={container.Splines.Count}, closed={container.Splines[0].Closed}, length={container.CalculateLength(0):F2}";
    }
}
