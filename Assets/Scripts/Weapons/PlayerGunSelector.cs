using System.Collections;
using System.Collections.Generic;
using System.Linq;
using DotGalacticos.Guns.Modifiers;
using Unity.VisualScripting;
using UnityEngine;
using UnityEngine.Animations.Rigging;

namespace DotGalacticos.Guns.Demo
{
    [DisallowMultipleComponent]
    public class PlayerGunSelector : MonoBehaviour
    {
        private Animator animator;

        private static readonly int IsOneHanded = Animator.StringToHash("Is1HandedGun");
        private static readonly int IsSecondHanded = Animator.StringToHash("Is2HandedGun");

        [SerializeField]
        private GunType Gun;

        [SerializeField]
        private GunType SecondGun;

        // Üçüncü silah her zaman oyuncunun yanında; 3 tuşuyla ele alınır, yerdekilerle değişmez.
        [SerializeField]
        private GunType ThirdGun = GunType.Kar98;

        // Dördüncü silah da hep yanında, 5 tuşunda; 4 tuşu silahı kaldırır.
        [SerializeField]
        private GunType FourthGun = GunType.M1911;

        [SerializeField]
        private Transform GunParent;

        [SerializeField]
        private GameObject SecondHandTarget;

        public List<GunScriptableObject> Guns;

        [SerializeField]
        private GameObject[] gunUIs;

        [Space]
        [Header("Runtime Filled")]
        public GunScriptableObject ActiveGun;

        [SerializeField]
        public GunScriptableObject ActiveBaseGun;

        public GunScriptableObject FirstHandGun; // İkinci el silahı

        [SerializeField]
        public GunScriptableObject FirstHandBaseGun;

        public GunScriptableObject SecondHandGun; // İkinci el silahı

        [SerializeField]
        public GunScriptableObject SecondHandBaseGun;

        public GunScriptableObject ThirdHandGun;
        public GunScriptableObject FourthHandGun;
        private ShootController shootController;
        private Rig rig2;
        private TwoBoneIKConstraint ik;
        private int activeGunIndex = 1;

        // Yeni silah ele alındığında haber verir (birinci şahıs kolları silaha göre yerleşir)
        public event System.Action<GunScriptableObject> GunEquipped;
        public event System.Action GunHolstered;

        // Silahlar kaldırılmış, eller boş. ActiveGun yine son silahtır, sadece görünmez ve ateş etmez.
        public bool IsUnarmed { get; private set; }

        // Animator'da silahlı kol duruşlarının katmanı
        private const string GunLayer = "Shoot";
        private float leftHandWeight;

        public void SetGunParent(Transform parent)
        {
            GunParent = parent;
        }

        public class AmmoState
        {
            public int CurrentClipAmmo;
            public int CurrentAmmo;
            public int MaxAmmo;
            public int ClipSize;

            public AmmoState(int clipAmmo, int totalAmmo, int maxAmmo, int clipSize)
            {
                CurrentClipAmmo = clipAmmo;
                CurrentAmmo = totalAmmo;
                MaxAmmo = maxAmmo;
                ClipSize = clipSize;
            }
        }

        private Dictionary<int, AmmoState> ammoStates = new Dictionary<int, AmmoState>();

        private void Awake()
        {
            GunScriptableObject firstGun = Guns.Find(gun => gun.Type == Gun);
            GunScriptableObject secondGun = Guns.Find(gun => gun.Type == SecondGun);

            if (Guns == null || Guns.Count == 0)
            {
                Debug.LogError("No GunScriptableObject found.");
                return;
            }

            rig2 = GameObject.Find("Left Hand Rig").GetComponent<Rig>();
            ik = rig2.GetComponentInChildren<TwoBoneIKConstraint>();
            animator = GetComponent<Animator>();
            shootController = GetComponent<ShootController>();
            ActiveBaseGun = firstGun; // Başlangıçta aktif silahı birinci el silahı olarak ayarla
            SetOriginalAmmoValues();
            SetupGun(ActiveBaseGun);
            SetupHandGuns(firstGun, secondGun);

            GunScriptableObject thirdGun = Guns.Find(gun => gun.Type == ThirdGun);
            if (thirdGun != null)
                ThirdHandGun = thirdGun.Clone() as GunScriptableObject;

            GunScriptableObject fourthGun = Guns.Find(gun => gun.Type == FourthGun);
            if (fourthGun != null)
                FourthHandGun = fourthGun.Clone() as GunScriptableObject;
        }

        private void SetupHandGuns(
            GunScriptableObject firstHandGun,
            GunScriptableObject secondHandGun
        )
        {
            FirstHandBaseGun = firstHandGun;
            SecondHandBaseGun = secondHandGun;

            FirstHandGun = firstHandGun.Clone() as GunScriptableObject;

            SecondHandGun = secondHandGun.Clone() as GunScriptableObject;
        }

        private void SetupGun(GunScriptableObject gun)
        {
            // Mevcut silahın ammo durumunu kaydet
            // SaveAmmoAmount(ActiveGun);
            if (IsUnarmed)
            {
                IsUnarmed = false;
                animator.SetLayerWeight(animator.GetLayerIndex(GunLayer), 1f);
                rig2.weight = leftHandWeight;
            }

            ActiveBaseGun = gun;
            ActiveGun = gun.Clone() as GunScriptableObject; // Aktif silahı klonla
            ActiveGun.Spawn(GunParent, this); // Silahı sahneye yerleştir
            ShowGunUI(gun);
            shootController.isReloading = false;
            // Yeni silahın mermi durumunu ayarla
            ActiveGun.AmmoConfig.CurrentClipAmmo = gun.GetClipAmmo(gun.name);
            ActiveGun.AmmoConfig.CurrentAmmo = gun.GetTotalAmmo(gun.name);
            UpdateAnimator(gun); // Animatörü güncelle
            GunEquipped?.Invoke(ActiveGun);
        }

        private GameObject iconUI;

        private void ShowGunUI(GunScriptableObject gun)
        {
            bool isFound = false;
            foreach (var gunUI in gunUIs)
            {
                gunUI.SetActive(gunUI.name == gun.name);
                isFound |= gunUI.activeSelf;
            }

            // Göstergede kendi nesnesi olmayan silah, ilk nesnenin kopyasında kendi resmini gösterir.
            bool needsIcon = !isFound && gun.Icon != null && gunUIs.Length > 0;
            if (needsIcon && iconUI == null)
            {
                iconUI = Instantiate(gunUIs[0], gunUIs[0].transform.parent);
                iconUI.name = "Gun Icon";
            }
            if (iconUI != null)
            {
                iconUI.SetActive(needsIcon);
                if (needsIcon)
                    iconUI.GetComponent<UnityEngine.UI.Image>().sprite = gun.Icon;
            }
        }

        private void Holster()
        {
            if (ActiveGun == null)
                return;

            SaveAmmoAmount(ActiveGun);
            IsUnarmed = true;
            shootController.isReloading = false;
            ActiveGun.Model.SetActive(false);

            foreach (GameObject gunUI in gunUIs)
                gunUI.SetActive(false);
            if (iconUI != null)
                iconUI.SetActive(false);

            // Gölgedeki kollar da silah tutmayı bıraksın.
            animator.SetLayerWeight(animator.GetLayerIndex(GunLayer), 0f);
            leftHandWeight = rig2.weight;
            rig2.weight = 0f;

            GunHolstered?.Invoke();
        }

        private void UpdateAnimator(GunScriptableObject gun)
        {
            bool isOneHanded = gun.Place != GunPlace.FirstHand;
            bool isTwoHanded = gun.Place != GunPlace.SecondHand;

            animator.SetBool(IsSecondHanded, isTwoHanded);
            animator.SetBool(IsOneHanded, isOneHanded);
        }

        public void DespawnActiveGun()
        {
            if (ActiveGun != null)
            {
                ActiveGun.Despawn();
                Destroy(ActiveGun);
            }
        }

        public void PickupGun(GunScriptableObject firstHandGun, GunScriptableObject secondHandGun)
        {
            DespawnActiveGun();
            SetupHandGuns(firstHandGun, secondHandGun);
        }

        private void SetOriginalAmmoValues()
        {
            foreach (var gun in Guns)
            {
                if (gun != null && gun.AmmoConfig != null)
                {
                    // Orijinal değerleri geri yükle
                    gun.AmmoConfig.MaxAmmo = gun.AmmoConfig.OriginalMaxAmmo;
                    gun.AmmoConfig.ClipSize = gun.AmmoConfig.OriginalClipSize;

                    // Mevcut mermi sayısını orijinal değerlere göre ayarla
                    gun.AmmoConfig.CurrentAmmo = gun.AmmoConfig.MaxAmmo; // Başlangıçta tam mermi
                    gun.AmmoConfig.CurrentClipAmmo = gun.AmmoConfig.ClipSize; // Başlangıçta tam şarjör

                    if (gun == ActiveGun)
                    { // Orijinal değerleri sakla
                        ActiveGun.AmmoConfig.CurrentAmmo = gun.AmmoConfig.OriginalMaxAmmo;
                        ActiveGun.AmmoConfig.CurrentClipAmmo = gun.AmmoConfig.OriginalClipSize;
                    }
                    if (gun == SecondHandGun)
                    {
                        SecondHandGun.AmmoConfig.CurrentAmmo = gun.AmmoConfig.OriginalMaxAmmo;
                        SecondHandGun.AmmoConfig.CurrentClipAmmo = gun.AmmoConfig.OriginalClipSize;
                    }
                }
            }
        }

        public void ApplyModifier(IModifiers[] modifier)
        {
            DespawnActiveGun();
            SetupGun(ActiveBaseGun); // Temel silahı kur

            foreach (IModifiers mod in modifier)
            {
                mod.Apply(ActiveGun);
            }
        }

        private DotGalacticos.Melee.PlayerMelee melee;

        private void Update()
        {
            // Yakasından tutarken ya da infaz sırasında silaha geçilmez; önündekini bitirecekken F infazdır
            if (melee == null)
                TryGetComponent(out melee);
            if (melee != null && melee.HasBusyHands)
                return;
            if (melee != null && Input.GetKeyDown(KeyCode.F) && melee.CanFinish)
                return;
            if (Input.GetKeyDown(KeyCode.Alpha1))
            {
                if (activeGunIndex != 1 || IsUnarmed)
                    StartCoroutine(SwitchGunCoroutine(1)); // 1 tuşuna basıldığında birinci silahı seç
            }
            else if (Input.GetKeyDown(KeyCode.Alpha2))
            {
                if (activeGunIndex != 2 || IsUnarmed)
                    StartCoroutine(SwitchGunCoroutine(2)); // 2 tuşuna basıldığında ikinci silahı seç
            }
            else if (Input.GetKeyDown(KeyCode.Alpha3))
            {
                if ((activeGunIndex != 3 || IsUnarmed) && ThirdHandGun != null)
                    StartCoroutine(SwitchGunCoroutine(3)); // 3 tuşu: Kar98
            }
            else if (Input.GetKeyDown(KeyCode.Alpha5))
            {
                if ((activeGunIndex != 4 || IsUnarmed) && FourthHandGun != null)
                    StartCoroutine(SwitchGunCoroutine(4)); // 5 tuşu: M1911
            }
            else if (Input.GetKeyDown(KeyCode.Alpha4))
            {
                // 4 tuşu: silahı kaldır, tekrar basınca son silahı geri al
                if (IsUnarmed)
                    StartCoroutine(SwitchGunCoroutine(activeGunIndex));
                else
                    Holster();
            }
            else if (Input.GetKeyDown(KeyCode.F))
            {
                // Yerdeki silahı almak için F tuşuna basıldığında
                TryPickupGroundGun();
            }
        }

        private IEnumerator SwitchGunCoroutine(int gunNumber)
        {
            // Silah değişimi animasyonunu başlat
            animator.SetTrigger("Switch");

            // Aktif silahı ateş edemez hale getir
            if (ActiveGun != null)
                ActiveGun.canShoot = false;

            // UI değişimini hemen yap
            SwitchGun(gunNumber); // Silahı değiştir ve UI'yı güncelle

            // Animasyon süresi kadar bekle
            yield return new WaitForSeconds(1.1f);

            // Animasyon tetikleyicisini sıfırla
            animator.ResetTrigger("Switch");

            // Aktif silahı tekrar ateş edebilir hale getir
            if (ActiveGun != null)
                ActiveGun.canShoot = true;
        }

        private void SwitchGun(int gunNumber)
        {
            // Mevcut silahın ammo durumunu kaydet
            SaveAmmoAmount(ActiveGun);

            if (gunNumber == 1 && FirstHandGun != null)
            {
                //SaveAmmoAmount(SecondHandGun);
                activeGunIndex = 1;

                DespawnActiveGun();
                ActiveBaseGun = FirstHandGun;

                SetupGun(FirstHandGun);

                // Ammo durumunu yükle
                if (ammoStates.ContainsKey(1))
                {
                    ActiveGun.AmmoConfig.CurrentClipAmmo = ammoStates[1].CurrentClipAmmo;
                    ActiveGun.AmmoConfig.CurrentAmmo = ammoStates[1].CurrentAmmo;
                }
            }
            else if (gunNumber == 2 && SecondHandGun != null)
            {
                //SaveAmmoAmount(FirstHandGun);
                activeGunIndex = 2;

                DespawnActiveGun();
                ActiveBaseGun = SecondHandGun;

                SetupGun(SecondHandGun);

                // Ammo durumunu yükle
                if (ammoStates.ContainsKey(2))
                {
                    ActiveGun.AmmoConfig.CurrentClipAmmo = ammoStates[2].CurrentClipAmmo;
                    ActiveGun.AmmoConfig.CurrentAmmo = ammoStates[2].CurrentAmmo;
                }
            }
            else if (gunNumber == 3 && ThirdHandGun != null)
            {
                activeGunIndex = 3;

                DespawnActiveGun();
                SetupGun(ThirdHandGun);

                if (ammoStates.ContainsKey(3))
                {
                    ActiveGun.AmmoConfig.CurrentClipAmmo = ammoStates[3].CurrentClipAmmo;
                    ActiveGun.AmmoConfig.CurrentAmmo = ammoStates[3].CurrentAmmo;
                }
            }
            else if (gunNumber == 4 && FourthHandGun != null)
            {
                activeGunIndex = 4;

                DespawnActiveGun();
                SetupGun(FourthHandGun);

                if (ammoStates.ContainsKey(4))
                {
                    ActiveGun.AmmoConfig.CurrentClipAmmo = ammoStates[4].CurrentClipAmmo;
                    ActiveGun.AmmoConfig.CurrentAmmo = ammoStates[4].CurrentAmmo;
                }
            }
        }

        private void TryPickupGroundGun()
        {
            // Yerdeki silahları kontrol et
            Collider[] hitColliders = Physics.OverlapSphere(
                transform.position,
                2f,
                1 << LayerMask.NameToLayer("Pickups")
            );

            // En yakın silahı bulmak için değişkenler
            GunScriptableObject closestGun = null;
            GunPickup gunPickup = null;
            float closestDistance = Mathf.Infinity;

            foreach (var hitCollider in hitColliders)
            {
                if (hitCollider != null)
                {
                    GunPickup gunPickupScript = hitCollider.GetComponent<GunPickup>();
                    if (gunPickupScript != null)
                    {
                        GunScriptableObject gunToPickup = gunPickupScript.Gun; // Silahın verisini al

                        if (gunToPickup != null && (ActiveGun.Place == gunToPickup.Place))
                        {
                            // Silahın pozisyonu ile oyuncunun pozisyonu arasındaki mesafeyi hesapla
                            float distance = Vector3.Distance(
                                transform.position,
                                hitCollider.transform.position
                            );

                            // Eğer bu silah, şu ana kadar bulduğumuz en yakın silah ise, güncelle
                            if (distance < closestDistance)
                            {
                                closestDistance = distance;
                                closestGun = gunToPickup;
                                gunPickup = gunPickupScript;
                            }
                        }
                    }
                }
            }

            // Eğer en yakın silah bulunduysa, onu al
            if (closestGun != null)
            {
                // Kar98 ve M1911 bırakılmaz; yerdeki silah birinci ya da ikinci silahın yerine geçer.
                if (activeGunIndex >= 3)
                    SwitchGun(closestGun.Place == GunPlace.FirstHand ? 1 : 2);

                if (closestGun.Place == GunPlace.FirstHand)
                {
                    DropGun(FirstHandGun);
                    gunPickup.SetWeaponAmmoAmount(closestGun);
                    PickupGun(closestGun, SecondHandGun);
                    SetupGun(closestGun);
                }
                else
                {
                    DropGun(SecondHandGun);
                    gunPickup.SetWeaponAmmoAmount(closestGun);
                    PickupGun(FirstHandGun, closestGun); // Yeni silahı al
                    SetupGun(closestGun);
                }

                // En yakın silahın bulunduğu collider'ı yok et
                Collider closestCollider = hitColliders.FirstOrDefault(c =>
                    c.GetComponent<GunPickup>().Gun == closestGun
                );
                if (closestCollider != null)
                {
                    Destroy(closestCollider.gameObject); // Yerdeki silahı yok et
                }
            }
        }

        // Mermiyi taşınan uygun silaha ekler, elde olmasa da. Eklenen miktarı, uygun silah yoksa -1 döndürür.
        public int GiveAmmo(GunType type, int amount)
        {
            int given = 0;
            bool hasGun = false;
            for (int i = 0; i < 5 && given < amount; i++)
            {
                // Önce eldeki silah dolar
                int slot = i == 0 ? activeGunIndex : i;
                if (i == activeGunIndex)
                    continue;
                GunScriptableObject gun =
                    slot == activeGunIndex ? ActiveGun
                    : slot == 1 ? FirstHandGun
                    : slot == 2 ? SecondHandGun
                    : slot == 3 ? ThirdHandGun
                    : FourthHandGun;
                if (gun == null || !AmmoPickups.IsAmmoFor(type, gun.Type))
                    continue;
                hasGun = true;

                if (slot == activeGunIndex)
                {
                    int before = gun.AmmoConfig.CurrentAmmo;
                    gun.AmmoConfig.AddAmmo(amount - given);
                    given += Mathf.Max(0, gun.AmmoConfig.CurrentAmmo - before);
                    continue;
                }
                if (!ammoStates.TryGetValue(slot, out AmmoState state))
                {
                    state = new AmmoState(
                        gun.GetClipAmmo(gun.name),
                        gun.GetTotalAmmo(gun.name),
                        gun.AmmoConfig.MaxAmmo,
                        gun.AmmoConfig.ClipSize
                    );
                    ammoStates[slot] = state;
                }
                int added = Mathf.Clamp(gun.AmmoConfig.MaxAmmo - state.CurrentAmmo, 0, amount - given);
                state.CurrentAmmo += added;
                given += added;
            }
            return hasGun ? given : -1;
        }

        private void SaveAmmoAmount(GunScriptableObject gun)
        {
            if (gun != null)
            {
                if (ammoStates.ContainsKey(activeGunIndex))
                {
                    // Mevcut silahın ammo durumunu güncelle
                    ammoStates[activeGunIndex].CurrentClipAmmo = gun.AmmoConfig.CurrentClipAmmo;
                    ammoStates[activeGunIndex].CurrentAmmo = gun.AmmoConfig.CurrentAmmo;
                }
                else
                {
                    // Yeni bir AmmoState oluştur ve kaydet
                    ammoStates[activeGunIndex] = new AmmoState(
                        gun.AmmoConfig.CurrentClipAmmo,
                        gun.AmmoConfig.CurrentAmmo,
                        gun.AmmoConfig.MaxAmmo,
                        gun.AmmoConfig.ClipSize
                    );
                }
            }
        }

        private void DropGun(GunScriptableObject gunToDrop)
        {
            if (gunToDrop != null)
            {
                GameObject PickupObject = Instantiate(
                    gunToDrop.PickupPrefab,
                    GunParent.position,
                    Quaternion.identity
                );
                GunPickup gunPickups = PickupObject.GetComponent<GunPickup>();
                gunPickups.SetPickupAmmoAmount(this);
            }
        }
    }
}
