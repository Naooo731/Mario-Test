using System.Collections.Generic;
using UnityEngine;

// Hook for 3D art. If a model exists at Assets/Resources/Models/<key> (prefab, FBX or GLB),
// it replaces the placeholder primitive. The model is measured and fitted to the placeholder's box,
// so it does not need to be authored at any particular size. Colliders on the model are removed;
// gameplay keeps using the placeholder's collider.
public static class Visuals
{
    public enum Fit
    {
        Contain,   // uniform scale, fits inside the box (X/Y only; depth is ignored)
        Fill,      // stretched to fill the box exactly (blocks, platforms, lava)
        Height,    // uniform scale matching the box height (characters)
    }

    // VARCO FBX files come in Z-up (lying on their back in Unity). Stand them up, then turn
    // them to face the camera, which looks along +Z.
    // Static VARCO models need the -90° X fix. Animated (rigged) FBX files already carry it on their
    // internal Root node, so they get no extra correction.
    public static readonly Quaternion AxisFix = Quaternion.Euler(-90f, 0f, 0f);
    public static Quaternion AxisFixFor(bool animated) => animated ? Quaternion.identity : AxisFix;
    public const float ModelYaw = 180f;
    public static Quaternion ModelRotation(bool animated) => Quaternion.Euler(0f, ModelYaw, 0f) * AxisFixFor(animated);

    static readonly Dictionary<string, GameObject> Cache = new Dictionary<string, GameObject>();
    static readonly Dictionary<string, Fit> FitByKey = new Dictionary<string, Fit>
    {
        { "Player", Fit.Height }, { "Goomba", Fit.Height }, { "Koopa", Fit.Height },
        { "Piranha", Fit.Height }, { "Boss", Fit.Height }, { "FlagPole", Fit.Height },
        { "Ground", Fit.Fill }, { "Brick", Fit.Fill }, { "QuestionBlock", Fit.Fill },
        { "Pipe", Fit.Fill }, { "Platform", Fit.Fill }, { "Lava", Fit.Fill },
        { "StoneBlock", Fit.Fill }, { "Torch", Fit.Height }, { "Crystal", Fit.Height },
    };

    // Animated characters load their skinned FBX (mesh + walk/idle clip) instead of the static model.
    static string SourceFor(string key)
    {
        switch (key)
        {
            case "Player": return "Animated/Player_idle";
            case "Koopa": return "Animated/Koopa_walk";
            case "Boss": return "Animated/Boss_walk";
            default: return key;
        }
    }

    // True if a model exists for this key (so scenery that needs one can be skipped otherwise).
    public static bool Has(string key)
    {
        return Resources.Load<GameObject>("Models/" + SourceFor(key)) != null;
    }

    public static GameObject Attach(GameObject host, string key)
    {
        if (!Cache.TryGetValue(key, out var prefab))
        {
            prefab = Resources.Load<GameObject>("Models/" + SourceFor(key));
            Cache[key] = prefab;
        }
        if (prefab == null) return null;

        // The box to fit: the placeholder mesh (on the host or its first child that has one).
        var filter = host.GetComponentInChildren<MeshFilter>();
        if (filter == null || filter.sharedMesh == null) return null;

        var model = Object.Instantiate(prefab);
        model.name = key + "Model";
        foreach (var c in model.GetComponentsInChildren<Collider>()) Object.Destroy(c);

        bool animated = SourceFor(key) != key;
        var fit = FitByKey.TryGetValue(key, out var f) ? f : Fit.Contain;
        var modelFit = model.AddComponent<ModelFit>();
        // Characters are drawn a little larger than their colliders (feet stay on the ground), which
        // makes them read better on screen without changing how the game plays.
        modelFit.Growth = key == "Player" ? 1.2f : (key == "Goomba" || key == "Koopa") ? 1.15f : key == "Piranha" ? 1.1f : 1f;
        modelFit.Init(host.transform, filter, fit, animated);

        if (key == "Player" || key == "Goomba" || key == "Koopa" || key == "Boss" || key == "Piranha")
        {
            var facing = model.AddComponent<CharacterFacing>();
            facing.animated = animated;
            facing.waddle = key == "Goomba";
            if (key == "Piranha")
            {
                facing.chomp = true;
                facing.fixedYaw = 180f;     // always faces the camera
            }
            facing.Init(host);

            // Contact shadow so the character sits in the scene. Size follows the character's width.
            if (key != "Piranha")
            {
                var shadow = host.GetComponent<BlobShadow>();
                if (shadow == null) shadow = host.AddComponent<BlobShadow>();
                shadow.size = Mathf.Max(0.9f, host.transform.localScale.x * 1.25f);
            }
        }

        // Skinned characters: hook up the animator controller made for them, if there is one.
        var controller = Resources.Load<RuntimeAnimatorController>("Models/Animators/" + key);
        if (controller != null)
        {
            var animator = model.GetComponentInChildren<Animator>();
            if (animator == null) animator = model.AddComponent<Animator>();
            animator.runtimeAnimatorController = controller;
            animator.applyRootMotion = false;
            animator.cullingMode = AnimatorCullingMode.CullUpdateTransforms;
        }

        // Hide the placeholder.
        foreach (var r in host.GetComponentsInChildren<Renderer>())
            if (!r.transform.IsChildOf(model.transform)) r.enabled = false;

        return model;
    }

    // Re-fit after the host changed size (e.g. the player growing).
    public static void Refit(GameObject host)
    {
        var fit = host.GetComponentInChildren<ModelFit>();
        if (fit != null) fit.Apply();
    }

    // Tints every visible renderer of the object (model if present, else placeholder).
    public static void Tint(GameObject go, Color color)
    {
        foreach (var r in VisibleRenderers(go))
            r.material.color = color;
    }

    public static void SetVisible(GameObject go, bool visible)
    {
        foreach (var r in VisibleRenderers(go))
            r.enabled = visible;
    }

    static IEnumerable<Renderer> VisibleRenderers(GameObject go)
    {
        var fit = go.GetComponentInChildren<ModelFit>();
        return fit != null ? fit.GetComponentsInChildren<Renderer>() : go.GetComponentsInChildren<Renderer>();
    }
}

// Turns a character model toward the way it is moving, at a 3/4 angle so the face stays visible.
public class CharacterFacing : MonoBehaviour
{
    const float RightYaw = 135f, LeftYaw = 225f, TurnSpeed = 720f;

    PlayerController player;
    WalkingEnemy walker;
    Boss boss;
    Rigidbody body;
    Animator anim;
    float yaw = RightYaw;
    float roll;

    // Rock side to side while moving, for models without a skeleton (the Goomba).
    public bool waddle;

    // Rigged models already stand upright (see Visuals.AxisFixFor).
    public bool animated;

    // Snapping plants: bob and sway in place and always face the camera (fixedYaw).
    public bool chomp;
    public float fixedYaw = -1f;

    ModelFit fit;
    float seed;
    float pulseTime, pulseDuration = 0.1f;
    Vector3 pulseTarget = Vector3.one, lastMult = Vector3.one;

    public void Init(GameObject host)
    {
        player = host.GetComponent<PlayerController>();
        walker = host.GetComponent<WalkingEnemy>();
        boss = host.GetComponent<Boss>();
        body = host.GetComponent<Rigidbody>();
        fit = GetComponent<ModelFit>();
        seed = Random.value * 10f;
        yaw = fixedYaw >= 0f ? fixedYaw : (Facing() > 0f ? RightYaw : LeftYaw);
        Turn(yaw);
    }

    // Squash and stretch: x/y are the size multipliers at the start of the hit; they ease back to 1.
    public void Squash(float x, float y, float duration)
    {
        pulseTarget = new Vector3(x, y, x);
        pulseDuration = Mathf.Max(0.01f, duration);
        pulseTime = pulseDuration;
    }

    float Facing()
    {
        if (player != null) return player.Facing;
        if (walker != null) return walker.Facing;
        if (boss != null) return boss.Facing;
        return 1f;
    }

    void LateUpdate()
    {
        float target = fixedYaw >= 0f ? fixedYaw : (Facing() > 0f ? RightYaw : LeftYaw);
        yaw = Mathf.MoveTowards(yaw, target, TurnSpeed * Time.deltaTime);

        // Walking animation: play at the speed the character actually moves, so Koopa's walk freezes in its shell.
        if (anim == null) anim = GetComponentInChildren<Animator>();
        if (anim != null && anim.runtimeAnimatorController != null && body != null && (walker != null || boss != null))
        {
            float nominal = walker != null ? walker.speed : boss.speed;
            anim.speed = body.isKinematic ? 0f : Mathf.Clamp(Mathf.Abs(body.linearVelocity.x) / nominal, 0f, 1.5f);
        }

        if (waddle)
        {
            bool moving = body != null && !body.isKinematic && Mathf.Abs(body.linearVelocity.x) > 0.1f;
            float wanted = moving ? Mathf.Sin(Time.time * 12f) * 10f : 0f;
            roll = Mathf.Lerp(roll, wanted, 15f * Time.deltaTime);
        }

        // Squash/stretch from hits, or a constant chomp for plants.
        var mult = Vector3.one;
        if (pulseTime > 0f)
        {
            pulseTime -= Time.deltaTime;
            float k = Mathf.Clamp01(pulseTime / pulseDuration);
            mult = Vector3.Lerp(Vector3.one, pulseTarget, Mathf.Sin(k * Mathf.PI * 0.5f));
        }
        if (chomp)
        {
            roll = Mathf.Sin(Time.time * 4.5f + seed) * 9f;
            float s = Mathf.Sin(Time.time * 9f + seed);
            mult = new Vector3(1f - 0.05f * s, 1f + 0.10f * s, 1f);
        }
        if (fit != null && (mult - lastMult).sqrMagnitude > 1e-6f)
        {
            fit.SetPulse(mult);
            lastMult = mult;
        }
        Turn(yaw);
    }

    void Turn(float y)
    {
        transform.rotation = Quaternion.Euler(0f, 0f, roll) * Quaternion.Euler(0f, y, 0f) * Visuals.AxisFixFor(animated);
    }
}

// Keeps a model fitted to its host's placeholder box.
public class ModelFit : MonoBehaviour
{
    Transform host;
    MeshFilter box;
    Visuals.Fit mode;
    bool animated;
    Bounds raw;   // world-space model bounds at unit scale, final rotation, origin at zero

    // Drawn this many times larger than the placeholder box (characters only); feet stay on the box bottom.
    public float Growth = 1f;

    Vector3 baseLocalScale, baseLocalPosition;
    float modelWorldHeight;

    public void Init(Transform hostTransform, MeshFilter placeholder, Visuals.Fit fitMode, bool animatedModel)
    {
        host = hostTransform;
        box = placeholder;
        mode = fitMode;
        animated = animatedModel;

        // Measure the model as it will stand in the level.
        transform.SetPositionAndRotation(Vector3.zero, Visuals.ModelRotation(animated));
        transform.localScale = Vector3.one;
        raw = TightBounds();

        transform.SetParent(host, true);
        Apply();
    }

    // Bounds from the real vertices. A skinned renderer's own bounds are loose, which would lift
    // the model off the ground when it is centered in the collider box.
    Bounds TightBounds()
    {
        bool has = false;
        var b = new Bounds(Vector3.zero, Vector3.one);
        void Add(Vector3 p)
        {
            if (!has) { b = new Bounds(p, Vector3.zero); has = true; }
            else b.Encapsulate(p);
        }

        foreach (var r in GetComponentsInChildren<Renderer>())
        {
            if (r is SkinnedMeshRenderer smr && smr.sharedMesh != null)
            {
                var baked = new Mesh();
                smr.BakeMesh(baked);
                foreach (var v in baked.vertices) Add(smr.transform.TransformPoint(v));
                Object.Destroy(baked);
            }
            else
            {
                Add(r.bounds.min);
                Add(r.bounds.max);
            }
        }
        return has ? b : new Bounds(Vector3.zero, Vector3.one);
    }

    public void Apply()
    {
        if (host == null || box == null) return;

        // Target box: world-space AABB of the placeholder mesh (works for rotated placeholders too).
        var mb = box.sharedMesh.bounds;
        var m = box.transform.localToWorldMatrix;
        var worldBox = new Bounds(m.MultiplyPoint3x4(mb.center), Vector3.zero);
        for (int i = 0; i < 8; i++)
        {
            var corner = mb.center + Vector3.Scale(mb.extents,
                new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
            worldBox.Encapsulate(m.MultiplyPoint3x4(corner));
        }
        var target = worldBox.size;
        var center = worldBox.center;

        var size = raw.size;
        size = new Vector3(Mathf.Max(size.x, 1e-4f), Mathf.Max(size.y, 1e-4f), Mathf.Max(size.z, 1e-4f));

        Vector3 world;
        switch (mode)
        {
            case Visuals.Fit.Fill:
                world = new Vector3(target.x / size.x, target.y / size.y, target.z / size.z);
                break;
            case Visuals.Fit.Height:
                float h = target.y / size.y * Growth;
                world = new Vector3(h, h, h);
                break;
            default:
                float s = Mathf.Min(target.x / size.x, target.y / size.y);
                world = new Vector3(s, s, s);
                break;
        }

        var rotation = Visuals.ModelRotation(animated);
        transform.rotation = rotation;

        // The rotation only swaps axes, so each local axis maps onto one world axis.
        // Pick the local scale that gives the wanted world size on that axis, undoing the parent's scale.
        var parentScale = host.lossyScale;
        var local = Vector3.one;
        for (int i = 0; i < 3; i++)
        {
            var axis = Vector3.zero;
            axis[i] = 1f;
            var dir = rotation * axis;
            int j = Mathf.Abs(dir.x) > 0.5f ? 0 : Mathf.Abs(dir.y) > 0.5f ? 1 : 2;
            local[i] = world[j] / Mathf.Abs(parentScale[j]);
        }
        transform.localScale = local;

        // Put the model's bounds center on the box center; a grown character is lifted so its feet stay put.
        float lift = mode == Visuals.Fit.Height ? (Growth - 1f) * target.y * 0.5f : 0f;
        transform.position = center - Vector3.Scale(raw.center, world) + Vector3.up * lift;

        baseLocalScale = transform.localScale;
        baseLocalPosition = transform.localPosition;
        modelWorldHeight = size.y * world.y;
    }

    // Squash/stretch around the feet: mult scales the model, and it is moved so the bottom stays planted.
    public void SetPulse(Vector3 mult)
    {
        if (host == null) return;
        transform.localScale = Vector3.Scale(baseLocalScale, mult);
        float worldShift = (mult.y - 1f) * modelWorldHeight * 0.5f;
        transform.localPosition = baseLocalPosition + Vector3.up * (worldShift / Mathf.Max(1e-4f, Mathf.Abs(host.lossyScale.y)));
    }
}
