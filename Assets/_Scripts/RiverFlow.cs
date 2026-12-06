using UnityEngine;

/// <summary>Scrolls the water texture along the river mesh (V axis runs downstream).</summary>
[RequireComponent(typeof(Renderer))]
public class RiverFlow : MonoBehaviour
{
    [SerializeField] float speed = 0.18f;
    [SerializeField] string textureProperty = "_BaseColorMap";

    Renderer rend;
    Material material;
    float offset;

    public void SetSpeed(float value) => speed = value;

    void Start()
    {
        rend = GetComponent<Renderer>();
    }

    void Update()
    {
        // RiverSpline.Rebuild resets the shared material, so (re)create our own instance whenever that happens
        if (material == null || rend.sharedMaterial != material) material = rend.material;
        if (material == null) return;
        offset = Mathf.Repeat(offset - speed * Time.deltaTime, 1f);
        material.SetTextureOffset(textureProperty, new Vector2(0f, offset));
    }
}
