using System.Collections;
using UnityEngine;
using UnityEngine.Splines;

/// <summary>
/// The UFO level: every ball path starts hidden. The UFO rises into view, then for each wave flies to the start of
/// that wave's path and switches it on (portal + track). When the wave is cleared the path switches off and the UFO
/// loses an equal share of its health (5 waves = 20% each). After the last wave it explodes.
/// Add it to any object in the level; the GameDirector finds it by itself.
/// </summary>
public class UfoBoss : WaveListener
{
    [Header("Model")]
    [Tooltip("The UFO object in the scene (found automatically if its name starts with 'UFO').")]
    [SerializeField] Transform ufo;
    [Tooltip("Ball material, used for the particle effects.")]
    [SerializeField] Material fxMaterial;

    [Header("Entrance")]
    [Tooltip("The UFO starts this far below the position you placed it at and rises up into the view.")]
    [SerializeField] float riseDistance = 30f;
    [SerializeField] float riseTime = 2.5f;
    [Tooltip("Seconds it hovers in view before flying to the first path.")]
    [SerializeField] float showOffTime = 1f;

    [Header("Flying to a path")]
    [SerializeField] float flyTime = 2.5f;
    [Tooltip("Hover height above the path start.")]
    [SerializeField] float hoverUp = 6f;
    [Tooltip("Hover distance behind the path start (away from the player).")]
    [SerializeField] float hoverOut = 4f;
    [SerializeField] float bobAmount = 0.6f;
    [SerializeField] float bobSpeed = 1.4f;
    [SerializeField] float spinSpeed = 25f;
    [Tooltip("Leaning into the direction of flight.")]
    [SerializeField] float tiltAmount = 1.2f;

    [Header("Paths")]
    [Tooltip("Hide every path (track, portal, light) until the UFO switches it on.")]
    [SerializeField] bool hidePathsAtStart = true;
    [System.Serializable] public class WavePaths { [Tooltip("Path indices (0-based) that this wave activates, one after the other.")] public int[] paths; }
    [Tooltip("Which paths each wave uses. Empty = wave 1 uses path 1, wave 2 path 2, ...")]
    [SerializeField] WavePaths[] wavePaths;
    [SerializeField] float switchOnTime = 0.8f;
    [SerializeField] float switchOffTime = 0.5f;

    [Header("Health")]
    [SerializeField] string healthBarName = "UFO";
    [SerializeField] Color healthBarColor = new Color(0.35f, 1f, 0.6f);
    [Tooltip("0 = health is split evenly over all waves (5 waves = 20% each).")]
    [SerializeField, Range(0f, 1f)] float damagePerWave = 0f;
    [SerializeField] float hitShake = 0.6f;

    [Header("Sound")]
    [Tooltip("Volume of the UFO's movement sound effect (0 = silent). Louder and higher while it flies.")]
    [SerializeField, Range(0f, 1f)] float humVolume = 0.35f;
    AudioSource hum;

    Vector3 restPosition, anchor, previousAnchor, velocity;
    Quaternion baseRotation;
    Vector3 baseScale;
    float spin, health = 1f, punch;
    bool alive = true, shown;
    Mesh sphereMesh;

    // ------------------------------------------------------------ setup
    void Awake()
    {
        if (ufo == null)
            foreach (Transform t in FindObjectsByType<Transform>(FindObjectsInactive.Include))
                if (t.parent == null && t.name.StartsWith("UFO")) { ufo = t; break; }

        if (ufo != null)
        {
            restPosition = ufo.position;
            baseRotation = ufo.rotation;
            baseScale = ufo.localScale;
            anchor = previousAnchor = restPosition + Vector3.down * riseDistance;
            ufo.gameObject.SetActive(false);
        }

        var g = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        sphereMesh = g.GetComponent<MeshFilter>().sharedMesh;
        Destroy(g);

        if (hidePathsAtStart)
            foreach (TargetManagement tm in FindObjectsByType<TargetManagement>(FindObjectsInactive.Include))
                SetPathVisible(tm, false);
    }

    void Update()
    {
        if (ufo == null || !shown) { if (hum != null && hum.isPlaying) hum.Stop(); return; }
        float dt = Time.deltaTime;
        if (dt > 0f) velocity = Vector3.Lerp(velocity, (anchor - previousAnchor) / dt, 1f - Mathf.Exp(-6f * dt));
        previousAnchor = anchor;

        spin += spinSpeed * dt;
        punch = Mathf.Max(0f, punch - dt * 3f);
        ufo.position = anchor + Vector3.up * (Mathf.Sin(Time.time * bobSpeed) * bobAmount);
        ufo.rotation = Quaternion.Euler(Mathf.Clamp(velocity.z * tiltAmount, -25f, 25f), spin, Mathf.Clamp(-velocity.x * tiltAmount, -25f, 25f)) * baseRotation;
        ufo.localScale = baseScale * (1f + punch * 0.18f);

        if (hum == null)
        {
            hum = gameObject.AddComponent<AudioSource>();
            hum.clip = Sfx.UfoHum(); hum.loop = true; hum.spatialBlend = 0.7f; hum.minDistance = 12f; hum.maxDistance = 90f;
        }
        float move = Mathf.Clamp01(velocity.magnitude / 12f);
        hum.volume = humVolume * (0.45f + 0.55f * move);
        hum.pitch = 0.85f + move * 0.5f;
        hum.transform.position = ufo.position;
        if (!hum.isPlaying) hum.Play();
    }

    // ------------------------------------------------------------ the show
    public override IEnumerator OnLevelStart()
    {
        if (ufo == null) yield break;
        ufo.position = anchor;                 // already below the view before it becomes visible (no one-frame flash)
        ufo.gameObject.SetActive(true);
        shown = true;
        yield return Fly(restPosition, riseTime, 0f);
        GameHUD.Instance.SetBossHealth(1f, healthBarName, healthBarColor);
        CameraShake.Shake(0.3f);
        yield return new WaitForSeconds(showOffTime);
    }

    public override IEnumerator OnWaveStart(int wave, int waveCount, TargetManagement[] paths)
    {
        if (ufo == null || !alive) yield break;
        foreach (TargetManagement path in PathsFor(wave, paths))
        {
            yield return Fly(HoverPoint(path), flyTime, 3f);
            yield return new WaitForSeconds(0.25f);
            yield return SwitchPath(path, true, switchOnTime);
        }
    }

    public override IEnumerator OnWaveCleared(int wave, int waveCount, TargetManagement[] paths)
    {
        if (ufo == null || !alive) yield break;
        foreach (TargetManagement path in PathsFor(wave, paths))
            yield return SwitchPath(path, false, switchOffTime);

        float share = damagePerWave > 0f ? damagePerWave : 1f / Mathf.Max(1, waveCount);
        float target = wave >= waveCount - 1 ? 0f : Mathf.Max(0f, health - share);

        punch = 1f;
        CameraShake.Shake(hitShake);
        Burst(ufo.position, healthBarColor, 30, 9f, 0.5f);

        float from = health;
        for (float t = 0f; t < 0.6f; t += Time.deltaTime)
        {
            health = Mathf.Lerp(from, target, Mathf.SmoothStep(0f, 1f, t / 0.6f));
            GameHUD.Instance.SetBossHealth(Mathf.Max(0.0001f, health), healthBarName, healthBarColor);
            yield return null;
        }
        health = target;

        if (health <= 0.0001f)
        {
            alive = false;
            yield return Explode();
        }
    }

    public override void OnGameOver()
    {
        StopAllCoroutines();
    }

    // ------------------------------------------------------------ helpers
    System.Collections.Generic.List<TargetManagement> PathsFor(int wave, TargetManagement[] paths)
    {
        var list = new System.Collections.Generic.List<TargetManagement>();
        if (paths == null || paths.Length == 0) return list;
        if (wavePaths != null && wave < wavePaths.Length && wavePaths[wave].paths != null)
            foreach (int i in wavePaths[wave].paths) list.Add(paths[Mathf.Clamp(i, 0, paths.Length - 1)]);
        else list.Add(paths[Mathf.Clamp(wave, 0, paths.Length - 1)]);
        return list;
    }

    Vector3 PathStart(TargetManagement path)
    {
        var c = path.GetComponent<SplineContainer>();
        if (c == null || c.Splines.Count == 0) return path.transform.position;
        return c.transform.TransformPoint((Vector3)c.Splines[0][0].Position);
    }

    Vector3 HoverPoint(TargetManagement path)
    {
        Vector3 start = PathStart(path);
        Vector3 outward = new Vector3(start.x, 0f, start.z).normalized;
        return start + Vector3.up * hoverUp + outward * hoverOut;
    }

    // smooth flight of the logical position (Update adds bobbing / spin / lean)
    IEnumerator Fly(Vector3 to, float time, float arc)
    {
        Vector3 from = anchor;
        for (float t = 0f; t < time; t += Time.deltaTime)
        {
            float k = Mathf.SmoothStep(0f, 1f, t / time);
            anchor = Vector3.Lerp(from, to, k) + Vector3.up * (Mathf.Sin(k * Mathf.PI) * arc);
            yield return null;
        }
        anchor = to;
    }

    static void SetPathVisible(TargetManagement path, bool visible)
    {
        foreach (Transform child in path.transform) child.gameObject.SetActive(visible);
    }

    IEnumerator SwitchPath(TargetManagement path, bool on, float time)
    {
        Transform portal = path.transform.Find("Portal");
        Vector3 portalScale = portal != null ? portal.localScale : Vector3.one;
        Color c = path.transform.Find("PortalLight") != null && path.transform.Find("PortalLight").GetComponent<Light>() != null
            ? path.transform.Find("PortalLight").GetComponent<Light>().color : healthBarColor;
        Vector3 start = PathStart(path);

        if (on)
        {
            SetPathVisible(path, true);
            Burst(start, c, 36, 10f, 0.55f);
            CameraShake.Shake(0.2f);
        }
        else Burst(start, c, 24, 7f, 0.5f);

        for (float t = 0f; t < time; t += Time.deltaTime)
        {
            float k = Mathf.Clamp01(t / time);
            float s = on ? 1f - Mathf.Pow(1f - k, 3f) * (1f + 0.6f * Mathf.Cos(k * 9f)) : 1f - k * k;
            if (portal != null) portal.localScale = portalScale * Mathf.Max(0f, s);
            yield return null;
        }
        if (portal != null) portal.localScale = portalScale;
        if (!on) SetPathVisible(path, false);
    }

    IEnumerator Explode()
    {
        GameHUD.Instance.SetBossHealth(-1f, healthBarName, healthBarColor);
        Vector3 start = ufo.position;
        float nextFx = 0f;
        for (float age = 0f; age < 2.2f; age += Time.deltaTime)
        {
            float k = age / 2.2f;
            anchor = start + Random.insideUnitSphere * 0.5f + Vector3.down * (k * k * 10f);
            spinSpeed = 25f + 400f * k;
            if (age >= nextFx)
            {
                nextFx = age + 0.12f;
                Burst(ufo.position + Random.insideUnitSphere * 3f, Random.value < 0.5f ? healthBarColor : new Color(1f, 0.8f, 0.3f), 14, 7f, 0.5f);
                CameraShake.Shake(0.25f);
            }
            yield return null;
        }
        Burst(ufo.position, healthBarColor, 70, 15f, 0.8f);
        CameraShake.Shake(1f);
        shown = false;
        ufo.gameObject.SetActive(false);
    }

    void Burst(Vector3 position, Color color, int count, float speed, float size)
    {
        if (fxMaterial != null) Juice.Burst(position, Quaternion.identity, sphereMesh, fxMaterial, color, count, speed, size, 0.9f, 0.4f);
    }
}
