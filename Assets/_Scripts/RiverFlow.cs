using UnityEngine;

/// <summary>Scrolls the water texture along the river mesh (V axis runs downstream).</summary>
[RequireComponent(typeof(Renderer))]
public class RiverFlow : MonoBehaviour
{
    [SerializeField] float speed = 0.18f;
    [SerializeField] string textureProperty = "_BaseColorMap";

    Material material;
    float offset;

    public void SetSpeed(float value) => speed = value;

    void Start()
    {
        material = GetComponent<Renderer>().material; // instance, so the shared asset is untouched
    }

    void Update()
    {
        if (material == null) return;
        offset = Mathf.Repeat(offset - speed * Time.deltaTime, 1f);
        material.SetTextureOffset(textureProperty, new Vector2(0f, offset));
    }
}
