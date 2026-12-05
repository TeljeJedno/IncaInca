using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

public class PlayerScript : MonoBehaviour
{
    [SerializeField] float sensitivity = 0.1f;
    [SerializeField] float minPitch = -89f;
    [SerializeField] float maxPitch = 89f;

    [Header("Shooting")]
    [SerializeField] GameObject projectilePrefab;
    [SerializeField] Transform firePoint;
    [SerializeField] float projectileSpeed = 32f;
    [Tooltip("Seconds of flight before a projectile that hit nothing ends.")]
    [SerializeField] float projectileLifetime = 3f;
    [SerializeField] float projectileRadius = 0.25f;
    [Tooltip("Optional; found automatically in the scene if left empty.")]
    [SerializeField] TargetManagement targetManagement;

    [Header("Juice")]
    [SerializeField] bool effects = true;
    [SerializeField] float shotShake = 0.12f;
    [SerializeField] int muzzleParticles = 8;
    [SerializeField] float muzzleSpeed = 5f;
    [SerializeField] float muzzleSize = 0.12f;
    [Tooltip("Particle trail behind a projectile (particles per world unit, 0 = off).")]
    [SerializeField] float trailRate = 8f;

    [Header("Next Balls UI")]
    [SerializeField] Image leftBallImage;
    [SerializeField] Image rightBallImage;

    int leftColor;
    int rightColor;

    float yaw;
    float pitch;

    void Start()
    {
        Vector3 euler = transform.eulerAngles;
        yaw = euler.y;
        pitch = euler.x > 180f ? euler.x - 360f : euler.x;

        Cursor.lockState = CursorLockMode.Locked;
        Cursor.visible = false;

        if (targetManagement == null)
            targetManagement = FindAnyObjectByType<TargetManagement>();

        leftColor = RandomColor();
        rightColor = RandomColor();
        UpdateUI();
    }

    void Update()
    {
        if (Mouse.current == null) return;

        Vector2 delta = Mouse.current.delta.ReadValue() * sensitivity;

        yaw += delta.x;                                   // mouse X -> left/right rotation
        pitch = Mathf.Clamp(pitch - delta.y, minPitch, maxPitch); // mouse Y -> up/down rotation

        transform.rotation = Quaternion.Euler(pitch, yaw, 0f);

        if (Mouse.current.leftButton.wasPressedThisFrame)
        {
            Shoot(leftColor);
            leftColor = RandomColor();
            UpdateUI();
        }
        if (Mouse.current.rightButton.wasPressedThisFrame)
        {
            Shoot(rightColor);
            rightColor = RandomColor();
            UpdateUI();
        }
    }

    // Only colors that exist in the current level, so the player never gets an unusable color.
    int RandomColor()
    {
        return TargetManagement.RandomPresentColor();
    }

    void UpdateUI()
    {
        if (leftBallImage != null) leftBallImage.color = BallPalette.Get(leftColor);
        if (rightBallImage != null) rightBallImage.color = BallPalette.Get(rightColor);
    }

    // [SHOWCASE] read access + public Shoot, used by Showcase/BossFight
    public int LeftColor => leftColor;
    public int RightColor => rightColor;
    public void SetSlot(int slot, int color)   // 0 = left, 1 = right
    {
        if (slot == 0) leftColor = color; else rightColor = color;
        UpdateUI();
    }

    public void Shoot(int colorIndex)
    {
        if (projectilePrefab == null || firePoint == null) return;

        GameObject projectile = Instantiate(projectilePrefab, firePoint.position, firePoint.rotation);
        BallPalette.Apply(projectile, colorIndex);

        Projectile mover = projectile.GetComponent<Projectile>();
        if (mover == null) mover = projectile.AddComponent<Projectile>();
        mover.Init(targetManagement, colorIndex, projectileSpeed, projectileRadius, projectileLifetime);

        if (!effects) return;

        CameraShake.Shake(shotShake);

        // FX use the prefab's shared material (not the per-projectile instance) so tinted materials are reused.
        MeshFilter mf = projectilePrefab.GetComponentInChildren<MeshFilter>();
        MeshRenderer mr = projectilePrefab.GetComponentInChildren<MeshRenderer>();
        if (mf == null || mr == null) return;

        Color color = BallPalette.Get(colorIndex);
        Juice.Burst(firePoint.position, firePoint.rotation, mf.sharedMesh, mr.sharedMaterial, color,
                    muzzleParticles, muzzleSpeed, muzzleSize, 0.35f, 0.5f, 25f);
        if (trailRate > 0f)
            Juice.AttachTrail(projectile.transform, mf.sharedMesh, mr.sharedMaterial, color,
                              projectile.transform.localScale.x * 0.6f, 0.3f, trailRate);
    }
}
