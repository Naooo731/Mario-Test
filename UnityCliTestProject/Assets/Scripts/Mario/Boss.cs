using UnityEngine;

// Castle boss. Paces near its spawn point and jumps now and then. Takes 3 stomps.
[RequireComponent(typeof(Rigidbody))]
public class Boss : Enemy
{
    public int hp = 3;
    public float speed = 2f;
    public float jumpSpeed = 8f;
    public float leftRange = 4f, rightRange = 2f;

    Rigidbody rb;
    Vector3 home;
    float dir = -1f;
    float nextJump;
    float hurtUntil;
    bool awake;

    public float Facing => dir;

    void Awake()
    {
        rb = GetComponent<Rigidbody>();
        rb.constraints = RigidbodyConstraints.FreezePositionZ | RigidbodyConstraints.FreezeRotation;
        rb.mass = 5f;
    }

    void Start()
    {
        home = transform.position;
        nextJump = Time.time + 2f;
    }

    void Update()
    {
        if (Dead) return;
        bool blink = Time.time < hurtUntil && ((int)(Time.time * 15f)) % 2 == 0;
        Visuals.SetVisible(gameObject, !blink);
    }

    void FixedUpdate()
    {
        if (Dead) return;

        if (transform.position.y < MarioGame.FallLimitY)
        {
            Destroy(gameObject);
            return;
        }

        var game = MarioGame.Instance;
        if (!awake)
        {
            if (game == null || game.Player == null) return;
            if (Mathf.Abs(game.Player.transform.position.x - transform.position.x) > 16f) return;
            awake = true;
        }

        if (transform.position.x < home.x - leftRange) dir = 1f;
        else if (transform.position.x > home.x + rightRange) dir = -1f;

        var v = rb.linearVelocity;
        v.x = dir * speed;
        if (Time.time > nextJump && Mathf.Abs(v.y) < 0.05f)
        {
            v.y = jumpSpeed;
            nextJump = Time.time + Random.Range(1.5f, 3f);
        }
        rb.linearVelocity = v;
    }

    public override void OnStomp(PlayerController player) => Damage();

    public override void OnShellHit() => Damage();

    public override void OnTouch(PlayerController player)
    {
        if (Time.time < hurtUntil) return;
        player.TakeHit();
    }

    void Damage()
    {
        if (Dead || Time.time < hurtUntil) return;
        hp--;
        hurtUntil = Time.time + 1f;
        MarioGame.Instance.Impact(0.25f, 0.08f);
        if (hp <= 0)
        {
            Visuals.SetVisible(gameObject, true);
            KnockOut(5000);
        }
    }
}
