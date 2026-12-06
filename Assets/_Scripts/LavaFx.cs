using UnityEngine;

/// <summary>
/// Soft glowing particle effects (fire, embers, smoke) built from code. They need a material that uses the
/// "Level2/LavaParticle" shader (assigned in the scene); without a material every call does nothing.
/// </summary>
public static class LavaFx
{
    static ParticleSystem Create(string name, Transform parent, Vector3 localPos, Material mat, bool world)
    {
        var go = new GameObject(name);
        if (parent != null) go.transform.SetParent(parent, false);
        go.transform.localPosition = localPos;
        var ps = go.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);          // configure while stopped

        var r = go.GetComponent<ParticleSystemRenderer>();
        r.renderMode = ParticleSystemRenderMode.Billboard;
        r.sharedMaterial = mat;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        r.receiveShadows = false;

        var main = ps.main;
        main.simulationSpace = world ? ParticleSystemSimulationSpace.World : ParticleSystemSimulationSpace.Local;
        main.startRotation = new ParticleSystem.MinMaxCurve(0f, 6.28f);
        return ps;
    }

    static ParticleSystem.MinMaxGradient FireGradient(Color core, Color mid, Color end)
    {
        var g = new Gradient();
        g.SetKeys(new[] { new GradientColorKey(core, 0f), new GradientColorKey(mid, 0.45f), new GradientColorKey(end, 1f) },
                  new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.12f), new GradientAlphaKey(0.7f, 0.55f), new GradientAlphaKey(0f, 1f) });
        return new ParticleSystem.MinMaxGradient(g);
    }

    /// <summary>A continuous flame that follows 'parent' and leaves a short fire trail behind it.</summary>
    public static ParticleSystem Fire(Transform parent, Vector3 localPos, Material mat, float size, float rate, float life, float rise = 1.5f)
    {
        if (mat == null) return null;
        var ps = Create("FX_Fire", parent, localPos, mat, true);

        var main = ps.main;
        main.loop = true; main.playOnAwake = true;
        main.startLifetime = new ParticleSystem.MinMaxCurve(life * 0.6f, life);
        main.startSpeed = new ParticleSystem.MinMaxCurve(0f, 0.8f);
        main.startSize = new ParticleSystem.MinMaxCurve(size * 0.6f, size);
        main.gravityModifier = -rise / 9.81f;
        main.maxParticles = 400;

        var em = ps.emission; em.rateOverTime = rate;
        var sh = ps.shape; sh.shapeType = ParticleSystemShapeType.Sphere; sh.radius = size * 0.25f;

        var col = ps.colorOverLifetime; col.enabled = true;
        col.color = FireGradient(new Color(1f, 0.92f, 0.55f), new Color(1f, 0.38f, 0.05f), new Color(0.35f, 0.05f, 0.02f));

        var sol = ps.sizeOverLifetime; sol.enabled = true;
        sol.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 0.5f), new Keyframe(0.3f, 1f), new Keyframe(1f, 0.15f)));

        ps.Play();
        return ps;
    }

    /// <summary>One-shot fiery explosion (billboards flying out and fading).</summary>
    public static void Explosion(Vector3 position, Material mat, float size, int count = 60, float speed = 10f)
    {
        if (mat == null) return;
        var ps = Create("FX_Explosion", null, Vector3.zero, mat, true);
        ps.transform.position = position;

        var main = ps.main;
        main.loop = false; main.playOnAwake = false; main.duration = 1.6f;
        main.startLifetime = new ParticleSystem.MinMaxCurve(0.6f, 1.5f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(speed * 0.2f, speed);
        main.startSize = new ParticleSystem.MinMaxCurve(size * 0.5f, size);
        main.gravityModifier = -0.05f;
        main.maxParticles = count;
        main.stopAction = ParticleSystemStopAction.Destroy;

        var em = ps.emission; em.rateOverTime = 0f;
        em.SetBursts(new[] { new ParticleSystem.Burst(0f, (short)count) });
        var sh = ps.shape; sh.shapeType = ParticleSystemShapeType.Sphere; sh.radius = size * 0.3f;

        var col = ps.colorOverLifetime; col.enabled = true;
        col.color = FireGradient(new Color(1f, 0.95f, 0.7f), new Color(1f, 0.4f, 0.06f), new Color(0.25f, 0.04f, 0.02f));

        var sol = ps.sizeOverLifetime; sol.enabled = true;
        sol.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 0.4f), new Keyframe(0.25f, 1f), new Keyframe(1f, 1.4f)));

        ps.Play();
    }
}
