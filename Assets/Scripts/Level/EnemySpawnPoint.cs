using DotGalacticos.Guns;
using DotGalacticos.Melee;
using UnityEngine;
#if UNITY_EDITOR
using UnityEditor;
#endif

// Bölümde bir düşmanın yeri. Sahnede sürükleyip döndürerek düşmanın durduğu ve baktığı yer değişir;
// düşmanın kendisi oyun başlayınca LevelRunner tarafından konur.
public class EnemySpawnPoint : MonoBehaviour
{
    [Tooltip("Doluysa adı olan düşmandır: kurşunla ölmez, elle bitirilir ve ölünce oyuncunun can sınırını büyütür (BloodDebt)")]
    [SerializeField]
    private string title;

    public string Title => title;

    [Tooltip("Assets/Guns içindeki silah. Boşsa düşman silahsızdır, yumruklarıyla dövüşür.")]
    [SerializeField]
    private GunScriptableObject Gun;

    [Tooltip("Nasıl savaşır: siper alan, üstüne koşan, yandan dolaşan, yerini bırakmayan")]
    [SerializeField]
    private EnemyTactic Tactic = EnemyTactic.Random;

    [SerializeField]
    private MeleeStyle Style = MeleeStyle.Random;

    [Tooltip("0 acemi, 0,5 sıradan, 1 usta")]
    [Range(0f, 1f)]
    [SerializeField]
    private float Skill = 0.5f;

    [Tooltip("0 ise prefabdaki can")]
    [SerializeField]
    private int Health;

    [Tooltip("Silah sesini kaç metrelik yürüme yolundan duyar")]
    [SerializeField]
    private float HearingRange = 7f;

    [Tooltip("Guard düşman yerinden en fazla kaç metre uzaklaşır")]
    [SerializeField]
    private float PostRadius = 5f;

    [Tooltip("Boşsa olduğu yerde nöbet tutar. Doluysa bu noktalar arasında dolaşır.")]
    [SerializeField]
    private Transform[] Patrol;

    public EnemyController Spawn(GameObject prefab)
    {
        GameObject enemy = Instantiate(prefab, transform.position, transform.rotation);
        enemy.name = name;
        EnemyController controller = enemy.GetComponent<EnemyController>();
        controller.Arm(Gun);
        controller.Tactic = Tactic;
        controller.Style = Style;
        controller.Skill = Skill;
        if (Health > 0)
            controller.SetHealth(Health);
        if (!string.IsNullOrEmpty(title) && enemy.TryGetComponent(out EnemyReactions body))
            body.RefusesBullets = true;
        controller.HearingRange = HearingRange;
        controller.PostRadius = PostRadius;
        // Prefab'daki boş devriye noktaları kalmasın
        controller.SetPatrolPoints(Patrol ?? new Transform[0]);
        if (Patrol == null || Patrol.Length == 0)
            controller.HoldPost(transform.position, transform.rotation);
        return controller;
    }

#if UNITY_EDITOR
    private void OnDrawGizmos()
    {
        Gizmos.color = Color.red;
        Gizmos.matrix = transform.localToWorldMatrix;
        Gizmos.DrawWireCube(Vector3.up * 0.9f, new Vector3(0.5f, 1.8f, 0.4f));
        Gizmos.DrawLine(Vector3.up * 1.6f, new Vector3(0f, 1.6f, 1.2f));
        Gizmos.matrix = Matrix4x4.identity;

        if (Patrol != null)
        {
            for (int i = 0; i < Patrol.Length; i++)
            {
                Transform next = Patrol[(i + 1) % Patrol.Length];
                if (Patrol[i] != null && next != null)
                    Gizmos.DrawLine(Patrol[i].position + Vector3.up * 0.1f, next.position + Vector3.up * 0.1f);
            }
        }
        Handles.Label(transform.position + Vector3.up * 2.1f, $"{name}\n{(Gun != null ? Gun.name : "yumruk")}, {Tactic}");
    }
#endif
}
