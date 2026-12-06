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
    [SerializeField] float projectileSpeed = 20f;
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

    [Header("Hot potato bomb")]
    [Tooltip("Chance that a freshly loaded ball is a black bomb.")]
    [SerializeField, Range(0f, 1f)] float bombChance = 0.12f;
    [Tooltip("Seconds the player can hold a bomb before it explodes in hand (costs one heart).")]
    [SerializeField] float bombFuse = 4f;
    [Tooltip("Seconds after a bomb is thrown or explodes in hand during which no new bomb can appear.")]
    [SerializeField] float bombTime = 10f;
    float nextBombAllowed;

    [Header("Next Balls UI")]
    [SerializeField] Image leftBallImage;
    [SerializeField] Image rightBallImage;

    int leftColor;
    int rightColor;
    float leftFuse, rightFuse;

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
        // no control while dead (death menu) or after the win screen
        if (GameDirector.Instance != null && !GameDirector.Instance.Playing) return;

        TickBomb(ref leftColor, ref leftFuse, leftBallImage);
        TickBomb(ref rightColor, ref rightFuse, rightBallImage);

        if (Mouse.current == null) return;

        Vector2 delta = Mouse.current.delta.ReadValue() * sensitivity;

        yaw += delta.x;                                   // mouse X -> left/right rotation
        pitch = Mathf.Clamp(pitch - delta.y, minPitch, maxPitch); // mouse Y -> up/down rotation

        transform.rotation = Quaternion.Euler(pitch, yaw, 0f);

        if (Mouse.current.leftButton.wasPressedThisFrame)
        {
            Shoot(leftColor);
            leftColor = Reload(rightColor, out leftFuse);
            UpdateUI();
        }
        if (Mouse.current.rightButton.wasPressedThisFrame)
        {
            Shoot(rightColor);
            rightColor = Reload(leftColor, out rightFuse);
            UpdateUI();
        }

    }

    // New ball for a slot: usually a normal color, sometimes a bomb (never two at once, never on an empty field).
    int Reload(int otherSlot, out float fuse)
    {
        fuse = 0f;
        // dragon balls in the air: make sure one of the two slots can always answer the closest one
        if (DragonBoss.Instance != null)
        {
            int needed = DragonBoss.Instance.NeededColor(otherSlot);
            if (needed >= 0) return needed;
        }
        if (otherSlot != BallPalette.Bomb && Time.time >= nextBombAllowed && TargetManagement.AnyBalls && Random.value < bombChance)
        {
            fuse = bombFuse;
            return BallPalette.Bomb;
        }
        return RandomColor();
    }

    // A bomb in hand pulses faster and faster, then explodes: one heart lost.
    void TickBomb(ref int color, ref float fuse, Image image)
    {
        if (color != BallPalette.Bomb) return;
        fuse -= Time.deltaTime;

        if (fuse <= 0f)
        {
            color = RandomColor();
            fuse = 0f;
            nextBombAllowed = Time.time + bombTime;
            BurstAtHand();
            GameDirector.Hurt();
            UpdateUI();
            return;
        }

        if (image != null)
        {
            float urgency = 1f - fuse / Mathf.Max(bombFuse, 0.01f);
            float pulse = 0.5f + 0.5f * Mathf.Sin(Time.time * Mathf.Lerp(5f, 22f, urgency));
            image.color = Color.Lerp(BallPalette.Get(BallPalette.Bomb), new Color(1f, 0.15f, 0.05f), pulse * (0.3f + 0.7f * urgency));
        }
    }

    void BurstAtHand()
    {
        if (projectilePrefab == null || firePoint == null) return;
        MeshFilter mf = projectilePrefab.GetComponentInChildren<MeshFilter>();
        MeshRenderer mr = projectilePrefab.GetComponentInChildren<MeshRenderer>();
        if (mf == null || mr == null) return;
        Juice.Burst(firePoint.position, firePoint.rotation, mf.sharedMesh, mr.sharedMaterial, new Color(1f, 0.55f, 0.1f),
                    30, 7f, 0.2f, 0.7f, 0.5f);
    }

    /// <summary>A normal colour the player currently holds (used by the dragon so every ball it spits can be answered).</summary>
    public int RandomHeldColor()
    {
        bool leftOk = leftColor != BallPalette.Bomb, rightOk = rightColor != BallPalette.Bomb;
        if (leftOk && rightOk) return Random.value < 0.5f ? leftColor : rightColor;
        return leftOk ? leftColor : rightOk ? rightColor : RandomColor();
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

    void Shoot(int colorIndex)
    {
        if (projectilePrefab == null || firePoint == null) return;
        if (colorIndex == BallPalette.Bomb) nextBombAllowed = Time.time + bombTime;

        GameObject projectile = Instantiate(projectilePrefab, firePoint.position, firePoint.rotation);
        BallPalette.Apply(projectile, colorIndex);

        Projectile mover = projectile.GetComponent<Projectile>();
        if (mover == null) mover = projectile.AddComponent<Projectile>();
        mover.Init(colorIndex, projectileSpeed, projectileRadius, projectileLifetime);

        Sfx.Shot();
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
