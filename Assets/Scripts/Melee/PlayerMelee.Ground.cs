using UnityEngine;

namespace DotGalacticos.Melee
{
    // Yatan ya da kalkmaya çalışan düşmana vurmak. Ayakta durandan farkı: vuruş baştan bir gövde parçasını seçer,
    // oyuncu kolu oraya gerçekten yetişecek kadar çömelip yaklaşır ve zemin yumruğun yolunu kesmez.
    public partial class PlayerMelee
    {
        // Yatanın gövde parçaları bu uzaklığa kadar aranır (metre)
        private const float LyingSearch = 2.1f;

        // Bakıştan en çok sapma (derece)
        private const float LyingAngle = 42f;

        // Bundan düz bakarken yumruk yerdekine inmez, ayak iner: baş kendiliğinden öne düşmesin (derece)
        private const float PunchDownPitch = 12f;

        // Göz, vurulacak yerin bu kadar üstüne iner (metre); kolun boyu ancak bu kadarına yeter
        private const float EyeAbove = 0.56f;

        // Oyuncunun ayağı vurulacak yerden bu kadar uzakta durur (metre)
        private const float PunchStand = 0.79f;
        private const float StompStand = 0.52f;
        private const float StepBack = 0.4f;

        // Seçilen parça temas anında bu kadar yakındaysa vuruş oturur (metre)
        private const float LowContact = 0.75f;

        // Ayaktayken yere inen ilk yumruk çömelmeye yetecek kadar sürer (saniye)
        private const float DropTime = 0.23f;
        private const float QuickestLow = 0.12f;

        private Collider lowPart;

        private bool IsLowStrike =>
            lowPart != null && target != null && target.IsLow && move != null
            && !move.IsKnee && !move.IsTwoHanded && move.Leap <= 0f;

        private bool IsPunchingLow => IsLowStrike && !move.IsKick;

        private float LookPitch => Mathf.DeltaAngle(0f, view.EyeAngles.x);

        // En kısa vuruş süresi
        private float LeastContact => IsPunchingLow ? Mathf.Lerp(DropTime, QuickestLow, view.Stoop) : ShortestStraight;

        // Ayaktaki ile yerdeki arasında bakış karar verir: yerdekine bakan, arkasında dikilen birine vurmaz
        private EnemyReactions ChooseTarget(float reach)
        {
            EnemyReactions standing = FindTarget(reach, SearchAngle);
            EnemyReactions lying = FindFallen(FallenRange, LyingAngle, true);
            if (standing == null || lying == null)
                return standing != null ? standing : lying;
            return AngleTo(lying) + 4f < AngleTo(standing) ? lying : standing;
        }

        private float AngleTo(EnemyReactions enemy)
        {
            Vector3 eye = view.EyePosition;
            Vector3 forward = Quaternion.Euler(view.EyeAngles) * Vector3.forward;
            return Mathf.Min(Vector3.Angle(forward, enemy.ChestPoint - eye), Vector3.Angle(forward, enemy.HeadPoint - eye));
        }

        // Yerde yatan düşman. isLoose: bakış ona tam inmese de yönü tutuyorsa sayılır
        private EnemyReactions FindFallen(float radius, float maxAngle, bool isLoose = false)
        {
            Vector3 level = Quaternion.Euler(0f, view.EyeAngles.y, 0f) * Vector3.forward;
            EnemyReactions best = null;
            float bestAngle = maxAngle;
            int count = Physics.OverlapSphereNonAlloc(
                transform.position + Vector3.up * 0.3f, radius, found, BoneMask, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                EnemyReactions enemy = found[i].GetComponentInParent<EnemyReactions>();
                if (enemy == null || !enemy.IsDown)
                    continue;
                float angle = AngleTo(enemy);
                if (isLoose)
                {
                    // Ayağının dibindeki parça hangi yöne düşerse düşsün uzanılır
                    Vector3 way = found[i].bounds.center - transform.position;
                    way.y = 0f;
                    angle = Mathf.Min(angle, way.magnitude < 0.45f ? 20f : Vector3.Angle(level, way) + 6f);
                }
                if (angle >= bestAngle)
                    continue;
                bestAngle = angle;
                best = enemy;
            }
            return best;
        }

        // Vurulacak parça: yetişilebilenler içinde önce kafa, sonra gövde, yoksa en yakını
        private void PickLowPart()
        {
            lowPart = null;
            if (target == null || held != null || !target.IsLow)
                return;
            Vector3 eye = view.EyePosition;
            Vector3 forward = Quaternion.Euler(view.EyeAngles) * Vector3.forward;
            float best = float.MaxValue;
            int count = Physics.OverlapSphereNonAlloc(
                transform.position + Vector3.up * 0.4f, LyingSearch, found, BoneMask, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                if (found[i].GetComponentInParent<EnemyReactions>() != target)
                    continue;
                Vector3 center = found[i].bounds.center;
                Vector3 way = center - transform.position;
                way.y = 0f;
                float score = Mathf.Max(0f, way.magnitude - 1.35f) * 5f + Vector3.Angle(forward, center - eye) / 45f;
                if (Vector3.Distance(center, target.HeadPoint) < 0.2f)
                    score -= 0.7f;
                else if (Vector3.Distance(center, target.ChestPoint) < 0.24f || Vector3.Distance(center, target.BellyPoint) < 0.2f)
                    score -= 0.45f;
                if (score >= best)
                    continue;
                best = score;
                lowPart = found[i];
            }
        }

        // Parçanın üstüne yürür; tam tepesindeyse yarım adım geri çekilir
        private Vector3 LowLunge(Vector3 surface, float timeLeft)
        {
            Vector3 way = surface - transform.position;
            way.y = 0f;
            float stand = !move.IsKick ? PunchStand : move == settings.Stomp ? StompStand : move.Reach;
            float gap = Mathf.Clamp(way.magnitude - stand, -StepBack, settings.Lunge * RageReach);
            if (Mathf.Abs(gap) < 0.02f)
                return Vector3.zero;
            Vector3 along = way.magnitude > 0.05f ? way.normalized : transform.forward;
            return along * Mathf.Clamp(gap / Mathf.Max(timeLeft, 0.04f), -3.5f, MaxLungeSpeed * RageReach);
        }

        // Çömelme payı: göz, vurulacak yere kolun yeteceği yüksekliğe iner. Seri sürerken öyle kalır.
        private bool TendLowStance(float deltaTime, bool isUnarmed, out float stoop)
        {
            bool isBusy = fighter.State == FighterState.Windup || fighter.State == FighterState.Strike
                || fighter.State == FighterState.Contact || fighter.State == FighterState.Recovery
                || fighter.State == FighterState.Ready && Time.time < chainUntil + 0.12f;
            bool isLow = isUnarmed && isBusy && IsPunchingLow && !target.IsLifeless;
            stoop = 0f;
            float down = 0f;
            if (isLow)
            {
                Vector3 point = lowPart.bounds.center;
                stoop = view.StoopTo(point.y + 0.08f + EyeAbove);
                // Bakış oyuncunundur ve olduğu yerde kalır; görüntü yumruğun indiği yere eğilir, sonra geri gelir
                Vector3 way = point - view.EyePosition;
                float ahead = Mathf.Max(0.3f, new Vector2(way.x, way.z).magnitude);
                down = Mathf.Clamp(Mathf.Atan2(-way.y, ahead) * Mathf.Rad2Deg - LookPitch - 3f, 0f, 32f);
            }
            else if (isHauling && target != null)
            {
                Vector3 way = target.CollarPoint - view.EyePosition;
                float ahead = Mathf.Max(0.35f, new Vector2(way.x, way.z).magnitude);
                down = Mathf.Clamp(Mathf.Atan2(-way.y, ahead) * Mathf.Rad2Deg - LookPitch - 8f, 0f, 34f);
            }
            else if (held != null && fighter.State != FighterState.Finishing && fighter.State != FighterState.Grabbing)
                down = Mathf.Clamp(HoldLook - Mathf.Max(0f, LookPitch), 0f, HoldLook);
            view.LookDown = Mathf.Lerp(view.LookDown, down, 1f - Mathf.Exp(-(isLow ? 13f : 7f) * deltaTime));
            if (!isLow && view.LookDown < 0.02f)
                view.LookDown = 0f;
            return isLow;
        }
    }
}
