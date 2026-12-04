using UnityEngine;

/// <summary>Flies straight, sweeps for hits against the ball chain each frame (no physics).</summary>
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
        age += Time.deltaTime;

        if (manager != null && manager.TryHit(previous, transform.position, radius, out int index, out Vector3 hitPoint))
        {
            manager.HandleProjectileHit(index, colorIndex, hitPoint);
            Destroy(gameObject);
            return;
        }

        if (age >= lifetime)
        {
            if (manager != null) manager.HandleMissedProjectile(colorIndex, transform.position);
            Destroy(gameObject);
        }
    }
}
