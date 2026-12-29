using System.Collections.Generic;
using UnityEngine;

namespace Gelibolu.Actors
{
    // Yerden kalkma hareketi. Hazır klip kullanılmaz: gövdenin izleyeceği yol anahtar pozlarla burada yazılıdır,
    // kollar ve bacaklar yere basılan noktalara göre çözülür. Böylece el ve ayak basarken kaymaz.
    // Yüzüstü: ellerle itme, dört ayak, tek diz, ayağa kalkma. Sırtüstü: doğrulup oturma, tek diz, ayağa kalkma.
    // Uzunluklar bacak boyu cinsinden; x sağ, y yukarı, z ileri. Sağ ayak z = 0'da yere basar ve orada kalır.
    internal sealed class GetUpPose
    {
        struct Key
        {
            public float Time;
            public Vector3 Hips, HipsTurn;      // yer; öne eğim, dönüş, yana yatma
            public Vector3 Spine, Head;         // kalçaya göre bükülme
            public Vector3 LeftHand, RightHand; // bilek
            public Vector3 LeftElbow, RightElbow;
            public float LeftFlat, RightFlat;   // 1: avuç yerde, 0: el serbest
            public Vector3 LeftFoot, RightFoot; // ayak bileği
            public float LeftPitch, RightPitch; // ayak ucunun aşağı dönmesi; 0 düz basar
            public Vector3 LeftKnee, RightKnee;
        }

        static Vector3 V(float x, float y, float z) => new Vector3(x, y, z);

        static readonly Key[] FaceDown =
        {
            new Key { Time = 0f, Hips = V(0f, .15f, -.62f), HipsTurn = V(88f, 0f, 0f), Spine = V(0f, 0f, 0f), Head = V(0f, 25f, 0f),
                LeftHand = V(-.34f, .07f, -.02f), RightHand = V(.36f, .07f, -.1f), LeftElbow = V(-1f, .5f, -.4f), RightElbow = V(1f, .5f, -.4f), LeftFlat = 1f, RightFlat = 1f,
                LeftFoot = V(-.14f, .13f, -1.6f), RightFoot = V(.16f, .13f, -1.58f), LeftPitch = 150f, RightPitch = 150f, LeftKnee = V(-.3f, -1f, 0f), RightKnee = V(.3f, -1f, 0f) },
            new Key { Time = .55f, Hips = V(.01f, .18f, -.62f), HipsTurn = V(78f, 0f, 4f), Spine = V(-34f, 0f, 0f), Head = V(8f, 8f, 0f),
                LeftHand = V(-.34f, .07f, -.02f), RightHand = V(.36f, .07f, -.1f), LeftElbow = V(-.7f, .4f, -1f), RightElbow = V(.7f, .4f, -1f), LeftFlat = 1f, RightFlat = 1f,
                LeftFoot = V(-.14f, .13f, -1.6f), RightFoot = V(.16f, .13f, -1.45f), LeftPitch = 150f, RightPitch = 140f, LeftKnee = V(-.3f, -1f, 0f), RightKnee = V(.8f, -1f, 0f) },
            new Key { Time = 1.15f, Hips = V(0f, .58f, -.62f), HipsTurn = V(66f, 0f, -3f), Spine = V(8f, 0f, 0f), Head = V(12f, 0f, 0f),
                LeftHand = V(-.34f, .07f, -.02f), RightHand = V(.36f, .07f, -.1f), LeftElbow = V(-.7f, .2f, -1f), RightElbow = V(.7f, .2f, -1f), LeftFlat = 1f, RightFlat = 1f,
                LeftFoot = V(-.14f, .12f, -1.12f), RightFoot = V(.16f, .16f, -.95f), LeftPitch = 110f, RightPitch = 95f, LeftKnee = V(-.1f, -.6f, 1f), RightKnee = V(.25f, -.4f, 1f) },
            new Key { Time = 1.7f, Hips = V(-.02f, .62f, -.42f), HipsTurn = V(46f, 0f, -5f), Spine = V(18f, 0f, 0f), Head = V(-8f, 0f, 0f),
                LeftHand = V(-.34f, .07f, -.02f), RightHand = V(.2f, .56f, .04f), LeftElbow = V(-.8f, .2f, -1f), RightElbow = V(1f, .2f, -.6f), LeftFlat = 1f, RightFlat = 0f,
                LeftFoot = V(-.14f, .17f, -.93f), RightFoot = V(.14f, .1f, 0f), LeftPitch = 78f, RightPitch = 0f, LeftKnee = V(-.1f, -.6f, 1f), RightKnee = V(.2f, .3f, 1f) },
            Kneel(2.15f), Rise(2.65f), Stand(3.15f),
        };

        static readonly Key[] FaceUp =
        {
            new Key { Time = 0f, Hips = V(0f, .15f, -.98f), HipsTurn = V(-88f, 0f, 0f), Spine = V(0f, 0f, 0f), Head = V(12f, 15f, 0f),
                LeftHand = V(-.42f, .08f, -1.0f), RightHand = V(.4f, .08f, -1.05f), LeftElbow = V(-1f, .1f, -.4f), RightElbow = V(1f, .1f, -.4f), LeftFlat = 1f, RightFlat = 0f,
                LeftFoot = V(-.16f, .12f, 0f), RightFoot = V(.14f, .1f, .0f), LeftPitch = -45f, RightPitch = -35f, LeftKnee = V(-.4f, 1f, 0f), RightKnee = V(.2f, 1f, 0f) },
            new Key { Time = .5f, Hips = V(0f, .15f, -.8f), HipsTurn = V(-66f, 0f, 6f), Spine = V(34f, 0f, 0f), Head = V(34f, 0f, 0f),
                LeftHand = V(-.42f, .07f, -1.12f), RightHand = V(.3f, .2f, -.62f), LeftElbow = V(-.6f, .1f, -1f), RightElbow = V(1f, .1f, -.5f), LeftFlat = 1f, RightFlat = 0f,
                LeftFoot = V(-.18f, .12f, -.02f), RightFoot = V(.14f, .1f, 0f), LeftPitch = -25f, RightPitch = 0f, LeftKnee = V(-.5f, 1f, 0f), RightKnee = V(.2f, 1f, .2f) },
            new Key { Time = 1.0f, Hips = V(-.03f, .16f, -.62f), HipsTurn = V(-14f, -8f, 8f), Spine = V(30f, 0f, 0f), Head = V(6f, 0f, 0f),
                LeftHand = V(-.42f, .07f, -.86f), RightHand = V(.2f, .5f, -.14f), LeftElbow = V(-.5f, .2f, -1f), RightElbow = V(1f, .1f, -.4f), LeftFlat = 1f, RightFlat = 0f,
                LeftFoot = V(-.02f, .15f, -.32f), RightFoot = V(.14f, .1f, 0f), LeftPitch = 30f, RightPitch = 0f, LeftKnee = V(-1f, .25f, .5f), RightKnee = V(.25f, .6f, .6f) },
            new Key { Time = 1.5f, Hips = V(-.06f, .51f, -.44f), HipsTurn = V(32f, -10f, 6f), Spine = V(26f, 0f, 0f), Head = V(-6f, 0f, 0f),
                LeftHand = V(-.42f, .07f, -.4f), RightHand = V(.2f, .56f, .02f), LeftElbow = V(-.6f, .2f, -1f), RightElbow = V(1f, .2f, -.5f), LeftFlat = 1f, RightFlat = 0f,
                LeftFoot = V(-.1f, .17f, -.74f), RightFoot = V(.14f, .1f, 0f), LeftPitch = 95f, RightPitch = 0f, LeftKnee = V(-.7f, -.4f, 1f), RightKnee = V(.25f, .4f, 1f) },
            Kneel(2.0f), Rise(2.5f), Stand(3.0f),
        };

        // Sol diz yerde, sağ ayak basıyor; sağ el dizden destek alır
        static Key Kneel(float time) => new Key
        {
            Time = time, Hips = V(-.01f, .68f, -.3f), HipsTurn = V(30f, 0f, -3f), Spine = V(20f, 0f, 0f), Head = V(-14f, 0f, 0f),
            LeftHand = V(-.2f, .5f, .02f), RightHand = V(.2f, .58f, .06f), LeftElbow = V(-1f, .1f, -.7f), RightElbow = V(1f, .2f, -.6f),
            LeftFoot = V(-.14f, .2f, -.72f), RightFoot = V(.14f, .1f, 0f), LeftPitch = 62f, RightPitch = 0f, LeftKnee = V(-.1f, -.3f, 1f), RightKnee = V(.2f, .2f, 1f),
        };

        static Key Rise(float time) => new Key
        {
            Time = time, Hips = V(.03f, 1f, -.1f), HipsTurn = V(28f, 0f, 2f), Spine = V(18f, 0f, 0f), Head = V(-14f, 0f, 0f),
            LeftHand = V(-.26f, .72f, .1f), RightHand = V(.25f, .72f, .14f), LeftElbow = V(-1f, 0f, -.8f), RightElbow = V(1f, 0f, -.8f),
            LeftFoot = V(-.14f, .2f, -.38f), RightFoot = V(.14f, .1f, 0f), LeftPitch = 38f, RightPitch = 0f, LeftKnee = V(-.1f, 0f, 1f), RightKnee = V(.15f, 0f, 1f),
        };

        static Key Stand(float time) => new Key
        {
            Time = time, Hips = V(0f, 1.2f, -.01f), HipsTurn = V(8f, 0f, 0f), Spine = V(8f, 0f, 0f), Head = V(-4f, 0f, 0f),
            LeftHand = V(-.32f, .98f, .08f), RightHand = V(.32f, .98f, .08f), LeftElbow = V(-.8f, 0f, -1f), RightElbow = V(.8f, 0f, -1f),
            LeftFoot = V(-.13f, .1f, 0f), RightFoot = V(.14f, .1f, 0f), LeftKnee = V(-.1f, 0f, 1f), RightKnee = V(.1f, 0f, 1f),
        };

        // Son pozdan alttaki duruş animasyonuna geçiş
        const float Settle = .5f;

        static readonly HumanBodyBones[] Driven =
        {
            HumanBodyBones.Hips, HumanBodyBones.Spine, HumanBodyBones.Chest, HumanBodyBones.UpperChest, HumanBodyBones.Neck, HumanBodyBones.Head,
            HumanBodyBones.LeftShoulder, HumanBodyBones.LeftUpperArm, HumanBodyBones.LeftLowerArm, HumanBodyBones.LeftHand,
            HumanBodyBones.RightShoulder, HumanBodyBones.RightUpperArm, HumanBodyBones.RightLowerArm, HumanBodyBones.RightHand,
            HumanBodyBones.LeftUpperLeg, HumanBodyBones.LeftLowerLeg, HumanBodyBones.LeftFoot, HumanBodyBones.LeftToes,
            HumanBodyBones.RightUpperLeg, HumanBodyBones.RightLowerLeg, HumanBodyBones.RightFoot, HumanBodyBones.RightToes,
        };

        readonly Transform actor;
        readonly Key[] keys;
        readonly Transform[] bones = new Transform[(int)HumanBodyBones.LastBone];
        // Kemiklerin T-pozdaki dönüşü, karakterin kendi ekseninde
        readonly Quaternion[] reference = new Quaternion[(int)HumanBodyBones.LastBone];
        readonly Vector3[] referenceDirection = new Vector3[(int)HumanBodyBones.LastBone];
        readonly Quaternion[] animated = new Quaternion[Driven.Length];
        readonly ArmReach arms;
        readonly float leg;

        public float Duration => keys[keys.Length - 1].Time + Settle;

        GetUpPose(Animator animator, Transform actor, ArmReach arms, bool faceUp)
        {
            this.actor = actor; this.arms = arms;
            keys = faceUp ? FaceUp : FaceDown;
            var pose = new Dictionary<string, Quaternion>();
            foreach (SkeletonBone bone in animator.avatar.humanDescription.skeleton) pose[bone.name] = bone.rotation;
            foreach (HumanBodyBones bone in Driven)
            {
                Transform t = bones[(int)bone] = animator.GetBoneTransform(bone);
                if (t == null) continue;
                Quaternion rotation = Quaternion.identity;
                for (Transform p = t; p != null && p != animator.transform; p = p.parent)
                    rotation = (pose.TryGetValue(p.name, out Quaternion local) ? local : p.localRotation) * rotation;
                reference[(int)bone] = rotation;
            }
            Direction(HumanBodyBones.LeftUpperArm, HumanBodyBones.LeftLowerArm); Direction(HumanBodyBones.LeftLowerArm, HumanBodyBones.LeftHand);
            Direction(HumanBodyBones.RightUpperArm, HumanBodyBones.RightLowerArm); Direction(HumanBodyBones.RightLowerArm, HumanBodyBones.RightHand);
            Direction(HumanBodyBones.LeftUpperLeg, HumanBodyBones.LeftLowerLeg); Direction(HumanBodyBones.LeftLowerLeg, HumanBodyBones.LeftFoot);
            Direction(HumanBodyBones.RightUpperLeg, HumanBodyBones.RightLowerLeg); Direction(HumanBodyBones.RightLowerLeg, HumanBodyBones.RightFoot);
            leg = LegLength(animator);
        }

        /// <summary>Eksik kemik varsa null döner; o zaman hazır klip oynar.</summary>
        public static GetUpPose Create(Animator animator, Transform actor, ArmReach arms, bool faceUp)
        {
            if (animator == null || !animator.isHuman || arms == null || arms.Hand(true) == null || arms.Hand(false) == null) return null;
            var skeleton = animator.avatar.humanDescription.skeleton;
            if (skeleton == null || skeleton.Length == 0) return null;
            return new GetUpPose(animator, actor, arms, faceUp);
        }

        static float LegLength(Animator animator)
        {
            Vector3 hip = animator.GetBoneTransform(HumanBodyBones.LeftUpperLeg).position, knee = animator.GetBoneTransform(HumanBodyBones.LeftLowerLeg).position,
                foot = animator.GetBoneTransform(HumanBodyBones.LeftFoot).position;
            return Vector3.Distance(hip, knee) + Vector3.Distance(knee, foot);
        }

        /// <summary>İlk pozda kalçanın köke göre yeri (metre) ve başın yönü: yüzüstüyken ileri, sırtüstüyken geri.</summary>
        public static Vector3 StartHips(Animator animator, bool faceUp) => (faceUp ? FaceUp : FaceDown)[0].Hips * LegLength(animator);

        void Direction(HumanBodyBones bone, HumanBodyBones child)
        {
            if (bones[(int)bone] == null || bones[(int)child] == null) return;
            // Kemik çocuğuna doğru uzanır; yön kemiğin kendi ekseninde sabittir
            referenceDirection[(int)bone] = reference[(int)bone] * bones[(int)bone].InverseTransformPoint(bones[(int)child].position).normalized;
        }

        public void Evaluate(float time)
        {
            for (int i = 0; i < Driven.Length; i++)
                if (bones[(int)Driven[i]] != null) animated[i] = bones[(int)Driven[i]].localRotation;
            Transform hips = bones[(int)HumanBodyBones.Hips];
            Vector3 animatedHips = hips.position;

            Pose(Sample(time));

            float settle = Mathf.SmoothStep(0f, 1f, (time - keys[keys.Length - 1].Time) / Settle);
            if (settle <= 0f) return;
            hips.position = Vector3.Lerp(hips.position, animatedHips, settle);
            for (int i = 0; i < Driven.Length; i++)
            {
                Transform bone = bones[(int)Driven[i]];
                if (bone != null) bone.localRotation = Quaternion.Slerp(bone.localRotation, animated[i], settle);
            }
        }

        void Pose(Key key)
        {
            Transform hips = bones[(int)HumanBodyBones.Hips];
            Quaternion pelvis = Quaternion.Euler(key.HipsTurn);
            Turn(HumanBodyBones.Hips, pelvis);
            hips.position = World(key.Hips);

            int joints = (bones[(int)HumanBodyBones.Chest] != null ? 1 : 0) + (bones[(int)HumanBodyBones.UpperChest] != null ? 1 : 0) + 1;
            Quaternion bend = Quaternion.Euler(key.Spine / joints), trunk = pelvis * bend;
            Turn(HumanBodyBones.Spine, trunk);
            if (bones[(int)HumanBodyBones.Chest] != null) Turn(HumanBodyBones.Chest, trunk *= bend);
            if (bones[(int)HumanBodyBones.UpperChest] != null) Turn(HumanBodyBones.UpperChest, trunk *= bend);
            Quaternion half = Quaternion.Euler(key.Head * .5f);
            Turn(HumanBodyBones.Neck, trunk * half);
            Turn(HumanBodyBones.Head, trunk * half * half);
            Turn(HumanBodyBones.LeftShoulder, trunk);
            Turn(HumanBodyBones.RightShoulder, trunk);

            Limb(HumanBodyBones.LeftUpperLeg, HumanBodyBones.LeftLowerLeg, HumanBodyBones.LeftFoot, World(key.LeftFoot), key.LeftKnee, Vector3.forward);
            Limb(HumanBodyBones.RightUpperLeg, HumanBodyBones.RightLowerLeg, HumanBodyBones.RightFoot, World(key.RightFoot), key.RightKnee, Vector3.forward);
            Foot(HumanBodyBones.LeftFoot, HumanBodyBones.LeftToes, key.LeftPitch, -8f);
            Foot(HumanBodyBones.RightFoot, HumanBodyBones.RightToes, key.RightPitch, 8f);

            Limb(HumanBodyBones.LeftUpperArm, HumanBodyBones.LeftLowerArm, HumanBodyBones.LeftHand, World(key.LeftHand), key.LeftElbow, Vector3.back);
            Limb(HumanBodyBones.RightUpperArm, HumanBodyBones.RightLowerArm, HumanBodyBones.RightHand, World(key.RightHand), key.RightElbow, Vector3.back);
            Palm(true, key.LeftFlat);
            Palm(false, key.RightFlat);
        }

        Vector3 World(Vector3 point) => actor.position + actor.rotation * (point * leg);

        void Turn(HumanBodyBones bone, Quaternion turn)
        {
            Transform t = bones[(int)bone];
            if (t != null) t.rotation = actor.rotation * turn * reference[(int)bone];
        }

        // Üst kemik, orta eklem ve uç: uç hedefe gelir, orta eklem pole yönüne açılır
        void Limb(HumanBodyBones upperBone, HumanBodyBones lowerBone, HumanBodyBones endBone, Vector3 goal, Vector3 pole, Vector3 referenceFront)
        {
            Transform upper = bones[(int)upperBone], lower = bones[(int)lowerBone], end = bones[(int)endBone];
            float a = Vector3.Distance(upper.position, lower.position), b = Vector3.Distance(lower.position, end.position);
            Vector3 toGoal = goal - upper.position;
            float distance = Mathf.Clamp(toGoal.magnitude, Mathf.Abs(a - b) + .02f, (a + b) * .998f);
            Vector3 line = toGoal.normalized;
            Vector3 side = Vector3.ProjectOnPlane(actor.rotation * pole, line).normalized;
            float along = (a * a - b * b + distance * distance) / (2f * distance);
            Vector3 joint = line * along + side * Mathf.Sqrt(Mathf.Max(0f, a * a - along * along));
            Vector3 upperWay = joint.normalized, lowerWay = (line * distance - joint).normalized;
            Vector3 hinge = Vector3.Cross(side, line).normalized;
            Align(upperBone, upperWay, Vector3.Cross(upperWay, hinge), referenceFront);
            Align(lowerBone, lowerWay, Vector3.Cross(lowerWay, hinge), referenceFront);
        }

        void Align(HumanBodyBones bone, Vector3 way, Vector3 front, Vector3 referenceFront)
            => bones[(int)bone].rotation = Quaternion.LookRotation(way, front)
                * Quaternion.Inverse(Quaternion.LookRotation(referenceDirection[(int)bone], referenceFront)) * reference[(int)bone];

        void Foot(HumanBodyBones foot, HumanBodyBones toes, float pitch, float outward)
        {
            Turn(foot, Quaternion.Euler(pitch, outward, 0f));
            // Topuk kalkınca parmaklar yerde düz kalır
            if (pitch > 0f && pitch < 90f) Turn(toes, Quaternion.Euler(Mathf.Max(0f, pitch - 55f), outward, 0f));
        }

        void Palm(bool left, float flat)
        {
            Transform hand = arms.Hand(left), finger = arms.Finger(left), forearm = bones[(int)(left ? HumanBodyBones.LeftLowerArm : HumanBodyBones.RightLowerArm)];
            HumanBodyBones bone = left ? HumanBodyBones.LeftHand : HumanBodyBones.RightHand, lower = left ? HumanBodyBones.LeftLowerArm : HumanBodyBones.RightLowerArm;
            // Serbest el ön kolun devamında durur
            hand.rotation = forearm.rotation * Quaternion.Inverse(reference[(int)lower]) * reference[(int)bone];
            if (flat <= 0f || finger == null) return;
            Vector3 along = (finger.position - hand.position).normalized, palm = arms.PalmFacing(left);
            Vector3 way = (hand.position - forearm.position).normalized;
            Vector3 fingers = Vector3.ProjectOnPlane(actor.rotation * new Vector3(left ? -.35f : .35f, 0f, 1f), Vector3.up).normalized;
            // Avucun dönüşünün çoğunu bilek değil ön kol yapar
            float twist = Vector3.SignedAngle(Vector3.ProjectOnPlane(palm, way), Vector3.ProjectOnPlane(Vector3.down, way), way);
            Quaternion roll = Quaternion.AngleAxis(Mathf.Clamp(twist, -80f, 80f) * .6f * flat, way);
            forearm.rotation = roll * forearm.rotation;
            along = (finger.position - hand.position).normalized; palm = arms.PalmFacing(left);
            Quaternion planted = Quaternion.LookRotation(fingers, Vector3.down) * Quaternion.Inverse(Quaternion.LookRotation(along, palm)) * hand.rotation;
            hand.rotation = Quaternion.Slerp(hand.rotation, planted, flat);
        }

        Key Sample(float time)
        {
            int i = 0;
            while (i < keys.Length - 2 && time > keys[i + 1].Time) i++;
            Key a = keys[Mathf.Max(0, i - 1)], b = keys[i], c = keys[i + 1], d = keys[Mathf.Min(keys.Length - 1, i + 2)];
            float t = Mathf.Clamp01((time - b.Time) / (c.Time - b.Time));
            float F(float w, float x, float y, float z) => Curve(a.Time, b.Time, c.Time, d.Time, w, x, y, z, t);
            Vector3 P(Vector3 w, Vector3 x, Vector3 y, Vector3 z) => new Vector3(F(w.x, x.x, y.x, z.x), F(w.y, x.y, y.y, z.y), F(w.z, x.z, y.z, z.z));
            var key = new Key
            {
                Hips = P(a.Hips, b.Hips, c.Hips, d.Hips), HipsTurn = P(a.HipsTurn, b.HipsTurn, c.HipsTurn, d.HipsTurn),
                Spine = P(a.Spine, b.Spine, c.Spine, d.Spine), Head = P(a.Head, b.Head, c.Head, d.Head),
                LeftHand = P(a.LeftHand, b.LeftHand, c.LeftHand, d.LeftHand), RightHand = P(a.RightHand, b.RightHand, c.RightHand, d.RightHand),
                LeftElbow = P(a.LeftElbow, b.LeftElbow, c.LeftElbow, d.LeftElbow), RightElbow = P(a.RightElbow, b.RightElbow, c.RightElbow, d.RightElbow),
                LeftFlat = F(a.LeftFlat, b.LeftFlat, c.LeftFlat, d.LeftFlat), RightFlat = F(a.RightFlat, b.RightFlat, c.RightFlat, d.RightFlat),
                LeftFoot = P(a.LeftFoot, b.LeftFoot, c.LeftFoot, d.LeftFoot), RightFoot = P(a.RightFoot, b.RightFoot, c.RightFoot, d.RightFoot),
                LeftPitch = F(a.LeftPitch, b.LeftPitch, c.LeftPitch, d.LeftPitch), RightPitch = F(a.RightPitch, b.RightPitch, c.RightPitch, d.RightPitch),
                LeftKnee = P(a.LeftKnee, b.LeftKnee, c.LeftKnee, d.LeftKnee), RightKnee = P(a.RightKnee, b.RightKnee, c.RightKnee, d.RightKnee),
            };
            // Yer değiştiren ayak sürtmez, kalkıp basar
            float lift = Mathf.Sin(t * Mathf.PI) * .16f;
            if (b.LeftKnee.z > .9f) key.LeftFoot.y += lift * Mathf.Min(.5f, Mathf.Abs(c.LeftFoot.z - b.LeftFoot.z));
            key.RightFoot.y += lift * Mathf.Min(.5f, Mathf.Abs(c.RightFoot.z - b.RightFoot.z));
            return key;
        }

        // Anahtarların arasında durmadan akar ama hiçbirini aşmaz; yerdeki el ve ayak bu yüzden sabit kalır
        static float Curve(float ta, float tb, float tc, float td, float a, float b, float c, float d, float t)
        {
            float span = tc - tb, slope = (c - b) / span;
            float before = tb > ta ? (b - a) / (tb - ta) : 0f, after = td > tc ? (d - c) / (td - tc) : 0f;
            float start = before * slope > 0f ? 2f * before * slope / (before + slope) : 0f;
            float finish = after * slope > 0f ? 2f * after * slope / (after + slope) : 0f;
            float t2 = t * t, t3 = t2 * t;
            return (2f * t3 - 3f * t2 + 1f) * b + (t3 - 2f * t2 + t) * span * start + (3f * t2 - 2f * t3) * c + (t3 - t2) * span * finish;
        }
    }
}
