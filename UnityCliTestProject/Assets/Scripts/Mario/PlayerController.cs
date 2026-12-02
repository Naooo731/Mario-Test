using UnityEngine;

[RequireComponent(typeof(Rigidbody))]
public class PlayerController : MonoBehaviour
{
    public float moveSpeed = 7f;
    public float jumpSpeed = 10f;
    public float stompBounceSpeed = 6f;
    public float invincibleTime = 2f;

    public bool Controllable = true;
    public bool Hidden;     // set while the death burst plays
    public bool IsBig { get; private set; }
    public float Facing { get; private set; } = 1f;

    static readonly Vector3 SmallScale = new Vector3(0.9f, 0.9f, 0.9f);
    static readonly Vector3 BigScale = new Vector3(0.9f, 1.7f, 0.9f);

    Rigidbody rb;
    Collider col;
    float moveInput;
    bool jumpRequested;
    bool jumpHeld;
    bool jumping;
    float lastVy;
    float invincibleUntil;
    bool grounded;
    CharacterFacing facing;
    bool wasGrounded;
    float fallSpeed;
    float nextDust;
    float noClampUntil;
    Animator animator;

    static readonly int SpeedParam = Animator.StringToHash("Speed");
    static readonly int GroundedParam = Animator.StringToHash("Grounded");

    void Awake()
    {
        rb = GetComponent<Rigidbody>();

        // Capsule instead of the primitive's box: a box's flat bottom edge catches on the seams between
        // neighbouring blocks and stalls the run. The rounded bottom rolls over them. Radius and height are
        // in local units, so the object's scale (small/big) sizes it.
        var box = GetComponent<BoxCollider>();
        if (box != null) Destroy(box);
        var capsule = gameObject.AddComponent<CapsuleCollider>();
        capsule.direction = 1;
        capsule.radius = 0.5f;
        capsule.height = 1f;
        capsule.center = Vector3.zero;
        col = capsule;

        // No friction: holding left/right against a wall must not hold the player up on it.
        col.material = new PhysicsMaterial("PlayerNoFriction")
        {
            dynamicFriction = 0f,
            staticFriction = 0f,
            bounciness = 0f,
            frictionCombine = PhysicsMaterialCombine.Minimum,
            bounceCombine = PhysicsMaterialCombine.Minimum,
        };
        rb.constraints = RigidbodyConstraints.FreezePositionZ | RigidbodyConstraints.FreezeRotation;
        rb.interpolation = RigidbodyInterpolation.Interpolate;
        rb.collisionDetectionMode = CollisionDetectionMode.Continuous;
        transform.localScale = SmallScale;
    }

    void Update()
    {
        bool blink = Time.time < invincibleUntil && ((int)(Time.time * 15f)) % 2 == 0;
        Visuals.SetVisible(gameObject, !blink && !Hidden);

        if (facing == null) facing = GetComponentInChildren<CharacterFacing>();

        // Dust kicked up when running on the ground, and a puff on landing.
        if (!rb.isKinematic && Controllable)
        {
            float feetY = col.bounds.min.y;
            var feet = new Vector3(transform.position.x, feetY, transform.position.z);
            if (grounded && Mathf.Abs(rb.linearVelocity.x) > 3.5f && Time.time > nextDust)
            {
                Fx.Dust(feet, Mathf.Sign(rb.linearVelocity.x));
                nextDust = Time.time + 0.12f;
            }
            if (grounded && !wasGrounded && fallSpeed < -4f)
            {
                Fx.Landing(feet);
                if (facing != null) facing.Squash(1.14f, 0.84f, 0.16f);
            }
            if (!grounded) fallSpeed = rb.linearVelocity.y;
        }
        wasGrounded = grounded;

        if (animator == null) animator = GetComponentInChildren<Animator>();
        if (animator != null && animator.runtimeAnimatorController != null)
        {
            animator.SetFloat(SpeedParam, rb.isKinematic ? 0f : Mathf.Abs(rb.linearVelocity.x));
            animator.SetBool(GroundedParam, grounded || rb.isKinematic);
        }

        if (!Controllable)
        {
            moveInput = 0f;
            jumpHeld = false;
            return;
        }

        moveInput = GameInput.Horizontal();
        if (moveInput != 0f) Facing = Mathf.Sign(moveInput);
        if (GameInput.JumpPressed()) jumpRequested = true;
        jumpHeld = GameInput.JumpHeld();
    }

    void FixedUpdate()
    {
        if (rb.isKinematic) return;

        grounded = CheckGround(out Collider ground);

        var v = rb.linearVelocity;
        v.x = Controllable ? moveInput * moveSpeed : 0f;

        // Ride moving platforms.
        if (grounded && ground != null)
        {
            var platform = ground.GetComponent<MovingPlatform>();
            if (platform != null) v.x += platform.Velocity.x;
        }

        // Seams between blocks can nudge the player upward a little. Do not let that turn into hops.
        // Jumps, stomp bounces (noClampUntil) and rising platforms are left alone.
        bool onMovingPlatform = ground != null && ground.GetComponent<MovingPlatform>() != null;
        if (grounded && !onMovingPlatform && Time.time > noClampUntil && v.y > 0f) v.y = 0f;

        if (jumpRequested)
        {
            if (Controllable && grounded)
            {
                v.y = jumpSpeed;
                jumping = true;
                noClampUntil = Time.time + 0.2f;
                if (facing != null) facing.Squash(0.9f, 1.14f, 0.2f);
            }
            jumpRequested = false;
        }

        // Releasing jump early makes a shorter hop.
        if (jumping && !jumpHeld && v.y > 0f)
        {
            v.y *= 0.5f;
            jumping = false;
        }
        if (v.y <= 0f) jumping = false;

        rb.linearVelocity = v;
        lastVy = v.y;
    }

    bool CheckGround(out Collider ground)
    {
        var b = col.bounds;
        float y = b.min.y + 0.05f;
        float inset = b.extents.x * 0.8f;
        const float dist = 0.15f;
        ground = null;

        foreach (float dx in new[] { 0f, -inset, inset })
        {
            if (Physics.Raycast(new Vector3(b.center.x + dx, y, b.center.z), Vector3.down, out var hit, dist,
                    Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
            {
                ground = hit.collider;
                return true;
            }
        }
        return false;
    }

    // ---------- called by the game ----------

    public void TakeHit()
    {
        if (!Controllable || Time.time < invincibleUntil) return;

        if (IsBig)
        {
            SetBig(false);
            invincibleUntil = Time.time + invincibleTime;
        }
        else
        {
            MarioGame.Instance.PlayerDied();
        }
    }

    public void PowerUp()
    {
        if (!IsBig) SetBig(true);
        Fx.PowerUp(transform.position);
        MarioGame.Instance.Impact(0.1f, 0.05f);
        MarioGame.Instance.AddScore(1000, transform.position);
    }

    public void SetBig(bool big)
    {
        float bottom = transform.position.y - transform.localScale.y * 0.5f;
        IsBig = big;
        transform.localScale = big ? BigScale : SmallScale;
        var p = transform.position;
        transform.position = new Vector3(p.x, bottom + transform.localScale.y * 0.5f, p.z);
        Visuals.Refit(gameObject);
    }

    public void SetFrozen(bool frozen)
    {
        Controllable = !frozen;
        if (frozen)
        {
            if (!rb.isKinematic) rb.linearVelocity = Vector3.zero;
            rb.isKinematic = true;
        }
        else
        {
            rb.isKinematic = false;
            rb.linearVelocity = Vector3.zero;
        }
        jumpRequested = false;
        jumping = false;
    }

    public void ResetTo(Vector3 position)
    {
        if (!rb.isKinematic) rb.linearVelocity = Vector3.zero;
        float half = transform.localScale.y * 0.5f;
        transform.position = new Vector3(position.x, position.y - 0.45f + half, position.z);
        rb.position = transform.position;
        invincibleUntil = 0f;
        Facing = 1f;
    }

    void Bounce(float speed)
    {
        var v = rb.linearVelocity;
        rb.linearVelocity = new Vector3(v.x, speed, 0f);
        jumping = false;
        noClampUntil = Time.time + 0.2f;
    }

    // ---------- contacts ----------

    void OnCollisionEnter(Collision c)
    {
        if (!Controllable) return;
        var other = c.collider;

        var mushroom = other.GetComponent<Mushroom>();
        if (mushroom != null)
        {
            mushroom.Collect(this);
            return;
        }

        var enemy = other.GetComponentInParent<Enemy>();
        if (enemy != null)
        {
            if (enemy.Dead) return;
            bool fromAbove = lastVy <= 0.5f && col.bounds.min.y >= other.bounds.center.y - 0.05f;
            if (fromAbove && enemy.Stompable)
            {
                enemy.OnStomp(this);
                Bounce(stompBounceSpeed);
            }
            else
            {
                enemy.OnTouch(this);
            }
            return;
        }

        // Head hit on a block.
        var bumpable = other.GetComponent<IBumpable>();
        if (bumpable != null)
        {
            bool fromBelow = col.bounds.max.y <= other.bounds.min.y + 0.2f;
            bool under = Mathf.Abs(other.bounds.center.x - col.bounds.center.x) < 0.75f;
            if (fromBelow && under) bumpable.Bump(this);
        }
    }

    void OnTriggerEnter(Collider other)
    {
        if (!Controllable) return;

        var hazard = other.GetComponent<Hazard>();
        if (hazard != null)
        {
            if (hazard.instantKill) MarioGame.Instance.PlayerDied();
            else TakeHit();
            return;
        }

        var enemy = other.GetComponentInParent<Enemy>();
        if (enemy != null && !enemy.Dead) enemy.OnTouch(this);
    }
}
