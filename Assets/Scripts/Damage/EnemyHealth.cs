using System.Collections;
using UnityEngine;

public class EnemyHealth : MonoBehaviour, IDamageable
{
    public int _MaxHealth = 100;

    [SerializeField]
    private int _Health;
    public int CurrentHealth
    {
        get => _Health;
        set => _Health = value;
    }
    public int MaxHealth
    {
        get => _MaxHealth;
        set => _MaxHealth = value;
    }
    private RagdollEnabler ragdollEnabler;
    private EnemyReactions reactions;

    [SerializeField]
    private float fadeOutDelay = 10f;

    [Tooltip("Üstü aranmayan cesedin en fazla kaldığı süre (saniye)")]
    [SerializeField]
    private float lootTime = 90f;

    [SerializeField]
    private GameObject Icon;

    public event IDamageable.TakeDamageEvent OnTakeDamage;
    public event IDamageable.DeathEvent OnDeath;

    void Start()
    {
        if (ragdollEnabler == null)
        {
            ragdollEnabler = GetComponent<RagdollEnabler>();
        }
        reactions = GetComponent<EnemyReactions>();
    }

    private void OnEnable()
    {
        CurrentHealth = MaxHealth;
    }

    // Arayüzdeki TakeDamage metodunu uyguluyoruz
    public void TakeDamage(int damage, Vector3 hitPoint)
    {
        int damageTaken = Mathf.Clamp(damage, 0, CurrentHealth);
        CurrentHealth -= damageTaken;

        if (damageTaken != 0)
        {
            OnTakeDamage?.Invoke(damageTaken);
            SpawnBloodEffect(hitPoint); // Vurulduğu noktada kan efekti oluştur
        }

        if (CurrentHealth == 0 && damageTaken != 0)
        {
            OnDeath?.Invoke(transform.position);
            if (reactions != null && reactions.IsReady)
            {
                reactions.Kill();
                if (Icon != null)
                    Icon.SetActive(false);
                StartCoroutine(FadeOut());
            }
            else if (ragdollEnabler != null)
            {
                ragdollEnabler.EnableRagdoll();
                if (Icon != null)
                    Icon.SetActive(false);
                StartCoroutine(FadeOut());
            }
        }
    }

    private void SpawnBloodEffect(Vector3 hitPoint)
    {
        // Fizik gövdesi olan düşmanda kanı, merminin yönünü bilen EnemyReactions çıkarır
        if (reactions != null && reactions.IsReady)
            return;
        Vector3 inward = transform.position - hitPoint;
        inward.y = 0f;
        CombatEffects.BloodHit(hitPoint, inward.sqrMagnitude > 0.0001f ? inward : transform.forward, 1f);
    }

    public void IncreaseHealth(float amount)
    {
        int amountInt = Mathf.CeilToInt(amount);
        MaxHealth *= amountInt;
    }

    private IEnumerator FadeOut()
    {
        // Üstünde eşya olan ceset aranana kadar kalır
        CorpseLoot loot = GetComponent<CorpseLoot>();
        float lootUntil = Time.time + lootTime;
        while (loot != null && !loot.IsEmpty && Time.time < lootUntil)
            yield return null;
        yield return new WaitForSeconds(fadeOutDelay);
        if (reactions != null && reactions.IsReady)
        {
            reactions.Freeze();
            // Kancada asılı ceset yerinde kalır; havada aşağı kayması gülünç olurdu
            if (reactions.IsHung)
                yield break;
        }
        else if (ragdollEnabler != null)
        {
            ragdollEnabler.DisableAllRigidbodies();
        }
        float time = 0f;
        while (time < 1f)
        {
            transform.position += Vector3.down * Time.deltaTime;
            time += Time.deltaTime;
            yield return null;
        }
        Destroy(gameObject);
    }
}
