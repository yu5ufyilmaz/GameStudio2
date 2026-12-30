using DotGalacticos.Sound;
using System;
using System.Collections;
using System.Collections.Generic;
using DotGalacticos.Melee;
using UnityEngine;
using UnityEngine.Animations.Rigging;

namespace DotGalacticos.Guns.Demo
{
    // Oyuncunun silahları. En çok iki silah taşınır: bir uzun silah (1) ve bir tabanca (2).
    // Yenileri yerden ya da düşmandan alınır (E); eldeki silah fırlatılabilir (G).
    // İkinci bir tabanca sol ele geçer: ikisi birlikte tutulur (IsDual), 2 tuşu tek ile çift arasında geçirir.
    [DisallowMultipleComponent]
    public class PlayerGunSelector : MonoBehaviour
    {
        public enum Loadout
        {
            Nothing,
            Sidearm,
            Both,
        }

        // Göstergenin okuduğu bilgi
        public struct GunSlot
        {
            public GunScriptableObject Gun;
            public int Clip;
            public int Reserve;
            public bool IsActive;
        }

        private class Slot
        {
            // Assets/Guns altındaki asıl dosya; yere düşen silah bununla kurulur
            public GunScriptableObject Source;

            // Oyuncudaki kopyası. Mermisi kendi üstünde durur, elde olmasa da.
            public GunScriptableObject Gun;
        }

        public const int PrimarySlot = 0;
        public const int SidearmSlot = 1;

        // Sol eldeki ikinci tabanca; sadece tabancanın yanında çıkar, tek başına çekilmez
        public const int LeftSlot = 2;

        // Başlangıçtaki yedek mermi, şarjör sayısı olarak
        private const int StartingClips = 4;

        // Yeni silah ele oturana kadar ateş etmez
        private const float DrawTime = 0.55f;

        private static readonly int IsOneHanded = Animator.StringToHash("Is1HandedGun");
        private static readonly int IsSecondHanded = Animator.StringToHash("Is2HandedGun");

        // Animator'da silahlı kol duruşlarının katmanı
        private const string GunLayer = "Shoot";

        [Tooltip("Bölüm başında oyuncunun üstünde olanlar; Nothing: sadece yumruklar")]
        [SerializeField]
        private Loadout StartingLoadout = Loadout.Sidearm;

        [Tooltip("Başlangıçtaki uzun silah")]
        [SerializeField]
        private GunType Gun;

        [Tooltip("Başlangıçtaki tabanca")]
        [SerializeField]
        private GunType SecondGun;

        [SerializeField]
        private Transform GunParent;

        [SerializeField]
        private GameObject SecondHandTarget;

        [Tooltip("Başlangıç silahları buradan seçilir; yerden alınanların burada olması gerekmez")]
        public List<GunScriptableObject> Guns;

        [SerializeField]
        private GameObject[] gunUIs;

        private readonly Slot[] slots = { new Slot(), new Slot(), new Slot() };

        // PrimarySlot ya da SidearmSlot
        private int activeSlot;

        // İki tabanca varken ikisi de çekilsin mi
        private bool isPaired = true;
        private Transform leftGunParent;

        private Animator animator;
        private ShootController shootController;
        private FirstPersonView view;
        private PlayerHealth health;
        private PlayerMelee melee;
        private CharacterController body;
        private Rig leftHandRig;
        private float leftHandWeight;
        private GameObject iconUI;
        private Coroutine drawing;

        // Yeni silah ele alındığında haber verir (birinci şahıs kolları silaha göre yerleşir)
        public event Action<GunScriptableObject> GunEquipped;
        public event Action GunHolstered;

        // Alma, değiştirme, fırlatma, kaldırma ve çekmede
        public event Action SlotsChanged;

        // Son ele alınan silah. Eller boşken görünmez; hiç silah yoksa null.
        public GunScriptableObject ActiveGun { get; private set; }

        // Eller boş: silah kaldırılmış ya da hiç yok
        public bool IsUnarmed { get; private set; }

        // Silah elden çıkmak üzere; ateş ve silah değişimi bekler
        public bool IsThrowing { get; private set; }

        public GunScriptableObject PrimaryGun => slots[PrimarySlot].Gun;
        public GunScriptableObject SidearmGun => slots[SidearmSlot].Gun;

        // İkinci tabanca; belde de olabilir, elde olup olmadığını IsDual söyler
        public GunScriptableObject LeftGun => slots[LeftSlot].Gun;

        // İki elde birer tabanca: sağdaki ActiveGun, soldaki LeftGun. Nişan alınmaz; sol tık solu, sağ tık sağı ateşler.
        public bool IsDual => !IsUnarmed && activeSlot == SidearmSlot && LeftGun != null && LeftGun.Model != null;

        // Taşınan silahlarla atılan toplam el; arttıysa oyuncu ateş etmiştir
        public int ShotsFired
        {
            get
            {
                int shots = 0;
                foreach (Slot slot in slots)
                    if (slot.Gun != null)
                        shots += slot.Gun.ShotCount;
                return shots;
            }
        }
        public bool IsPrimaryActive => !IsUnarmed && activeSlot == PrimarySlot && PrimaryGun != null;

        public IEnumerable<GunScriptableObject> Carried
        {
            get
            {
                foreach (Slot slot in slots)
                    if (slot.Gun != null)
                        yield return slot.Gun;
            }
        }

        // 0 uzun silah, 1 tabanca, 2 ikinci tabanca. Yuva boşsa Gun null'dır.
        public GunSlot GetSlot(int index)
        {
            GunScriptableObject gun = slots[index].Gun;
            return gun == null
                ? default
                : new GunSlot
                {
                    Gun = gun,
                    Clip = gun.AmmoConfig.CurrentClipAmmo,
                    Reserve = gun.AmmoConfig.CurrentAmmo,
                    IsActive = index == LeftSlot ? IsDual : !IsUnarmed && index == activeSlot,
                };
        }

        public void SetGunParent(Transform parent)
        {
            GunParent = parent;
        }

        // Sol elin silah tutucusu; yoksa çift tabanca çekilmez
        public void SetLeftGunParent(Transform parent)
        {
            leftGunParent = parent;
        }

        private void Awake()
        {
            leftHandRig = GameObject.Find("Left Hand Rig").GetComponent<Rig>();
            leftHandWeight = leftHandRig.weight;
            animator = GetComponent<Animator>();
            shootController = GetComponent<ShootController>();
            view = GetComponent<FirstPersonView>();
            health = GetComponent<PlayerHealth>();
            body = GetComponent<CharacterController>();

            if (StartingLoadout == Loadout.Both)
                Give(PrimarySlot, Gun);
            if (StartingLoadout != Loadout.Nothing)
                Give(SidearmSlot, SecondGun);

            if (PrimaryGun != null)
                Equip(PrimarySlot);
            else if (SidearmGun != null)
                Equip(SidearmSlot);
            else
                EmptyHands();
        }

        private void Start()
        {
            // Animator ilk karesinde katman ağırlıklarını sıfırlayabilir
            if (IsUnarmed)
                animator.SetLayerWeight(animator.GetLayerIndex(GunLayer), 0f);
        }

        private void Give(int index, GunType type)
        {
            GunScriptableObject source = Guns.Find(gun => gun != null && gun.Type == type);
            if (source == null)
            {
                Debug.LogError($"Başlangıç silahı {type}, PlayerGunSelector'ın Guns listesinde yok.", this);
                return;
            }
            int clip = source.AmmoConfig.OriginalClipSize;
            Fill(index, source, clip, clip * StartingClips);
        }

        private void Fill(int index, GunScriptableObject source, int clip, int reserve)
        {
            var gun = source.Clone() as GunScriptableObject;
            AmmoScriptableObject ammo = gun.AmmoConfig;
            ammo.MaxAmmo = ammo.OriginalMaxAmmo;
            ammo.ClipSize = ammo.OriginalClipSize;
            ammo.CurrentClipAmmo = Mathf.Clamp(clip, 0, ammo.ClipSize);
            ammo.CurrentAmmo = Mathf.Clamp(reserve, 0, ammo.MaxAmmo);
            if (PlayerStats.Instance != null)
                PlayerStats.Instance.ApplyTo(gun);
            slots[index].Source = source;
            slots[index].Gun = gun;
        }

        // Bölüm kayıt noktasından yeniden yüklenince geri verilecek silah
        public struct KeptGun
        {
            public GunScriptableObject Source;
            public int Clip;
            public int Reserve;
        }

        public KeptGun[] Keep()
        {
            return Array.ConvertAll(
                slots,
                slot => slot.Gun == null
                    ? default
                    : new KeptGun
                    {
                        Source = slot.Source,
                        Clip = slot.Gun.AmmoConfig.CurrentClipAmmo,
                        Reserve = slot.Gun.AmmoConfig.CurrentAmmo,
                    }
            );
        }

        public void Restore(KeptGun[] kept)
        {
            PutAway();
            for (int i = 0; i < slots.Length; i++)
                if (kept[i].Source != null)
                    Fill(i, kept[i].Source, kept[i].Clip, kept[i].Reserve);
            if (PrimaryGun != null)
                Equip(PrimarySlot);
            else if (SidearmGun != null)
                Equip(SidearmSlot);
        }

        #region Çekme ve kaldırma

        private void Equip(int index)
        {
            PutAway();
            GunScriptableObject gun = slots[index].Gun;
            if (IsUnarmed)
            {
                IsUnarmed = false;
                animator.SetLayerWeight(animator.GetLayerIndex(GunLayer), 1f);
                leftHandRig.weight = leftHandWeight;
            }

            activeSlot = index;
            ActiveGun = gun;
            gun.Spawn(GunParent, this);
            if (index == SidearmSlot && isPaired && LeftGun != null && leftGunParent != null)
                LeftGun.Spawn(leftGunParent, this);
            shootController.isReloading = false;
            animator.SetBool(IsSecondHanded, gun.Place == GunPlace.FirstHand);
            animator.SetBool(IsOneHanded, gun.Place == GunPlace.SecondHand);
            ShowGunUI(gun);
            GunEquipped?.Invoke(gun);

            if (drawing != null)
                StopCoroutine(drawing);
            drawing = StartCoroutine(Draw(gun));
            GameAudio.PlayOwn("Foley.Raise");
            SlotsChanged?.Invoke();
        }

        private IEnumerator Draw(GunScriptableObject gun)
        {
            GunScriptableObject left = IsDual ? LeftGun : null;
            gun.canShoot = false;
            if (left != null)
                left.canShoot = false;
            animator.SetTrigger("Switch");
            yield return new WaitForSeconds(DrawTime);
            animator.ResetTrigger("Switch");
            drawing = null;
            // Bu arada başlayan doldurma kendi sonunda açar
            if (ActiveGun != gun || shootController.isReloading || IsThrowing)
                yield break;
            gun.canShoot = true;
            if (left != null)
                left.canShoot = true;
        }

        // Eldeki silahın modeli kalkar; silah ve mermisi yuvasında durur
        private void PutAway()
        {
            if (ActiveGun != null && ActiveGun.Model != null)
                ActiveGun.Despawn();
            if (LeftGun != null && LeftGun.Model != null)
                LeftGun.Despawn();
        }

        private void Holster()
        {
            PutAway();
            EmptyHands();
        }

        // Sessiz infaz iki el ister: silah kaldırılır, iş bitince geri çekilir. Elde silah yoksa false döner.
        public bool PutDown()
        {
            if (IsUnarmed || IsThrowing || ActiveGun == null)
                return false;
            Holster();
            return true;
        }

        public void TakeUp()
        {
            if (IsUnarmed && slots[activeSlot].Gun != null)
                Equip(activeSlot);
        }

        private void EmptyHands()
        {
            if (drawing != null)
                StopCoroutine(drawing);
            drawing = null;

            IsUnarmed = true;
            shootController.isReloading = false;
            foreach (GameObject gunUI in gunUIs)
                gunUI.SetActive(false);
            if (iconUI != null)
                iconUI.SetActive(false);

            // Gölgedeki kollar da silah tutmayı bıraksın.
            animator.SetLayerWeight(animator.GetLayerIndex(GunLayer), 0f);
            leftHandRig.weight = 0f;

            GunHolstered?.Invoke();
            SlotsChanged?.Invoke();
        }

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

        #endregion

        private bool CanUseHands
        {
            get
            {
                if (LoadingScreen.IsVisible || Time.timeScale == 0f || IsThrowing)
                    return false;
                if (health != null && health.CurrentHealth <= 0)
                    return false;
                // Yakasından tutarken ya da infaz sırasında silaha geçilmez
                if (melee == null)
                    TryGetComponent(out melee);
                return melee == null || !melee.HasBusyHands;
            }
        }

        private void Update()
        {
            if (!CanUseHands)
                return;

            if (Input.GetKeyDown(KeyCode.Alpha1))
                Select(PrimarySlot);
            else if (Input.GetKeyDown(KeyCode.Alpha2))
                Select(SidearmSlot);
            else if (Input.GetKeyDown(KeyCode.Alpha3) || Input.GetKeyDown(KeyCode.Alpha4))
            {
                // Silahı kaldır, tekrar basınca son silahı geri al
                if (!IsUnarmed)
                    Holster();
                else if (slots[activeSlot].Gun != null)
                    Equip(activeSlot);
                else if (slots[1 - activeSlot].Gun != null)
                    Equip(1 - activeSlot);
            }
            else if (Input.GetKeyDown(KeyCode.G) && !IsUnarmed)
                BeginThrow();
        }

        private void Select(int index)
        {
            if (slots[index].Gun == null)
                return;
            if (IsUnarmed || activeSlot != index)
                Equip(index);
            else if (index == SidearmSlot && LeftGun != null)
            {
                // Tek tabancayla nişan alınır, çiftle iki kat ateş edilir
                isPaired = !isPaired;
                Equip(index);
            }
        }

        #region Alma

        private static int SlotOf(GunScriptableObject gun) =>
            gun.Place == GunPlace.FirstHand ? PrimarySlot : SidearmSlot;

        // Bakılan silah için ekrandaki yazı; alınacak bir şey yoksa null
        public string PromptFor(GunPickup pickup)
        {
            if (!CanUseHands)
                return null;
            int index = SlotOf(pickup.Gun);
            string gunName = pickup.Gun.Name;
            if (slots[index].Gun == null)
                return $"[E] Take {gunName}";
            Slot same = SameGun(index, pickup.Gun);
            if (same == null)
            {
                index = PlaceFor(index);
                return slots[index].Gun == null
                    ? $"[E] Dual wield {gunName}"
                    : $"[E] Swap {(index == LeftSlot ? "left " : "")}{slots[index].Gun.Name} for {gunName}";
            }
            if (pickup.IsEmpty)
                return null;
            return same.Gun.AmmoConfig.CurrentAmmo < same.Gun.AmmoConfig.MaxAmmo
                ? $"[E] Take {gunName} ammo"
                : $"{gunName} ammo is full";
        }

        // Yerdekinin aynısı taşınıyorsa o yuva: sadece mermisi alınır. Tek tabancanın eşi ise sol ele geçer, null döner.
        private Slot SameGun(int index, GunScriptableObject source)
        {
            Slot slot = slots[index];
            if (index != SidearmSlot)
                return slot.Source == source ? slot : null;
            Slot left = slots[LeftSlot];
            if (left.Gun == null)
                return null;
            if (slot.Source != source)
                return left.Source == source ? left : null;
            // İkisi de aynıysa mermisi az olan
            return left.Source == source && left.Gun.AmmoConfig.CurrentAmmo < slot.Gun.AmmoConfig.CurrentAmmo ? left : slot;
        }

        // Yeni silahın gideceği yuva: tabanca varken gelen tabanca hep sol ele
        private int PlaceFor(int index) => index == SidearmSlot && slots[SidearmSlot].Gun != null ? LeftSlot : index;

        // Silahı alır; o yuvadaki eski silah yere düşer. İkinci tabanca sol ele geçer.
        public void Take(GunPickup pickup)
        {
            if (!CanUseHands || pickup == null || pickup.Gun == null)
                return;
            int index = SlotOf(pickup.Gun);
            Slot same = slots[index].Gun != null ? SameGun(index, pickup.Gun) : null;
            if (same != null)
            {
                TakeAmmo(same.Gun.AmmoConfig, pickup);
                return;
            }

            int place = PlaceFor(index);
            GunScriptableObject source = pickup.Gun;
            int clip = pickup.CurrentClipAmmo;
            int reserve = pickup.CurrentAmmo;
            if (slots[place].Gun != null)
                DropFrom(place);
            Destroy(pickup.gameObject);

            Fill(place, source, clip, reserve);
            if (place == LeftSlot)
                isPaired = true;
            Equip(index);
            GunHandling.PlaySound("MagTouch", transform.position + Vector3.up, 0.8f, null, true);
        }

        private void TakeAmmo(AmmoScriptableObject ammo, GunPickup pickup)
        {
            int taken = Mathf.Min(ammo.MaxAmmo - ammo.CurrentAmmo, pickup.CurrentAmmo + pickup.CurrentClipAmmo);
            if (taken <= 0)
                return;
            ammo.CurrentAmmo += taken;
            int fromReserve = Mathf.Min(taken, pickup.CurrentAmmo);
            pickup.CurrentAmmo -= fromReserve;
            pickup.CurrentClipAmmo -= taken - fromReserve;
            GunHandling.PlaySound("RifleMagOut", transform.position + Vector3.up, 0.6f, GunType.Rifle, true);
            SlotsChanged?.Invoke();
        }

        // Yerini yenisine bırakan silah ayağın önüne düşer
        private void DropFrom(int index)
        {
            Slot slot = slots[index];
            Transform eye = Camera.main.transform;
            bool isHeld = !IsUnarmed && slot.Gun.Model != null;
            Vector3 position = isHeld
                ? slot.Gun.Model.transform.position
                : transform.position + Vector3.up * 0.9f + transform.forward * 0.35f;
            Quaternion rotation = isHeld ? slot.Gun.Model.transform.rotation : transform.rotation * GunRig.ModelFacing;
            GunPickup.Drop(
                slot.Source,
                OutOfWall(position),
                rotation,
                slot.Gun.AmmoConfig.CurrentClipAmmo,
                slot.Gun.AmmoConfig.CurrentAmmo,
                body.velocity + transform.right * 0.9f + transform.forward * 0.5f + Vector3.up * 0.8f,
                eye.forward * -4f + UnityEngine.Random.insideUnitSphere * 2f
            );
            Clear(index);
        }

        private void Clear(int index)
        {
            Slot slot = slots[index];
            if (slot.Gun != null && slot.Gun.Model != null)
                slot.Gun.Despawn();
            if (ActiveGun == slot.Gun)
                ActiveGun = null;
            // Havadaki mermilerin izi bu kopyayı hâlâ okur; onlar bitince silinir
            Destroy(slot.Gun, 5f);
            slot.Gun = null;
            slot.Source = null;
        }

        // Default, Obstacle, Ground
        private const int WallMask = (1 << 0) | (1 << 7) | (1 << 8);

        // Duvara dayanmışken silah duvarın arkasında belirmesin
        private static Vector3 OutOfWall(Vector3 position)
        {
            Vector3 eye = Camera.main.transform.position;
            return Physics.Linecast(eye, position, out RaycastHit wall, WallMask, QueryTriggerInteraction.Ignore)
                ? Vector3.Lerp(eye, wall.point, 0.6f)
                : position;
        }

        #endregion

        #region Fırlatma

        // Fırlatılan silahın yuvası; çift tabancada önce soldaki gider
        private int throwSlot;

        // Silah omza çekilir, kol öne savrulurken elden çıkar (hareketi FirstPersonView oynatır).
        private void BeginThrow()
        {
            IsThrowing = true;
            throwSlot = IsDual ? LeftSlot : activeSlot;
            ActiveGun.canShoot = false;
            if (IsDual)
                LeftGun.canShoot = false;
            shootController.isReloading = false;
            if (view != null)
            {
                view.BeginThrow(ReleaseGun, EndThrow);
                return;
            }
            ReleaseGun();
            EndThrow();
        }

        private void ReleaseGun()
        {
            Slot slot = slots[throwSlot];
            GunScriptableObject gun = slot.Gun;
            Transform model = gun.Model.transform;
            Transform eye = Camera.main.transform;
            bool isLong = gun.Place == GunPlace.FirstHand;
            float speed = isLong ? 14f : 18f;

            // Elden çıkan silah ekranın ortasındaki noktaya varsın; düşüşü kadar yukarı atılır
            float distance = 25f;
            if (Physics.Raycast(eye.position, eye.forward, out RaycastHit seen, 25f, WallMask | (1 << 10), QueryTriggerInteraction.Ignore))
                distance = Mathf.Max(seen.distance, 1.5f);
            Vector3 position = OutOfWall(model.position);
            Vector3 way = (eye.position + eye.forward * distance - position).normalized;
            float lift = Mathf.Min(0.5f * -Physics.gravity.y * distance / speed, 3.5f);

            GunPickup thrown = GunPickup.Drop(
                slot.Source,
                position,
                model.rotation,
                gun.AmmoConfig.CurrentClipAmmo,
                gun.AmmoConfig.CurrentAmmo,
                way * speed + Vector3.up * lift + body.velocity * 0.5f,
                eye.right * (isLong ? 11f : 17f) + eye.up * UnityEngine.Random.Range(-2f, 2f)
            );
            thrown.Throw(transform);

            GameAudio.PlayOwn("Melee.Whoosh", 0.8f);

            // Kopya, kol yerine dönene kadar yaşar; duruşu görünüm hâlâ ondan okuyor
            gun.SetActiveModel(false);
        }

        private void EndThrow()
        {
            Clear(throwSlot);
            IsThrowing = false;

            if (throwSlot == LeftSlot)
            {
                Equip(SidearmSlot);
                return;
            }
            if (throwSlot == SidearmSlot && LeftGun != null)
            {
                // Beldeki ikinci tabanca asıl tabanca olur
                (slots[SidearmSlot], slots[LeftSlot]) = (slots[LeftSlot], slots[SidearmSlot]);
                if (HasAmmo(SidearmSlot))
                {
                    Equip(SidearmSlot);
                    return;
                }
            }

            // Öteki silahta mermi varsa o çekilir, yoksa yumruklar kalır
            int other = 1 - throwSlot;
            if (HasAmmo(other))
                Equip(other);
            else
                EmptyHands();
        }

        private bool HasAmmo(int index)
        {
            GunScriptableObject gun = slots[index].Gun;
            return gun != null && gun.AmmoConfig.CurrentClipAmmo + gun.AmmoConfig.CurrentAmmo > 0;
        }

        #endregion

        // Mermiyi taşınan uygun silaha ekler, elde olmasa da. Eklenen miktarı, uygun silah yoksa -1 döndürür.
        public int GiveAmmo(GunType type, int amount)
        {
            int given = 0;
            bool hasGun = false;
            // Önce eldeki silah dolar
            foreach (int index in new[] { activeSlot, 1 - activeSlot, LeftSlot })
            {
                GunScriptableObject gun = slots[index].Gun;
                if (gun == null || !AmmoPickups.IsAmmoFor(type, gun.Type))
                    continue;
                hasGun = true;
                AmmoScriptableObject ammo = gun.AmmoConfig;
                int added = Mathf.Clamp(ammo.MaxAmmo - ammo.CurrentAmmo, 0, amount - given);
                ammo.CurrentAmmo += added;
                given += added;
            }
            return hasGun ? given : -1;
        }

        // İki tabancanın yedek mermisi ortaktır (hepsi tabanca mermisi atar): doldurmadan önce, ihtiyaca göre
        // bölünür ki biri boş kalmasın. Kalan yarı yarıya gider.
        public void ShareAmmo()
        {
            if (SidearmGun == null || LeftGun == null)
                return;
            AmmoScriptableObject right = SidearmGun.AmmoConfig;
            AmmoScriptableObject left = LeftGun.AmmoConfig;
            int total = right.CurrentAmmo + left.CurrentAmmo;
            int rightNeed = right.ClipSize - right.CurrentClipAmmo;
            int leftNeed = left.ClipSize - left.CurrentClipAmmo;
            int spare = total - rightNeed - leftNeed;
            int share = spare >= 0
                ? rightNeed + (spare + 1) / 2
                : Mathf.RoundToInt(total * (float)rightNeed / (rightNeed + leftNeed));
            share = Mathf.Clamp(share, Mathf.Max(0, total - left.MaxAmmo), Mathf.Min(total, right.MaxAmmo));
            right.CurrentAmmo = share;
            left.CurrentAmmo = total - share;
        }
    }
}
