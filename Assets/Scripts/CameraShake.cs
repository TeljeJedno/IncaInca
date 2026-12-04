using UnityEngine;

/// <summary>
/// Trauma-based camera shake. Call CameraShake.Shake(amount) from anywhere; the component is added to the
/// main camera automatically. It only touches the camera's LOCAL position/rotation, so it works on a camera
/// that is a child of the (rotating) player.
/// </summary>
public class CameraShake : MonoBehaviour
{
    static CameraShake instance;

    [SerializeField] float maxOffset = 0.2f;
    [SerializeField] float maxAngle = 2.5f;
    [SerializeField] float frequency = 28f;
    [Tooltip("Trauma lost per second.")]
    [SerializeField] float decay = 2.2f;

    float trauma;
    Vector3 basePosition;
    Quaternion baseRotation;
    float seed;

    public static void Shake(float amount)
    {
        if (instance == null)
        {
            Camera cam = Camera.main != null ? Camera.main : Object.FindAnyObjectByType<Camera>();
            if (cam == null) return;
            instance = cam.GetComponent<CameraShake>();
            if (instance == null) instance = cam.gameObject.AddComponent<CameraShake>();
        }
        instance.trauma = Mathf.Clamp01(instance.trauma + amount);
    }

    void Awake()
    {
        instance = this;
        basePosition = transform.localPosition;
        baseRotation = transform.localRotation;
        seed = Random.value * 100f;
    }

    void LateUpdate()
    {
        if (trauma <= 0f) return;

        float power = trauma * trauma;
        float t = Time.time * frequency;

        Vector3 offset = new Vector3(Noise(t, 0f), Noise(t, 1f), Noise(t, 2f)) * (maxOffset * power);
        Vector3 angles = new Vector3(Noise(t, 3f), Noise(t, 4f), Noise(t, 5f)) * (maxAngle * power);

        transform.localPosition = basePosition + offset;
        transform.localRotation = baseRotation * Quaternion.Euler(angles);

        trauma = Mathf.Max(0f, trauma - decay * Time.deltaTime);
        if (trauma <= 0f)
        {
            transform.localPosition = basePosition;
            transform.localRotation = baseRotation;
        }
    }

    float Noise(float t, float channel) => Mathf.PerlinNoise(seed + channel * 17.3f, t) * 2f - 1f;
}
