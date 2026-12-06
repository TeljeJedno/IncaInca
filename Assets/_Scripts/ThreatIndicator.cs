using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Edge-of-screen arrows for dangers the player cannot see: a dragon ball flying in from the side or behind
/// (arrow in the ball's colour) and the head of a ball chain that is close to the end of its path (red, with a beep).
/// Add it to any object in the level; levels without it are not affected.
/// </summary>
public class ThreatIndicator : MonoBehaviour
{
    [Tooltip("Warn when the head of a chain has this many metres of path left.")]
    [SerializeField] float headWarnDistance = 55f;
    [SerializeField] float arrowSize = 84f;

    const int MaxArrows = 8;
    const float EdgeMargin = 90f;

    RectTransform[] arrows;
    Image[] images;
    Camera cam;
    float nextBeep;

    void Start()
    {
        var canvasGo = new GameObject("ThreatIndicator_Canvas");
        canvasGo.transform.SetParent(transform, false);
        var canvas = canvasGo.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 20;
        var scaler = canvasGo.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;

        Sprite sprite = MakeArrowSprite();
        arrows = new RectTransform[MaxArrows];
        images = new Image[MaxArrows];
        for (int i = 0; i < MaxArrows; i++)
        {
            var go = new GameObject("Arrow" + i, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            go.transform.SetParent(canvasGo.transform, false);
            arrows[i] = (RectTransform)go.transform;
            arrows[i].anchorMin = arrows[i].anchorMax = arrows[i].pivot = new Vector2(0.5f, 0.5f);
            images[i] = go.GetComponent<Image>();
            images[i].sprite = sprite;
            images[i].raycastTarget = false;
            go.SetActive(false);
        }
    }

    static Sprite MakeArrowSprite()
    {
        const int n = 96;
        var tex = new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
        for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                // chevron pointing up: the triangle minus a smaller one, soft edges
                float u = (x + 0.5f) / n * 2f - 1f, v = (y + 0.5f) / n;
                float tri = Mathf.Clamp01((v - Mathf.Abs(u) * 1.1f + 0.02f) * 14f) * Mathf.Clamp01((0.98f - v) * 14f);
                float cut = Mathf.Clamp01((v - 0.12f - Mathf.Abs(u) * 1.1f) * 14f);
                tex.SetPixel(x, y, new Color(1f, 1f, 1f, Mathf.Clamp01(tri - cut * 0.75f)));
            }
        tex.Apply();
        return Sprite.Create(tex, new Rect(0, 0, n, n), new Vector2(0.5f, 0.5f), 100f);
    }

    void LateUpdate()
    {
        if (arrows == null) return;
        for (int i = 0; i < MaxArrows; i++) arrows[i].gameObject.SetActive(false);
        if (GameDirector.Instance != null && !GameDirector.Instance.Playing) return;

        if (cam == null)
        {
            var p = FindAnyObjectByType<PlayerScript>();
            if (p != null) cam = p.GetComponentInChildren<Camera>();
            if (cam == null) return;
        }

        int n = 0;
        foreach (DragonShot s in DragonShot.All)
        {
            if (s.dead || n >= MaxArrows) continue;
            float near = Mathf.Clamp01(1f - Vector3.Distance(s.transform.position, cam.transform.position) / 40f);
            if (Place(n, s.transform.position, BallPalette.Get(s.color), 0.6f + 0.4f * near, 6f + 10f * near)) n++;
        }

        float worst = 0f;
        foreach (TargetManagement m in TargetManagement.Active)
        {
            if (!m.HasBalls || m.HeadRemaining > headWarnDistance || n >= MaxArrows) continue;
            float urgency = 1f - m.HeadRemaining / headWarnDistance;
            if (Place(n, m.HeadPosition, new Color(1f, 0.15f, 0.1f), 0.55f + 0.45f * urgency, 5f + 12f * urgency)) { n++; worst = Mathf.Max(worst, urgency); }
        }

        if (worst > 0.5f && Time.time >= nextBeep)
        {
            Sfx.Alert();
            nextBeep = Time.time + Mathf.Lerp(1.4f, 0.45f, worst);
        }
    }

    // returns true when the target is off screen and an arrow was drawn
    bool Place(int slot, Vector3 world, Color color, float strength, float pulseSpeed)
    {
        Vector3 local = cam.transform.InverseTransformPoint(world);
        bool behind = local.z <= 0.01f;
        if (!behind)
        {
            Vector3 vp = cam.WorldToViewportPoint(world);
            if (vp.x > 0.05f && vp.x < 0.95f && vp.y > 0.07f && vp.y < 0.93f) return false;     // visible: no arrow needed
        }

        Vector2 dir = new Vector2(local.x, local.y);
        if (behind && Mathf.Abs(dir.x) < 0.15f * Mathf.Max(1f, Mathf.Abs(local.z))) dir.x = dir.x < 0f ? -1f : 1f;
        if (dir.sqrMagnitude < 1e-6f) dir = Vector2.right;
        dir.Normalize();

        float hx = 960f - EdgeMargin, hy = 540f - EdgeMargin;
        float t = Mathf.Min(hx / Mathf.Max(Mathf.Abs(dir.x), 1e-4f), hy / Mathf.Max(Mathf.Abs(dir.y), 1e-4f));
        arrows[slot].anchoredPosition = dir * t;
        arrows[slot].localRotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(dir.y, dir.x) * Mathf.Rad2Deg - 90f);
        float pulse = 0.5f + 0.5f * Mathf.Sin(Time.time * pulseSpeed);
        arrows[slot].sizeDelta = Vector2.one * arrowSize * (0.85f + 0.3f * pulse * strength);
        images[slot].color = new Color(color.r, color.g, color.b, strength * (0.55f + 0.45f * pulse));
        arrows[slot].gameObject.SetActive(true);
        return true;
    }
}
