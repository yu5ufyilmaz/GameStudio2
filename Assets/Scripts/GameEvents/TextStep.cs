using System.Collections;
using UnityEngine;

namespace DotGalacticos.Events
{
    [StepName("Altyazı")]
    [AddComponentMenu("Sins/Event Steps/Text")]
    public class TextStep : EventStep
    {
        [TextArea]
        [SerializeField]
        private string text;

        [Tooltip("Ekranda kaldığı süre (saniye)")]
        [SerializeField]
        private float seconds = 3f;

        public override IEnumerator Play(GameEvent owner)
        {
            EventSubtitle.Show(text, seconds);
            yield return new WaitForSeconds(seconds);
        }
    }
}
