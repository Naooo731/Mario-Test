using UnityEngine;

// A pennant that waves in the wind: a small grid mesh whose vertices are moved every frame.
// It hangs to the left of the pole (the player arrives from the left) and tapers to a point.
public class ClothFlag : MonoBehaviour
{
    const int Cols = 14, Rows = 6;

    Mesh mesh;
    Vector3[] baseVerts, verts;
    float width;
    static Texture2D flagTexture;

    public static GameObject Create(Transform parent, Vector3 attachPoint, float width, float height)
    {
        var go = new GameObject("Flag");
        go.transform.SetParent(parent, false);
        go.transform.position = attachPoint;
        go.AddComponent<ClothFlag>().Build(width, height);
        return go;
    }

    static Texture2D FlagTexture()
    {
        if (flagTexture != null) return flagTexture;

        const int w = 128, h = 96;
        flagTexture = new Texture2D(w, h, TextureFormat.RGBA32, true) { wrapMode = TextureWrapMode.Clamp };
        for (int y = 0; y < h; y++)
        for (int x = 0; x < w; x++)
        {
            float u = x / (w - 1f), v = y / (h - 1f);
            var cloth = Color.Lerp(new Color(0.08f, 0.62f, 0.25f), new Color(0.2f, 0.82f, 0.38f), u * 0.5f + v * 0.3f);

            // White star on the wide end of the pennant.
            var p = new Vector2((u - 0.3f) * 1.33f, v - 0.5f);
            float r = p.magnitude;
            float ang = Mathf.Atan2(p.y, p.x);
            float star = 0.2f + 0.12f * Mathf.Cos(5f * ang + Mathf.PI);
            float edge = Mathf.Clamp01((star - r) / 0.025f);
            cloth = Color.Lerp(cloth, new Color(1f, 0.97f, 0.8f), edge);

            // Darker hem along the pole side.
            if (u < 0.04f) cloth = Color.Lerp(cloth, new Color(0.05f, 0.35f, 0.15f), 0.7f);
            flagTexture.SetPixel(x, y, cloth);
        }
        flagTexture.Apply();
        return flagTexture;
    }

    void Build(float flagWidth, float flagHeight)
    {
        width = flagWidth;
        baseVerts = new Vector3[(Cols + 1) * (Rows + 1)];
        verts = new Vector3[baseVerts.Length];
        var uvs = new Vector2[baseVerts.Length];

        for (int r = 0; r <= Rows; r++)
        for (int c = 0; c <= Cols; c++)
        {
            float u = c / (float)Cols, v = r / (float)Rows;
            float h = flagHeight * (1f - 0.55f * u);          // tapers toward the free end
            int i = r * (Cols + 1) + c;
            baseVerts[i] = new Vector3(-u * flagWidth, -v * h, 0f);
            uvs[i] = new Vector2(u, 1f - v);
        }

        var tris = new int[Cols * Rows * 6];
        int t = 0;
        for (int r = 0; r < Rows; r++)
        for (int c = 0; c < Cols; c++)
        {
            int a = r * (Cols + 1) + c, b = a + 1, d = a + (Cols + 1), e = d + 1;
            tris[t++] = a; tris[t++] = b; tris[t++] = d;
            tris[t++] = b; tris[t++] = e; tris[t++] = d;
        }

        mesh = new Mesh { name = "Pennant" };
        mesh.MarkDynamic();
        mesh.vertices = baseVerts;
        mesh.uv = uvs;
        mesh.triangles = tris;
        mesh.RecalculateNormals();

        gameObject.AddComponent<MeshFilter>().sharedMesh = mesh;
        var rend = gameObject.AddComponent<MeshRenderer>();
        var mat = new Material(Shader.Find("Universal Render Pipeline/Lit"));
        mat.SetTexture("_BaseMap", FlagTexture());
        mat.SetColor("_BaseColor", Color.white);
        mat.SetFloat("_Cull", 0f);                 // visible from both sides
        mat.SetFloat("_Smoothness", 0.1f);
        rend.sharedMaterial = mat;
        rend.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
    }

    void Update()
    {
        float t = Time.time;
        for (int i = 0; i < baseVerts.Length; i++)
        {
            var b = baseVerts[i];
            float u = -b.x / width;                           // 0 at the pole, 1 at the tip
            verts[i] = b + new Vector3(0f,
                Mathf.Sin(t * 3.2f + u * 5f) * 0.05f * u,
                Mathf.Sin(t * 4.2f - u * 6f) * 0.16f * u);
        }
        mesh.vertices = verts;
        mesh.RecalculateNormals();
    }
}

// A soft dark disc under a character, on whatever is below it. It shrinks and fades as the character rises,
// which grounds them in the scene and shows where they will land.
public class BlobShadow : MonoBehaviour
{
    public float size = 1.1f;
    public float maxDistance = 6f;
    public float opacity = 0.42f;

    Transform quad;
    Material mat;
    Renderer rend;
    Collider own;
    PlayerController player;
    static Texture2D softTex;

    static Texture2D Soft()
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
            softTex.SetPixel(x, y, new Color(1f, 1f, 1f, a * a * (3f - 2f * a)));
        }
        softTex.Apply();
        return softTex;
    }

    void Start()
    {
        own = GetComponent<Collider>();
        player = GetComponent<PlayerController>();

        var go = GameObject.CreatePrimitive(PrimitiveType.Quad);
        go.name = "Blob Shadow";
        Destroy(go.GetComponent<Collider>());
        quad = go.transform;
        quad.rotation = Quaternion.Euler(90f, 0f, 0f);

        rend = go.GetComponent<Renderer>();
        rend.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        rend.receiveShadows = false;
        var template = Resources.Load<Material>("Fx/ParticleAlpha");
        mat = template != null ? new Material(template) : new Material(Shader.Find("Sprites/Default"));
        mat.mainTexture = Soft();
        rend.sharedMaterial = mat;
    }

    void OnDestroy()
    {
        if (quad != null) Destroy(quad.gameObject);
    }

    void LateUpdate()
    {
        if (quad == null) return;

        bool hide = (player != null && player.Hidden) || !gameObject.activeInHierarchy;
        float bottom = own != null ? own.bounds.min.y : transform.position.y - 0.45f;
        var origin = new Vector3(transform.position.x, bottom + 0.1f, transform.position.z);

        var hits = Physics.RaycastAll(origin, Vector3.down, maxDistance, ~0, QueryTriggerInteraction.Ignore);
        float best = float.MaxValue;
        foreach (var h in hits)
        {
            if (h.collider.transform.IsChildOf(transform)) continue;
            if (h.distance < best) best = h.distance;
        }

        if (hide || best == float.MaxValue)
        {
            rend.enabled = false;
            return;
        }

        rend.enabled = true;
        float height = Mathf.Max(0f, best - 0.1f);
        float k = Mathf.Clamp01(height / maxDistance);
        float s = size * Mathf.Lerp(1f, 0.4f, k);
        quad.position = new Vector3(origin.x, origin.y - best + 0.03f, origin.z);
        quad.localScale = new Vector3(s, s * 0.55f, 1f);
        mat.color = new Color(0f, 0f, 0f, opacity * (1f - k));
    }
}

// A coin that pops out of a block, spins, falls and fades.
public class CoinPop : MonoBehaviour
{
    Vector3 velocity = new Vector3(0f, 10f, 0f);
    float age;

    void Update()
    {
        float dt = Time.deltaTime;
        velocity += Vector3.down * 30f * dt;
        transform.position += velocity * dt;
        transform.Rotate(0f, 900f * dt, 0f, Space.World);

        age += dt;
        if (age > 0.75f) Destroy(gameObject);
    }
}
