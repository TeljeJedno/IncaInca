using System.Collections;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

/// <summary>Runs the level: waves over several ball paths, score + combos, coin bonus rounds, game over / victory.</summary>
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

    [Header("Coin round (between waves)")]
    [SerializeField] GameObject coinPrefab;
    [SerializeField] int coinsPerRound = 12;
    [SerializeField] float coinRoundTime = 12f;
    [SerializeField] Vector2 coinDistance = new Vector2(6f, 11f);
    [SerializeField] Vector2 coinPitch = new Vector2(-20f, 50f);
    [SerializeField] Vector3 coinCenterOffset = new Vector3(0f, 1.4f, 0f);
    [SerializeField] int coinScore = 25;
    [SerializeField] int allCoinsBonus = 150;

    [Header("Scoring")]
    [SerializeField] int pointsPerBall = 10;
    [SerializeField] int reactionBonus = 50;
    [SerializeField] int maxMultiplier = 8;
    [Tooltip("Combo resets if no match happens for this many seconds.")]
    [SerializeField] float comboTimeout = 7f;

    GameHUD hud;
    int score, combo, waveIndex, coinsCollected;
    float lastMatchTime;
    bool gameOver, finished;
    Transform player;

    void OnEnable()
    {
        TargetManagement.BallsDestroyedEvent += OnBallsDestroyed;
        TargetManagement.ShotMissedMatch += OnShotMissedMatch;
        Coin.Collected += OnCoin;
    }

    void OnDisable()
    {
        TargetManagement.BallsDestroyedEvent -= OnBallsDestroyed;
        TargetManagement.ShotMissedMatch -= OnShotMissedMatch;
        Coin.Collected -= OnCoin;
    }

    void Start()
    {
        hud = GameHUD.Instance != null ? GameHUD.Instance : new GameObject("GameHUD").AddComponent<GameHUD>();
        var p = Object.FindAnyObjectByType<PlayerScript>();
        player = p != null ? p.transform : transform;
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
        for (waveIndex = 0; waveIndex < waves.Length; waveIndex++)
        {
            Wave w = waves[waveIndex];
            hud.SetWave(waveIndex + 1, waves.Length);
            hud.Banner("WAVE " + (waveIndex + 1), "Get ready!", new Color(0.4f, 0.9f, 1f), 1.5f);
            yield return new WaitForSeconds(2.2f);

            for (int i = 0; i < paths.Length; i++)
            {
                int n = i < w.ballsPerPath.Length ? w.ballsPerPath[i] : 0;
                paths[i].SetWave(n, w.chainSpeed, w.colors);
            }

            // wait until every chain is gone
            while (!gameOver && !AllPathsEmpty()) yield return null;
            if (gameOver) yield break;

            hud.Banner("WAVE CLEARED", "+" + (500 * (waveIndex + 1)) + " bonus", new Color(1f, 0.85f, 0.3f), 1.8f);
            AddScore(500 * (waveIndex + 1));
            yield return new WaitForSeconds(2.2f);
            yield return CoinRound();
            if (gameOver) yield break;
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

    IEnumerator CoinRound()
    {
        hud.Banner("BONUS COINS", "Shoot them all!", new Color(1f, 0.85f, 0.2f), 1.4f);
        coinsCollected = 0;
        Vector3 center = player.position + coinCenterOffset;
        for (int i = 0; i < coinsPerRound; i++)
        {
            Quaternion rot = Quaternion.Euler(Random.Range(coinPitch.x, coinPitch.y), Random.Range(0f, 360f), 0f);
            Vector3 pos = center + rot * Vector3.forward * Random.Range(coinDistance.x, coinDistance.y);
            Instantiate(coinPrefab, pos, Quaternion.identity);
            yield return new WaitForSeconds(0.06f);
        }

        float t = coinRoundTime;
        while (t > 0f && Coin.All.Count > 0 && !gameOver)
        {
            t -= Time.deltaTime;
            hud.SetTimer("COINS " + coinsCollected + " / " + coinsPerRound + "     " + Mathf.CeilToInt(t) + "s");
            yield return null;
        }
        hud.SetTimer("");

        if (coinsCollected == coinsPerRound)
        {
            AddScore(allCoinsBonus);
            hud.Banner("ALL COINS!", "+" + allCoinsBonus, new Color(1f, 0.85f, 0.2f), 1.2f);
            yield return new WaitForSeconds(1.8f);
        }
        foreach (Coin c in new System.Collections.Generic.List<Coin>(Coin.All)) c.Dismiss();
    }

    void OnChainReachedEnd()
    {
        if (gameOver || finished) return;
        gameOver = true;
        foreach (var p in paths) p.Freeze();
        CameraShake.Shake(1f);
        hud.SetTimer("");
        GameProgress.Submit(SceneManager.GetActiveScene().name, score, false);
        hud.Hold("GAME OVER", "Score " + score.ToString("N0") + "   -   click to restart  -  ESC menu", new Color(1f, 0.3f, 0.3f));
    }

    // ------------------------------------------------------------ score + combo
    void OnBallsDestroyed(int count, bool reaction, Vector3 pos)
    {
        if (gameOver) return;
        combo++;
        lastMatchTime = Time.time;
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

    void OnCoin(Coin coin)
    {
        coinsCollected++;
        AddScore(coinScore);
        hud.Popup("+" + coinScore, coin.transform.position, new Color(1f, 0.85f, 0.25f));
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
