using System.Collections;
using UnityEngine;

namespace DotGalacticos.Events
{
    [StepName("Işık (söndür / yak / titret)")]
    [AddComponentMenu("Sins/Event Steps/Light")]
    public class LightStep : EventStep
    {
        [SerializeField]
        private Light[] lights = new Light[0];

        [Tooltip("Son halini almadan önce titrediği süre (saniye); 0 ise titremez")]
        [SerializeField]
        private float flickerTime = 0.6f;

        [Tooltip("Sonunda yanık mı kalsın?")]
        [SerializeField]
        private bool staysOn;

        [Tooltip("Sönerken ya da yanarken çalan ses")]
        [SerializeField]
        private AudioClip sound;

        private bool[] wereOn;

        public override void Prepare(GameEvent owner)
        {
            // Olay yeniden kurulursa ışıklar ilk haline döner
            if (wereOn == null)
                wereOn = System.Array.ConvertAll(lights, light => light != null && light.enabled);
            else
                for (int i = 0; i < lights.Length; i++)
                    if (lights[i] != null)
                        lights[i].enabled = wereOn[i];
        }

        public override IEnumerator Play(GameEvent owner)
        {
            if (sound != null)
                AudioSource.PlayClipAtPoint(sound, transform.position, SoundVolume);
            float end = Time.time + flickerTime;
            bool isOn = false;
            while (Time.time < end)
            {
                Switch(isOn);
                isOn = !isOn;
                yield return new WaitForSeconds(Random.Range(0.03f, 0.13f));
            }
            Switch(staysOn);
        }

        public override void Skip(GameEvent owner)
        {
            Switch(staysOn);
        }

        private void Switch(bool isOn)
        {
            foreach (Light light in lights)
                if (light != null)
                    light.enabled = isOn;
        }

        protected override void OnDrawGizmos()
        {
            base.OnDrawGizmos();
            DrawLines(lights);
        }
    }
}
