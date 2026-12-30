using System.Collections;
using DotGalacticos.Guns;
using UnityEngine;

namespace DotGalacticos.Melee
{
    // Silahla infaz (F). Tabanca: sol el yakaya yapışır, namlu alna dayanır. Uzun silah: namlu karna saplanır, iki büklüm
    // olunca kafasına ateşlenir. Yerdekine yukarıdan. Şarjör boşsa kabza ya da dipçik iner. Yakında lavabo, ocak gibi
    // bir yer varsa kafayı sol el götürür, silah sağ elde kalır (PlayerMelee.Place).
    public partial class PlayerMelee
    {
        // Ele alınan silahın dünyadaki yeri: Part noktası Point'te durur
        private struct GunSpot
        {
            public Vector3 Part;
            public Vector3 Point;
            public Vector3 Forward;
            public Vector3 Up;

            public static GunSpot Lerp(GunSpot a, GunSpot b, float t) =>
                new GunSpot
                {
                    Part = Vector3.Lerp(a.Part, b.Part, t),
                    Point = Vector3.Lerp(a.Point, b.Point, t),
                    Forward = Vector3.Slerp(a.Forward, b.Forward, t),
                    Up = Vector3.Slerp(a.Up, b.Up, t),
                };
        }

        // Silah eldeyken F'nin bitireceği düşman; ekrandaki yazı için
        private EnemyReactions gunVictim;

        // Çevresel infazda silahın taşınmadan vuruşa geçme payı
        private float gunStrike;

        private bool IsArmed => !guns.IsUnarmed && guns.ActiveGun != null;
        // Çevresel infazda kafayı tutacak el; çift tabancada yoktur
        private bool HasFreeHand => IsArmed && !guns.IsDual;
        private bool HasAnyRound => guns.ActiveGun.HasRound || guns.IsDual && guns.LeftGun.HasRound;
        private bool IsLongGun => guns.ActiveGun.Place == GunPlace.FirstHand;

        private bool IsGunReady =>
            IsArmed && !guns.IsThrowing && !shooting.isReloading
            && body.Grounded && !body.IsLeaping && !view.Moves.IsDown;

        private Vector3 Ahead => Quaternion.Euler(0f, view.EyeAngles.y, 0f) * Vector3.forward;
        private Vector3 Aside => Quaternion.Euler(0f, view.EyeAngles.y, 0f) * Vector3.right;

        private HandPose GunHand(GunSpot spot) => view.HandForGun(spot.Part, spot.Point, spot.Forward, spot.Up);

        private HandPose LeftGunHand(GunSpot spot) => view.HandForLeftGun(spot.Part, spot.Point, spot.Forward, spot.Up);

        private void HoldGun(HandPose left, GunSpot spot, float bodyYaw, Vector3 push) => arms.Script(left, GunHand(spot), bodyYaw, push);

        // Dayanmış namludan bir el: kurşun kafadan geçer. Boşsa false döner.
        private bool ShootHead(EnemyReactions enemy, Vector3 way, float amount, bool isLeft = false)
        {
            GunScriptableObject gun = isLeft ? guns.LeftGun : guns.ActiveGun;
            if (!gun.FireTouching())
                return false;
            Vector3 head = enemy.IsDown ? enemy.HeadPoint : enemy.FightPose.SkullPoint;
            CombatEffects.BloodHit(head + way * 0.1f, way, amount);
            CombatEffects.BloodSpit(head - way * 0.1f, -way + Vector3.up * 0.3f, 0.5f * amount);
            CombatEffects.Smoke(isLeft ? view.OnLeftGun(view.LeftMuzzle) : view.OnGun(view.Muzzle));
            handBlood = Mathf.Min(1f, handBlood + 0.2f);
            arms.CameraReturn = 13f;
            arms.PushCamera(new Vector3(IsLongGun ? -4.4f : -2.6f, isLeft ? -0.5f : 0.5f, isLeft ? -0.8f : 0.8f) * settings.Camera);
            return true;
        }

        private int ShotsToHead() => ShotsToHead(guns.ActiveGun);

        private int ShotsToHead(GunScriptableObject gun)
        {
            int shots =
                gun.Type == GunType.G18 ? IsEnraged ? 7 : 4
                : gun.Type == GunType.Rifle ? IsEnraged ? 4 : 2
                : gun.Type == GunType.Kar98 || gun.Type == GunType.Shotgun ? 1
                : IsEnraged ? 3 : 1;
            return Mathf.Min(shots, gun.AmmoConfig.CurrentClipAmmo);
        }

        private float ShotPause()
        {
            GunType type = guns.ActiveGun.Type;
            return type == GunType.G18 ? 0.065f : type == GunType.Rifle ? 0.1f : 0.2f;
        }

        // Kafayı dağıtanlar: pompalı, öfkeliyken bütün uzun silahlar
        private bool Bursts => guns.ActiveGun.Type == GunType.Shotgun || IsLongGun && IsEnraged;

        #region Tabanca

        // Namlu alnında: skull kafanın ortası, press namlunun kafayı geri itme payı (metre)
        private GunSpot OnForehead(EnemyReactions enemy, float press, bool isLeft = false)
        {
            float side = isLeft ? -1f : 1f;
            Vector3 skull = enemy.FightPose.SkullPoint;
            // Yandan gelir: namlunun alna değdiği yer görünür, el yüzü örtmez
            Vector3 way = (Ahead * 0.72f - Aside * (0.68f * side) - Vector3.up * 0.04f).normalized;
            return new GunSpot
            {
                Part = isLeft ? view.LeftMuzzle : view.Muzzle,
                Point = skull + Vector3.up * 0.045f - way * (0.118f - press),
                Forward = way,
                Up = (Vector3.up + Aside * (0.12f * side)).normalized,
            };
        }

        private IEnumerator PointBlank(EnemyReactions enemy)
        {
            if (!guns.ActiveGun.HasRound)
            {
                yield return PistolWhip(enemy);
                yield break;
            }
            // Uzun namlulu tabancada araya mesafe girer
            float distance = 0.6f + 0.55f * view.BarrelLength;
            HandPose rightFrom = arms.Shown(true);
            yield return SeizeCollar(enemy, distance, 0.26f, t => HandPose.Lerp(rightFrom, GunHand(OnForehead(enemy, -0.05f * (1f - t))), Glide(t)));

            // Namlu alnına bastırır, kafası geriye yatar
            FightPose pressed = FightPose.Held;
            pressed.HeadPitch = -20f;
            enemy.FightPose.MoveTo(pressed, 0.2f);
            Play(settings.Flesh, 0.4f, 1.2f);
            float hold = IsEnraged ? 0.2f : 0.42f;
            for (float time = 0f; time < hold; time += Time.deltaTime)
            {
                float t = time / hold;
                KeepHeld(distance, 16f);
                enemy.FightPose.Unsteady = 0.35f * (1f - t);
                Look(enemy.FightPose.SkullPoint - Vector3.up * 0.05f, 11f);
                arms.CameraLean = new Vector3(0.8f, 0f, -1.2f) * (t * settings.Camera);
                HoldGun(ThroatGrip(enemy), OnForehead(enemy, 0.006f * Glide(t)), -6f * t, new Vector3(0f, -0.02f, 0.06f));
                yield return null;
            }
            enemy.FightPose.Unsteady = 0f;
            arms.CameraLean = Vector3.zero;

            GunSpot last = OnForehead(enemy, 0f);
            FightPose shot = FightPose.Pinned;
            shot.HeadPitch = -38f;
            int shots = ShotsToHead();
            for (int i = 0; i < shots; i++)
            {
                ShootHead(enemy, last.Forward, i == 0 ? 1.4f : 0.7f);
                enemy.FightPose.MoveTo(shot, 0.05f);
                float pause = i < shots - 1 ? ShotPause() : 0.07f;
                for (float time = 0f; time < pause; time += Time.deltaTime)
                {
                    KeepHeld(distance, 10f);
                    HoldGun(ThroatGrip(enemy), last, -6f, new Vector3(0f, -0.02f, 0.06f));
                    yield return null;
                }
            }
            HandPose grip = ThroatGrip(enemy);
            held = null;
            enemy.Finish(last.Forward + Vector3.down * 0.3f, 34f, false);
            Reward();
            yield return LetFall(grip, last);
        }

        // Kabza şakağın yanında kalkık / şakağa inmiş
        private GunSpot GripRaised(EnemyReactions enemy, bool isLeft)
        {
            Vector3 aside = isLeft ? -Aside : Aside;
            return new GunSpot
            {
                Part = isLeft ? view.LeftButt : view.Butt,
                Point = enemy.FightPose.SkullPoint + aside * 0.24f + Vector3.up * 0.12f - Ahead * 0.2f,
                Forward = (Ahead * 0.35f + Vector3.up * 0.9f - aside * 0.1f).normalized,
                Up = (aside * 0.35f + Vector3.up * 0.35f - Ahead * 0.85f).normalized,
            };
        }

        private GunSpot GripStruck(EnemyReactions enemy, bool isLeft)
        {
            Vector3 aside = isLeft ? -Aside : Aside;
            return new GunSpot
            {
                Part = isLeft ? view.LeftButt : view.Butt,
                Point = enemy.FightPose.SkullPoint + aside * 0.1f - Ahead * 0.07f + Vector3.up * 0.06f,
                Forward = (Ahead * 0.7f + Vector3.up * 0.45f - aside * 0.4f).normalized,
                Up = (aside * 0.85f + Vector3.up * 0.45f - Ahead * 0.25f).normalized,
            };
        }

        // Boş silah: sol el yakada, kabza şakağa iner
        private IEnumerator PistolWhip(EnemyReactions enemy)
        {
            const float distance = 0.7f;
            GunSpot Raised() => GripRaised(enemy, false);
            GunSpot Struck() => GripStruck(enemy, false);

            guns.ActiveGun.DryFire();
            HandPose rightFrom = arms.Shown(true);
            yield return SeizeCollar(enemy, distance, 0.3f, t => HandPose.Lerp(rightFrom, GunHand(Raised()), Glide(t)));
            int blows = IsEnraged ? 4 : 3;
            for (int blow = 0; blow < blows; blow++)
            {
                bool isLast = blow == blows - 1;
                Play(settings.Whoosh, 0.7f, 0.95f);
                const float fall = 0.1f;
                for (float time = 0f; time < fall; time += Time.deltaTime)
                {
                    float t = Mathf.Pow(time / fall, 1.7f);
                    KeepHeld(distance, 16f);
                    HoldGun(ThroatGrip(enemy), GunSpot.Lerp(Raised(), Struck(), t), Mathf.Lerp(10f, -16f, t), new Vector3(0f, -0.02f, 0.1f * t));
                    yield return null;
                }
                GunSpot hit = Struck();
                float force = isLast ? 1.5f : 1f;
                arms.CameraReturn = 14f;
                arms.PushCamera(new Vector3(2f, -2.6f, 2f) * (force * settings.Camera));
                Play(settings.Bone, 1f, isLast ? 0.7f : 0.95f);
                Play(settings.Flesh, 0.9f, 0.85f);
                CombatEffects.BloodHit(hit.Point, -Aside + Vector3.up * 0.2f, 0.6f * force);
                handBlood = Mathf.Min(1f, handBlood + 0.1f);
                FightPose dazed = FightPose.Held;
                dazed.HeadYaw = 34f;
                dazed.HeadPitch = 12f + 8f * blow;
                dazed.Tilt = -6f - 4f * blow;
                enemy.FightPose.MoveTo(dazed, 0.07f, 0.7f);
                GunSpot through = hit;
                through.Point += -Aside * 0.02f - Vector3.up * 0.05f;
                float stay = isLast ? 0.09f : 0.06f;
                for (float time = 0f; time < stay; time += Time.deltaTime)
                {
                    KeepHeld(distance, 16f);
                    HoldGun(ThroatGrip(enemy), GunSpot.Lerp(hit, through, time / stay), -16f, new Vector3(0f, -0.02f, 0.1f));
                    yield return null;
                }
                if (isLast)
                {
                    HandPose grip = ThroatGrip(enemy);
                    held = null;
                    enemy.Finish(-Aside + Vector3.down * 0.6f, 18f, false);
                    Reward();
                    yield return LetFall(grip, through);
                    yield break;
                }
                float rise = IsEnraged ? 0.16f : 0.22f;
                for (float time = 0f; time < rise; time += Time.deltaTime)
                {
                    float t = Glide(time / rise);
                    KeepHeld(distance, 16f);
                    Look(enemy.HeadPoint - Vector3.up * 0.08f, 9f);
                    HoldGun(ThroatGrip(enemy), GunSpot.Lerp(through, Raised(), t), Mathf.Lerp(-16f, 10f, t), new Vector3(0f, -0.02f, 0.1f * (1f - t)));
                    yield return null;
                }
            }
        }

        // Sol el yakaya yapışır; sağ elin yolunu çağıran verir (0-1)
        private IEnumerator SeizeCollar(EnemyReactions enemy, float distance, float seconds, System.Func<float, HandPose> right)
        {
            view.GunInHand = true;
            view.LeftOnGun = 0f;
            grasp = 0.6f;
            HandPose leftFrom = arms.GripWeight > 0.5f ? ThroatGrip(enemy) : arms.Shown(false);
            arms.GripWeight = 0f;
            FinishSounds.Seize(enemy.HeadPoint);
            enemy.FightPose.MoveTo(FightPose.Held, 0.2f);
            arms.CameraReturn = 13f;
            arms.PushCamera(new Vector3(0.8f, 1.6f, -1f) * settings.Camera);
            for (float time = 0f; time < seconds; time += Time.deltaTime)
            {
                float t = time / seconds;
                KeepHeld(distance, 13f);
                Approach(enemy, distance);
                Look(enemy.HeadPoint - Vector3.up * 0.06f, 11f);
                arms.Script(HandPose.Lerp(leftFrom, ThroatGrip(enemy), Glide(time / (seconds * 0.75f))), right(t), 0f, new Vector3(0f, -0.02f, 0.06f * t));
                yield return null;
            }
            body.Lunge = Vector3.zero;
        }

        // Yakayı bırakır; silah bir an havada kalır, sonra yerine iner
        private IEnumerator LetFall(HandPose grip, GunSpot from)
        {
            HandPose right = GunHand(from);
            HandPose open = grip;
            open.Wrist += new Vector3(0.04f, -0.05f, -0.05f);
            for (float time = 0f; time < 0.2f; time += Time.deltaTime)
            {
                float t = Glide(time / 0.2f);
                arms.LeftOpen = t;
                arms.Script(HandPose.Lerp(grip, open, t), right, arms.ScriptYaw * (1f - t), new Vector3(0f, -0.02f, 0.05f));
                yield return null;
            }
            arms.LeftOpen = 0f;
            yield return Settle(0.32f);
        }

        #endregion

        #region Çift tabanca

        // İki namlu iki şakakta, arka arkaya patlar. İkisi de boşsa kabzalar iki yandan iner.
        private IEnumerator DualBlank(EnemyReactions enemy)
        {
            bool isLoaded = HasAnyRound;
            float distance = isLoaded ? 0.68f : 0.7f;
            view.GunInHand = true;
            arms.GripWeight = 0f;
            HandPose leftFrom = arms.Shown(false);
            HandPose rightFrom = arms.Shown(true);
            GunSpot First(bool isLeft) => isLoaded ? OnForehead(enemy, -0.06f, isLeft) : GripRaised(enemy, isLeft);
            void Both(GunSpot left, GunSpot right, float bodyYaw, float reach) =>
                HoldGun(LeftGunHand(left), right, bodyYaw, new Vector3(0f, -0.02f, reach));

            FinishSounds.Seize(enemy.HeadPoint);
            enemy.FightPose.MoveTo(FightPose.Held, 0.22f);
            const float come = 0.28f;
            for (float time = 0f; time < come; time += Time.deltaTime)
            {
                float t = Glide(time / come);
                KeepHeld(distance, 13f);
                Approach(enemy, distance);
                Look(enemy.HeadPoint - Vector3.up * 0.06f, 11f);
                arms.Script(HandPose.Lerp(leftFrom, LeftGunHand(First(true)), t), HandPose.Lerp(rightFrom, GunHand(First(false)), t), 0f, new Vector3(0f, -0.02f, 0.06f * t));
                yield return null;
            }
            body.Lunge = Vector3.zero;
            if (!isLoaded)
            {
                yield return DualWhip(enemy, distance);
                yield break;
            }

            // Namlular kafayı arasında sıkıştırır
            FightPose pressed = FightPose.Held;
            pressed.HeadPitch = -14f;
            float hold = IsEnraged ? 0.22f : 0.44f;
            const float clamp = 0.08f;
            for (float time = 0f; time < hold; time += Time.deltaTime)
            {
                float press = Mathf.Lerp(-0.06f, 0.004f, Glide(time / clamp));
                if (time < clamp && time + Time.deltaTime >= clamp)
                {
                    enemy.FightPose.MoveTo(pressed, 0.12f);
                    Play(settings.Flesh, 0.5f, 1.2f);
                    arms.PushCamera(new Vector3(0.9f, 0f, 0f) * settings.Camera);
                }
                KeepHeld(distance, 16f);
                enemy.FightPose.Unsteady = 0.35f * (1f - time / hold);
                Look(enemy.FightPose.SkullPoint - Vector3.up * 0.05f, 11f);
                Both(OnForehead(enemy, press, true), OnForehead(enemy, press), 0f, 0.06f);
                yield return null;
            }
            enemy.FightPose.Unsteady = 0f;

            GunSpot left = OnForehead(enemy, 0f, true);
            GunSpot right = OnForehead(enemy, 0f);
            int shots = Mathf.Max(ShotsToHead(guns.ActiveGun), ShotsToHead(guns.LeftGun));
            FightPose shot = FightPose.Pinned;
            shot.HeadPitch = -34f;
            for (int i = 0; i < shots * 2; i++)
            {
                bool isLeft = i % 2 == 1;
                if (!ShootHead(enemy, isLeft ? left.Forward : right.Forward, i < 2 ? 1.2f : 0.6f, isLeft))
                    continue;
                shot.HeadYaw = isLeft ? -16f : 16f;
                enemy.FightPose.MoveTo(shot, 0.05f);
                for (float time = 0f; time < 0.06f; time += Time.deltaTime)
                {
                    KeepHeld(distance, 10f);
                    Both(left, right, 0f, 0.06f);
                    yield return null;
                }
            }
            held = null;
            enemy.Finish(Ahead + Vector3.down * 0.3f, 38f, IsEnraged);
            Reward();
            yield return Linger(LeftGunHand(left), right, 0.2f);
        }

        // Boş çift: sağ, sol, sonra ikisi birden
        private IEnumerator DualWhip(EnemyReactions enemy, float distance)
        {
            guns.ActiveGun.DryFire();
            guns.LeftGun.DryFire();
            const int blows = 3;
            for (int blow = 0; blow < blows; blow++)
            {
                bool isLast = blow == blows - 1;
                bool hitsRight = blow == 0 || isLast;
                bool hitsLeft = blow == 1 || isLast;
                float turn = isLast ? 0f : hitsRight ? -14f : 14f;
                float rightAt = 0f;
                float leftAt = 0f;
                void Hold(float t)
                {
                    rightAt = hitsRight ? t : 0f;
                    leftAt = hitsLeft ? t : 0f;
                    KeepHeld(distance, 16f);
                    HoldGun(
                        LeftGunHand(GunSpot.Lerp(GripRaised(enemy, true), GripStruck(enemy, true), leftAt)),
                        GunSpot.Lerp(GripRaised(enemy, false), GripStruck(enemy, false), rightAt),
                        turn * t, new Vector3(0f, -0.02f, 0.06f + 0.04f * t));
                }

                Play(settings.Whoosh, 0.7f, isLast ? 0.8f : 0.95f);
                for (float time = 0f; time < 0.1f; time += Time.deltaTime)
                {
                    Hold(Mathf.Pow(time / 0.1f, 1.7f));
                    yield return null;
                }
                float force = isLast ? 1.6f : 1f;
                arms.CameraReturn = 14f;
                arms.PushCamera(new Vector3(2f, isLast ? 0f : hitsRight ? -2.6f : 2.6f, isLast ? 0f : hitsRight ? 2f : -2f) * (force * settings.Camera));
                Play(settings.Bone, 1f, isLast ? 0.65f : 0.95f);
                Play(settings.Flesh, 0.9f, 0.85f);
                if (hitsRight)
                    CombatEffects.BloodHit(GripStruck(enemy, false).Point, -Aside + Vector3.up * 0.2f, 0.6f * force);
                if (hitsLeft)
                    CombatEffects.BloodHit(GripStruck(enemy, true).Point, Aside + Vector3.up * 0.2f, 0.6f * force);
                handBlood = Mathf.Min(1f, handBlood + 0.1f);
                FightPose dazed = FightPose.Held;
                dazed.HeadYaw = isLast ? 0f : hitsRight ? 30f : -30f;
                dazed.HeadPitch = 12f + 8f * blow;
                enemy.FightPose.MoveTo(dazed, 0.07f, 0.7f);
                for (float time = 0f; time < (isLast ? 0.1f : 0.06f); time += Time.deltaTime)
                {
                    Hold(1f);
                    yield return null;
                }
                if (isLast)
                    break;
                float rise = IsEnraged ? 0.12f : 0.17f;
                for (float time = 0f; time < rise; time += Time.deltaTime)
                {
                    Look(enemy.HeadPoint - Vector3.up * 0.08f, 9f);
                    Hold(1f - Glide(time / rise));
                    yield return null;
                }
            }
            GunSpot right = GripStruck(enemy, false);
            HandPose left = LeftGunHand(GripStruck(enemy, true));
            held = null;
            enemy.Finish(Vector3.down - Ahead * 0.2f, 18f, IsEnraged);
            Reward();
            yield return Linger(left, right, 0.12f);
        }

        #endregion

        #region Uzun silah

        // Namlu, omzun önünden "goal"a bakar; gap ucuyla hedefin arası (metre)
        private GunSpot AimedAt(Vector3 goal, float gap, bool isLeft = false, float drop = 0.17f)
        {
            Vector3 stock = view.EyePosition + Quaternion.Euler(view.EyeAngles) * new Vector3(0.07f * (isLeft ? -1f : 1f), -drop, 0.05f);
            Vector3 way = (goal - stock).normalized;
            // Kol, silahı hedefe yetiştirecek kadar uzanmaz; o zaman namlu yolun yarısında kalır
            float most = 0.42f + view.BarrelLength;
            return new GunSpot
            {
                Part = isLeft ? view.LeftMuzzle : view.Muzzle,
                Point = stock + way * Mathf.Min(Vector3.Distance(goal, stock) - gap, most),
                Forward = way,
                Up = Vector3.ProjectOnPlane(Quaternion.Euler(view.EyeAngles) * Vector3.up, way).normalized,
            };
        }

        // Dipçik önde ve aşağıda, "point"te; silah göğsün önünde yan durur, namlusu solda; gözün önünü kapatmaz
        private GunSpot ButtOver(Vector3 point, float lean) =>
            new GunSpot
            {
                Part = view.Butt,
                Point = point,
                Forward = (Vector3.up * (0.45f - lean) - Ahead * 0.2f - Aside * 0.85f).normalized,
                Up = (Vector3.up * 0.8f + Ahead * 0.35f + Aside * 0.2f).normalized,
            };

        private IEnumerator JabAndBlast(EnemyReactions enemy)
        {
            bool isLoaded = guns.ActiveGun.HasRound;
            float distance = isLoaded ? Mathf.Clamp(view.MuzzleReach + 0.12f, 0.72f, 1.2f) : 0.78f;
            view.GunInHand = true;
            view.LeftOnGun = 1f;
            arms.GripWeight = 0f;
            HandPose left = arms.Shown(false);
            HandPose right = arms.Shown(true);
            enemy.FightPose.MoveTo(FightPose.Held, 0.25f);

            GunSpot AtBelly(float gap)
            {
                Vector3 belly = enemy.BellyPoint;
                GunSpot spot = AimedAt(belly, 0.13f + gap);
                return spot;
            }

            // Geri çeker, karnına saplar
            const float draw = 0.24f;
            for (float time = 0f; time < draw; time += Time.deltaTime)
            {
                float t = Glide(time / draw);
                KeepHeld(distance, 12f);
                Approach(enemy, distance);
                Look(enemy.ChestPoint - Vector3.up * 0.05f, 10f);
                arms.Script(left, HandPose.Lerp(right, GunHand(AtBelly(0.2f)), t), 14f * t, new Vector3(0f, 0f, -0.04f * t));
                yield return null;
            }
            Play(settings.Whoosh, 0.8f, 0.8f);
            const float jab = 0.09f;
            for (float time = 0f; time < jab; time += Time.deltaTime)
            {
                float t = Mathf.Pow(time / jab, 1.6f);
                KeepHeld(distance, 12f);
                HoldGun(left, AtBelly(0.2f * (1f - t)), Mathf.Lerp(14f, -8f, t), new Vector3(0f, -0.02f, Mathf.Lerp(-0.04f, 0.12f, t)));
                yield return null;
            }
            body.Lunge = Vector3.zero;
            arms.CameraReturn = 14f;
            arms.PushCamera(new Vector3(2.4f, 0.8f, 0.8f) * settings.Camera);
            Play(settings.Thud, 1f, 0.6f);
            Play(settings.Flesh, 1f, 0.75f);
            CombatEffects.BloodSpit(enemy.HeadPoint, -Ahead + Vector3.down * 0.3f, 0.6f);
            FightPose bent = FightPose.Folded;
            bent.Lean = 40f;
            enemy.FightPose.MoveTo(bent, 0.2f, 1.2f);
            GunSpot stuck = AtBelly(0f);
            for (float time = 0f; time < 0.08f; time += Time.deltaTime)
            {
                KeepHeld(distance, 12f);
                HoldGun(left, stuck, -8f, new Vector3(0f, -0.02f, 0.12f));
                yield return null;
            }

            if (!isLoaded)
            {
                yield return ButtDown(enemy, left, stuck, distance);
                yield break;
            }

            GunSpot AtHead(float gap) => AimedAt(enemy.FightPose.SkullPoint + Vector3.up * 0.02f, gap, false, 0.12f);

            // Eğilen kafaya kalkar
            const float raise = 0.26f;
            for (float time = 0f; time < raise; time += Time.deltaTime)
            {
                float t = Glide(time / raise);
                KeepHeld(distance, 12f);
                Look(enemy.FightPose.SkullPoint + Vector3.up * 0.06f, 10f);
                HoldGun(left, GunSpot.Lerp(stuck, AtHead(0.15f), t), Mathf.Lerp(-8f, 0f, t), new Vector3(0f, -0.02f, 0.12f * (1f - t)));
                yield return null;
            }
            float hold = IsEnraged ? 0.08f : 0.2f;
            GunSpot last = AtHead(0.12f);
            for (float time = 0f; time < hold; time += Time.deltaTime)
            {
                KeepHeld(distance, 12f);
                Look(enemy.FightPose.SkullPoint + Vector3.up * 0.06f, 8f);
                last = AtHead(0.12f);
                HoldGun(left, last, 0f, Vector3.zero);
                yield return null;
            }

            FightPose shot = FightPose.Pinned;
            shot.Lean = 4f;
            bool bursts = Bursts;
            int shots = ShotsToHead();
            for (int i = 0; i < shots; i++)
            {
                ShootHead(enemy, last.Forward, bursts ? 1.8f : 1.3f);
                if (i == shots - 1)
                    break;
                enemy.FightPose.MoveTo(shot, 0.12f);
                float pause = ShotPause();
                for (float time = 0f; time < pause; time += Time.deltaTime)
                {
                    HoldGun(left, last, 0f, Vector3.zero);
                    yield return null;
                }
            }
            held = null;
            enemy.Finish(last.Forward + Vector3.up * 0.15f, guns.ActiveGun.Type == GunType.Shotgun ? 95f : 60f, bursts);
            Reward();
            yield return Linger(left, last, 0.22f);
        }

        // Mermi yok: dipçik enseye iner
        private IEnumerator ButtDown(EnemyReactions enemy, HandPose left, GunSpot from, float distance)
        {
            guns.ActiveGun.DryFire();
            int blows = IsEnraged ? 3 : 2;
            // Dipçiğin inmesine yer açılır
            distance = Mathf.Max(distance, 0.96f);
            for (int blow = 0; blow < blows; blow++)
            {
                bool isLast = blow == blows - 1;
                float rise = blow == 0 ? 0.42f : 0.26f;
                Vector3 Nape() => enemy.FightPose.SkullPoint + Vector3.up * 0.1f;
                for (float time = 0f; time < rise; time += Time.deltaTime)
                {
                    float t = Glide(time / rise);
                    KeepHeld(distance, 12f);
                    Look(enemy.FightPose.SkullPoint + Vector3.up * 0.04f, 9f);
                    HoldGun(left, GunSpot.Lerp(from, ButtOver(Nape() + Vector3.up * 0.1f + Ahead * 0.06f + Aside * 0.24f, 0.35f), t), 8f * t, new Vector3(0f, 0.02f * t, 0f));
                    yield return null;
                }
                Play(settings.Whoosh, 0.9f, 0.7f);
                const float fall = 0.11f;
                for (float time = 0f; time < fall; time += Time.deltaTime)
                {
                    float t = Mathf.Pow(time / fall, 1.8f);
                    KeepHeld(distance, 12f);
                    HoldGun(left, GunSpot.Lerp(ButtOver(Nape() + Vector3.up * 0.1f + Ahead * 0.06f + Aside * 0.24f, 0.35f), ButtOver(Nape(), 0.15f), t), Mathf.Lerp(8f, -8f, t), new Vector3(0f, Mathf.Lerp(0.02f, -0.08f, t), 0.08f * t));
                    yield return null;
                }
                from = ButtOver(Nape(), 0.15f);
                StrikeWithButt(enemy, from.Point, isLast);
                FightPose sunk = FightPose.Folded;
                sunk.Lean = 54f + 8f * blow;
                sunk.Hips = new Vector3(0f, -0.2f - 0.08f * blow, -0.12f);
                enemy.FightPose.MoveTo(sunk, 0.09f, 0.7f);
                for (float time = 0f; time < 0.07f; time += Time.deltaTime)
                {
                    from = ButtOver(Nape(), 0.15f);
                    HoldGun(left, from, -8f, new Vector3(0f, -0.08f, 0.08f));
                    yield return null;
                }
            }
            held = null;
            enemy.Finish(Vector3.down + Ahead * 0.2f, 20f, IsEnraged);
            Reward();
            yield return Linger(left, from, 0.12f);
        }

        private void StrikeWithButt(EnemyReactions enemy, Vector3 point, bool isLast)
        {
            float force = isLast ? 1.6f : 1.1f;
            arms.CameraReturn = 14f;
            arms.PushCamera(new Vector3(3.8f, -0.7f, 1f) * (force * settings.Camera));
            Play(settings.Thud, 1f, 0.55f);
            Play(settings.Bone, 1f, isLast ? 0.7f : 0.9f);
            Play(settings.Flesh, 0.9f, 0.7f);
            CombatEffects.BloodHit(point, Vector3.down + Ahead * 0.3f, 0.7f * force);
            CombatEffects.BloodSpit(point, Vector3.up * 0.7f - Ahead * 0.3f, force);
            handBlood = Mathf.Min(1f, handBlood + 0.12f * force);
        }

        private IEnumerator Linger(HandPose left, GunSpot last, float seconds)
        {
            for (float time = 0f; time < seconds; time += Time.deltaTime)
            {
                HoldGun(left, last, arms.ScriptYaw, Vector3.zero);
                yield return null;
            }
            crouch = 0f;
            yield return Settle(0.32f);
        }

        #endregion

        #region Yerdeki

        // Üstüne varır, namluyu kafasına indirir. Boş uzun silahta dipçik iner.
        private IEnumerator ExecuteFallen(EnemyReactions enemy)
        {
            bool isLoaded = HasAnyRound;
            view.GunInHand = true;
            view.LeftOnGun = 1f;
            HandPose left = arms.Shown(false);
            HandPose right = arms.Shown(true);
            crouch = isLoaded ? 0.3f : 0.85f;

            void Near()
            {
                Vector3 way = enemy.HeadPoint - transform.position;
                way.y = 0f;
                float gap = way.magnitude - (isLoaded ? 0.62f : 0.46f);
                body.Lunge = way.normalized * Mathf.Clamp(gap * 9f, -3f, 4f);
                Look(enemy.HeadPoint + Vector3.up * 0.08f, 9f);
            }

            HandPose LeftAt(float t) =>
                guns.IsDual ? HandPose.Lerp(left, LeftGunHand(AimedAt(enemy.HeadPoint, 0.12f, true)), t) : left;
            GunSpot Aimed() => isLoaded ? AimedAt(enemy.HeadPoint, 0.12f) : ButtOver(enemy.HeadPoint + Vector3.up * 0.38f, 0.3f);
            const float come = 0.36f;
            for (float time = 0f; time < come; time += Time.deltaTime)
            {
                float t = Glide(time / come);
                Near();
                arms.Script(LeftAt(t), HandPose.Lerp(right, GunHand(Aimed()), t), 0f, new Vector3(0f, -0.02f, 0.05f * t));
                yield return null;
            }

            if (!isLoaded)
            {
                guns.ActiveGun.DryFire();
                int blows = IsEnraged ? 3 : 2;
                GunSpot low = ButtOver(enemy.HeadPoint + Vector3.up * 0.09f, 0.12f);
                for (int blow = 0; blow < blows; blow++)
                {
                    bool isLast = blow == blows - 1;
                    for (float time = 0f; blow > 0 && time < 0.24f; time += Time.deltaTime)
                    {
                        Near();
                        HoldGun(left, GunSpot.Lerp(low, Aimed(), Glide(time / 0.24f)), 0f, new Vector3(0f, 0.02f, 0.05f));
                        yield return null;
                    }
                    Play(settings.Whoosh, 0.9f, 0.7f);
                    for (float time = 0f; time < 0.12f; time += Time.deltaTime)
                    {
                        Near();
                        float t = Mathf.Pow(time / 0.12f, 1.8f);
                        low = ButtOver(enemy.HeadPoint + Vector3.up * 0.09f, 0.12f);
                        HoldGun(left, GunSpot.Lerp(Aimed(), low, t), -8f * t, new Vector3(0f, -0.1f * t, 0.05f));
                        yield return null;
                    }
                    StrikeWithButt(enemy, enemy.HeadPoint, isLast);
                    if (isLast)
                        enemy.Finish(Vector3.down, 0f, IsEnraged);
                    for (float time = 0f; time < 0.09f; time += Time.deltaTime)
                    {
                        HoldGun(left, low, -8f, new Vector3(0f, -0.1f, 0.05f));
                        yield return null;
                    }
                }
                body.Lunge = Vector3.zero;
                Reward();
                yield return Linger(left, low, 0.06f);
                yield break;
            }

            float hold = IsEnraged ? 0.08f : 0.26f;
            for (float time = 0f; time < hold; time += Time.deltaTime)
            {
                Near();
                HoldGun(LeftAt(1f), Aimed(), 0f, new Vector3(0f, -0.02f, 0.05f));
                yield return null;
            }
            body.Lunge = Vector3.zero;
            GunSpot last = Aimed();
            left = LeftAt(1f);
            bool bursts = Bursts;
            int shots = guns.IsDual ? Mathf.Max(ShotsToHead(), ShotsToHead(guns.LeftGun)) : ShotsToHead();
            for (int i = 0; i < shots; i++)
            {
                ShootHead(enemy, last.Forward, bursts ? 1.8f : 1.2f);
                if (guns.IsDual)
                    ShootHead(enemy, last.Forward, 0.8f, true);
                if (i == shots - 1)
                    break;
                for (float time = 0f; time < ShotPause(); time += Time.deltaTime)
                {
                    HoldGun(left, last, 0f, new Vector3(0f, -0.02f, 0.05f));
                    yield return null;
                }
            }
            CombatEffects.BloodPool(enemy.HeadPoint, 0.6f);
            enemy.Finish(last.Forward, 0f, bursts);
            Reward();
            yield return Linger(left, last, 0.24f);
        }

        #endregion

        // Çevresel infazda sağ eldeki silah: yanda, namlusu yukarıda taşınır; yumruk yerine kabzası ya da dipçiği iner
        private HandPose GunBeside(Vector3 ahead, Vector3 crown, Vector3 face)
        {
            gunStrike = Mathf.MoveTowards(gunStrike, hands == Hands.Hammer ? 1f : 0f, 5f * Time.deltaTime);
            Quaternion look = Quaternion.Euler(view.EyeAngles);
            Vector3 right = look * Vector3.right;
            Vector3 up = look * Vector3.up;
            Vector3 level = look * Vector3.forward;
            var beside = new GunSpot
            {
                Part = view.Butt,
                Point = view.EyePosition + right * (IsLongGun ? 0.4f : 0.3f) - up * (IsLongGun ? 0.56f : 0.36f) + level * 0.34f,
                Forward = (up * 0.92f + right * 0.3f + level * 0.2f).normalized,
                Up = (right * 0.25f - level * 0.95f).normalized,
            };
            if (gunStrike <= 0f)
                return GunHand(beside);
            Vector3 hit = drag.Skull - face * 0.09f - crown * 0.1f + Vector3.up * 0.02f;
            var strike = new GunSpot
            {
                Part = view.Butt,
                Point = hit + (Vector3.up * 0.26f - ahead * 0.08f + right * 0.08f) * hammer,
                Forward = (Vector3.up * (IsLongGun ? 0.75f : 0.35f + 0.5f * hammer) + ahead * (IsLongGun ? -0.5f : 0.8f) + right * (IsLongGun ? 0.45f : 0.2f)).normalized,
                Up = IsLongGun ? -ahead - Vector3.up * 0.5f : (Vector3.up * 0.8f - ahead * (0.1f + 0.6f * hammer)).normalized,
            };
            return GunHand(GunSpot.Lerp(beside, strike, Glide(gunStrike)));
        }
    }
}
