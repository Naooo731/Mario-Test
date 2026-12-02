using System.Collections;
using UnityEngine;

// Something the player can hit from below.
public interface IBumpable
{
    void Bump(PlayerController player);
}

// "?" block: gives a coin or a mushroom once, then becomes an empty block.
public class QuestionBlock : MonoBehaviour, IBumpable
{
    public enum Content { Coin, Mushroom }

    public Content content = Content.Coin;
    bool used;

    public void Bump(PlayerController player)
    {
        if (used) return;
        used = true;

        if (content == Content.Coin)
        {
            MarioGame.Instance.PopCoin(transform.position + Vector3.up * 0.6f);
            MarioGame.Instance.AddCoin(transform.position + Vector3.up);
        }
        else
            MarioGame.Instance.SpawnMushroom(transform.position);

        Visuals.Tint(gameObject, new Color(0.4f, 0.25f, 0.1f));
        Fx.BlockHit(transform.position);
        StartCoroutine(BlockAnim.BumpUp(transform));
    }
}

// Brick: breaks when the player is big, otherwise just bumps.
public class BrickBlock : MonoBehaviour, IBumpable
{
    public void Bump(PlayerController player)
    {
        if (player.IsBig)
        {
            MarioGame.Instance.AddScore(50, transform.position);
            Fx.BrickDebris(transform.position, new Color(0.85f, 0.42f, 0.2f));
            MarioGame.Instance.Impact(0.07f, 0.03f);
            gameObject.SetActive(false);
            Destroy(gameObject);
            return;
        }
        StartCoroutine(BlockAnim.BumpUp(transform));
    }
}

static class BlockAnim
{
    public static IEnumerator BumpUp(Transform t)
    {
        Vector3 start = t.position;
        const float duration = 0.15f;
        for (float e = 0f; e < duration; e += Time.deltaTime)
        {
            float k = Mathf.Sin(e / duration * Mathf.PI);
            t.position = start + Vector3.up * (0.25f * k);
            yield return null;
        }
        t.position = start;
    }
}
