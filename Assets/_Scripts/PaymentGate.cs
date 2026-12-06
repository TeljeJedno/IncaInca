using System.Collections;
using UnityEngine;
using UnityEngine.Networking;

/// <summary>
/// "Continue?" after the last heart is lost: the player pays on the Payten hosted payment page (opens in the browser)
/// and the game continues by itself as soon as the payment backend has confirmed the payment with the gateway.
///
/// Flow:  game -> POST backend /api/create-payment -> backend asks the gateway for a SESSIONTOKEN -> game opens the
/// payment link in the browser -> game polls GET /api/status until "paid" -> POST /api/consume -> Paid.
/// The merchant credentials live ONLY in the backend (PaymentBackend/.env). Start it with:  node server.js
///
/// Add it next to the GameDirector. Levels without it keep the plain game over.
/// </summary>
public class PaymentGate : MonoBehaviour
{
    public enum Phase { Idle, Creating, Waiting, Paid, Failed }

    [Header("Backend")]
    [Tooltip("Address of the payment backend (PaymentBackend/server.js). Empty = continue is switched off.")]
    [SerializeField] string backendUrl = "http://localhost:3000";
    [Tooltip("Shown to the gateway as the paying customer.")]
    [SerializeField] string customerName = "player";
    [SerializeField] float pollSeconds = 1.5f;
    [Tooltip("Give up waiting for the payment after this many seconds.")]
    [SerializeField] float timeoutSeconds = 600f;

    [Header("Respawn offer")]
    [Tooltip("Price text shown on the RESPAWN button.")]
    [SerializeField] string priceLabel = "$0.99";
    [Tooltip("Seconds the RESPAWN offer stays after dying (0 = no time limit).")]
    [SerializeField] float offerSeconds = 12f;

    [Header("Continue")]
    [Tooltip("How many times per run the player may pay to continue (0 = continue is switched off).")]
    [SerializeField] int maxContinues = 1;
    [Tooltip("Hearts given back after paying (0 = all hearts).")]
    [SerializeField] int heartsOnContinue = 0;
    [Tooltip("How far the balls are pushed back from the end after continuing, in metres.")]
    [SerializeField] float pushBack = 18f;

    [System.Serializable] class CreateReq { public string customer; }
    [System.Serializable] class CreateRes { public string orderId; public string paymentUrl; }
    [System.Serializable] class StatusRes { public string status; public string detail; }
    [System.Serializable] class ConsumeReq { public string orderId; }

    int used;
    string orderId;

    public Phase CurrentPhase { get; private set; }
    /// <summary>Short reason shown to the player after a failure.</summary>
    public string Message { get; private set; } = "";

    public bool CanContinue => maxContinues > used && !string.IsNullOrWhiteSpace(backendUrl);
    public bool Busy => CurrentPhase == Phase.Creating || CurrentPhase == Phase.Waiting;
    public string PriceLabel => priceLabel;
    public float OfferSeconds => offerSeconds;
    public int HeartsOnContinue => heartsOnContinue;
    public float PushBack => pushBack;

    /// <summary>Called by the GameDirector when the player really continues.</summary>
    public void Used() { used++; CurrentPhase = Phase.Idle; Message = ""; }

    /// <summary>Starts (or retries) the payment: asks the backend for a link, opens it, then waits for the confirmation.</summary>
    public void StartPayment()
    {
        if (Busy || !CanContinue) return;
        StartCoroutine(Flow());
    }

    string Url(string path) => backendUrl.TrimEnd('/') + path;

    IEnumerator Flow()
    {
        CurrentPhase = Phase.Creating; Message = "";

        string body = JsonUtility.ToJson(new CreateReq { customer = customerName });
        CreateRes created = null;
        using (var req = Post(Url("/api/create-payment"), body))
        {
            yield return req.SendWebRequest();
            if (req.result != UnityWebRequest.Result.Success) { Fail("Payment server not reachable"); yield break; }
            created = JsonUtility.FromJson<CreateRes>(req.downloadHandler.text);
        }
        if (created == null || string.IsNullOrEmpty(created.orderId) || string.IsNullOrEmpty(created.paymentUrl)) { Fail("Payment could not be started"); yield break; }

        orderId = created.orderId;
        Application.OpenURL(created.paymentUrl);
        CurrentPhase = Phase.Waiting;

        float waited = 0f;
        while (waited < timeoutSeconds)
        {
            yield return new WaitForSecondsRealtime(pollSeconds);
            waited += pollSeconds;

            using (var req = UnityWebRequest.Get(Url("/api/status?orderId=" + UnityWebRequest.EscapeURL(orderId))))
            {
                req.timeout = 8;
                yield return req.SendWebRequest();
                if (req.result != UnityWebRequest.Result.Success) continue;          // a hiccup: keep waiting
                var s = JsonUtility.FromJson<StatusRes>(req.downloadHandler.text);
                if (s == null) continue;
                if (s.status == "paid") { yield return Confirm(); yield break; }
                if (s.status == "failed") { Fail(string.IsNullOrEmpty(s.detail) ? "Payment declined" : "Payment declined: " + s.detail); yield break; }
                if (s.status == "expired" || s.status == "unknown" || s.status == "consumed") { Fail("Payment expired"); yield break; }
            }
        }
        Fail("Payment timed out");
    }

    // tell the backend the paid order is taken (it can only be taken once)
    IEnumerator Confirm()
    {
        using (var req = Post(Url("/api/consume"), JsonUtility.ToJson(new ConsumeReq { orderId = orderId })))
        {
            yield return req.SendWebRequest();
            if (req.result != UnityWebRequest.Result.Success) { Fail("Payment server not reachable"); yield break; }
        }
        CurrentPhase = Phase.Paid;
    }

    void Fail(string message) { CurrentPhase = Phase.Failed; Message = message; }

    static UnityWebRequest Post(string url, string json)
    {
        var req = new UnityWebRequest(url, "POST")
        {
            uploadHandler = new UploadHandlerRaw(System.Text.Encoding.UTF8.GetBytes(json)),
            downloadHandler = new DownloadHandlerBuffer(),
            timeout = 15,
        };
        req.SetRequestHeader("Content-Type", "application/json");
        return req;
    }
}
