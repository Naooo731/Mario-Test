using UnityEngine;

// Base for everything that hurts the player.
public abstract class Enemy : MonoBehaviour
{
    public bool Dead { get; protected set; }

    // Can the player defeat it by landing on it?
    public virtual bool Stompable => true;

    public virtual void OnStomp(PlayerController player) { }

    // Player touched it from the side or below.
    public virtual void OnTouch(PlayerController player)
    {
        player.TakeHit();
    }

    // Hit by a sliding shell.
    public virtual void OnShellHit()
    {
        KnockOut(200);
    }

    // Flip and fall off the screen.
    protected void KnockOut(int score)
    {
        if (Dead) return;
        Dead = true;
        MarioGame.Instance.AddScore(score, transform.position);

        foreach (var c in GetComponentsInChildren<Collider>()) c.enabled = false;
        var rb = GetComponent<Rigidbody>();
        if (rb != null)
        {
            rb.isKinematic = false;
            rb.constraints = RigidbodyConstraints.FreezePositionZ;
            rb.linearVelocity = new Vector3(0f, 6f, 0f);
            rb.angularVelocity = new Vector3(0f, 0f, 8f);
        }
        Destroy(gameObject, 2f);
    }
}

// Walks left/right, turns at walls, stays still until the player gets close.
[RequireComponent(typeof(Rigidbody))]
public abstract class WalkingEnemy : Enemy
{
    public float speed = 2.5f;
    public float wakeDistance = 14f;

    protected Rigidbody rb;
    protected float dir = -1f;
    bool awake;

    public float Facing => dir;

    protected virtual float CurrentSpeed => speed;

    protected virtual void Awake()
    {
        rb = GetComponent<Rigidbody>();
        rb.constraints = RigidbodyConstraints.FreezePositionZ | RigidbodyConstraints.FreezeRotation;
        rb.interpolation = RigidbodyInterpolation.Interpolate;
    }

    protected virtual void FixedUpdate()
    {
        if (Dead) return;

        if (transform.position.y < MarioGame.FallLimitY)
        {
            Destroy(gameObject);
            return;
        }

        if (!awake)
        {
            var game = MarioGame.Instance;
            if (game == null || game.Player == null) return;
            if (Mathf.Abs(game.Player.transform.position.x - transform.position.x) > wakeDistance) return;
            awake = true;
        }

        var v = rb.linearVelocity;
        v.x = dir * CurrentSpeed;
        rb.linearVelocity = v;
    }

    protected virtual void OnCollisionEnter(Collision c)
    {
        if (Dead || c.gameObject.GetComponent<PlayerController>() != null) return;

        foreach (var contact in c.contacts)
        {
            // Turn around only when the hit is on the side we are walking toward.
            bool side = Mathf.Abs(contact.normal.x) > 0.7f;
            bool ahead = (contact.point.x - transform.position.x) * dir > 0f;
            if (side && ahead)
            {
                dir = -dir;
                break;
            }
        }
    }
}
