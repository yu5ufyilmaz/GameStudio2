using System;
using System.Collections;
using System.Collections.Generic;
using DotGalacticos.Guns.ImpactEffects;
using Unity.VisualScripting;
using UnityEngine;
using UnityEngine.Pool;
using Random = UnityEngine.Random;

namespace DotGalacticos.Guns
{
    [CreateAssetMenu(fileName = "Gun", menuName = "Guns/Gun", order = 0)]
    public class GunScriptableObject : ScriptableObject, ICloneable
    {
        public GunType Type;
        public GunPlace Place;
        public string Name;
        public GameObject ModelPrefab;
        public GameObject PickupPrefab;

        [Tooltip("Mermi göstergesinde bu silaha ait nesne yoksa kullanılacak resim")]
        public Sprite Icon;
        public Vector3 SpawnPosition;
        public Vector3 SpawnRotation;

        public Vector3 SecondHandPositionOffset;
        public Vector3 SecondHandRotationOffset;

        public DamageConfigScriptableObject DamageConfig;
        public AmmoScriptableObject AmmoConfig;
        public ShootScriptableObject ShootConfig;
        public TrailScriptableObject TrailConfig;
        public AudioScriptableObject AudioConfig;

        public ICollisionHandler[] BulletImpactEffects = new ICollisionHandler[0];

        private MonoBehaviour ActiveMonoBehaviour;
        public GameObject Model;
        private AudioSource modelAudioSource;
        public GameObject secondHandTarget;

        private float LastShootTime;
        private float InitialClickTime;
        private float StopShootingTime;
        private bool LastFrameWantedToShoot;

        public bool canShoot = true;

        // Sadece sürgülü tüfekte dolu
        public BoltAction Bolt { get; private set; }

        private ParticleSystem ShootSystem;
        private ObjectPool<LineRenderer> TrailPool;

        [SerializeField]
        private AudioClip shootSound;

        [Range(0, 1)]
        public float shootAudioVolume = 0.5f;

        public Dictionary<string, int> AmmoStorage = new Dictionary<string, int>();

        public void Spawn(
            Transform Parent,
            MonoBehaviour ActiveMonoBehaviour,
            Camera ActiveCamera = null
        )
        {
            this.ActiveMonoBehaviour = ActiveMonoBehaviour;
            /*
            LastShootTime = 0;
            
            AmmoConfig.CurrentClipAmmo = AmmoConfig.ClipSize;
            AmmoConfig.CurrentAmmo = AmmoConfig.MaxAmmo;*/

            TrailPool = new ObjectPool<LineRenderer>(
                CreateTrail,
                actionOnRelease: tracer => tracer.enabled = false,
                actionOnDestroy: tracer => Destroy(tracer.gameObject)
            );

            Model = Instantiate(ModelPrefab);
            Model.transform.SetParent(Parent, false);
            Model.transform.localPosition = SpawnPosition;
            Model.transform.localRotation = Quaternion.Euler(SpawnRotation);

            secondHandTarget = Model.transform.GetChild(0).gameObject;

            ShootSystem = Model.GetComponentInChildren<ParticleSystem>();
            modelAudioSource = Model.GetComponentInChildren<AudioSource>();

            Bolt = Model.GetComponentInChildren<BoltAction>();
            if (Bolt != null)
                Bolt.Initialize(ActiveMonoBehaviour.GetComponent<CharacterController>());

            SoundManager.instance.RegisterAudioSource(modelAudioSource);
        }

        public void Despawn()
        {
            // We do a bunch of other stuff on the same frame, so we really want it to be immediately destroyed, not at Unity's convenience.
            SetActiveModel(false);

            Destroy(Model);
            Model = null;
            TrailPool.Clear();

            SoundManager.instance.UnregisterAudioSource(modelAudioSource);

            modelAudioSource = null;
            ShootSystem = null;
        }

        public void SetActiveModel(bool active)
        {
            Model.SetActive(active);
        }

        public bool CanReload()
        {
            return AmmoConfig.CanReload();
        }

        public void EndReload()
        {
            AmmoConfig.Reload();
            canShoot = true;
        }

        public void StartReloading(bool playsSound = true)
        {
            if (playsSound)
                AudioConfig.PlayReloadClip(modelAudioSource);
            canShoot = false;
        }

        public void SaveAmmo(string gunName, int currentClipAmmo, int currentAmmo)
        {
            AmmoStorage[gunName] = currentClipAmmo;
            AmmoStorage[gunName + "_Total"] = currentAmmo;
        }

        public int GetClipAmmo(string gunName)
        {
            return AmmoStorage.ContainsKey(gunName)
                ? AmmoStorage[gunName]
                : AmmoConfig.CurrentClipAmmo;
        }

        public int GetTotalAmmo(string gunName)
        {
            return AmmoStorage.ContainsKey(gunName + "_Total")
                ? AmmoStorage[gunName + "_Total"]
                : AmmoConfig.CurrentAmmo;
        }

        private bool hasPlayedOutOfAmmoClip = false;

        // Ağır çekimde oyuncunun eli dünyadan hızlıdır: silahın saati o kadar ileri gider
        private float clockLead;
        private float Clock => Time.time + clockLead;

        // Atılan merminin hasar katı; atlayışta 1'den büyük
        private float power = 1f;

        // Atılan toplam el sayısı; geri tepme görüntüsü bunu izler
        public int ShotCount { get; private set; }

        // aim: gözden hedefe giden çizgi. İsabet buna göre hesaplanır.
        // hipSpread: nişan almadan ateşin sapması (derece)
        public void Shoot(Ray aim, float hipSpread = 0f)
        {
            // Kurma kolu çekilmeden yeni atış yok
            if (Bolt != null && Bolt.IsBusy)
                return;

            if (Clock - LastShootTime - ShootConfig.FireRate > Time.deltaTime)
            {
                float lastDuration = Mathf.Clamp(
                    0,
                    (StopShootingTime - InitialClickTime),
                    ShootConfig.MaxSpreadTime
                );
                float lerpTime =
                    (ShootConfig.RecoilRecoverySpeed - (Clock - StopShootingTime))
                    / ShootConfig.RecoilRecoverySpeed;
                InitialClickTime = Clock - Mathf.Lerp(0, lastDuration, Mathf.Clamp01(lerpTime));
            }

            if (Clock > ShootConfig.FireRate + LastShootTime)
            {
                if (AmmoConfig.CurrentClipAmmo > 0 && canShoot == true)
                {
                    LastShootTime = Clock;
                    ShotCount++;
                    VignetteController.SpecialEffects.ShakeCamera(0.5f, 0.5f);
                    ShootSystem.Play();
                    AudioConfig.PlayShotingClip(modelAudioSource, AmmoConfig.CurrentClipAmmo == 1);
                    AmmoConfig.CurrentClipAmmo--;
                    if (Bolt != null)
                        Bolt.OnFired();
                    hasPlayedOutOfAmmoClip = false;

                    // Bullet Spread Type kontrolü
                    for (int i = 0; i < ShootConfig.BulletPerShoot; i++)
                    {
                        // Saçılma bakış yönüne göre: x sağ-sol, y yukarı-aşağı
                        Vector3 spread = ShootConfig.GetSpread();
                        if (hipSpread > 0f)
                        {
                            // Yarıçap düzgün dağılır, mermiler ortaya daha sık gelir
                            float angle = Random.Range(0f, Mathf.PI * 2f);
                            float radius = Mathf.Tan(hipSpread * Mathf.Deg2Rad) * Random.value;
                            spread += new Vector3(Mathf.Cos(angle), Mathf.Sin(angle)) * radius;
                        }
                        Vector3 shootDirection = (
                            aim.direction + Quaternion.LookRotation(aim.direction) * spread
                        ).normalized;

                        // İsabet kameradan hesaplanır, iz namludan çıkar
                        if (
                            Physics.Raycast(
                                aim.origin,
                                shootDirection,
                                out RaycastHit hit,
                                float.MaxValue,
                                ShootConfig.HitMask,
                                QueryTriggerInteraction.Ignore
                            )
                        )
                        {
                            ActiveMonoBehaviour.StartCoroutine(
                                PlayTrail(ShootSystem.transform.position, hit.point, hit)
                            );
                        }
                        else
                        {
                            ActiveMonoBehaviour.StartCoroutine(
                                PlayTrail(
                                    ShootSystem.transform.position,
                                    aim.origin + (shootDirection * TrailConfig.MissDistance),
                                    new RaycastHit()
                                )
                            );
                        }
                    }
                }
                else
                {
                    if (!hasPlayedOutOfAmmoClip)
                    {
                        Debug.Log("Playing out of ammo clip.");
                        AudioConfig.PlayOutOfAmmoClip(modelAudioSource);
                        hasPlayedOutOfAmmoClip = true;
                    }
                }
            }
        }

        // Dayanmış namludan tek el: ışık, ses, geri tepme ve mermi sayısı buradan, yarayı çağıran açar. Boşsa false döner.
        public bool FireTouching()
        {
            if (AmmoConfig.CurrentClipAmmo <= 0 || Bolt != null && Bolt.IsBusy)
                return false;
            LastShootTime = Clock;
            ShotCount++;
            VignetteController.SpecialEffects.ShakeCamera(0.5f, 0.5f);
            ShootSystem.Play();
            AudioConfig.PlayShotingClip(modelAudioSource, AmmoConfig.CurrentClipAmmo == 1);
            AmmoConfig.CurrentClipAmmo--;
            if (Bolt != null)
                Bolt.OnFired();
            return true;
        }

        public bool HasRound => AmmoConfig.CurrentClipAmmo > 0 && (Bolt == null || !Bolt.IsBusy);

        public void DryFire() => AudioConfig.PlayOutOfAmmoClip(modelAudioSource);

        // rate: elin dünyaya göre hızı, shotPower: merminin hasar katı
        public void Tick(bool WantsToShoot, Ray aim, float rate = 1f, float shotPower = 1f, float hipSpread = 0f)
        {
            clockLead += Time.deltaTime * (rate - 1f);
            power = shotPower;
            Model.transform.localRotation = Quaternion.Lerp(
                Model.transform.localRotation,
                Quaternion.Euler(SpawnRotation),
                Time.deltaTime * rate * ShootConfig.RecoilRecoverySpeed
            );
            if (WantsToShoot)
            {
                LastFrameWantedToShoot = true;
                Shoot(aim, hipSpread);
            }
            if (LastFrameWantedToShoot)
            {
                StopShootingTime = Clock;
                LastFrameWantedToShoot = false;
            }
        }

        public Vector3 GetRaycastOrigin()
        {
            Vector3 origin = ShootSystem.transform.position;
            return origin;
        }

        public Vector3 GetGunForward()
        {
            return Model.transform.forward;
        }

        private IEnumerator PlayTrail(Vector3 StartPoint, Vector3 EndPoint, RaycastHit Hit)
        {
            float distance = Vector3.Distance(StartPoint, EndPoint);
            float shotPower = power;
            Vector3 direction = (EndPoint - StartPoint).normalized;

            // İz, namludan hedefe uçan kısa ve ince bir ışık çizgisidir; arkasında iz bırakmaz.
            LineRenderer tracer = TrailPool.Get();
            float head = 0f;
            while (head < distance)
            {
                head += TrailConfig.SimulationSpeed * Time.deltaTime;
                float front = Mathf.Min(head, distance);
                float back = Mathf.Max(head - TrailConfig.Length, MuzzleGap);

                tracer.enabled = back < front;
                tracer.SetPosition(0, StartPoint + direction * back);
                tracer.SetPosition(1, StartPoint + direction * front);
                // Uzakta bir pikselden ince kalıp titremesin
                tracer.widthMultiplier = Mathf.Max(TrailConfig.Width, front * 0.0008f);
                yield return null;
            }
            TrailPool.Release(tracer);

            if (Hit.collider != null)
            {
                EnemyReactions enemy = Hit.collider.GetComponentInParent<EnemyReactions>();
                if (enemy != null && enemy.IsReady)
                {
                    enemy.TakeHit(
                        Mathf.RoundToInt(DamageConfig.GetDamage(distance) * shotPower),
                        ShootConfig.Impulse,
                        Hit,
                        direction
                    );
                }
                else if (Hit.collider.TryGetComponent<IDamageable>(out IDamageable damageable))
                {
                    damageable.TakeDamage(Mathf.RoundToInt(DamageConfig.GetDamage(distance) * shotPower), Hit.point); // Vurulduğu nokta
                }
                else
                {
                    CombatEffects.SurfaceHit(Hit, direction);
                }
            }
        }

        // İz namlunun biraz ilerisinde başlar, yoksa kameranın dibinde kalın bir çubuk gibi görünür
        private const float MuzzleGap = 1.5f;

        private LineRenderer CreateTrail()
        {
            LineRenderer tracer = new GameObject("Bullet Tracer").AddComponent<LineRenderer>();
            tracer.sharedMaterial = TrailConfig.Material;
            tracer.positionCount = 2;
            tracer.generateLightingData = true;
            // Arkası sivri, ucu kalın
            tracer.widthCurve = AnimationCurve.Linear(0f, 0.15f, 1f, 1f);
            tracer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            tracer.receiveShadows = false;
            tracer.enabled = false;
            return tracer;
        }

        public object Clone()
        {
            GunScriptableObject config = CreateInstance<GunScriptableObject>();
            config.Type = Type;
            config.Place = Place;
            config.Name = Name;
            config.name = name;

            config.DamageConfig = DamageConfig.Clone() as DamageConfigScriptableObject;
            config.ShootConfig = ShootConfig.Clone() as ShootScriptableObject;
            config.AmmoConfig = AmmoConfig.Clone() as AmmoScriptableObject;
            config.TrailConfig = TrailConfig.Clone() as TrailScriptableObject;
            config.AudioConfig = AudioConfig.Clone() as AudioScriptableObject;

            config.Icon = Icon;
            config.ModelPrefab = ModelPrefab;
            config.PickupPrefab = PickupPrefab;
            config.SpawnPosition = SpawnPosition;
            config.SpawnRotation = SpawnRotation;

            return config;
        }
    }
}
