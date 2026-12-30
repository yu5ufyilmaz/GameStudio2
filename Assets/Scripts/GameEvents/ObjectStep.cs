using System.Collections;
using UnityEngine;

namespace DotGalacticos.Events
{
    // Nesneleri gösterir, gizler ya da devirir. İterken yön, adımın mavi okudur (ileri).
    [StepName("Nesne (göster / gizle / devir)")]
    [AddComponentMenu("Sins/Event Steps/Object")]
    public class ObjectStep : EventStep
    {
        public enum Change
        {
            [InspectorName("Göster (olaya kadar gizli durur)")]
            Show,

            [InspectorName("Gizle")]
            Hide,

            [InspectorName("Devir / fırlat (Rigidbody ister)")]
            Push,
        }

        [SerializeField]
        private GameObject[] objects = new GameObject[0];

        [SerializeField]
        private Change change = Change.Push;

        [Tooltip("İtme hızı (m/sn)")]
        [SerializeField]
        private float pushSpeed = 2.5f;

        // Yukarı ucundan itilen dolap kaymaz, devrilir
        [Tooltip("Nesnenin ortasından bu kadar yukarıdan itilir (metre)")]
        [SerializeField]
        private float pushHeight = 0.6f;

        private Pose[] places;

        public override void Prepare(GameEvent owner)
        {
            if (change != Change.Push)
            {
                Set(change == Change.Hide);
                return;
            }
            if (places == null)
            {
                places = System.Array.ConvertAll(
                    objects, item => item != null ? new Pose(item.transform.position, item.transform.rotation) : Pose.identity);
                return;
            }
            // Olay yeniden kurulursa devrilen yerine döner
            for (int i = 0; i < objects.Length; i++)
            {
                if (objects[i] == null || !objects[i].TryGetComponent(out Rigidbody fallen))
                    continue;
                fallen.isKinematic = true;
                objects[i].transform.SetPositionAndRotation(places[i].position, places[i].rotation);
            }
        }

        public override IEnumerator Play(GameEvent owner)
        {
            if (change != Change.Push)
            {
                Set(change == Change.Show);
                yield break;
            }
            foreach (GameObject item in objects)
            {
                if (item == null || !item.TryGetComponent(out Rigidbody pushed))
                    continue;
                pushed.isKinematic = false;
                pushed.useGravity = true;
                pushed.AddForceAtPosition(
                    transform.forward * (pushSpeed * pushed.mass), pushed.worldCenterOfMass + Vector3.up * pushHeight, ForceMode.Impulse);
            }
        }

        private void Set(bool isShown)
        {
            foreach (GameObject item in objects)
                if (item != null)
                    item.SetActive(isShown);
        }

        protected override void OnDrawGizmos()
        {
            base.OnDrawGizmos();
            foreach (GameObject item in objects)
                if (item != null)
                    Gizmos.DrawLine(transform.position, item.transform.position);
            if (change == Change.Push)
                Gizmos.DrawRay(transform.position, transform.forward * 0.8f);
        }
    }
}
