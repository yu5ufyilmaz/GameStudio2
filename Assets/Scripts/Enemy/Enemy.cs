using UnityEngine;

public class Enemy : MonoBehaviour
{
    public EnemyHealth health;
    public EnemyController controller;
    public EnemyPainResponse painResponse;
    private float nextHurtSound;

    void Start()
    {
        if (health == null)
        {
            health = GetComponent<EnemyHealth>();
        }
        if (controller == null)
        {
            controller = GetComponent<EnemyController>();
        }
        if (painResponse == null)
        {
            painResponse = GetComponent<EnemyPainResponse>();
        }
        health.OnDeath += Die;
        health.OnTakeDamage += HitResponse;
    }

    private void HitResponse(int Damage)
    {
        painResponse.HandlePain();
        if (health.CurrentHealth > 0 && Time.time >= nextHurtSound)
        {
            nextHurtSound = Time.time + 0.4f;
            controller.OnHurtSound();
        }
    }

    private void Die(Vector3 Position)
    {
        painResponse.HandleDeath();
        controller.OnDieSound();
        controller.isDie = true;
        controller.CarryLoot();
    }
}
