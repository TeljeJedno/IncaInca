using UnityEngine;

/// <summary>Flickers a torch light and squashes/stretches its flame mesh.</summary>
public class TorchFlicker : MonoBehaviour
{
    [SerializeField] Light torchLight;
    [SerializeField] Transform flame;
    [SerializeField] float speed = 7f;
    [SerializeField, Range(0f, 1f)] float lightAmount = 0.25f;
    [SerializeField, Range(0f, 1f)] float flameAmount = 0.3f;

    float baseIntensity;
    Vector3 baseScale;
    float seed;

    void Start()
    {
        seed = Random.value * 100f;
        if (torchLight != null) baseIntensity = torchLight.intensity;
        if (flame != null) baseScale = flame.localScale;
    }

    void Update()
    {
        float n = Mathf.PerlinNoise(seed, Time.time * speed) * 2f - 1f;
        if (torchLight != null) torchLight.intensity = baseIntensity * (1f + n * lightAmount);
        if (flame != null)
            flame.localScale = new Vector3(baseScale.x * (1f - n * flameAmount * 0.5f),
                                           baseScale.y * (1f + n * flameAmount),
                                           baseScale.z * (1f - n * flameAmount * 0.5f));
    }
}
