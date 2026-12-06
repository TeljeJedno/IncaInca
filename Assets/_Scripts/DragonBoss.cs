using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;

/// <summary>
/// The dragon boss. Put it on an object in a level and assign it to the GameDirector (or let it be found).
/// It flies in at the start of 'Active Wave', patrols an arc around the player and spits colour balls every 'Shot Interval' seconds.
/// Shoot a ball with the SAME colour to destroy it - that hurts the dragon. A ball that reaches the player costs hearts.
/// The wave only ends once the dragon is dead; with 'Endless Chain' the ball chain keeps coming until then.
/// The model is built from primitives at startup (no assets needed); every colour / number below can be changed in the Inspector.
/// </summary>
public class DragonBoss : MonoBehaviour
{
    public static DragonBoss Instance { get; private set; }

    [Header("When")]
    [Tooltip("1-based wave in which the dragon appears (3 = the third wave).")]
    [SerializeField] int activeWave = 3;
    [Tooltip("Seconds after the wave starts before the dragon flies in.")]
    [SerializeField] float appearDelay = 1.5f;
    [Tooltip("The ball chain never runs out in the dragon's wave: the wave ends when the dragon dies.")]
    [SerializeField] bool endlessChain = false;

    [Header("Health")]
    [Tooltip("Health points of the dragon.")]
    [SerializeField] float maxHealth = 12f;
    [Tooltip("Health the dragon loses each time one of its balls is destroyed by the player.")]
    [SerializeField] float damagePerCancelledBall = 1f;
    [SerializeField] string healthBarName = "DRAGON";
    [SerializeField] Color healthBarColor = new Color(1f, 0.42f, 0.1f);

    [Header("Shooting")]
    [Tooltip("Seconds between two shots (volleys).")]
    [SerializeField] float shotInterval = 3f;
    [Tooltip("Random +/- seconds added to the interval.")]
    [SerializeField] float shotIntervalRandom = 0.5f;
    [Tooltip("Balls per volley.")]
    [SerializeField, Min(1)] int ballsPerVolley = 1;
    [Tooltip("The volley grows by one ball at 62% and again at 30% health.")]
    [SerializeField] bool escalate = false;
    [Tooltip("Seconds between the balls of one volley.")]
    [SerializeField] float volleyGap = 0.45f;
    [Tooltip("Seconds the mouth glows before a ball is spat (a warning for the player).")]
    [SerializeField] float chargeTime = 0.8f;
    [SerializeField] float ballSpeed = 8f;
    [SerializeField] float ballSize = 1.2f;
    [Tooltip("Sideways weaving of the balls in metres (0 = straight at the player).")]
    [SerializeField] float ballWeave = 0f;
    [Tooltip("The dragon gets angrier as its health drops: 0 = no change, 1 = shoots twice as often and 50% faster at 0 health.")]
    [SerializeField, Range(0f, 1f)] float enrage = 0.6f;

    [Header("Damage to the player")]
    [Tooltip("Hearts lost when a dragon ball reaches the player.")]
    [SerializeField, Min(1)] int heartsLostPerHit = 1;
    [Tooltip("A bomb thrown at a dragon ball also destroys it.")]
    [SerializeField] bool bombsDestroyBalls = true;
    [Tooltip("Every N destroyed balls in a row give the player a heart back (0 = never).")]
    [SerializeField] int healEvery = 0;

    [Header("Score")]
    [SerializeField] int scorePerBall = 100;
    [SerializeField] int defeatBonus = 1500;

    [Header("Movement")]
    [Tooltip("Ball prefab material - used for the model, balls and effects.")]
    [SerializeField] Material ballMaterial;
    [SerializeField] float orbitDistance = 34f;
    [SerializeField] float orbitHeight = 19f;
    [Tooltip("Half-width of the arc it patrols, in degrees.")]
    [SerializeField] float orbitArc = 58f;
    [Tooltip("Speed of the patrol (higher = faster).")]
    [SerializeField] float orbitSpeed = 1f;
    [SerializeField] float bobAmount = 1.6f;
    [SerializeField] float modelScale = 1.4f;
    [Tooltip("Radius of the dragon's body for being hit by balls.")]
    [SerializeField] float hitRadius = 6.5f;
    [Tooltip("Patrol around a fixed direction (yaw in degrees, 0 = +Z) instead of where the player looked when it appeared.")]
    [SerializeField] bool fixedCenter = false;
    [SerializeField] float centerYaw = 0f;
    [Tooltip("Optional: the dragon flies in from here (for example the volcano crater).")]
    [SerializeField] Transform entranceFrom;
    [SerializeField] float entranceTime = 3.4f;

    [Header("Look")]
    [SerializeField] Color bodyColor = new Color(0.03f, 0.022f, 0.022f);
    [SerializeField] Color scalesColor = new Color(0.13f, 0.045f, 0.035f);
    [SerializeField] Color bellyColor = new Color(1f, 0.33f, 0.06f);
    [SerializeField] Color hornColor = new Color(0.1f, 0.085f, 0.085f);
    [Tooltip("Spikes, wing veins, tail tip (lava).")]
    [SerializeField] Color accentColor = new Color(1f, 0.4f, 0.07f);
    [SerializeField] Color eyeColor = new Color(1f, 0.85f, 0.3f);
    [Tooltip("Brightness of the glowing parts (HDRP emission, nits).")]
    [SerializeField] float glow = 2200f;
    [SerializeField] float bellyGlow = 650f;
    [SerializeField] float eyeGlow = 9000f;
    [SerializeField] float wingFlapSpeed = 3.2f;
    [Tooltip("Particle material (shader Level2/LavaParticle, additive) for flames and explosions. Empty = no flames.")]
    [SerializeField] Material fireMaterial;
    [SerializeField] float lightLumen = 220000f;

    /// <summary>True from the moment the dragon is called until it has died.</summary>
    public bool Active { get; private set; }
    public bool Dying => dying;
    public int ActiveWave => activeWave;
    public bool EndlessChain => endlessChain;

    PlayerScript player;
    float health;
    int streak;
    bool dying, silenced;
    Coroutine attackRoutine;
    HDAdditionalLightData bodyLight;

    GameHUD Hud => GameHUD.Instance;
    float HealthFraction => maxHealth > 0f ? health / maxHealth : 0f;
    float Anger => enrage * (1f - HealthFraction);          // 0..enrage

    // ------------------------------------------------------------ setup
    void Awake()
    {
        Instance = this;
        if (ballMaterial == null)
        {
            var p = FindAnyObjectByType<PlayerScript>();
            var mr = p != null ? p.GetComponentInChildren<MeshRenderer>() : null;
            if (mr != null) ballMaterial = mr.sharedMaterial;
        }
        BuildModel();
        body.gameObject.SetActive(false);
    }

    void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    void Start()
    {
        player = FindAnyObjectByType<PlayerScript>();
        health = maxHealth;
    }

    /// <summary>Called by the GameDirector when the dragon's wave starts.</summary>
    public void Appear()
    {
        if (Active) return;
        Active = true;
        StartCoroutine(Enter());
    }

    IEnumerator Enter()
    {
        yield return new WaitForSeconds(appearDelay);
        if (silenced) yield break;
        yawBase = fixedCenter ? centerYaw : player.transform.eulerAngles.y;

        Hud.SetBossHealth(1f, healthBarName, healthBarColor);
        Hud.Banner("THE DRAGON", "destroy its balls with the same colour", healthBarColor, 2.2f);
        Sfx.Roar();
        CameraShake.Shake(0.7f);

        // fly in: from the entrance point (or far behind its patrol spot) to the first patrol position
        Orbit(0f, 1f);
        Vector3 target = body.position;
        Quaternion targetRot = body.rotation;
        Vector3 from = entranceFrom != null ? entranceFrom.position : target + (target - player.transform.position).normalized * 90f + Vector3.up * 20f;
        body.gameObject.SetActive(true);
        if (entranceFrom != null) LavaFx.Explosion(from, fireMaterial, 14f, 70, 18f);

        for (float t = 0f; t < entranceTime && !silenced; t += Time.deltaTime)
        {
            float k = Mathf.SmoothStep(0f, 1f, t / entranceTime);
            Vector3 pos = Vector3.Lerp(from, target, k) + Vector3.up * Mathf.Sin(k * Mathf.PI) * 12f;
            Vector3 heading = (target - from).normalized;
            body.position = pos;
            body.rotation = Quaternion.Slerp(Quaternion.LookRotation(heading, Vector3.up), targetRot, k * k);
            body.localScale = Vector3.one * modelScale * Mathf.Lerp(0.25f, 1f, k);
            flyTime += Time.deltaTime;
            Animate();
            if (Random.value < Time.deltaTime * 5f) CameraShake.Shake(0.12f * (1f - k));
            yield return null;
        }
        if (silenced) yield break;

        entered = true;
        if (entranceFrom != null) CameraShake.Shake(0.5f);
        attackRoutine = StartCoroutine(AttackLoop());
    }

    /// <summary>Called when the player dies: the dragon stops attacking.</summary>
    public void Stop()
    {
        silenced = true;
        if (entered) SetCharge(0f, Color.white);
    }

    /// <summary>Called after a paid continue: the dragon attacks again; balls still in the air are removed.</summary>
    public void Resume()
    {
        if (!silenced) return;
        silenced = false;
        foreach (DragonShot s in DragonShot.All.ToArray()) Cancel(s, false);
        if (entered && Active && !dying)
        {
            if (attackRoutine != null) StopCoroutine(attackRoutine);
            attackRoutine = StartCoroutine(AttackLoop());
        }
    }

    void Update()
    {
        if (!entered) return;
        if (!dying) Orbit(Time.deltaTime, 1f + Anger * 0.8f);
        Animate();
    }

    bool CanAttack => Active && entered && !dying && !silenced;

    // ------------------------------------------------------------ attacks
    int Volley()
    {
        int n = ballsPerVolley;
        if (escalate)
        {
            if (HealthFraction < 0.62f) n++;
            if (HealthFraction < 0.30f) n++;
        }
        return n;
    }

    IEnumerator AttackLoop()
    {
        yield return new WaitForSeconds(1.2f);
        while (CanAttack)
        {
            while (stun > 0f) yield return null;
            int volley = Volley();
            for (int i = 0; i < volley && CanAttack; i++)
            {
                int color = player.RandomHeldColor();           // always answerable with a ball you hold
                Color c = BallPalette.Get(color);
                float charge = i == 0 ? chargeTime : chargeTime * 0.6f;
                Sfx.Charge();
                for (float t = 0f; t < charge && CanAttack;)
                {
                    if (stun > 0f) t = 0f; else t += Time.deltaTime;
                    SetCharge(charge > 0f ? t / charge : 1f, c);
                    yield return null;
                }
                SetCharge(0f, c);
                if (!CanAttack) yield break;
                SpawnShot(color);
                yield return new WaitForSeconds(volleyGap);
            }
            float wait = Mathf.Max(0.2f, (shotInterval + Random.Range(-shotIntervalRandom, shotIntervalRandom)) / (1f + Anger));
            yield return new WaitForSeconds(wait);
        }
    }

    void SpawnShot(int color)
    {
        var go = new GameObject("DragonBall");
        go.transform.position = mouth.position;
        go.transform.localScale = Vector3.one * ballSize;
        go.AddComponent<MeshFilter>().sharedMesh = sphereMesh;
        go.AddComponent<MeshRenderer>().sharedMaterial = ballMaterial;
        BallPalette.Apply(go, color);
        go.AddComponent<DragonShot>().Init(color, ballSpeed * (1f + Anger * 0.5f), ballWeave, ballSize, player.transform);
        Color c = BallPalette.Get(color);
        Juice.AttachTrail(go.transform, sphereMesh, ballMaterial, c, 0.55f, 0.4f, 6f);
        Juice.Burst(mouth.position, Quaternion.identity, sphereMesh, ballMaterial, c, 10, 5f, 0.25f);
        LavaFx.Fire(go.transform, Vector3.zero, fireMaterial, ballSize * 1.4f, 40f, 0.45f, 0f);
        Sfx.Spit(mouth.position);
        FlashLight(1.8f);
    }

    /// <summary>
    /// The colour the player should get next so every dragon ball in the air can be answered: the colour of the closest
    /// ball that the other slot does not already cover. -1 = nothing needed.
    /// </summary>
    public int NeededColor(int otherSlotColor)
    {
        if (!Active || !entered || dying || player == null) return -1;
        int best = -1;
        float bestDist = float.MaxValue;
        foreach (DragonShot s in DragonShot.All)
        {
            if (s.dead || s.color == otherSlotColor) continue;
            float d = (s.transform.position - player.transform.position).sqrMagnitude;
            if (d < bestDist) { bestDist = d; best = s.color; }
        }
        return best;
    }

    // ------------------------------------------------------------ being hit
    static float SegmentDistance(Vector3 a, Vector3 b, Vector3 point, out Vector3 closest)
    {
        Vector3 ab = b - a;
        float l = ab.sqrMagnitude;
        closest = a + ab * (l > 0f ? Mathf.Clamp01(Vector3.Dot(point - a, ab) / l) : 0f);
        return Vector3.Distance(closest, point);
    }

    /// <summary>
    /// Called by every projectile each frame. True = the projectile is used up by a dragon ball or the dragon itself.
    /// Same colour destroys a ball, another colour bounces off, a bomb destroys any ball it touches.
    /// </summary>
    public bool TryIntercept(Vector3 from, Vector3 to, float radius, int color)
    {
        if (!Active || !entered || dying) return false;
        bool bomb = color == BallPalette.Bomb;

        foreach (DragonShot s in DragonShot.All)
        {
            if (s.dead || SegmentDistance(from, to, s.transform.position, out Vector3 hit) > radius + 0.5f * s.size) continue;

            if (s.color == color || (bomb && bombsDestroyBalls)) { Cancel(s, true); return true; }

            streak = 0;                                                  // wrong colour: both bounce off
            Juice.Burst(hit, Quaternion.identity, sphereMesh, ballMaterial, Color.white, 8, 5f, 0.18f);
            return !bomb;
        }

        if (SegmentDistance(from, to, BodyCenter, out Vector3 bodyHit) <= hitRadius * modelScale / 1.4f + radius)
        {
            Juice.Burst(bodyHit, Quaternion.identity, sphereMesh, ballMaterial, BallPalette.Get(color), 10, 6f, 0.2f);
            return true;                                                 // balls just bounce off the dragon
        }
        return false;
    }

    void Cancel(DragonShot s, bool byPlayer)
    {
        s.dead = true;
        Juice.Burst(s.transform.position, Quaternion.identity, sphereMesh, ballMaterial, BallPalette.Get(s.color), 22, 8f, 0.3f, 0.7f, 0.8f);
        LavaFx.Explosion(s.transform.position, fireMaterial, 3.2f, 24, 8f);
        CameraShake.Shake(0.2f);
        if (byPlayer) Sfx.Pop(s.transform.position, 6);
        Destroy(s.gameObject);
        if (!byPlayer) return;

        streak++;
        if (GameDirector.Instance != null) GameDirector.Instance.AddBonus(scorePerBall + 25 * Mathf.Min(streak, 10));
        if (healEvery > 0 && streak % healEvery == 0 && GameDirector.Instance != null)
        {
            GameDirector.Instance.HealPlayer(1);
            Hud.Popup("+1 HEART", s.transform.position + Vector3.up, new Color(1f, 0.45f, 0.5f));
        }
        Hurt(damagePerCancelledBall);
    }

    /// <summary>A dragon ball reached the player.</summary>
    public void ShotReachedPlayer(DragonShot s)
    {
        if (s.dead) return;
        s.dead = true;
        Juice.Burst(s.transform.position, Quaternion.identity, sphereMesh, ballMaterial, BallPalette.Get(s.color), 18, 6f, 0.3f);
        LavaFx.Explosion(s.transform.position, fireMaterial, 4f, 30, 9f);
        Destroy(s.gameObject);
        streak = 0;
        Sfx.Hurt();
        for (int i = 0; i < heartsLostPerHit; i++) GameDirector.Hurt();
    }

    void Hurt(float amount)
    {
        if (!Active || dying) return;
        health = Mathf.Max(0f, health - amount);
        punch = 1f;
        Hud.SetBossHealth(HealthFraction, healthBarName, healthBarColor);
        LavaFx.Explosion(BodyCenter + Random.insideUnitSphere * 2f, fireMaterial, 3.4f, 20, 7f);

        if (health <= 0f)
        {
            dying = true;
            foreach (DragonShot s in DragonShot.All.ToArray()) Cancel(s, false);
            StartCoroutine(Die());
            return;
        }
        stun = 0.9f;
    }

    IEnumerator Die()
    {
        SetCharge(0f, Color.white);
        Sfx.Roar();
        Vector3 start = body.position;
        float nextFx = 0f;
        for (float age = 0f; age < 2.6f; age += Time.deltaTime)
        {
            float k = age / 2.6f;
            body.position = start + Random.insideUnitSphere * 0.4f + Vector3.down * (k * k * 14f);
            body.Rotate(0f, 0f, 40f * Time.deltaTime, Space.Self);
            body.localScale = Vector3.one * modelScale * (1f - 0.55f * k);
            if (age >= nextFx)
            {
                nextFx = age + 0.12f;
                Color c = Random.value < 0.5f ? accentColor : eyeColor;
                Vector3 at = BodyCenter + Random.insideUnitSphere * 4f;
                Juice.Burst(at, Quaternion.identity, sphereMesh, ballMaterial, c, 14, 7f, 0.5f, 0.8f, 0.6f);
                LavaFx.Explosion(at, fireMaterial, 4.5f, 22, 8f);
                CameraShake.Shake(0.25f);
            }
            FlashLight(1f + Mathf.PingPong(age * 6f, 1.5f));
            yield return null;
        }
        Juice.Burst(BodyCenter, Quaternion.identity, sphereMesh, ballMaterial, accentColor, 60, 14f, 0.8f, 1.2f, 0.3f);
        LavaFx.Explosion(BodyCenter, fireMaterial, 14f, 120, 22f);
        Sfx.Boom(BodyCenter);
        CameraShake.Shake(1f);
        Hud.SetBossHealth(-1f, healthBarName, healthBarColor);
        if (GameDirector.Instance != null) GameDirector.Instance.AddBonus(defeatBonus);
        Hud.Banner("DRAGON DEFEATED", "+" + defeatBonus, healthBarColor, 1.6f);
        Active = false;
        body.gameObject.SetActive(false);
    }

    // ------------------------------------------------------------ the dragon model + animation
    Vector3 BodyCenter => body.position + Vector3.up * 0.5f;

    Transform body, wingL, wingR, head, jaw, mouth, orb;
    Transform[] tail;
    Vector3[] tailRest;
    Material orbMaterial;
    Mesh sphereMesh, cubeMesh, capsuleMesh;
    readonly Dictionary<(Color, float), Material> materials = new Dictionary<(Color, float), Material>();
    float yawBase, yawTime, flyTime, stun, punch, charge, lightBoost;
    bool entered;

    static Mesh PrimitiveMesh(PrimitiveType type)
    {
        var g = GameObject.CreatePrimitive(type);
        Mesh m = g.GetComponent<MeshFilter>().sharedMesh;
        Destroy(g);
        return m;
    }

    Material MaterialFor(Color c, float glowAmount)
    {
        if (materials.TryGetValue((c, glowAmount), out Material m)) return m;
        m = new Material(ballMaterial) { color = c };
        if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", 0.6f);
        if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", 0.2f);
        if (m.HasProperty("_EmissiveColor")) m.SetColor("_EmissiveColor", glowAmount > 0f ? c * glowAmount : Color.black);
        materials[(c, glowAmount)] = m;
        return m;
    }

    Transform Part(string name, Transform parent, Vector3 pos, Vector3 scale, Color c, PrimitiveType type = PrimitiveType.Sphere,
                   float glowAmount = 0f, Vector3 euler = default)
    {
        var g = new GameObject(name);
        g.transform.SetParent(parent, false);
        g.transform.localPosition = pos;
        g.transform.localScale = scale;
        g.transform.localEulerAngles = euler;
        g.AddComponent<MeshFilter>().sharedMesh = type == PrimitiveType.Cube ? cubeMesh : type == PrimitiveType.Capsule ? capsuleMesh : sphereMesh;
        g.AddComponent<MeshRenderer>().sharedMaterial = MaterialFor(c, glowAmount);
        return g.transform;
    }

    Transform Empty(string name, Transform parent, Vector3 pos)
    {
        var g = new GameObject(name);
        g.transform.SetParent(parent, false);
        g.transform.localPosition = pos;
        return g.transform;
    }

    void BuildModel()
    {
        sphereMesh = PrimitiveMesh(PrimitiveType.Sphere);
        cubeMesh = PrimitiveMesh(PrimitiveType.Cube);
        capsuleMesh = PrimitiveMesh(PrimitiveType.Capsule);

        Color main = bodyColor, light = scalesColor, belly = bellyColor, bone = hornColor, accent = accentColor;
        Color membrane = Color.Lerp(accentColor, Color.black, 0.85f), dark = Color.Lerp(bodyColor, Color.black, 0.5f);

        body = new GameObject("Dragon").transform;
        body.SetParent(transform, false);
        body.localScale = Vector3.one * modelScale;
        Transform r = body;

        Part("Body", r, Vector3.zero, new Vector3(3.2f, 2.8f, 5.2f), main);
        Part("Belly", r, new Vector3(0f, -0.55f, 0.3f), new Vector3(2.6f, 2f, 4.6f), belly, PrimitiveType.Sphere, bellyGlow);
        // glowing cracks across the chest and belly
        for (int i = 0; i < 5; i++)
            Part("ChestCrack", r, new Vector3(0f, -1.05f - 0.02f * i, 1.7f - i * 0.95f), new Vector3(2.0f - i * 0.1f, 0.1f, 0.16f), accent, PrimitiveType.Cube, glow * 0.8f);
        Part("Neck1", r, new Vector3(0f, 0.9f, 2.6f), Vector3.one * 1.7f, main);
        Part("Neck2", r, new Vector3(0f, 1.6f, 3.5f), Vector3.one * 1.5f, main);
        Part("Neck3", r, new Vector3(0f, 2.2f, 4.3f), Vector3.one * 1.35f, light);

        head = Empty("Head", r, new Vector3(0f, 2.7f, 5.0f));
        Part("Skull", head, new Vector3(0f, 0f, 0.3f), new Vector3(1.9f, 1.5f, 2.5f), light);
        Part("Snout", head, new Vector3(0f, -0.2f, 1.5f), new Vector3(1.2f, 0.9f, 1.6f), light);
        Part("MouthGlow", head, new Vector3(0f, -0.38f, 1.3f), new Vector3(0.8f, 0.3f, 1.8f), accent, PrimitiveType.Sphere, glow * 0.6f);
        jaw = Empty("JawPivot", head, new Vector3(0f, -0.45f, 0.9f));
        Part("Jaw", jaw, new Vector3(0f, 0f, 0.9f), new Vector3(1f, 0.45f, 1.9f), dark);
        mouth = Empty("Mouth", head, new Vector3(0f, -0.4f, 2.3f));
        orb = Part("ChargeOrb", mouth, Vector3.zero, Vector3.zero, Color.white, PrimitiveType.Sphere, 1f);
        orbMaterial = orb.GetComponent<MeshRenderer>().material;   // own instance: recoloured every shot

        for (int s = -1; s <= 1; s += 2)
        {
            Part("Eye", head, new Vector3(0.7f * s, 0.35f, 1.0f), Vector3.one * 0.5f, eyeColor, PrimitiveType.Sphere, eyeGlow);
            Part("Pupil", head, new Vector3(0.74f * s, 0.35f, 1.22f), new Vector3(0.12f, 0.34f, 0.12f), Color.black);
            Part("Horn", head, new Vector3(0.6f * s, 0.85f, -0.3f), new Vector3(0.3f, 0.75f, 0.3f), bone, PrimitiveType.Capsule, 0f, new Vector3(-50f, 0f, -14f * s));
            Part("HornTip", head, new Vector3(0.78f * s, 1.5f, -0.75f), new Vector3(0.17f, 0.26f, 0.17f), accent, PrimitiveType.Capsule, glow, new Vector3(-50f, 0f, -14f * s));
        }

        for (int i = 0; i < 6; i++)
            Part("Spike", r, new Vector3(0f, 1.55f - i * 0.12f, 2.4f - i * 1.0f), new Vector3(0.45f, 0.45f, 0.95f), accent, PrimitiveType.Cube, glow, new Vector3(0f, 0f, 45f));

        for (int s = -1; s <= 1; s += 2)
        {
            Transform w = Empty(s < 0 ? "WingL" : "WingR", r, new Vector3(1.3f * s, 1.0f, 0.3f));
            Part("Arm", w, new Vector3(1.6f * s, 0f, 0f), new Vector3(0.28f, 1.7f, 0.28f), main, PrimitiveType.Capsule, 0f, new Vector3(0f, 0f, 90f));
            Part("Membrane", w, new Vector3(3.2f * s, -0.1f, -0.9f), new Vector3(5.8f, 0.07f, 3.3f), membrane, PrimitiveType.Cube, glow * 0.08f);
            Part("Finger", w, new Vector3(5.2f * s, 0f, -0.2f), new Vector3(0.18f, 1.2f, 0.18f), bone, PrimitiveType.Capsule, 0f, new Vector3(70f, 0f, 90f));
            // glowing veins through the wing membrane
            for (int v = 0; v < 4; v++)
            {
                float ang = (-28f + v * 20f) * s;
                Part("Vein", w, new Vector3((2.6f + v * 0.5f) * s, 0.02f, -0.5f - v * 0.22f), new Vector3(4.6f - v * 0.45f, 0.1f, 0.1f), accent, PrimitiveType.Cube, glow * 0.7f, new Vector3(0f, ang, 0f));
            }
            Part("WingTip", w, new Vector3(5.7f * s, 0f, -0.9f), Vector3.one * 0.4f, accent, PrimitiveType.Sphere, glow * 1.4f);
            if (s < 0) wingL = w; else wingR = w;
            LavaFx.Fire(w, new Vector3(5.7f * s, 0f, -0.9f), fireMaterial, 1.5f, 26f, 0.7f, 2f);
        }

        tail = new Transform[7];
        tailRest = new Vector3[7];
        for (int i = 0; i < 7; i++)
        {
            tailRest[i] = new Vector3(0f, -0.2f - i * 0.05f, -2.8f - i * 1.15f);
            tail[i] = Part("Tail" + i, r, tailRest[i], Vector3.one * (1.6f * (1f - i / 8f) + 0.2f), i % 2 == 0 ? main : light);
        }
        Part("TailTip", tail[6], new Vector3(0f, 0f, -0.9f), new Vector3(0.9f, 0.9f, 1.4f), accent, PrimitiveType.Cube, glow * 1.3f, new Vector3(0f, 45f, 0f));
        LavaFx.Fire(tail[6], new Vector3(0f, 0f, -1.2f), fireMaterial, 2.2f, 30f, 0.9f, 2.5f);

        for (int s = -1; s <= 1; s += 2)
            Part("Leg", r, new Vector3(1.0f * s, -1.5f, 1.4f), new Vector3(0.7f, 1.5f, 0.7f), main, PrimitiveType.Capsule, 0f, new Vector3(-15f, 0f, 10f * s));

        // the dragon lights its surroundings
        var lightGo = new GameObject("DragonLight");
        lightGo.transform.SetParent(r, false);
        lightGo.transform.localPosition = new Vector3(0f, 2.5f, 2.5f);
        var l = lightGo.AddComponent<Light>();
        l.type = LightType.Point; l.color = new Color(1f, 0.5f, 0.15f); l.range = 70f; l.shadows = LightShadows.None;
        bodyLight = lightGo.AddComponent<HDAdditionalLightData>();
        bodyLight.SetIntensity(lightLumen, LightUnit.Lumen);
    }

    void FlashLight(float boost) => lightBoost = Mathf.Max(lightBoost, boost);

    // patrols an arc around the player, always facing them
    void Orbit(float dt, float speedScale)
    {
        Vector3 center = player.transform.position;
        flyTime += dt;
        yawTime += dt * speedScale * orbitSpeed * (stun > 0f ? 0.2f : 1f);
        float yaw = yawBase + Mathf.Sin(yawTime * 0.22f) * orbitArc;
        Vector3 pos = center + Quaternion.Euler(0f, yaw, 0f) * Vector3.forward * orbitDistance;
        pos.y = center.y + orbitHeight + Mathf.Sin(flyTime * 1.3f) * bobAmount;
        if (stun > 0f) pos += Random.insideUnitSphere * 0.25f;
        body.position = pos;

        Vector3 dir = center - pos;
        dir.y *= 0.5f;
        body.rotation = Quaternion.LookRotation(dir, Vector3.up);

        stun = Mathf.Max(0f, stun - dt);
        punch = Mathf.Max(0f, punch - dt * 3f);
        body.localScale = Vector3.one * modelScale * (1f + punch * 0.12f);
    }

    void Animate()
    {
        float flap = Mathf.Sin(Time.time * (stun > 0f ? 1.2f : wingFlapSpeed)) * 28f;
        wingR.localRotation = Quaternion.Euler(0f, 0f, flap);
        wingL.localRotation = Quaternion.Euler(0f, 0f, -flap);
        head.localRotation = Quaternion.Euler(Mathf.Sin(Time.time * 1.1f) * 4f, Mathf.Sin(Time.time * 0.7f) * 6f, stun > 0f ? 14f : 0f);
        jaw.localRotation = Quaternion.Euler(Mathf.Lerp(4f, 30f, charge) + (stun > 0f ? 20f : 0f), 0f, 0f);
        for (int i = 0; i < tail.Length; i++)
            tail[i].localPosition = tailRest[i] + new Vector3(Mathf.Sin(Time.time * 1.6f - i * 0.55f) * 0.3f * (i + 1), Mathf.Sin(Time.time * 1.1f - i * 0.4f) * 0.15f * i, 0f);

        lightBoost = Mathf.MoveTowards(lightBoost, 1f, Time.deltaTime * 3f);
        if (bodyLight != null) bodyLight.SetIntensity(lightLumen * (lightBoost + 0.5f * charge), LightUnit.Lumen);
    }

    // glowing orb in the mouth: k = 0..1 charge, c = colour of the coming ball
    void SetCharge(float k, Color c)
    {
        charge = k;
        orb.localScale = Vector3.one * (k * 1.5f);
        orbMaterial.color = c;
        if (orbMaterial.HasProperty("_EmissiveColor")) orbMaterial.SetColor("_EmissiveColor", c * (k * 2500f));
    }
}

/// <summary>A ball the dragon spits at the player; homes in on them (weaving if the dragon is set to).</summary>
public class DragonShot : MonoBehaviour
{
    public static readonly List<DragonShot> All = new List<DragonShot>();

    public int color;
    public float size = 1.2f;
    public bool dead;

    float speed, wobble, age;
    Vector3 basePosition;
    Transform target;

    void OnEnable() => All.Add(this);
    void OnDisable() => All.Remove(this);

    public void Init(int color, float speed, float wobble, float size, Transform target)
    {
        this.color = color;
        this.speed = speed;
        this.wobble = wobble;
        this.size = size;
        this.target = target;
        basePosition = transform.position;
    }

    void Update()
    {
        if (dead || target == null) return;
        age += Time.deltaTime;

        Vector3 to = target.position + Vector3.up * 0.2f - basePosition;
        float dist = to.magnitude;
        if (dist < 1.4f)
        {
            if (DragonBoss.Instance != null) DragonBoss.Instance.ShotReachedPlayer(this);
            return;
        }

        Vector3 dir = to / dist;
        basePosition += dir * speed * Time.deltaTime;

        float fade = Mathf.Clamp01((dist - 3f) / 10f);          // weaving calms down near the player
        Vector3 side = Vector3.Cross(dir, Vector3.up).normalized;
        transform.position = basePosition + side * (Mathf.Sin(age * 3.2f) * wobble * fade) + Vector3.up * (Mathf.Cos(age * 2.4f) * wobble * 0.5f * fade);
        transform.localScale = Vector3.one * (size + 0.14f * Mathf.Sin(age * 10f));
    }
}
