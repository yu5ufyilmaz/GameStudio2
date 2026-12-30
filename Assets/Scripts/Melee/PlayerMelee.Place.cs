using System.Collections;
using UnityEngine;

namespace DotGalacticos.Melee
{
    // Çevresel infazlar: yakında bir FinishSpot varsa F düşmanı ona götürür. Lavaboya ve kenara yüzü çakılır, ocağa
    // bastırılır, aynaya geçirilir, kancaya asılır, korkuluktan atılır. Kafanın yolunu burası çizer; eller aynı yolu
    // izler, gövde de kafanın peşinden gelir (EnemyFightPose.PullHead). Böylece el ile kafa birbirinden kaymaz.
    public partial class PlayerMelee
    {
        // Eşya, düşmana ve oyuncuya en çok bu kadar uzak olabilir (metre)
        private const float PlaceReach = 2.1f;
        private const float PlacePlayerReach = 2.7f;

        // Avuç içi, kafatasının ortasından bu kadar uzakta durur (metre)
        private const float SkullRadius = 0.133f;

        // Bilekten avucun ortasına (metre)
        private const float PalmLength = 0.1f;

        // Omuzdan bileğe, kolun rahatça yettiği mesafe (metre)
        private const float ArmRoom = 0.56f;

        private const float PlaceScan = 0.12f;

        // Parmakların kapanma oranı (Finishing sırasında)
        private float grasp = 1f;

        private FinishSpot seenPlace;
        private EnemyReactions seenFor;
        private float nextPlaceScan;

        // Düşmanın yoldaki bir anı
        private struct Drag
        {
            public Vector3 Skull;
            public Quaternion Face; // z yüzün baktığı yön, y tepesi
            public Vector3 Root;
            public float Yaw;

            // Kafayı tutan el, enseden yana bu kadar kaymış (derece)
            public float Side;

            public static Drag Lerp(Drag a, Drag b, float t)
            {
                return new Drag
                {
                    Skull = Vector3.LerpUnclamped(a.Skull, b.Skull, t),
                    Face = Quaternion.Slerp(a.Face, b.Face, t),
                    Root = Vector3.Lerp(a.Root, b.Root, t),
                    Yaw = Mathf.LerpAngle(a.Yaw, b.Yaw, t),
                    Side = Mathf.Lerp(a.Side, b.Side, t),
                };
            }
        }

        private enum Hands
        {
            Nape, // Bir el saçta, öteki sırtta
            Hammer, // Bir el sırtta bastırır, öteki yumruk
        }

        private Drag drag;
        private Hands hands;

        // Kafayı tutan el sağ mı? Oyuncu düşmanın soluna geçtiyse sağ eldir
        private bool isMainRight;
        private float hammer;

        // Oyuncunun ayağını bastığı yer ve bakacağı nokta
        private Vector3 stand;
        private Vector3 gaze;

        // Yakındaki infaz yeri; yoksa null
        private FinishSpot FindPlace(EnemyReactions enemy)
        {
            if (enemy == null || enemy.IsDown)
                return null;
            if (enemy == seenFor && Time.time < nextPlaceScan && (seenPlace == null || seenPlace.isActiveAndEnabled))
                return seenPlace;
            seenFor = enemy;
            nextPlaceScan = Time.time + PlaceScan;
            seenPlace = null;
            float best = float.MaxValue;
            foreach (FinishSpot spot in FinishSpot.All)
            {
                if (spot.IsTaken || spot.Kind == FinishKind.Mirror && spot.IsBroken)
                    continue;
                Vector3 toEnemy = enemy.transform.position - spot.transform.position;
                toEnemy.y = 0f;
                Vector3 toPlayer = transform.position - spot.transform.position;
                toPlayer.y = 0f;
                float height = spot.transform.position.y - transform.position.y;
                if (
                    toEnemy.magnitude > PlaceReach || toPlayer.magnitude > PlacePlayerReach
                    || height < 0.5f || height > 2.4f
                    || Mathf.Abs(enemy.transform.position.y - transform.position.y) > 0.4f
                    || Vector3.Dot(toPlayer, spot.Inward) > -0.1f
                    || !HasPlaceRoom(spot, out _)
                )
                    continue;
                // Aynı eşya üst üste seçilmesin
                float score = toEnemy.magnitude + spot.Uses * 1.2f;
                if (score >= best)
                    continue;
                best = score;
                seenPlace = spot;
            }
            return seenPlace;
        }

        // Parıltı bu uzaklıktan başlar; düşman oraya sürüklenebilir (metre)
        private const float GlowReach = 4.5f;
        private const float FarGlow = 0.4f;
        private const float SoonGlow = 0.65f;

        private float nextGlowScan;

        // Tutulan düşmanla kullanılabilecek yerler hafifçe parlar. F'nin seçtiği en parlak, uzaktakiler sönüktür;
        // infaz henüz açılmadıysa seçilen de tam parlamaz. Sersemleyen düşmanda yalnız F'nin seçtiği parlar.
        private void GlowPlaces()
        {
            if (Time.time < nextGlowScan)
                return;
            nextGlowScan = Time.time + PlaceScan;
            gunVictim = null;
            if (!IsReadyToFinish && held == null || fighter.State == FighterState.Finishing)
                return;
            EnemyReactions ready = FinishTarget();
            if (IsArmed)
                gunVictim = ready;
            EnemyReactions enemy = held != null ? held : ready;
            FinishSpot chosen = FindPlace(enemy);
            if (chosen != null)
                FinishGlow.Show(chosen, ready != null ? 1f : SoonGlow);
            if (held == null)
                return;
            Vector3 chest = transform.position + Vector3.up * 1.15f;
            foreach (FinishSpot spot in FinishSpot.All)
            {
                if (spot == chosen || spot.IsTaken || spot.Kind == FinishKind.Mirror && spot.IsBroken)
                    continue;
                Vector3 way = spot.transform.position - transform.position;
                float height = way.y;
                way.y = 0f;
                if (way.magnitude > GlowReach || height < 0.5f || height > 2.4f)
                    continue;
                // Duvarın arkasındaki ya da ters yüzündeki parlamaz
                Vector3 front = At(spot, 0f, 0f, 0.6f);
                front.y = chest.y;
                if (
                    Vector3.Dot(-way, spot.Inward) > -0.1f
                    || Physics.Linecast(chest, front, body.GroundLayers, QueryTriggerInteraction.Ignore)
                )
                    continue;
                FinishGlow.Show(spot, FarGlow);
            }
        }

        // Önünde duracak, yanından tutacak yer var mı? isRight: oyuncu düşmanın soluna geçer, sağ eliyle vurur
        private bool HasPlaceRoom(FinishSpot spot, out bool isRight)
        {
            isRight = true;
            Vector3 middle = At(spot, 0f, 0f, 0.6f);
            middle.y = transform.position.y + 1.15f;
            Vector3 chest = transform.position + Vector3.up * 1.15f;
            int mask = body.GroundLayers;
            if (
                Physics.Linecast(chest, middle, mask, QueryTriggerInteraction.Ignore)
                || Physics.Raycast(middle, -spot.Inward, 0.55f, mask, QueryTriggerInteraction.Ignore)
            )
                return false;
            if (spot.Kind == FinishKind.Hook || spot.Kind == FinishKind.Railing || spot.Kind == FinishKind.Mirror)
            {
                isRight = !HasFreeHand || spot.Kind != FinishKind.Mirror;
                return true;
            }
            // Silah sağ eldeyken kafayı sol el tutar; o yanda yer yoksa silah kaldırılır
            Vector3 aside = Vector3.Cross(Vector3.up, spot.Inward) * (HasFreeHand ? -1f : 1f);
            isRight = !HasFreeHand;
            if (!Physics.Raycast(middle, -aside, 0.68f, mask, QueryTriggerInteraction.Ignore))
                return true;
            isRight = !isRight;
            return !Physics.Raycast(middle, aside, 0.68f, mask, QueryTriggerInteraction.Ignore);
        }

        // Ekranda yazacak ad
        private string FinishName(EnemyReactions enemy)
        {
            FinishSpot spot = FindPlace(enemy);
            if (spot == null)
                return "Execute";
            switch (spot.Kind)
            {
                case FinishKind.Basin:
                    return "Smash into the basin";
                case FinishKind.Edge:
                    return "Smash on the edge";
                case FinishKind.Stove:
                    return "Burn his face";
                case FinishKind.Mirror:
                    return "Smash into the mirror";
                case FinishKind.Hook:
                    return "Hang on the hook";
                default:
                    return "Throw over the railing";
            }
        }

        // side: eşyaya bakarken sağa, up: yukarı, outward: oyuncuya doğru (metre)
        private static Vector3 At(FinishSpot spot, float side, float up, float outward)
        {
            return spot.transform.position + Vector3.Cross(Vector3.up, spot.Inward) * side + Vector3.up * up - spot.Inward * outward;
        }

        // Eşyanın oyuncuya bakan kenarı; ocakta çarpma noktası gözün ortasıdır, kenar daha öndedir
        private static Vector3 EdgeOf(FinishSpot spot) => At(spot, 0f, 0f, spot.Kind == FinishKind.Stove ? 0.28f : 0.02f);

        private IEnumerator FinishAt(EnemyReactions enemy, FinishSpot spot)
        {
            spot.Uses++;
            nextPlaceScan = 0f;
            HasPlaceRoom(spot, out isMainRight);
            // Kanca, korkuluk ve dar yer iki el ister; çift tabancada boş el yoktur
            if (IsArmed && isMainRight)
                StowGun();
            view.GunInHand = IsArmed;
            gunStrike = 0f;
            MeleeRing.Quiet(4.5f);
            arms.GripWeight = 0f;
            // Düşmanın elleri tezgâhın üstünde ve duvarın önünde kalır
            if (spot.Kind == FinishKind.Basin || spot.Kind == FinishKind.Edge || spot.Kind == FinishKind.Stove)
                enemy.FightPose.KeepOut(EdgeOf(spot), -spot.Inward, spot.transform.position.y);
            if (
                spot.Kind != FinishKind.Hook && spot.Kind != FinishKind.Railing
                && Physics.Raycast(At(spot, 0f, 0.3f, 0.2f), spot.Inward, out RaycastHit back, 1.2f, body.GroundLayers, QueryTriggerInteraction.Ignore)
            )
                enemy.FightPose.KeepOut(back.point, -spot.Inward);
            eyeStep = 0f;
            eyeWay = Vector3.zero;
            switch (spot.Kind)
            {
                case FinishKind.Basin:
                    yield return SmashBasin(enemy, spot);
                    break;
                case FinishKind.Edge:
                    yield return SmashEdge(enemy, spot);
                    break;
                case FinishKind.Stove:
                    yield return BurnFace(enemy, spot);
                    break;
                case FinishKind.Mirror:
                    yield return SmashMirror(enemy, spot);
                    break;
                case FinishKind.Hook:
                    yield return HangOnHook(enemy, spot);
                    break;
                default:
                    yield return ThrowOver(enemy, spot);
                    break;
            }
            // Gürültü yakındakileri çeker
            if (tookNoise)
                EnemySquad.MakeNoise(transform.position, 0.6f, null);
            tookNoise = false;
            grasp = 1f;
            arms.LeftOpen = arms.RightOpen = 0f;
            yield return Settle(0.45f);
        }

        private bool tookNoise;
        private float eyeStep;
        private Vector3 eyeWay;

        #region Kafayı taşıma

        private float Hand => isMainRight ? 1f : -1f;

        // Yüzü eşyaya dönük, pitch kadar öne eğik kafa (derece; 90 yüzü yere bakar)
        private static Quaternion FaceAt(FinishSpot spot, float pitch, float roll = 0f)
        {
            return Quaternion.LookRotation(spot.Inward) * Quaternion.Euler(pitch, 0f, roll);
        }

        private Drag Pose(FinishSpot spot, Vector3 skull, float pitch, float rootSide, float rootOut, float roll = 0f)
        {
            Vector3 root = At(spot, rootSide * Hand, 0f, rootOut);
            root.y = transform.position.y;
            return new Drag
            {
                Skull = skull,
                Face = FaceAt(spot, pitch, roll * Hand),
                Root = root,
                Yaw = Quaternion.LookRotation(spot.Inward).eulerAngles.y,
            };
        }

        // Önündeki düşmanı kafasından tutar, çevirerek eşyanın başına sürükler. Yolun sonunda oyuncu onun yarım adım arkasındadır.
        private IEnumerator DragTo(EnemyReactions enemy, FinishSpot spot, Drag end, Vector3 standAt, float seconds)
        {
            Transform him = enemy.transform;
            hands = Hands.Nape;
            grasp = 0.7f;
            arms.IsOpen = false;
            HandPose leftFrom = arms.Shown(false);
            HandPose rightFrom = arms.Shown(true);

            float yawFrom = view.EyeAngles.y;
            Vector3 start = transform.position;
            standAt.y = start.y;
            stand = start;
            gaze = enemy.FightPose.SkullPoint;
            FinishSounds.Seize(enemy.HeadPoint);
            enemy.FightPose.MoveTo(FightPose.Dragged, 0.35f);
            arms.CameraReturn = 13f;
            arms.PushCamera(new Vector3(1.2f, -1.6f * Hand, -1.5f * Hand) * settings.Camera);

            // Düşmanın oyuncuya göre yeri, bakışın kendi ekseninde: önünde başlar, sonunda da önünde biter
            Quaternion lookFrom = Quaternion.Euler(0f, yawFrom, 0f);
            Vector3 toSkull = end.Skull - (standAt + Vector3.up * (view.EyePosition.y - start.y));
            float yawTo = Quaternion.LookRotation(new Vector3(toSkull.x, 0f, toSkull.z)).eulerAngles.y;
            Quaternion lookTo = Quaternion.Euler(0f, yawTo, 0f);
            Vector3 rootFrom = Quaternion.Inverse(lookFrom) * (him.position - start);
            Vector3 rootTo = Quaternion.Inverse(lookTo) * (end.Root - standAt);
            Vector3 skullFrom = Quaternion.Inverse(him.rotation) * (enemy.FightPose.SkullPoint - him.position);
            Vector3 skullTo = Quaternion.Euler(0f, -end.Yaw, 0f) * (end.Skull - end.Root);

            // Kafa hep vuran elin tarafından döner: ense, yandaki avucun içine gelir
            float facingFrom = Mathf.DeltaAngle(yawFrom + 180f, him.eulerAngles.y);
            float facingTo = Mathf.DeltaAngle(yawTo, end.Yaw);
            float pitchTo = Mathf.DeltaAngle(0f, end.Face.eulerAngles.x);

            const float reach = 0.17f;
            float length = seconds + reach;
            for (float time = 0f; time < length; time += Time.deltaTime)
            {
                float t = Glide(Mathf.InverseLerp(reach * 0.5f, length, time));
                // Önce kafa döner, ayaklar arkadan gelir
                float turn = Glide(Mathf.InverseLerp(reach, length * 0.8f, time));
                float yaw = Mathf.LerpAngle(yawFrom, yawTo, t);
                stand = Vector3.Lerp(start, standAt, t);
                Vector3 here = transform.position;
                float relative = Mathf.Lerp(180f + facingFrom, 360f + facingTo, turn);
                if (Hand < 0f)
                    relative = Mathf.Lerp(180f + facingFrom, facingTo, turn);

                drag.Yaw = yaw + relative;
                drag.Root = here + Quaternion.Euler(0f, yaw, 0f) * Vector3.Lerp(rootFrom, rootTo, t);
                drag.Root.y = start.y;
                Quaternion bodyTurn = Quaternion.Euler(0f, drag.Yaw, 0f);
                drag.Skull = drag.Root + bodyTurn * Vector3.Lerp(skullFrom, skullTo, t) + Vector3.down * (0.13f * Mathf.Sin(Mathf.PI * t));
                drag.Face = bodyTurn * Quaternion.Euler(Mathf.Lerp(8f, pitchTo, turn) + 16f * Mathf.Sin(Mathf.PI * t), 0f, 0f);
                // Ense yana gelene kadar el kafanın yanında bekler, sonra onunla döner
                drag.Side = Hand * Mathf.Max(0f, Mathf.Abs(Mathf.DeltaAngle(relative, 360f)) - 82f);

                gaze = Vector3.Lerp(drag.Skull, spot.transform.position, 0.6f * t);
                WalkTo();
                Look(gaze, 13f);
                CarryHead(enemy, Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.05f, reach + 0.1f, time)));
                PlaceDragHands(-10f * Hand * Mathf.Sin(Mathf.PI * t), new Vector3(0f, -0.03f, 0.1f));
                float hold = Glide(time / reach);
                if (hold < 1f)
                    arms.Script(HandPose.Lerp(leftFrom, Scripted(false), hold), HandPose.Lerp(rightFrom, Scripted(true), hold), 0f, new Vector3(0f, -0.03f, 0.1f * hold));
                arms.CameraLean = new Vector3(0f, 0f, 2.5f * Hand * Mathf.Sin(Mathf.PI * t)) * settings.Camera;
                yield return null;
            }
            stand = standAt;
            arms.CameraLean = Vector3.zero;
        }

        // Yumuşak kalkar, yumuşak durur
        private static float Glide(float t)
        {
            t = Mathf.Clamp01(t);
            return t * t * t * (t * (t * 6f - 15f) + 10f);
        }

        // Kafayı bulunduğu yerden "to" anına götürür. power: 1 yumuşak, 1'den büyük sona doğru hızlanır
        private IEnumerator Bring(EnemyReactions enemy, Drag to, float seconds, float power, float bodyYaw, Vector3 push)
        {
            Drag from = drag;
            float yawFrom = arms.ScriptYaw;
            for (float time = 0f; time < seconds; time += Time.deltaTime)
            {
                float t = power > 1f ? Mathf.Pow(time / seconds, power) : Glide(time / seconds);
                drag = Drag.Lerp(from, to, t);
                WalkTo();
                Watch(9f);
                CarryHead(enemy, 1f);
                PlaceDragHands(Mathf.Lerp(yawFrom, bodyYaw * Hand, t), push);
                yield return null;
            }
            drag = to;
            CarryHead(enemy, 1f);
            PlaceDragHands(bodyYaw * Hand, push);
        }

        // Darbeden sonra eller bastırırken kafa yüzeyde kalır
        private IEnumerator HoldDown(EnemyReactions enemy, float seconds)
        {
            for (float time = 0f; time < seconds; time += Time.deltaTime)
            {
                WalkTo();
                Watch(9f);
                CarryHead(enemy, 1f);
                PlaceDragHands(arms.ScriptYaw, new Vector3(0f, -0.05f, 0.13f));
                yield return null;
            }
        }

        private void CarryHead(EnemyReactions enemy, float weight)
        {
            enemy.MoveHeld(drag.Root, Quaternion.Euler(0f, drag.Yaw, 0f));
            enemy.FightPose.PullHead(drag.Skull, drag.Face * Vector3.forward, drag.Face * Vector3.up, weight);
        }

        // Bakış, kafayla vurulacak yerin arasında gezer; kaldırılan kafa ekrandan çıkmaz
        private void Watch(float speed) => Look(Vector3.Lerp(drag.Skull, gaze, 0.3f), speed);

        // Göz, düşmanın bedenine bundan çok yaklaşmaz (metre): eğilen sırt ekranı kaplamasın, kollar içinden geçmesin
        private const float EyeRoom = 0.33f;

        private void WalkTo()
        {
            Vector3 way = stand - transform.position;
            BodyShape shape = TouchedBody;
            if (shape != null)
            {
                float room = shape.Distance(view.EyePosition, false, out Vector3 away);
                eyeStep = Mathf.MoveTowards(eyeStep, Mathf.Clamp(eyeStep + EyeRoom - room, 0f, 0.4f), 2f * Time.deltaTime);
                away.y = 0f;
                if (away.sqrMagnitude > 0.01f)
                    eyeWay = Vector3.Slerp(eyeWay == Vector3.zero ? away.normalized : eyeWay, away.normalized, 1f - Mathf.Exp(-10f * Time.deltaTime));
                way += eyeWay * eyeStep;
            }
            way.y = 0f;
            body.Lunge = Vector3.ClampMagnitude(way / Mathf.Max(Time.deltaTime, 0.008f), 5f);
        }

        private void PlaceDragHands(float bodyYaw, Vector3 push)
        {
            // Kafayı tutan el açık, kumaşı tutan ve vuran el kapalıdır
            float open = hands == Hands.Nape ? 0.85f : 0f;
            OpenHands(isMainRight ? 0f : open, isMainRight ? open : 0f);
            Vector3 face = drag.Face * Vector3.forward;
            Vector3 crown = drag.Face * Vector3.up;
            Vector3 ahead = Quaternion.Euler(view.EyeAngles) * Vector3.forward;
            Vector3 aside = Quaternion.Euler(view.EyeAngles) * Vector3.right * Hand;

            // Vuran el: ensede, parmaklar tepeye doğru saçı kavrar
            Vector3 out1 = Quaternion.AngleAxis(drag.Side, crown) * -face;
            Vector3 palm = drag.Skull + out1 * SkullRadius + crown * 0.02f;
            // Yüzü oyuncuya dönükken tepesi de oyuncuya bakar ve parmaklar bir karede ters dönerdi; o zaman yukarıyı izler
            Vector3 top = Vector3.Slerp(crown, Vector3.up, Mathf.InverseLerp(0f, 60f, Mathf.Abs(drag.Side)));
            Vector3 fingers = (Vector3.ProjectOnPlane(ahead + top * 0.75f, out1).normalized + out1 * 0.2f).normalized;
            HandPose main = PalmAt(isMainRight, palm, fingers, -out1);
            // Dirsek dışarıda ve yüksekte: ön kol eğilen sırtın içinden geçmesin
            main.Elbow = new Vector3(1f, -0.25f, -0.1f);

            if (hands == Hands.Hammer && !IsArmed)
            {
                // Yumruk yukarıdan enseye iner; el yan durur, serçe parmağın olduğu kenar vurur
                Vector3 hit = drag.Skull - face * 0.1f + crown * 0.015f;
                Vector3 raised = hit + Vector3.up * 0.25f - ahead * 0.1f + aside * 0.12f;
                Vector3 fist = Vector3.Lerp(hit + Vector3.up * 0.05f, raised, hammer);
                Vector3 along = (ahead * 0.9f - aside * 0.35f + Vector3.up * Mathf.Lerp(-0.1f, 0.75f, hammer)).normalized;
                main = PalmAt(isMainRight, fist, along, -aside);
            }

            // Öteki el: ensenin altında, ceketi iki omzun arasından toplar
            Vector3 spine = (drag.Skull - (drag.Root + Vector3.up * 0.95f)).normalized;
            Vector3 nape = drag.Skull - crown * 0.11f - spine * 0.13f;
            Vector3 back = Vector3.ProjectOnPlane(-face + Vector3.up * 0.6f - ahead * 0.5f, spine).normalized;
            Vector3 grip = nape + back * 0.12f - aside * 0.07f;
            HandPose other = IsArmed
                ? GunBeside(ahead, crown, face)
                : PalmAt(!isMainRight, grip, Vector3.ProjectOnPlane(ahead + aside * 0.25f, back).normalized, -back);

            arms.Script(isMainRight ? other : main, isMainRight ? main : other, bodyYaw, push);
        }

        // Dünyada avucun değeceği yer ve yönlerden el duruşu. Sol el de sağ ele göre yazılır; aynalamayı FirstPersonView yapar.
        private HandPose PalmAt(bool right, Vector3 palm, Vector3 fingers, Vector3 facing)
        {
            Vector3 eye = view.EyePosition;
            Vector3 zero = view.ToCamera(eye);
            Vector3 along = (view.ToCamera(eye + fingers) - zero).normalized;
            Vector3 way = (view.ToCamera(eye + facing) - zero).normalized;
            Vector3 wrist = view.ToCamera(palm) - along * PalmLength;
            if (!right)
            {
                along.x = -along.x;
                way.x = -way.x;
                wrist.x = -wrist.x;
            }
            // Kolun yetmediği yere el tek başına gitmesin
            Vector3 shoulder = new Vector3(0.17f, -0.2f, 0.05f);
            wrist = shoulder + Vector3.ClampMagnitude(wrist - shoulder, ArmRoom);
            wrist.z = Mathf.Max(wrist.z, 0.14f);
            return new HandPose { Wrist = wrist, Fingers = along, Palm = way, Elbow = new Vector3(0.75f, -1f, -0.15f) };
        }

        // Parmakları birden açıp kapamaz
        private void OpenHands(float left, float right)
        {
            arms.LeftOpen = Mathf.MoveTowards(arms.LeftOpen, left, 6f * Time.deltaTime);
            arms.RightOpen = Mathf.MoveTowards(arms.RightOpen, right, 6f * Time.deltaTime);
        }

        private void Jolt(Vector3 angles, float back)
        {
            arms.CameraReturn = back;
            angles.y *= Hand;
            angles.z *= Hand;
            arms.PushCamera(angles * settings.Camera);
        }

        // Tutmayı bırakır: gövde son duruşundan yığılır
        private void Release(EnemyReactions enemy, FinishSpot spot, float force, bool bursts)
        {
            held = null;
            enemy.Finish(-spot.Inward * 0.55f + Vector3.down * 0.5f, force, bursts);
            Reward();
            tookNoise = true;
        }

        #endregion

        #region Lavabo

        // Yüzü lavabonun kenarına çakılır, saçından kaldırılıp musluğa indirilir: musluk kopar, su fışkırır
        private IEnumerator SmashBasin(EnemyReactions enemy, FinishSpot spot)
        {
            Vector3 rim = spot.transform.position;
            Vector3 tap = spot.Source != null ? spot.Source.position : rim + spot.Inward * 0.33f;
            Vector3 standAt = At(spot, -0.52f * Hand, 0f, 0.78f);
            crouch = 0.4f;
            Drag raised = Pose(spot, At(spot, 0f, 0.44f, 0.24f), 28f, 0.14f, 0.62f);
            yield return DragTo(enemy, spot, raised, standAt, 0.62f);
            crouch = 0.5f;
            gaze = Vector3.Lerp(rim, tap, 0.35f) + Vector3.up * 0.1f;

            // İlk vuruş: kenar
            enemy.FightPose.StrikePoint = At(spot, 0f, 0.02f, -0.02f);
            enemy.FightPose.HandSpread = 0.2f;
            enemy.FightPose.MoveTo(FightPose.Braced, 0.16f);
            yield return Bring(enemy, Pose(spot, At(spot, 0f, 0.52f, 0.3f), 14f, 0.14f, 0.64f), 0.17f, 1f, 9f, new Vector3(0f, 0f, 0.04f));
            FinishSounds.Swing(rim);
            yield return Bring(enemy, Pose(spot, At(spot, 0f, 0.085f, 0.035f), 62f, 0.14f, 0.6f), 0.12f, 2f, -14f, new Vector3(0f, -0.05f, 0.13f));
            Hit(enemy, spot, rim + Vector3.up * 0.02f, 1f);
            spot.Crack();
            FinishSounds.Crack(spot.Kind, rim);
            FinishEffects.Chips(rim + Vector3.up * 0.1f, Vector3.down, 1);
            enemy.FightPose.MoveTo(FightPose.Limp, 0.35f);
            yield return HoldDown(enemy, 0.13f);

            // Saçından kaldırır, yüzü görünür
            yield return Bring(enemy, Pose(spot, At(spot, 0f, 0.47f, 0.16f), 2f, 0.14f, 0.5f, 10f), IsEnraged ? 0.2f : 0.34f, 1f, 11f, new Vector3(0f, 0f, 0.02f));
            CombatEffects.BloodSpit(drag.Skull + drag.Face * Vector3.forward * 0.1f, spot.Inward, 0.7f);
            yield return HoldDown(enemy, IsEnraged ? 0.03f : 0.12f);

            // İkinci vuruş: musluk
            stand = At(spot, -0.62f * Hand, 0f, 0.44f);
            Vector3 onTap = tap + Vector3.up * 0.09f - spot.Inward * 0.05f;
            FinishSounds.Swing(rim);
            yield return Bring(enemy, Pose(spot, onTap, 50f, 0.14f, 0.4f), 0.13f, 2.2f, -18f, new Vector3(0f, -0.05f, 0.14f));
            Hit(enemy, spot, tap, 1.6f);
            spot.Break(spot.Inward);
            FinishSounds.Shatter(spot.Kind, tap);
            FinishEffects.Chips(tap + Vector3.up * 0.1f, Vector3.down, 3);
            yield return HoldDown(enemy, 0.16f);

            if (IsEnraged)
            {
                // Öfke yetmez: bir kez daha
                yield return Bring(enemy, Pose(spot, At(spot, 0f, 0.42f, 0.12f), 10f, 0.14f, 0.5f), 0.17f, 1f, 9f, Vector3.zero);
                yield return Bring(enemy, Pose(spot, At(spot, 0f, 0.08f, 0.02f), 62f, 0.14f, 0.58f), 0.11f, 2.2f, -18f, new Vector3(0f, -0.05f, 0.14f));
                Hit(enemy, spot, rim, 1.8f);
                FinishSounds.Crack(spot.Kind, rim);
                yield return HoldDown(enemy, 0.08f);
            }
            // Kenara asılı kalır, sonra kayıp düşer
            yield return Bring(enemy, Pose(spot, At(spot, 0.02f, 0.07f, 0.12f), 58f, 0.14f, 0.62f), 0.2f, 1f, -6f, new Vector3(0f, -0.02f, 0.06f));
            Release(enemy, spot, 26f, IsEnraged);
        }

        // Kafa yüzeye çarptı: kan, ses, sarsıntı
        private void Hit(EnemyReactions enemy, FinishSpot spot, Vector3 point, float force)
        {
            Jolt(new Vector3(4.2f, -0.9f, 1.4f) * force, 14f);
            FinishSounds.Impact(spot.Kind, point, force);
            Vector3 way = (Vector3.down + spot.Inward * 0.4f).normalized;
            CombatEffects.BloodHit(point + Vector3.up * 0.03f, way, 0.75f * force);
            CombatEffects.BloodSpit(point + Vector3.up * 0.06f, -spot.Inward * 0.3f + Vector3.up * 0.6f, force);
            handBlood = Mathf.Min(1f, handBlood + 0.12f * force);
        }

        #endregion

        #region Tezgâh ve masa kenarı

        // Yüzü kenara çakılır, bir el bastırırken öteki yumruk olup enseye iner
        private IEnumerator SmashEdge(EnemyReactions enemy, FinishSpot spot)
        {
            Vector3 edge = spot.transform.position;
            crouch = 0.4f;
            Drag raised = Pose(spot, At(spot, 0f, 0.46f, 0.24f), 26f, 0.14f, 0.62f);
            yield return DragTo(enemy, spot, raised, At(spot, -0.54f * Hand, 0f, 0.76f), 0.6f);
            crouch = 0.5f;
            gaze = edge + Vector3.up * 0.12f;
            enemy.FightPose.StrikePoint = At(spot, 0f, 0.02f, -0.04f);
            enemy.FightPose.HandSpread = 0.24f;
            enemy.FightPose.MoveTo(FightPose.Braced, 0.16f);
            yield return Bring(enemy, Pose(spot, At(spot, 0f, 0.54f, 0.3f), 12f, 0.14f, 0.64f), 0.17f, 1f, 9f, new Vector3(0f, 0f, 0.04f));
            FinishSounds.Swing(edge);
            yield return Bring(enemy, Pose(spot, At(spot, 0f, 0.095f, -0.03f), 66f, 0.14f, 0.56f), 0.12f, 2f, -14f, new Vector3(0f, -0.05f, 0.13f));
            Hit(enemy, spot, edge, 1.3f);
            FinishEffects.Chips(edge + Vector3.up * 0.1f, Vector3.down, 1);
            enemy.FightPose.MoveTo(FightPose.Limp, 0.4f);
            yield return HoldDown(enemy, 0.14f);

            // Yumruk kalkar ve iner
            int blows = IsEnraged ? 3 : 2;
            HandPose mainFrom = Scripted(isMainRight);
            hands = Hands.Hammer;
            for (int blow = 0; blow < blows; blow++)
            {
                bool isLast = blow == blows - 1;
                float rise = blow == 0 ? 0.24f : 0.19f;
                float from = hammer = blow == 0 ? 0.4f : 0f;
                for (float time = 0f; time < rise; time += Time.deltaTime)
                {
                    float t = Glide(time / rise);
                    hammer = Mathf.Lerp(from, 1f, t);
                    grasp = Mathf.MoveTowards(grasp, 1f, Time.deltaTime * 5f);
                    WalkTo();
                    Watch(9f);
                    CarryHead(enemy, 1f);
                    PlaceDragHands(12f * Hand * t, new Vector3(0f, -0.02f, 0.08f));
                    if (blow == 0)
                        arms.Script(
                            isMainRight ? Scripted(false) : HandPose.Lerp(mainFrom, Scripted(false), t),
                            isMainRight ? HandPose.Lerp(mainFrom, Scripted(true), t) : Scripted(true),
                            12f * Hand * t, new Vector3(0f, -0.02f, 0.08f));
                    yield return null;
                }
                FinishSounds.Swing(edge);
                const float fall = 0.1f;
                for (float time = 0f; time < fall; time += Time.deltaTime)
                {
                    float t = Mathf.Pow(time / fall, 1.8f);
                    hammer = 1f - t;
                    WalkTo();
                    Watch(9f);
                    CarryHead(enemy, 1f);
                    PlaceDragHands(Mathf.Lerp(12f, -18f, t) * Hand, new Vector3(0f, Mathf.Lerp(-0.02f, -0.1f, t), 0.12f));
                    yield return null;
                }
                hammer = 0f;
                Drag sunk = drag;
                sunk.Skull += Vector3.down * 0.012f;
                drag = sunk;
                Hit(enemy, spot, edge, isLast ? 1.7f : 1.1f);
                yield return HoldDown(enemy, isLast ? 0.16f : 0.08f);
            }
            Release(enemy, spot, 22f, IsEnraged);
        }

        #endregion

        #region Ocak

        // Yüzü yanan göze bastırılır, çırpınır; sonunda demire çakılır
        private IEnumerator BurnFace(EnemyReactions enemy, FinishSpot spot)
        {
            Vector3 burner = spot.transform.position;
            crouch = 0.4f;
            Drag raised = Pose(spot, At(spot, 0f, 0.42f, 0.2f), 30f, 0.14f, 0.68f);
            yield return DragTo(enemy, spot, raised, At(spot, -0.5f * Hand, 0f, 0.84f), 0.62f);
            crouch = 0.45f;
            stand = At(spot, -0.58f * Hand, 0f, 0.6f);
            gaze = burner + Vector3.up * 0.12f;
            enemy.FightPose.StrikePoint = At(spot, 0f, 0.02f, 0.2f);
            enemy.FightPose.HandSpread = 0.24f;
            enemy.FightPose.MoveTo(FightPose.Braced, 0.14f);
            spot.Burn(true);

            // Direnir: kafa ateşe adım adım iner
            yield return Bring(enemy, Pose(spot, At(spot, 0f, 0.24f, 0.06f), 52f, 0.14f, 0.62f), 0.34f, 1f, -6f, new Vector3(0f, -0.03f, 0.1f));
            yield return Bring(enemy, Pose(spot, At(spot, 0f, 0.29f, 0.08f), 48f, 0.14f, 0.62f), 0.14f, 1f, 2f, new Vector3(0f, -0.02f, 0.08f));
            FinishSounds.Swing(burner);
            Drag burning = Pose(spot, At(spot, 0f, 0.1f, 0.01f), 74f, 0.14f, 0.6f);
            yield return Bring(enemy, burning, 0.12f, 1.8f, -15f, new Vector3(0f, -0.06f, 0.13f));
            Hit(enemy, spot, burner, 0.8f);

            enemy.FightPose.MoveTo(FightPose.Dragged, 0.2f);
            float burn = IsEnraged ? 1.5f : 1.1f;
            float nextSmoke = 0f;
            FinishSounds.Sizzle(burner);
            for (float time = 0f; time < burn; time += Time.deltaTime)
            {
                // Çırpınma sonlara doğru söner
                float wild = Mathf.InverseLerp(burn, burn * 0.55f, time);
                enemy.FightPose.Unsteady = 0.9f * wild;
                drag = burning;
                drag.Skull += (Quaternion.Euler(0f, drag.Yaw, 0f) * new Vector3(Mathf.Sin(time * 23f) * 0.014f, 0f, Mathf.Sin(time * 17f) * 0.01f)
                    + Vector3.up * (Mathf.Abs(Mathf.Sin(time * 11f)) * 0.02f)) * wild;
                WalkTo();
                Watch(9f);
                CarryHead(enemy, 1f);
                PlaceDragHands(-15f * Hand + 2f * Mathf.Sin(time * 11f) * wild, new Vector3(0f, -0.06f, 0.13f));
                arms.CameraLean = new Vector3(Mathf.Sin(time * 19f) * 0.35f, 0f, Mathf.Sin(time * 14f) * 0.5f) * (wild * settings.Camera);
                if (time >= nextSmoke)
                {
                    nextSmoke = time + 0.11f;
                    CombatEffects.Smoke(burner + Vector3.up * 0.1f);
                }
                yield return null;
            }
            arms.CameraLean = Vector3.zero;
            enemy.FightPose.Unsteady = 0f;
            enemy.FightPose.MoveTo(FightPose.Limp, 0.25f);

            yield return Bring(enemy, Pose(spot, At(spot, 0f, 0.46f, 0.16f), 12f, 0.14f, 0.62f), 0.26f, 1f, 10f, Vector3.zero);
            spot.Burn(false);
            FinishSounds.Swing(burner);
            yield return Bring(enemy, Pose(spot, At(spot, 0f, 0.09f, 0.04f), 70f, 0.14f, 0.6f), 0.12f, 2.2f, -18f, new Vector3(0f, -0.06f, 0.14f));
            Hit(enemy, spot, burner, 1.7f);
            spot.Break(Vector3.down);
            yield return HoldDown(enemy, 0.16f);
            Release(enemy, spot, 26f, IsEnraged);
        }

        #endregion

        #region Ayna

        // Yüzü aynaya geçirilir: önce çatlar, sonra dağılır; kırıkların üstünden aşağı kayar
        private IEnumerator SmashMirror(EnemyReactions enemy, FinishSpot spot)
        {
            Vector3 glass = spot.transform.position;
            float height = Mathf.Clamp(glass.y - transform.position.y, 1.4f, 1.62f) + transform.position.y - glass.y;
            Vector3 standAt = At(spot, -0.2f * Hand, 0f, 0.92f);
            Drag raised = Pose(spot, At(spot, 0f, height, 0.4f), 4f, 0f, 0.52f);
            yield return DragTo(enemy, spot, raised, standAt, 0.6f);
            stand = At(spot, -0.2f * Hand, 0f, 0.85f);
            gaze = At(spot, 0f, height - 0.05f, 0f);
            enemy.FightPose.StrikePoint = At(spot, 0f, height - 0.2f, 0.03f);
            enemy.FightPose.HandSpread = 0.26f;

            int slams = IsEnraged ? 3 : 2;
            for (int slam = 0; slam < slams; slam++)
            {
                bool isLast = slam == slams - 1;
                enemy.FightPose.MoveTo(slam == 0 ? FightPose.Braced : FightPose.Limp, 0.18f);
                yield return Bring(enemy, Pose(spot, At(spot, 0f, height + 0.03f, 0.4f), -8f, 0f, 0.52f), slam == 0 ? 0.16f : 0.24f, 1f, 11f, new Vector3(0f, 0f, 0.02f));
                FinishSounds.Swing(glass);
                yield return Bring(enemy, Pose(spot, At(spot, 0f, height, 0.115f), 6f, 0f, 0.36f), 0.12f, 2f, -16f, new Vector3(0f, -0.03f, 0.15f));
                float force = isLast ? 1.6f : 1.1f;
                Vector3 point = At(spot, 0f, height, 0.02f);
                Jolt(new Vector3(-2.8f, 1f, 1.8f) * force, 14f);
                FinishSounds.Impact(spot.Kind, point, force);
                CombatEffects.BloodHit(point - spot.Inward * 0.05f, spot.Inward, force);
                if (isLast)
                {
                    spot.Break(-spot.Inward);
                    FinishSounds.Shatter(spot.Kind, point);
                }
                else
                {
                    spot.Crack();
                    FinishSounds.Crack(spot.Kind, point);
                }
                FinishEffects.Chips(point - spot.Inward * 0.1f, spot.Inward, isLast ? 4 : 2);
                yield return HoldDown(enemy, isLast ? 0.2f : 0.1f);
            }

            // Duvardan aşağı sürtünerek kayar
            enemy.FightPose.MoveTo(FightPose.Limp, 0.3f);
            gaze = At(spot, 0f, height - 0.35f, 0f);
            crouch = 0.3f;
            yield return Bring(enemy, Pose(spot, At(spot, 0.03f, height - 0.34f, 0.12f), 0f, 0f, 0.44f, 12f), 0.42f, 1f, -8f, new Vector3(0f, -0.06f, 0.1f));
            CombatEffects.BloodHit(At(spot, 0f, height - 0.3f, 0.04f), spot.Inward, 0.5f);
            Release(enemy, spot, 10f, false);
        }

        #endregion

        #region Kanca

        // Yakasından sürüklenir, havaya kaldırılır ve sırtından kancaya geçirilir; orada asılı kalır
        private IEnumerator HangOnHook(EnemyReactions enemy, FinishSpot spot)
        {
            Vector3 tip = spot.transform.position;
            FinishSounds.Seize(enemy.HeadPoint);
            enemy.FightPose.MoveTo(FightPose.Lifted, 0.25f);
            yield return DriveBack(enemy, spot, At(spot, 0f, 0f, 0.98f), 0.36f, 0.6f);

            Transform him = enemy.transform;
            Quaternion facing = Quaternion.LookRotation(-spot.Inward);
            float floor = transform.position.y;
            Vector3 ground = him.position;
            ground.y = enemy.HipsPoint.y;
            // Kürek kemiklerinin arası, kalçadan bu kadar yukarıda ve geride
            const float back = 0.40f;
            float lift = tip.y - floor - (ground.y - floor + back);
            Vector3 above = ground + Vector3.up * (lift + 0.1f);
            Vector3 hung = At(spot, 0f, 0f, 0.13f);
            hung.y = floor + (ground.y - floor) + lift;

            // Kaldırır: önce çöker, sonra bacaklarından güç alır
            crouch = 0.22f;
            enemy.FightPose.StrikePoint = enemy.CollarPoint;
            for (float time = 0f; time < 0.52f; time += Time.deltaTime)
            {
                float t = Glide(Mathf.InverseLerp(0.1f, 0.52f, time));
                if (time > 0.14f)
                    crouch = 0f;
                Vector3 hips = Vector3.Lerp(ground, above, t);
                HoistTo(enemy, hips, facing, -4f * t, t, floor, 6f * t);
                arms.CameraLean = new Vector3(-3f * t, 0f, Mathf.Sin(time * 22f) * 0.4f * t) * settings.Camera;
                yield return null;
            }

            // Kancaya indirir
            FinishSounds.Swing(tip);
            for (float time = 0f; time < 0.15f; time += Time.deltaTime)
            {
                float t = Mathf.Pow(time / 0.15f, 1.8f);
                HoistTo(enemy, Vector3.Lerp(above, hung, t), facing, Mathf.Lerp(-4f, 5f, t), 1f, floor, Mathf.Lerp(6f, -12f, t));
                yield return null;
            }
            HoistTo(enemy, hung, facing, 5f, 1f, floor, -12f);
            arms.CameraLean = Vector3.zero;
            Jolt(new Vector3(3.8f, 1f, -2f), 13f);
            FinishSounds.Hook(tip);
            CombatEffects.BloodSpit(enemy.HeadPoint, -spot.Inward + Vector3.up * 0.2f, 1.2f);
            CombatEffects.BloodSpurt(tip - spot.Inward * 0.22f, -spot.Inward, 0.9f);
            enemy.FightPose.MoveTo(FightPose.Hooked, 0.1f, 0.6f);
            for (float time = 0f; time < 0.3f; time += Time.deltaTime)
            {
                HoistTo(enemy, hung, facing, 5f, 1f, floor, -12f);
                yield return null;
            }

            held = null;
            spot.IsTaken = true;
            enemy.HangOn(tip);
            Reward();
            tookNoise = true;
            StartCoroutine(TwitchOnHook(enemy));
        }

        private static IEnumerator TwitchOnHook(EnemyReactions enemy)
        {
            for (int i = 0; i < 4; i++)
            {
                yield return new WaitForSeconds(0.35f + 0.2f * i);
                if (enemy == null)
                    yield break;
                Vector3 way = Random.insideUnitSphere;
                way.y = 0f;
                enemy.Twitch(way.normalized * (16f - 3f * i));
                FinishSounds.Chain(enemy.HeadPoint, 0.7f - 0.15f * i);
            }
        }

        // Yüzü oyuncuya dönük düşmanı iter, sırtı eşyaya gelene kadar geri geri götürür
        private IEnumerator DriveBack(EnemyReactions enemy, FinishSpot spot, Vector3 standAt, float rootOut, float seconds)
        {
            Transform him = enemy.transform;
            HandPose leftFrom = arms.Shown(false);
            HandPose rightFrom = arms.Shown(true);
            grasp = 0.6f;
            arms.IsOpen = false;
            Vector3 start = transform.position;
            standAt.y = start.y;
            stand = start;
            float yawFrom = view.EyeAngles.y;
            float yawTo = Quaternion.LookRotation(spot.Inward).eulerAngles.y;
            Vector3 rootFrom = Quaternion.Euler(0f, -yawFrom, 0f) * (him.position - start);
            Vector3 end = At(spot, 0f, 0f, rootOut);
            Vector3 rootTo = Quaternion.Euler(0f, -yawTo, 0f) * (end - standAt);
            float facingFrom = Mathf.DeltaAngle(yawFrom + 180f, him.eulerAngles.y);
            for (float time = 0f; time < seconds; time += Time.deltaTime)
            {
                float t = Glide(time / seconds);
                float yaw = Mathf.LerpAngle(yawFrom, yawTo, t);
                stand = Vector3.Lerp(start, standAt, t);
                WalkTo();
                Vector3 root = transform.position + Quaternion.Euler(0f, yaw, 0f) * Vector3.Lerp(rootFrom, rootTo, t);
                root.y = start.y;
                enemy.MoveHeld(root, Quaternion.Euler(0f, yaw + 180f + facingFrom * (1f - t), 0f));
                gaze = enemy.HeadPoint - Vector3.up * 0.12f;
                Look(gaze, 12f);
                float hold = Glide(time / 0.16f);
                ThroatHands(enemy, out HandPose left, out HandPose right);
                arms.Script(HandPose.Lerp(leftFrom, left, hold), HandPose.Lerp(rightFrom, right, hold), 6f * Mathf.Sin(Mathf.PI * t), new Vector3(0f, -0.03f, 0.1f * hold));
                yield return null;
            }
            stand = standAt;
        }

        // Kaldırılan gövde: kalçası "hips" noktasında, eller yakada
        private void HoistTo(EnemyReactions enemy, Vector3 hips, Quaternion facing, float turn, float lift, float floor, float bodyYaw)
        {
            WalkTo();
            enemy.MoveHeld(new Vector3(hips.x, floor, hips.z), facing);
            enemy.FightPose.Tumble(hips, Quaternion.AngleAxis(turn, facing * Vector3.right), lift);
            enemy.FightPose.StrikePoint = enemy.CollarPoint;
            Look(enemy.HeadPoint - Vector3.up * 0.16f, 13f);
            ThroatHands(enemy, out HandPose left, out HandPose right);
            arms.Script(left, right, bodyYaw, new Vector3(0f, 0.05f * lift, 0.12f));
        }

        // Sağ el boğazda, sol el yakayı toplamış; ikisi de alttan yukarı iter
        private void ThroatHands(EnemyReactions enemy, out HandPose left, out HandPose right)
        {
            Vector3 ahead = Quaternion.Euler(0f, view.EyeAngles.y, 0f) * Vector3.forward;
            Vector3 aside = Quaternion.Euler(0f, view.EyeAngles.y, 0f) * Vector3.right;
            Vector3 throat = Vector3.Lerp(enemy.CollarPoint, enemy.HeadPoint, 0.34f);
            Vector3 collar = enemy.CollarPoint - Vector3.up * 0.07f;
            right = PalmAt(true, throat - ahead * 0.035f + aside * 0.02f, (Vector3.up * 0.75f + ahead * 0.55f - aside * 0.35f).normalized, ahead);
            left = PalmAt(false, collar - ahead * 0.02f - aside * 0.08f, (Vector3.up * 0.55f + ahead * 0.7f + aside * 0.35f).normalized, ahead);
        }

        #endregion

        #region Korkuluk

        // Sırtı korkuluğa dayanır, göğsünden ve bacağından kaldırılıp öteye devrilir
        private IEnumerator ThrowOver(EnemyReactions enemy, FinishSpot spot)
        {
            Vector3 rail = spot.transform.position;
            FinishSounds.Seize(enemy.HeadPoint);
            enemy.FightPose.MoveTo(FightPose.Held, 0.2f);
            yield return DriveBack(enemy, spot, At(spot, 0f, 0f, 0.82f), 0.2f, 0.6f);
            FinishSounds.Impact(spot.Kind, rail, 0.4f);
            Jolt(new Vector3(-1.8f, 0.8f, 1.2f), 14f);

            float yaw = Quaternion.LookRotation(spot.Inward).eulerAngles.y;
            float floor = transform.position.y;
            float top = rail.y - floor;
            Vector3 hips = FromFeet(enemy.HipsPoint, yaw);
            float edge = FromFeet(rail, yaw).z;
            enemy.FightPose.MoveTo(FightPose.Pinned, 0.3f);
            var beats = new[]
            {
                new Beat(0f, hips, 0f, 0f),
                new Beat(0.24f, new Vector3(0f, top + 0.08f, edge - 0.1f), -26f, 0.5f),
                new Beat(0.46f, new Vector3(0f, top + 0.24f, edge + 0.12f), -88f, 1f),
                new Beat(0.62f, new Vector3(0f, top + 0.02f, edge + 0.5f), -146f, 1f),
            };
            arms.IsOpen = false;
            yield return Carry(enemy, 0f, yaw, beats);
            held = null;
            enemy.Fling(spot.Inward * 1.9f + Vector3.down * 1.2f);
            Reward();
            tookNoise = true;
            Jolt(new Vector3(3f, 0f, 1f), 11f);
            FinishSounds.Swing(rail);

            // Ellerinden kayıp gider, oyuncu arkasından bakar
            HandPose left = Scripted(false);
            HandPose right = Scripted(true);
            crouch = 0f;
            // Kenara yaklaşıp aşağı bakar
            Vector3 from = transform.position;
            Vector3 over = At(spot, 0f, 0f, 0.4f);
            for (float time = 0f; time < 0.6f; time += Time.deltaTime)
            {
                float t = 1f - Mathf.Pow(1f - Mathf.Clamp01(time / 0.3f), 2f);
                stand = Vector3.Lerp(from, over, Glide(time / 0.5f));
                WalkTo();
                HandPose l = left, r = right;
                l.Wrist += new Vector3(0.03f, 0.02f, 0.08f) * t;
                r.Wrist += new Vector3(0.03f, 0.02f, 0.08f) * t;
                Look(At(spot, 0f, -1f, -0.75f), 6f);
                arms.Script(l, r, 0f, new Vector3(0f, -0.02f, 0.14f));
                yield return null;
            }
        }

        #endregion
    }
}
