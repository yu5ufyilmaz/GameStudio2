using DotGalacticos.Sound;
using System.Collections.Generic;
using DotGalacticos.Melee;
using UnityEngine;

namespace DotGalacticos.Guns.Demo
{
    // Oyuncunun elinde olmayan silah: bölüme konmuş, düşmanın elinden düşmüş ya da fırlatılmış.
    // Oyuncu ona bakıp E ile alır. Görüntüsü ve gövdesi yoksa silahın kendi modelinden kurulur;
    // kendi Rigidbody'si olan nesneye (düşmanın elinden düşen silah) sadece bu bileşeni eklemek yeter.
    public class GunPickup : MonoBehaviour
    {
        // ModelPrefab'lar bu ölçekte bir tutucunun altında gerçek boyundadır
        public const float ModelScale = 0.0161905f;

        private const int LooseLayer = 10;

        // Player, Enemy, Bones: yerdeki silah yürüyenlere ve cesetlere takılmaz
        private const int WalkerMask = (1 << 6) | (1 << 9) | (1 << 10);

        // Default, Obstacle, Ground
        private const int WorldMask = (1 << 0) | (1 << 7) | (1 << 8);
        private const int FlightMask = WorldMask | (1 << LooseLayer);

        // Yerdeki silah sayısı sınırsız büyümesin; en eski düşen kaybolur
        private const int MaxLoose = 24;
        private const float LookAngle = 22f;

        private static readonly List<GunPickup> Known = new List<GunPickup>();
        public static IReadOnlyList<GunPickup> All => Known;

        public GunScriptableObject Gun;

        [SerializeField]
        private int currentClipAmmo = 30;

        [SerializeField]
        private int currentAmmo = 120;

        public int CurrentClipAmmo
        {
            get => currentClipAmmo;
            set => currentClipAmmo = Mathf.Clamp(value, 0, Gun != null ? Gun.AmmoConfig.ClipSize : 0);
        }

        public int CurrentAmmo
        {
            get => currentAmmo;
            set => currentAmmo = Mathf.Clamp(value, 0, Gun != null ? Gun.AmmoConfig.MaxAmmo : 0);
        }

        public bool IsEmpty => currentClipAmmo + currentAmmo <= 0;

        private Rigidbody body;
        private bool isLoose;
        private Renderer[] shown = new Renderer[0];

        // Uçuş
        private bool isFlying;
        private bool canHurt;
        private Vector3 lastPoint;
        private Transform thrower;
        private float quietUntil;

        // Silahın ortası: bakış ve isabet buna göre hesaplanır
        public Vector3 Center
        {
            get
            {
                bool isFirst = true;
                Bounds bounds = default;
                foreach (Renderer part in shown)
                {
                    if (part == null || !part.enabled || !part.gameObject.activeInHierarchy)
                        continue;
                    if (isFirst)
                        bounds = part.bounds;
                    else
                        bounds.Encapsulate(part.bounds);
                    isFirst = false;
                }
                return isFirst ? transform.position : bounds.center;
            }
        }

        private void OnEnable()
        {
            Known.Add(this);
        }

        private void OnDisable()
        {
            Known.Remove(this);
        }

        private void OnValidate()
        {
            if (Gun != null && Gun.AmmoConfig != null)
            {
                CurrentClipAmmo = currentClipAmmo;
                CurrentAmmo = currentAmmo;
            }
        }

        private void Start()
        {
            if (Gun == null)
            {
                Debug.LogWarning($"{name}: silahı seçilmemiş, kaldırıldı.", this);
                Destroy(gameObject);
                return;
            }

            body = GetComponent<Rigidbody>();
            if (body != null)
            {
                isLoose = true;
                body.excludeLayers = WalkerMask;
                FindRenderers();
                LimitLoose();
                return;
            }

            // Bölüme elle konmuş silah: altındaki yüzeye yan yatar, fizikle kaymaz
            if (GetComponentInChildren<MeshRenderer>() == null)
                BuildModel(transform, Gun);
            FindRenderers();
            LayDown();
        }

        private void FindRenderers()
        {
            shown = System.Array.FindAll(GetComponentsInChildren<Renderer>(), r => !(r is ParticleSystemRenderer));
        }

        private void LayDown()
        {
            transform.rotation = Quaternion.Euler(0f, transform.eulerAngles.y, 90f);
            if (
                !Physics.Raycast(
                    transform.position + Vector3.up * 0.3f,
                    Vector3.down,
                    out RaycastHit floor,
                    3.3f,
                    WorldMask,
                    QueryTriggerInteraction.Ignore
                )
            )
                return;

            transform.rotation = Quaternion.FromToRotation(Vector3.up, floor.normal) * transform.rotation;
            float lowest = float.PositiveInfinity;
            foreach (Renderer part in shown)
                lowest = Mathf.Min(lowest, part.bounds.min.y);
            if (!float.IsInfinity(lowest))
                transform.position += Vector3.up * (floor.point.y - lowest);
        }

        #region Kurulum

        // Silahın modelini, oyuncunun elindeki parçaları olmadan kurar
        private static void BuildModel(Transform root, GunScriptableObject gun)
        {
            GameObject model = Instantiate(gun.ModelPrefab, root);
            model.transform.localPosition = Vector3.zero;
            model.transform.localRotation = Quaternion.identity;
            model.transform.localScale = gun.ModelPrefab.transform.localScale * ModelScale;
            StripModel(model);
        }

        // Silah modelinin kopyasından ses, efekt, mekanik ve çarpışmayı kaldırır; sadece görüntü kalır
        public static void StripModel(GameObject model)
        {
            foreach (ParticleSystem effect in model.GetComponentsInChildren<ParticleSystem>(true))
                effect.gameObject.SetActive(false);
            foreach (BoltAction bolt in model.GetComponentsInChildren<BoltAction>(true))
                bolt.enabled = false;
            foreach (Animator animator in model.GetComponentsInChildren<Animator>(true))
                animator.enabled = false;
            foreach (AudioSource voice in model.GetComponentsInChildren<AudioSource>(true))
                Destroy(voice);
            foreach (Collider part in model.GetComponentsInChildren<Collider>(true))
                Destroy(part);
            foreach (Transform part in model.GetComponentsInChildren<Transform>(true))
                if (part.name == GunRig.SpareShell)
                    part.gameObject.SetActive(false);
        }

        // Elden çıkan silah. position ve rotation, eldeki modelin dünyadaki yeridir.
        public static GunPickup Drop(
            GunScriptableObject gun,
            Vector3 position,
            Quaternion rotation,
            int clip,
            int reserve,
            Vector3 velocity,
            Vector3 spin
        )
        {
            var root = new GameObject(gun.Name + " (yerde)");
            root.transform.SetPositionAndRotation(position, rotation);
            BuildModel(root.transform, gun);

            // Kutu, modelin kendi eksenlerindeki sınırlarından çıkar
            bool isFirst = true;
            Bounds bounds = default;
            foreach (MeshFilter mesh in root.GetComponentsInChildren<MeshFilter>())
            {
                if (mesh.sharedMesh == null)
                    continue;
                Matrix4x4 toRoot = root.transform.worldToLocalMatrix * mesh.transform.localToWorldMatrix;
                Bounds local = mesh.sharedMesh.bounds;
                for (int corner = 0; corner < 8; corner++)
                {
                    var side = new Vector3((corner & 1) * 2 - 1, (corner & 2) - 1, (corner >> 2) * 2 - 1);
                    Vector3 point = toRoot.MultiplyPoint3x4(local.center + Vector3.Scale(local.extents, side));
                    if (isFirst)
                        bounds = new Bounds(point, Vector3.zero);
                    else
                        bounds.Encapsulate(point);
                    isFirst = false;
                }
            }
            BoxCollider box = root.AddComponent<BoxCollider>();
            box.center = bounds.center;
            box.size = Vector3.Max(bounds.size * 0.92f, Vector3.one * 0.03f);
            root.layer = LooseLayer;

            Rigidbody body = root.AddComponent<Rigidbody>();
            body.excludeLayers = WalkerMask;
            body.mass = gun.Place == GunPlace.FirstHand ? 3.5f : 1.1f;
            body.interpolation = RigidbodyInterpolation.Interpolate;
            body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            body.maxAngularVelocity = 30f;
            body.linearVelocity = velocity;
            body.angularVelocity = spin;

            GunPickup pickup = root.AddComponent<GunPickup>();
            pickup.body = body;
            pickup.Gun = gun;
            pickup.CurrentClipAmmo = clip;
            pickup.CurrentAmmo = reserve;
            pickup.FindRenderers();
            return pickup;
        }

        private void LimitLoose()
        {
            int count = 0;
            for (int i = Known.Count - 1; i >= 0; i--)
                if (Known[i].isLoose && ++count > MaxLoose)
                {
                    Destroy(Known[i].gameObject);
                    return;
                }
        }

        #endregion

        #region Bulma

        // Oyuncunun baktığı, uzanabileceği en yakın silah. angle: bakıştan sapması (derece)
        public static GunPickup Find(Transform eye, float reach, out float angle)
        {
            GunPickup best = null;
            angle = LookAngle;
            foreach (GunPickup pickup in Known)
            {
                if (pickup.isFlying || pickup.Gun == null)
                    continue;
                if ((pickup.transform.position - eye.position).sqrMagnitude > (reach + 1.5f) * (reach + 1.5f))
                    continue;
                Vector3 center = pickup.Center;
                Vector3 toGun = center - eye.position;
                float off = Vector3.Angle(eye.forward, toGun);
                if (toGun.magnitude > reach || off >= angle)
                    continue;
                if (Physics.Linecast(eye.position, center + Vector3.up * 0.08f, WorldMask, QueryTriggerInteraction.Ignore))
                    continue;
                angle = off;
                best = pickup;
            }
            return best;
        }

        #endregion

        #region Fırlatma

        // Silah bir şeye değene kadar uçar; düşmana çarparsa canını yakar.
        public void Throw(Transform owner)
        {
            thrower = owner;
            isFlying = true;
            canHurt = true;
            // Elden değil gözün hizasından başlar ki dibindeki düşmanın içinden geçmesin
            lastPoint = owner.position + Vector3.up * 1.4f;
        }

        private void FixedUpdate()
        {
            if (!isFlying || body == null)
                return;
            Vector3 now = body.worldCenterOfMass;
            Vector3 way = now - lastPoint;
            float distance = way.magnitude;
            if (canHurt && distance > 0.001f)
            {
                float width = Gun.Place == GunPlace.FirstHand ? 0.16f : 0.1f;
                RaycastHit[] hits = Physics.SphereCastAll(
                    lastPoint, width, way / distance, distance, FlightMask, QueryTriggerInteraction.Ignore);
                System.Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));
                foreach (RaycastHit hit in hits)
                {
                    if (hit.collider.transform.IsChildOf(transform) || hit.collider.transform.IsChildOf(thrower))
                        continue;
                    EnemyReactions enemy = hit.collider.GetComponentInParent<EnemyReactions>();
                    if (enemy != null)
                    {
                        // Başlangıçta zaten içinde olunan gövdede nokta boş gelir
                        Vector3 point = hit.distance > 0f ? hit.point : hit.collider.ClosestPoint(lastPoint);
                        Strike(enemy, hit.collider, point, way / distance);
                        return;
                    }
                    // Duvar arkasındakine değmesin; yerdeki başka silahlar ve parçalar engel sayılmaz
                    if (hit.collider.gameObject.layer != LooseLayer)
                        break;
                }
            }
            lastPoint = now;
        }

        private void Strike(EnemyReactions enemy, Collider part, Vector3 point, Vector3 way)
        {
            canHurt = false;
            isFlying = false;
            bool isLong = Gun.Place == GunPlace.FirstHand;
            bool isHead = enemy.IsReady && Vector3.Distance(point, enemy.HeadPoint) < 0.2f;

            BlowResult result = enemy.TakeBlow(
                new Blow
                {
                    Kind = StrikeKind.Kick,
                    BreaksGuard = true,
                    Damage = isLong ? 14 : 9,
                    Balance = isLong ? 75f : 45f,
                    Weight = isLong ? 1.5f : 1.1f,
                    Impulse = isLong ? 26f : 14f,
                    Knockback = isLong ? 0.7f : 0.35f,
                    Stumble = isLong ? 14f : 8f,
                    Throw = isLong ? 55f : 30f,
                    Freeze = 0.05f,
                    Drops = true,
                    Topples = isLong,
                    Point = point,
                    Direction = way,
                    Collider = part,
                }
            );

            // Ağır silah ya da kafaya isabet elindekini düşürtür; bosslar silahını bırakmaz
            if (enemy.Melee != null && (isLong || isHead || result == BlowResult.Head) && enemy.TryGetComponent(out EnemyAim aim) && aim.Gun != null)
                aim.LoseGun(way * 1.5f + Vector3.up * 1.8f + Random.insideUnitSphere * 0.5f);

            // Silah düşmandan geri seker
            body.position = point - way * 0.15f;
            body.linearVelocity = -way * 1.8f + Vector3.up * 1.6f + Random.insideUnitSphere * 0.6f;
            body.angularVelocity *= -0.4f;
            Clatter(1f);
        }

        private void OnCollisionEnter(Collision collision)
        {
            if (collision.collider.GetComponentInParent<EnemyReactions>() != null)
                return;
            isFlying = false;
            canHurt = false;
            Clatter(Mathf.InverseLerp(0.8f, 9f, collision.relativeVelocity.magnitude));
        }

        // Metalin yere çarpma sesi, silahın kendi mekanik seslerinden
        private void Clatter(float strength)
        {
            if (strength <= 0.05f || Time.time < quietUntil)
                return;
            quietUntil = Time.time + 0.12f;
            // Uzun silah daha kalın ses çıkarır
            GameAudio.Play("Prop.GunDrop", transform.position, Mathf.Lerp(0.25f, 1f, strength), Gun.Place == GunPlace.FirstHand ? 0.86f : 1.08f);
        }

        #endregion

#if UNITY_EDITOR
        // Modeli oyun başlayınca kurulur; düzenlerken de nerede durduğu görünsün
        private void OnDrawGizmos()
        {
            if (Application.isPlaying || Gun == null || Gun.ModelPrefab == null)
                return;
            Gizmos.color = new Color(0.85f, 0.6f, 0.25f, 1f);
            Transform root = Gun.ModelPrefab.transform;
            Matrix4x4 place = Matrix4x4.TRS(
                transform.position,
                Quaternion.Euler(0f, transform.eulerAngles.y, 90f),
                root.localScale * ModelScale
            ) * root.worldToLocalMatrix;
            foreach (MeshFilter mesh in Gun.ModelPrefab.GetComponentsInChildren<MeshFilter>())
            {
                if (mesh.sharedMesh == null)
                    continue;
                Gizmos.matrix = place * mesh.transform.localToWorldMatrix;
                Gizmos.DrawMesh(mesh.sharedMesh);
            }
        }
#endif
    }
}
