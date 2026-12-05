using UnityEngine;

/// <summary>Single source of truth for ball colors (shared by the player, projectiles and target balls).</summary>
public static class BallPalette
{
    static readonly Color[] colors =
    {
        new Color32(0xE5, 0x39, 0x35, 0xFF), // 0 red    #E53935
        new Color32(0x1E, 0x88, 0xE5, 0xFF), // 1 blue   #1E88E5
        new Color32(0xFD, 0xD8, 0x35, 0xFF), // 2 yellow #FDD835
        new Color32(0x43, 0xA0, 0x47, 0xFF), // 3 green  #43A047
        new Color32(0x8E, 0x24, 0xAA, 0xFF), // 4 purple #8E24AA
    };

    /// <summary>Emissive brightness (nits) given to balls and projectiles; 0 = off.</summary>
    public static float GlowNits = 1800f;

    public static int Count => colors.Length;

    /// <summary>Special index of the black bomb ball (never part of a chain).</summary>
    public const int Bomb = -1;
    static readonly Color bombColor = new Color(0.04f, 0.04f, 0.05f, 1f);
    static readonly Color bombGlow = new Color(0.9f, 0.12f, 0.05f);

    public static Color Get(int index) => index == Bomb ? bombColor : colors[index];

    public static void Apply(GameObject target, int index)
    {
        Color c = Get(index);
        foreach (Renderer r in target.GetComponentsInChildren<Renderer>())
        {
            Material m = r.material;
            m.color = c;
            if (GlowNits > 0f && m.HasProperty("_EmissiveColor"))   // HDRP Lit: same-colored glow so balls pop
                m.SetColor("_EmissiveColor", index == Bomb ? bombGlow * (GlowNits * 0.25f) : c * GlowNits);
        }
    }
}
