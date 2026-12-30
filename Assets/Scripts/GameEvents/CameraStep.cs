using System.Collections;
using DotGalacticos.Guns.Demo;
using UnityEngine;

namespace DotGalacticos.Events
{
    // Oyuncunun bakışını adımın durduğu yere çevirir ve/veya sarsar
    [StepName("Kamera (bir yere baktır / sars)")]
    [AddComponentMenu("Sins/Event Steps/Camera")]
    public class CameraStep : EventStep
    {
        [Tooltip("Bakışın bu adımın yerinde tutulduğu süre (saniye); 0 ise baktırmaz")]
        [SerializeField]
        private float lookTime;

        [Tooltip("Dönüşün hızı; büyüdükçe sertleşir")]
        [Range(1f, 20f)]
        [SerializeField]
        private float lookSpeed = 7f;

        [Tooltip("Sarsıntının gücü (derece); 0 ise sarsmaz")]
        [Range(0f, 12f)]
        [SerializeField]
        private float shake = 3f;

        [SerializeField]
        private float shakeTime = 0.4f;

        private ThirdPersonController locked;

        public override IEnumerator Play(GameEvent owner)
        {
            var body = FindPlayer<ThirdPersonController>();
            var view = FindPlayer<FirstPersonView>();
            if (body == null || view == null)
                yield break;

            float started = Time.time;
            float nextShake = 0f;
            if (lookTime > 0f)
            {
                locked = body;
                body.LockCameraPosition = true;
            }
            while (Time.time - started < Mathf.Max(lookTime, shakeTime))
            {
                float time = Time.time - started;
                if (time < lookTime)
                {
                    Vector3 look = Quaternion.LookRotation(transform.position - view.EyePosition).eulerAngles;
                    float ease = 1f - Mathf.Exp(-lookSpeed * Time.deltaTime);
                    body.Turn(Mathf.DeltaAngle(view.EyeAngles.y, look.y) * ease, Mathf.DeltaAngle(view.EyeAngles.x, look.x) * ease);
                }
                else
                    Unlock();
                if (shake > 0f && time < shakeTime && Time.time >= nextShake)
                {
                    nextShake = Time.time + 0.07f;
                    float left = shake * (1f - time / shakeTime);
                    view.Melee.CameraReturn = 16f;
                    view.Melee.PushCamera(new Vector3(Random.Range(-1f, 1f), Random.Range(-1f, 1f), Random.Range(-0.7f, 0.7f)) * left);
                }
                yield return null;
            }
            Unlock();
        }

        private void Unlock()
        {
            if (locked != null)
                locked.LockCameraPosition = false;
            locked = null;
        }

        private void OnDisable()
        {
            Unlock();
        }
    }
}
