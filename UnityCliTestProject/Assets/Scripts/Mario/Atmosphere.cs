using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

// Per-stage look: a gradient sky, sun, tri-color ambient light, fog, post-processing, and a lantern that
// follows the player in the dark stages. Everything is created at runtime; the scene needs nothing but
// a directional light.
public static class Atmosphere
{
    class Look
    {
        // Sky gradient, top to bottom of the screen. Fog uses the horizon color so distant scenery melts into it.
        public Color SkyTop, SkyHorizon, SkyBottom;
        public Color Sun = Color.white;
        public float SunIntensity = 2f;
        public Vector3 SunAngles = new Vector3(48f, -32f, 0f);
        public Color AmbientSky, AmbientEquator, AmbientGround;
        public Color Fog = Color.gray;
        public float FogDensity = 0.007f;
        public float Bloom = 0.4f, BloomThreshold = 1f;
        public float Vignette = 0.22f, Saturation = 12f, Contrast = 8f;
        public Color Filter = Color.white;
        public bool Lantern;
        public Color LanternColor = new Color(1f, 0.85f, 0.6f);
        public float LanternIntensity = 4f, LanternRange = 9f;
    }

    static readonly Dictionary<string, Look> Looks = new Dictionary<string, Look>
    {
        { "1-1", new Look
            {
                SkyTop = new Color(0.27f, 0.52f, 0.93f), SkyHorizon = new Color(0.66f, 0.83f, 0.98f), SkyBottom = new Color(0.86f, 0.94f, 1.00f),
                Sun = new Color(1f, 0.95f, 0.84f), SunIntensity = 2.1f,
                AmbientSky = new Color(0.62f, 0.76f, 0.98f), AmbientEquator = new Color(0.78f, 0.84f, 0.88f), AmbientGround = new Color(0.46f, 0.42f, 0.36f),
                Fog = new Color(0.72f, 0.87f, 0.99f), FogDensity = 0.008f,
                Bloom = 0.45f, Vignette = 0.2f, Saturation = 14f, Contrast = 8f,
                Filter = new Color(1f, 0.99f, 0.96f),
            } },
        { "1-2", new Look
            {
                SkyTop = new Color(0.005f, 0.01f, 0.03f), SkyHorizon = new Color(0.03f, 0.05f, 0.12f), SkyBottom = new Color(0.05f, 0.08f, 0.17f),
                Sun = new Color(0.45f, 0.6f, 1f), SunIntensity = 0.55f, SunAngles = new Vector3(55f, -25f, 0f),
                AmbientSky = new Color(0.2f, 0.26f, 0.46f), AmbientEquator = new Color(0.19f, 0.25f, 0.44f), AmbientGround = new Color(0.1f, 0.13f, 0.26f),
                Fog = new Color(0.03f, 0.05f, 0.12f), FogDensity = 0.014f,
                Bloom = 1.0f, BloomThreshold = 0.7f, Vignette = 0.4f, Saturation = 12f, Contrast = 12f,
                Filter = new Color(0.9f, 0.95f, 1.05f),
                Lantern = true, LanternColor = new Color(1f, 0.84f, 0.58f), LanternIntensity = 5.5f, LanternRange = 10f,
            } },
        { "1-3", new Look
            {
                SkyTop = new Color(0.30f, 0.56f, 0.97f), SkyHorizon = new Color(0.70f, 0.86f, 1.00f), SkyBottom = new Color(0.92f, 0.97f, 1.00f),
                Sun = new Color(1f, 0.96f, 0.88f), SunIntensity = 2.3f, SunAngles = new Vector3(55f, -40f, 0f),
                AmbientSky = new Color(0.66f, 0.8f, 1f), AmbientEquator = new Color(0.82f, 0.88f, 0.94f), AmbientGround = new Color(0.62f, 0.66f, 0.72f),
                Fog = new Color(0.78f, 0.9f, 1.00f), FogDensity = 0.009f,
                Bloom = 0.5f, Vignette = 0.2f, Saturation = 10f, Contrast = 6f,
                Filter = new Color(1f, 0.99f, 0.96f),
            } },
        { "1-4", new Look
            {
                SkyTop = new Color(0.04f, 0.005f, 0.015f), SkyHorizon = new Color(0.16f, 0.03f, 0.04f), SkyBottom = new Color(0.42f, 0.1f, 0.05f),
                Sun = new Color(1f, 0.5f, 0.35f), SunIntensity = 0.8f, SunAngles = new Vector3(55f, -25f, 0f),
                AmbientSky = new Color(0.22f, 0.1f, 0.12f), AmbientEquator = new Color(0.28f, 0.12f, 0.1f), AmbientGround = new Color(0.3f, 0.12f, 0.06f),
                Fog = new Color(0.16f, 0.035f, 0.04f), FogDensity = 0.016f,
                Bloom = 1.1f, BloomThreshold = 0.7f, Vignette = 0.46f, Saturation = 6f, Contrast = 14f,
                Filter = new Color(1f, 0.92f, 0.9f),
                Lantern = true, LanternColor = new Color(1f, 0.72f, 0.46f), LanternIntensity = 4.5f,
            } },
    };

    static Light sun;
    static Light lantern;
    static SkyGradient sky;
    static Volume volume;
    static VolumeProfile profile;
    static Bloom bloom;
    static Vignette vignette;
    static ColorAdjustments colors;
    static Tonemapping tonemap;

    public static void Apply(Camera cam, string stageName, Transform lanternParent)
    {
        var look = Looks.TryGetValue(stageName, out var l) ? l : Looks["1-1"];

        FindSun();
        if (sun != null)
        {
            sun.type = LightType.Directional;
            sun.color = look.Sun;
            sun.intensity = look.SunIntensity;
            sun.shadows = LightShadows.Soft;
            sun.transform.rotation = Quaternion.Euler(look.SunAngles);
            RenderSettings.sun = sun;
        }

        // No skybox: a gradient quad draws the sky and a tri-color ambient lights the scene.
        RenderSettings.skybox = null;
        RenderSettings.ambientMode = AmbientMode.Trilight;
        RenderSettings.ambientSkyColor = look.AmbientSky;
        RenderSettings.ambientEquatorColor = look.AmbientEquator;
        RenderSettings.ambientGroundColor = look.AmbientGround;
        cam.clearFlags = CameraClearFlags.SolidColor;
        cam.backgroundColor = look.SkyBottom;
        if (sky == null) sky = SkyGradient.Create(cam);
        sky.Set(look.SkyTop, look.SkyHorizon, look.SkyBottom);

        RenderSettings.fog = true;
        RenderSettings.fogMode = FogMode.Exponential;
        RenderSettings.fogColor = look.Fog;
        RenderSettings.fogDensity = look.FogDensity;

        // Smoother edges (the URP asset has MSAA off).
        var data = cam.GetUniversalAdditionalCameraData();
        data.renderPostProcessing = true;
        data.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;
        data.antialiasingQuality = AntialiasingQuality.High;

        EnsureVolume();
        bloom.intensity.value = look.Bloom;
        bloom.threshold.value = look.BloomThreshold;
        vignette.intensity.value = look.Vignette;
        colors.saturation.value = look.Saturation;
        colors.contrast.value = look.Contrast;
        colors.colorFilter.value = look.Filter;

        SetupLantern(look, lanternParent);
    }

    static void FindSun()
    {
        if (sun != null) return;
        foreach (var light in Object.FindObjectsByType<Light>())
            if (light.type == LightType.Directional) { sun = light; return; }

        var go = new GameObject("Sun");
        sun = go.AddComponent<Light>();
        sun.type = LightType.Directional;
    }

    static void EnsureVolume()
    {
        if (volume != null) return;

        var go = new GameObject("Stage Volume");
        volume = go.AddComponent<Volume>();
        volume.isGlobal = true;
        volume.priority = 100f;
        volume.weight = 1f;

        profile = ScriptableObject.CreateInstance<VolumeProfile>();
        bloom = profile.Add<Bloom>(true);
        bloom.scatter.value = 0.65f;
        bloom.tint.value = new Color(1f, 0.97f, 0.9f);
        vignette = profile.Add<Vignette>(true);
        vignette.smoothness.value = 0.45f;
        vignette.color.value = Color.black;
        colors = profile.Add<ColorAdjustments>(true);
        colors.postExposure.value = 0f;
        tonemap = profile.Add<Tonemapping>(true);
        tonemap.mode.value = TonemappingMode.Neutral;
        volume.sharedProfile = profile;
    }

    static void SetupLantern(Look look, Transform parent)
    {
        if (lantern == null)
        {
            var go = new GameObject("Player Lantern");
            lantern = go.AddComponent<Light>();
            lantern.type = LightType.Point;
            lantern.shadows = LightShadows.None;
        }

        lantern.enabled = look.Lantern;
        if (!look.Lantern) return;

        lantern.color = look.LanternColor;
        lantern.intensity = look.LanternIntensity;
        lantern.range = look.LanternRange;
        lantern.transform.SetParent(parent, false);
        lantern.transform.localPosition = new Vector3(0f, 0.6f, -1.8f);
    }
}

// A quad fixed far in front of the camera that shows a 3-stop vertical gradient. It ignores fog and
// sits behind everything, so it works as a sky without a skybox.
public class SkyGradient : MonoBehaviour
{
    const float Distance = 130f;

    Camera cam;
    Material material;
    Texture2D texture;

    public static SkyGradient Create(Camera camera)
    {
        var go = GameObject.CreatePrimitive(PrimitiveType.Quad);
        go.name = "Sky Gradient";
        Object.Destroy(go.GetComponent<Collider>());
        go.transform.SetParent(camera.transform, false);
        go.transform.localPosition = new Vector3(0f, 0f, Distance);

        var r = go.GetComponent<MeshRenderer>();
        r.shadowCastingMode = ShadowCastingMode.Off;
        r.receiveShadows = false;

        var sky = go.AddComponent<SkyGradient>();
        sky.cam = camera;
        var template = Resources.Load<Material>("Atmosphere/Gradient");
        sky.material = template != null ? new Material(template) : new Material(Shader.Find("Sprites/Default"));
        r.sharedMaterial = sky.material;

        sky.texture = new Texture2D(1, 64, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
        sky.material.mainTexture = sky.texture;
        return sky;
    }

    public void Set(Color top, Color horizon, Color bottom)
    {
        const int n = 64;
        for (int y = 0; y < n; y++)
        {
            float t = y / (n - 1f);                       // 0 = bottom of screen, 1 = top
            Color c = t < 0.42f
                ? Color.Lerp(bottom, horizon, Mathf.SmoothStep(0f, 1f, t / 0.42f))
                : Color.Lerp(horizon, top, Mathf.SmoothStep(0f, 1f, (t - 0.42f) / 0.58f));
            texture.SetPixel(0, y, c);
        }
        texture.Apply();
    }

    void LateUpdate()
    {
        if (cam == null) return;
        float h = 2f * Distance * Mathf.Tan(cam.fieldOfView * 0.5f * Mathf.Deg2Rad) * 1.08f;
        transform.localScale = new Vector3(h * cam.aspect, h, 1f);
    }
}
