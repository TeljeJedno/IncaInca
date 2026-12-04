using System.Collections;
using UnityEngine;
using UnityEngine.UI;

/// <summary>Builds and drives all in-game text (score, wave, combo, banners, floating popups) from code.</summary>
public class GameHUD : MonoBehaviour
{
    public static GameHUD Instance { get; private set; }

    Font font;
    Canvas canvas;
    Text scoreText, waveText, bannerText, subText, comboText, timerText;
    Camera cam;
    Coroutine bannerRoutine, comboRoutine;

    void Awake()
    {
        Instance = this;
        font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");

        var go = new GameObject("HUD_Canvas");
        go.transform.SetParent(transform, false);
        canvas = go.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 10;
        var scaler = go.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;

        scoreText = MakeText("Score", new Vector2(0f, 1f), new Vector2(40f, -30f), 54, TextAnchor.UpperLeft, new Vector2(700f, 90f));
        waveText = MakeText("Wave", new Vector2(0.5f, 1f), new Vector2(0f, -30f), 40, TextAnchor.UpperCenter, new Vector2(700f, 70f));
        timerText = MakeText("Timer", new Vector2(0.5f, 1f), new Vector2(0f, -85f), 34, TextAnchor.UpperCenter, new Vector2(700f, 60f));
        bannerText = MakeText("Banner", new Vector2(0.5f, 0.62f), Vector2.zero, 120, TextAnchor.MiddleCenter, new Vector2(1600f, 200f));
        subText = MakeText("Sub", new Vector2(0.5f, 0.62f), new Vector2(0f, -110f), 44, TextAnchor.MiddleCenter, new Vector2(1600f, 80f));
        comboText = MakeText("Combo", new Vector2(1f, 0.5f), new Vector2(-60f, 0f), 80, TextAnchor.MiddleRight, new Vector2(700f, 140f));

        bannerText.color = subText.color = comboText.color = new Color(1f, 1f, 1f, 0f);
        timerText.text = "";
        SetScore(0);
    }

    Text MakeText(string name, Vector2 anchor, Vector2 pos, int size, TextAnchor align, Vector2 box)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
        go.transform.SetParent(canvas.transform, false);
        var rt = (RectTransform)go.transform;
        rt.anchorMin = rt.anchorMax = rt.pivot = anchor;
        rt.anchoredPosition = pos;
        rt.sizeDelta = box;
        var t = go.GetComponent<Text>();
        t.font = font; t.fontSize = size; t.alignment = align; t.fontStyle = FontStyle.Bold;
        t.horizontalOverflow = HorizontalWrapMode.Overflow; t.verticalOverflow = VerticalWrapMode.Overflow;
        t.raycastTarget = false;
        t.color = Color.white;
        var o = go.AddComponent<Outline>();
        o.effectColor = new Color(0f, 0f, 0f, 0.8f);
        o.effectDistance = new Vector2(3f, -3f);
        return t;
    }

    public void SetScore(int score) => scoreText.text = "SCORE  " + score.ToString("N0");
    public void SetWave(int current, int total) => waveText.text = "WAVE " + current + " / " + total;
    public void SetTimer(string text) => timerText.text = text;

    public void Banner(string title, string sub, Color color, float hold = 1.8f)
    {
        if (bannerRoutine != null) StopCoroutine(bannerRoutine);
        bannerRoutine = StartCoroutine(BannerRoutine(title, sub, color, hold));
    }

    IEnumerator BannerRoutine(string title, string sub, Color color, float hold)
    {
        bannerText.text = title; subText.text = sub;
        float t = 0f;
        while (t < 0.3f)
        {
            t += Time.deltaTime;
            float k = Mathf.Clamp01(t / 0.3f);
            bannerText.transform.localScale = Vector3.one * Mathf.Lerp(1.5f, 1f, 1f - (1f - k) * (1f - k));
            bannerText.color = new Color(color.r, color.g, color.b, k);
            subText.color = new Color(1f, 1f, 1f, k);
            yield return null;
        }
        yield return new WaitForSeconds(hold);
        t = 0f;
        while (t < 0.5f)
        {
            t += Time.deltaTime;
            float a = 1f - Mathf.Clamp01(t / 0.5f);
            bannerText.color = new Color(color.r, color.g, color.b, a);
            subText.color = new Color(1f, 1f, 1f, a);
            yield return null;
        }
    }

    /// <summary>Sticky banner (game over / victory): stays until the scene reloads.</summary>
    public void Hold(string title, string sub, Color color)
    {
        if (bannerRoutine != null) StopCoroutine(bannerRoutine);
        bannerText.text = title; subText.text = sub;
        bannerText.color = color; subText.color = Color.white;
        bannerText.transform.localScale = Vector3.one;
    }

    public void Combo(int combo, string label)
    {
        if (comboRoutine != null) StopCoroutine(comboRoutine);
        if (combo < 2) { comboText.color = new Color(1f, 1f, 1f, 0f); return; }
        comboRoutine = StartCoroutine(ComboRoutine(combo, label));
    }

    IEnumerator ComboRoutine(int combo, string label)
    {
        comboText.text = (string.IsNullOrEmpty(label) ? "" : label + "\n") + "COMBO x" + combo;
        Color c = Color.Lerp(new Color(1f, 0.9f, 0.3f), new Color(1f, 0.3f, 0.5f), Mathf.Clamp01((combo - 2) / 8f));
        comboText.color = c;
        float t = 0f;
        while (t < 0.25f)
        {
            t += Time.deltaTime;
            comboText.transform.localScale = Vector3.one * (1f + 0.45f * Mathf.Sin(Mathf.Clamp01(t / 0.25f) * Mathf.PI));
            yield return null;
        }
        comboText.transform.localScale = Vector3.one;
    }

    public void Popup(string text, Vector3 world, Color color)
    {
        if (cam == null) cam = Object.FindAnyObjectByType<Camera>();
        if (cam == null) return;
        Vector3 sp = cam.WorldToScreenPoint(world);
        if (sp.z < 0f) return;
        StartCoroutine(PopupRoutine(text, sp, color));
    }

    IEnumerator PopupRoutine(string text, Vector3 screen, Color color)
    {
        var t = MakeText("Popup", Vector2.zero, Vector2.zero, 56, TextAnchor.MiddleCenter, new Vector2(500f, 90f));
        t.text = text; t.color = color;
        var rt = (RectTransform)t.transform;
        // overlay canvas: screen pixels -> canvas units
        float scale = canvas.scaleFactor;
        Vector2 start = new Vector2(screen.x, screen.y) / scale;
        float life = 0f;
        while (life < 1.1f)
        {
            life += Time.deltaTime;
            float k = life / 1.1f;
            rt.anchoredPosition = start + Vector2.up * (120f * k);
            t.transform.localScale = Vector3.one * (1f + 0.3f * Mathf.Sin(Mathf.Clamp01(k * 4f) * Mathf.PI));
            t.color = new Color(color.r, color.g, color.b, 1f - Mathf.Clamp01((k - 0.55f) / 0.45f));
            yield return null;
        }
        Destroy(t.gameObject);
    }
}
