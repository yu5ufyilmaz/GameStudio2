using System.Collections;
using DotGalacticos.Melee;
using UnityEngine;

namespace DotGalacticos.Events
{
    // Oyuncunun öfkesi bu adıma kadar kapalıdır; oynayınca açılır
    [StepName("Öfkeyi aç")]
    [AddComponentMenu("Sins/Event Steps/Unlock Rage")]
    public class RageStep : EventStep
    {
        [Tooltip("İşaretliyse açılır açılmaz sonuna kadar dolar")]
        [SerializeField]
        private bool fills = true;

        public override void Prepare(GameEvent owner)
        {
            if (!owner.IsFinished)
                Set(false);
        }

        public override void Skip(GameEvent owner)
        {
            Set(true);
        }

        public override IEnumerator Play(GameEvent owner)
        {
            PlayerMelee melee = Set(true);
            if (fills && melee != null)
                melee.FillRage();
            yield break;
        }

        private static PlayerMelee Set(bool isUnlocked)
        {
            var melee = FindPlayer<PlayerMelee>();
            if (melee != null)
                melee.IsRageUnlocked = isUnlocked;
            return melee;
        }
    }
}
