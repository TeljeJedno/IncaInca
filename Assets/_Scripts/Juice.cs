using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Procedural particle effects. Particles are tiny ball meshes drawn with the ball's own material
/// (tinted per color), so no extra assets or render-pipeline specific particle shaders are needed.
/// </summary>
public static class Juice
{
    static readonly Dictionary<(Material, Color), Material> tinted = new Dictionary<(Material, Color), Material>();

    static Material Tinted(Material baseMaterial, Color color)
    {
        var key = (baseMaterial, color);
        if (tinted.TryGetValue(key, out Material m) && m != null) return m;
        m = new Material(baseMaterial) { color = color };
        tinted[key] = m;
        return m;
    }

    static ParticleSystem Create(string name, Transform parent, Vector3 position, Quaternion rotation,
                                 Mesh mesh, Material baseMaterial, Color color)
    {
        var go = new GameObject(name);
        if (parent != null) go.transform.SetParent(parent, false);
        go.transform.SetPositionAndRotation(position, rotation);

        var ps = go.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear); // it auto-plays; configure while stopped

        var r = go.GetComponent<ParticleSystemRenderer>();
        r.renderMode = ParticleSystemRenderMode.Mesh;
        r.mesh = mesh;
        r.sharedMaterial = Tinted(baseMaterial, color);
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        r.receiveShadows = false;
        return ps;
    }

    /// <summary>One-shot burst of shrinking, falling particles. coneAngle &gt; 0 emits a directed cone along the rotation's forward.</summary>
    public static void Burst(Vector3 position, Quaternion rotation, Mesh mesh, Material baseMaterial, Color color,
                             int count, float speed, float size, float lifetime = 0.6f, float gravity = 1f, float coneAngle = 0f)
    {
        if (mesh == null || baseMaterial == null || count <= 0) return;

        ParticleSystem ps = Create("FX_Burst", null, position, rotation, mesh, baseMaterial, color);

        var main = ps.main;
        main.duration = lifetime;
        main.loop = false;
        main.playOnAwake = false;
        main.startLifetime = new ParticleSystem.MinMaxCurve(lifetime * 0.6f, lifetime);
        main.startSpeed = new ParticleSystem.MinMaxCurve(speed * 0.5f, speed);
        main.startSize = new ParticleSystem.MinMaxCurve(size * 0.5f, size);
        main.gravityModifier = gravity;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.maxParticles = count;
        main.stopAction = ParticleSystemStopAction.Destroy;

        var emission = ps.emission;
        emission.rateOverTime = 0f;
        emission.SetBursts(new[] { new ParticleSystem.Burst(0f, (short)count) });

        var shape = ps.shape;
        if (coneAngle > 0f)
        {
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = coneAngle;
            shape.radius = 0.02f;
        }
        else
        {
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = 0.1f;
        }

        var sol = ps.sizeOverLifetime;
        sol.enabled = true;
        sol.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 1f), new Keyframe(1f, 0f)));

        ps.Play();
    }

    /// <summary>
    /// Paint splash where a projectile hits scenery: a flat splat lying on the surface (blob, satellite drops, streaks)
    /// plus droplets flying off along the surface normal.
    /// </summary>
    public static void Splat(Vector3 point, Vector3 normal, Mesh mesh, Material baseMaterial, Color color, float size = 1f)
    {
        if (mesh == null || baseMaterial == null) return;
        Material mat = Tinted(baseMaterial, color);

        var root = new GameObject("FX_Splat");
        root.transform.SetPositionAndRotation(point + normal * 0.012f,
            Quaternion.FromToRotation(Vector3.up, normal) * Quaternion.Euler(0f, Random.Range(0f, 360f), 0f));

        const float flat = 0.05f;
        AddBlob(root.transform, mesh, mat, Vector3.zero, new Vector3(0.75f, flat, 0.65f) * size, Random.Range(0f, 180f));

        int drops = Random.Range(6, 10);
        for (int i = 0; i < drops; i++)
        {
            float a = Random.Range(0f, 360f), d = Random.Range(0.4f, 0.95f) * size;
            Vector3 dir = Quaternion.Euler(0f, a, 0f) * Vector3.forward;
            float s = Random.Range(0.1f, 0.26f) * size;
            AddBlob(root.transform, mesh, mat, dir * d, new Vector3(s, flat, s * Random.Range(1.2f, 1.9f)), a);   // stretched outwards
        }
        for (int i = 0; i < 4; i++)
        {
            float a = Random.Range(0f, 360f);
            Vector3 dir = Quaternion.Euler(0f, a, 0f) * Vector3.forward;
            float len = Random.Range(0.5f, 1.0f) * size;
            AddBlob(root.transform, mesh, mat, dir * (0.3f * size + len * 0.5f), new Vector3(0.05f * size, flat * 0.8f, len), a);   // streaks
        }
        root.AddComponent<SplatFade>();

        Burst(point + normal * 0.05f, Quaternion.LookRotation(normal), mesh, baseMaterial, color,
              16, 5.5f, 0.16f * size, 0.7f, 1.6f, 50f);
    }

    static void AddBlob(Transform parent, Mesh mesh, Material mat, Vector3 localPos, Vector3 scale, float yaw)
    {
        var go = new GameObject("Blob", typeof(MeshFilter), typeof(MeshRenderer));
        go.transform.SetParent(parent, false);
        go.transform.localPosition = localPos;
        go.transform.localRotation = Quaternion.Euler(0f, yaw, 0f);
        go.transform.localScale = scale;
        go.GetComponent<MeshFilter>().sharedMesh = mesh;
        var r = go.GetComponent<MeshRenderer>();
        r.sharedMaterial = mat;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        r.receiveShadows = false;
    }

    /// <summary>Continuous trail of shrinking particles behind a moving object (parented to it).</summary>
    public static void AttachTrail(Transform parent, Mesh mesh, Material baseMaterial, Color color,
                                   float size, float lifetime = 0.3f, float rateOverDistance = 8f)
    {
        if (mesh == null || baseMaterial == null) return;

        ParticleSystem ps = Create("FX_Trail", parent, parent.position, parent.rotation, mesh, baseMaterial, color);
        ps.transform.localPosition = Vector3.zero;

        var main = ps.main;
        main.loop = true;
        main.playOnAwake = true;
        main.startLifetime = lifetime;
        main.startSpeed = 0f;
        main.startSize = size;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.maxParticles = 64;

        var emission = ps.emission;
        emission.rateOverTime = 0f;
        emission.rateOverDistance = rateOverDistance;

        var shape = ps.shape;
        shape.enabled = false;

        var sol = ps.sizeOverLifetime;
        sol.enabled = true;
        sol.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 1f), new Keyframe(1f, 0f)));

        ps.Play();
    }
}
