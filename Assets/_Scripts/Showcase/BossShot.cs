using System.Collections.Generic;
using UnityEngine;

/// <summary>A ball the dragon spits at the player. Cancelled by a projectile of the same colour.</summary>
public class BossShot : MonoBehaviour
{
    public static readonly List<BossShot> All = new List<BossShot>();

    public int color;
    public float speed = 8f;
    public float wobble;
    public bool dead;

    Vector3 basePos;
    float age;
    Transform target;

    void OnEnable() => All.Add(this);
    void OnDisable() => All.Remove(this);

    public void Init(int color, float speed, float wobble, Transform target)
    {
        this.color = color;
        this.speed = speed;
        this.wobble = wobble;
        this.target = target;
        basePos = transform.position;
    }

    void Update()
    {
        if (dead || target == null) return;
        age += Time.deltaTime;

        Vector3 aim = target.position + Vector3.up * 0.2f;
        Vector3 to = aim - basePos;
        float dist = to.magnitude;
        if (dist < 1.4f)
        {
            if (BossFight.Instance != null) BossFight.Instance.PlayerHit(this);
            return;
        }

        Vector3 dir = to / dist;
        basePos += dir * speed * Time.deltaTime;

        float k = Mathf.Clamp01((dist - 3f) / 10f);
        Vector3 side = Vector3.Cross(dir, Vector3.up).normalized;
        transform.position = basePos + side * (Mathf.Sin(age * 3.2f) * wobble * k) + Vector3.up * (Mathf.Cos(age * 2.4f) * wobble * 0.5f * k);
        transform.localScale = Vector3.one * (1.2f + 0.14f * Mathf.Sin(age * 10f));
    }
}
