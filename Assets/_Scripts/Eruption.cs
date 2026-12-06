using UnityEngine;

/// <summary>
/// Timed volcanic eruption: after a warning (glow + rumble) a billowing ash column shoots up and blocks the view
/// of whatever is behind it, then sinks again. Plume children are animated for a billowing look.
/// </summary>
public class Eruption : MonoBehaviour
{
    [SerializeField] Transform plume;
    [SerializeField] Light glow;
    [SerializeField] Renderer vent;
    [Tooltip("Lava fountain (played while erupting) and smoke column (played from the warning to the end). Optional, replaces the ash plume blobs.")]
    [SerializeField] ParticleSystem fountain;
    [SerializeField] ParticleSystem smoke;
    [Tooltip("Camera shake and rumble fade out with the distance to the player (metres).")]
    [SerializeField] float effectRange = 110f;
    [SerializeField] Mesh burstMesh;
    [SerializeField] Material burstMaterial;
    [SerializeField] float firstDelay = 6f;
    [SerializeField] Vector2 idleTime = new Vector2(9f, 14f);
    [SerializeField] float warnTime = 2.2f;
    [SerializeField] float riseTime = 0.7f;
    [SerializeField] float holdTime = 4.5f;
    [SerializeField] float fallTime = 1.6f;
    [SerializeField] float glowIdle = 8000f, glowWarn = 90000f;

    enum Phase { Idle, Warn, Rise, Hold, Fall }
    Phase phase = Phase.Idle;
    float timer;
    float amount;                 // 0 = hidden plume, 1 = full height
    Vector3[] baseScales;
    Vector3 plumeFull = Vector3.one;
    Camera cam;
    Color ventColor = new Color(1f, 0.35f, 0.08f);

    public bool IsErupting => phase == Phase.Rise || phase == Phase.Hold;

    void Start()
    {
        if (plume != null)
        {
            plumeFull = plume.localScale;
            baseScales = new Vector3[plume.childCount];
            for (int i = 0; i < baseScales.Length; i++) baseScales[i] = plume.GetChild(i).localScale;
            plume.gameObject.SetActive(false);
        }
        timer = firstDelay + Random.value * 3f;
    }

    void Update()
    {
        float dt = Time.deltaTime;
        timer -= dt;
        float glowK = 0f;

        switch (phase)
        {
            case Phase.Idle:
                glowK = 0.05f + 0.05f * Mathf.Sin(Time.time * 2f + transform.position.x);
                if (timer <= 0f) { phase = Phase.Warn; timer = warnTime; if (smoke != null) smoke.Play(); }
                break;

            case Phase.Warn:
                glowK = Mathf.Lerp(0.1f, 1f, 1f - timer / warnTime) * (0.75f + 0.25f * Mathf.Sin(Time.time * 22f));
                if (Random.value < dt * 6f) CameraShake.Shake(0.04f * Near());
                if (timer <= 0f)
                {
                    phase = Phase.Rise; timer = riseTime;
                    if (plume != null) plume.gameObject.SetActive(true);
                    CameraShake.Shake(0.55f * Near());
                    Sfx.Rumble(0.15f + 0.6f * Near());
                    Spray(26);
                    if (fountain != null) fountain.Play();
                }
                break;

            case Phase.Rise:
                glowK = 1f;
                amount = 1f - Mathf.Pow(Mathf.Clamp01(timer / riseTime), 3f);
                if (timer <= 0f) { phase = Phase.Hold; timer = holdTime; amount = 1f; }
                break;

            case Phase.Hold:
                glowK = 0.7f;
                amount = 1f;
                if (Random.value < dt * 1.2f) { CameraShake.Shake(0.08f * Near()); Spray(6); }
                if (timer <= 0f) { phase = Phase.Fall; timer = fallTime; if (fountain != null) fountain.Stop(true, ParticleSystemStopBehavior.StopEmitting); }
                break;

            case Phase.Fall:
                glowK = 0.3f * (timer / fallTime);
                amount = Mathf.Clamp01(timer / fallTime);
                if (timer <= 0f)
                {
                    phase = Phase.Idle; amount = 0f;
                    timer = Random.Range(idleTime.x, idleTime.y);
                    if (plume != null) plume.gameObject.SetActive(false);
                }
                break;
        }

        if (glow != null) glow.GetComponent<UnityEngine.Rendering.HighDefinition.HDAdditionalLightData>()
                              .SetIntensity(Mathf.Lerp(glowIdle, glowWarn, glowK), UnityEngine.Rendering.LightUnit.Lumen);

        if (plume != null && plume.gameObject.activeSelf)
        {
            float a = Mathf.SmoothStep(0f, 1f, amount);
            plume.localScale = new Vector3(plumeFull.x * Mathf.Lerp(0.3f, 1f, a), plumeFull.y * a, plumeFull.z * Mathf.Lerp(0.3f, 1f, a));
            for (int i = 0; i < baseScales.Length; i++)
            {
                float w = 1f + 0.08f * Mathf.Sin(Time.time * 1.7f + i * 1.9f);
                plume.GetChild(i).localScale = new Vector3(baseScales[i].x * w, baseScales[i].y, baseScales[i].z * w);
            }
            plume.Rotate(0f, 8f * dt, 0f, Space.Self);
        }
    }

    float Near()
    {
        Camera c = Camera.main != null ? Camera.main : FindAnyObjectByType<Camera>();
        if (c == null) return 1f;
        return Mathf.Clamp01(1f - Vector3.Distance(c.transform.position, transform.position) / Mathf.Max(effectRange, 1f));
    }

    void Spray(int count)
    {
        if (burstMesh == null || burstMaterial == null) return;
        Juice.Burst(transform.position + Vector3.up * 0.5f, Quaternion.LookRotation(Vector3.up), burstMesh, burstMaterial,
                    ventColor, count, 16f, 0.9f, 1.6f, 1.4f, 38f);
    }
}
