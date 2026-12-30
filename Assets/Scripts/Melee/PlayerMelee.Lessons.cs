using System;
using UnityEngine;

namespace DotGalacticos.Melee
{
    // Oyuncunun dövüşte başardığı iş; eğitim adımları (LessonStep) bunları sayar
    public enum MeleeDeed
    {
        Straight,
        Hook,
        Kick,
        Shove,
        Blocked,
        Parried,
        Grabbed,
        Thrown,
        Executed,
    }

    // Bölümün dövüşe karıştığı yerler: eğitim, öfkenin kilidi ve sandalyeye bağlı başlangıç
    public partial class PlayerMelee
    {
        // Bağlı otururken ayaktaki duruşa göre çömelme payı
        private const float SeatedStoop = 0.6f;

        private bool isBound;
        private bool isToppled;

        public event Action<MeleeDeed> Did;

        // Kapalıyken öfke hiç birikmez
        public bool IsRageUnlocked { get; set; } = true;

        // Ekranda bir ders varken kendi tuş ipuçları susar
        public bool HidesHints { get; set; }

        public bool IsBound => isBound;

        public void FillRage()
        {
            AddRage(100f);
        }

        // Sandalyeye bağlar: yürüyemez, vuramaz, sadece çevresine bakar
        public void Bind()
        {
            isBound = true;
            isToppled = false;
        }

        // Sandalyeyle birlikte yere düşer; hâlâ bağlıdır
        public void Topple()
        {
            isToppled = isBound;
        }

        // İpler koptu: yerdeyse kalkar
        public void Unbind()
        {
            isBound = isToppled = false;
            if (fighter != null && fighter.State == FighterState.Bound)
                fighter.State = FighterState.Ready;
            guardUntil = Time.time + 3f;
        }

        private void Tell(MeleeDeed deed)
        {
            Did?.Invoke(deed);
        }

        private void TellStrike(StrikeKind kind)
        {
            if (kind == StrikeKind.Straight)
                Tell(MeleeDeed.Straight);
            else if (kind == StrikeKind.Hook)
                Tell(MeleeDeed.Hook);
            else if (kind == StrikeKind.Kick)
                Tell(MeleeDeed.Kick);
        }
    }
}
