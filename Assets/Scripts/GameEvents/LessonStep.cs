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

        // Savuşturma dersinde vuruşa bu kadar kala "NOW" yazar (saniye); tepki süresi de bunun içinde
        private const float CueTime = 0.32f;

        // İnfaz için düşmana en çok bu kadar uzak durulur (metre)
        private const float FinishReach = 1.6f;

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

        [Tooltip("Olaydaki düşman ders arkadaşı olur: ölmez, bloklamaz, yerde oyalanmaz, dersin istediği kadar vurur")]
        [SerializeField]
        private bool isPartnerSpared = true;

        [Tooltip("Sessiz infaz dersi: düşman oyuncuyu fark ederse ders biter")]
        [SerializeField]
        private bool isSilent;

        [Tooltip("Bekleyen (edilgen) düşmanları uyandırır")]
        [SerializeField]
        private bool wakesEnemies;

        [Tooltip("Bu kadar saniyede yapılamazsa sıradakine geçer. Düşman yerdeyken süre işlemez.")]
        [SerializeField]
        private float timeLimit = 50f;

        [Tooltip("Dersin yeri, merkezi bu adımdır: yazı yalnızca oyuncu bu kutunun içindeyken görünür. Sıfırsa her yerde görünür.")]
        [SerializeField]
        private Vector3 place;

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
            foreach (EnemyController enemy in owner.Enemies)
                if (isPartnerSpared && TryGetBody(enemy, out EnemyReactions body))
                    body.Refresh();
            LessonHud hud = LessonHud.Get();
            bool isShown = false;
            melee.Did += Count;
            float left = timeLimit;
            float started = Time.time;
            bool isSpoiled = false;
            while (done < times && left > 0f && !isSpoiled && !(owner.Enemies.Count > 0 && owner.AreEnemiesDead) && player.CurrentHealth > 0)
            {
                // Sessiz infaz başladıysa söylenecek bir şey kalmadı, yazı bitişi beklemez
                bool isHere = IsInPlace(place, player.transform.position) && !(isSilent && IsAnyoneHeld(owner));
                if (isHere != isShown)
                {
                    isShown = isHere;
                    melee.HidesHints = isHere;
                    if (isHere)
                        hud.Show(keys, tip);
                    else
                        hud.Hide();
                }
                bool isAnyoneUp = owner.Enemies.Count == 0;
                foreach (EnemyController enemy in owner.Enemies)
                {
                    if (!TryGetBody(enemy, out EnemyReactions body))
                        continue;
                    isAnyoneUp |= body.IsStanding && !body.IsRising;
                    if (isPartnerSpared)
                        Coach(enemy, body);
                    // F'ye basılacak an: sersemlemiş ya da arkası dönük, uzanacak kadar yakın
                    if (isShown && deed == MeleeDeed.Executed && (isSilent ? body.IsUnaware : body.IsOpenToFinish)
                        && Vector3.Distance(body.transform.position, melee.transform.position) < FinishReach)
                        hud.Cue();
                    if (isSilent && Time.time - started > 1f && !body.IsUnaware && !body.IsHeld)
                        isSpoiled = true;
                }
                if (isAnyoneUp && isShown)
                    left -= Time.deltaTime;
                if (isPartnerSpared && player.CurrentHealth < LeastPlayerHealth)
                    player.GainHealth(LeastPlayerHealth - player.CurrentHealth);
                if (deed == MeleeDeed.Parried && MeleeRing.Attacker != null
                    && MeleeRing.Attacker.IsStriking(out _, out _, out float timeLeft) && timeLeft < CueTime)
                    hud.Cue();
                hud.Fill((float)done / times);
                yield return null;
            }
            if (done >= times)
            {
                hud.Praise();
                yield return new WaitForSeconds(0.9f);
            }
            hud.Hide();
            Release();
            foreach (EnemyController enemy in owner.Enemies)
                if (TryGetBody(enemy, out EnemyReactions body))
                    Dismiss(body);
        }

        private static bool IsAnyoneHeld(GameEvent owner)
        {
            foreach (EnemyController enemy in owner.Enemies)
                if (TryGetBody(enemy, out EnemyReactions body) && body.IsHeld)
                    return true;
            return false;
        }

        private void Count(MeleeDeed what)
        {
            // Tam vaktinde kaldırılan blok savuşturur; blok dersinde o da geçer
            if (what == deed || deed == MeleeDeed.Blocked && what == MeleeDeed.Parried)
                done++;
        }

        private static bool TryGetBody(EnemyController enemy, out EnemyReactions body)
        {
            body = null;
            return !IsDead(enemy) && enemy.TryGetComponent(out body) && body.IsReady;
        }

        // Ders arkadaşı: canı biter gibi olunca dolar, infaz dersi dışında dengesi hiç bozulmaz
        private void Coach(EnemyController enemy, EnemyReactions body)
        {
            bool isFinishing = deed == MeleeDeed.Executed;
            body.IsSpared = !isFinishing;
            body.RiseQuickly(true);
            if (!isFinishing && !body.IsHeld)
                body.Refresh();
            if (body.Melee != null)
                body.Melee.Teach(
                    isFinishing || deed == MeleeDeed.Blocked || deed == MeleeDeed.Parried
                        ? EnemyMelee.Lesson.Attack
                        : EnemyMelee.Lesson.Receive);
            if (enemy.TryGetComponent(out EnemyHealth health) && health.CurrentHealth > 0 && health.CurrentHealth < health.MaxHealth * LeastHealth)
                health.CurrentHealth = health.MaxHealth;
        }

        private static void Dismiss(EnemyReactions body)
        {
            body.IsSpared = false;
            body.RiseQuickly(false);
            if (body.Melee != null)
                body.Melee.Teach(EnemyMelee.Lesson.None);
        }

        private void Release()
        {
            if (melee == null)
                return;
            melee.Did -= Count;
            melee.HidesHints = false;
        }

        protected override void OnDrawGizmos()
        {
            base.OnDrawGizmos();
            DrawPlace(place);
        }

        private void OnDisable()
        {
            Release();
        }
    }
}
