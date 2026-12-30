using System.Collections;
using DotGalacticos.Melee;
using UnityEngine;

namespace DotGalacticos.Events
{
    // Bir dövüş dersi: tuşları gösterir, oyuncu hareketi istenen sayıda yapınca biter.
    // Olaydaki düşman derse yetecek kadar dayanır; ölürse ya da süre dolarsa ders yine biter, oyun takılmaz.
    [StepName("Dövüş dersi")]
    [AddComponentMenu("Sins/Event Steps/Lesson")]
    public class LessonStep : EventStep
    {
        // Ders arkadaşının canı bu payın altına inince yeniden dolar
        private const float LeastHealth = 0.6f;

        // Ders sırasında oyuncunun canı bunun altında kalmaz
        private const int LeastPlayerHealth = 15;

        [SerializeField]
        private MeleeDeed deed;

        [SerializeField]
        private int times = 1;

        [Tooltip("Köşeli parantez içi tuş olarak çizilir: [Q] Grab")]
        [SerializeField]
        private string keys;

        [Tooltip("İşin inceliği, tek satır")]
        [SerializeField]
        private string tip;

        [Tooltip("Ders bitene kadar olaydaki düşman ölmez, infaz edilemez")]
        [SerializeField]
        private bool isPartnerSpared = true;

        [Tooltip("Bekleyen (edilgen) düşmanları uyandırır")]
        [SerializeField]
        private bool wakesEnemies;

        [Tooltip("Bu kadar saniyede yapılamazsa sıradakine geçer")]
        [SerializeField]
        private float timeLimit = 50f;

        private PlayerMelee melee;
        private int done;

        public override IEnumerator Play(GameEvent owner)
        {
            melee = FindPlayer<PlayerMelee>();
            var player = FindPlayer<PlayerHealth>();
            if (melee == null || player == null)
                yield break;
            if (wakesEnemies)
                foreach (EnemyController enemy in owner.Enemies)
                    if (!IsDead(enemy))
                    {
                        enemy.SetPassive(false);
                        enemy.Alert();
                    }

            done = 0;
            LessonHud hud = LessonHud.Get();
            hud.Show(keys, tip);
            melee.HidesHints = true;
            melee.Did += Count;
            float left = timeLimit;
            while (done < times && left > 0f && !(owner.Enemies.Count > 0 && owner.AreEnemiesDead) && player.CurrentHealth > 0)
            {
                left -= Time.deltaTime;
                foreach (EnemyController enemy in owner.Enemies)
                    Spare(enemy, isPartnerSpared);
                if (player.CurrentHealth < LeastPlayerHealth)
                    player.GainHealth(LeastPlayerHealth - player.CurrentHealth);
                hud.Fill((float)done / times);
                yield return null;
            }
            Release();
            foreach (EnemyController enemy in owner.Enemies)
                Spare(enemy, false);
            if (done >= times)
            {
                hud.Praise();
                yield return new WaitForSeconds(0.9f);
            }
            hud.Hide();
        }

        private void Count(MeleeDeed what)
        {
            if (what == deed)
                done++;
        }

        private static void Spare(EnemyController enemy, bool isSpared)
        {
            if (IsDead(enemy))
                return;
            if (enemy.TryGetComponent(out EnemyReactions reactions))
                reactions.IsSpared = isSpared;
            if (isSpared && enemy.TryGetComponent(out EnemyHealth health) && health.CurrentHealth < health.MaxHealth * LeastHealth)
                health.CurrentHealth = health.MaxHealth;
        }

        private void Release()
        {
            if (melee == null)
                return;
            melee.Did -= Count;
            melee.HidesHints = false;
        }

        private void OnDisable()
        {
            Release();
        }
    }
}
