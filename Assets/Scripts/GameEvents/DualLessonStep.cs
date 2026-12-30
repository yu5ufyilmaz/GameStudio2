using System.Collections;
using DotGalacticos.Guns;
using DotGalacticos.Guns.Demo;
using UnityEngine;

namespace DotGalacticos.Events
{
    // Çift tabanca dersi: iki tabancayı aldırır, iki eliyle de ateş ettirir. Yazı oyuncunun elindekine göre değişir.
    [StepName("Çift tabanca dersi")]
    [AddComponentMenu("Sins/Event Steps/Dual Pistol Lesson")]
    public class DualLessonStep : EventStep
    {
        [Tooltip("Her elle kaç kez ateş edilir")]
        [SerializeField]
        private int shots = 2;

        [Tooltip("İlk tabancayı ararken görünen satır")]
        [SerializeField]
        private string firstTip = "There are pistols on the barrels. His is on the floor.";

        [Tooltip("İkinci tabancayı ararken görünen satır")]
        [SerializeField]
        private string secondTip = "Look on the barrels, and on the floor by his body.";

        [Tooltip("Bu kadar saniyede yapılamazsa ders kapanır")]
        [SerializeField]
        private float timeLimit = 90f;

        [Tooltip("Dersin yeri, merkezi bu adımdır: yazı yalnızca oyuncu bu kutunun içindeyken görünür. Sıfırsa her yerde görünür.")]
        [SerializeField]
        private Vector3 place;

        // Yerinden bu kadar uzak kalan oyuncu dersi bırakmıştır (saniye)
        private const float LeaveTime = 15f;

        private enum Stage
        {
            None,
            FindFirst,
            FindSecond,
            Draw,
            Shoot,
            PutOneAway,
        }

        public override IEnumerator Play(GameEvent owner)
        {
            var guns = FindPlayer<PlayerGunSelector>();
            var player = FindPlayer<PlayerHealth>();
            if (guns == null || player == null)
                yield break;

            LessonHud hud = LessonHud.Get();
            Stage shown = Stage.None;
            GunScriptableObject leftGun = null;
            GunScriptableObject rightGun = null;
            int leftLast = 0;
            int rightLast = 0;
            int left = 0;
            int right = 0;
            bool isDone = false;
            float away = 0f;
            for (float time = 0f; time < timeLimit && away < LeaveTime && !isDone && player.CurrentHealth > 0; time += Time.deltaTime)
            {
                bool hasFired = left >= shots && right >= shots;
                Stage stage =
                    !IsInPlace(place, player.transform.position) ? Stage.None
                    : guns.SidearmGun == null ? Stage.FindFirst
                    : guns.LeftGun == null ? Stage.FindSecond
                    : guns.IsDual ? hasFired ? Stage.PutOneAway : Stage.Shoot
                    : Stage.Draw;
                // İkisiyle de ateş etti, sonra 2 ile teke indi
                isDone = hasFired && !guns.IsDual && !guns.IsUnarmed;
                if (stage != shown && !isDone)
                {
                    shown = stage;
                    Tell(hud, stage);
                }
                if (stage == Stage.Shoot)
                {
                    left += Fired(guns.LeftGun, ref leftGun, ref leftLast);
                    right += Fired(guns.SidearmGun, ref rightGun, ref rightLast);
                    hud.Fill((float)(Mathf.Min(left, shots) + Mathf.Min(right, shots)) / (2 * shots));
                }
                else if (stage == Stage.PutOneAway)
                    hud.Fill(1f);
                away = stage == Stage.None ? away + Time.deltaTime : 0f;
                yield return null;
            }
            if (isDone)
            {
                hud.Praise();
                yield return new WaitForSeconds(0.9f);
            }
            hud.Hide();
        }

        protected override void OnDrawGizmos()
        {
            base.OnDrawGizmos();
            DrawPlace(place);
        }

        private void Tell(LessonHud hud, Stage stage)
        {
            switch (stage)
            {
                case Stage.None:
                    hud.Hide();
                    break;
                case Stage.FindFirst:
                    hud.Show("[E] Take a pistol", firstTip);
                    break;
                case Stage.FindSecond:
                    hud.Show("[E] Take a second pistol", secondTip);
                    break;
                case Stage.Draw:
                    hud.Show("[2] Draw both pistols", "The same key puts one of them away.");
                    break;
                case Stage.PutOneAway:
                    hud.Show("[2] Use one pistol", "With one you can aim. Press 2 again to draw both.");
                    break;
                default:
                    hud.Show("[LMB] Left pistol   [RMB] Right pistol", "Fire both. R reloads one after the other, so count your shots.");
                    break;
            }
        }

        // Son bakıştan beri atılan mermi; el değiştiren silahta saymaya yeniden başlar
        private static int Fired(GunScriptableObject gun, ref GunScriptableObject known, ref int last)
        {
            int count = gun.ShotCount;
            int fired = gun == known ? Mathf.Max(0, count - last) : 0;
            known = gun;
            last = count;
            return fired;
        }
    }
}
