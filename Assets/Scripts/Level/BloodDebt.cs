using System.Collections.Generic;
using DotGalacticos.Events;
using UnityEngine;

// Kan borcu, bölümün kuralı. Oyuncunun canını azaltan düşman o kanı üstünde taşır: elle öldürülürse hepsini,
// kurşunla öldürülürse bir kısmını geri verir. Bölümde can kutusu yoktur.
// Adı olan düşmanlar (EnemySpawnPoint.Title) oyuncunun eksik can sınırını taşır ve ancak elle bitirilir.
[RequireComponent(typeof(LevelRunner))]
public class BloodDebt : MonoBehaviour
{
    public class Debtor
    {
        public EnemyController Enemy;
        public EnemyReactions Body;
        public EnemyHealth Health;
        public string Title;
        public int Owed;

        public bool IsNamed => !string.IsNullOrEmpty(Title);
    }

    [Tooltip("Oyuncu bölüme bu can sınırıyla başlar")]
    [SerializeField]
    private int StartHealth = 55;

    [Tooltip("Adı olan her düşman can sınırına bunu ekler")]
    [SerializeField]
    private int NamedHealth = 15;

    [Tooltip("Elle öldürülen, borcundan fazla olarak bunu verir")]
    [SerializeField]
    private int HandBonus = 5;

    [Tooltip("Kurşunla öldürülünce borcun geri gelen payı")]
    [Range(0f, 1f)]
    [SerializeField]
    private float GunShare = 0.5f;

    [Tooltip("Yerdeki kan izinin malzemesi")]
    [SerializeField]
    private Material TrailMaterial;

    [Tooltip("Adı olanların hepsi ölünce iz buraya gider")]
    [SerializeField]
    private Transform Exit;

    private readonly List<Debtor> debtors = new List<Debtor>();
    private readonly List<EnemySpawnPoint> named = new List<EnemySpawnPoint>();
    private readonly HashSet<string> paid = new HashSet<string>();
    private readonly HashSet<string> hints = new HashSet<string>();
    private LevelRunner level;
    private BloodDebtHud hud;

    public IReadOnlyList<Debtor> Debtors => debtors;

    // LevelRunner başlatır; loaded kayıt noktasından dönülüyorsa doludur
    public void Begin(LevelRunner runner, LevelProgress loaded)
    {
        level = runner;
        var titles = new List<string>();
        foreach (EnemySpawnPoint point in GetComponentsInChildren<EnemySpawnPoint>())
        {
            if (string.IsNullOrEmpty(point.Title))
                continue;
            named.Add(point);
            titles.Add(point.Title);
        }
        if (loaded != null)
            paid.UnionWith(loaded.Named);

        PlayerHealth player = level.Player;
        player.MaxHealth = StartHealth + NamedHealth * paid.Count;
        player.CurrentHealth = player.MaxHealth;

        hud = BloodDebtHud.Create(this, titles);
        foreach (string title in paid)
            hud.Strike(title);
        new GameObject("Blood Trail").AddComponent<BloodTrail>().Begin(this, player.transform, TrailMaterial);
    }

    private void OnEnable()
    {
        EnemyController.HurtPlayer += OnPlayerHurt;
    }

    private void OnDisable()
    {
        EnemyController.HurtPlayer -= OnPlayerHurt;
    }

    public void Save(LevelProgress progress)
    {
        progress.Named.UnionWith(paid);
        hud.ShowSaved();
    }

    public void Watch(EnemyController enemy, string title)
    {
        var debtor = new Debtor
        {
            Enemy = enemy,
            Body = enemy.GetComponent<EnemyReactions>(),
            Health = enemy.GetComponent<EnemyHealth>(),
            Title = title,
        };
        debtors.Add(debtor);
        debtor.Health.OnDeath += _ => Collect(debtor);
    }

    private void OnPlayerHurt(EnemyController who, int damage)
    {
        if (who == null || who.isDie)
            return;
        // Olayların çıkardığı düşmanlar ilk vurduklarında katılır
        if (Find(who) == null)
            Watch(who, null);
        Find(who).Owed += damage;
        Hint("debt", "He carries your blood now. Kill him with your hands to take it back.", 6f);
    }

    private Debtor Find(EnemyController enemy)
    {
        return debtors.Find(debtor => debtor.Enemy == enemy);
    }

    private void Collect(Debtor debtor)
    {
        debtors.Remove(debtor);
        PlayerHealth player = level.Player;
        if (player.CurrentHealth <= 0)
            return;

        bool isByHand = debtor.Body != null && debtor.Body.WasHurtByHand;
        int back = isByHand ? debtor.Owed + HandBonus : Mathf.RoundToInt(debtor.Owed * GunShare);
        if (debtor.IsNamed && paid.Add(debtor.Title))
        {
            player.MaxHealth += NamedHealth;
            back += NamedHealth;
            hud.Strike(debtor.Title);
        }
        int before = player.CurrentHealth;
        player.GainHealth(back);
        int gained = player.CurrentHealth - before;

        if (debtor.IsNamed)
            hud.Notice($"{debtor.Title} paid    +{gained}", true);
        else if (gained > 0)
            hud.Notice(isByHand ? $"Taken back    +{gained}" : $"Half wasted    +{gained}", isByHand);
        if (!isByHand && debtor.Owed > 0)
            Hint("waste", "A bullet spills half of it. Fists, executions and thrown guns bring back all.", 6f);
    }

    private void Update()
    {
        // Düşman nesnesi yok olduysa (sahneden silindi) listede kalmasın
        debtors.RemoveAll(debtor => debtor.Enemy == null);
        foreach (Debtor debtor in debtors)
            if (debtor.IsNamed && debtor.Health.CurrentHealth <= 1 && !debtor.Enemy.isDie)
                Hint(debtor.Title, $"Bullets will not end the {debtor.Title}. Empty your hands with 3, finish him with F.", 6f);
    }

    // Her ipucu bir kez çıkar
    private void Hint(string key, string text, float seconds)
    {
        if (hints.Add(key))
            EventSubtitle.Show(text, seconds);
    }

    // Kan izinin gittiği yer: sıradaki adı olan düşman, hepsi ölünce çıkış
    public bool TryGetGoal(out Vector3 goal)
    {
        foreach (EnemySpawnPoint point in named)
        {
            if (paid.Contains(point.Title))
                continue;
            Debtor living = debtors.Find(debtor => debtor.Title == point.Title);
            goal = living != null ? living.Enemy.transform.position : point.transform.position;
            return true;
        }
        goal = Exit != null ? Exit.position : Vector3.zero;
        return Exit != null;
    }
}
