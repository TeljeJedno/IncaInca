using UnityEngine;

/// <summary>Slow constant rotation for planets, asteroids and portals.</summary>
public class Spin : MonoBehaviour
{
    [SerializeField] Vector3 degreesPerSecond = new Vector3(0f, 6f, 0f);
    void Update() => transform.Rotate(degreesPerSecond * Time.deltaTime, Space.Self);
}
