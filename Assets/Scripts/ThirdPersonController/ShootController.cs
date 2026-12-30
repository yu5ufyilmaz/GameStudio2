using System.Collections;
using System.Linq;
using Unity.VisualScripting;
using UnityEngine;
using UnityEngine.Animations.Rigging;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace DotGalacticos.Guns.Demo
{
    public class ShootController : MonoBehaviour
    {
        [SerializeField]
        private Image crosshair;

        [SerializeField]
        Transform aimTarget;

        [SerializeField]
        private LayerMask layerMask;

        [Space(10)]
        [SerializeField]
        private PlayerGunSelector GunSelector;

        [SerializeField]
        private LayerMask groundMask;

        [Range(0, 1f)]
        public float HandIKAmount = 1f;

        [Range(0, 1f)]
        public float ElbowIKAmount = 1f;

        // Animasyon parametreleri
        private static readonly int IsShooting = Animator.StringToHash("isShooting");
        private static readonly int IsAiming = Animator.StringToHash("isAiming");
        private Animator animator;
        public bool isAiming;
        private bool isShooting = false;

        // Çift tabancada sağ tık sağdakini ateşler (yumruklardaki gibi: sol tık sol, sağ tık sağ)
        private bool isShootingRight;

        // Ateş tuşu basılı mı (koşmayı keser)
        public bool IsFiring => isShooting || isShootingRight;
        public bool IsFiringLeft => isShooting && !IsBlocked;
        public bool IsFiringRight => isShootingRight && !IsBlocked;

        //Reload
        [SerializeField]
        private bool autoReload = true;
        private bool shouldManuelReload = false;

        public bool isReloading = false;

        // Ses bileşeni
        private AudioSource audioSource;

        // INPUT PARAMETRELERI
        private InputAction shootAction;
        private InputAction aimAction;
        private InputAction reloadAction;
        private PlayerInput playerInput;
        private Camera mainCamera;
        private ThirdPersonController thirdPersonController;
        private FirstPersonView firstPersonView;
        private CharacterController body;

        [Header("Referanslar")]
        [SerializeField]
        private Image aimImage;

        //private Transform muzzlePoint;
        [SerializeField]
        private AudioClip shootSound;

        [SerializeField]
        private CameraTargetSwitcher cameraTargetSwitcher;

        [Header("Nişan Alma Nesnesi")]
        [SerializeField]
        public GameObject aimTargetInstance; // Oluşturulacak nesne
        private Rig rig1;
        private Rig rig2;
        public float targetWeight = 0f;
        private float weightChangeSpeed = 5f; // Ağırlığın değişim hızı

        void Start()
        {
            animator = GetComponent<Animator>();
            playerInput = GetComponent<PlayerInput>();
            mainCamera = Camera.main;
            thirdPersonController = GetComponent<ThirdPersonController>();
            firstPersonView = GetComponent<FirstPersonView>();
            body = GetComponent<CharacterController>();
            audioSource = gameObject.AddComponent<AudioSource>();
            rig1 = GameObject.Find("Aim Rig").GetComponent<Rig>();
            rig2 = GameObject.Find("Left Hand Rig").GetComponent<Rig>();
            shootAction = playerInput.actions["Shoot"];
            aimAction = playerInput.actions["Aim"];
            reloadAction = playerInput.actions["Reload"];

            shootAction.Enable();
            aimAction.Enable();
            reloadAction.Enable();

            shootAction.performed += OnShootPerformed;
            shootAction.canceled += OnShootCanceled;
            aimAction.performed += OnAimPerformed;
            reloadAction.performed += OnReloadPerformed;
            reloadAction.canceled += OnReloadCanceled;
            aimAction.canceled += OnAimCanceled;

            aimImage.enabled = true; // Crosshair başlangıçta görünür
            Cursor.visible = false;
            Cursor.lockState = CursorLockMode.Locked;
        }

        // Nişan almadan ateşin sapmasını değiştiren haller
        private const float MovingSpread = 0.12f; // saniyede bir metre hız başına
        private const float CrouchedSpread = 0.75f;
        private const float DivingSpread = 0.4f; // atlayış nişansız ateş içindir
        private const float BloomRecovery = 5f; // derece/saniye
        private const float DualSpread = 1.35f; // iki elde birer tabanca

        private float bloom;
        private int seenShots;
        private GunScriptableObject bloomGun;
        private GunScriptableObject bloomLeft;
        private int seenLeftShots;

        // Merminin ekranın ortasından en çok ne kadar sapabileceği (derece); nişan alınca sıfıra iner
        public float HipSpread { get; private set; }

        private void UpdateHipSpread(GunScriptableObject gun)
        {
            if (gun != bloomGun)
            {
                bloomGun = gun;
                seenShots = gun.ShotCount;
                bloom = 0f;
            }

            // Çift tabancada iki elin atışları aynı sapmada birikir
            GunScriptableObject left = GunSelector.IsDual ? GunSelector.LeftGun : null;
            if (left != bloomLeft)
            {
                bloomLeft = left;
                seenLeftShots = left != null ? left.ShotCount : 0;
            }

            ShootScriptableObject config = gun.ShootConfig;
            float rate = firstPersonView != null ? firstPersonView.Moves.HandRate : 1f;
            bloom = Mathf.Max(0f, bloom - BloomRecovery * rate * Time.deltaTime);
            bloom = Mathf.Min(bloom + (gun.ShotCount - seenShots) * config.HipBloom, config.HipSpread);
            seenShots = gun.ShotCount;

            float spread = config.HipSpread;
            if (left != null)
            {
                float widest = Mathf.Max(config.HipSpread, left.ShootConfig.HipSpread);
                bloom = Mathf.Min(bloom + (left.ShotCount - seenLeftShots) * left.ShootConfig.HipBloom, widest);
                seenLeftShots = left.ShotCount;
                spread = widest * DualSpread;
            }
            spread += bloom;
            if (firstPersonView != null)
            {
                PlayerMoves moves = firstPersonView.Moves;
                if (moves.IsDiving)
                    spread *= DivingSpread;
                else
                {
                    Vector3 velocity = body != null ? body.velocity : Vector3.zero;
                    velocity.y = 0f;
                    spread *= 1f + velocity.magnitude * MovingSpread;
                    spread *= Mathf.Lerp(1f, CrouchedSpread, moves.CrouchAmount);
                }
                spread *= 1f - firstPersonView.AimAmount;
            }
            HipSpread = spread;
        }

        // Yere devrilmişken ateş edilemez; PlayerMelee ayarlar
        public bool IsBlocked { get; set; }

        // Silahla infaz sürerken tetik ve şarjör PlayerMelee'nindir
        public bool IsFinishing { get; set; }

        // Sol el düşmanın yakasında: tek elle şarjör değişmez; PlayerMelee ayarlar
        public bool IsHandTaken { get; set; }

        void Update()
        {
            // Yükleme ekranı açıkken ateş ve nişan çalışmasın
            if (LoadingScreen.IsVisible)
                return;

            // Menü açıkken de çalışmasın
            if (Time.timeScale == 0f)
                return;

            // Eller boşken ve silah fırlatılırken ateş ve şarjör yok
            if (GunSelector.IsUnarmed || GunSelector.IsThrowing || IsFinishing)
            {
                Aim();
                return;
            }

            UpdateHipSpread(GunSelector.ActiveGun);

            if (GunSelector.IsDual)
            {
                UpdateDual(GunSelector.ActiveGun, GunSelector.LeftGun);
                Aim();
                return;
            }
            isShootingRight = false;

            AnimatorStateInfo stateInfo = animator.GetCurrentAnimatorStateInfo(0);

            if (ShouldAutoReload() || ShouldManuelReload())
            {
                //IKWeight(rig2, targetWeight);
                BoltAction bolt = GunSelector.ActiveGun.Bolt;
                // Birinci şahısta sesler hareketin kendi anlarında çalar, tek parça ses kullanılmaz
                GunSelector.ActiveGun.StartReloading(firstPersonView == null);
                isReloading = true;

                if (bolt != null)
                {
                    // Sürgülü tüfek kendi klipleriyle dolar, mermiyi de kendisi sayar.
                    reloadDuration = bolt.BeginReload(GunSelector.ActiveGun.AmmoConfig);
                    StartCoroutine(HandleBoltReload(GunSelector.ActiveGun, bolt));
                }
                else if (firstPersonView != null)
                {
                    // Gölgedeki vücut kendi klibini oynatır; mermi, elde görünen şarjör yerine oturunca sayılır.
                    animator.SetTrigger("Reload");
                    reloadDuration = firstPersonView.BeginReload();
                    StartCoroutine(HandleGunReload(GunSelector.ActiveGun));
                }
                else
                {
                    animator.SetTrigger("Reload");
                    reloadDuration = GetReloadAnimationLength();
                    StartCoroutine(HandleReloadAnimation(reloadDuration));
                }
            }
            else
            {
                if (isAiming)
                    IKWeight(rig1, targetWeight);

                // Nişan almadan ateş edilirse mermi ekranın ortasına, nişan alınca arpacığın
                // gösterdiği yere gider
                if (GunSelector != null && !isReloading)
                    GunSelector.ActiveGun.Tick(
                        isShooting && !IsBlocked,
                        firstPersonView != null
                            ? firstPersonView.GetAimRay(mainCamera.transform)
                            : new Ray(
                                mainCamera.transform.position,
                                mainCamera.transform.forward
                            ),
                        firstPersonView != null ? firstPersonView.Moves.HandRate : 1f,
                        firstPersonView != null ? firstPersonView.Moves.ShotPower : 1f,
                        HipSpread
                    );

                Aim();
            }
        }

        // İki elde birer tabanca. Dolan el ateş etmez, öteki edebilir.
        private void UpdateDual(GunScriptableObject right, GunScriptableObject left)
        {
            if (isAiming)
                StopAiming();

            int reserve = right.AmmoConfig.CurrentAmmo + left.AmmoConfig.CurrentAmmo;
            bool isMissing =
                right.AmmoConfig.CurrentClipAmmo < right.AmmoConfig.ClipSize
                || left.AmmoConfig.CurrentClipAmmo < left.AmmoConfig.ClipSize;
            bool isDry = right.AmmoConfig.CurrentClipAmmo == 0 && left.AmmoConfig.CurrentClipAmmo == 0;
            if (!isReloading && reserve > 0 && isMissing && (shouldManuelReload || autoReload && isDry))
            {
                GunSelector.ShareAmmo();
                isReloading = true;
                animator.SetTrigger("Reload");
                reloadDuration = firstPersonView.BeginReload();
                StartCoroutine(HandleDualReload(right, left));
            }

            Ray aim = firstPersonView.GetAimRay(mainCamera.transform);
            float rate = firstPersonView.Moves.HandRate;
            float power = firstPersonView.Moves.ShotPower;
            // Dolarken basılan tetik boş tık sesi vermesin
            left.Tick(IsFiringLeft && left.canShoot, aim, rate, power, HipSpread);
            right.Tick(IsFiringRight && right.canShoot, aim, rate, power, HipSpread);
        }

        private IEnumerator HandleDualReload(GunScriptableObject right, GunScriptableObject left)
        {
            reloadElapsedTime = 0f;
            bool isSame = true;
            while (isSame && firstPersonView.IsReloadingGun)
            {
                right.canShoot = !firstPersonView.IsHandReloading(true);
                left.canShoot = !firstPersonView.IsHandReloading(false);
                reloadElapsedTime += Time.deltaTime;
                yield return null;
                isSame = IsHolding(right, left);
            }
            if (!isSame)
                yield break;

            right.canShoot = left.canShoot = true;
            isReloading = false;
            reloadElapsedTime = 0f;
        }

        // Silahlar bu sırada kaldırılıp yeniden çekildiyse doldurma da silinmiştir (isReloading kapanır)
        private bool IsHolding(GunScriptableObject right, GunScriptableObject left) =>
            GunSelector.IsDual && !GunSelector.IsThrowing && isReloading
            && GunSelector.ActiveGun == right && GunSelector.LeftGun == left;

        private IEnumerator HandleBoltReload(GunScriptableObject gun, BoltAction bolt)
        {
            reloadElapsedTime = 0f;
            while (bolt != null && bolt.IsReloading)
            {
                reloadElapsedTime += Time.deltaTime;
                yield return null;
            }

            // Silah bu sırada değiştirildiyse yeni silahın durumuna dokunma.
            if (bolt == null || GunSelector.ActiveGun != gun || GunSelector.IsThrowing)
                yield break;

            gun.canShoot = true;
            isReloading = false;
            reloadElapsedTime = 0f;
        }

        private IEnumerator HandleGunReload(GunScriptableObject gun)
        {
            reloadElapsedTime = 0f;
            while (
                GunSelector.ActiveGun == gun
                && !GunSelector.IsUnarmed
                && !GunSelector.IsThrowing
                && firstPersonView.IsReloadingGun
            )
            {
                reloadElapsedTime += Time.deltaTime;
                // Pompalıda ateş tuşu dolumu keser; şarjördeki fişek kadar ateş edilir
                if (isShooting && gun.AmmoConfig.CurrentClipAmmo > 0)
                    firstPersonView.StopReloading();
                yield return null;
            }

            // Silah bu sırada değiştirildiyse yeni silahın durumuna dokunma.
            if (GunSelector.ActiveGun != gun || GunSelector.IsUnarmed || GunSelector.IsThrowing)
                yield break;

            gun.canShoot = true;
            isReloading = false;
            reloadElapsedTime = 0f;
        }

        // Vücudun doldurma klibindeki animasyon olayı
        private void EndReload()
        {
            // Önceki silahın klibi Kar98 eldeyken biterse onu doldurmasın.
            if (firstPersonView != null || GunSelector.IsUnarmed || GunSelector.ActiveGun.Bolt != null)
                return;

            GunSelector.ActiveGun.EndReload();
            isReloading = false;
        }

        // Diğer değişkenler...
        public float reloadElapsedTime; // Reload süresi boyunca geçen zaman
        private float reloadDuration; // Reload süresi
        public float ReloadDuration => reloadDuration;

        private IEnumerator HandleReloadAnimation(float duration)
        {
            reloadDuration = duration; // Reload süresini ayarla
            reloadElapsedTime = 0f; // Geçen zamanı sıfırla
            isReloading = true; // Reload işlemi başladığını belirt
            while (reloadElapsedTime < reloadDuration)
            {
                reloadElapsedTime += Time.deltaTime; // Geçen zamanı güncelle
                yield return null; // Bir frame bekle
            }
            isReloading = false; // Reload işlemi tamamlandı
            reloadElapsedTime = 0f; // Geçen zamanı sıfırla
        }

        public float GetReloadAnimationLength()
        {
            // Animator Controller'ı al
            RuntimeAnimatorController controller = animator.runtimeAnimatorController;
            // Tüm animasyon kliplerini kontrol et
            foreach (AnimationClip clip in controller.animationClips)
            {
                if (clip.name == "Reloading") // "Reload" animasyonunu kontrol et
                {
                    return clip.length; // Animasyonun süresini döndür
                }
            }
            // Eğer "Reload" animasyonu bulunamazsa, 0 döndür
            Debug.LogWarning("Reload animation not found!");
            return 0f;
        }

        // Vücut ekranın ortasındaki noktaya döner. Ortadaki nişangah sadece silahın kendi
        // nişangahından bakılmadığında görünür.
        private void Aim()
        {
            if (aimImage != null)
            {
                aimImage.enabled =
                    firstPersonView == null || !firstPersonView.IsLookingThroughSights;
                aimImage.rectTransform.position = new Vector3(
                    Screen.width * 0.5f,
                    Screen.height * 0.5f
                );
            }

            if (aimTargetInstance == null)
                return;

            const float maxAimDistance = 100f;

            // Çok yakındaki yüzeylerde vücut garip bükülmesin
            const float minAimDistance = 2f;

            Transform view = mainCamera.transform;
            float distance = maxAimDistance;
            if (
                Physics.Raycast(
                    view.position,
                    view.forward,
                    out RaycastHit hit,
                    maxAimDistance,
                    layerMask | groundMask,
                    QueryTriggerInteraction.Ignore
                )
            )
                distance = Mathf.Max(hit.distance, minAimDistance);

            aimTargetInstance.SetActive(true);
            aimTargetInstance.transform.position = view.position + view.forward * distance;
        }

        private bool IsBoltBusy()
        {
            return GunSelector.ActiveGun.Bolt != null && GunSelector.ActiveGun.Bolt.IsBusy;
        }

        private bool ShouldAutoReload()
        {
            return !isReloading
                && !IsHandTaken
                && !IsBoltBusy()
                && autoReload
                && GunSelector.ActiveGun.AmmoConfig.CurrentClipAmmo == 0
                && GunSelector.ActiveGun.AmmoConfig.CanReload();
        }

        private bool ShouldManuelReload()
        {
            return !isReloading
                && !IsHandTaken
                && !IsBoltBusy()
                && shouldManuelReload
                && GunSelector.ActiveGun.AmmoConfig.CanReload();
        }

        void IKWeight(Rig rig, float targetWeight)
        {
            rig.weight = Mathf.Lerp(rig.weight, targetWeight, Time.deltaTime * weightChangeSpeed);
            //animator.SetLayerWeight(1, rig.weight);
        }

        public void DodgeIK(float weight)
        {
            rig1.weight = weight;
            rig2.weight = weight;
        }

        private void OnShootPerformed(InputAction.CallbackContext context)
        {
            if (GunSelector != null)
            {
                isShooting = true;
            }
        }

        private void OnShootCanceled(InputAction.CallbackContext context)
        {
            if (GunSelector != null)
            {
                isShooting = false;
            }
        }

        private void OnReloadPerformed(InputAction.CallbackContext context)
        {
            shouldManuelReload = true;
        }

        private void OnReloadCanceled(InputAction.CallbackContext context)
        {
            shouldManuelReload = false;
        }

        private void OnAimPerformed(InputAction.CallbackContext context)
        {
            // Eller boşken sağ tık nişan değil sağ yumruk (PlayerMelee)
            if (GunSelector.IsUnarmed)
                return;
            if (GunSelector.IsDual)
            {
                isShootingRight = true;
                return;
            }

            isAiming = true;
            if (thirdPersonController != null)
            {
                thirdPersonController.IsAiming = true;
            }

            // Nişan alındığında hedef ağırlığı 1'e ayarla
            targetWeight = 1f;
            animator.SetBool(IsAiming, true);
        }

        private void OnAimCanceled(InputAction.CallbackContext context)
        {
            isShootingRight = false;
            StopAiming();
        }

        private void StopAiming()
        {
            isAiming = false;
            if (thirdPersonController != null)
            {
                thirdPersonController.IsAiming = false;
            }

            // Nişan alma sona erdiğinde hedef ağırlığı 0'a ayarla
            targetWeight = 0f;
            IKWeight(rig1, targetWeight);
            animator.SetBool(IsAiming, false);
        }

        private void OnDestroy()
        {
            // InputAction'ları devre dışı bırak
            if (shootAction != null)
            {
                shootAction.performed -= OnShootPerformed;
                shootAction.canceled -= OnShootCanceled;
                shootAction.Disable();
            }

            if (reloadAction != null)
            {
                reloadAction.performed -= OnReloadPerformed;
                reloadAction.canceled -= OnReloadCanceled;
                reloadAction.Disable();
            }

            if (aimAction != null)
            {
                aimAction.performed -= OnAimPerformed;
                aimAction.canceled -= OnAimCanceled;
                aimAction.Disable();
            }
        }
    }
}
