using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary>Procedural dragon (no assets): builds itself from primitive meshes, orbits the player and animates.</summary>
public class BossDragon : MonoBehaviour
{
    public float hitRadius = 6.5f;
    public Vector3 BodyCenter => transform.position + Vector3.up * 0.5f;
    public Vector3 MouthPoint => mouth.position;
    public bool IsStunned => stun > 0f;
    public bool Dying { get; private set; }

    public static Mesh SphereMesh { get; private set; }
    static Mesh cubeMesh, capsuleMesh;

    Material baseMat;
    readonly Dictionary<(Color, float), Material> mats = new Dictionary<(Color, float), Material>();
    Transform wingL, wingR, head, jaw, mouth, orb;
    Transform[] tail;
    Vector3[] tailRest;
    Material orbMat;
    float yawBase, yawTime, stun, punch, charge, t;
    float orbitDistance = 34f, orbitHeight = 21f;
    const float Scale = 1.4f;

    // ------------------------------------------------------------ build
    public static BossDragon Build(Material baseMaterial, float distance, float height, float startYaw)
    {
        if (SphereMesh == null) SphereMesh = PrimMesh(PrimitiveType.Sphere);
        if (cubeMesh == null) cubeMesh = PrimMesh(PrimitiveType.Cube);
        if (capsuleMesh == null) capsuleMesh = PrimMesh(PrimitiveType.Capsule);

        var go = new GameObject("Dragon");
        var d = go.AddComponent<BossDragon>();
        d.baseMat = baseMaterial;
        d.orbitDistance = distance;
        d.orbitHeight = height;
        d.yawBase = startYaw;
        go.transform.localScale = Vector3.one * Scale;
        d.BuildBody();
        return d;
    }

    static Mesh PrimMesh(PrimitiveType t)
    {
        var g = GameObject.CreatePrimitive(t);
        Mesh m = g.GetComponent<MeshFilter>().sharedMesh;
        Destroy(g);
        return m;
    }

    Material Mat(Color c, float glow)
    {
        if (mats.TryGetValue((c, glow), out Material m)) return m;
        m = baseMat != null ? new Material(baseMat) : new Material(Shader.Find("HDRP/Lit"));
        m.color = c;
        if (m.HasProperty("_EmissiveColor")) m.SetColor("_EmissiveColor", glow > 0f ? c * glow : Color.black);
        mats[(c, glow)] = m;
        return m;
    }

    Transform Part(string n, Transform parent, Vector3 pos, Vector3 scale, Color c, PrimitiveType type = PrimitiveType.Sphere,
                   float glow = 0f, Vector3 euler = default)
    {
        var g = new GameObject(n);
        g.transform.SetParent(parent, false);
        g.transform.localPosition = pos;
        g.transform.localScale = scale;
        g.transform.localEulerAngles = euler;
        g.AddComponent<MeshFilter>().sharedMesh = type == PrimitiveType.Cube ? cubeMesh : type == PrimitiveType.Capsule ? capsuleMesh : SphereMesh;
        g.AddComponent<MeshRenderer>().sharedMaterial = Mat(c, glow);
        return g.transform;
    }

    Transform Empty(string n, Transform parent, Vector3 pos)
    {
        var g = new GameObject(n);
        g.transform.SetParent(parent, false);
        g.transform.localPosition = pos;
        return g.transform;
    }

    void BuildBody()
    {
        Color green = new Color(0.13f, 0.44f, 0.24f), light = new Color(0.22f, 0.58f, 0.32f), belly = new Color(0.85f, 0.74f, 0.42f);
        Color bone = new Color(0.92f, 0.86f, 0.7f), red = new Color(0.62f, 0.1f, 0.1f), dark = new Color(0.08f, 0.2f, 0.12f);
        Transform r = transform;

        Part("Body", r, Vector3.zero, new Vector3(3.2f, 2.8f, 5.2f), green);
        Part("Belly", r, new Vector3(0f, -0.55f, 0.3f), new Vector3(2.6f, 2f, 4.6f), belly);
        Part("Neck1", r, new Vector3(0f, 0.9f, 2.6f), Vector3.one * 1.7f, green);
        Part("Neck2", r, new Vector3(0f, 1.6f, 3.5f), Vector3.one * 1.5f, green);
        Part("Neck3", r, new Vector3(0f, 2.2f, 4.3f), Vector3.one * 1.35f, light);

        head = Empty("Head", r, new Vector3(0f, 2.7f, 5.0f));
        Part("Skull", head, new Vector3(0f, 0f, 0.3f), new Vector3(1.9f, 1.5f, 2.5f), light);
        Part("Snout", head, new Vector3(0f, -0.2f, 1.5f), new Vector3(1.2f, 0.9f, 1.6f), light);
        jaw = Empty("JawPivot", head, new Vector3(0f, -0.45f, 0.9f));
        Part("Jaw", jaw, new Vector3(0f, 0f, 0.9f), new Vector3(1f, 0.45f, 1.9f), dark);
        mouth = Empty("Mouth", head, new Vector3(0f, -0.4f, 2.3f));
        orb = Part("ChargeOrb", mouth, Vector3.zero, Vector3.zero, Color.white, PrimitiveType.Sphere, 1f);
        orbMat = orb.GetComponent<MeshRenderer>().material;

        for (int s = -1; s <= 1; s += 2)
        {
            Part("Eye", head, new Vector3(0.7f * s, 0.35f, 1.0f), Vector3.one * 0.5f, new Color(1f, 0.85f, 0.2f), PrimitiveType.Sphere, 700f);
            Part("Pupil", head, new Vector3(0.74f * s, 0.35f, 1.22f), new Vector3(0.12f, 0.34f, 0.12f), Color.black);
            Part("Horn", head, new Vector3(0.6f * s, 0.85f, -0.3f), new Vector3(0.3f, 0.75f, 0.3f), bone, PrimitiveType.Capsule, 0f, new Vector3(-50f, 0f, -14f * s));
        }

        for (int i = 0; i < 6; i++)
            Part("Spike", r, new Vector3(0f, 1.55f - i * 0.12f, 2.4f - i * 1.0f), new Vector3(0.45f, 0.45f, 0.95f), red, PrimitiveType.Cube, 0f, new Vector3(0f, 0f, 45f));

        for (int s = -1; s <= 1; s += 2)
        {
            Transform w = Empty(s < 0 ? "WingL" : "WingR", r, new Vector3(1.3f * s, 1.0f, 0.3f));
            Part("Arm", w, new Vector3(1.6f * s, 0f, 0f), new Vector3(0.28f, 1.7f, 0.28f), green, PrimitiveType.Capsule, 0f, new Vector3(0f, 0f, 90f));
            Part("Membrane", w, new Vector3(3.2f * s, -0.1f, -0.9f), new Vector3(5.8f, 0.07f, 3.3f), red, PrimitiveType.Cube);
            Part("Finger", w, new Vector3(5.2f * s, 0f, -0.2f), new Vector3(0.18f, 1.2f, 0.18f), bone, PrimitiveType.Capsule, 0f, new Vector3(70f, 0f, 90f));
            if (s < 0) wingL = w; else wingR = w;
        }

        tail = new Transform[7];
        tailRest = new Vector3[7];
        for (int i = 0; i < 7; i++)
        {
            float k = 1f - i / 8f;
            tailRest[i] = new Vector3(0f, -0.2f - i * 0.05f, -2.8f - i * 1.15f);
            tail[i] = Part("Tail" + i, r, tailRest[i], Vector3.one * (1.6f * k + 0.2f), i % 2 == 0 ? green : light);
        }
        Part("TailTip", tail[6], new Vector3(0f, 0f, -0.9f), new Vector3(0.9f, 0.9f, 1.4f), red, PrimitiveType.Cube, 0f, new Vector3(0f, 45f, 0f));

        for (int s = -1; s <= 1; s += 2)
            Part("Leg", r, new Vector3(1.0f * s, -1.5f, 1.4f), new Vector3(0.7f, 1.5f, 0.7f), green, PrimitiveType.Capsule, 0f, new Vector3(-15f, 0f, 10f * s));
    }

    // ------------------------------------------------------------ control
    public void Orbit(Vector3 center, float dt, float speedScale)
    {
        if (Dying) return;
        t += dt;
        yawTime += dt * speedScale * (stun > 0f ? 0.2f : 1f);
        float yaw = yawBase + Mathf.Sin(yawTime * 0.22f) * 58f;
        Vector3 pos = center + Quaternion.Euler(0f, yaw, 0f) * Vector3.forward * orbitDistance;
        pos.y = center.y + orbitHeight + Mathf.Sin(t * 1.3f) * 1.6f;
        if (stun > 0f) pos += Random.insideUnitSphere * 0.25f;
        transform.position = pos;

        Vector3 dir = center - pos;
        dir.y *= 0.5f;
        transform.rotation = Quaternion.LookRotation(dir, Vector3.up);

        stun = Mathf.Max(0f, stun - dt);
        punch = Mathf.Max(0f, punch - dt * 3f);
        transform.localScale = Vector3.one * Scale * (1f + punch * 0.12f);
    }

    void Update()
    {
        if (wingL == null) return;
        float speed = IsStunned ? 1.2f : 3.2f;
        float a = Mathf.Sin(Time.time * speed) * 28f;
        wingR.localRotation = Quaternion.Euler(0f, 0f, a);
        wingL.localRotation = Quaternion.Euler(0f, 0f, -a);
        head.localRotation = Quaternion.Euler(Mathf.Sin(Time.time * 1.1f) * 4f, Mathf.Sin(Time.time * 0.7f) * 6f, IsStunned ? 14f : 0f);
        jaw.localRotation = Quaternion.Euler(Mathf.Lerp(4f, 30f, charge) + (IsStunned ? 20f : 0f), 0f, 0f);
        for (int i = 0; i < tail.Length; i++)
            tail[i].localPosition = tailRest[i] + new Vector3(Mathf.Sin(Time.time * 1.6f - i * 0.55f) * 0.3f * (i + 1), Mathf.Sin(Time.time * 1.1f - i * 0.4f) * 0.15f * i, 0f);
    }

    /// <summary>Glowing orb in the mouth: k = 0..1 charge, c = colour of the coming ball.</summary>
    public void SetCharge(float k, Color c)
    {
        charge = k;
        orb.localScale = Vector3.one * (k * 1.5f);
        orbMat.color = c;
        if (orbMat.HasProperty("_EmissiveColor")) orbMat.SetColor("_EmissiveColor", c * (k * 2500f));
    }

    public void Stun(float seconds) { stun = Mathf.Max(stun, seconds); charge = 0f; SetCharge(0f, Color.white); }
    public void Punch() { punch = 1f; }

    public IEnumerator Die(Mesh fxMesh, Material fxMat)
    {
        Dying = true;
        SetCharge(0f, Color.white);
        float life = 2.6f, age = 0f;
        Vector3 start = transform.position;
        float nextFx = 0f;
        while (age < life)
        {
            age += Time.deltaTime;
            float k = age / life;
            transform.position = start + Random.insideUnitSphere * 0.4f + Vector3.down * (k * k * 14f);
            transform.Rotate(0f, 0f, 40f * Time.deltaTime, Space.Self);
            transform.localScale = Vector3.one * Scale * (1f - 0.55f * k);
            if (age >= nextFx)
            {
                nextFx = age + 0.12f;
                Color c = Random.value < 0.5f ? new Color(1f, 0.55f, 0.1f) : new Color(1f, 0.9f, 0.3f);
                Juice.Burst(BodyCenter + Random.insideUnitSphere * 4f, Quaternion.identity, fxMesh, fxMat, c, 14, 7f, 0.5f, 0.8f, 0.6f);
                CameraShake.Shake(0.25f);
            }
            yield return null;
        }
        Juice.Burst(BodyCenter, Quaternion.identity, fxMesh, fxMat, new Color(1f, 0.7f, 0.2f), 60, 14f, 0.8f, 1.2f, 0.3f);
        CameraShake.Shake(1f);
        Destroy(gameObject);
    }
}
