using System.Collections;
using UnityEngine;

namespace DotGalacticos.Events
{
    // Kayıt noktası: oyuncu ölürse bölüm buradan, bu adımın yerinden ve baktığı yönden sürer.
    // Olayın son adımı olsun; bu olay ve ondan önce bitenler bir daha oynamaz.
    [StepName("Kayıt noktası")]
    [AddComponentMenu("Sins/Event Steps/Checkpoint")]
    public class CheckpointStep : EventStep
    {
        public override IEnumerator Play(GameEvent owner)
        {
            LevelRunner level = FindAnyObjectByType<LevelRunner>();
            if (level != null)
                level.Save(owner, transform.position, transform.eulerAngles.y);
            yield break;
        }

        protected override void OnDrawGizmos()
        {
            Gizmos.color = new Color(0.2f, 0.9f, 0.3f, 0.9f);
            Gizmos.DrawWireCube(transform.position + Vector3.up * 0.9f, new Vector3(0.5f, 1.8f, 0.5f));
            Gizmos.DrawRay(transform.position + Vector3.up * 1.6f, transform.forward);
        }
    }
}
