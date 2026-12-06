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

    // ---------------------------------------------------------------- hearts (top left, under the score)
    static Sprite heartSprite;
    Image[] hearts = new Image[0];
    int shownHealth;

    static Sprite HeartSprite()
    {
        if (heartSprite != null) return heartSprite;
        heartSprite = Resources.Load<Sprite>("Heart");
        if (heartSprite != null) return heartSprite;
        const int size = 64;
        var tex = new Texture2D(size, size, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear };
        for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float px = (x / (size - 1f) - 0.5f) * 2.7f, py = (y / (size - 1f) - 0.45f) * 2.7f;
                float a = px * px + py * py - 1f;
                float f = a * a * a - px * px * py * py * py;   // classic heart curve, f <= 0 inside
                tex.SetPixel(x, y, new Color(1f, 1f, 1f, Mathf.Clamp01(0.5f - f * 12f)));
            }
        tex.Apply();
        heartSprite = Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f);
        return heartSprite;
    }

    /// <summary>Shows 'max' hearts, 'current' of them filled. A lost heart flashes and pops.</summary>
    public void SetHealth(int current, int max)
    {
        if (hearts.Length != max)
        {
            foreach (Image h in hearts) if (h != null) Destroy(h.gameObject);
            hearts = new Image[max];
            for (int i = 0; i < max; i++)
            {
                var go = new GameObject("Heart" + i, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
                go.transform.SetParent(canvas.transform, false);
                var rt = (RectTransform)go.transform;
                rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0f, 1f);
                rt.sizeDelta = new Vector2(72f, 72f);
                rt.anchoredPosition = new Vector2(40f + i * 82f, -110f);
                hearts[i] = go.GetComponent<Image>();
                hearts[i].sprite = HeartSprite();
                hearts[i].raycastTarget = false;
                hearts[i].preserveAspect = true;
                hearts[i].color = Color.white;
                go.AddComponent<Shadow>().effectDistance = new Vector2(3f, -3f);
            }
            shownHealth = max;
        }

        for (int i = 0; i < hearts.Length; i++)
        {
            bool full = i < current;
            hearts[i].color = full ? Color.white : new Color(0.15f, 0.12f, 0.12f, 0.6f);
            if (i >= current && i < shownHealth) StartCoroutine(HeartPop(hearts[i].rectTransform));
        }
        shownHealth = current;
    }

    IEnumerator HeartPop(RectTransform rt)
    {
        float t = 0f;
        while (t < 0.4f)
        {
            t += Time.deltaTime;
            rt.localScale = Vector3.one * (1f + 0.8f * Mathf.Sin(Mathf.Clamp01(t / 0.4f) * Mathf.PI));
            yield return null;
        }
        rt.localScale = Vector3.one;
    }

    // ---------------------------------------------------------------- boss health bar (top centre)
    GameObject bossBar;
    RectTransform bossFill;
    Image bossFillImage;
    Text bossLabel;

    /// <summary>Shows the boss bar filled to 'fraction' (0..1). A negative value hides it.</summary>
    public void SetBossHealth(float fraction, string label, Color color)
    {
        if (fraction < 0f) { if (bossBar != null) { bossBar.SetActive(false); bossLabel.gameObject.SetActive(false); } return; }
        if (bossBar == null)
        {
            bossBar = new GameObject("BossBar", typeof(RectTransform));
            bossBar.transform.SetParent(canvas.transform, false);
            var rt = (RectTransform)bossBar.transform;
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 1f);
            rt.anchoredPosition = new Vector2(0f, -150f);
            rt.sizeDelta = new Vector2(760f, 26f);

            var back = new GameObject("Back", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            back.transform.SetParent(bossBar.transform, false);
            var brt = (RectTransform)back.transform;
            brt.anchorMin = Vector2.zero; brt.anchorMax = Vector2.one; brt.offsetMin = new Vector2(-4f, -4f); brt.offsetMax = new Vector2(4f, 4f);
            var bi = back.GetComponent<Image>(); bi.color = new Color(0f, 0f, 0f, 0.75f); bi.raycastTarget = false;

            var fill = new GameObject("Fill", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            fill.transform.SetParent(bossBar.transform, false);
            bossFill = (RectTransform)fill.transform;
            bossFill.anchorMin = Vector2.zero; bossFill.anchorMax = Vector2.one; bossFill.offsetMin = bossFill.offsetMax = Vector2.zero;
            bossFillImage = fill.GetComponent<Image>(); bossFillImage.raycastTarget = false;

            bossLabel = MakeText("BossLabel", new Vector2(0.5f, 1f), new Vector2(0f, -120f), 30, TextAnchor.UpperCenter, new Vector2(700f, 40f));
            bossLabel.transform.SetParent(bossBar.transform.parent, false);
        }
        bossBar.SetActive(true);
        bossLabel.gameObject.SetActive(true);
        bossLabel.text = label;
        bossFillImage.color = color;
        bossFill.anchorMax = new Vector2(Mathf.Clamp01(fraction), 1f);
        if (fraction <= 0f) bossLabel.gameObject.SetActive(false);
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

    /// <summary>Removes a sticky banner (after a paid continue).</summary>
    public void ClearHold()
    {
        if (bannerRoutine != null) StopCoroutine(bannerRoutine);
        bannerText.text = ""; subText.text = "";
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
