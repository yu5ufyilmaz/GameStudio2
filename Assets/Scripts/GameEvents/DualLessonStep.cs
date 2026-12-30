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
        private string firstTip = "His gun is on the floor. Another lies on the barrels.";

        [Tooltip("İkinci tabancayı ararken görünen satır")]
        [SerializeField]
        private string secondTip = "One is on the floor by his body, one on the barrels. Take them both.";

        [Tooltip("Bu kadar saniyede yapılamazsa ders kapanır")]
        [SerializeField]
        private float timeLimit = 90f;

        private enum Stage
        {
            None,
            FindFirst,
            FindSecond,
            Draw,
            Shoot,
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
            for (float time = 0f; time < timeLimit && (left < shots || right < shots) && player.CurrentHealth > 0; time += Time.deltaTime)
            {
                Stage stage =
                    guns.SidearmGun == null ? Stage.FindFirst
                    : guns.LeftGun == null ? Stage.FindSecond
                    : guns.IsDual ? Stage.Shoot
                    : Stage.Draw;
                if (stage != shown)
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
                yield return null;
            }
            if (left >= shots && right >= shots)
            {
                hud.Praise();
                yield return new WaitForSeconds(0.9f);
            }
            hud.Hide();
        }

        private void Tell(LessonHud hud, Stage stage)
        {
            switch (stage)
            {
                case Stage.FindFirst:
                    hud.Show("[E] Take a pistol", firstTip);
                    break;
                case Stage.FindSecond:
                    hud.Show("[E] Take a second pistol", secondTip);
                    break;
                case Stage.Draw:
                    hud.Show("[2] Draw both pistols", "The same key puts one of them away.");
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
