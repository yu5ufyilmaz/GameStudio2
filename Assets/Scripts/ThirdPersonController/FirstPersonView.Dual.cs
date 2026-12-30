using System.Collections.Generic;
using DotGalacticos.Guns;
using DotGalacticos.Melee;
using UnityEngine;
using UnityEngine.Rendering;

namespace DotGalacticos
{
    // İki elde birer tabanca. Sağdaki tek tabancanın kendisi, soldaki onun aynası gibi durur: sağ el için yazılmış
    // tutuş ve hareketler x'te ters çevrilir. Her silah kendi elinde ayrı teper, ayrı dolar.
    public partial class FirstPersonView
    {
        // Kabzaların ekranın ortasına ve göze göre yeri (metre)
        private const float DualApart = 0.155f;
        private static readonly Vector3 DualHip = new Vector3(0f, -0.2f, 0.4f);

        // Sağ silahın duruşu: namlu hafif içeri, üstü hafif ortaya yatık
        private static readonly Vector3 DualTilt = new Vector3(0f, -2.5f, 7f);

        // Tek elle tutulan silah daha çok şahlanır
        private const float DualKick = 1.7f;

        // Sol elin şarjörü sağdakinden bu kadar sonra (saniye)
        private const float DualReloadGap = 0.42f;

        private GunScriptableObject leftGun;
        private GunHandling leftHandling;
        private Transform leftHolder;
        private HandGrip leftGrip;
        private Quaternion[] leftRestingIndex;
        private int lastLeftShots;
        private int lastRightShots;

        // Her silahın kendi geri tepmesi ve tetikteki parmağı: 0 sol, 1 sağ
        private readonly float[] handKicks = new float[2];
        private readonly float[] handTriggers = new float[2];
        private float dualKickLeft;
        private float dualKickRight;

        // Sağ tutuşların sol el için aynası
        private static readonly Dictionary<HandGrip, HandGrip> Mirrored = new Dictionary<HandGrip, HandGrip>();

        private void BuildLeftHolder()
        {
            leftHolder = new GameObject("Left Gun").transform;
            leftHolder.SetParent(viewModel, false);
            leftHolder.localScale = gunHolder.localScale;
            gunSelector.SetLeftGunParent(leftHolder);
        }

        // Sağdaki silah ele alınırken çağrılır; ikinci tabanca yoksa null
        private void EquipLeft(GunScriptableObject equipped)
        {
            leftGun = equipped;
            leftHandling = null;
            handKicks[0] = handKicks[1] = 0f;
            handTriggers[0] = handTriggers[1] = 0f;
            if (equipped == null)
                return;

            foreach (Renderer gunRenderer in equipped.Model.GetComponentsInChildren<Renderer>(true))
                gunRenderer.shadowCastingMode = ShadowCastingMode.Off;
            equipped.SpawnPosition = Vector3.zero;
            equipped.SpawnRotation = Vector3.zero;
            equipped.Model.transform.localPosition = Vector3.zero;
            equipped.Model.transform.localRotation = Quaternion.identity;

            leftHandling = new GunHandling(equipped, characterController);
            leftGrip = Mirror(leftHandling.RightGrip);
            leftRestingIndex = BendFinger(handFingers[0], 3, leftGrip.RestingIndex, 0);
            lastLeftShots = equipped.ShotCount;
            lastRightShots = gun.ShotCount;

            GunPose leftPose = System.Array.Find(Poses, p => p.Type == equipped.Type) ?? pose;
            dualKickLeft = leftPose.Kick;
            dualKickRight = pose.Kick;
            // Geri tepme ellerde ayrı ayrı; ortak duruş sadece omuzları ve duvar payını verir
            pose = new GunPose
            {
                Type = gun.Type,
                BodyOffset = new Vector3(0f, -0.05f, 0.1f),
                HipPosition = DualHip,
                AimFieldOfView = FieldOfView,
                Length = Mathf.Max(pose.Length, leftPose.Length),
            };
        }

        public bool IsHandReloading(bool right)
        {
            GunHandling hand = right ? handling : leftHandling;
            return hand != null && hand.IsReloading;
        }

        // Eksik olan eller dolar, ikisi birden eksikse arka arkaya
        private float BeginDualReload()
        {
            float duration = 0f;
            bool isRight = gun.AmmoConfig.CanReload();
            if (isRight)
                duration = handling.BeginOneHanded(0f);
            if (leftGun.AmmoConfig.CanReload())
                duration = Mathf.Max(duration, leftHandling.BeginOneHanded(isRight ? DualReloadGap : 0f));
            return duration;
        }

        private void UpdateDual(float deltaTime)
        {
            if (leftGun == null)
                return;
            leftHandling.Update(deltaTime);

            if (leftGun.ShotCount != lastLeftShots)
                handKicks[0] = 1f;
            if (gun.ShotCount != lastRightShots)
                handKicks[1] = 1f;
            lastLeftShots = leftGun.ShotCount;
            lastRightShots = gun.ShotCount;
            for (int i = 0; i < 2; i++)
            {
                bool isRight = i == 1;
                bool isFiring = isRight ? shootController.IsFiringRight : shootController.IsFiringLeft;
                handKicks[i] = Approach(handKicks[i], 0f, 11f, deltaTime);
                handTriggers[i] = Approach(
                    handTriggers[i], isFiring && !IsHandReloading(isRight) && !player.isRunning ? 1f : 0f, 18f, deltaTime);
            }
        }

        private void PlaceDual()
        {
            handling.Pose(handling.RightGrip.Position);
            leftHandling.Pose(leftHandling.RightGrip.Position);

            Placement right = DualPlace(handling, 1, dualKickRight);
            HandGrip rightGrip = handling.RightGrip;
            gunHolder.localPosition = right.Position;
            gunHolder.localRotation = right.Rotation * GunRig.ModelFacing;
            Placement rightHand = right * new Placement(rightGrip.Position, rightGrip.Rotation);
            PlaceArm("R", rightArm, rightHand.Position, rightHand.Rotation * handRests[1], RightElbowHint);

            // Önce soldaki fırlatılır
            Placement left = DualPlace(leftHandling, 0, dualKickLeft);
            if (throwTime >= 0f)
            {
                SampleThrow(out Vector3 offset, out Vector3 angles);
                left *= Placement.Around(leftHandling.RightGrip.Position, offset, angles);
            }
            left = Mirror(left);
            leftHolder.localPosition = left.Position;
            leftHolder.localRotation = left.Rotation * GunRig.ModelFacing;
            Placement leftHand = left * new Placement(leftGrip.Position, leftGrip.Rotation);
            PlaceArm("L", leftArm, leftHand.Position, leftHand.Rotation * handRests[0], LeftElbowHint);

            float release = throwTime < 0f
                ? 0f
                : Mathf.InverseLerp(ThrowRelease - 0.03f, ThrowRelease + 0.05f, throwTime) * 0.75f;
            HoldPistol(1, rightGrip, restingIndex, 0f);
            HoldPistol(0, leftGrip, leftRestingIndex, release);
            NoteGunHands(rightHand, leftHand);
        }

        // Yakın dövüşte (GunInHand) ikinci tabanca da sol yumrukla gider
        private void PlaceLeftInHand(float share)
        {
            leftHandling.Pose(leftHandling.RightGrip.Position);
            var grip = new Placement(leftGrip.Position, leftGrip.Rotation);
            Placement atHip = Mirror(DualPlace(leftHandling, 0, dualKickLeft)) * grip;
            HandPose shown = Melee.Show(false, PoseOf(atHip, false, LeftElbowHint));
            Placement hand = PlacementOf(shown, false);
            float power = handKicks[0];
            hand = new Placement(
                hand.Position + new Vector3(0f, 0.02f, -0.06f) * power,
                Quaternion.Euler(-power * (5f + 220f * dualKickLeft), 0f, 0f) * hand.Rotation);
            hand = Placement.Blend(atHip, hand, share);
            PlaceArm(
                "L", leftArm, hand.Position + heft * (0.35f * share), hand.Rotation * handRests[0],
                Vector3.Lerp(LeftElbowHint, Vector3.Scale(shown.Elbow, new Vector3(-1f, 1f, 1f)), share));

            Transform wrist = bones[Prefix + "L_Hand"];
            Placement place = new Placement(wrist.position, wrist.rotation * Quaternion.Inverse(handRests[0])) * grip.Inverse;
            leftHolder.localPosition = place.Position;
            leftHolder.localRotation = place.Rotation * GunRig.ModelFacing;
        }

        // Silahın kamera uzayındaki yeri, sağ eldeymiş gibi; soldaki sonradan aynalanır
        private Placement DualPlace(GunHandling hand, int index, float strength)
        {
            float side = index == 1 ? 1f : -1f;
            // Yürürken kollar sırayla öne gider, dururken nefesle hafif ayrı oynar
            float swing = armSwing * side * 0.018f * (1f - 0.4f * sprintBlend);
            float breath = Mathf.Sin(Time.time * 1.5f + index * 1.9f) * 0.0022f;
            Vector3 grip = hand.RightGrip.Position;
            Vector3 hip = DualHip + new Vector3(DualApart, breath, swing);
            float power = handKicks[index] * strength * DualKick;

            return new Placement(hip, Quaternion.identity)
                * Placement.Around(
                    grip,
                    new Vector3(0.12f * power, 0.35f * power, -power),
                    DualTilt + new Vector3(-power * 230f, power * 45f, -power * 40f))
                * hand.Gun;
        }

        private void HoldPistol(int hand, HandGrip grip, Quaternion[] resting, float release)
        {
            Quaternion[] fingers = FingersOf(grip, hand);
            for (int i = 0; i < fingers.Length; i++)
            {
                Quaternion rotation = fingers[i];
                int joint = i - 3;
                if (joint >= 0 && joint < 3)
                    rotation = Quaternion.Slerp(resting[joint], rotation, handTriggers[hand]);
                if (release > 0f)
                    rotation = Quaternion.Slerp(rotation, restRotations[handFingers[hand][i]], release);
                handFingers[hand][i].localRotation = rotation;
            }
        }

        private static Vector3 Mirror(Vector3 point) => new Vector3(-point.x, point.y, point.z);

        private static Quaternion Mirror(Quaternion turn) => new Quaternion(turn.x, -turn.y, -turn.z, turn.w);

        private static Placement Mirror(Placement place) =>
            new Placement(Mirror(place.Position), Mirror(place.Rotation));

        private static HandGrip Mirror(HandGrip grip)
        {
            if (Mirrored.TryGetValue(grip, out HandGrip found))
                return found;
            return Mirrored[grip] = new HandGrip(
                Mirror(grip.Position), Mirror(grip.Rotation), MirrorAngles(grip.Fingers), MirrorAngles(grip.RestingIndex));
        }

        private static Vector3[] MirrorAngles(Vector3[] angles) =>
            System.Array.ConvertAll(angles, a => new Vector3(a.x, -a.y, -a.z));
    }
}
