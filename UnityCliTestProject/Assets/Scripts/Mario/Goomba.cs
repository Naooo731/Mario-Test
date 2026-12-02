using UnityEngine;

// Basic walker. Squashed flat when stomped.
public class Goomba : WalkingEnemy
{
    public override void OnStomp(PlayerController player)
    {
        if (Dead) return;
        Dead = true;
        MarioGame.Instance.AddScore(200, transform.position);
        Fx.StompPuff(transform.position + Vector3.down * 0.35f);
        MarioGame.Instance.Impact(0.08f, 0.04f);

        rb.linearVelocity = Vector3.zero;
        rb.isKinematic = true;
        GetComponent<Collider>().enabled = false;

        var s = transform.localScale;
        transform.localScale = new Vector3(s.x, s.y * 0.25f, s.z);
        transform.position += Vector3.down * (s.y * 0.375f);
        Destroy(gameObject, 0.4f);
    }
}
