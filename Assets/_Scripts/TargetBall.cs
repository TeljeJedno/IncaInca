using UnityEngine;

/// <summary>Runtime data of one ball in the chain. All logic lives in TargetManagement.</summary>
public class TargetBall : MonoBehaviour
{
    /// <summary>Index into BallPalette.</summary>
    public int colorIndex;

    /// <summary>Logical position: world-space distance along the path (head has the largest value).</summary>
    public float distance;

    /// <summary>Visual-only offset (&lt;= 0) that decays to 0, used to smooth out insertions.</summary>
    public float visualOffset;

    /// <summary>Where an inserted ball starts sliding from, and how far along that slide it is (1 = done).</summary>
    public Vector3 entryFrom;
    public float entryProgress = 1f;

    /// <summary>Short scale "pop" (0 = none) and the scale it returns to.</summary>
    public float punch;
    public Vector3 baseScale = Vector3.one;
}
