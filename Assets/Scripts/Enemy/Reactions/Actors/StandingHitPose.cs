using Gelibolu.Combat;
using UnityEngine;

namespace Gelibolu.Actors
{
    // Ayakta vurulan düşmanın üst gövdesi ve kolları. İki katman üst üste biner:
    // 1) Darbe: mermi, isabet ettiği yeri kendi yönünde savurur (omuzdan vurulan döner, göğüsten vurulan geriye atılır).
    // 2) Acı: silah iner, el yaraya gider, gövde yaranın üstüne kapanır. Öldüren vuruşta dizler çözülür, kollar boşalır.
    // Ayakları ActorStaggerSteps, düştükten sonrasını fizik gövdesi yönetir.
    internal sealed class StandingHitPose
    {
        readonly Transform actor;
        readonly Transform[] bones;
        readonly ArmReach reach;
        readonly PhysicalReactionController reactions;
        readonly float armLength;
        readonly Quaternion[] arms = new Quaternion[4];

        int hitCount;
        float pain, sag;
        Vector3 lean, leanVelocity; // x: öne eğilme, y: dönme, z: sağa yatma (derece)
        Vector3 hold;
        bool active;

        public StandingHitPose(Transform actor, Transform[] bones, ArmReach reach, PhysicalReactionController reactions)
        {
            this.actor = actor; this.bones = bones; this.reach = reach; this.reactions = reactions;
            armLength = reach.Length;
        }

        Transform Bone(HumanBodyBones bone) => bones[(int)bone];

        public void Reset()
        {
            active = false; pain = sag = 0f;
            lean = leanVelocity = hold = Vector3.zero;
            hitCount = reactions != null ? reactions.HitCount : 0;
        }

        public void Apply(BodyRegion region, Vector3 wound, float weight, ReactionProfile settings, System.Action solveFeet)
        {
            float dt = Mathf.Clamp(Time.deltaTime, 0f, .05f);
            if (!active)
            {
                active = true;
                for (int i = 0; i < 4; i++) { Transform bone = ArmBone(i); if (bone != null) arms[i] = bone.localRotation; }
            }
            Vector3 up = actor.up, right = actor.right, forward = actor.forward;
            Kick(wound, up, right, forward, settings, dt);

            bool leftWound = region == BodyRegion.LeftUpperArm || region == BodyRegion.LeftForearm || region.IsLeftLeg();
            float side = leftWound ? -1f : 1f;
            float collapse = Mathf.SmoothStep(0f, 1f, reactions.GiveWayProgress);
            // Önce darbe görünür, acı refleksi hemen ardından gelir
            float target = reactions.IsHurt ? Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.03f, .22f, reactions.HurtElapsed)) * weight : 0f;
            pain = Mathf.MoveTowards(pain, target, dt / .12f);

            // x: öne kapanma, y: sağa dönme, z: sağa yatma
            Vector3 curl; float drop;
            if (region.IsArm()) { curl = new Vector3(17f, side * 16f, side * 9f); drop = .085f; }
            else if (region.IsLeg()) { curl = new Vector3(38f, side * 8f, side * 13f); drop = .12f; }
            else if (region.IsLowerTrunk()) { curl = new Vector3(44f, 0f, 0f); drop = .11f; }
            else if (region == BodyRegion.Head) { curl = new Vector3(24f, 0f, 0f); drop = .08f; }
            else { curl = new Vector3(27f, 0f, Mathf.Clamp(Vector3.Dot(wound - Chest.position, right) * 60f, -8f, 8f)); drop = .085f; }
            curl += new Vector3(16f, 0f, side * 4f) * collapse;
            // Acıyla soluma: kıpırtısız bir poz donmuş görünür
            curl.x += Mathf.Sin(Time.time * 7.5f) * 1.6f;
            hold = Vector3.Lerp(hold, curl, 1f - Mathf.Exp(-dt * 12f));

            float stance = reactions.IsStumbling ? 1f : 0f;
            if (reactions.IsStumbling && !reactions.WillCollapse)
                stance = Mathf.SmoothStep(0f, 1f, (reactions.StumbleDuration - reactions.StumbleElapsed) / .35f);
            sag = Mathf.Lerp(sag, (drop * pain + .2f * collapse) * stance, 1f - Mathf.Exp(-dt * 14f));
            Transform hips = Bone(HumanBodyBones.Hips);
            Quaternion[] legs = SaveLegs();
            hips.position -= up * (sag * armLength / .5f);
            Turn(hips, up, lean.y * .3f * stance);
            Turn(hips, right, (lean.x * .15f + hold.x * .22f * pain) * stance);
            solveFeet();
            ReleaseLegs(legs, stance);

            Vector3 total = lean + hold * pain;
            Transform spine = Bone(HumanBodyBones.Spine), chest = Bone(HumanBodyBones.Chest), upperChest = Bone(HumanBodyBones.UpperChest);
            float parts = (spine != null ? 1f : 0f) + (chest != null ? 1f : 0f) + (upperChest != null ? 1f : 0f);
            foreach (Transform bone in new[] { spine, chest, upperChest })
            {
                Turn(bone, up, total.y / parts);
                Turn(bone, forward, -total.z / parts);
                Turn(bone, Quaternion.AngleAxis(total.y * .5f, up) * right, total.x / parts);
            }
            // Baş darbede geride kalır, sonra yaraya bakar
            Transform head = Bone(HumanBodyBones.Head);
            Turn(head, up, -lean.y * .45f + (region.IsArm() ? side * 24f : 0f) * pain);
            Turn(head, right, -lean.x * .5f + (region.IsArm() ? 14f : region.IsLeg() ? -6f : -4f) * pain + 14f * collapse);

            Arms(region, wound, leftWound, collapse, up, settings);
            for (int i = 0; i < 4; i++)
            {
                Transform bone = ArmBone(i);
                if (bone == null) continue;
                arms[i] = Quaternion.Slerp(arms[i], bone.localRotation, 1f - Mathf.Exp(-dt * 26f));
                bone.localRotation = arms[i];
            }
        }

        Transform Chest => Bone(HumanBodyBones.UpperChest) ?? Bone(HumanBodyBones.Chest) ?? Bone(HumanBodyBones.Spine);

        // Mermi gövdeye isabet ettiği yerden bir dönme hızı verir; sönümlü yay geri toplar
        void Kick(Vector3 wound, Vector3 up, Vector3 right, Vector3 forward, ReactionProfile settings, float dt)
        {
            if (hitCount != reactions.HitCount)
            {
                hitCount = reactions.HitCount;
                Vector3 push = reactions.LastHitDirection;
                float power = reactions.LastHitPower * settings.FlinchIntensity;
                Vector3 arm = Vector3.ProjectOnPlane(wound - Chest.position, up);
                float twist = Mathf.Clamp(Vector3.Dot(Vector3.Cross(arm, push), up) / .16f, -1f, 1f);
                float high = Mathf.Clamp(Vector3.Dot(wound - Bone(HumanBodyBones.Hips).position, up) / .45f, -.6f, 1f);
                leanVelocity += new Vector3(Vector3.Dot(push, forward) * 560f * high, twist * 900f, Vector3.Dot(push, right) * 560f * high) * power;
                leanVelocity = Vector3.ClampMagnitude(leanVelocity, 1500f);
            }
            int steps = Mathf.Max(1, Mathf.CeilToInt(dt / .008f)); float step = dt / steps;
            for (int i = 0; i < steps; i++)
            {
                leanVelocity += (-lean * 120f - leanVelocity * 13f) * step;
                lean += leanVelocity * step;
            }
        }

        void Arms(BodyRegion region, Vector3 wound, bool leftWound, float collapse, Vector3 up, ReactionProfile settings)
        {
            // Hedefler eğilmiş göğsün yönlerine göre: gövde kapanınca kollar da onunla gider
            Transform chest = Chest;
            Transform leftShoulder = Bone(HumanBodyBones.LeftUpperArm), rightShoulder = Bone(HumanBodyBones.RightUpperArm);
            Vector3 right = (rightShoulder.position - leftShoulder.position).normalized;
            Vector3 torsoUp = Vector3.ProjectOnPlane((leftShoulder.position + rightShoulder.position) * .5f - Bone(HumanBodyBones.Hips).position, right).normalized;
            Vector3 front = Vector3.Cross(right, torsoUp);
            float unit = armLength / .44f;
            float strength = pain * (1f - .55f * collapse);
            Vector3 surface = Vector3.ProjectOnPlane(wound - chest.position, torsoUp);
            surface = (front * 1.2f + (surface.sqrMagnitude > .0001f ? surface.normalized : front)).normalized;
            float grip = settings.HandSurfaceOffset;

            if (region.IsArm())
            {
                float side = leftWound ? -1f : 1f;
                Transform shoulder = leftWound ? leftShoulder : rightShoulder;
                // Yaralı kol gövdeye çekilir, ön kol karnın üstüne düşer
                Vector3 belly = shoulder.position - torsoUp * (.24f * unit) + front * (.17f * unit) - right * (side * .13f * unit);
                Reach(leftWound, belly, right * side * .5f - torsoUp - front * .35f, -front, strength);
                // Kol yer değiştirdi: yaranın yeni yerine uzan
                Transform a = Bone(region == BodyRegion.LeftUpperArm ? HumanBodyBones.LeftUpperArm : region == BodyRegion.RightUpperArm ? HumanBodyBones.RightUpperArm
                    : leftWound ? HumanBodyBones.LeftLowerArm : HumanBodyBones.RightLowerArm);
                Transform b = Bone(region == BodyRegion.LeftUpperArm ? HumanBodyBones.LeftLowerArm : region == BodyRegion.RightUpperArm ? HumanBodyBones.RightLowerArm
                    : leftWound ? HumanBodyBones.LeftHand : HumanBodyBones.RightHand);
                Vector3 bone = b.position - a.position;
                float along = Mathf.Clamp(reactions.WoundAlongBone, .3f, .7f);
                Vector3 outward = (front - right * (side * .25f)).normalized;
                Vector3 clasp = a.position + bone * along + Vector3.ProjectOnPlane(outward, bone.normalized).normalized * (.05f * unit + grip * .4f);
                Reach(!leftWound, clasp, -right * side * .55f - torsoUp * .9f + front * .3f, (a.position + bone * along - clasp).normalized, strength);
                return;
            }
            if (region.IsLeg())
            {
                float side = leftWound ? -1f : 1f;
                bool shin = region != BodyRegion.LeftThigh && region != BodyRegion.RightThigh;
                Transform thigh = Bone(leftWound ? HumanBodyBones.LeftUpperLeg : HumanBodyBones.RightUpperLeg);
                Transform knee = Bone(leftWound ? HumanBodyBones.LeftLowerLeg : HumanBodyBones.RightLowerLeg);
                Vector3 onLeg = Vector3.Lerp(thigh.position, knee.position, shin ? .85f : .5f) + actor.forward * (.09f * unit);
                Reach(leftWound, onLeg, right * side * .7f - front * .3f, -actor.forward, strength);
                // Öteki kol dengede kalmak için yana açılır
                Transform free = leftWound ? rightShoulder : leftShoulder;
                Reach(!leftWound, free.position - right * (side * .27f * unit) - up * (.24f * unit) + actor.forward * (.12f * unit),
                    -up - actor.forward * .5f, -up, strength * .85f);
                return;
            }
            Vector3 palm = wound + surface * grip;
            if (region == BodyRegion.Head)
            {
                Transform head = Bone(HumanBodyBones.Head);
                palm = head.position + front * (.13f * unit) + torsoUp * (.05f * unit);
                surface = front;
            }
            // İki el üst üste: önce yaraya yakın olan, öteki biraz aşağıdan destekler
            bool leftFirst = Vector3.Dot(wound - chest.position, right) > 0f;
            for (int i = 0; i < 2; i++)
            {
                bool left = i == 0;
                float side = left ? -1f : 1f;
                bool first = left == leftFirst;
                Vector3 goal = palm + right * (side * .035f * unit) + (first ? Vector3.zero : surface * (.025f * unit) - torsoUp * (.045f * unit));
                // Yara kendi omzunun dibindeyse kol oraya bükülemez; o el gövdenin ortasına iner
                Transform shoulder = left ? leftShoulder : rightShoulder;
                float near = Mathf.InverseLerp(.75f, .5f, Vector3.Distance(goal, shoulder.position) / armLength);
                Vector3 middle = (leftShoulder.position + rightShoulder.position) * .5f - torsoUp * (.27f * unit) + front * (.15f * unit);
                Reach(left, Vector3.Lerp(goal, middle, near), right * side * .8f - torsoUp * .7f, -surface, strength * (first ? 1f : .92f));
            }
        }

        void Reach(bool left, Vector3 palmGoal, Vector3 elbow, Vector3 palmFacing, float weight)
            => reach.Reach(left, palmGoal, elbow, palmFacing, weight);

        Transform ArmBone(int index) => Bone(index == 0 ? HumanBodyBones.LeftUpperArm : index == 1 ? HumanBodyBones.LeftLowerArm
            : index == 2 ? HumanBodyBones.RightUpperArm : HumanBodyBones.RightLowerArm);

        static readonly HumanBodyBones[] LegBones = { HumanBodyBones.LeftUpperLeg, HumanBodyBones.LeftLowerLeg, HumanBodyBones.LeftFoot,
            HumanBodyBones.RightUpperLeg, HumanBodyBones.RightLowerLeg, HumanBodyBones.RightFoot };
        readonly Quaternion[] legPose = new Quaternion[6];
        Quaternion[] SaveLegs()
        {
            for (int i = 0; i < 6; i++) { Transform bone = Bone(LegBones[i]); if (bone != null) legPose[i] = bone.localRotation; }
            return legPose;
        }
        // Sendeleme biterken ayaklar yerden sıçramadan normal animasyona döner
        void ReleaseLegs(Quaternion[] from, float stance)
        {
            if (stance >= 1f) return;
            for (int i = 0; i < 6; i++) { Transform bone = Bone(LegBones[i]); if (bone != null) bone.localRotation = Quaternion.Slerp(from[i], bone.localRotation, stance); }
        }

        static void Turn(Transform bone, Vector3 axis, float angle)
        {
            if (bone != null) bone.rotation = Quaternion.AngleAxis(angle, axis) * bone.rotation;
        }
    }
}
