using UnityEngine;

// Turtle enemy. Stomp -> shell. Touch or stomp the shell -> it slides and knocks out other enemies.
public class Koopa : WalkingEnemy
{
    enum State { Walk, Shell, Sliding }

    public float shellSpeed = 10f;

    State state = State.Walk;
    float kickGraceUntil;

    protected override float CurrentSpeed =>
        state == State.Walk ? speed : state == State.Sliding ? shellSpeed : 0f;

    public override void OnStomp(PlayerController player)
    {
        if (Dead) return;
        switch (state)
        {
            case State.Walk:
                state = State.Shell;
                MarioGame.Instance.AddScore(100, transform.position);
                Fx.StompPuff(transform.position + Vector3.down * 0.35f);
                MarioGame.Instance.Impact(0.08f, 0.04f);
                var s = transform.localScale;
                transform.localScale = new Vector3(s.x, s.y * 0.6f, s.z);
                transform.position += Vector3.down * (s.y * 0.2f);
                break;
            case State.Sliding:
                state = State.Shell;
                break;
            case State.Shell:
                Kick(player);
                break;
        }
    }

    public override void OnTouch(PlayerController player)
    {
        if (Dead) return;
        if (state == State.Shell)
        {
            Kick(player);
            return;
        }
        if (state == State.Sliding && Time.time < kickGraceUntil) return;
        player.TakeHit();
    }

    void Kick(PlayerController player)
    {
        dir = transform.position.x >= player.transform.position.x ? 1f : -1f;
        state = State.Sliding;
        kickGraceUntil = Time.time + 0.3f;
    }

    protected override void OnCollisionEnter(Collision c)
    {
        if (state == State.Sliding)
        {
            var other = c.collider.GetComponentInParent<Enemy>();
            if (other != null && other != this && !other.Dead)
            {
                other.OnShellHit();
                return;
            }
        }
        base.OnCollisionEnter(c);
    }
}
