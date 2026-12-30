using System.Collections;
using UnityEngine;

namespace DotGalacticos.Events
{
    // Bir olayın tek adımı. Yeni bir adım türü eklemek için bundan türetip Play'i yazmak yeter; GameEvent'in
    // Inspector'ındaki "Adım ekle" listesine kendiliğinden girer (listede görünen ad: StepName).
    // Adımın kendi yeri ve yönü de anlam taşır: düşman orada çıkar, ses oradan gelir, oyuncu oraya bakar.
    public abstract class EventStep : MonoBehaviour
    {
        [Tooltip("Bir önceki adımdan sonra beklenen süre (saniye)")]
        [SerializeField]
        private float delay;

        [Tooltip("İşaretliyse sıradaki adım bu bitince başlar, değilse ikisi birlikte sürer")]
        [SerializeField]
        private bool waitsToEnd = true;

        public float Delay => delay;
        public bool Waits => waitsToEnd;

        // Oyun başlarken ve olay yeniden kurulurken çağrılır: gizlenecek olan gizlenir, bekleyen uyutulur
        public virtual void Prepare(GameEvent owner) { }

        public abstract IEnumerator Play(GameEvent owner);

        // Kayıt noktasından dönünce: adım daha önce oynamış sayılır, yalnızca kalıcı sonucu uygulanır
        public virtual void Skip(GameEvent owner) { }

        public static bool IsDead(EnemyController enemy)
        {
            return enemy == null || enemy.isDie || enemy.TryGetComponent(out EnemyHealth health) && health.CurrentHealth <= 0;
        }

        protected static float SoundVolume => PlayerPrefs.GetFloat("SFXVolume", 1f);

        protected static T FindPlayer<T>()
            where T : Component
        {
            GameObject player = GameObject.FindGameObjectWithTag("Player");
            return player != null ? player.GetComponent<T>() : null;
        }

        protected virtual void OnDrawGizmos()
        {
            Gizmos.color = new Color(0.3f, 0.8f, 1f, 0.8f);
            Gizmos.DrawWireSphere(transform.position, 0.12f);
        }

        protected void DrawLines(Component[] targets)
        {
            if (targets == null)
                return;
            foreach (Component target in targets)
                if (target != null)
                    Gizmos.DrawLine(transform.position, target.transform.position);
        }
    }

    // "Adım ekle" listesinde görünen ad
    [System.AttributeUsage(System.AttributeTargets.Class)]
    public class StepNameAttribute : System.Attribute
    {
        public string Name { get; }

        public StepNameAttribute(string name)
        {
            Name = name;
        }
    }
}
