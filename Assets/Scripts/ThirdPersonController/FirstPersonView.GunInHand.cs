using DotGalacticos.Guns;
using DotGalacticos.Melee;
using UnityEngine;

namespace DotGalacticos
{
    // Silah eldeyken yakın dövüş: kolları boş eldeki gibi MeleeArms yürütür, silah sağ yumrukta kalır ve onunla gider.
    // Sol el boşalır (yaka, kafa tutar) ya da LeftOnGun ile silahta kalır. Kapalıyken nişan ve ateş duruşu değişmez.
    public partial class FirstPersonView
    {
        private const float IntoHand = 0.15f;
        private const float OutOfHand = 0.3f;

        // Açıkken kollar MeleeArms'ındır; geçiş yumuşaktır
        public bool GunInHand { get; set; }

        // 1: sol el silahın üstünde (iki elle tutulan uzun silah), 0: boşta
        public float LeftOnGun { get; set; }

        private float inHand;
        private float leftOnGun;
        private float InHandShare => gun != null ? Mathf.SmoothStep(0f, 1f, inHand) : 0f;

        // Namlu ucu ve dipçiğin arkası, silahın uzayında (metre)
        private Vector3 muzzle;
        private Vector3 butt;

        public Vector3 Muzzle => muzzle;
        public Vector3 Butt => butt;

        // Sol eldeki ikinci tabancanınkiler
        private Vector3 leftMuzzle;
        private Vector3 leftButt;
        public Vector3 LeftMuzzle => leftMuzzle;
        public Vector3 LeftButt => leftButt;

        // Elin düşmana dokunma payı: silah tutan el temas aramaz
        public float FreeHand(bool right) =>
            fingerJoints == null ? 0f
            : gun == null ? 1f
            : right || leftGun != null ? 0f
            : InHandShare * (1f - leftOnGun);

        private void UpdateGunInHand(float deltaTime)
        {
            if (gun == null || throwTime >= 0f)
                GunInHand = false;
            inHand = Mathf.MoveTowards(inHand, GunInHand ? 1f : 0f, deltaTime / (GunInHand ? IntoHand : OutOfHand));
            leftOnGun = Approach(leftOnGun, inHand > 0f ? LeftOnGun : 0f, 16f, deltaTime);
        }

        // Modellerin uçlarından ölçüldü (metre; z namlu yönü). Tabancada kabzanın altı vurur.
        private void ReadGunEnds()
        {
            EndsOf(gun.Type, out muzzle, out butt);
            if (leftGun != null)
                EndsOf(leftGun.Type, out leftMuzzle, out leftButt);
        }

        private static void EndsOf(GunType type, out Vector3 muzzle, out Vector3 butt)
        {
            switch (type)
            {
                case GunType.Rifle:
                    muzzle = new Vector3(-0.004f, 0.091f, 0.479f);
                    butt = new Vector3(-0.004f, -0.09f, -0.486f);
                    break;
                case GunType.Shotgun:
                    muzzle = new Vector3(-0.04f, 0.04f, 0.283f);
                    butt = new Vector3(-0.04f, -0.06f, -0.343f);
                    break;
                case GunType.Kar98:
                    muzzle = new Vector3(0f, 0.038f, 0.845f);
                    butt = new Vector3(0f, -0.06f, -0.233f);
                    break;
                case GunType.M1911:
                    muzzle = new Vector3(0f, 0.117f, 0.147f);
                    butt = new Vector3(0f, 0.005f, -0.04f);
                    break;
                case GunType.G18:
                    muzzle = new Vector3(0f, 0.111f, 0.136f);
                    butt = new Vector3(0f, -0.04f, -0.045f);
                    break;
                default:
                    muzzle = new Vector3(-0.005f, 0.113f, 0.415f);
                    butt = new Vector3(0f, -0.005f, 0.005f);
                    break;
            }
        }

        // Silah rahat tutulurken namlunun gözün önünde vardığı uzaklık (metre)
        public float MuzzleReach => pose.HipPosition.z + muzzle.z;

        // Bilekten namlu ucuna (metre)
        public float BarrelLength => muzzle.z - handling.RightGrip.Position.z;

        // Silahın kendi uzayındaki bir noktası (namlu ucu, dipçik) dünyada "point"e gelsin; sağ elin duruşu döner
        public HandPose HandForGun(Vector3 part, Vector3 point, Vector3 forward, Vector3 up)
        {
            Quaternion camera = Quaternion.Inverse(viewModel.rotation);
            Quaternion rotation = Quaternion.LookRotation(camera * forward, camera * up);
            var place = new Placement(viewModel.InverseTransformPoint(point) - rotation * part, rotation);
            return PoseOf(place * new Placement(handling.RightGrip.Position, handling.RightGrip.Rotation), true, RightElbowHint);
        }

        // Aynısı sol eldeki tabanca için; sol elin duruşu döner
        public HandPose HandForLeftGun(Vector3 part, Vector3 point, Vector3 forward, Vector3 up)
        {
            Quaternion camera = Quaternion.Inverse(viewModel.rotation);
            Quaternion rotation = Quaternion.LookRotation(camera * forward, camera * up);
            var place = new Placement(viewModel.InverseTransformPoint(point) - rotation * part, rotation);
            return PoseOf(place * new Placement(leftGrip.Position, leftGrip.Rotation), false, LeftElbowHint);
        }

        public Vector3 OnLeftGun(Vector3 part) =>
            leftHolder.parent.TransformPoint(leftHolder.localPosition + leftHolder.localRotation * Quaternion.Inverse(GunRig.ModelFacing) * part);

        // Silahın kendi uzayındaki noktanın şu an dünyadaki yeri
        public Vector3 OnGun(Vector3 part) =>
            gunHolder.parent.TransformPoint(gunHolder.localPosition + gunHolder.localRotation * Quaternion.Inverse(GunRig.ModelFacing) * part);

        private static HandPose PoseOf(Placement hand, bool right, Vector3 elbow)
        {
            Vector3 mirror = new Vector3(right ? 1f : -1f, 1f, 1f);
            Vector3 fingers = hand.Rotation * (right ? Vector3.right : Vector3.left);
            return new HandPose
            {
                Wrist = Vector3.Scale(hand.Position - fingers * FirstPersonArms.WristShift, mirror),
                Fingers = Vector3.Scale(fingers, mirror),
                Palm = Vector3.Scale(hand.Rotation * Vector3.down, mirror),
                Elbow = Vector3.Scale(elbow, mirror),
            };
        }

        private static Placement PlacementOf(HandPose hand, bool right)
        {
            Vector3 mirror = new Vector3(right ? 1f : -1f, 1f, 1f);
            Quaternion rotation =
                Quaternion.LookRotation(Vector3.Scale(hand.Fingers, mirror), Vector3.Scale(hand.Palm, mirror))
                * Quaternion.Inverse(Quaternion.LookRotation(right ? Vector3.right : Vector3.left, Vector3.down));
            return new Placement(
                Vector3.Scale(hand.Wrist + hand.Fingers.normalized * FirstPersonArms.WristShift, mirror), rotation);
        }

        // Yakın dövüş başlayınca eller silahtaki yerinden yola çıksın
        private void NoteGunHands(Placement rightHand, Placement leftHand)
        {
            Melee.Follow(true, PoseOf(rightHand, true, RightElbowHint));
            Melee.Follow(false, PoseOf(leftHand, false, LeftElbowHint));
        }

        private void PlaceGunInHand()
        {
            float share = InHandShare;
            viewModel.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            Melee.SettleBody(Time.deltaTime);
            handling.Pose(handling.RightGrip.Position);
            gunBody = PlaceShoulders(
                Quaternion.Slerp(Quaternion.Euler(0f, pose.BodyYaw, 0f), Quaternion.Euler(0f, Melee.BodyYaw, 0f), share),
                Vector3.Lerp(pose.BodyOffset, UnarmedPose.BodyOffset + Melee.BodyPush, share)
            );

            // Sağ el; silah tam olarak elin vardığı yere oturur
            var grip = new Placement(handling.RightGrip.Position, handling.RightGrip.Rotation);
            Placement atHip = leftGun != null
                ? DualPlace(handling, 1, dualKickRight) * grip
                : new Placement(pose.HipPosition, Quaternion.identity) * handling.Gun * grip;
            HandPose shown = Melee.Show(true, PoseOf(atHip, true, RightElbowHint));
            Placement hand = PlacementOf(shown, true);
            // Geri tepme bilekten yukarı atar
            float jump = kick * (5f + 220f * (leftGun != null ? dualKickRight : pose.Kick));
            hand = new Placement(hand.Position + new Vector3(0f, 0.02f, -0.06f) * kick, Quaternion.Euler(-jump, 0f, 0f) * hand.Rotation);
            hand = Placement.Blend(atHip, hand, share);
            PlaceArm("R", rightArm, hand.Position + heft * (0.35f * share), hand.Rotation * handRests[1], Vector3.Lerp(RightElbowHint, shown.Elbow, share));

            Transform wrist = bones[Prefix + "R_Hand"];
            Placement place = new Placement(wrist.position, wrist.rotation * Quaternion.Inverse(handRests[1])) * grip.Inverse;
            gunHolder.localPosition = place.Position;
            gunHolder.localRotation = place.Rotation * GunRig.ModelFacing;

            if (leftGun != null)
            {
                PlaceLeftInHand(share);
                HoldPistol(1, handling.RightGrip, restingIndex, 0f);
                HoldPistol(0, leftGrip, leftRestingIndex, 0f);
                return;
            }

            // Sol el
            Placement onGun = place * handling.Gun.Inverse * handling.LeftWrist;
            HandPose left = Melee.Show(false, PoseOf(onGun, false, LeftElbowHint));
            float free = share * (1f - leftOnGun);
            Placement leftHand = Placement.Blend(onGun, PlacementOf(left, false), free);
            PlaceArm(
                "L", leftArm, leftHand.Position + heft * (0.35f * free), leftHand.Rotation * handRests[0],
                Vector3.Lerp(LeftElbowHint, Vector3.Scale(left.Elbow, new Vector3(-1f, 1f, 1f)), share));

            PlaceFingers();
            if (free <= 0f)
                return;
            int half = fingerJoints.Length / 2;
            float fist = Melee.Fist * (1f - Melee.LeftOpen);
            for (int i = 0; i < half; i++)
            {
                Quaternion loose = Quaternion.Slerp(
                    Quaternion.Slerp(looseHand[half + i], fistHand[half + i], fist), openHand[half + i], Melee.Palm);
                handFingers[0][i].localRotation = Quaternion.Slerp(handFingers[0][i].localRotation, loose, free);
            }
        }
    }
}
