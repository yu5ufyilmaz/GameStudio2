using System.Collections;
using UnityEngine;
using UnityEngine.Events;

namespace DotGalacticos.Events
{
    // Hazır adımların yetmediği yerde sahnedeki herhangi bir bileşenin fonksiyonunu çağırır; başka bir event'i de
    // başlatabilir (GameEvent.Play)
    [StepName("Sinyal (başka bir fonksiyonu çağır)")]
    [AddComponentMenu("Sins/Event Steps/Signal")]
    public class SignalStep : EventStep
    {
        [SerializeField]
        private UnityEvent action = new UnityEvent();

        public override IEnumerator Play(GameEvent owner)
        {
            action.Invoke();
            yield break;
        }
    }
}
