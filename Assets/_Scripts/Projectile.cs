using UnityEngine;

/// <summary>
/// Flies straight and sweeps each frame for hits against every ball chain (no physics) and against scenery colliders.
/// Hitting scenery leaves a paint splash.
/// </summary>
public class Projectile : MonoBehaviour
{
    public float speed = 20f;

    int colorIndex;
    float radius = 0.25f;
    float lifetime = 3f;
    float age;
    Mesh fxMesh;
    Material fxMaterial;

    void Awake()
    {
        // taken before BallPalette tints a per-projectile material instance
        MeshFilter mf = GetComponentInChildren<MeshFilter>();
        MeshRenderer mr = GetComponentInChildren<MeshRenderer>();
        if (mf != null && mr != null) { fxMesh = mf.sharedMesh; fxMaterial = mr.sharedMaterial; }
    }

    public void Init(int colorIndex, float speed, float radius, float lifetime)
    {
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

        // the dragon boss: its balls (same colour destroys them) and its body
        if (DragonBoss.Instance != null && DragonBoss.Instance.TryIntercept(previous, current, radius, colorIndex))
        {
            Destroy(gameObject);
            return;
        }

        // scenery in the way? (only counts if it is closer than the ball hit)
        if (RaycastScenery(previous, current, out RaycastHit hit) && hit.distance * hit.distance < bestDist)
        {
            Juice.Splat(hit.point, hit.normal, fxMesh, fxMaterial, BallPalette.Get(colorIndex));
            CameraShake.Shake(0.05f);
            Destroy(gameObject);
            return;
        }

        if (bestManager != null)
        {
            Sfx.Hit(bestPoint);
            bestManager.HandleProjectileHit(bestIndex, colorIndex, bestPoint);
            Destroy(gameObject);
            return;
        }

        if (age >= lifetime) Destroy(gameObject);   // a miss simply vanishes
    }

    static readonly RaycastHit[] hits = new RaycastHit[16];

    bool RaycastScenery(Vector3 from, Vector3 to, out RaycastHit best)
    {
        best = default;
        Vector3 seg = to - from;
        float len = seg.magnitude;
        if (len < 1e-5f) return false;

        int n = Physics.RaycastNonAlloc(from, seg / len, hits, len, ~0, QueryTriggerInteraction.Ignore);
        float bestDist = float.MaxValue;
        bool found = false;
        for (int i = 0; i < n; i++)
        {
            Collider c = hits[i].collider;
            if (hits[i].distance <= 0f) continue;                       // started inside this collider
            if (c.GetComponentInParent<PlayerScript>() != null) continue;
            if (c.GetComponentInParent<Projectile>() != null) continue;
            if (c.GetComponentInParent<TargetBall>() != null) continue;
            if (hits[i].distance < bestDist) { bestDist = hits[i].distance; best = hits[i]; found = true; }
        }
        return found;
    }
}
