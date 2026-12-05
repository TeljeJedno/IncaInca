using UnityEngine;

/// <summary>Flies straight and sweeps for hits against every ball chain and coin each frame (no physics).</summary>
public class Projectile : MonoBehaviour
{
    public float speed = 20f;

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
}
