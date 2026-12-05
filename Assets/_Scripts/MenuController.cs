using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// Glavni meni: naslov sa žabom, PLAY pomera kameru udesno ka tri nivoa (hram, vulkan, svemir),
/// izbor nivoa (sa najboljim rezultatom i zaključavanjem) i skok žabe u izabrani nivo.
/// </summary>
public class MenuController : MonoBehaviour
{
    [SerializeField] Camera cam;
    [SerializeField] Transform zaba;
    [SerializeField] Transform pozicijaNaslov, pozicijaIzbor;
    [SerializeField] Transform[] sidraNivoa;
    [SerializeField] Transform[] putanja1, putanja2, putanja3;
    [SerializeField] string[] imenaNivoa = { "INKA", "VULKAN", "SVEMIR" };
    [SerializeField] float fovNaslov = 60f, fovIzbor = 30f, fovPracenje = 48f;
    [SerializeField] Vector3 pomerajKamere = new Vector3(0f, 7f, -26f);

    [Header("Testiranje")]
    [Tooltip("Otključava sve nivoe (za lako testiranje u editoru).")]
    [SerializeField] bool otkljucajSveNivoe;

    enum Stanje { Naslov, Kretanje, Izbor, Skakanje }
    Stanje stanje = Stanje.Naslov;

    Font font;
    Canvas canvas;
    GameObject naslovUI, izborUI;
    public Button[] kartice = new Button[3];
    public TextMeshProUGUI[] karticeTekst = new TextMeshProUGUI[3];
    Image zatamnjenje;
    Vector3 zabaSkala;
    bool prati;

    void Start()
    {
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
        Time.timeScale = 1f;
        font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        zabaSkala = zaba.localScale;
        cam.transform.SetPositionAndRotation(pozicijaNaslov.position, pozicijaNaslov.rotation);
        cam.fieldOfView = fovNaslov;
        NapraviUI();
        StartCoroutine(Zatamni(1f, 0f, 0.8f));
    }

    void Update()
    {
        if (stanje != Stanje.Skakanje)
        {
            float d = Time.time * 2.4f;
            zaba.localScale = new Vector3(zabaSkala.x * (1f - 0.015f * Mathf.Sin(d)), zabaSkala.y * (1f + 0.03f * Mathf.Sin(d)), zabaSkala.z * (1f - 0.015f * Mathf.Sin(d)));
        }
        if (stanje == Stanje.Izbor) PostaviKartice();
    }

    void LateUpdate()
    {
        if (!prati) return;
        float k = 1f - Mathf.Exp(-2.4f * Time.deltaTime);
        Vector3 cilj = zaba.position + pomerajKamere;
        cam.transform.position = Vector3.Lerp(cam.transform.position, cilj, k);
        Quaternion rot = Quaternion.LookRotation(zaba.position + Vector3.up * 2f - cam.transform.position);
        cam.transform.rotation = Quaternion.Slerp(cam.transform.rotation, rot, k);
        cam.fieldOfView = Mathf.Lerp(cam.fieldOfView, fovPracenje, k);
    }

    // ------------------------------------------------------------ UI
    void NapraviUI()
    {
        var go = new GameObject("MeniUI");
        go.transform.SetParent(transform, false);
        canvas = go.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        var skaler = go.AddComponent<CanvasScaler>();
        skaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        skaler.referenceResolution = new Vector2(1920f, 1080f);
        skaler.matchWidthOrHeight = 0.5f;
        go.AddComponent<GraphicRaycaster>();

        naslovUI = GameObject.FindWithTag("StartMenu");
        /*  Razvuci(naslovUI);
          Tekst(naslovUI.transform, "INCA INCA", new Vector2(0.24f, 0.74f), Vector2.zero, 118, new Color(1f, 0.9f, 0.5f));
          Tekst(naslovUI.transform, "pucaj, spajaj boje, spasi hram", new Vector2(0.24f, 0.64f), Vector2.zero, 36, Color.white);
          Dugme(naslovUI.transform, "IGRAJ", new Vector2(0.24f, 0.46f), new Vector2(440f, 110f), 64, new Color(0.25f, 0.65f, 0.3f), () => StartCoroutine(IdiNaIzbor()));
          Dugme(naslovUI.transform, "IZLAZ", new Vector2(0.24f, 0.32f), new Vector2(440f, 90f), 50, new Color(0.55f, 0.2f, 0.2f), Izlaz);
        */
        izborUI = GameObject.FindWithTag("SelectMenu");
        /*
        Razvuci(izborUI);
        Tekst(izborUI.transform, "IZABERI NIVO", new Vector2(0.5f, 0.92f), Vector2.zero, 72, Color.white);
        for (int i = 0; i < 3; i++)
        {
            int nivo = i;
            kartice[i] = Dugme(izborUI.transform, "", new Vector2(0.5f, 0.78f), new Vector2(380f, 180f), 38, new Color(0.15f, 0.2f, 0.28f, 0.92f), () => IzaberiNivo(nivo));
            karticeTekst[i] = kartice[i].GetComponentInChildren<Text>();
        }
        Dugme(izborUI.transform, "NAZAD", new Vector2(0.07f, 0.93f), new Vector2(240f, 80f), 40, new Color(0.3f, 0.3f, 0.35f), () => StartCoroutine(IdiNaNaslov()));
        */
        izborUI.SetActive(false);

        var z = new GameObject("Zatamnjenje", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        z.transform.SetParent(go.transform, false);
        Razvuci(z);
        zatamnjenje = z.GetComponent<Image>();
        zatamnjenje.color = Color.black;
        zatamnjenje.raycastTarget = false;
    }

    static void Razvuci(GameObject g)
    {
        var rt = (RectTransform)g.transform;
        rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one; rt.offsetMin = rt.offsetMax = Vector2.zero;
    }

    Text Tekst(Transform roditelj, string tekst, Vector2 sidro, Vector2 poz, int velicina, Color boja)
    {
        var g = new GameObject("Tekst", typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
        g.transform.SetParent(roditelj, false);
        var rt = (RectTransform)g.transform;
        rt.anchorMin = rt.anchorMax = rt.pivot = sidro;
        rt.anchoredPosition = poz; rt.sizeDelta = new Vector2(1400f, velicina * 1.6f);
        var t = g.GetComponent<Text>();
        t.font = font; t.fontSize = velicina; t.fontStyle = FontStyle.Bold; t.alignment = TextAnchor.MiddleCenter;
        t.horizontalOverflow = HorizontalWrapMode.Overflow; t.verticalOverflow = VerticalWrapMode.Overflow;
        t.color = boja; t.text = tekst; t.raycastTarget = false;
        var o = g.AddComponent<Outline>(); o.effectColor = new Color(0f, 0f, 0f, 0.85f); o.effectDistance = new Vector2(3f, -3f);
        return t;
    }

    Button Dugme(Transform roditelj, string tekst, Vector2 sidro, Vector2 velicina, int fontVel, Color boja, UnityEngine.Events.UnityAction akcija)
    {
        var g = new GameObject("Dugme", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Button));
        g.transform.SetParent(roditelj, false);
        var rt = (RectTransform)g.transform;
        rt.anchorMin = rt.anchorMax = rt.pivot = sidro; rt.sizeDelta = velicina; rt.anchoredPosition = Vector2.zero;
        g.GetComponent<Image>().color = boja;
        var b = g.GetComponent<Button>();
        b.onClick.AddListener(akcija);
        var cb = b.colors; cb.highlightedColor = new Color(1.15f, 1.15f, 1.15f); cb.pressedColor = new Color(0.8f, 0.8f, 0.8f); cb.disabledColor = new Color(0.55f, 0.55f, 0.55f, 0.8f);
        b.colors = cb;
        var t = Tekst(g.transform, tekst, new Vector2(0.5f, 0.5f), Vector2.zero, fontVel, Color.white);
        ((RectTransform)t.transform).sizeDelta = velicina;
        return b;
    }

    void PostaviKartice()
    {
        for (int i = 0; i < 3; i++)
        {
            Vector3 sp = cam.WorldToScreenPoint(sidraNivoa[i].position);
            //var rt = (RectTransform)kartice[i].transform;
            float skala = canvas.scaleFactor;
           // rt.anchoredPosition = new Vector2((new[] { 0.36f, 0.6f, 0.84f }[i] - 0.5f) * (Screen.width / skala), 0f);

            bool otkljucan = otkljucajSveNivoe || GameProgress.Unlocked(i);
            kartice[i].interactable = otkljucan;
            karticeTekst[i].text = (i + 1) + "  " + imenaNivoa[i] + "\n" +
                (otkljucan ? "Najbolji: " + GameProgress.Best(i).ToString("N0") : "ZAKLJUČANO\npređi prethodni nivo");
        }
    }

    // ------------------------------------------------------------ tok
    public void TriggerUIIzbor()
    {
        StartCoroutine(IdiNaIzbor());
    }
    public void TriggerUINaslov()
    {
        StartCoroutine(IdiNaNaslov());
    }
    IEnumerator IdiNaIzbor()
    {
        Debug.Log("[Meni] IGRAJ pritisnuto t=" + Time.time);
        stanje = Stanje.Kretanje;
        naslovUI.SetActive(false);
        yield return Kamera(pozicijaIzbor, 1.9f, fovIzbor);
        izborUI.SetActive(true);
        PostaviKartice();
        stanje = Stanje.Izbor;
    }

    IEnumerator IdiNaNaslov()
    {
        stanje = Stanje.Kretanje;
        izborUI.SetActive(false);
        yield return Kamera(pozicijaNaslov, 1.6f, fovNaslov);
        naslovUI.SetActive(true);
        stanje = Stanje.Naslov;
    }

    IEnumerator Kamera(Transform cilj, float trajanje, float fov)
    {
        Vector3 p0 = cam.transform.position; Quaternion r0 = cam.transform.rotation; float f0 = cam.fieldOfView;
        for (float t = 0f; t < 1f; t += Time.deltaTime / trajanje)
        {
            float k = Mathf.SmoothStep(0f, 1f, t);
            cam.transform.SetPositionAndRotation(Vector3.Lerp(p0, cilj.position, k), Quaternion.Slerp(r0, cilj.rotation, k));
            cam.fieldOfView = Mathf.Lerp(f0, fov, k);
            yield return null;
        }
        cam.transform.SetPositionAndRotation(cilj.position, cilj.rotation);
        cam.fieldOfView = fov;
    }

    public void IzaberiNivo(int nivo)
    {
        if (stanje != Stanje.Izbor) return;
        Debug.Log("[Meni] izabran nivo " + nivo + " t=" + Time.time);
        stanje = Stanje.Skakanje;
        izborUI.SetActive(false);
        StartCoroutine(UdjiUNivo(nivo));
    }

    IEnumerator UdjiUNivo(int nivo)
    {
        Transform[] putanja = nivo == 0 ? putanja1 : nivo == 1 ? putanja2 : putanja3;
        prati = true;
        for (int i = 0; i < putanja.Length; i++)
        {
            bool poslednji = i == putanja.Length - 1;
            // u svemir se ne skače kao po zemlji: poslednji skok je veliki, pa žaba lebdi
            yield return Skok(putanja[i].position, poslednji && nivo == 2 ? 7f : 1.6f + Vector3.Distance(zaba.position, putanja[i].position) * 0.22f,
                              poslednji && nivo == 2 ? 1.4f : 0.5f + Vector3.Distance(zaba.position, putanja[i].position) * 0.03f);
        }
        if (nivo == 2)
        {
            Vector3 mesto = zaba.position;
            for (float t = 0f; t < 1.6f; t += Time.deltaTime)
            {
                zaba.position = mesto + Vector3.up * Mathf.Sin(t * 4f) * 0.35f;
                zaba.Rotate(0f, 140f * Time.deltaTime, 0f, Space.World);
                yield return null;
            }
        }
        else yield return new WaitForSeconds(0.5f);

        yield return Zatamni(0f, 1f, 0.7f);
        SceneManager.LoadScene(GameProgress.Scenes[nivo]);
    }

    IEnumerator Skok(Vector3 cilj, float visina, float trajanje)
    {
        Vector3 pocetak = zaba.position;
        Vector3 smer = cilj - pocetak; smer.y = 0f;
        if (smer.sqrMagnitude > 0.01f) zaba.rotation = Quaternion.LookRotation(-smer.normalized);

        yield return Skala(new Vector3(1.15f, 0.78f, 1.15f), 0.16f);
        for (float t = 0f; t < 1f; t += Time.deltaTime / trajanje)
        {
            Vector3 p = Vector3.Lerp(pocetak, cilj, t);
            p.y += Mathf.Sin(t * Mathf.PI) * visina;
            zaba.position = p;
            float s = Mathf.Sin(t * Mathf.PI);
            zaba.localScale = Vector3.Scale(zabaSkala, new Vector3(1f - 0.1f * s, 1f + 0.2f * s, 1f - 0.1f * s));
            yield return null;
        }
        zaba.position = cilj;
        CameraShakeSafe();
        yield return Skala(new Vector3(1.2f, 0.72f, 1.2f), 0.07f);
        yield return Skala(Vector3.one, 0.14f);
    }

    void CameraShakeSafe() { CameraShake.Shake(0.08f); }

    IEnumerator Skala(Vector3 cilj, float trajanje)
    {
        Vector3 s0 = zaba.localScale, s1 = Vector3.Scale(zabaSkala, cilj);
        for (float t = 0f; t < 1f; t += Time.deltaTime / trajanje)
        {
            zaba.localScale = Vector3.Lerp(s0, s1, Mathf.SmoothStep(0f, 1f, t));
            yield return null;
        }
        zaba.localScale = s1;
    }

    IEnumerator Zatamni(float od, float do_, float trajanje)
    {
        for (float t = 0f; t < 1f; t += Time.deltaTime / trajanje)
        {
            zatamnjenje.color = new Color(0f, 0f, 0f, Mathf.Lerp(od, do_, t));
            yield return null;
        }
        zatamnjenje.color = new Color(0f, 0f, 0f, do_);
    }

    void Izlaz()
    {
#if UNITY_EDITOR
        UnityEditor.EditorApplication.isPlaying = false;
#else
        Application.Quit();
#endif
    }
}



