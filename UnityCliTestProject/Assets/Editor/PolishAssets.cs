using UnityEditor;
using UnityEngine;

// One-time setup of the assets the runtime polish code loads from Resources: the procedural sky material,
// particle materials and texture, and emission on glowing models. Run from Tools > Polish > Setup Assets
// (or via `unity command script eval`). Safe to run again.
public static class PolishAssets
{
    [MenuItem("Tools/Polish/Setup Assets")]
    public static string Setup()
    {
        var log = new System.Text.StringBuilder();
        EnsureFolder("Assets/Resources", "Atmosphere");
        EnsureFolder("Assets/Resources", "Fx");

        // Materials the runtime code copies. They live in Resources so their shaders are included in builds.
        // (The procedural skybox from an earlier version was replaced by a gradient quad and is deleted.)
        if (AssetDatabase.LoadAssetAtPath<Material>("Assets/Resources/Atmosphere/Sky.mat") != null)
            AssetDatabase.DeleteAsset("Assets/Resources/Atmosphere/Sky.mat");

        MakeShaderMat("Assets/Resources/Atmosphere/Unlit.mat", "Universal Render Pipeline/Unlit");
        MakeShaderMat("Assets/Resources/Atmosphere/Gradient.mat", "Sprites/Default");
        log.AppendLine("atmosphere materials ok");

        // Soft particle texture
        var texPath = "Assets/Resources/Fx/Soft.png";
        if (AssetDatabase.LoadAssetAtPath<Texture2D>(texPath) == null)
        {
            const int n = 64;
            var tex = new Texture2D(n, n, TextureFormat.RGBA32, false);
            for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                float d = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(n * 0.5f, n * 0.5f)) / (n * 0.5f);
                float a = Mathf.Clamp01(1f - d);
                a = a * a * (3f - 2f * a);
                tex.SetPixel(x, y, new Color(1f, 1f, 1f, a));
            }
            tex.Apply();
            System.IO.File.WriteAllBytes(texPath, tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
            AssetDatabase.ImportAsset(texPath);
        }
        var importer = (TextureImporter)AssetImporter.GetAtPath(texPath);
        if (importer != null && (importer.textureType != TextureImporterType.Default || !importer.alphaIsTransparency))
        {
            importer.textureType = TextureImporterType.Default;
            importer.alphaIsTransparency = true;
            importer.mipmapEnabled = false;
            importer.wrapMode = TextureWrapMode.Clamp;
            importer.SaveAndReimport();
        }
        var soft = AssetDatabase.LoadAssetAtPath<Texture2D>(texPath);

        MakeParticleMat("Assets/Resources/Fx/ParticleAdd.mat", "Legacy Shaders/Particles/Additive", soft);
        MakeParticleMat("Assets/Resources/Fx/ParticleAlpha.mat", "Sprites/Default", soft);
        log.AppendLine("particles ok");

        // Emission on glowing models: lava, fireball, coin (subtle), crystal and torch when present.
        foreach (var (name, strength) in new[] { ("Lava", 1.6f), ("Fireball", 2.2f), ("Coin", 0.35f), ("Crystal", 1.5f), ("Torch", 1.2f), ("Cloud", 0.8f) })
        {
            var mat = AssetDatabase.LoadAssetAtPath<Material>("Assets/Resources/Models/Materials/" + name + ".mat");
            if (mat == null) { log.AppendLine(name + ": no material yet"); continue; }
            var map = mat.GetTexture("_BaseMap");
            mat.EnableKeyword("_EMISSION");
            mat.SetTexture("_EmissionMap", map);
            mat.SetColor("_EmissionColor", Color.white * strength);
            mat.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
            EditorUtility.SetDirty(mat);
            log.AppendLine(name + ": emission " + strength);
        }

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        return log.ToString();
    }

    static void MakeShaderMat(string path, string shaderName)
    {
        if (AssetDatabase.LoadAssetAtPath<Material>(path) != null) return;
        AssetDatabase.CreateAsset(new Material(Shader.Find(shaderName)), path);
    }

    static void MakeParticleMat(string path, string shaderName, Texture2D tex)
    {
        var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (mat == null)
        {
            mat = new Material(Shader.Find(shaderName));
            AssetDatabase.CreateAsset(mat, path);
        }
        mat.mainTexture = tex;
        EditorUtility.SetDirty(mat);
    }

    static void EnsureFolder(string parent, string name)
    {
        if (!AssetDatabase.IsValidFolder(parent + "/" + name))
            AssetDatabase.CreateFolder(parent, name);
    }
}
