using System;
using UnityEngine;

namespace DotGalacticos.Sound
{
    // Miksin kanalları. Sahneler ve ses dosyaları numarayı saklar: sıra değişmesin, yenisi sona eklensin.
    public enum SoundBus
    {
        Guns,
        Impacts,
        Melee,
        Voice,
        Foley,
        World,
        Ambience,
        Interface,
        Mood,
    }

    public enum SoundPlace
    {
        Everywhere,
        Indoors,
        Outdoors,
    }

    public enum SoundEar
    {
        Everyone,

        [Tooltip("Sadece sesi oyuncunun kendisi çıkarınca")]
        Own,

        [Tooltip("Sadece başkası çıkarınca")]
        Others,
    }

    // Bir ses olayının üst üste binen parçalarından biri: silahın gövdesi, bası, mekaniği, kuyruğu...
    [Serializable]
    public class SoundLayer
    {
        public string Name = "Katman";

        [Tooltip("Her seferinde biri çalar, aynısı art arda gelmez")]
        public AudioClip[] Clips = new AudioClip[0];

        [Range(0f, 1.5f)]
        public float Volume = 1f;

        [Tooltip("Ses yüksekliğinin rastgele oynaması")]
        [Range(0f, 0.5f)]
        public float VolumeSpread = 0.08f;

        [Range(0.3f, 2f)]
        public float Pitch = 1f;

        [Range(0f, 0.4f)]
        public float PitchSpread = 0.04f;

        [Tooltip("Olaydan kaç saniye sonra çalar")]
        public float Delay;

        public float DelaySpread;

        [Range(0f, 1f)]
        public float Chance = 1f;

        public SoundPlace Place;
        public SoundEar Ear;

        [Tooltip("Bu mesafeden yakında duyulmaz (metre). 0: hep duyulur")]
        public float From;

        [Tooltip("Bu mesafeden uzakta duyulmaz (metre). 0: sınır yok")]
        public float To;

        [Tooltip("Yukarıdaki sınırlarda kaç metrede açılıp kapanır")]
        public float Fade = 6f;

        [Tooltip("Olayın şiddeti bunun altındaysa çalmaz: hafif yumrukta kemik sesi olmasın")]
        [Range(0f, 1f)]
        public float MinStrength;

        [Tooltip("Bu katmandan aynı anda en çok kaç tane. Seri atışta kuyruklar üst üste yığılmasın. 0: sınır yok")]
        public int Limit;

        public float WeightAt(float distance)
        {
            float weight = 1f;
            float fade = Mathf.Max(0.01f, Fade);
            if (From > 0f)
                weight *= Mathf.Clamp01((distance - From) / fade + 0.5f);
            if (To > 0f)
                weight *= Mathf.Clamp01((To - distance) / fade + 0.5f);
            return weight;
        }

        public bool IsFor(bool isOwn)
        {
            return Ear == SoundEar.Everyone || Ear == SoundEar.Own == isOwn;
        }

        // indoors: 0 açık hava, 1 kapalı oda
        public float WeightIn(float indoors)
        {
            switch (Place)
            {
                case SoundPlace.Indoors:
                    return indoors;
                case SoundPlace.Outdoors:
                    return 1f - indoors;
                default:
                    return 1f;
            }
        }
    }

    // Oyundaki bir an ("AK ateş etti", "porselen kırıldı") ve onu oluşturan katmanlar.
    // Dosyalar Assets/Resources/Audio altında durur; klasörü ve adı GameAudio.Play'e verilen addır:
    // Gun/Rifle.asset, "Gun.Rifle" diye çağrılır.
    [CreateAssetMenu(fileName = "Yeni Ses", menuName = "Sins/Katmanlı Ses", order = 0)]
    public class SoundEvent : ScriptableObject
    {
        public SoundBus Bus = SoundBus.World;

        [Range(0f, 1.5f)]
        public float Volume = 1f;

        [Tooltip("Ses bu mesafeye kadar tam duyulur, sonra azalır (metre)")]
        public float MinDistance = 2f;

        [Tooltip("Ses bu mesafede biter (metre)")]
        public float Range = 40f;

        [Tooltip("Duvar ve kapı arkasında ne kadar boğulur")]
        [Range(0f, 1f)]
        public float Occlusion = 1f;

        [Tooltip("Odanın yankısına ne kadar girer")]
        [Range(0f, 1.1f)]
        public float Reverb = 1f;

        [Tooltip("Küçük olan önce gelir; ses kanalı kalmayınca büyük olan susar")]
        [Range(0, 255)]
        public int Priority = 128;

        [Tooltip("Aynı olay bu süre içinde yeniden çalmaz (saniye)")]
        public float Cooldown;

        [Tooltip("Çalarken müziği ve ortamı ne kadar bastırır")]
        [Range(0f, 1f)]
        public float Duck;

        [Tooltip("Durdurulana kadar döner")]
        public bool IsLoop;

        [Tooltip("Uzaktan sesin hızıyla, geç gelir")]
        public bool Travels;

        [Tooltip("Ağır çekimde ve duraklatmada değişmez (arayüz, kalp atışı)")]
        public bool IgnoresTime;

        public SoundLayer[] Layers = new SoundLayer[0];

        // Yüklendiği ad; hata ayıklama ekranı için
        [NonSerialized]
        public string Id;

        // Uzaklıkla azalma: MinDistance'a kadar tam, Range'de sıfır
        public float GainAt(float distance)
        {
            if (distance <= MinDistance)
                return 1f;
            if (distance >= Range)
                return 0f;
            float natural = MinDistance / distance;
            float left = 1f - Mathf.InverseLerp(Range * 0.6f, Range, distance);
            return natural * left;
        }
    }
}
