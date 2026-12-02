using UnityEngine;

// Collectible coin, or the goal trigger when isGoal is set.
public class Coin : MonoBehaviour
{
    public bool isGoal;

    void Update()
    {
        if (!isGoal) transform.Rotate(0f, 180f * Time.deltaTime, 0f, Space.World);
    }

    void OnTriggerEnter(Collider other)
    {
        if (other.GetComponent<PlayerController>() == null) return;

        if (isGoal)
        {
            MarioGame.Instance.Goal();
        }
        else
        {
            MarioGame.Instance.AddCoin(transform.position);
            Destroy(gameObject);
        }
    }
}
