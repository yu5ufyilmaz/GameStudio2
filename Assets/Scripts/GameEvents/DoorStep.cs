using System.Collections;
using UnityEngine;

namespace DotGalacticos.Events
{
    [StepName("Kapı (aç / kapat / çarp / kilitle)")]
    [AddComponentMenu("Sins/Event Steps/Door")]
    public class DoorStep : EventStep
    {
        public enum Move
        {
            [InspectorName("Aç")]
            Open,

            [InspectorName("Kapat")]
            Close,

            [InspectorName("Kırar gibi aç")]
            BurstOpen,

            [InspectorName("Çarparak kapat")]
            SlamShut,

            [InspectorName("Yalnızca kilidi değiştir")]
            Stay,
        }

        private const float SlamTime = 0.14f;

        [SerializeField]
        private DoorController[] doors = new DoorController[0];

        [SerializeField]
        private Move move = Move.SlamShut;

        [Tooltip("Hareketten sonra kapı kilitli mi kalsın?")]
        [SerializeField]
        private bool isLocked;

        [Tooltip("Kapıdan gelen ses")]
        [SerializeField]
        private AudioClip sound;

        // Kapı, adımın durduğu yerden uzağa doğru açılır
        public override IEnumerator Play(GameEvent owner)
        {
            bool isFast = move == Move.BurstOpen || move == Move.SlamShut;
            foreach (DoorController door in doors)
            {
                if (door == null)
                    continue;
                door.IsLocked = isLocked;
                if (move != Move.Stay)
                    door.SetOpen(move == Move.Open || move == Move.BurstOpen, transform.position, isFast ? SlamTime : 0f);
                if (sound != null)
                    AudioSource.PlayClipAtPoint(sound, door.transform.position, SoundVolume);
            }
            yield return new WaitUntil(() => System.Array.TrueForAll(doors, door => door == null || !door.IsMoving));
        }

        protected override void OnDrawGizmos()
        {
            base.OnDrawGizmos();
            DrawLines(doors);
        }
    }
}
