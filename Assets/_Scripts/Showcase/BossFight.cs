using System.Collections;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// Boss test for GameScene1. Everything lives on one object: disable it and the level plays as before.
/// Dragon shoots colour balls (cancel with the same colour); a black bomb ball sometimes replaces a colour in your inventory.
/// </summary>
public class BossFight : MonoBehaviour
{
    public static BossFight Instance { get; private set; }

    [Header("Assign (editor script does it)")]
    public Material baseMaterial;

    [Header("Boss")]
    public float bossMaxHealth = 14f;
    public float orbitDistance = 34f;
    public float orbitHeight = 21f;

    [Header("Player")]
    public int playerMaxHealth = 3;

    [Header("Bomb ball (inventory)")]
    [Tooltip("Seconds between bombs appearing in the inventory.")]
    public Vector2 bombInterval = new Vector2(8f, 14f);
    [Tooltip("How long the bomb may stay in the inventory before it blows up in your hand (-1 heart).")]
    public float bombHoldTime = 3f;
    public float bombRadius = 4.5f;
    public float bombBossDamage = 3f;
    public float firstBombDelay = 6f;

    [Header("Waves (the boss comes in the last one)")]
    public int[] ballsPerWave = { 30, 40, 30 };
    public float[] speedPerWave = { 1.0f, 1.1f, 0.8f };
    public int[] colorsPerWave = { 3, 4, 4 };

    bool bossActive, chainRestarting;
    int curWave;
    GameObject bossBar;
    enum State { Intro, Fight, Won, Lost }
    State state = State.Intro;

    PlayerScript player;
    TargetManagement[] chains;
    GameHUD hud;
    BossDragon dragon;
    Mesh sphere;

    int hp, phase = 1, score, streak, bombSlot = -1;   // bombSlot: 0 left, 1 right, -1 none
    float bossHp, bombTimer, bombHeld, flash;

    // UI
    Image[] hearts;
    RectTransform bossFill;
    Image flashImage;
    const float BossBarWidth = 900f;

    // ------------------------------------------------------------ lifecycle
    void Awake()
    {
        Instance = this;
        var director = FindAnyObjectByType<GameDirector>();
        if (director != null) director.enabled = false;   // the boss fight replaces the wave flow while this object is active
    }

    void OnEnable()
    {
        ShowcaseHooks.OnProjectileStep = OnProjectileStep;
        ShowcaseHooks.Detonate = Detonate;
        TargetManagement.BallsDestroyedEvent += OnChainBalls;
    }

    void OnDisable()
    {
        ShowcaseHooks.OnProjectileStep = null;
        ShowcaseHooks.Detonate = null;
        TargetManagement.BallsDestroyedEvent -= OnChainBalls;
    }

    void Start()
    {
        player = FindAnyObjectByType<PlayerScript>();
        chains = FindObjectsByType<TargetManagement>();
        hud = GameHUD.Instance != null ? GameHUD.Instance : new GameObject("GameHUD").AddComponent<GameHUD>();

        hp = playerMaxHealth;
        bossHp = bossMaxHealth;
        bombTimer = firstBombDelay;

        dragon = BossDragon.Build(baseMaterial, orbitDistance, orbitHeight, player.transform.eulerAngles.y);
        sphere = BossDragon.SphereMesh;
        dragon.gameObject.SetActive(false);   // appears in the last wave

        foreach (var c in chains) c.onChainReachedEnd.AddListener(OnChainEnd);
        BuildUI();
        RefreshUI();
        StartCoroutine(Run());
    }

    static readonly string[] WaveNames = { "WAVE ONE", "WAVE TWO", "WAVE THREE" };

    IEnumerator Run()
    {
        yield return new WaitForSeconds(1f);
        state = State.Fight;
        for (curWave = 0; curWave < ballsPerWave.Length && state == State.Fight; curWave++)
        {
            hud.Banner(WaveNames[Mathf.Min(curWave, WaveNames.Length - 1)], "", new Color(0.4f, 0.9f, 1f), 1f);
            yield return new WaitForSeconds(2.2f);
            if (state != State.Fight) yield break;

            bool last = curWave == ballsPerWave.Length - 1;
            StartWaveChain();
            if (last)
            {
                yield return new WaitForSeconds(2f);
                bossActive = true;
                dragon.gameObject.SetActive(true);
                dragon.Orbit(player.transform.position, 0f, 1f);
                bossBar.SetActive(true);
                CameraShake.Shake(0.5f);
                yield return new WaitForSeconds(1.5f);
                StartCoroutine(AttackLoop());
                while (state == State.Fight) yield return null;   // the boss decides the end
                yield break;
            }

            yield return new WaitForSeconds(1f);
            while (state == State.Fight && !AllChainsEmpty()) yield return null;
            yield return new WaitForSeconds(1.2f);
        }
    }

    bool AllChainsEmpty()
    {
        foreach (var c in chains) if (c != null && !c.IsEmpty) return false;
        return true;
    }

    void StartWaveChain()
    {
        int w = Mathf.Min(curWave, ballsPerWave.Length - 1);
        foreach (var c in chains) c.SetWave(ballsPerWave[w], speedPerWave[w], colorsPerWave[w]);
    }

    IEnumerator RestartChain(float delay)
    {
        chainRestarting = true;
        yield return new WaitForSeconds(delay);
        chainRestarting = false;
        if (state == State.Fight) StartWaveChain();
    }

    void OnChainBalls(int count, bool reaction, Vector3 pos)
    {
        if (state == State.Fight) AddScore(count * 10);
    }
    void Update()
    {
        float dt = Time.deltaTime;
        if (bossActive && dragon != null && !dragon.Dying)
            dragon.Orbit(player.transform.position, dt, phase == 3 ? 1.8f : phase == 2 ? 1.3f : 1f);

        if (Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame)
            SceneManager.LoadScene("MainMenu");
        if ((state == State.Won || state == State.Lost) && Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame && Time.timeSinceLevelLoad > 1f)
            SceneManager.LoadScene(SceneManager.GetActiveScene().name);

        if (state == State.Fight) UpdateBomb(dt);
        if (bossActive && state == State.Fight && !chainRestarting && AllChainsEmpty()) StartCoroutine(RestartChain(2f));   // keep the colour supply alive during the boss

        flash = Mathf.Max(0f, flash - dt * 1.8f);
        RefreshUI();
    }

    // ------------------------------------------------------------ attacks
    int Phase() => bossHp > bossMaxHealth * 0.64f ? 1 : bossHp > bossMaxHealth * 0.34f ? 2 : 3;

    // the dragon only shoots colours you actually hold (never the bomb)
    int PickShotColor()
    {
        int l = player.LeftColor, r = player.RightColor;
        if (l == BallPalette.Bomb) return r;
        if (r == BallPalette.Bomb) return l;
        return Random.value < 0.5f ? l : r;
    }

    IEnumerator AttackLoop()
    {
        while (state == State.Fight)
        {
            while (dragon != null && dragon.IsStunned) yield return null;
            phase = Phase();
            int volley = phase == 3 ? Random.Range(2, 4) : 1;
            float speed = phase == 1 ? 8f : phase == 2 ? 10f : 11.5f;
            float wobble = phase == 1 ? 0f : phase == 2 ? 1.2f : 2.2f;

            for (int i = 0; i < volley && state == State.Fight; i++)
            {
                int color = PickShotColor();
                Color c = BallPalette.Get(color);
                float t = 0f, charge = phase == 1 ? 0.8f : 0.6f;
                while (t < charge && state == State.Fight)
                {
                    if (dragon.IsStunned) { t = 0f; dragon.SetCharge(0f, c); yield return null; continue; }
                    t += Time.deltaTime;
                    dragon.SetCharge(t / charge, c);
                    yield return null;
                }
                dragon.SetCharge(0f, c);
                if (state != State.Fight) yield break;
                SpawnShot(color, speed, wobble);
                yield return new WaitForSeconds(0.45f);
            }
            yield return new WaitForSeconds(phase == 1 ? 3.0f : phase == 2 ? 2.2f : 1.8f);
        }
    }

    void SpawnShot(int color, float speed, float wobble)
    {
        var go = new GameObject("BossShot");
        go.transform.position = dragon.MouthPoint;
        go.transform.localScale = Vector3.one * 1.2f;
        go.AddComponent<MeshFilter>().sharedMesh = sphere;
        go.AddComponent<MeshRenderer>().sharedMaterial = baseMaterial;
        BallPalette.Apply(go, color);
        var shot = go.AddComponent<BossShot>();
        shot.Init(color, speed, wobble, player.transform);
        Juice.AttachTrail(go.transform, sphere, baseMaterial, BallPalette.Get(color), 0.55f, 0.4f, 6f);
        Juice.Burst(dragon.MouthPoint, Quaternion.identity, sphere, baseMaterial, BallPalette.Get(color), 10, 5f, 0.25f);
    }

    // ------------------------------------------------------------ projectile hook
    static float SegDist(Vector3 a, Vector3 b, Vector3 c, out Vector3 closest)
    {
        Vector3 ab = b - a;
        float l = ab.sqrMagnitude;
        float t = l > 0f ? Mathf.Clamp01(Vector3.Dot(c - a, ab) / l) : 0f;
        closest = a + ab * t;
        return Vector3.Distance(closest, c);
    }

    bool OnProjectileStep(Projectile p, Vector3 from, Vector3 to, float radius, int color)
    {
        if (state == State.Won || state == State.Lost) return false;
        bool bomb = color == BallPalette.Bomb;

        for (int i = BossShot.All.Count - 1; i >= 0; i--)
        {
            BossShot s = BossShot.All[i];
            if (s.dead) continue;
            if (SegDist(from, to, s.transform.position, out Vector3 hit) > radius + 0.65f) continue;

            if (bomb) { Detonate(hit); return true; }
            if (s.color == color) { Cancel(s, true); return true; }

            streak = 0;                                          // wrong colour: both bounce off
            Juice.Burst(hit, Quaternion.identity, sphere, baseMaterial, Color.white, 8, 5f, 0.18f);
            return true;
        }

        if (bossActive && dragon != null && !dragon.Dying && SegDist(from, to, dragon.BodyCenter, out Vector3 dHit) <= dragon.hitRadius + radius)
        {
            if (bomb) { Detonate(dHit); return true; }
            Juice.Burst(dHit, Quaternion.identity, sphere, baseMaterial, BallPalette.Get(color), 10, 6f, 0.2f);
            return true;
        }
        return false;
    }

    void Cancel(BossShot s, bool reward)
    {
        s.dead = true;
        Juice.Burst(s.transform.position, Quaternion.identity, sphere, baseMaterial, BallPalette.Get(s.color), 22, 8f, 0.3f, 0.7f, 0.8f);
        CameraShake.Shake(0.2f);
        Destroy(s.gameObject);
        if (!reward) return;

        streak++;
        AddScore(100 + 25 * Mathf.Min(streak, 10));
        if (streak % 5 == 0 && hp < playerMaxHealth) hp++;   // parry streak heals
        DamageBoss(1f);
    }

    // ------------------------------------------------------------ bomb (inventory ball)
    void UpdateBomb(float dt)
    {
        if (bombSlot < 0)
        {
            bombTimer -= dt;
            if (bombTimer > 0f) return;
            bombSlot = Random.value < 0.5f ? 0 : 1;
            bombHeld = 0f;
            player.SetSlot(bombSlot, BallPalette.Bomb);
            return;
        }

        int held = bombSlot == 0 ? player.LeftColor : player.RightColor;
        if (held != BallPalette.Bomb)               // it was thrown
        {
            bombSlot = -1;
            bombTimer = Random.Range(bombInterval.x, bombInterval.y);
            return;
        }

        bombHeld += dt;
        if (bombHeld >= bombHoldTime)               // held too long: blows up in your hand
        {
            player.SetSlot(bombSlot, TargetManagement.RandomPresentColor());
            bombSlot = -1;
            bombTimer = Random.Range(bombInterval.x, bombInterval.y);
            Explosion(player.transform.position + player.transform.forward * 1.5f);
            Damage(1);
        }
    }

    void Detonate(Vector3 point)
    {
        Explosion(point);
        foreach (var c in chains) if (c != null) c.ExplodeAt(point, bombRadius);

        for (int i = BossShot.All.Count - 1; i >= 0; i--)
        {
            BossShot s = BossShot.All[i];
            if (!s.dead && Vector3.Distance(s.transform.position, point) <= bombRadius + 2f) Cancel(s, false);
        }

        if (bossActive && dragon != null && !dragon.Dying && state == State.Fight &&
            Vector3.Distance(point, dragon.BodyCenter) <= dragon.hitRadius + bombRadius * 0.6f)
        {
            dragon.Stun(2.2f);
            DamageBoss(bombBossDamage);
        }
    }

    void Explosion(Vector3 point)
    {
        Juice.Burst(point, Quaternion.identity, sphere, baseMaterial, new Color(1f, 0.45f, 0.1f), 45, 12f, 0.5f, 0.9f, 0.4f);
        Juice.Burst(point, Quaternion.identity, sphere, baseMaterial, new Color(1f, 0.9f, 0.3f), 25, 7f, 0.35f, 0.7f, 0.2f);
        CameraShake.Shake(0.6f);
        StartCoroutine(Shockwave(point, bombRadius));
    }

    IEnumerator Shockwave(Vector3 point, float radius)
    {
        var go = new GameObject("Shockwave");
        go.transform.position = point;
        go.AddComponent<MeshFilter>().sharedMesh = sphere;
        var r = go.AddComponent<MeshRenderer>();
        var m = new Material(baseMaterial) { color = new Color(1f, 0.55f, 0.15f) };
        if (m.HasProperty("_EmissiveColor")) m.SetColor("_EmissiveColor", new Color(1f, 0.5f, 0.1f) * 1500f);
        r.sharedMaterial = m;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        float t = 0f;
        while (t < 0.35f)
        {
            t += Time.deltaTime;
            go.transform.localScale = Vector3.one * Mathf.Lerp(0.5f, radius * 2f, 1f - (1f - t / 0.35f) * (1f - t / 0.35f));
            yield return null;
        }
        Destroy(go);
        Destroy(m);
    }

    // ------------------------------------------------------------ health / flow
    public void PlayerHit(BossShot s)
    {
        if (s.dead) return;
        s.dead = true;
        Juice.Burst(s.transform.position, Quaternion.identity, sphere, baseMaterial, BallPalette.Get(s.color), 18, 6f, 0.3f);
        Destroy(s.gameObject);
        streak = 0;
        Damage(1);
    }

    void Damage(int amount)
    {
        if (state != State.Fight) return;
        hp = Mathf.Max(0, hp - amount);
        flash = 0.6f;
        CameraShake.Shake(0.8f);
        if (hp <= 0) Lose();
    }

    void OnChainEnd()
    {
        if (state != State.Fight) return;
        foreach (var c in chains) c.ClearAll();
        Damage(1);
        if (state == State.Fight) StartCoroutine(RestartChain(3f));
    }

    void DamageBoss(float amount)
    {
        if (state != State.Fight || !bossActive) return;
        bossHp = Mathf.Max(0f, bossHp - amount);
        dragon.Punch();
        if (bossHp <= 0f) { Win(); return; }
        int newPhase = Phase();
        if (newPhase != phase)
        {
            phase = newPhase;
            dragon.Stun(1.6f);
            CameraShake.Shake(0.7f);
        }
    }

    void Win()
    {
        state = State.Won;
        foreach (var s in BossShot.All.ToArray()) Cancel(s, false);
        foreach (var c in chains) c.Freeze();
        AddScore(2000 + hp * 500);
        StartCoroutine(dragon.Die(sphere, baseMaterial));
        hud.Hold("VICTORY", "", new Color(1f, 0.85f, 0.3f));
    }

    void Lose()
    {
        state = State.Lost;
        foreach (var c in chains) c.Freeze();
        if (bossActive) dragon.SetCharge(0f, Color.white);
        hud.Hold("YOU DIED", "", new Color(1f, 0.3f, 0.3f));
    }

    void AddScore(int amount)
    {
        score += amount;
        hud.SetScore(score);
    }

    // ------------------------------------------------------------ UI (hearts + boss bar only)
    void BuildUI()
    {
        var go = new GameObject("BossUI_Canvas");
        go.transform.SetParent(transform, false);
        var canvas = go.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 11;
        var sc = go.AddComponent<CanvasScaler>();
        sc.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        sc.referenceResolution = new Vector2(1920f, 1080f);
        sc.matchWidthOrHeight = 0.5f;
        Transform root = canvas.transform;

        flashImage = Img("Flash", root, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(4000f, 3000f), new Color(1f, 0f, 0f, 0f));

        hearts = new Image[playerMaxHealth];
        for (int i = 0; i < playerMaxHealth; i++)
            hearts[i] = Img("Heart" + i, root, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(40f + i * 64f, -130f), new Vector2(48f, 48f), Color.red, true);

        var bg = Img("BossBar", root, new Vector2(0.5f, 1f), new Vector2(0.5f, 0.5f), new Vector2(0f, -60f), new Vector2(BossBarWidth + 8f, 34f), new Color(0f, 0f, 0f, 0.7f));
        var fill = Img("Fill", bg.transform, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(4f, 0f), new Vector2(BossBarWidth, 26f), new Color(0.9f, 0.25f, 0.15f));
        bossFill = fill.rectTransform;
        bossBar = bg.gameObject;
        bossBar.SetActive(false);
    }

    Image Img(string name, Transform parent, Vector2 anchor, Vector2 pivot, Vector2 pos, Vector2 size, Color color, bool outline = false)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        go.transform.SetParent(parent, false);
        var rt = (RectTransform)go.transform;
        rt.anchorMin = rt.anchorMax = anchor;
        rt.pivot = pivot;
        rt.anchoredPosition = pos;
        rt.sizeDelta = size;
        var img = go.GetComponent<Image>();
        img.color = color;
        img.raycastTarget = false;
        if (outline)
        {
            var o = go.AddComponent<Outline>();
            o.effectColor = new Color(0f, 0f, 0f, 0.9f);
            o.effectDistance = new Vector2(3f, -3f);
        }
        return img;
    }

    void RefreshUI()
    {
        if (hearts == null) return;
        for (int i = 0; i < hearts.Length; i++)
            hearts[i].color = i < hp ? new Color(0.95f, 0.15f, 0.2f) : new Color(0.2f, 0.2f, 0.2f, 0.8f);
        bossFill.sizeDelta = new Vector2(BossBarWidth * Mathf.Clamp01(bossHp / bossMaxHealth), 26f);
        flashImage.color = new Color(1f, 0f, 0f, flash * 0.5f);
    }
}
