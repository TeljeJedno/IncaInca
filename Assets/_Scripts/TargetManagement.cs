using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.Splines;

/// <summary>
/// Zuma-style chain of balls moving along a spline.
/// chain[0] is the head (largest distance along the path), chain[^1] is the tail.
/// Every ball stores its own distance along the path; the manager is the only thing that moves them,
/// so spacing is always exact and balls can never overlap.
/// </summary>
public class TargetManagement : MonoBehaviour
{
    const float GapEpsilon = 0.001f;

    [Header("Path")]
    [SerializeField] SplineContainer splineContainer;
    [SerializeField] int splineIndex = 0;

    [Header("Balls")]
    [SerializeField] GameObject targetBallPrefab;
    [Tooltip("Distance between ball centres along the path.")]
    [SerializeField] float ballSpacing = 1f;
    [Tooltip("Collision radius of a ball (usually half of the spacing).")]
    [SerializeField] float ballRadius = 0.5f;
    [Tooltip("Balls placed on the path when the game starts.")]
    [SerializeField] int initialBallCount = 20;
    [Tooltip("Total balls in the level; the rest enter from the start of the path over time.")]
    [SerializeField] int totalBallCount = 60;
    [Tooltip("How many palette colors are used (first N colors of BallPalette).")]
    [SerializeField, Range(2, 5)] int colorCount = 5;

    [Header("Movement")]
    [SerializeField] float chainSpeed = 1f;
    [Tooltip("Speed of the balls behind a gap while they catch up. Should be higher than Chain Speed.")]
    [SerializeField] float gapCloseSpeed = 6f;
    [Tooltip("How fast the balls in front of an inserted ball slide to their new place.")]
    [SerializeField] float insertSlideSpeed = 6f;
    [Tooltip("Seconds the inserted ball needs to fly from the projectile position to its slot.")]
    [SerializeField] float insertEntryTime = 0.15f;

    [Header("Matching")]
    [SerializeField] int minMatchCount = 3;

    [Header("Juice")]
    [SerializeField] bool effects = true;
    [Tooltip("Particles per destroyed ball.")]
    [SerializeField] int destroyParticles = 10;
    [SerializeField] float destroyParticleSpeed = 4f;
    [SerializeField] float destroyParticleSize = 0.22f;
    [Tooltip("Camera shake when balls are destroyed: base + perBall * count.")]
    [SerializeField] float destroyShake = 0.2f;
    [SerializeField] float destroyShakePerBall = 0.06f;
    [Tooltip("Camera shake when an inserted ball lands in the chain.")]
    [SerializeField] float insertShake = 0.05f;
    [Tooltip("Scale pop of an inserted ball when it lands (0.3 = 30% bigger).")]
    [SerializeField] float insertPunch = 0.35f;
    [SerializeField] float punchDecay = 5f;

    [Header("Spawn")]
    [Tooltip("Balls grow from nothing over this many metres after they enter the path (0 = they just appear).")]
    [SerializeField] float spawnGrow = 0f;

    [Header("Wave start boost")]
    [Tooltip("Speed multiplier right when a wave starts; eases out to 1 so the player does not wait for the balls.")]
    [SerializeField] float introSpeedBoost = 4f;
    [SerializeField] float introBoostTime = 1.5f;
    float introClock = float.MaxValue;

    [Header("Chain reaches the end")]
    [Tooltip("The whole chain is pushed back this far (meters along the path) when its head reaches the end.")]
    [SerializeField] float pushbackDistance = 10f;
    [SerializeField] float pushbackSlideSpeed = 14f;

    [Header("Bomb")]
    [Tooltip("How many balls a bomb destroys around the one it hits (centre ball included).")]
    [SerializeField] int bombBlastBalls = 7;
    [SerializeField] float bombShake = 0.9f;

    [Header("Wave pacing (burst, then breather)")]
    [SerializeField] float paceSurge = 1.8f;
    [SerializeField] float paceCalm = 0.45f;
    [SerializeField] float surgeTime = 8f;
    [SerializeField] float calmTime = 6f;
    float waveClock, pace = 1f;

    [Header("Events")]
    public UnityEvent<int> onBallsDestroyed;
    public UnityEvent onChainReachedEnd;
    public UnityEvent onChainCleared;

    readonly List<TargetBall> chain = new List<TargetBall>();
    BallPath path;
    int remainingToSpawn;
    Mesh fxMesh;
    Material fxMaterial;

    public int ColorCount => colorCount;

    // ---- multi-path / wave support
    public static readonly List<TargetManagement> Active = new List<TargetManagement>();
    public static int CurrentColorCount = 5;
    /// <summary>(ballsDestroyed, isChainReaction, worldPosition)</summary>
    public static event System.Action<int, bool, Vector3> BallsDestroyedEvent;
    /// <summary>A projectile was inserted into a chain but did not create a match.</summary>
    public static event System.Action ShotMissedMatch;

    bool frozen;
    public bool IsEmpty => chain.Count == 0 && remainingToSpawn == 0;

    void OnEnable() => Active.Add(this);
    void OnDisable() => Active.Remove(this);

    /// <summary>Start (or restart) spawning: total balls, chain speed and number of colors used.</summary>
    public void SetWave(int total, float speed, int colors)
    {
        remainingToSpawn = total;
        chainSpeed = speed;
        colorCount = Mathf.Clamp(colors, 1, BallPalette.Count);
        CurrentColorCount = colorCount;
        frozen = false;
        introClock = 0f;
        waveClock = 0f;
        pace = paceSurge;
    }

    public void Freeze() => frozen = true;

    /// <summary>Un-freezes after a game over (paid continue) and slides the chain back so the player has room.</summary>
    public void Resume(float pushDistance)
    {
        frozen = false;
        if (chain.Count == 0) return;
        float push = Mathf.Min(pushDistance, chain[chain.Count - 1].distance);
        foreach (TargetBall b in chain)
        {
            b.distance -= push;
            b.visualOffset += push;
        }
    }

    /// <summary>Metres between the head of the chain and the end of the path (large when the chain is empty).</summary>
    public float HeadRemaining => path != null && chain.Count > 0 ? path.Length - chain[0].distance : float.MaxValue;
    public Vector3 HeadPosition => chain.Count > 0 ? chain[0].transform.position : transform.position;
    public bool HasBalls => chain.Count > 0;

    /// <summary>Blows up every ball and stops spawning (boss defeated). Gives no points.</summary>
    public void ClearAll()
    {
        remainingToSpawn = 0;
        frozen = true;
        foreach (TargetBall b in chain)
        {
            if (effects)
                Juice.Burst(b.transform.position, Quaternion.identity, fxMesh, fxMaterial, BallPalette.Get(b.colorIndex),
                            destroyParticles, destroyParticleSpeed * 1.4f, destroyParticleSize);
            Destroy(b.gameObject);
        }
        chain.Clear();
        if (effects) CameraShake.Shake(0.8f);
    }

    /// <summary>True while at least one chain has balls on the field (a bomb is only useful then).</summary>
    public static bool AnyBalls
    {
        get
        {
            foreach (TargetManagement m in Active) if (m.chain.Count > 0) return true;
            return false;
        }
    }

    /// <summary>A color that is actually present on the field, so the player never gets a useless ball.</summary>
    public static int RandomPresentColor()
    {
        var present = new List<int>();
        foreach (TargetManagement m in Active)
            foreach (TargetBall b in m.chain)
                if (!present.Contains(b.colorIndex)) present.Add(b.colorIndex);
        if (present.Count > 0) return present[Random.Range(0, present.Count)];
        return Random.Range(0, Mathf.Clamp(CurrentColorCount, 1, BallPalette.Count));
    }

    // ---------------------------------------------------------------- lifecycle

    void Start()
    {
        if (splineContainer == null || targetBallPrefab == null)
        {
            Debug.LogError("TargetManagement: assign Spline Container and Target Ball Prefab.", this);
            enabled = false;
            return;
        }

        colorCount = Mathf.Clamp(colorCount, 1, BallPalette.Count);
        path = new BallPath(splineContainer, splineIndex);

        MeshFilter mf = targetBallPrefab.GetComponentInChildren<MeshFilter>();
        MeshRenderer mr = targetBallPrefab.GetComponentInChildren<MeshRenderer>();
        if (mf != null && mr != null)
        {
            fxMesh = mf.sharedMesh;
            fxMaterial = mr.sharedMaterial;
        }

        if (path.Closed && totalBallCount * ballSpacing > path.Length)
            Debug.LogWarning("TargetManagement: the chain is longer than the closed path, balls will overlap.", this);

        int initial = Mathf.Min(initialBallCount, totalBallCount);
        for (int i = 0; i < initial; i++)
        {
            float d = (initial - 1 - i) * ballSpacing;
            chain.Add(CreateBall(PickColorForTail(), d));
        }
        remainingToSpawn = totalBallCount - initial;

        UpdateVisuals(0f);
    }

    void Update()
    {
        float dt = Time.deltaTime;
        if (!frozen)
        {
            waveClock += dt;
            float target = (waveClock % (surgeTime + calmTime)) < surgeTime ? paceSurge : paceCalm;
            pace = Mathf.Lerp(pace, target, 1f - Mathf.Exp(-dt * 1.6f));
            SpawnBalls();
            Advance(dt);
        }
        UpdateVisuals(dt);
    }

    // ---------------------------------------------------------------- spawning

    void SpawnBalls()
    {
        while (remainingToSpawn > 0)
        {
            float d = chain.Count == 0 ? 0f : chain[chain.Count - 1].distance - ballSpacing;
            if (d < 0f) break; // the tail has not left the start of the path yet

            chain.Add(CreateBall(PickColorForTail(), d));
            remainingToSpawn--;
        }
    }

    TargetBall CreateBall(int colorIndex, float distance)
    {
        Vector3 pos = path.PositionAt(distance, out _);
        GameObject go = Instantiate(targetBallPrefab, pos, Quaternion.identity);

        TargetBall ball = go.GetComponent<TargetBall>();
        if (ball == null) ball = go.AddComponent<TargetBall>();
        ball.colorIndex = colorIndex;
        ball.distance = distance;
        ball.visualOffset = 0f;
        ball.entryProgress = 1f;
        ball.punch = 0f;
        ball.baseScale = go.transform.localScale;

        BallPalette.Apply(go, colorIndex);
        return ball;
    }

    /// <summary>Random color that does not accidentally create a ready-made match at the tail.</summary>
    int PickColorForTail()
    {
        int color = 0;
        for (int attempt = 0; attempt < 10; attempt++)
        {
            color = Random.Range(0, colorCount);
            if (TailRunLength(color) < minMatchCount - 1) break;
        }
        return color;
    }

    int TailRunLength(int color)
    {
        int run = 0;
        for (int i = chain.Count - 1; i >= 0 && chain[i].colorIndex == color; i--) run++;
        return run;
    }

    // ---------------------------------------------------------------- movement

    void Advance(float dt)
    {
        if (chain.Count == 0) return;

        int r = FindRearmostGap();

        if (r < 0)
        {
            // No gaps: the whole chain moves at constant speed.
            introClock += dt;
            float t = Mathf.Clamp01(introClock / Mathf.Max(introBoostTime, 0.01f));
            float intro = Mathf.Lerp(introSpeedBoost, 1f, 1f - (1f - t) * (1f - t));   // ease-out
            float step = chainSpeed * pace * intro * dt;
            bool atEnd = false;

            if (!path.Closed)
            {
                float room = path.Length - chain[0].distance;
                if (room <= 0f) { ReachedEnd(); return; }
                if (step >= room) { step = room; atEnd = true; }
            }

            for (int i = 0; i < chain.Count; i++)
                chain[i].distance += step;

            if (atEnd) ReachedEnd();

            if (path.Closed && chain[chain.Count - 1].distance >= path.Length)
                for (int i = 0; i < chain.Count; i++)
                    chain[i].distance -= path.Length; // keep numbers small on loops
        }
        else
        {
            // Everything in front of the rearmost gap waits; the block behind it catches up as one rigid group.
            float gap = GapBefore(r);
            float step = Mathf.Min(gapCloseSpeed * dt, gap);
            for (int i = r; i < chain.Count; i++)
                chain[i].distance += step;

            if (gap - step <= GapEpsilon)
            {
                float remaining = GapBefore(r);
                for (int i = r; i < chain.Count; i++)
                    chain[i].distance += remaining; // snap exactly to contact

                ResolveMatchesAround(r, true); // chain reaction check at the point where the chain closed
            }
        }
    }

    /// <summary>Free space between ball i-1 and ball i, on top of the regular spacing.</summary>
    float GapBefore(int i) => chain[i - 1].distance - chain[i].distance - ballSpacing;

    bool Contiguous(int front, int rear) => chain[front].distance - chain[rear].distance - ballSpacing <= GapEpsilon;

    int FindRearmostGap()
    {
        for (int i = chain.Count - 1; i > 0; i--)
            if (GapBefore(i) > GapEpsilon) return i;
        return -1;
    }

    /// <summary>The head reached the end: tell listeners (they take a heart) and push the whole chain back.</summary>
    void ReachedEnd()
    {
        onChainReachedEnd?.Invoke();
        if (frozen || chain.Count == 0) return;

        float push = Mathf.Min(pushbackDistance, chain[chain.Count - 1].distance);
        foreach (TargetBall b in chain)
        {
            b.distance -= push;
            b.visualOffset += push;   // looks like it slides back instead of jumping
        }
    }

    void UpdateVisuals(float dt)
    {
        foreach (TargetBall b in chain)
        {
            if (b.visualOffset < 0f)
                b.visualOffset = Mathf.Min(0f, b.visualOffset + insertSlideSpeed * dt);
            else if (b.visualOffset > 0f)
                b.visualOffset = Mathf.Max(0f, b.visualOffset - pushbackSlideSpeed * dt);

            Vector3 pos = path.PositionAt(b.distance + b.visualOffset, out _);

            if (b.entryProgress < 1f)
            {
                b.entryProgress = Mathf.Min(1f, b.entryProgress + dt / Mathf.Max(insertEntryTime, 0.0001f));
                pos = Vector3.Lerp(b.entryFrom, pos, Mathf.SmoothStep(0f, 1f, b.entryProgress));

                if (b.entryProgress >= 1f) OnBallLanded(b, pos);
            }

            if (b.punch > 0f) b.punch = Mathf.Max(0f, b.punch - punchDecay * dt);

            float grow = spawnGrow > 0f ? Mathf.SmoothStep(0.05f, 1f, (b.distance + b.visualOffset) / spawnGrow) : 1f;
            b.transform.position = pos;
            b.transform.localScale = b.baseScale * ((1f + b.punch) * grow);
        }
    }

    void OnBallLanded(TargetBall ball, Vector3 position)
    {
        ball.punch = insertPunch;
        if (!effects) return;

        CameraShake.Shake(insertShake);
        Juice.Burst(position, Quaternion.identity, fxMesh, fxMaterial, BallPalette.Get(ball.colorIndex),
                    5, destroyParticleSpeed * 0.6f, destroyParticleSize * 0.7f, 0.4f, 1f);
    }

    // ---------------------------------------------------------------- collisions (used by Projectile)

    /// <summary>Sweep test of a projectile (segment from -> to) against all balls. Returns the first ball hit.</summary>
    public bool TryHit(Vector3 from, Vector3 to, float projectileRadius, out int index, out Vector3 hitPoint)
    {
        index = -1;
        hitPoint = to;
        if (path == null) return false;

        float reach = ballRadius + projectileRadius;
        float reachSqr = reach * reach;
        Vector3 seg = to - from;
        float segLenSqr = seg.sqrMagnitude;
        float bestT = float.MaxValue;

        for (int i = 0; i < chain.Count; i++)
        {
            Vector3 c = chain[i].transform.position;
            float t = segLenSqr > 0f ? Mathf.Clamp01(Vector3.Dot(c - from, seg) / segLenSqr) : 0f;
            Vector3 p = from + seg * t;

            if ((c - p).sqrMagnitude <= reachSqr && t < bestT)
            {
                bestT = t;
                index = i;
                hitPoint = p;
            }
        }
        return index >= 0;
    }

    /// <summary>
    /// Valid hit on ball <paramref name="index"/>: the projectile is inserted next to it (whatever its color).
    /// Any run of 3+ same-colored touching balls that results is destroyed.
    /// </summary>
    public void HandleProjectileHit(int index, int projectileColor, Vector3 hitPoint)
    {
        if (path == null || index < 0 || index >= chain.Count) return;
        TargetBall hit = chain[index];

        if (projectileColor == BallPalette.Bomb)
        {
            Explode(index, hitPoint);
            return;
        }

        // Which side of the hit ball was struck? Tangent points towards the head (increasing distance).
        path.PositionAt(hit.distance + hit.visualOffset, out Vector3 tangent);
        bool frontSide = Vector3.Dot(hitPoint - hit.transform.position, tangent) > 0f;

        InsertBall(frontSide ? index : index + 1, projectileColor, hitPoint, true);
    }

    // ---------------------------------------------------------------- bomb

    /// <summary>A bomb hit chain[index]: it and its neighbours blow up (about 'bombBlastBalls' balls in total).</summary>
    void Explode(int index, Vector3 point)
    {
        int half = Mathf.Max(0, (bombBlastBalls - 1) / 2);
        int first = Mathf.Max(0, index - half);
        int last = Mathf.Min(chain.Count - 1, index + half);

        if (effects)
        {
            Juice.Burst(point, Quaternion.identity, fxMesh, fxMaterial, new Color(1f, 0.55f, 0.1f),
                        40, destroyParticleSpeed * 2.2f, destroyParticleSize * 1.4f, 0.8f, 0.6f);
            CameraShake.Shake(bombShake);
        }
        RemoveRange(first, last);
    }

    // ---------------------------------------------------------------- insertion / removal

    /// <summary>Insert a new ball so that it becomes chain[k]. Balls in front of it are pushed forward.</summary>
    void InsertBall(int k, int colorIndex, Vector3 fromPosition, bool fromShot)
    {
        float newDistance;
        float shift = 0f;

        if (chain.Count == 0)
        {
            newDistance = 0f;
        }
        else if (k >= chain.Count)
        {
            newDistance = chain[chain.Count - 1].distance - ballSpacing;
        }
        else
        {
            newDistance = chain[k].distance + ballSpacing;
            if (k > 0)
                shift = Mathf.Max(0f, newDistance + ballSpacing - chain[k - 1].distance);
        }

        // Push the front part forward (logically at once, visually smoothed) to make room.
        for (int i = 0; i < k && i < chain.Count; i++)
        {
            chain[i].distance += shift;
            chain[i].visualOffset -= shift;
        }

        TargetBall ball = CreateBall(colorIndex, newDistance);
        ball.entryFrom = fromPosition;
        ball.entryProgress = 0f;
        ball.transform.position = fromPosition;

        k = Mathf.Min(k, chain.Count);
        chain.Insert(k, ball);

        bool matched = ResolveMatchesAround(k);
        if (fromShot && !matched) ShotMissedMatch?.Invoke();
    }

    /// <summary>Destroys the run of same-colored, touching balls containing chain[i] if it is long enough.</summary>
    bool ResolveMatchesAround(int i, bool reaction = false)
    {
        if (i < 0 || i >= chain.Count) return false;

        int color = chain[i].colorIndex;
        int a = i, b = i;
        while (a > 0 && chain[a - 1].colorIndex == color && Contiguous(a - 1, a)) a--;
        while (b < chain.Count - 1 && chain[b + 1].colorIndex == color && Contiguous(b, b + 1)) b++;

        if (b - a + 1 < minMatchCount) return false;
        RemoveRange(a, b, reaction);
        return true;
    }

    // Removing balls leaves a gap; Advance() closes it and re-checks the join (chain reactions).
    void RemoveRange(int first, int last, bool reaction = false)
    {
        int count = last - first + 1;
        Vector3 where = chain[first].transform.position;
        for (int i = first; i <= last; i++)
        {
            if (effects)
                Juice.Burst(chain[i].transform.position, Quaternion.identity, fxMesh, fxMaterial,
                            BallPalette.Get(chain[i].colorIndex), destroyParticles,
                            destroyParticleSpeed, destroyParticleSize);
            Destroy(chain[i].gameObject);
        }
        chain.RemoveRange(first, count);

        if (effects)
            CameraShake.Shake(destroyShake + destroyShakePerBall * count);

        onBallsDestroyed?.Invoke(count);
        BallsDestroyedEvent?.Invoke(count, reaction, where);

        if (chain.Count == 0 && remainingToSpawn == 0)
            onChainCleared?.Invoke();
    }
}
