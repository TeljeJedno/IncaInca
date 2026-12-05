using UnityEngine;

/// <summary>Najbolji rezultati i otključavanje nivoa (čuva se u PlayerPrefs).</summary>
public static class GameProgress
{
    public static readonly string[] Scenes = { "GameScene1", "GameScene2", "GameScene3" };

    public static int Best(int level) => PlayerPrefs.GetInt("best_" + Scenes[level], 0);
    public static bool Cleared(int level) => PlayerPrefs.GetInt("cleared_" + Scenes[level], 0) == 1;

    /// <summary>Prvi nivo je uvek otvoren, svaki sledeći tek kad se pređe prethodni.</summary>
    public static bool Unlocked(int level) => level <= 0 || Cleared(level - 1);

    public static void Submit(string scene, int score, bool victory)
    {
        if (score > PlayerPrefs.GetInt("best_" + scene, 0)) PlayerPrefs.SetInt("best_" + scene, score);
        if (victory) PlayerPrefs.SetInt("cleared_" + scene, 1);
        PlayerPrefs.Save();
    }

    public static void ResetAll()
    {
        foreach (string s in Scenes) { PlayerPrefs.DeleteKey("best_" + s); PlayerPrefs.DeleteKey("cleared_" + s); }
        PlayerPrefs.Save();
    }
}
