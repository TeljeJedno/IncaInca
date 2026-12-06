using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

/// <summary>
/// Game-over screen in the style of mobile games: free cursor, a big pulsing RESPAWN (paid, time limited) button
/// that competes for attention, and smaller RESET / EXIT buttons below it. Built from code, no EventSystem needed.
/// </summary>
public class DeathMenu : MonoBehaviour
{
    public enum Choice { None, Respawn, Reset, Exit }

    class Btn
    {
        public RectTransform rt; public Image img; public Text label; public Color color; public bool enabled = true;
    }

    Canvas canvas;
    Font font;
    GameObject root;
    Text title, score, offerText, status;
    Image offerBarBack, offerBar;
    Btn respawn, reset, exit;
    Choice pending;

    bool offerOn, offerPaused, waiting;
    float offerLeft, offerTotal, shownAt;
    string price = "$0.99";

    public bool Visible => root != null && root.activeSelf;
    /// <summary>True while the respawn button can still be pressed.</summary>
    public bool RespawnAvailable => offerOn && (offerLeft > 0f || offerPaused || waiting);

    // ------------------------------------------------------------------ public API
    /// <param name="offerSeconds">Time the respawn offer stays (0 = no time limit). Ignored when canRespawn is false.</param>
    public void Show(int scoreValue, bool canRespawn, string priceLabel, float offerSeconds)
    {
        Build();
        root.SetActive(true);
        price = priceLabel;
        score.text = "Score  " + scoreValue.ToString("N0");
        offerOn = canRespawn;
        offerTotal = offerLeft = offerSeconds;
        offerPaused = false; waiting = false; pending = Choice.None;
        shownAt = Time.unscaledTime;
        SetStatus("", Color.white);
        Layout();

        Cursor.lockState = CursorLockMode.None;      // visible cursor first
        Cursor.visible = true;
    }

    public void Hide()
    {
        if (root != null) root.SetActive(false);
        Cursor.lockState = CursorLockMode.Locked;
        Cursor.visible = false;
    }

    /// <summary>The payment is running: the offer timer stops and the button shows it is waiting.</summary>
    public void SetWaiting(bool value) { waiting = value; offerPaused = value; Layout(); }

    public void SetStatus(string text, Color color) { Build(); status.text = text; status.color = color; }

    /// <summary>The button the player clicked since the last call.</summary>
    public Choice Poll() { var c = pending; pending = Choice.None; return c; }

    // ------------------------------------------------------------------ build
    void Build()
    {
        if (root != null) return;
        font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");

        var cgo = new GameObject("DeathMenu_Canvas");
        cgo.transform.SetParent(transform, false);
        canvas = cgo.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 30;
        var scaler = cgo.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;
        root = cgo;

        var dim = Img("Dim", Vector2.zero, Vector2.zero, new Color(0.02f, 0.02f, 0.06f, 0.62f));
        dim.rt.anchorMin = Vector2.zero; dim.rt.anchorMax = Vector2.one; dim.rt.offsetMin = dim.rt.offsetMax = Vector2.zero;

        title = Txt("Title", new Vector2(0f, 250f), 130, new Color(1f, 0.3f, 0.3f), new Vector2(1600f, 180f));
        title.text = "GAME OVER";
        score = Txt("Score", new Vector2(0f, 150f), 50, Color.white, new Vector2(1000f, 80f));

        respawn = Button("Respawn", new Vector2(700f, 150f));
        offerBarBack = Img("OfferBack", Vector2.zero, new Vector2(700f, 14f), new Color(0f, 0f, 0f, 0.55f)).img;
        offerBar = Img("OfferBar", Vector2.zero, new Vector2(700f, 14f), new Color(1f, 0.85f, 0.2f)).img;
        offerBar.rectTransform.pivot = new Vector2(0f, 0.5f);
        offerText = Txt("Offer", Vector2.zero, 30, new Color(1f, 0.9f, 0.5f), new Vector2(900f, 44f));
        status = Txt("Status", Vector2.zero, 32, Color.white, new Vector2(1400f, 50f));
        reset = Button("Reset", new Vector2(330f, 92f)); reset.label.text = "RESET";
        exit = Button("Exit", new Vector2(330f, 92f)); exit.label.text = "EXIT";
        reset.color = new Color(0.22f, 0.26f, 0.4f); exit.color = new Color(0.3f, 0.2f, 0.28f);
        root.SetActive(false);
    }

    (RectTransform rt, Image img) Img(string name, Vector2 pos, Vector2 size, Color color)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        go.transform.SetParent(canvas.transform, false);
        var rt = (RectTransform)go.transform;
        rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
        rt.anchoredPosition = pos; rt.sizeDelta = size;
        var img = go.GetComponent<Image>(); img.color = color; img.raycastTarget = false;
        return (rt, img);
    }

    Text Txt(string name, Vector2 pos, int size, Color color, Vector2 box, Transform parent = null)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
        go.transform.SetParent(parent != null ? parent : canvas.transform, false);
        var rt = (RectTransform)go.transform;
        rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
        rt.anchoredPosition = pos; rt.sizeDelta = box;
        var t = go.GetComponent<Text>();
        t.font = font; t.fontSize = size; t.alignment = TextAnchor.MiddleCenter; t.fontStyle = FontStyle.Bold;
        t.horizontalOverflow = HorizontalWrapMode.Overflow; t.verticalOverflow = VerticalWrapMode.Overflow;
        t.raycastTarget = false; t.color = color;
        var o = go.AddComponent<Outline>(); o.effectColor = new Color(0f, 0f, 0f, 0.85f); o.effectDistance = new Vector2(3f, -3f);
        return t;
    }

    Btn Button(string name, Vector2 size)
    {
        var (rt, img) = Img(name, Vector2.zero, size, Color.white);
        var b = new Btn { rt = rt, img = img, color = new Color(0.15f, 0.8f, 0.4f) };
        b.label = Txt("Label", Vector2.zero, 40, Color.white, size, rt);
        return b;
    }

    // ------------------------------------------------------------------ layout
    void Layout()
    {
        if (root == null) return;
        bool offer = offerOn;
        respawn.rt.gameObject.SetActive(offer);
        offerBarBack.gameObject.SetActive(offer && offerTotal > 0f);
        offerBar.gameObject.SetActive(offer && offerTotal > 0f);
        offerText.gameObject.SetActive(offer);

        if (offer)
        {
            respawn.rt.anchoredPosition = new Vector2(0f, 20f);
            offerBarBack.rectTransform.anchoredPosition = new Vector2(0f, -72f);
            offerBar.rectTransform.anchoredPosition = new Vector2(-350f, -72f);
            offerText.rectTransform.anchoredPosition = new Vector2(0f, -108f);
            status.rectTransform.anchoredPosition = new Vector2(0f, -160f);
            reset.rt.anchoredPosition = new Vector2(-190f, -250f);
            exit.rt.anchoredPosition = new Vector2(190f, -250f);
        }
        else
        {
            status.rectTransform.anchoredPosition = new Vector2(0f, 60f);
            reset.rt.anchoredPosition = new Vector2(-190f, -40f);
            exit.rt.anchoredPosition = new Vector2(190f, -40f);
        }
        respawn.enabled = !waiting;
        respawn.label.text = waiting ? "WAITING FOR PAYMENT..." : "RESPAWN  " + price;
        respawn.label.fontSize = waiting ? 40 : 62;
    }

    // ------------------------------------------------------------------ per frame
    void Update()
    {
        if (root == null || !root.activeSelf) return;
        float t = Time.unscaledTime;

        // time limited offer
        if (offerOn && offerTotal > 0f && !offerPaused)
        {
            offerLeft -= Time.unscaledDeltaTime;
            if (offerLeft <= 0f) { offerOn = false; Layout(); SetStatus("Respawn offer expired", new Color(1f, 0.7f, 0.5f)); }
        }
        if (offerOn)
        {
            float k = offerTotal > 0f ? Mathf.Clamp01(offerLeft / offerTotal) : 1f;
            offerBar.rectTransform.sizeDelta = new Vector2(700f * k, 14f);
            offerBar.color = Color.Lerp(new Color(1f, 0.25f, 0.2f), new Color(1f, 0.85f, 0.2f), k);
            offerText.text = offerTotal > 0f
                ? (waiting ? "" : "Offer ends in " + Mathf.CeilToInt(Mathf.Max(0f, offerLeft)) + "s")
                : "";
            // urgent: pulse faster in the last seconds
            float speed = offerTotal > 0f && offerLeft < 4f && !offerPaused ? 14f : 6f;
            float pulse = 0.5f + 0.5f * Mathf.Sin(t * speed);
            respawn.rt.localScale = Vector3.one * (waiting ? 1f : 1f + 0.05f * pulse);
        }

        // hover + click
        Vector2 mouse = Mouse.current != null ? Mouse.current.position.ReadValue() : new Vector2(-9999f, -9999f);
        Tint(respawn, mouse, offerOn ? Color.Lerp(new Color(0.12f, 0.78f, 0.38f), new Color(0.4f, 1f, 0.55f), 0.5f + 0.5f * Mathf.Sin(t * 6f)) : respawn.color);
        Tint(reset, mouse, reset.color);
        Tint(exit, mouse, exit.color);

        // short grace period: the player was probably still clicking to shoot when the last heart went
        if (Time.unscaledTime - shownAt > 0.6f && Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame)
        {
            if (offerOn && respawn.enabled && Over(respawn, mouse)) pending = Choice.Respawn;
            else if (Over(reset, mouse)) pending = Choice.Reset;
            else if (Over(exit, mouse)) pending = Choice.Exit;
        }
    }

    static bool Over(Btn b, Vector2 mouse) => b.rt.gameObject.activeInHierarchy && RectTransformUtility.RectangleContainsScreenPoint(b.rt, mouse, null);

    void Tint(Btn b, Vector2 mouse, Color baseColor)
    {
        if (!b.rt.gameObject.activeSelf) return;
        Color c = b.enabled ? baseColor : new Color(0.3f, 0.3f, 0.35f);
        if (b.enabled && Over(b, mouse)) c = Color.Lerp(c, Color.white, 0.25f);
        b.img.color = c;
    }
}
