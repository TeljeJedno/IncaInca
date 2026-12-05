using System;
using UnityEngine;

/// <summary>
/// Optional extension points used by the boss showcase (see Showcase/README.txt).
/// When nothing subscribes, the core game behaves exactly as before.
/// </summary>
public static class ShowcaseHooks
{
    /// <summary>(projectile, from, to, radius, colorIndex) -> true if the showcase consumed the projectile this frame.</summary>
    public static Func<Projectile, Vector3, Vector3, float, int, bool> OnProjectileStep;

    /// <summary>A bomb projectile exploded at this world position.</summary>
    public static Action<Vector3> Detonate;
}
