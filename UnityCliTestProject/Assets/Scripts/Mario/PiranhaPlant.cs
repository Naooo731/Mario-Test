using UnityEngine;

// Rises out of a pipe and sinks back on a loop. Cannot be stomped.
// Stays hidden while the player stands right next to (or on) its pipe.
public class PiranhaPlant : Enemy
{
    const float Hidden = 1.5f, Rise = 0.5f, Up = 1.5f, Sink = 0.5f;
    const float Cycle = Hidden + Rise + Up + Sink;

    Vector3 upPos, downPos;
    float t;

    public override bool Stompable => false;

    void Start()
    {
        upPos = transform.position;
        downPos = upPos + Vector3.down;
        transform.position = downPos;
    }

    void Update()
    {
        if (Dead) return;

        var game = MarioGame.Instance;
        bool playerNear = game != null && game.Player != null
            && Mathf.Abs(game.Player.transform.position.x - upPos.x) < 1.5f;

        // Do not start rising while the player is close.
        if (t < Hidden && t + Time.deltaTime >= Hidden && playerNear) return;

        t = (t + Time.deltaTime) % Cycle;

        float k;
        if (t < Hidden) k = 0f;
        else if (t < Hidden + Rise) k = (t - Hidden) / Rise;
        else if (t < Hidden + Rise + Up) k = 1f;
        else k = 1f - (t - Hidden - Rise - Up) / Sink;

        transform.position = Vector3.Lerp(downPos, upPos, k);
    }
}
