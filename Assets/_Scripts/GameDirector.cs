using System.Collections;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

/// <summary>Runs the level: waves over several ball paths, score + combos, game over / victory.</summary>
public class GameDirector : MonoBehaviour
{
    [System.Serializable]
    public class Wave
    {
        [Tooltip("Balls spawned on each path (0 = path unused this wave). Same order as 'Paths'.")]
        public int[] ballsPerPath = { 30, 0, 0 };
        public float chainSpeed = 2f;
        [Range(2, 5)] public int colors = 4;
    }

    [SerializeField] TargetManagement[] paths;
    [SerializeField] Wave[] waves;

    [Header("Health")]
    [SerializeField] int maxHealth = 3;

    [Header("Scoring")]
    [SerializeField] int pointsPerBall = 10;
    [SerializeField] int reactionBonus = 50;
    [SerializeField] int maxMultiplier = 8;
    [Tooltip("Combo resets if no match happens for this many seconds.")]
    [SerializeField] float comboTimeout = 7f;

    [Header("Boss")]
    [Tooltip("Optional; found in the scene automatically. It appears in the wave set on the boss itself and that wave only ends when it is dead.")]
    [SerializeField] DragonBoss boss;

    WaveListener listener;
    GameHUD hud;
    int score, combo, waveIndex, health;
    float lastMatchTime;
    bool gameOver, finished;
    Transform player;

    public static GameDirector Instance { get; private set; }

    /// <summary>The player loses one heart (chain reached the end, bomb exploded in hand). No hearts left = death.</summary>
    public static void Hurt()
    {
        if (Instance != null) Instance.LoseHeart();
    }

    /// <summary>True while the level is running (not game over / victory).</summary>
    public bool Playing => !gameOver && !finished;

    /// <summary>Extra points (boss rewards).</summary>
    public void AddBonus(int amount) => AddScore(amount);

    public void HealPlayer(int hearts)
    {
        if (gameOver || finished) return;
        health = Mathf.Min(maxHealth, health + hearts);
        hud.SetHealth(health, maxHealth);
    }

    void LoseHeart()
    {
        if (gameOver || finished) return;
        health = Mathf.Max(0, health - 1);
        hud.SetHealth(health, maxHealth);
        CameraShake.Shake(0.7f);
        if (health > 0) return;

        gameOver = true;
        if (boss != null) boss.Stop();
        if (listener != null) listener.OnGameOver();
        foreach (var p in paths) p.Freeze();
        CameraShake.Shake(1f);
        hud.SetTimer("");
        GameProgress.Submit(SceneManager.GetActiveScene().name, score, false);
        hud.Hold("GAME OVER", "Score " + score.ToString("N0") + "   -   click to restart  -  ESC menu", new Color(1f, 0.3f, 0.3f));
    }

    void OnEnable()
    {
        Instance = this;
        TargetManagement.BallsDestroyedEvent += OnBallsDestroyed;
        TargetManagement.ShotMissedMatch += OnShotMissedMatch;
    }

    void OnDisable()
    {
        if (Instance == this) Instance = null;
        TargetManagement.BallsDestroyedEvent -= OnBallsDestroyed;
        TargetManagement.ShotMissedMatch -= OnShotMissedMatch;
    }

    void Start()
    {
        hud = GameHUD.Instance != null ? GameHUD.Instance : new GameObject("GameHUD").AddComponent<GameHUD>();
        var p = Object.FindAnyObjectByType<PlayerScript>();
        player = p != null ? p.transform : transform;
        health = maxHealth;
        hud.SetHealth(health, maxHealth);
        if (boss == null) boss = Object.FindAnyObjectByType<DragonBoss>();
        listener = Object.FindAnyObjectByType<WaveListener>();
        foreach (var path in paths) path.onChainReachedEnd.AddListener(OnChainReachedEnd);
        StartCoroutine(Run());
    }

    void Update()
    {
        if (combo > 0 && Time.time - lastMatchTime > comboTimeout) SetCombo(0, null);

        if (Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame)
            SceneManager.LoadScene("MainMenu");

        if ((gameOver || finished) && Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame && Time.timeSinceLevelLoad > 1f)
            SceneManager.LoadScene(SceneManager.GetActiveScene().name);
    }

    // ------------------------------------------------------------ flow
    IEnumerator Run()
    {
        yield return new WaitForSeconds(1.2f);
        if (listener != null) yield return listener.OnLevelStart();
        for (waveIndex = 0; waveIndex < waves.Length; waveIndex++)
        {
            Wave w = waves[waveIndex];
            hud.SetWave(waveIndex + 1, waves.Length);
            hud.Banner("WAVE " + (waveIndex + 1), "", new Color(0.4f, 0.9f, 1f), 1.5f);
            yield return new WaitForSeconds(2.2f);
            if (listener != null) yield return listener.OnWaveStart(waveIndex, waves.Length, paths);

            for (int i = 0; i < paths.Length; i++)
            {
                int n = i < w.ballsPerPath.Length ? w.ballsPerPath[i] : 0;
                paths[i].SetWave(n, w.chainSpeed, w.colors);
            }

            if (boss != null && waveIndex + 1 == boss.ActiveWave) boss.Appear();

            // wait until every chain is gone (and the dragon, if this is its wave)
            while (!gameOver && (!AllPathsEmpty() || (boss != null && boss.Active))) yield return null;
            if (gameOver) yield break;

            if (listener != null) yield return listener.OnWaveCleared(waveIndex, waves.Length, paths);
            hud.Banner("WAVE CLEARED", "+" + (500 * (waveIndex + 1)) + " bonus", new Color(1f, 0.85f, 0.3f), 1.8f);
            AddScore(500 * (waveIndex + 1));
            yield return new WaitForSeconds(2.2f);
        }

        finished = true;
        GameProgress.Submit(SceneManager.GetActiveScene().name, score, true);
        hud.SetTimer("");
        hud.Hold("VICTORY!", "Final score " + score.ToString("N0") + "   -   click to play again  -  ESC menu", new Color(1f, 0.85f, 0.3f));
    }

    bool AllPathsEmpty()
    {
        foreach (var p in paths) if (!p.IsEmpty) return false;
        return true;
    }

    // a chain head reached the end of its path: -1 heart (the chain pushes itself back)
    void OnChainReachedEnd() => LoseHeart();

    // ------------------------------------------------------------ score + combo
    void OnBallsDestroyed(int count, bool reaction, Vector3 pos)
    {
        if (gameOver) return;
        combo++;
        lastMatchTime = Time.time;
        Sfx.Pop(pos, combo);
        int mult = Mathf.Min(combo, maxMultiplier);
        int points = count * pointsPerBall * mult + Mathf.Max(0, count - 3) * 15 + (reaction ? reactionBonus : 0);
        AddScore(points);
        hud.Popup("+" + points, pos, reaction ? new Color(1f, 0.5f, 0.9f) : new Color(1f, 1f, 1f));
        SetCombo(combo, reaction ? "CHAIN REACTION!" : (count >= 5 ? "BIG MATCH!" : null));
    }

    void OnShotMissedMatch()
    {
        if (combo >= 3) hud.Popup("combo lost", player.position + Vector3.up * 2f + player.forward * 3f, new Color(1f, 0.5f, 0.5f));
        SetCombo(0, null);
    }

    void SetCombo(int value, string label)
    {
        combo = value;
        hud.Combo(value, label);
    }

    void AddScore(int amount)
    {
        score += amount;
        hud.SetScore(score);
    }
}
