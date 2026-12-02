using UnityEngine;

// Touching it hurts the player (fire bar) or kills outright (lava).
public class Hazard : MonoBehaviour
{
    public bool instantKill;
}

// Power-up. Rises out of its block, then slides along the ground.
[RequireComponent(typeof(Rigidbody))]
public class Mushroom : MonoBehaviour
{
    public float speed = 2.5f;

    Rigidbody rb;
    Vector3 start;
    float emerge;
    float dir = 1f;

    void Awake()
    {
        rb = GetComponent<Rigidbody>();
        rb.constraints = RigidbodyConstraints.FreezePositionZ | RigidbodyConstraints.FreezeRotation;
        rb.isKinematic = true;
    }

    void Start()
    {
        start = transform.position;
    }

    void FixedUpdate()
    {
        if (emerge < 1f)
        {
            emerge = Mathf.Min(1f, emerge + Time.fixedDeltaTime / 0.6f);
            rb.MovePosition(start + Vector3.up * emerge);
            if (emerge >= 1f) rb.isKinematic = false;
            return;
        }

        if (transform.position.y < MarioGame.FallLimitY)
        {
            Destroy(gameObject);
            return;
        }

        var v = rb.linearVelocity;
        v.x = dir * speed;
        rb.linearVelocity = v;
    }

    void OnCollisionEnter(Collision c)
    {
        if (c.gameObject.GetComponent<PlayerController>() != null) return;
        foreach (var contact in c.contacts)
        {
            bool side = Mathf.Abs(contact.normal.x) > 0.7f;
            bool ahead = (contact.point.x - transform.position.x) * dir > 0f;
            if (side && ahead)
            {
                dir = -dir;
                break;
            }
        }
    }

    public void Collect(PlayerController player)
    {
        if (emerge < 1f) return;
        player.PowerUp();
        Destroy(gameObject);
    }
}

// Kinematic platform that swings back and forth. The player rides along (see PlayerController).
public class MovingPlatform : MonoBehaviour
{
    public Vector3 axis = Vector3.right;
    public float distance = 3f;
    public float period = 4f;

    public Vector3 Velocity { get; private set; }

    Rigidbody rb;
    Vector3 origin;
    float startTime;

    void Start()
    {
        rb = gameObject.AddComponent<Rigidbody>();
        rb.isKinematic = true;
        rb.interpolation = RigidbodyInterpolation.Interpolate;
        origin = transform.position;
        startTime = Time.fixedTime;
    }

    void FixedUpdate()
    {
        if (rb == null) return;
        float t = Time.fixedTime - startTime;
        var target = origin + axis * (Mathf.Sin(t * 2f * Mathf.PI / period) * distance);
        Velocity = (target - rb.position) / Time.fixedDeltaTime;
        rb.MovePosition(target);
    }
}

// Rotating chain of fireballs around a pivot.
public class FireBar : MonoBehaviour
{
    public float degreesPerSecond = 90f;

    void Update()
    {
        transform.Rotate(0f, 0f, degreesPerSecond * Time.deltaTime);
    }
}
