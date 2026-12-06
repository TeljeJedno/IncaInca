using UnityEngine;

/// <summary>
/// Small procedural sound effects (no audio files needed): shot, hit, pop and the UFO hum.
/// Called from PlayerScript / Projectile / GameDirector / UfoBoss; works in every level. No music.
/// </summary>
public static class Sfx
{
    const int Rate = 44100;
    static AudioClip shot, hit, pop, hum;
    static AudioSource[] pool;
    static int next;
    static GameObject host;

    public static void Shot() => Play(Shot_(), 0.55f, Random.Range(0.95f, 1.1f), null);
    public static void Hit(Vector3 at) => Play(Hit_(), 0.8f, Random.Range(0.9f, 1.1f), at);
    public static void Pop(Vector3 at, int combo) => Play(Pop_(), 0.6f, Mathf.Min(1.9f, 0.9f + combo * 0.07f), at);
    public static AudioClip UfoHum() => hum != null ? hum : hum = MakeHum();

    static void Play(AudioClip clip, float volume, float pitch, Vector3? at)
    {
        EnsurePool();
        AudioSource s = pool[next]; next = (next + 1) % pool.Length;
        s.clip = clip; s.volume = volume; s.pitch = pitch;
        s.spatialBlend = at.HasValue ? 0.6f : 0f;
        if (at.HasValue) s.transform.position = at.Value;
        s.Play();
    }

    static void EnsurePool()
    {
        if (pool != null && pool[0] != null) return;
        host = new GameObject("Sfx");
        Object.DontDestroyOnLoad(host);
        pool = new AudioSource[10];
        for (int i = 0; i < pool.Length; i++)
        {
            pool[i] = new GameObject("Voice" + i).AddComponent<AudioSource>();
            pool[i].transform.SetParent(host.transform, false);
            pool[i].playOnAwake = false;
            pool[i].minDistance = 10f;
            pool[i].maxDistance = 80f;
        }
    }

    static AudioClip Shot_() => shot != null ? shot : shot = Make("Shot", 0.2f, (t, n) =>
    {
        float f = Mathf.Lerp(1100f, 260f, 1f - Mathf.Exp(-t * 14f));
        float env = Mathf.Exp(-t * 15f) * Mathf.Clamp01(t * 600f);
        return (Mathf.Sin(2f * Mathf.PI * f * t) * 0.7f + n * 0.25f) * env;
    });

    static AudioClip Hit_() => hit != null ? hit : hit = Make("Hit", 0.28f, (t, n) =>
    {
        float f = Mathf.Lerp(220f, 70f, 1f - Mathf.Exp(-t * 18f));
        float env = Mathf.Exp(-t * 14f);
        float click = n * Mathf.Exp(-t * 120f) * 0.6f;
        return (Mathf.Sin(2f * Mathf.PI * f * t) * 0.9f * env + click) * Mathf.Clamp01(t * 800f);
    });

    static AudioClip Pop_() => pop != null ? pop : pop = Make("Pop", 0.3f, (t, n) =>
    {
        float f = Mathf.Lerp(420f, 980f, 1f - Mathf.Exp(-t * 18f));
        float env = Mathf.Exp(-t * 11f) * Mathf.Clamp01(t * 500f);
        return (Mathf.Sin(2f * Mathf.PI * f * t) * 0.6f + Mathf.Sin(2f * Mathf.PI * f * 2f * t) * 0.15f + n * 0.05f) * env;
    });

    // seamless 1 second loop: whole numbers of cycles for every component
    static AudioClip MakeHum()
    {
        int len = Rate;
        var data = new float[len];
        for (int i = 0; i < len; i++)
        {
            float t = i / (float)Rate;
            float trem = 0.75f + 0.25f * Mathf.Sin(2f * Mathf.PI * 6f * t);
            float v = Mathf.Sin(2f * Mathf.PI * 70f * t) * 0.5f
                    + Mathf.Sin(2f * Mathf.PI * 140f * t + Mathf.Sin(2f * Mathf.PI * 3f * t) * 1.5f) * 0.3f
                    + Mathf.Sin(2f * Mathf.PI * 421f * t) * 0.07f * (0.5f + 0.5f * Mathf.Sin(2f * Mathf.PI * 2f * t));
            data[i] = v * trem * 0.6f;
        }
        var clip = AudioClip.Create("UfoHum", len, 1, Rate, false);
        clip.SetData(data, 0);
        return clip;
    }

    static AudioClip Make(string name, float seconds, System.Func<float, float, float> sample)
    {
        int len = Mathf.CeilToInt(seconds * Rate);
        var data = new float[len];
        var rng = new System.Random(name.GetHashCode());
        for (int i = 0; i < len; i++) data[i] = Mathf.Clamp(sample(i / (float)Rate, (float)(rng.NextDouble() * 2.0 - 1.0)), -1f, 1f);
        var clip = AudioClip.Create(name, len, 1, Rate, false);
        clip.SetData(data, 0);
        return clip;
    }
}
