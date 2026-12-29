using Gelibolu.Actors;
using UnityEngine;

// Kafanın, göğsün ve kalçanın ekranda en son görünen yeri. Kemikler her karenin başında animasyondaki yerine
// geri döner; o sırada okunursa yakayı ya da kafayı tutan el, düşmanın gerçekte durmadığı bir yere gider.
// Bütün duruşlar bittikten sonra çalışır, yerleri düşmanın kendi ekseninde saklar.
[DefaultExecutionOrder(570)]
[DisallowMultipleComponent]
public class BodyPoints : MonoBehaviour
{
    private Transform head;
    private Transform chest;
    private Transform hips;
    private Vector3 headPoint;
    private Vector3 chestPoint;
    private Vector3 hipsPoint;
    private Quaternion headTurn;
    private Quaternion headRest;
    private bool hasPoints;
    private ActorPhysicsRig rig;

    // Gövde fizikteyken kemikler zaten yerindedir
    private bool IsPosed => hasPoints && !rig.IsPhysical;

    public Vector3 Head => IsPosed ? transform.TransformPoint(headPoint) : head.position;
    public Vector3 Chest => IsPosed ? transform.TransformPoint(chestPoint) : chest.position;
    public Vector3 Hips => IsPosed ? transform.TransformPoint(hipsPoint) : hips.position;

    public void Initialize(ActorPhysicsRig owner, Transform headBone, Transform chestBone, Transform hipsBone)
    {
        rig = owner;
        head = headBone;
        headRest = Quaternion.Inverse(head.rotation) * owner.transform.rotation;
        chest = chestBone;
        hips = hipsBone;
    }

    // Yüzün baktığı yön ve üstü, kemiğin şu anki yerine göre
    public Vector3 FaceForward => head.rotation * headRest * Vector3.forward;
    public Vector3 FaceUp => head.rotation * headRest * Vector3.up;

    // Dünyadaki noktayı ve yönü, kafanın ekranda görünen duruşundan kemiğin şu anki yerine taşır
    public void OntoHead(ref Vector3 point, ref Vector3 way)
    {
        if (!IsPosed)
            return;
        Quaternion seen = Quaternion.Inverse(transform.rotation * headTurn);
        point = head.position + head.rotation * (seen * (point - Head));
        way = head.rotation * (seen * way);
    }

    private void LateUpdate()
    {
        if (head == null)
            return;
        headTurn = Quaternion.Inverse(transform.rotation) * head.rotation;
        headPoint = transform.InverseTransformPoint(head.position);
        chestPoint = transform.InverseTransformPoint(chest.position);
        hipsPoint = transform.InverseTransformPoint(hips.position);
        hasPoints = true;
    }
}
