using System.Collections;
using UnityEngine;

public class EnemyPainResponse : MonoBehaviour
{
    public Animator animator;
    public EnemyHealth health;

    private int painAnimationCount = 3;
    private EnemyReactions reactions;

    void Start()
    {
        animator = GetComponent<Animator>();
        health = GetComponent<EnemyHealth>();
        reactions = GetComponent<EnemyReactions>();
    }

    // Fizik tabanlı tepkiler varsa hazır animasyonlar onların üstüne binmesin
    private bool HasPhysicalReactions => reactions != null && reactions.IsReady;

    public void HandlePain()
    {
        if (HasPhysicalReactions)
            return;

        // Choose a random pain trigger from the list
        int painIndex = Random.Range(0, painAnimationCount);
        animator.SetFloat("PainIndex", painIndex);

        animator.SetTrigger("Hit");
    }

    public void HandleDeath()
    {
        if (HasPhysicalReactions)
            return;

        animator.SetTrigger("Die");
    }
}
