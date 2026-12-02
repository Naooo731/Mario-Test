using UnityEngine;

// Drawing helpers for the IMGUI HUD: outlined text, icons made in code, translucent panels.
// Sizes are in "UI units": 1 unit = Screen.height / 540 pixels, so the HUD scales with the window.
public static class Hud
{
    public static float U => Screen.height / 540f;

    static Texture2D white, bar, coin, heart, panel, button, buttonHover, buttonDown;
    static GUIStyle labelStyle, buttonStyle;

    public static readonly Color Gold = new Color(1f, 0.82f, 0.3f);

    static bool heavyFont;

    // A bolder, rounder face than the default if the system has one.
    static Font PickFont()
    {
        string[] wanted = { "Segoe UI Black", "Arial Rounded MT Bold", "Arial Black", "Trebuchet MS", "Verdana", "Arial" };
        string[] installed;
        try { installed = Font.GetOSInstalledFontNames(); }
        catch { return null; }

        foreach (var name in wanted)
            foreach (var inst in installed)
                if (string.Equals(inst, name, System.StringComparison.OrdinalIgnoreCase))
                {
                    heavyFont = name.Contains("Black") || name.Contains("Rounded");
                    return Font.CreateDynamicFontFromOSFont(name, 32);
                }
        return null;
    }

    static Texture2D Solid(Color c)
    {
        var t = new Texture2D(1, 1, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.HideAndDontSave };
        t.SetPixel(0, 0, c);
        t.Apply();
        return t;
    }

    static Texture2D Gradient(Color top, Color bottom, int height = 32)
    {
        var t = new Texture2D(1, height, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.HideAndDontSave };
        for (int y = 0; y < height; y++)
            t.SetPixel(0, y, Color.Lerp(bottom, top, y / (height - 1f)));
        t.Apply();
        return t;
    }

    // Anti-aliased shape from a signed distance function (negative = inside), 3x3 supersampled.
    static Texture2D Shape(int size, System.Func<Vector2, Color> shader)
    {
        var t = new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.HideAndDontSave };
        for (int y = 0; y < size; y++)
        for (int x = 0; x < size; x++)
        {
            Color sum = Color.clear;
            for (int sy = 0; sy < 3; sy++)
            for (int sx = 0; sx < 3; sx++)
            {
                var p = new Vector2((x + (sx + 0.5f) / 3f) / size * 2f - 1f, (y + (sy + 0.5f) / 3f) / size * 2f - 1f);
                var c = shader(p);
                sum += new Color(c.r * c.a, c.g * c.a, c.b * c.a, c.a);
            }
            sum /= 9f;
            t.SetPixel(x, y, sum.a > 0f ? new Color(sum.r / sum.a, sum.g / sum.a, sum.b / sum.a, sum.a) : Color.clear);
        }
        t.Apply();
        return t;
    }

    static void Init()
    {
        if (white != null) return;

        white = Solid(Color.white);
        bar = Gradient(new Color(0f, 0f, 0f, 0.72f), new Color(0f, 0f, 0f, 0f));
        panel = Solid(new Color(0.06f, 0.08f, 0.14f, 0.88f));
        button = Solid(new Color(0.16f, 0.2f, 0.32f, 0.96f));
        buttonHover = Solid(new Color(0.28f, 0.4f, 0.66f, 1f));
        buttonDown = Solid(new Color(0.2f, 0.3f, 0.5f, 1f));

        coin = Shape(64, p =>
        {
            float r = p.magnitude;
            if (r > 0.92f) return Color.clear;
            if (r > 0.74f) return new Color(0.85f, 0.55f, 0.08f, 1f);                       // rim
            // Star-ish emblem in the middle
            float ang = Mathf.Atan2(p.y, p.x);
            float star = 0.36f + 0.16f * Mathf.Cos(5f * ang);
            if (r < star) return new Color(1f, 0.95f, 0.55f, 1f);
            float shade = Mathf.Clamp01(0.5f - p.y * 0.3f + p.x * 0.15f);
            return Color.Lerp(new Color(0.95f, 0.65f, 0.1f), new Color(1f, 0.85f, 0.25f), shade);
        });

        heart = Shape(64, p =>
        {
            float x = p.x * 1.25f, y = p.y * 1.25f + 0.25f;
            float f = Mathf.Pow(x * x + y * y - 1f, 3f) - x * x * y * y * y;
            if (f > 0f) return Color.clear;
            float shade = Mathf.Clamp01(0.5f + p.y * 0.4f - p.x * 0.2f);
            var c = Color.Lerp(new Color(0.75f, 0.1f, 0.18f), new Color(1f, 0.35f, 0.4f), shade);
            if (p.x < -0.1f && p.y > 0.15f && p.x > -0.55f && p.y < 0.55f && (p - new Vector2(-0.33f, 0.4f)).magnitude < 0.14f)
                c = new Color(1f, 0.85f, 0.88f); // highlight
            return c;
        });

        var font = PickFont();
        var weight = font != null && heavyFont ? FontStyle.Normal : FontStyle.Bold;   // already-heavy fonts need no faux bold
        labelStyle = new GUIStyle(GUI.skin.label) { fontStyle = weight, richText = true, wordWrap = false, clipping = TextClipping.Overflow };
        buttonStyle = new GUIStyle(GUI.skin.button) { fontStyle = weight, alignment = TextAnchor.MiddleCenter };
        if (font != null)
        {
            labelStyle.font = font;
            buttonStyle.font = font;
        }
        foreach (var s in new[] { buttonStyle.normal, buttonStyle.focused })
        {
            s.background = button;
            s.textColor = Color.white;
        }
        buttonStyle.hover.background = buttonHover;
        buttonStyle.hover.textColor = Color.white;
        buttonStyle.active.background = buttonDown;
        buttonStyle.active.textColor = Color.white;
        buttonStyle.border = new RectOffset(0, 0, 0, 0);
    }

    // ----- drawing -----

    public static void Gradient(Rect r, float alpha = 1f)
    {
        Init();
        var old = GUI.color;
        GUI.color = new Color(1f, 1f, 1f, alpha);
        GUI.DrawTexture(r, bar);
        GUI.color = old;
    }

    public static void Dim(float alpha, Color tint)
    {
        Init();
        var old = GUI.color;
        GUI.color = new Color(tint.r, tint.g, tint.b, alpha);
        GUI.DrawTexture(new Rect(0, 0, Screen.width, Screen.height), white);
        GUI.color = old;
    }

    public static void Panel(Rect r, float alpha = 1f)
    {
        Init();
        var old = GUI.color;
        GUI.color = new Color(1f, 1f, 1f, alpha);
        GUI.DrawTexture(r, panel);
        // 2px accent border
        GUI.color = new Color(Gold.r, Gold.g, Gold.b, 0.85f * alpha);
        float b = Mathf.Max(1f, 2f * U);
        GUI.DrawTexture(new Rect(r.x, r.y, r.width, b), white);
        GUI.DrawTexture(new Rect(r.x, r.yMax - b, r.width, b), white);
        GUI.DrawTexture(new Rect(r.x, r.y, b, r.height), white);
        GUI.DrawTexture(new Rect(r.xMax - b, r.y, b, r.height), white);
        GUI.color = old;
    }

    public static void Band(Rect r, Color tint, float alpha)
    {
        Init();
        var old = GUI.color;
        GUI.color = new Color(tint.r, tint.g, tint.b, alpha);
        GUI.DrawTexture(r, white);
        GUI.color = old;
    }

    public static void Coin(Rect r) { Init(); GUI.DrawTexture(r, coin); }
    public static void Heart(Rect r) { Init(); GUI.DrawTexture(r, heart); }

    public static bool Button(Rect r, string text, int size)
    {
        Init();
        buttonStyle.fontSize = size;
        return GUI.Button(r, text, buttonStyle);
    }

    // Text with a dark outline and a soft drop shadow, readable on any background.
    public static void Text(Rect r, string text, float size, Color color, TextAnchor anchor = TextAnchor.UpperLeft, float alpha = 1f)
    {
        Init();
        labelStyle.fontSize = Mathf.Max(8, Mathf.RoundToInt(size));
        labelStyle.alignment = anchor;

        // Whole-pixel positions and offsets: fractional ones resample the glyphs and smear the outline.
        r = new Rect(Mathf.Round(r.x), Mathf.Round(r.y), Mathf.Round(r.width), Mathf.Round(r.height));
        float o = Mathf.Max(1f, Mathf.Round(size * 0.045f));
        var old = GUI.color;
        var dark = new Color(0f, 0f, 0f, 0.75f * alpha);

        if (size < 22f)
        {
            // Small text: an outline would clog the letters, so use one crisp drop shadow.
            labelStyle.normal.textColor = new Color(0f, 0f, 0f, 0.85f * alpha);
            GUI.Label(new Rect(r.x + 1f, r.y + 1f, r.width, r.height), text, labelStyle);
        }
        else
        {
            // Soft drop shadow.
            labelStyle.normal.textColor = new Color(0f, 0f, 0f, 0.35f * alpha);
            GUI.Label(new Rect(r.x + Mathf.Round(o * 1.5f), r.y + Mathf.Round(o * 2f), r.width, r.height), text, labelStyle);

            // Eight-direction outline.
            labelStyle.normal.textColor = dark;
            for (int dx = -1; dx <= 1; dx++)
            for (int dy = -1; dy <= 1; dy++)
            {
                if (dx == 0 && dy == 0) continue;
                GUI.Label(new Rect(r.x + dx * o, r.y + dy * o, r.width, r.height), text, labelStyle);
            }
        }

        labelStyle.normal.textColor = new Color(color.r, color.g, color.b, color.a * alpha);
        GUI.Label(r, text, labelStyle);
        GUI.color = old;
    }
}
