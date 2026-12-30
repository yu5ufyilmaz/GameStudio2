using System;
using System.Collections.Generic;
using UnityEngine;

namespace DotGalacticos.Melee
{
    // Öfke vurdukça, savuşturdukça, öldürdükçe ve dayak yedikçe birikir. Dolunca oyuncu kendinden geçer: elleri ve
    // gövdesi titrer, öne eğilir, daha hızlı ve ezici vurur, hafif darbe onu durdurmaz. Öfke kendi kendine yanıp
    // tükenir; titreme de onunla birlikte biter.
    public partial class PlayerMelee
    {
        // Öfkeliyken saniyede yanan miktar. Vurmak biraz uzatır ama en geç LongestFury sonra sönmeye başlar.
        private const float FuryBurn = 6.5f;
        private const float FuryGain = 0.3f;
        private const float LongestFury = 18f;

        // Öfkenin patladığı an (saniye) ve irkilttiği çevre (metre)
        private const float RoarTime = 0.8f;
        private const float RoarReach = 4.5f;

        private float rage;
        private float rageHeldUntil;
        private float enragedSince;
        private float roarUntil;
        private bool hasRoared;
        private readonly HashSet<EnemyReactions> startled = new HashSet<EnemyReactions>();

        // Halin gövdeye yerleşmesi: patlayınca hızla dolar, sönünce ağır ağır boşalır (0-1)
        private float fury;
        private float handBlood;
        private AudioSource breath;
        private bool isRageUnlocked = true;

        public event Action Enraged;
        public event Action Calmed;

        public bool IsEnraged { get; private set; }

        // Birikmiş öfke (0-1); arayüzdeki mühür bununla yanar
        public float Rage => rage / 100f;

        // Kapalıyken öfke hiç birikmez. Bölüm başında kapatılıp sonra açılabilir.
        public bool IsRageUnlocked
        {
            get => isRageUnlocked;
            set
            {
                isRageUnlocked = value;
                if (value)
                    return;
                rage = 0f;
                if (IsEnraged)
                    Calm();
            }
        }

        // Olaylar öfkeyi doğrudan başlatabilir (örneğin öğretme anında)
        public void Enrage()
        {
            if (!isRageUnlocked || IsEnraged || !IsAlive || fighter == null)
                return;
            rage = 100f;
            IsEnraged = true;
            enragedSince = Time.time;
            roarUntil = Time.time + RoarTime;
            hasRoared = false;
            // Baş önce öne düşer, omuzlar kasılır
            Jerk(new Vector3(7f, 0f, -2f), new Vector3(0f, -0.06f, 0.03f), 0.2f);
            Play(settings.HurtSkull, 0.8f, 0.7f);
            Enraged?.Invoke();
        }

        private float RagePower => IsEnraged ? 1.45f : 1f;
        private float RageTempo => settings.Speed * (IsEnraged ? 1.2f : 1f);

        // Öfkeliyken daha uzaktakine atılır
        private float RageReach => IsEnraged ? 1.35f : 1f;

        // Öfkeliyken yediği darbeden geçen pay
        private float RageHide => IsEnraged ? 0.75f : 1f;

        private bool IsRoaring => Time.time < roarUntil;

        private void AddRage(float amount)
        {
            if (!isRageUnlocked)
                return;
            rage = Mathf.Min(100f, rage + (IsEnraged ? amount * FuryGain : amount));
            rageHeldUntil = Time.time + 5f;
            if (rage >= 100f && !IsEnraged)
                Enrage();
        }

        private void Roar()
        {
            hasRoared = true;
            // Baş kalkar, bağırır; çevresindekiler irkilir
            Jerk(new Vector3(-9f, 0f, 2.5f), new Vector3(0f, 0.015f, 0.05f), 0.2f);
            Play(settings.HurtVoice, 1f, 0.62f);
            Play(settings.Thud, 0.9f, 0.45f);
            hurtScreen.Pulse();
            int count = Physics.OverlapSphereNonAlloc(
                transform.position + Vector3.up, RoarReach, found, BoneMask, QueryTriggerInteraction.Ignore);
            startled.Clear();
            for (int i = 0; i < count; i++)
            {
                EnemyReactions enemy = found[i].GetComponentInParent<EnemyReactions>();
                if (enemy != null && enemy != held && enemy.IsStanding && startled.Add(enemy))
                    enemy.Stagger(0.7f);
            }
        }

        private void Calm()
        {
            IsEnraged = false;
            roarUntil = 0f;
            // Öfke bir anda boşalır: baş düşer, omuzlar iner, uzun bir nefes
            if (IsAlive)
                Jerk(new Vector3(4.5f, 0f, 1f), new Vector3(0f, -0.045f, 0f), 0.2f);
            Calmed?.Invoke();
        }

        private void TendRage(float deltaTime)
        {
            if (IsEnraged)
            {
                rage -= (Time.time - enragedSince > LongestFury ? 25f : FuryBurn) * deltaTime;
                if (!hasRoared && Time.time > roarUntil - RoarTime + 0.3f)
                    Roar();
                // Yarıda kalan infaz ya da tutuş öfkesiz bitmesin
                if (rage <= 0f && fighter.State != FighterState.Finishing)
                    Calm();
                rage = Mathf.Max(0f, rage);
            }
            else if (Time.time > rageHeldUntil)
                rage = Mathf.MoveTowards(rage, 0f, 9f * deltaTime);

            fury = Mathf.MoveTowards(fury, IsEnraged ? 1f : 0f, deltaTime / (IsEnraged ? 0.35f : 1.4f));
            arms.Fury = Mathf.SmoothStep(0f, 1f, fury);
            // Titreme vuruşu bozmaz: savrulurken kesilir, yumruk sıkılı beklerken en çok
            arms.TremorGoal =
                fighter.State == FighterState.Strike || fighter.State == FighterState.Contact ? 0f
                : IsRoaring ? 1.6f
                : fighter.State == FighterState.Recovery ? 0.3f
                : fighter.State == FighterState.Finishing || fighter.State == FighterState.Blocking ? 0.6f
                : 1f;

            // Kan öfkeden çok daha yavaş kurur
            handBlood = Mathf.MoveTowards(handBlood, 0f, deltaTime / 90f);
            view.ShowBlood(handBlood);
            Breathe(deltaTime);
        }

        private void Breathe(float deltaTime)
        {
            if (settings.Breath == null)
                return;
            float loud = Mathf.Max(Mathf.InverseLerp(35f, 100f, rage) * 0.7f, fury);
            if (breath == null)
            {
                if (loud <= 0f)
                    return;
                breath = gameObject.AddComponent<AudioSource>();
                breath.clip = settings.Breath;
                breath.loop = true;
                breath.spatialBlend = 0f;
                breath.volume = 0f;
                breath.Play();
            }
            breath.volume = Mathf.MoveTowards(
                breath.volume, loud * 0.65f * settings.Volume * PlayerPrefs.GetFloat("SFXVolume", 1f), 0.7f * deltaTime);
            breath.pitch = Mathf.Lerp(0.9f, 1.2f, loud);
        }

        // Öfke patlarken iki yumruk omuz hizasına kalkar, kollar yana açılır
        private static readonly HandPose RoarHands = new HandPose
        {
            Wrist = new Vector3(0.21f, -0.13f, 0.33f),
            Fingers = new Vector3(-0.25f, 0.95f, 0.15f),
            Palm = new Vector3(-0.55f, -0.1f, -0.8f),
            Elbow = new Vector3(0.95f, -0.75f, -0.1f),
        };
    }
}
