using System.Collections;
using DotGalacticos.Melee;
using UnityEngine;

namespace DotGalacticos.Melee
{
    [System.Serializable]
    public class PounceSettings
    {
        [Tooltip("Oyuncuya bu kadar yaklaşınca sıçrar (metre). Daha uzaktaysa önce koşar.")]
        [Range(1.5f, 6f)]
        public float Range = 4.2f;

        [Tooltip("Sıçramadan önce çöktüğü süre (saniye); oyuncunun tepki verebileceği an")]
        [Range(0.1f, 1.5f)]
        public float Warning = 0.36f;

        [Tooltip("Yere devirirken verdiği hasar")]
        public int Damage = 6;

        [Tooltip("Üstündeyken her yumruğun hasarı")]
        public int PunchDamage = 5;

        [Tooltip("Üstündeyken iki yumruk arası (saniye)")]
        [Range(0.5f, 3f)]
        public float PunchEvery = 0.95f;

        [Tooltip("Üstünden atmak için Q'ya kaç kez basılır")]
        [Range(1, 20)]
        public int Presses = 7;

        [Tooltip("Oyuncu kurtulamazsa düşman bu kadar sonra kendi kalkar (saniye)")]
        public float PinTime = 5f;

        [Tooltip("Sıçrarken attığı bağırış; boşsa düşmanın kendi acı sesi çalar")]
        public AudioClip Scream;
    }
}

// Düşman oyuncunun üstüne atlar: gerekirse koşup yaklaşır, çöker, sıçrar, sırtüstü yere devirir ve üstünde yumruk atar.
// Kenara çekilen oyuncu kurtulur; havadayken vurulan, tekmelenen ya da savuşturulan düşman yere serilir.
// Sahneye elle konmaz: EnemyPounce.Begin düşmana kendisi ekler.
[DisallowMultipleComponent]
public class EnemyPounce : MonoBehaviour
{
    // Yerdeki oyuncunun ayaklarından düşmanın kalçasına (metre)
    private const float PinDistance = 0.74f;
    private const float PinHips = 0.42f;
    private const float PinPitch = 32f;

    private const float FlightSpeed = 7.5f;
    private const float Arc = 0.3f;

    // Konduğunda kalçası oyuncuya bundan uzaksa ıskalamıştır (metre)
    private const float CatchDistance = 1f;

    // Sıçrayınca yolun bu kadarında oyuncuyu izler; sonrasında kenara çekilen kurtulur
    private const float Tracking = 0.4f;
    private const float RunTime = 12f;
    private const int WallMask = (1 << 0) | (1 << 7) | (1 << 8) | (1 << 16);

    // Aynı anda tek düşman atlar
    private static EnemyPounce leaper;

    private EnemyController controller;
    private EnemyReactions reactions;
    private PlayerMelee opponent;
    private PounceSettings settings;
    private Vector3 way;
    private float standingHips;

    public bool IsRunning { get; private set; }
    public bool IsPinning { get; private set; }
    public int Strength => settings.Presses;
    public Vector3 FacePoint => reactions.HeadPoint;

    public static EnemyPounce Begin(EnemyController enemy, PounceSettings settings)
    {
        if (!enemy.TryGetComponent(out EnemyPounce pounce))
            pounce = enemy.gameObject.AddComponent<EnemyPounce>();
        if (!pounce.IsRunning)
        {
            pounce.settings = settings;
            pounce.IsRunning = true;
            pounce.StartCoroutine(pounce.Run());
        }
        return pounce;
    }

    private void OnDisable()
    {
        IsRunning = IsPinning = false;
        if (leaper == this)
            leaper = null;
    }

    private IEnumerator Run()
    {
        yield return Perform();
        SetRushing(false);
        IsRunning = IsPinning = false;
        if (leaper == this)
            leaper = null;
    }

    // Siper almaz, ateş etmez; doğruca oyuncuya koşar
    private void SetRushing(bool rushes)
    {
        if (controller != null && controller.Tactics != null)
            controller.Tactics.IsRushing = rushes;
    }

    private IEnumerator Perform()
    {
        controller = GetComponent<EnemyController>();
        reactions = GetComponent<EnemyReactions>();
        GameObject player = GameObject.FindGameObjectWithTag("Player");
        opponent = player != null ? player.GetComponent<PlayerMelee>() : null;
        // Yeni doğan düşmanın Start'ı çalışsın
        yield return null;
        yield return null;
        if (opponent == null || reactions == null || reactions.Melee == null)
        {
            // Boss ya da fizik gövdesi olmayan düşman sıçrayamaz, düz saldırır
            controller.Alert();
            yield break;
        }

        controller.SetPassive(false);
        SetRushing(true);
        float giveUp = Time.time + RunTime;
        float nextAlert = 0f;
        while (!CanLeap())
        {
            if (controller.isDie || !opponent.IsAlive || Time.time > giveUp)
                yield break;
            if (Time.time >= nextAlert && !controller.IsReacting)
            {
                nextAlert = Time.time + 0.5f;
                controller.Alert();
            }
            yield return null;
        }
        leaper = this;
        SetRushing(false);
        if (!reactions.BeginLeap())
            yield break;

        yield return Crouch();
        if (!reactions.IsLeaping)
            yield break;
        yield return Fly();
        if (!reactions.IsLeaping)
            yield break;

        Vector3 miss = opponent.transform.position - transform.position;
        miss.y = 0f;
        bool isReached = miss.magnitude < CatchDistance
            && !Physics.Linecast(transform.position + Vector3.up * 0.9f, opponent.EyePosition, WallMask, QueryTriggerInteraction.Ignore);
        int before = controller.PlayerHealthNow;
        BlowResult result = isReached
            ? opponent.ReceivePounce(this, settings.Damage, way)
            : BlowResult.Missed;
        controller.ReportHurt(before);
        switch (result)
        {
            case BlowResult.Body:
                yield return Pin();
                break;
            case BlowResult.Parried:
                reactions.FallFromLeap(Vector3.Cross(Vector3.up, way) * 2.6f + way);
                break;
            case BlowResult.Blocked:
                reactions.FallFromLeap(-way * 2f);
                break;
            default:
                yield return StandUp(0.22f, way * 0.5f);
                reactions.EndLeap(0.8f);
                break;
        }
    }

    private void Update()
    {
        // Havada vurulan düşman artık oyuncuyu tutmaz
        if (IsPinning && !reactions.IsLeaping)
            IsPinning = false;
    }

    private Vector3 ToPlayer
    {
        get
        {
            Vector3 to = opponent.transform.position - transform.position;
            to.y = 0f;
            return to;
        }
    }

    private bool CanLeap()
    {
        if (leaper != null && leaper != this || controller.IsReacting || !reactions.IsStanding || !opponent.CanBePounced)
            return false;
        if (ToPlayer.magnitude > settings.Range || Mathf.Abs(opponent.transform.position.y - transform.position.y) > 0.8f)
            return false;
        // Göğüs ve diz hizasında yol açık olmalı
        Vector3 up = Vector3.up;
        return !Physics.Linecast(transform.position + up * 1.3f, opponent.EyePosition, WallMask, QueryTriggerInteraction.Ignore)
            && !Physics.Linecast(
                transform.position + up * 0.6f, opponent.transform.position + up * 0.6f, WallMask, QueryTriggerInteraction.Ignore);
    }

    private IEnumerator Crouch()
    {
        way = ToPlayer.sqrMagnitude > 0.01f ? ToPlayer.normalized : transform.forward;
        standingHips = Mathf.Clamp(reactions.HipsPoint.y - transform.position.y, 0.6f, 1.2f);
        EnemyFightPose pose = reactions.FightPose;
        pose.IsFrozen = false;
        pose.MoveTo(FightPose.LeapCrouch, Mathf.Min(0.22f, settings.Warning), 0.7f);
        if (settings.Scream != null)
            AudioSource.PlayClipAtPoint(settings.Scream, reactions.HeadPoint, PlayerPrefs.GetFloat("SFXVolume", 1f));
        else
            controller.OnHurtSound();
        for (float time = 0f; time < settings.Warning && reactions.IsLeaping; time += Time.deltaTime)
        {
            if (ToPlayer.sqrMagnitude > 0.01f)
                way = ToPlayer.normalized;
            Aim();
            reactions.MoveLeap(
                transform.position,
                Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(way), 540f * Time.deltaTime));
            yield return null;
        }
    }

    private void Aim(float fists = 0f)
    {
        if (controller.Aim != null)
            controller.Aim.Fists = Mathf.MoveTowards(controller.Aim.Fists, fists, 8f * Time.deltaTime);
        reactions.FightPose.LookPoint = opponent.EyePosition;
    }

    private Vector3 Landing()
    {
        Vector3 point = opponent.transform.position;
        // Dibindeyse geriye sıçramaz
        return point - way * Mathf.Min(PinDistance, ToPlayer.magnitude);
    }

    private IEnumerator Fly()
    {
        EnemyFightPose pose = reactions.FightPose;
        Vector3 from = transform.position;
        Vector3 to = Landing();
        float length = Mathf.Clamp(Vector3.Distance(from, to) / FlightSpeed, 0.3f, 0.6f);
        pose.MoveTo(FightPose.LeapFly, 0.16f, 0.7f);
        MeleeSettings.PlayAt(MeleeSettings.Current.Whoosh, reactions.ChestPoint, 0.9f, 0.7f);
        // Çömeldiği yükseklikten kalkar
        float launch = Mathf.Clamp(pose.HipsPoint.y - from.y, 0.4f, 1.2f);
        bool isReaching = false;
        for (float time = 0f; time < length && reactions.IsLeaping; time += Time.deltaTime)
        {
            float t = time / length;
            if (t < Tracking)
            {
                if (ToPlayer.sqrMagnitude > 0.25f)
                    way = ToPlayer.normalized;
                to = Landing();
            }
            if (!isReaching && t > 0.55f)
            {
                isReaching = true;
                pose.MoveTo(FightPose.PinGrip, 0.16f);
            }
            Vector3 root = Vector3.Lerp(from, to, t);
            // Araya duvar ya da kapanan bir kapı girdiyse orada durur
            if (Physics.Raycast(transform.position + Vector3.up * 0.9f, way, 0.35f, WallMask, QueryTriggerInteraction.Ignore))
                yield break;
            Aim(isReaching ? 0.75f : 0f);
            pose.StrikePoint = opponent.CollarPoint;
            float height = Mathf.Lerp(launch, PinHips + 0.25f, t * t) + Arc * 4f * t * (1f - t);
            Place(root, height, Mathf.Lerp(0f, PinPitch, Mathf.SmoothStep(0f, 1f, t)), Mathf.Sin(Mathf.PI * Mathf.Min(1f, t + 0.25f)), 0f);
            yield return null;
        }
    }

    // root: ayaklarının yerdeki izi, hips: kalçanın yerden yüksekliği, pitch: öne yatma
    private void Place(Vector3 root, float hips, float pitch, float lift, float straddle)
    {
        Quaternion facing = Quaternion.LookRotation(way);
        reactions.MoveLeap(root, facing);
        EnemyFightPose pose = reactions.FightPose;
        pose.Tumble(root + Vector3.up * hips, Quaternion.AngleAxis(pitch, facing * Vector3.right), Mathf.Clamp01(lift));
        pose.KeepsAim = true;
        pose.Straddle = straddle;
    }

    private IEnumerator Pin()
    {
        IsPinning = true;
        EnemyFightPose pose = reactions.FightPose;
        CombatEffects.BloodSpit(opponent.CollarPoint, way, 0.4f);
        Vector3 root = transform.position;
        float started = Time.time;
        float nextPunch = Time.time + 0.8f;
        // 0 yakada, 1 kalkıyor, 2 iniyor, 3 geri dönüyor
        int beat = 0;
        float beatEnd = 0f;
        while (reactions.IsLeaping && opponent.IsPinnedBy(this))
        {
            float time = Time.time - started;
            if (beat == 0 && time > settings.PinTime)
                break;
            Vector3 goal = opponent.transform.position - way * PinDistance;
            root = Vector3.Lerp(root, goal, 1f - Mathf.Exp(-18f * Time.deltaTime));
            float settle = Mathf.SmoothStep(0f, 1f, time / 0.14f);
            // Oyuncu altında çırpındıkça sarsılır
            float buck = Mathf.Sin(Time.time * 11f) * 0.012f + Mathf.Sin(Time.time * 7.3f) * 0.01f;
            Place(root, Mathf.Lerp(PinHips + 0.25f, PinHips, settle) + buck, PinPitch + Mathf.Sin(Time.time * 6.1f) * 2f, 1f - settle, settle);
            Aim(0.9f);

            if (beat == 0 && Time.time >= nextPunch)
            {
                beat = 1;
                beatEnd = Time.time + 0.3f;
                pose.StrikesRight = true;
                pose.MoveTo(FightPose.PinRaise, 0.24f, 0.7f);
            }
            else if (beat == 1 && Time.time >= beatEnd)
            {
                beat = 2;
                beatEnd = Time.time + 0.1f;
                pose.MoveTo(FightPose.PinHit, 0.1f, 1.7f);
            }
            else if (beat == 2 && Time.time >= beatEnd)
            {
                beat = 3;
                beatEnd = Time.time + 0.12f;
                int before = controller.PlayerHealthNow;
                opponent.TakePinHit(settings.PunchDamage, pose.StrikePoint);
                controller.ReportHurt(before);
            }
            else if (beat == 3 && Time.time >= beatEnd)
            {
                beat = 0;
                nextPunch = Time.time + Mathf.Max(0.1f, settings.PunchEvery - 0.52f);
                pose.MoveTo(FightPose.PinGrip, 0.22f);
            }
            pose.StrikePoint = beat == 0 ? opponent.CollarPoint : opponent.EyePosition + (reactions.HeadPoint - opponent.EyePosition).normalized * 0.2f;
            yield return null;
        }
        IsPinning = false;
        if (!reactions.IsLeaping)
            yield break;
        opponent.EndPin();
        yield return StandUp(0.45f, -way * 0.6f);
        reactions.EndLeap(0.35f);
    }

    // Yattığı duruştan ayağa döner. shift: bu sırada kaydığı yol
    private IEnumerator StandUp(float seconds, Vector3 shift)
    {
        EnemyFightPose pose = reactions.FightPose;
        pose.MoveTo(FightPose.LeapCrouch, seconds * 0.6f);
        Vector3 from = transform.position;
        if (Physics.Raycast(from + Vector3.up * 0.6f, shift.normalized, shift.magnitude + 0.3f, WallMask, QueryTriggerInteraction.Ignore))
            shift = Vector3.zero;
        float hips = Mathf.Max(PinHips, pose.HipsPoint.y - from.y);
        float straddle = pose.Straddle;
        for (float time = 0f; time < seconds && reactions.IsLeaping; time += Time.deltaTime)
        {
            float t = Mathf.SmoothStep(0f, 1f, time / seconds);
            Aim();
            Place(from + shift * t, Mathf.Lerp(hips, standingHips - 0.22f, t), PinPitch * (1f - t), 0f, straddle * (1f - t));
            yield return null;
        }
    }

    // Oyuncu üstünden attı
    public void ThrowOff()
    {
        IsPinning = false;
        reactions.FallFromLeap(-way * 2.8f + Vector3.up * 1.4f);
    }
}
