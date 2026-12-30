using System.Collections;
using UnityEngine;

namespace DotGalacticos.Events
{
    [StepName("Bekle")]
    [AddComponentMenu("Sins/Event Steps/Wait")]
    public class WaitStep : EventStep
    {
        [SerializeField]
        private float seconds = 1f;

        [Tooltip("Ayrıca bu olayda çıkan bütün düşmanların ölmesini bekler")]
        [SerializeField]
        private bool untilEnemiesDead;

        public override IEnumerator Play(GameEvent owner)
        {
            if (seconds > 0f)
                yield return new WaitForSeconds(seconds);
            if (untilEnemiesDead)
                yield return new WaitUntil(() => owner.AreEnemiesDead);
        }
    }
}
