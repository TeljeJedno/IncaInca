using System.Collections.Generic;
using UnityEngine;

/// <summary>A floating coin that is collected by shooting it (swept test, same as the balls).</summary>
public class Coin : MonoBehaviour
{
    public static readonly List<Coin> All = new List<Coin>();
    public static event System.Action<Coin> Collected;

    [SerializeField] float hitRadius = 0.8f;
    [SerializeField] float spinSpeed = 160f;
    [SerializeField] float bobAmount = 0.25f;
    [SerializeField] float bobSpeed = 2f;
    [SerializeField] float popTime = 0.35f;

    Vector3 basePosition, baseScale;
    float phase, age;

    void OnEnable()
    {
        All.Add(this);
        basePosition = transform.position;
        baseScale = transform.localScale;
        phase = Random.value * 6.28f;
    }

    void OnDisable() => All.Remove(this);

    void Update()
    {
        age += Time.deltaTime;
        transform.Rotate(0f, spinSpeed * Time.deltaTime, 0f, Space.World);
        transform.position = basePosition + Vector3.up * (Mathf.Sin(Time.time * bobSpeed + phase) * bobAmount);

        float pop = Mathf.Clamp01(age / popTime);                       // overshoot "pop" when it appears
        transform.localScale = baseScale * (Mathf.SmoothStep(0f, 1f, pop) * (1f + 0.25f * Mathf.Sin(pop * Mathf.PI)));
    }

    /// <summary>Sweep test; collects the closest coin along the segment. True if a coin was hit.</summary>
    public static bool TryCollect(Vector3 from, Vector3 to, float projectileRadius)
    {
        Coin best = null;
        float bestT = float.MaxValue;
        Vector3 seg = to - from;
        float len2 = seg.sqrMagnitude;
        foreach (Coin c in All)
        {
            float t = len2 > 0f ? Mathf.Clamp01(Vector3.Dot(c.transform.position - from, seg) / len2) : 0f;
            float r = c.hitRadius + projectileRadius;
            if (((from + seg * t) - c.transform.position).sqrMagnitude <= r * r && t < bestT) { bestT = t; best = c; }
        }
        if (best == null) return false;
        best.Collect();
        return true;
    }

    public void Collect()
    {
        MeshFilter mf = GetComponentInChildren<MeshFilter>();
        MeshRenderer mr = GetComponentInChildren<MeshRenderer>();
        if (mf != null && mr != null)
            Juice.Burst(transform.position, Quaternion.identity, mf.sharedMesh, mr.sharedMaterial, new Color(1f, 0.82f, 0.25f),
                        14, 5f, 0.18f, 0.7f, 0.6f);
        CameraShake.Shake(0.08f);
        Collected?.Invoke(this);
        Destroy(gameObject);
    }

    /// <summary>Remove without reward (coin phase ended).</summary>
    public void Dismiss() => Destroy(gameObject);
}
