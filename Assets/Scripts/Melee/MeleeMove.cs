using System;
using UnityEngine;

namespace DotGalacticos.Melee
{
    // Bir elin kamera uzayındaki duruşu (metre; x dışa, y yukarı, z ileri). Hep sağ ele göre yazılır,
    // sol elde x ekseni aynalanır.
    [Serializable]
    public struct HandPose
    {
        public Vector3 Wrist;

        [Tooltip("Parmak köklerinin baktığı yön (yumruğun önü)")]
        public Vector3 Fingers;

        [Tooltip("Avucun baktığı yön")]
        public Vector3 Palm;

        [Tooltip("Dirseğin kaçtığı yön")]
        public Vector3 Elbow;

        public static HandPose Lerp(HandPose a, HandPose b, float t)
        {
            return new HandPose
            {
                Wrist = Vector3.Lerp(a.Wrist, b.Wrist, t),
                Fingers = Vector3.Slerp(a.Fingers.normalized, b.Fingers.normalized, t),
                Palm = Vector3.Slerp(a.Palm.normalized, b.Palm.normalized, t),
                Elbow = Vector3.Slerp(a.Elbow.normalized, b.Elbow.normalized, t),
            };
        }

        public static HandPose Add(HandPose a, HandPose b, float share)
        {
            return new HandPose
            {
                Wrist = a.Wrist + b.Wrist * share,
                Fingers = a.Fingers + b.Fingers * share,
                Palm = a.Palm + b.Palm * share,
                Elbow = a.Elbow + b.Elbow * share,
            };
        }

        public static HandPose Scale(HandPose a, float share) => Add(default, a, share);

        // Kritik sönümlü yay: hızını koruyarak yumuşak kalkar, salınmadan oturur. frequency: 1/sn
        public static void Spring(ref HandPose value, ref HandPose speed, HandPose goal, float frequency, float deltaTime)
        {
            // Hedefin yönleri birim boyda değilse yarı yolda el başka tarafa döner
            goal = Unit(goal);
            float decay = Mathf.Exp(-frequency * deltaTime);
            HandPose away = Add(value, goal, -1f);
            HandPose pull = Add(speed, away, frequency);
            value = Add(goal, Add(away, pull, deltaTime), decay);
            speed = Scale(Add(speed, pull, -frequency * deltaTime), decay);
        }

        private static HandPose Unit(HandPose pose)
        {
            pose.Fingers = pose.Fingers.normalized;
            pose.Palm = pose.Palm.normalized;
            pose.Elbow = pose.Elbow.normalized;
            return pose;
        }

        // El yola çıktıktan sonra döner: bilek yumruğu ancak sonuna doğru çevirip kilitler
        public static HandPose Snap(HandPose a, HandPose b, float t)
        {
            HandPose pose = Lerp(a, b, t);
            float turn = t * t;
            pose.Fingers = Vector3.Slerp(a.Fingers.normalized, b.Fingers.normalized, Mathf.Lerp(t, turn, 0.5f));
            pose.Palm = Vector3.Slerp(a.Palm.normalized, b.Palm.normalized, turn);
            return pose;
        }
    }

    // Tekmede bacağın bir andaki duruşu. Yerler gözden ölçülür (metre; x sağa, y yukarı, z ileri),
    // bakışın aşağı yukarı eğiminden etkilenmez.
    [Serializable]
    public struct KickPose
    {
        [Tooltip("Ayak bileği")]
        public Vector3 Ankle;

        [Tooltip("Ayak ucunun baktığı yön")]
        public Vector3 Toes;

        [Tooltip("Tabanın baktığı yön")]
        public Vector3 Sole;

        [Tooltip("Dizin büküldüğü yön")]
        public Vector3 Knee;

        [Tooltip("Kalçanın kayması")]
        public Vector3 Hips;

        [Tooltip("Gövdenin geriye yatması (derece)")]
        public float Lean;

        [Tooltip("Bakışın ayağa doğru inmesi, yoksa bacak ekranın altında kalır (derece)")]
        public float LookDown;

        public static KickPose Lerp(KickPose a, KickPose b, float t)
        {
            return new KickPose
            {
                Ankle = Vector3.Lerp(a.Ankle, b.Ankle, t),
                Toes = Vector3.Slerp(a.Toes.normalized, b.Toes.normalized, t),
                Sole = Vector3.Slerp(a.Sole.normalized, b.Sole.normalized, t),
                Knee = Vector3.Slerp(a.Knee.normalized, b.Knee.normalized, t),
                Hips = Vector3.Lerp(a.Hips, b.Hips, t),
                Lean = Mathf.Lerp(a.Lean, b.Lean, t),
                LookDown = Mathf.Lerp(a.LookDown, b.LookDown, t),
            };
        }
    }

    // Tek bir vuruşun bütün verisi. Yeni vuruş eklemek için bu dosyadan bir tane daha oluşturmak yeterli.
    [CreateAssetMenu(fileName = "Hamle", menuName = "Dövüş/Hamle")]
    public class MeleeMove : ScriptableObject
    {
        [Header("Süreler (saniye)")]
        [Tooltip("Tuşa basıldıktan sonra yumruğun değdiği an")]
        public float ContactTime = 0.12f;
        public float RecoveryTime = 0.22f;

        [Tooltip("Toparlanmanın bu kadarı geçince öteki el vurabilir (0-1)")]
        [Range(0f, 1f)]
        public float ChainAt = 0.35f;

        [Header("Etki")]
        public int Damage = 6;
        public float Balance = 10f;

        [Tooltip("Ağırlık: darbe tepkisi, kan ve sesin gücü. 1 sağ direkt.")]
        public float Weight = 1f;

        [Tooltip("Öldüren vuruşta gövdeye verilen itme (N·s)")]
        public float Impulse = 12f;

        [Tooltip("Düşmanın geriye kaydığı mesafe (metre)")]
        public float Knockback = 0.1f;

        [Tooltip("Düşmanı adım adım geriletme gücü (N·s). 0 sendeletmez, 18'in üstü düşürür.")]
        public float Stumble;

        [Tooltip("Yere serilen ya da ölen düşmanın gövdesini savuran itme (N·s)")]
        public float Throw = 25f;

        [Tooltip("Sonuna kadar doldurulan vuruşun kazandığı güç payı; sadece basılı tutulan vuruşta")]
        public float ChargePower;

        [Tooltip("Yumruğun gittiği yön (kamera uzayı, sağ ele göre)")]
        public Vector3 Direction = new Vector3(-0.3f, 0.05f, 1f);

        [Header("Vuruş hissi")]
        [Tooltip("Temasta kolun ve düşmanın donduğu süre (saniye)")]
        public float Freeze = 0.06f;

        [Tooltip("Temasta kameranın itildiği açı (derece; x aşağı, y sağa, z yana yatma)")]
        public Vector3 CameraKick = new Vector3(-0.5f, -1f, 0.6f);

        [Tooltip("Kameranın toplanma hızı; küçüldükçe sarsıntı ağır ve uzun olur")]
        public float CameraReturn = 21f;

        [Tooltip("Vuruş dolarken bakışın yaslandığı açı (derece)")]
        public Vector3 CameraCoil;

        [Tooltip("Tuşa basıldığı an kameranın kıpırdadığı açı (derece)")]
        public Vector3 CameraStart = new Vector3(0.25f, -0.45f, 0.5f);

        [Tooltip("Yolun bu kadarı geçmeden bir şeye değmesi vuruş sayılmaz; kroşe omza, aparkat göğse takılmasın (0-1)")]
        [Range(0f, 1f)]
        public float HitFrom;

        [Header("Kolun yolu (kamera uzayı, sağ ele göre)")]
        [Tooltip("Hazırlığın temas süresindeki payı (0-1)")]
        [Range(0f, 0.9f)]
        public float WindupShare = 0.3f;
        public HandPose Windup;
        public HandPose Contact;

        [Tooltip("Hazırlıktan temasa giderken yolun ortasında eklenen sapma; kroşenin yayı")]
        public Vector3 Arc;

        [Tooltip("Vuruş dolarken elin hazırlık duruşundan geriye kayması (metre)")]
        public Vector3 CoilBack;

        [Tooltip("Değdikten sonra yumruğun savurup geçtiği yol (metre)")]
        public Vector3 Follow;

        [Tooltip("Değdikten sonra gövdenin dönmeye devam etmesi (derece)")]
        public float FollowYaw;

        [Tooltip("Gövdenin vuruşa dönüşü (derece)")]
        public float BodyYaw = 25f;

        [Tooltip("Omzun vuruşa sürülmesi (metre)")]
        public Vector3 BodyPush = new Vector3(0f, 0f, 0.1f);

        [Tooltip("Yumruğun gözden uzanabildiği mesafe; hedef daha uzaktaysa oyuncu aradaki farkı atılır (metre)")]
        public float Reach = 0.64f;

        [Tooltip("Açıksa iki el birlikte, açık avuçla iter")]
        public bool IsTwoHanded;

        [Tooltip("Koşarak vuruşta sıçrama yüksekliği (metre); 0 yerde kalır")]
        public float Leap;

        [Header("Tekme (sağ ayak)")]
        [Tooltip("Açıksa kol yerine bacak vurur")]
        public bool IsKick;

        [Tooltip("Ayak yerine diz vurur; sadece yakalanan düşmana")]
        public bool IsKnee;
        public KickPose KneeUp;
        public KickPose KickOut;
    }
}
