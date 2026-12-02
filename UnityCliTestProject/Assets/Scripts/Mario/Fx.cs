using UnityEngine;

// Particle effects built in code: no prefabs or scene setup. Particle materials come from
// Resources/Fx (made once by an editor script, so they survive in builds); otherwise they are made on the fly.
public static class Fx
{
    static Material addMat, alphaMat;
    static Texture2D softTex;

    static Texture2D SoftTexture()
    {
        if (softTex != null) return softTex;
        softTex = Resources.Load<Texture2D>("Fx/Soft");
        if (softTex != null) return softTex;

        const int n = 32;
        softTex = new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
        for (int y = 0; y < n; y++)
        for (int x = 0; x < n; x++)
        {
            float d = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(n * 0.5f, n * 0.5f)) / (n * 0.5f);
            float a = Mathf.Clamp01(1f - d);
            a = a * a * (3f - 2f * a);
            softTex.SetPixel(x, y, new Color(1f, 1f, 1f, a));
        }
        softTex.Apply();
        return softTex;
    }

    static Material Additive => addMat != null ? addMat : addMat = LoadMat("Fx/ParticleAdd", "Legacy Shaders/Particles/Additive");
    static Material Alpha => alphaMat != null ? alphaMat : alphaMat = LoadMat("Fx/ParticleAlpha", "Sprites/Default");

    static Material LoadMat(string resource, string shaderName)
    {
        var m = Resources.Load<Material>(resource);
        if (m != null) return m;
        m = new Material(Shader.Find(shaderName));
        m.mainTexture = SoftTexture();
        return m;
    }

    static ParticleSystem Make(string name, Vector3 position, bool additive, Transform parent = null)
    {
        var go = new GameObject(name);
        if (parent != null) go.transform.SetParent(parent, false);
        go.transform.position = position;

        var ps = go.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

        var r = go.GetComponent<ParticleSystemRenderer>();
        r.sharedMaterial = additive ? Additive : Alpha;
        r.renderMode = ParticleSystemRenderMode.Billboard;

        var main = ps.main;
        main.playOnAwake = false;
        main.loop = false;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.maxParticles = 256;
        main.startSpeed = 0f;

        var em = ps.emission;
        em.enabled = false;
        var shape = ps.shape;
        shape.enabled = false;
        return ps;
    }

    static void FadeOut(ParticleSystem ps, bool shrink)
    {
        var col = ps.colorOverLifetime;
        col.enabled = true;
        var g = new Gradient();
        g.SetKeys(
            new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
            new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0.9f, 0.5f), new GradientAlphaKey(0f, 1f) });
        col.color = g;

        if (shrink)
        {
            var size = ps.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.EaseInOut(0f, 1f, 1f, 0.15f));
        }
    }

    // Generic one-shot burst. Velocities are random in a 2D fan (z stays small) around `direction`.
    static void Burst(string name, Vector3 pos, int count, Color a, Color b, float speedMin, float speedMax,
        float sizeMin, float sizeMax, float lifeMin, float lifeMax, float gravity, bool additive,
        Vector3 direction, float spreadDegrees, bool shrink = true)
    {
        var ps = Make(name, pos, additive);
        var main = ps.main;
        main.gravityModifier = gravity;
        FadeOut(ps, shrink);

        float baseAngle = Mathf.Atan2(direction.y, direction.x) * Mathf.Rad2Deg;
        for (int i = 0; i < count; i++)
        {
            float ang = (baseAngle + Random.Range(-spreadDegrees, spreadDegrees) * 0.5f) * Mathf.Deg2Rad;
            float speed = Random.Range(speedMin, speedMax);
            var ep = new ParticleSystem.EmitParams
            {
                position = pos + new Vector3(Random.Range(-0.1f, 0.1f), Random.Range(-0.1f, 0.1f), Random.Range(-0.15f, 0.15f)),
                velocity = new Vector3(Mathf.Cos(ang), Mathf.Sin(ang), Random.Range(-0.2f, 0.2f)) * speed,
                startSize = Random.Range(sizeMin, sizeMax),
                startLifetime = Random.Range(lifeMin, lifeMax),
                startColor = Color.Lerp(a, b, Random.value),
            };
            ps.Emit(ep, 1);
        }
        Object.Destroy(ps.gameObject, lifeMax + 0.6f);
    }

    public static void CoinSparkle(Vector3 pos)
    {
        Burst("CoinSparkle", pos, 16, new Color(1f, 0.9f, 0.3f), new Color(1f, 1f, 0.8f), 2f, 5.5f,
            0.14f, 0.3f, 0.35f, 0.65f, 0.35f, true, Vector3.up, 360f);
    }

    public static void BlockHit(Vector3 pos)
    {
        Burst("BlockHit", pos + Vector3.down * 0.5f, 10, new Color(1f, 0.85f, 0.3f), new Color(1f, 1f, 1f), 1.5f, 3.5f,
            0.12f, 0.24f, 0.3f, 0.5f, 0.6f, true, Vector3.down, 140f);
    }

    public static void StompPuff(Vector3 pos)
    {
        Burst("StompPuff", pos, 12, new Color(1f, 1f, 1f, 0.85f), new Color(0.85f, 0.85f, 0.8f, 0.7f), 1.5f, 3.2f,
            0.35f, 0.65f, 0.35f, 0.55f, -0.05f, false, Vector3.right, 360f, shrink: false);
    }

    public static void Dust(Vector3 feet, float moveDir)
    {
        Burst("Dust", feet + Vector3.up * 0.05f, 2, new Color(0.9f, 0.85f, 0.75f, 0.55f), new Color(1f, 1f, 1f, 0.4f),
            0.4f, 1.2f, 0.22f, 0.4f, 0.25f, 0.4f, -0.1f, false,
            new Vector3(-moveDir, 0.7f, 0f), 70f, shrink: false);
    }

    public static void Landing(Vector3 feet)
    {
        Burst("Landing", feet + Vector3.up * 0.05f, 10, new Color(0.9f, 0.85f, 0.75f, 0.6f), new Color(1f, 1f, 1f, 0.45f),
            1.2f, 2.6f, 0.25f, 0.5f, 0.3f, 0.5f, -0.1f, false, Vector3.up, 170f, shrink: false);
    }

    public static void BrickDebris(Vector3 pos, Color tint)
    {
        Burst("BrickDebris", pos, 10, tint, Color.Lerp(tint, Color.black, 0.4f), 3f, 6.5f,
            0.16f, 0.3f, 0.7f, 1.0f, 2.6f, false, Vector3.up, 220f, shrink: false);
    }

    public static void DeathBurst(Vector3 pos)
    {
        Burst("DeathBurst", pos, 28, new Color(1f, 0.25f, 0.2f), new Color(1f, 0.9f, 0.7f), 3f, 8f,
            0.2f, 0.42f, 0.5f, 0.9f, 0.5f, true, Vector3.up, 360f);
    }

    public static void Confetti(Vector3 pos)
    {
        var colors = new[] { new Color(1f, 0.3f, 0.3f), new Color(1f, 0.85f, 0.2f), new Color(0.3f, 0.9f, 0.4f), new Color(0.35f, 0.65f, 1f), new Color(1f, 0.5f, 0.9f) };
        for (int i = 0; i < colors.Length; i++)
            Burst("Confetti", pos, 14, colors[i], Color.Lerp(colors[i], Color.white, 0.4f), 3f, 9f,
                0.15f, 0.28f, 1.2f, 2f, 1.1f, true, Vector3.up, 130f, shrink: false);
    }

    public static void Poof(Vector3 pos, Color tint)
    {
        Burst("Poof", pos, 14, tint, Color.white, 1.5f, 4f, 0.3f, 0.6f, 0.4f, 0.7f, -0.1f, false, Vector3.up, 360f);
    }

    public static void PowerUp(Vector3 pos)
    {
        Burst("PowerUp", pos, 22, new Color(1f, 0.4f, 0.3f), new Color(1f, 0.95f, 0.6f), 2f, 6f,
            0.18f, 0.36f, 0.5f, 0.9f, 0.1f, true, Vector3.up, 360f);
    }

    // ----- ambient (persistent) -----

    public enum AmbientKind { Pollen, Spores, Embers }

    // A box of slowly drifting particles that follows `parent` (the camera).
    public static ParticleSystem Ambient(Transform parent, AmbientKind kind)
    {
        var ps = Make("Ambient " + kind, parent.position + new Vector3(0f, 0f, 6f), true, parent);
        ps.transform.localPosition = new Vector3(0f, 0f, 7f);

        var main = ps.main;
        main.loop = true;
        main.prewarm = true;
        main.duration = 8f;
        main.maxParticles = 220;
        main.startLifetime = new ParticleSystem.MinMaxCurve(5f, 9f);

        Color a, b;
        float rate, sizeMin, sizeMax, speedMin, speedMax, gravity;
        switch (kind)
        {
            case AmbientKind.Spores:
                a = new Color(0.4f, 0.9f, 1f, 0.8f); b = new Color(0.75f, 0.5f, 1f, 0.8f);
                rate = 10f; sizeMin = 0.07f; sizeMax = 0.16f; speedMin = 0.1f; speedMax = 0.45f; gravity = -0.01f;
                break;
            case AmbientKind.Embers:
                a = new Color(1f, 0.55f, 0.15f, 0.95f); b = new Color(1f, 0.85f, 0.4f, 0.95f);
                rate = 14f; sizeMin = 0.06f; sizeMax = 0.15f; speedMin = 0.5f; speedMax = 1.6f; gravity = -0.08f;
                break;
            default:
                a = new Color(1f, 1f, 0.9f, 0.5f); b = new Color(1f, 0.95f, 0.75f, 0.5f);
                rate = 6f; sizeMin = 0.05f; sizeMax = 0.12f; speedMin = 0.1f; speedMax = 0.4f; gravity = -0.005f;
                break;
        }

        main.startSize = new ParticleSystem.MinMaxCurve(sizeMin, sizeMax);
        main.startSpeed = new ParticleSystem.MinMaxCurve(speedMin, speedMax);
        main.startColor = new ParticleSystem.MinMaxGradient(a, b);
        main.gravityModifier = gravity;

        var em = ps.emission;
        em.enabled = true;
        em.rateOverTime = rate;

        var shape = ps.shape;
        shape.enabled = true;
        shape.shapeType = ParticleSystemShapeType.Box;
        shape.scale = new Vector3(22f, 12f, 10f);

        var vel = ps.velocityOverLifetime;
        vel.enabled = true;
        vel.space = ParticleSystemSimulationSpace.World;
        vel.x = new ParticleSystem.MinMaxCurve(-0.3f, 0.3f);
        vel.y = new ParticleSystem.MinMaxCurve(kind == AmbientKind.Embers ? 0.3f : -0.1f, kind == AmbientKind.Embers ? 1.0f : 0.2f);
        vel.z = new ParticleSystem.MinMaxCurve(0f, 0f);

        FadeOut(ps, false);
        ps.Play();
        return ps;
    }

    // Embers rising from a lava pit.
    public static void LavaEmbers(Transform parent, Vector3 center, float width)
    {
        var ps = Make("Lava Embers", center, true, parent);
        ps.transform.position = center;

        var main = ps.main;
        main.loop = true;
        main.prewarm = true;
        main.duration = 4f;
        main.maxParticles = 80;
        main.startLifetime = new ParticleSystem.MinMaxCurve(1.2f, 2.4f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(0.8f, 2.4f);
        main.startSize = new ParticleSystem.MinMaxCurve(0.08f, 0.2f);
        main.startColor = new ParticleSystem.MinMaxGradient(new Color(1f, 0.45f, 0.1f, 1f), new Color(1f, 0.85f, 0.35f, 1f));
        main.gravityModifier = -0.15f;

        var em = ps.emission;
        em.enabled = true;
        em.rateOverTime = 5f + width * 2f;

        var shape = ps.shape;
        shape.enabled = true;
        shape.shapeType = ParticleSystemShapeType.Box;
        shape.scale = new Vector3(width, 0.2f, 0.8f);
        shape.rotation = new Vector3(-90f, 0f, 0f);

        FadeOut(ps, true);
        ps.Play();
    }
}

// Gently flickers a light, like a torch or lava glow.
public class LightFlicker : MonoBehaviour
{
    public float amount = 0.25f;
    public float speed = 6f;

    Light lamp;
    float baseIntensity;
    float seed;

    void Start()
    {
        lamp = GetComponent<Light>();
        baseIntensity = lamp != null ? lamp.intensity : 0f;
        seed = Random.value * 100f;
    }

    void Update()
    {
        if (lamp == null) return;
        float n = Mathf.PerlinNoise(seed, Time.time * speed) * 2f - 1f;
        lamp.intensity = baseIntensity * (1f + n * amount);
    }
}

// Scenery that follows the camera by `factor` (0 = fixed in the world, 1 = fixed on screen).
public class ParallaxLayer
{
    public Transform Target;
    public float BaseX;
    public float Factor;
    public float Drift;     // extra slow movement in world units per second (clouds)
}
