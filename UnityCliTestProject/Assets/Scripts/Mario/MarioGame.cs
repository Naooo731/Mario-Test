using System.Collections.Generic;
using UnityEngine;

// Game manager: builds stages at runtime, tracks score/lives/time, runs the camera and HUD.
// Starts automatically when any scene loads, so no scene setup is needed.
public class MarioGame : MonoBehaviour
{
    public static MarioGame Instance { get; private set; }
    public const float FallLimitY = -8f;

    // Camera: a narrow field of view from far away keeps the 2.5D look flat and the characters large.
    const float CamDistance = 14f;
    const float CamFov = 42f;
    const float MinCamY = 4.9f, MaxCamY = 9.5f;

    enum State { Title, Playing, Paused, Dying, StageClear, GameOver, AllClear }

    static readonly Vector3 SpawnPoint = new Vector3(2f, 1f, 0f);

    public PlayerController Player { get; private set; }
    public int Score { get; private set; }
    public int Coins { get; private set; }
    public int Lives { get; private set; } = 3;

    State state = State.Title;
    int stageIndex;
    float timeLeft;
    float stateTimer;
    float introTimer;
    int lastTimeBonus;
    Vector3 goalTop;

    StageData stage;
    Transform root;
    Camera cam;
    float camX, camY, camVelX, camVelY;
    ParticleSystem ambient;

    // Game feel: camera shake and a brief near-freeze (hit-stop) on impacts. Timers use unscaled time.
    float shakeEnd, shakeDuration, shakeMagnitude, hitStopEnd;

    // HUD numbers swell briefly when they change.
    int prevScore, prevCoins, prevLives;
    float scorePop, coinPop, lifePop;

    // Black fade between stages and after a death.
    float fadeAlpha;

    readonly Dictionary<Color, Material> materials = new Dictionary<Color, Material>();
    readonly List<Popup> popups = new List<Popup>();
    readonly List<ParallaxLayer> layers = new List<ParallaxLayer>();
    static Mesh coneMesh;

    struct Popup
    {
        public string Text;
        public Vector3 Position;
        public float Age;
        public Color Color;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Bootstrap()
    {
        if (Instance != null) return;
        new GameObject("MarioGame").AddComponent<MarioGame>();
    }

    void Awake()
    {
        Instance = this;
        SetupCamera();
        SpawnPlayer();
        LoadStage(0);
        Player.SetFrozen(true);
        state = State.Title;
    }

    void OnDestroy()
    {
        Time.timeScale = 1f;
        if (Instance == this) Instance = null;
    }

    // ---------- state machine ----------

    void Update()
    {
        if (introTimer > 0f) introTimer -= Time.unscaledDeltaTime;

        // Hit-stop: a very short near-freeze on impact. Pause and the end screens manage the time scale themselves.
        if (state == State.Playing || state == State.Dying)
            Time.timeScale = Time.unscaledTime < hitStopEnd ? 0.04f : 1f;

        // HUD pops
        if (Score != prevScore) { prevScore = Score; scorePop = 1f; }
        if (Coins != prevCoins) { prevCoins = Coins; coinPop = 1f; }
        if (Lives != prevLives) { prevLives = Lives; lifePop = 1f; }
        float decay = Time.unscaledDeltaTime * 3.5f;
        scorePop = Mathf.Max(0f, scorePop - decay);
        coinPop = Mathf.Max(0f, coinPop - decay);
        lifePop = Mathf.Max(0f, lifePop - decay);

        // Fade to black just before a stage reload, and back in once it has loaded.
        float fadeTarget = 0f;
        if ((state == State.Dying || state == State.StageClear) && stateTimer < 0.4f)
            fadeTarget = 1f - Mathf.Clamp01(stateTimer / 0.4f);
        fadeAlpha = fadeTarget > fadeAlpha ? fadeTarget : Mathf.Max(fadeTarget, fadeAlpha - Time.unscaledDeltaTime * 2.5f);

        switch (state)
        {
            case State.Title:
                if (GameInput.ConfirmPressed()) StartGame();
                break;

            case State.Playing:
                if (GameInput.PausePressed())
                {
                    SetPaused(true);
                    break;
                }
                timeLeft -= Time.deltaTime;
                if (timeLeft <= 0f)
                {
                    timeLeft = 0f;
                    PlayerDied();
                    break;
                }
                if (Player.transform.position.y < FallLimitY) PlayerDied();
                break;

            case State.Paused:
                if (GameInput.PausePressed()) SetPaused(false);
                else if (GameInput.RestartPressed()) RestartStage();
                else if (GameInput.QuitPressed()) Quit();
                break;

            case State.Dying:
                stateTimer -= Time.deltaTime;
                if (stateTimer <= 0f)
                {
                    if (Lives <= 0) state = State.GameOver;
                    else
                    {
                        LoadStage(stageIndex);
                        state = State.Playing;
                    }
                }
                break;

            case State.StageClear:
                stateTimer -= Time.deltaTime;
                if (stateTimer <= 0f)
                {
                    if (stageIndex + 1 < StageData.All.Length)
                    {
                        LoadStage(stageIndex + 1);
                        state = State.Playing;
                    }
                    else
                    {
                        Player.SetFrozen(true);
                        state = State.AllClear;
                    }
                }
                break;

            case State.GameOver:
            case State.AllClear:
                if (GameInput.RestartPressed() || GameInput.ConfirmPressed()) StartGame();
                break;
        }

        for (int i = popups.Count - 1; i >= 0; i--)
        {
            var p = popups[i];
            p.Age += Time.deltaTime;
            p.Position += Vector3.up * (1.5f * Time.deltaTime);
            if (p.Age > 0.9f) popups.RemoveAt(i);
            else popups[i] = p;
        }
    }

    void StartGame()
    {
        Time.timeScale = 1f;
        Score = 0;
        Coins = 0;
        Lives = 3;
        Player.SetBig(false);
        LoadStage(0);
        state = State.Playing;
    }

    void RestartStage()
    {
        Time.timeScale = 1f;
        Player.SetBig(false);
        LoadStage(stageIndex);
        state = State.Playing;
    }

    void SetPaused(bool paused)
    {
        state = paused ? State.Paused : State.Playing;
        Time.timeScale = paused ? 0f : 1f;
    }

    static void Quit()
    {
#if UNITY_EDITOR
        UnityEditor.EditorApplication.isPlaying = false;
#else
        Application.Quit();
#endif
    }

    // ---------- events from gameplay ----------

    // A hit: shake the camera and freeze time for a moment. Bigger numbers = bigger hit.
    public void Impact(float shake, float stopSeconds)
    {
        shakeMagnitude = shake;
        shakeDuration = 0.25f + shake;
        shakeEnd = Time.unscaledTime + shakeDuration;
        hitStopEnd = Mathf.Max(hitStopEnd, Time.unscaledTime + stopSeconds);
    }

    // A coin that jumps out of a block (the score is added separately).
    public void PopCoin(Vector3 position)
    {
        var go = CoinVisual(position);
        go.name = "CoinPop";
        go.AddComponent<CoinPop>();
    }

    public void AddCoin(Vector3 position)
    {
        Coins++;
        Score += 100;
        Fx.CoinSparkle(position);
        if (Coins >= 100)
        {
            Coins -= 100;
            Lives++;
            AddPopup("1UP", position, new Color(0.5f, 1f, 0.5f));
        }
    }

    public void AddScore(int amount, Vector3 position)
    {
        Score += amount;
        AddPopup(amount.ToString(), position, Color.white);
    }

    public void Goal()
    {
        if (state != State.Playing) return;
        lastTimeBonus = Mathf.CeilToInt(timeLeft) * 50;
        Score += 1000 + lastTimeBonus;
        Player.Controllable = false;
        state = State.StageClear;
        stateTimer = 3.5f;
        Fx.Confetti(goalTop);
    }

    public void PlayerDied()
    {
        if (state != State.Playing) return;
        Debug.Log($"[MarioGame] Player died at {Player.transform.position} (stage {stage.Name}, time left {timeLeft:0})");
        Lives--;
        Fx.DeathBurst(Player.transform.position);
        Impact(0.35f, 0.12f);
        Player.SetBig(false);
        Player.SetFrozen(true);
        Player.Hidden = true;
        state = State.Dying;
        stateTimer = 1.5f;
    }

    public void SpawnMushroom(Vector3 blockPosition)
    {
        var go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        go.name = "Mushroom";
        go.transform.SetParent(root, false);
        go.transform.position = blockPosition;
        go.transform.localScale = Vector3.one * 0.8f;
        go.GetComponent<Renderer>().sharedMaterial = Mat(new Color(0.9f, 0.2f, 0.15f));
        go.AddComponent<Rigidbody>();
        go.AddComponent<Mushroom>();
        Visuals.Attach(go, "Mushroom");
    }

    void AddPopup(string text, Vector3 position, Color color)
    {
        popups.Add(new Popup { Text = text, Position = position, Age = 0f, Color = color });
    }

    // ---------- camera ----------

    void SetupCamera()
    {
        cam = Camera.main;
        if (cam == null)
        {
            var go = new GameObject("Main Camera") { tag = "MainCamera" };
            cam = go.AddComponent<Camera>();
        }
        cam.fieldOfView = CamFov;
        cam.nearClipPlane = 0.3f;
        cam.farClipPlane = 160f;
        cam.allowHDR = true;
        cam.transform.rotation = Quaternion.identity;
    }

    float HalfWidth => CamDistance * Mathf.Tan(CamFov * 0.5f * Mathf.Deg2Rad) * cam.aspect;

    float MinCamX => HalfWidth - 1.5f;
    float MaxCamX => Mathf.Max(MinCamX, stage.Width + 2f - HalfWidth);

    void LateUpdate()
    {
        if (cam == null || Player == null || Time.deltaTime <= 0f) return;

        var p = Player.transform.position;
        float targetX = Mathf.Clamp(p.x + Player.Facing * 2.5f, MinCamX, MaxCamX);
        float targetY = CamTargetY(p.y);

        camX = Mathf.SmoothDamp(camX, targetX, ref camVelX, 0.25f);
        camY = Mathf.SmoothDamp(camY, targetY, ref camVelY, 0.35f);
        var camPos = new Vector3(camX, camY, -CamDistance);
        if (Time.unscaledTime < shakeEnd)
        {
            float k = (shakeEnd - Time.unscaledTime) / shakeDuration;
            var o = Random.insideUnitCircle * (shakeMagnitude * k);
            camPos += new Vector3(o.x, o.y, 0f);
        }
        cam.transform.position = camPos;
        cam.transform.rotation = Quaternion.identity;

        UpdateParallax();
    }

    // The camera rests at its lowest height and only rises once the player is well above the screen centre,
    // so a jump carries the character into the upper half of the view instead of dragging the camera up with it.
    static float CamTargetY(float playerY) => Mathf.Clamp(playerY - 1.5f, MinCamY, MaxCamY);

    void SnapCamera()
    {
        var p = Player.transform.position;
        camX = Mathf.Clamp(p.x + 2.5f, MinCamX, MaxCamX);
        camY = CamTargetY(p.y);
        camVelX = camVelY = 0f;
        cam.transform.position = new Vector3(camX, camY, -CamDistance);
        UpdateParallax();
    }

    void UpdateParallax()
    {
        foreach (var layer in layers)
        {
            if (layer.Target == null) continue;
            layer.BaseX += layer.Drift * Time.deltaTime;
            var pos = layer.Target.position;
            pos.x = layer.BaseX + camX * layer.Factor;
            layer.Target.position = pos;
        }
    }

    // ---------- building ----------

    void SpawnPlayer()
    {
        var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
        go.name = "Player";
        go.GetComponent<Renderer>().sharedMaterial = Mat(new Color(0.9f, 0.1f, 0.1f));
        go.AddComponent<Rigidbody>();
        Player = go.AddComponent<PlayerController>();
        Visuals.Attach(go, "Player");
    }

    void LoadStage(int index)
    {
        Time.timeScale = 1f;
        stageIndex = index;
        stage = StageData.All[index];
        timeLeft = stage.TimeLimit;
        introTimer = 2.2f;
        fadeAlpha = 1f;
        popups.Clear();
        layers.Clear();

        if (root != null)
        {
            root.gameObject.SetActive(false);
            Destroy(root.gameObject);
        }
        root = new GameObject("Stage " + stage.Name).transform;

        BuildGround();
        BuildMap();
        BuildScenery();

        Atmosphere.Apply(cam, stage.Name, Player.transform);
        BuildAmbientParticles();

        Player.Hidden = false;
        Player.ResetTo(SpawnPlayer_Point());
        Player.SetFrozen(false);
        SnapCamera();
    }

    static Vector3 SpawnPlayer_Point() => SpawnPoint;

    void BuildAmbientParticles()
    {
        if (ambient != null) Destroy(ambient.gameObject);
        var kind = stage.Lava ? Fx.AmbientKind.Embers : stage.Outdoor ? Fx.AmbientKind.Pollen : Fx.AmbientKind.Spores;
        ambient = Fx.Ambient(cam.transform, kind);
    }

    void BuildGround()
    {
        var groundMat = Mat(stage.Ground);
        var lavaMat = Mat(new Color(1f, 0.35f, 0f));
        int end = stage.Width + 3;
        int segmentStart = int.MinValue;

        for (int x = -6; x <= end + 1; x++)
        {
            bool solid = x <= end && !InPit(x);

            // One collider per continuous stretch of ground. Per-block colliders leave seams that
            // make walkers turn around on flat ground.
            if (solid && segmentStart == int.MinValue) segmentStart = x;
            if (!solid && segmentStart != int.MinValue)
            {
                AddGroundCollider(segmentStart, x - 1);
                segmentStart = int.MinValue;
            }

            if (x > end) break;
            if (!solid)
            {
                if (stage.Lava)
                {
                    // The glowing surface sits just under the floor line so the pit reads as lava, not a void.
                    var lava = Block("Lava", new Vector3(x, -0.3f, 0), new Vector3(1f, 0.8f, 1f), lavaMat, "Lava");
                    lava.GetComponent<Collider>().isTrigger = true;
                    lava.AddComponent<Hazard>().instantKill = true;
                }
                continue;
            }
            Destroy(Block("Ground", new Vector3(x, 0, 0), Vector3.one, groundMat, "Ground").GetComponent<Collider>());
            Destroy(Block("Ground", new Vector3(x, -1, 0), Vector3.one, groundMat, "Ground").GetComponent<Collider>());
        }

        // Lava pits glow and throw embers.
        if (stage.Lava)
        {
            foreach (var pit in stage.Pits)
            {
                float width = pit[1] - pit[0] + 1f;
                float cx = (pit[0] + pit[1]) * 0.5f;
                AddLight(new Vector3(cx, 1.4f, -1.2f), new Color(1f, 0.45f, 0.12f), 7f, 9f, true, 0.25f);
                Fx.LavaEmbers(root, new Vector3(cx, -0.5f, 0f), width);
            }
        }

        // Invisible wall so the player cannot walk off the left edge.
        var wall = new GameObject("LeftWall");
        wall.transform.SetParent(root, false);
        wall.transform.position = new Vector3(-0.5f, 6f, 0f);
        wall.AddComponent<BoxCollider>().size = new Vector3(1f, 20f, 2f);
    }

    void AddGroundCollider(int fromX, int toX)
    {
        var go = new GameObject("GroundCollider");
        go.transform.SetParent(root, false);
        go.transform.position = new Vector3((fromX + toX) * 0.5f, -0.5f, 0f);
        go.AddComponent<BoxCollider>().size = new Vector3(toX - fromX + 1, 2f, 1f);
    }

    void BuildMap()
    {
        var map = stage.Map;
        int rows = map.Length;
        var solidMat = Mat(stage.Ground);
        var brickMat = Mat(new Color(0.8f, 0.4f, 0.2f));
        var questionMat = Mat(new Color(1f, 0.8f, 0.1f));
        var pipeMat = Mat(new Color(0.1f, 0.65f, 0.2f));

        for (int i = 0; i < rows; i++)
        {
            int y = rows - i;
            string row = map[i];
            for (int x = 0; x < row.Length; x++)
            {
                char c = row[x];
                var pos = new Vector3(x, y, 0);
                switch (c)
                {
                    case '#':
                        Block("Solid", pos, Vector3.one, solidMat, "Ground");
                        break;
                    case 'B':
                        Block("Brick", pos, Vector3.one, brickMat, "Brick").AddComponent<BrickBlock>();
                        break;
                    case '?':
                    case 'M':
                        var q = Block("QuestionBlock", pos, Vector3.one, questionMat, "QuestionBlock").AddComponent<QuestionBlock>();
                        q.content = c == 'M' ? QuestionBlock.Content.Mushroom : QuestionBlock.Content.Coin;
                        break;
                    case 'P':
                        // One pipe object per column run, built from its top cell.
                        if (i > 0 && x < map[i - 1].Length && map[i - 1][x] == 'P') break;
                        int h = 1;
                        while (i + h < rows && x < map[i + h].Length && map[i + h][x] == 'P') h++;
                        var pipe = Block("Pipe", pos + Vector3.down * ((h - 1) * 0.5f), new Vector3(1f, h, 1f), pipeMat, null);
                        Visuals.Attach(pipe, "Pipe");
                        break;
                    case 'H':
                        MakePiranha(pos);
                        break;
                    case 'C':
                        MakeCoin(pos);
                        break;
                    case 'G':
                        MakeWalker<Goomba>("Goomba", pos, new Color(0.45f, 0.25f, 0.1f));
                        break;
                    case 'K':
                        MakeWalker<Koopa>("Koopa", pos, new Color(0.2f, 0.7f, 0.25f));
                        break;
                    case 'W':
                        MakeBoss(pos);
                        break;
                    case 'X':
                        MakeFireBar(pos);
                        break;
                    case '=':
                    case '^':
                        if (x > 0 && row[x - 1] == c) break; // already built as part of a run
                        int n = 1;
                        while (x + n < row.Length && row[x + n] == c) n++;
                        MakePlatform(new Vector3(x + (n - 1) * 0.5f, y, 0), n, c == '=');
                        break;
                    case 'F':
                        // The whole pole is built from its topmost cell.
                        bool top = i == 0 || x >= map[i - 1].Length || map[i - 1][x] != 'F';
                        if (top) MakePole(pos);
                        break;
                }
            }
        }
    }

    // ---------- scenery ----------

    void BuildScenery()
    {
        var rnd = new System.Random(stageIndex * 7919 + 13);
        if (stage.Outdoor) OutdoorScenery(rnd, stage.Name == "1-3");
        else if (stage.Lava) CastleScenery(rnd);
        else CaveScenery(rnd);
    }

    float R(System.Random rnd, float min, float max) => min + (float)rnd.NextDouble() * (max - min);

    // World height at depth z where a layer's top appears `up` units above the ground line on screen,
    // for the lowest camera position (perspective: farther things shrink toward the camera's eye line).
    static float HorizonY(float z, float up)
    {
        float groundTan = (0.5f - MinCamY) / CamDistance;
        return MinCamY + (groundTan + up / CamDistance) * (z + CamDistance);
    }

    void OutdoorScenery(System.Random rnd, bool sky)
    {
        float w = stage.Width;
        var hillMat = Mat(new Color(0.25f, 0.6f, 0.25f));
        var farHillMat = Mat(new Color(0.42f, 0.66f, 0.62f));
        var farthestMat = Mat(new Color(0.52f, 0.7f, 0.82f));
        var cloudMat = Mat(Color.white);
        var bushMat = Mat(new Color(0.2f, 0.75f, 0.3f));

        // Distant layers sit far behind the action; parallax makes them drift slower than the camera.
        // HorizonY places a layer so its top shows `up` units above the ground line on screen.
        // (The sky stage floats above the clouds, so it gets no hills.)
        if (!sky)
        {
            for (float x = -30f; x < w + 60f; x += 40f)
                Decor("Hill", PrimitiveType.Sphere, new Vector3(x + R(rnd, -4, 4), HorizonY(46f, 3.2f) - 5.5f, 46f), new Vector3(46f, 11f, 6f), farthestMat, 0.88f);
            for (float x = -20f; x < w + 50f; x += 28f)
                Decor("Hill", PrimitiveType.Sphere, new Vector3(x + R(rnd, -3, 3), HorizonY(26f, R(rnd, 1.6f, 2.3f)) - 3f, 26f), new Vector3(26f, 6f, 5f), farHillMat, 0.72f);
        }

        // Clouds in two depth layers, drifting.
        for (float x = -30f; x < w + 60f; x += 24f)
            Decor("Cloud", PrimitiveType.Sphere, new Vector3(x + R(rnd, -4, 4), R(rnd, 13.5f, 16.5f), 30f), new Vector3(11f, 3.8f, 3f), cloudMat, 0.82f, 0.2f);
        for (float x = -20f; x < w + 40f; x += 17f)
            Decor("Cloud", PrimitiveType.Sphere, new Vector3(x + R(rnd, -3, 3), R(rnd, 9.5f, 12f), 15f), new Vector3(6f, 2.1f, 2f), cloudMat, 0.55f, 0.35f);

        if (sky)
        {
            // A sea of clouds far below the islands.
            for (float x = -30f; x < w + 60f; x += 9f)
                Decor("Cloud", PrimitiveType.Sphere,
                    new Vector3(x + R(rnd, -3, 3), R(rnd, -6.8f, -3.6f), R(rnd, 7f, 20f)),
                    new Vector3(R(rnd, 12f, 20f), R(rnd, 4f, 6f), 3f), cloudMat, R(rnd, 0.2f, 0.5f), R(rnd, 0.05f, 0.3f));
        }

        // Near hills and bushes right behind the playfield.
        for (float x = 0f; x < w; x += 16f)
        {
            if (!sky) Decor("Hill", PrimitiveType.Sphere, new Vector3(x + 3, 0.5f, 4f), new Vector3(6f, 3.2f, 2f), hillMat);
            Decor("Bush", PrimitiveType.Sphere, new Vector3(x + 10, 0.7f, 1.2f), new Vector3(2.5f, 1f, 1f), bushMat);
        }

        // Flowers and a few extra small bushes along the ground, behind the playfield.
        var flowerColors = new[]
        {
            new Color(1f, 0.35f, 0.4f), new Color(1f, 0.85f, 0.25f), new Color(0.95f, 0.95f, 1f),
            new Color(0.75f, 0.45f, 1f), new Color(1f, 0.6f, 0.2f),
        };
        for (float x = 2f; x < w; x += R(rnd, 1.3f, 3.0f))
        {
            int cell = Mathf.RoundToInt(x);
            if (InPit(cell) || InPit(cell - 1) || InPit(cell + 1)) continue;
            Flower(new Vector3(x, 0.5f, R(rnd, 0.6f, 1.0f)), flowerColors[rnd.Next(flowerColors.Length)], R(rnd, 0.8f, 1.3f));
        }
        for (float x = 5f; x < w; x += R(rnd, 6f, 10f))
        {
            int cell = Mathf.RoundToInt(x);
            if (InPit(cell) || InPit(cell - 1) || InPit(cell + 1)) continue;
            Decor("Bush", PrimitiveType.Sphere, new Vector3(x, 0.62f, R(rnd, 0.9f, 1.6f)), new Vector3(R(rnd, 1.2f, 1.9f), 0.8f, 0.8f), bushMat);
        }

        // A waving start flag behind the spawn point (the generated Flag model).
        if (Visuals.Has("Flag"))
            Decor("Flag", PrimitiveType.Cube, new Vector3(0.7f, 1.9f, 1.8f), new Vector3(1.7f, 2.8f, 0.6f), Mat(new Color(0.1f, 0.7f, 0.2f)), 0f, 0f, true);
    }

    // A small flower made of primitives: stem, round petals, yellow centre.
    void Flower(Vector3 basePos, Color petal, float s)
    {
        GameObject Part(PrimitiveType shape, Vector3 pos, Vector3 scale, Color color)
        {
            var go = GameObject.CreatePrimitive(shape);
            go.name = "Flower";
            Destroy(go.GetComponent<Collider>());
            go.transform.SetParent(root, false);
            go.transform.position = pos;
            go.transform.localScale = scale;
            var r = go.GetComponent<Renderer>();
            r.sharedMaterial = Mat(color);
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return go;
        }

        Part(PrimitiveType.Cylinder, basePos + Vector3.up * (0.15f * s), new Vector3(0.035f, 0.15f, 0.035f) * s, new Color(0.2f, 0.55f, 0.2f));
        Part(PrimitiveType.Sphere, basePos + Vector3.up * (0.32f * s), new Vector3(0.2f, 0.12f, 0.2f) * s, petal);
        Part(PrimitiveType.Sphere, basePos + Vector3.up * (0.35f * s) + Vector3.back * (0.02f * s), Vector3.one * (0.08f * s), new Color(1f, 0.85f, 0.2f));
    }

    void CaveScenery(System.Random rnd)
    {
        float w = stage.Width;
        var rockMat = Mat(new Color(0.14f, 0.17f, 0.27f));
        rockMat.SetFloat("_Cull", 0f);
        // Flat, unlit silhouettes. The material comes from Resources so its shader is included in builds.
        var unlit = Resources.Load<Material>("Atmosphere/Unlit");
        var farRockMat = unlit != null ? new Material(unlit) : new Material(Shader.Find("Universal Render Pipeline/Unlit"));
        farRockMat.SetColor("_BaseColor", new Color(0.03f, 0.045f, 0.10f));

        // Rounded dark rock masses far behind give the cave depth.
        for (float x = -20f; x < w + 40f; x += 10f)
        {
            float height = R(rnd, 5f, 10f);
            Decor("Rock", PrimitiveType.Sphere, new Vector3(x + R(rnd, -2, 2), -2f + height * 0.2f, R(rnd, 20f, 26f)),
                new Vector3(R(rnd, 10f, 16f), height * 2.4f, 6f), farRockMat, 0.55f, 0f, false);
        }

        // Stalactites from the ceiling, stalagmites from the floor, at several depths.
        for (float x = -2f; x < w + 4f; x += R(rnd, 1.1f, 2.6f))
        {
            float len = R(rnd, 1.2f, 3.4f), r = R(rnd, 0.35f, 0.8f), z = R(rnd, 1.2f, 8f);
            Cone(new Vector3(x, 9.5f - len * 0.5f, z), new Vector3(r, len, r), true, rockMat);
        }
        for (float x = 0f; x < w + 4f; x += R(rnd, 2.2f, 4.2f))
        {
            float len = R(rnd, 0.8f, 2.4f), r = R(rnd, 0.4f, 0.9f), z = R(rnd, 1.6f, 9f);
            Cone(new Vector3(x, 0.5f + len * 0.5f, z), new Vector3(r, len, r), false, rockMat);
        }

        // Glowing crystals light the way.
        if (Visuals.Has("Crystal"))
        {
            var placeholder = Mat(new Color(0.3f, 0.8f, 1f));
            for (float x = 7f; x < w; x += R(rnd, 8f, 12f))
            {
                float height = R(rnd, 1.6f, 2.4f);
                Decor("Crystal", PrimitiveType.Cube, new Vector3(x, 0.5f + height * 0.5f, 1.5f), new Vector3(height * 0.9f, height, 1f), placeholder, 0f, 0f, false);
                AddLight(new Vector3(x, 0.5f + height * 0.6f, 0.6f), new Color(0.35f, 0.75f, 1f), 4.5f, 8f, true, 0.15f);
            }
        }
    }

    void CastleScenery(System.Random rnd)
    {
        float w = stage.Width;
        var wallMat = Mat(new Color(0.16f, 0.08f, 0.09f));
        var pillarMat = Mat(new Color(0.24f, 0.14f, 0.15f));
        var windowMat = Emissive(new Color(0.1f, 0.03f, 0.02f), new Color(1f, 0.5f, 0.15f), 2.4f);

        // A great hall: a dark wall just behind the playfield, with stone buttresses and glowing windows.
        // Anything farther back would be hidden by it, so it is the whole backdrop.
        Decor("Wall", PrimitiveType.Cube, new Vector3(w * 0.5f, 5f, 3.2f), new Vector3(w + 30f, 22f, 1f), wallMat, 0f, 0f, false);

        float spacing = 11f;
        for (float x = 4f; x < w + 6f; x += spacing)
        {
            Decor("Buttress", PrimitiveType.Cube, new Vector3(x, 5f, 2.4f), new Vector3(2.0f, 22f, 1f), pillarMat, 0f, 0f, true);

            // Window between this buttress and the next.
            Decor("Window", PrimitiveType.Cube, new Vector3(x + spacing * 0.5f, 7.2f, 2.6f), new Vector3(2.0f, 5.2f, 0.2f), windowMat, 0f, 0f, false);
        }

        // Torches on the buttresses, lighting the wall and the floor.
        if (Visuals.Has("Torch"))
        {
            var placeholder = Mat(new Color(0.9f, 0.5f, 0.1f));
            for (float x = 4f; x < w; x += spacing)
            {
                Decor("Torch", PrimitiveType.Cube, new Vector3(x, 3.6f, 1.7f), new Vector3(0.6f, 1.7f, 0.4f), placeholder, 0f, 0f, false);
                AddLight(new Vector3(x, 4.3f, 0.9f), new Color(1f, 0.6f, 0.22f), 7f, 10f, true, 0.3f);
            }
        }
    }

    Light AddLight(Vector3 pos, Color color, float intensity, float range, bool flicker, float flickerAmount = 0.2f)
    {
        var go = new GameObject("Light");
        go.transform.SetParent(root, false);
        go.transform.position = pos;
        var l = go.AddComponent<Light>();
        l.type = LightType.Point;
        l.color = color;
        l.intensity = intensity;
        l.range = range;
        l.shadows = LightShadows.None;
        if (flicker) go.AddComponent<LightFlicker>().amount = flickerAmount;
        return l;
    }

    static Mesh Cone()
    {
        if (coneMesh != null) return coneMesh;

        const int seg = 10;
        var verts = new List<Vector3> { new Vector3(0f, 0.5f, 0f) };
        for (int i = 0; i < seg; i++)
        {
            float a = i * Mathf.PI * 2f / seg;
            verts.Add(new Vector3(Mathf.Cos(a) * 0.5f, -0.5f, Mathf.Sin(a) * 0.5f));
        }
        var tris = new List<int>();
        for (int i = 0; i < seg; i++)
        {
            int a = 1 + i, b = 1 + (i + 1) % seg;
            tris.AddRange(new[] { 0, b, a });
        }
        coneMesh = new Mesh { name = "Cone" };
        coneMesh.SetVertices(verts);
        coneMesh.SetTriangles(tris, 0);
        coneMesh.RecalculateNormals();
        coneMesh.RecalculateBounds();
        return coneMesh;
    }

    // Stalactite (apex down) or stalagmite (apex up). Material has culling off, so winding does not matter.
    void Cone(Vector3 pos, Vector3 scale, bool hanging, Material mat)
    {
        var go = new GameObject(hanging ? "Stalactite" : "Stalagmite");
        go.transform.SetParent(root, false);
        go.transform.position = pos;
        go.transform.localScale = scale;
        if (hanging) go.transform.rotation = Quaternion.Euler(0f, Random.Range(0f, 360f), 180f);
        go.AddComponent<MeshFilter>().sharedMesh = Cone();
        var r = go.AddComponent<MeshRenderer>();
        r.sharedMaterial = mat;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
    }

    GameObject Block(string name, Vector3 pos, Vector3 scale, Material mat, string modelKey)
    {
        var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
        go.name = name;
        go.transform.SetParent(root, false);
        go.transform.position = pos;
        // Ground blocks have no collider of their own (see AddGroundCollider), so they can fill the whole cell
        // and the surface the player stands on is exactly the visible top.
        go.transform.localScale = scale * (name == "Ground" ? 1f : 0.98f);

        // The visible block is a hair smaller than its cell, but the collider fills the whole cell so that
        // neighbouring blocks have no seams between them (seams make a runner catch and bounce).
        var box = go.GetComponent<BoxCollider>();
        if (box != null && name != "Ground") box.size = Vector3.one / 0.98f;
        go.GetComponent<Renderer>().sharedMaterial = mat;

        if (modelKey != null)
        {
            // Caves and the castle use carved stone instead of grass-topped dirt.
            string key = modelKey;
            if (!stage.Outdoor && modelKey == "Ground" && Visuals.Has("StoneBlock")) key = "StoneBlock";

            var model = Visuals.Attach(go, key);
            if (model != null && key == "Ground" && !stage.Outdoor)
                Visuals.Tint(go, Color.Lerp(stage.Ground, Color.white, 0.35f));
        }
        return go;
    }

    // Background prop. `parallax` 0 = fixed in the world; larger = follows the camera (looks farther away).
    GameObject Decor(string key, PrimitiveType shape, Vector3 pos, Vector3 scale, Material mat,
        float parallax = 0f, float drift = 0f, bool castShadow = false)
    {
        var go = GameObject.CreatePrimitive(shape);
        go.name = key;
        Destroy(go.GetComponent<Collider>());
        go.transform.SetParent(root, false);
        go.transform.position = pos;
        go.transform.localScale = scale;
        go.GetComponent<Renderer>().sharedMaterial = mat;
        Visuals.Attach(go, key);

        foreach (var r in go.GetComponentsInChildren<Renderer>())
            r.shadowCastingMode = castShadow ? UnityEngine.Rendering.ShadowCastingMode.On : UnityEngine.Rendering.ShadowCastingMode.Off;

        if (parallax != 0f || drift != 0f)
            layers.Add(new ParallaxLayer { Target = go.transform, BaseX = pos.x - 0f, Factor = parallax, Drift = drift });
        return go;
    }

    // Unscaled root with the placeholder disc as a child, so a model can sit under the root without being squashed.
    GameObject CoinVisual(Vector3 pos)
    {
        var go = new GameObject("Coin");
        go.transform.SetParent(root, false);
        go.transform.position = pos;

        var disc = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        disc.name = "CoinPlaceholder";
        Destroy(disc.GetComponent<Collider>());
        disc.transform.SetParent(go.transform, false);
        disc.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
        disc.transform.localScale = new Vector3(0.6f, 0.05f, 0.6f);
        disc.GetComponent<Renderer>().sharedMaterial = Mat(new Color(1f, 0.85f, 0f));
        Visuals.Attach(go, "Coin");
        return go;
    }

    void MakeCoin(Vector3 pos)
    {
        var go = CoinVisual(pos);
        var trigger = go.AddComponent<BoxCollider>();
        trigger.isTrigger = true;
        trigger.size = new Vector3(0.8f, 0.8f, 1f);
        go.AddComponent<Coin>();
    }

    T MakeWalker<T>(string key, Vector3 pos, Color color) where T : WalkingEnemy
    {
        var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
        go.name = key;
        go.transform.SetParent(root, false);
        go.transform.position = pos;
        go.transform.localScale = Vector3.one * 0.9f;
        go.GetComponent<Renderer>().sharedMaterial = Mat(color);
        go.AddComponent<Rigidbody>();
        var enemy = go.AddComponent<T>();
        Visuals.Attach(go, key);
        return enemy;
    }

    void MakePiranha(Vector3 pos)
    {
        var go = GameObject.CreatePrimitive(PrimitiveType.Capsule);
        go.name = "Piranha";
        go.transform.SetParent(root, false);
        go.transform.position = pos + Vector3.down * 0.05f;
        go.transform.localScale = new Vector3(0.7f, 0.45f, 0.7f);
        go.GetComponent<Renderer>().sharedMaterial = Mat(new Color(0.85f, 0.1f, 0.3f));
        go.GetComponent<Collider>().isTrigger = true;
        var rb = go.AddComponent<Rigidbody>();
        rb.isKinematic = true;
        go.AddComponent<PiranhaPlant>();
        Visuals.Attach(go, "Piranha");
    }

    void MakeBoss(Vector3 pos)
    {
        var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
        go.name = "Boss";
        go.transform.SetParent(root, false);
        go.transform.position = pos + new Vector3(0.4f, 0.4f, 0f);
        go.transform.localScale = Vector3.one * 1.8f;
        go.GetComponent<Renderer>().sharedMaterial = Mat(new Color(0.3f, 0.5f, 0.15f));
        go.AddComponent<Rigidbody>();
        go.AddComponent<Boss>();
        Visuals.Attach(go, "Boss");
    }

    void MakeFireBar(Vector3 pos)
    {
        Block("FireBarPivot", pos, Vector3.one, Mat(stage.Ground), "Ground");

        var arm = new GameObject("FireBar");
        arm.transform.SetParent(root, false);
        arm.transform.position = pos;
        var rb = arm.AddComponent<Rigidbody>();
        rb.isKinematic = true;
        arm.AddComponent<FireBar>();

        var fireMat = Mat(new Color(1f, 0.5f, 0.05f));
        for (int i = 1; i <= 5; i++)
        {
            var ball = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            ball.name = "Fireball";
            ball.transform.SetParent(arm.transform, false);
            ball.transform.localPosition = new Vector3(i * 0.5f, 0f, 0f);
            ball.transform.localScale = Vector3.one * 0.4f;
            ball.GetComponent<Renderer>().sharedMaterial = fireMat;
            ball.GetComponent<Collider>().isTrigger = true;
            ball.AddComponent<Hazard>();
            Visuals.Attach(ball, "Fireball");

            // A little light on every other fireball makes the bar glow against the dark.
            if (i % 2 == 1)
            {
                var l = new GameObject("FireLight").AddComponent<Light>();
                l.transform.SetParent(ball.transform, false);
                l.type = LightType.Point;
                l.color = new Color(1f, 0.55f, 0.15f);
                l.intensity = 2.5f;
                l.range = 4f;
                l.shadows = LightShadows.None;
            }
        }
    }

    void MakePlatform(Vector3 center, int width, bool horizontal)
    {
        var go = Block("Platform", center, new Vector3(width, 0.4f, 1f), Mat(new Color(0.85f, 0.6f, 0.3f)), "Platform");
        go.transform.localScale = new Vector3(width, 0.4f, 1f);
        go.transform.position = center + Vector3.up * 0.3f;
        var mp = go.AddComponent<MovingPlatform>();
        mp.axis = horizontal ? Vector3.right : Vector3.up;
        mp.distance = horizontal ? 3f : 2f;
    }

    // pos is the topmost pole cell; the pole runs from the ground (y 0.5) to the top of that cell.
    void MakePole(Vector3 pos)
    {
        goalTop = pos + Vector3.up * 0.8f;
        float height = pos.y;
        var poleRoot = new GameObject("FlagPole");
        poleRoot.transform.SetParent(root, false);
        poleRoot.transform.position = new Vector3(pos.x, 0.5f + height * 0.5f, 0f);

        var stick = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        stick.name = "PolePlaceholder";
        Destroy(stick.GetComponent<Collider>());
        stick.transform.SetParent(poleRoot.transform, false);
        stick.transform.localScale = new Vector3(0.15f, height * 0.5f, 0.15f);
        stick.GetComponent<Renderer>().sharedMaterial = Mat(new Color(0.9f, 0.9f, 0.9f));

        var ball = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        ball.name = "PoleTop";
        Destroy(ball.GetComponent<Collider>());
        ball.transform.SetParent(poleRoot.transform, false);
        ball.transform.position = pos + Vector3.up * 0.6f;
        ball.transform.localScale = Vector3.one * 0.35f;
        ball.GetComponent<Renderer>().sharedMaterial = Mat(new Color(0.2f, 0.8f, 0.2f));
        Visuals.Attach(poleRoot, "FlagPole");

        // A large waving pennant, so the goal is easy to spot from far away.
        ClothFlag.Create(root, pos + new Vector3(-0.1f, 0.36f, 0.05f), 1.9f, 1.25f);

        // Goal trigger covers the whole pole down to the ground.
        var goal = new GameObject("Goal");
        goal.transform.SetParent(root, false);
        goal.transform.position = new Vector3(pos.x, (pos.y + 0.5f) * 0.5f, 0f);
        var box = goal.AddComponent<BoxCollider>();
        box.isTrigger = true;
        box.size = new Vector3(1.2f, pos.y + 0.5f, 1.2f);
        goal.AddComponent<Coin>().isGoal = true;
    }

    bool InPit(int x)
    {
        foreach (var r in stage.Pits)
            if (x >= r[0] && x <= r[1]) return true;
        return false;
    }

    Material Mat(Color c)
    {
        if (materials.TryGetValue(c, out var m)) return m;
        var shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
        m = new Material(shader) { color = c };
        materials[c] = m;
        return m;
    }

    Material Emissive(Color baseColor, Color emission, float intensity)
    {
        var m = new Material(Shader.Find("Universal Render Pipeline/Lit"));
        m.SetColor("_BaseColor", baseColor);
        m.EnableKeyword("_EMISSION");
        m.SetColor("_EmissionColor", emission * intensity);
        m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
        return m;
    }

    // ---------- HUD ----------

    void OnGUI()
    {
        float u = Hud.U;
        float W = Screen.width, H = Screen.height;

        if (state != State.Title) DrawHud(u, W, H);

        // Score popups
        if (cam != null)
        {
            foreach (var p in popups)
            {
                var sp = cam.WorldToScreenPoint(p.Position);
                if (sp.z <= 0f) continue;
                float a = 1f - Mathf.Clamp01((p.Age - 0.5f) / 0.4f);
                Hud.Text(new Rect(sp.x - 80 * u, H - sp.y - 14 * u, 160 * u, 28 * u), p.Text, 20 * u, p.Color, TextAnchor.MiddleCenter, a);
            }
        }

        DrawState(u, W, H);

        if (fadeAlpha > 0.001f) Hud.Band(new Rect(0, 0, W, H), Color.black, fadeAlpha);
    }

    void DrawHud(float u, float W, float H)
    {
        if (stage == null) return;

        float barH = 64 * u;
        Hud.Gradient(new Rect(0, 0, W, barH), 0.85f);

        float cap = 12 * u, val = 28 * u, y = 8 * u;
        var capColor = Hud.Gold;

        // SCORE (swells and warms to gold when it changes)
        float x = 26 * u;
        Hud.Text(new Rect(x, y, 200 * u, 20 * u), "SCORE", cap, capColor);
        Hud.Text(new Rect(x, y + 14 * u - 3 * u * scorePop, 240 * u, 40 * u), Score.ToString("000000"),
            val * (1f + 0.22f * scorePop), Color.Lerp(Color.white, Hud.Gold, scorePop));

        // COINS
        x = 0.27f * W;
        float ci = 26 * u * (1f + 0.3f * coinPop);
        Hud.Coin(new Rect(x + 13 * u - ci * 0.5f, y + 33 * u - ci * 0.5f, ci, ci));
        Hud.Text(new Rect(x + 34 * u, y + 14 * u - 3 * u * coinPop, 120 * u, 40 * u), "×" + Coins.ToString("00"),
            val * (1f + 0.22f * coinPop), Color.Lerp(Color.white, Hud.Gold, coinPop));

        // WORLD
        Hud.Text(new Rect(W * 0.5f - 100 * u, y, 200 * u, 20 * u), "WORLD", cap, capColor, TextAnchor.UpperCenter);
        Hud.Text(new Rect(W * 0.5f - 100 * u, y + 14 * u, 200 * u, 40 * u), stage.Name, val, Color.white, TextAnchor.UpperCenter);

        // Stage progress: a thin bar under the world label with a coin marker.
        if (Player != null)
        {
            float prog = Mathf.Clamp01(Player.transform.position.x / Mathf.Max(1f, stage.Width - 4f));
            float bw = 170 * u, bh = 4 * u, bx = W * 0.5f - bw * 0.5f, by = 57 * u;
            Hud.Band(new Rect(bx, by, bw, bh), Color.black, 0.55f);
            Hud.Band(new Rect(bx, by, bw * prog, bh), Hud.Gold, 0.95f);
            Hud.Coin(new Rect(bx + bw * prog - 7 * u, by + bh * 0.5f - 7 * u, 14 * u, 14 * u));
        }

        // TIME
        int t = Mathf.CeilToInt(timeLeft);
        bool low = t <= 60 && state == State.Playing;
        var timeColor = low ? Color.Lerp(Color.white, new Color(1f, 0.3f, 0.25f), 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * 8f)) : Color.white;
        x = 0.7f * W;
        Hud.Text(new Rect(x - 40 * u, y, 140 * u, 20 * u), "TIME", cap, capColor, TextAnchor.UpperCenter);
        Hud.Text(new Rect(x - 40 * u, y + 14 * u, 140 * u, 40 * u), t.ToString("000"), val, timeColor, TextAnchor.UpperCenter);

        // LIVES
        x = W - 26 * u;
        Hud.Text(new Rect(x - 100 * u, y, 100 * u, 20 * u), "LIVES", cap, capColor, TextAnchor.UpperRight);
        Hud.Text(new Rect(x - 100 * u, y + 14 * u, 100 * u, 40 * u), "×" + Lives, val, Color.white, TextAnchor.UpperRight);
        float hs = 26 * u * (1f + 0.45f * lifePop);
        Hud.Heart(new Rect(x - 100 * u - 19 * u - hs * 0.5f, y + 33 * u - hs * 0.5f, hs, hs));
    }

    void DrawState(float u, float W, float H)
    {
        float cx = W * 0.5f;
        float pulse = 0.65f + 0.35f * Mathf.Sin(Time.unscaledTime * 4f);

        switch (state)
        {
            case State.Title:
            {
                Hud.Dim(0.62f, new Color(0.02f, 0.04f, 0.1f));
                Hud.Text(new Rect(0, H * 0.22f, W, 100 * u), "UNTITLED", 78 * u, Hud.Gold, TextAnchor.MiddleCenter);
                Hud.Text(new Rect(0, H * 0.22f + 74 * u, W, 80 * u), "PLATFORMER", 52 * u, Color.white, TextAnchor.MiddleCenter);

                // Coin emblems on both sides of the logo, bobbing, and a gold rule underneath.
                float bob = Mathf.Sin(Time.unscaledTime * 2.4f) * 5 * u;
                Hud.Coin(new Rect(cx - 300 * u, H * 0.22f + 28 * u + bob, 56 * u, 56 * u));
                Hud.Coin(new Rect(cx + 244 * u, H * 0.22f + 28 * u - bob, 56 * u, 56 * u));
                Hud.Band(new Rect(cx - 190 * u, H * 0.22f + 150 * u, 380 * u, 3 * u), Hud.Gold, 0.85f);
                Hud.Text(new Rect(0, H * 0.62f, W, 40 * u), "PRESS ENTER", 28 * u, Color.white, TextAnchor.MiddleCenter, pulse);
                Hud.Text(new Rect(0, H * 0.62f + 46 * u, W, 30 * u),
                    "Move  A / D, arrows, stick      Jump  Space / W / ↑, A button      Pause  Esc / P, Start",
                    14 * u, new Color(0.85f, 0.9f, 1f), TextAnchor.MiddleCenter);
                break;
            }

            case State.Playing:
                if (introTimer > 0f)
                {
                    float life = 2.2f - introTimer;
                    float a = Mathf.Clamp01(Mathf.Min(life / 0.3f, introTimer / 0.5f));
                    Hud.Band(new Rect(0, H * 0.34f, W, 120 * u), Color.black, 0.45f * a);
                    Hud.Text(new Rect(0, H * 0.34f + 10 * u, W, 64 * u), "WORLD " + stage.Name, 56 * u, Color.white, TextAnchor.MiddleCenter, a);
                    Hud.Text(new Rect(0, H * 0.34f + 74 * u, W, 36 * u), stage.Title, 26 * u, Hud.Gold, TextAnchor.MiddleCenter, a);
                }
                break;

            case State.Paused:
            {
                Hud.Dim(0.55f, new Color(0f, 0f, 0.04f));
                var panel = new Rect(cx - 190 * u, H * 0.5f - 160 * u, 380 * u, 320 * u);
                Hud.Panel(panel);
                Hud.Text(new Rect(panel.x, panel.y + 18 * u, panel.width, 60 * u), "PAUSED", 46 * u, Hud.Gold, TextAnchor.MiddleCenter);
                float bx = panel.x + 40 * u, bw = panel.width - 80 * u, bh = 46 * u, by = panel.y + 100 * u;
                if (Hud.Button(new Rect(bx, by, bw, bh), "Resume   (Esc)", Mathf.RoundToInt(20 * u))) SetPaused(false);
                if (Hud.Button(new Rect(bx, by + 58 * u, bw, bh), "Restart stage   (R)", Mathf.RoundToInt(20 * u))) RestartStage();
                if (Hud.Button(new Rect(bx, by + 116 * u, bw, bh), "Quit   (Q)", Mathf.RoundToInt(20 * u))) Quit();
                break;
            }

            case State.Dying:
                Hud.Text(new Rect(0, H * 0.4f, W, 70 * u), "MISS", 56 * u, new Color(1f, 0.4f, 0.35f), TextAnchor.MiddleCenter);
                break;

            case State.StageClear:
                Hud.Band(new Rect(0, H * 0.3f, W, 150 * u), Color.black, 0.45f);
                Hud.Text(new Rect(0, H * 0.3f + 12 * u, W, 70 * u), "COURSE CLEAR!", 62 * u, Hud.Gold, TextAnchor.MiddleCenter);
                Hud.Text(new Rect(0, H * 0.3f + 90 * u, W, 40 * u), "Time bonus  +" + lastTimeBonus, 26 * u, Color.white, TextAnchor.MiddleCenter);
                break;

            case State.GameOver:
                Hud.Dim(0.55f, new Color(0.12f, 0f, 0f));
                Hud.Text(new Rect(0, H * 0.32f, W, 100 * u), "GAME OVER", 78 * u, new Color(1f, 0.35f, 0.3f), TextAnchor.MiddleCenter);
                Hud.Text(new Rect(0, H * 0.32f + 96 * u, W, 34 * u), "Score  " + Score.ToString("000000"), 26 * u, Color.white, TextAnchor.MiddleCenter);
                Hud.Text(new Rect(0, H * 0.6f, W, 34 * u), "PRESS R OR ENTER", 24 * u, Color.white, TextAnchor.MiddleCenter, pulse);
                break;

            case State.AllClear:
                Hud.Dim(0.5f, new Color(0.02f, 0.04f, 0.1f));
                Hud.Text(new Rect(0, H * 0.26f, W, 100 * u), "ALL STAGES CLEAR!", 68 * u, Hud.Gold, TextAnchor.MiddleCenter);
                Hud.Text(new Rect(0, H * 0.26f + 90 * u, W, 40 * u), "Final score  " + Score.ToString("000000"), 32 * u, Color.white, TextAnchor.MiddleCenter);
                Hud.Text(new Rect(0, H * 0.62f, W, 34 * u), "PRESS R OR ENTER", 24 * u, Color.white, TextAnchor.MiddleCenter, pulse);
                break;
        }
    }
}
