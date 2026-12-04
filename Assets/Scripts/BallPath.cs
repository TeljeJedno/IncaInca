using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Splines;

/// <summary>
/// Path management: converts a real world-space distance along a spline into a position/tangent.
/// Works with open and closed splines (distance wraps on closed ones).
/// </summary>
public class BallPath
{
    readonly SplineContainer container;
    readonly int splineIndex;
    Spline spline;
    float localLength;
    float worldLength;

    public bool Closed => spline.Closed;
    public float Length => worldLength;

    public BallPath(SplineContainer container, int splineIndex)
    {
        this.container = container;
        this.splineIndex = splineIndex;
        Refresh();
    }

    /// <summary>Recompute lengths (call if the spline or its transform changes at runtime).</summary>
    public void Refresh()
    {
        spline = container.Splines[splineIndex];
        localLength = spline.GetLength();
        worldLength = container.CalculateLength(splineIndex);
    }

    public Vector3 PositionAt(float distance, out Vector3 tangent)
    {
        float local = worldLength > 0f ? distance * (localLength / worldLength) : 0f;
        local = spline.Closed ? Mathf.Repeat(local, localLength) : Mathf.Clamp(local, 0f, localLength);

        float t = spline.ConvertIndexUnit(local, PathIndexUnit.Distance, PathIndexUnit.Normalized);
        float3 p = SplineUtility.EvaluatePosition(spline, t);
        float3 tan = SplineUtility.EvaluateTangent(spline, t);

        Transform tr = container.transform;
        tangent = tr.TransformDirection((Vector3)tan).normalized;
        return tr.TransformPoint((Vector3)p);
    }
}
