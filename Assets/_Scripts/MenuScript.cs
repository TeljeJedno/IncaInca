using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// Intro: fade in -> logo (PatientZero) animation -> at the shrink keyframe the screen cracks (sfx + CrackImg)
/// -> 1 s -> fade out -> start screen fades in. Pressing play fades out before the game scene loads.
/// </summary>
public class MenuScript : MonoBehaviour
{
    [SerializeField] float fadeTime = 1f;
    [Tooltip("Time inside the logo animation (Zoom1) where the logo shrinks.")]
    [SerializeField] float crackKeyTime = 0.6833f;
    [SerializeField] float logoClipLength = 1f;
    [SerializeField] float holdAfterCrack = 1f;

    Image panel;
    GameObject logo, crack, startScreen;
    bool starting;

    static GameObject Find(string name)
    {
        foreach (var t in FindObjectsByType<Transform>(FindObjectsInactive.Include))
            if (t.name == name && t.gameObject.scene.IsValid()) return t.gameObject;
        return null;
    }

    void Start()
    {
        panel = Find("Panel").GetComponent<Image>();
        logo = Find("PatientZero");
        crack = Find("CrackImg");
        startScreen = Find("StartSprite");

        // the Panel animator is replaced by the code fades below
        var pa = panel.GetComponent<Animator>();
        if (pa != null) pa.enabled = false;

        SetAlpha(1f);
        crack.SetActive(false);
        startScreen.SetActive(false);
        logo.SetActive(true);
        var anim = logo.GetComponent<Animator>();
        if (anim != null) anim.speed = 0f;               // the logo animation waits for the fade in

        StartCoroutine(Intro(anim));
    }

    IEnumerator Intro(Animator anim)
    {
        yield return Fade(1f, 0f);
        if (anim != null) anim.speed = 1f;

        yield return new WaitForSeconds(crackKeyTime);   // logo shrink keyframe
        crack.SetActive(true);
        PlayCrack();
        yield return new WaitForSeconds(Mathf.Max(0f, logoClipLength - crackKeyTime));
        if (anim != null) anim.speed = 0f;               // hold the last frame

        yield return new WaitForSeconds(holdAfterCrack);
        yield return Fade(0f, 1f);                       // FadeOut

        logo.SetActive(false);
        crack.SetActive(false);
        startScreen.SetActive(true);
        yield return Fade(1f, 0f);                       // the start sprite fades in
    }

    IEnumerator Fade(float from, float to)
    {
        for (float t = 0f; t < fadeTime; t += Time.unscaledDeltaTime)
        {
            SetAlpha(Mathf.Lerp(from, to, Mathf.SmoothStep(0f, 1f, t / fadeTime)));
            yield return null;
        }
        SetAlpha(to);
    }

    void SetAlpha(float a)
    {
        var c = panel.color; c.a = a; panel.color = c;
        panel.raycastTarget = a > 0.01f;                 // do not block the button when transparent
    }

    public void StartGame()
    {
        if (starting) return;
        starting = true;
        StartCoroutine(StartRoutine());
    }

    IEnumerator StartRoutine()
    {
        yield return Fade(panel.color.a, 1f);
        SceneManager.LoadScene(1);
    }

    // ---- glass crack sound, generated (no audio file in the project)
    void PlayCrack()
    {
        const int rate = 44100;
        int len = (int)(rate * 1.2f);
        var data = new float[len];
        var rng = new System.Random(7);
        for (int i = 0; i < len; i++)
        {
            float t = i / (float)rate;
            float n = (float)(rng.NextDouble() * 2.0 - 1.0);
            float impact = Mathf.Exp(-t * 30f) * (n * 0.8f + Mathf.Sin(2f * Mathf.PI * 70f * t) * 0.8f);
            float shards = 0f;
            for (int k = 0; k < 9; k++)                  // a burst of glassy ticks
            {
                float st = 0.03f + k * 0.07f + (k * 37 % 5) * 0.01f;
                float d = t - st;
                if (d > 0f) shards += Mathf.Exp(-d * 55f) * n * 0.45f + Mathf.Exp(-d * 40f) * Mathf.Sin(2f * Mathf.PI * (2400f + k * 310f) * d) * 0.25f;
            }
            data[i] = Mathf.Clamp((impact + shards) * 0.9f, -1f, 1f);
        }
        var clip = AudioClip.Create("Crack", len, 1, rate, false);
        clip.SetData(data, 0);
        var src = gameObject.AddComponent<AudioSource>();
        src.spatialBlend = 0f;
        src.PlayOneShot(clip, 1f);
    }
}
