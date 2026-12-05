using UnityEngine;

/// <summary>Flies straight and sweeps for hits against every ball chain and coin each frame (no physics).</summary>
public class Projectile : MonoBehaviour
{
    public float speed = 32f;

    TargetManagement manager;
    int colorIndex;
    float radius = 0.25f;
    float lifetime = 3f;
    float age;

    public void Init(TargetManagement manager, int colorIndex, float speed, float radius, float lifetime)
    {
        this.manager = manager;
        this.colorIndex = colorIndex;
        this.speed = speed;
        this.radius = radius;
        this.lifetime = lifetime;
    }

    void Update()
    {
        Vector3 previous = transform.position;
        transform.Translate(Vector3.forward * speed * Time.deltaTime, Space.Self);
        Vector3 current = transform.position;
        age += Time.deltaTime;

        // solid surface (temples, rocks, ground...) between the previous and current position
        bool surface = false;
        RaycastHit surfaceHit = default;
        Vector3 delta = current - previous;
        float len = delta.magnitude;
        if (len > 0.0001f)
        {
            foreach (RaycastHit h in Physics.RaycastAll(previous, delta / len, len, ~0, QueryTriggerInteraction.Ignore))
            {
                if (h.collider.GetComponentInParent<PlayerScript>() != null || h.collider.GetComponentInParent<Projectile>() != null ||
                    h.collider.GetComponentInParent<TargetBall>() != null || h.collider.GetComponentInParent<Coin>() != null) continue;
                if (!surface || h.distance < surfaceHit.distance) { surface = true; surfaceHit = h; }
            }
        }

        // closest hit over all chains (several paths can exist)
        TargetManagement bestManager = null;
        int bestIndex = -1;
        Vector3 bestPoint = current;
        float bestDist = float.MaxValue;
        foreach (TargetManagement m in TargetManagement.Active)
        {
            if (m.TryHit(previous, current, radius, out int index, out Vector3 point))
            {
                float d = (point - previous).sqrMagnitude;
                if (d < bestDist) { bestDist = d; bestManager = m; bestIndex = index; bestPoint = point; }
            }
        }
        // [SHOWCASE] boss/enemy shots and the dragon get the first look at this step
        if (ShowcaseHooks.OnProjectileStep != null && ShowcaseHooks.OnProjectileStep(this, previous, current, radius, colorIndex))
        {
            Destroy(gameObject);
            return;
        }

        // [SHOWCASE] a bomb never joins the chain: it detonates on the first thing it touches (or at the end of its flight)
        if (colorIndex == BallPalette.Bomb)
        {
            bool surfaceFirst = surface && (bestManager == null || (surfaceHit.point - previous).sqrMagnitude < bestDist);
            if (surfaceFirst || bestManager != null || age >= lifetime)
            {
                ShowcaseHooks.Detonate?.Invoke(surfaceFirst ? surfaceHit.point : bestManager != null ? bestPoint : current);
                Destroy(gameObject);
                return;
            }
        }

        if (surface && (bestManager == null || (surfaceHit.point - previous).sqrMagnitude < bestDist))
        {
            Splash(surfaceHit.point, surfaceHit.normal);
            if (manager != null) manager.HandleMissedProjectile(colorIndex, surfaceHit.point);   // a wasted shot goes to the end of the chain
            Destroy(gameObject);
            return;
        }

        if (bestManager != null)
        {
            bestManager.HandleProjectileHit(bestIndex, colorIndex, bestPoint);
            Destroy(gameObject);
            return;
        }

        if (Coin.TryCollect(previous, current, radius))
        {
            Destroy(gameObject);
            return;
        }

        if (age >= lifetime)
        {
            if (manager != null) manager.HandleMissedProjectile(colorIndex, current);
            Destroy(gameObject);
        }
    }

    void Splash(Vector3 point, Vector3 normal)
    {
        MeshFilter mf = GetComponentInChildren<MeshFilter>();
        MeshRenderer mr = GetComponentInChildren<MeshRenderer>();
        if (mf == null || mr == null) return;
        Color c = BallPalette.Get(colorIndex);
        Juice.Splat(point, normal, mf.sharedMesh, mr.sharedMaterial, c);
        Juice.Burst(point + normal * 0.05f, Quaternion.LookRotation(normal), mf.sharedMesh, mr.sharedMaterial, c,
                    16, 7f, 0.2f, 0.7f, 1.4f, 55f);
        CameraShake.Shake(0.05f);
    }
}