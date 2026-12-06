using System.Collections.Generic;
using UnityEngine;

/// <summary>Paint splat lifetime: pops in, stays for a while, then shrinks away. Old splats are recycled.</summary>
public class SplatFade : MonoBehaviour
{
    const int MaxLive = 70;
    const float PopTime = 0.18f, FadeTime = 1.2f;
    static readonly Queue<SplatFade> live = new Queue<SplatFade>();

    public float hold = 6f;
    float age;

    void OnEnable()
    {
        live.Enqueue(this);
        while (live.Count > MaxLive)
        {
            SplatFade old = live.Dequeue();
            if (old != null) Destroy(old.gameObject);
        }
        transform.localScale = Vector3.zero;
    }

    void Update()
    {
        age += Time.deltaTime;
        float s = 1f;
        if (age < PopTime)
        {
            float k = age / PopTime - 1f;                 // ease-out-back: overshoots a little, then settles
            s = 1f + 2.7f * k * k * k + 1.7f * k * k;
        }
        else if (age > hold)
        {
            s = 1f - (age - hold) / FadeTime;
            if (s <= 0f) { Destroy(gameObject); return; }
        }
        transform.localScale = Vector3.one * s;
    }
}
