using System.Collections.Generic;
using DotGalacticos.Sound;
using UnityEngine;

namespace DotGalacticos.Melee
{
    // Sahnedeki eşya düşmanı bitirmekte kullanılabilir. Değerler sahnelerde sayı olarak saklanır, sırası değişmesin.
    public enum FinishKind
    {
        Basin,
        Edge,
        Stove,
        Mirror,
        Hook,
        Railing,
    }

    // Çevresel infazın yeri. Nesnenin yeri kafanın değeceği noktadır (kancada ucu, korkulukta üst kenarı);
    // +Z oyuncunun duracağı boş yere bakar. Lavabo, Ocak, Ayna ve Kanca için hazır prefab var (Assets/Prefabs/Finish);
    // tezgâh, masa ve korkuluğa bu bileşeni taşıyan boş bir nesne koymak yeter.
    [DisallowMultipleComponent]
    public class FinishSpot : MonoBehaviour
    {
        // Kırılan eşyanın suyu, dumanı ya da alevi bu kadar sürer (saniye)
        private const float JetTime = 40f;

        public static readonly List<FinishSpot> All = new List<FinishSpot>();

        [Tooltip("0 lavabo, 1 kenar (tezgâh, masa), 2 ocak, 3 ayna, 4 kanca, 5 korkuluk")]
        public FinishKind Kind;

        [Header("Kırılan eşya (boş bırakılabilir)")]
        [Tooltip("İlk vuruşta kaybolur, yerine Cracked gelir")]
        public GameObject Whole;
        public GameObject Cracked;

        [Tooltip("Son vuruşta kopup giden parça: musluk")]
        public GameObject Loose;

        [Tooltip("Son vuruşta savrulan kırıklar; oyun başında kapalı durur")]
        public Transform[] Pieces = new Transform[0];

        [Tooltip("Suyun fışkırdığı ya da alevin çıktığı yer; +Y yönüne akar")]
        public Transform Source;

        // Kaç infazda kullanıldı; yakında başka yer varsa az kullanılan seçilir
        public int Uses { get; set; }

        // Kancada zaten biri asılı
        public bool IsTaken { get; set; }

        public bool IsBroken { get; private set; }

        private bool isCracked;
        private ParticleSystem jet;
        private SoundHandle hum;
        private float jetUntil;

        // Duvara ya da eşyaya doğru, yere paralel
        public Vector3 Inward
        {
            get
            {
                Vector3 way = -transform.forward;
                way.y = 0f;
                return way.normalized;
            }
        }

        private void OnEnable()
        {
            All.Add(this);
        }

        private void OnDisable()
        {
            All.Remove(this);
            hum?.Stop();
            if (jet != null)
                Destroy(jet.gameObject);
        }

        // Yüzeyde çatlak açılır
        public void Crack()
        {
            if (isCracked)
                return;
            isCracked = true;
            if (Cracked == null)
                return;
            Cracked.SetActive(true);
            if (Whole != null)
                Whole.SetActive(false);
        }

        // way: darbenin yönü
        public void Break(Vector3 way)
        {
            Crack();
            if (IsBroken)
                return;
            IsBroken = true;
            if (Kind == FinishKind.Mirror && Cracked != null)
                Cracked.SetActive(false);
            if (Loose != null)
                Throw(Loose.transform, (way * 0.4f + Vector3.up * 2.6f + transform.right * Random.Range(-1f, 1f)) * 1.1f);
            foreach (Transform piece in Pieces)
            {
                if (piece == null)
                    continue;
                piece.gameObject.SetActive(true);
                Throw(piece, transform.forward * Random.Range(0.3f, 1.8f) + transform.right * Random.Range(-1.1f, 1.1f) + Vector3.up * Random.Range(0.2f, 2f));
            }
            if (Kind == FinishKind.Basin && Source != null)
            {
                jet = FinishEffects.Water(Source);
                jetUntil = Time.time + JetTime;
                hum = GameAudio.Play("Finish.WaterRun", Source.position);
            }
        }

        // Ocağın gözü: yüz basılıyken alev alır
        public void Burn(bool isOn)
        {
            if (isOn && jet == null && Source != null)
            {
                jet = FinishEffects.Flame(Source);
                hum = GameAudio.Play("Finish.GasFlame", Source.position);
            }
            if (jet == null || isOn)
                return;
            hum?.Stop(0.4f);
            jet.Stop(false, ParticleSystemStopBehavior.StopEmitting);
            Destroy(jet.gameObject, 2f);
            jet = null;
        }

        private void Update()
        {
            if (Kind != FinishKind.Basin || jet == null)
                return;
            // Basınç yavaşça düşer
            float left = Mathf.Clamp01((jetUntil - Time.time) / JetTime);
            ParticleSystem.MainModule main = jet.main;
            main.startSpeedMultiplier = Mathf.Lerp(0.6f, 4.6f, left);
            if (hum != null)
                hum.Volume = Mathf.Lerp(0.15f, 1f, left);
            if (left > 0f)
                return;
            hum?.Stop(2f);
            jet.Stop();
            Destroy(jet.gameObject, 2f);
            jet = null;
        }

        private void Throw(Transform piece, Vector3 velocity)
        {
            piece.SetParent(null, true);
            if (!piece.TryGetComponent(out Collider _))
            {
                BoxCollider box = piece.gameObject.AddComponent<BoxCollider>();
                if (piece.TryGetComponent(out MeshFilter shape) && shape.sharedMesh != null)
                {
                    Bounds bounds = shape.sharedMesh.bounds;
                    box.center = bounds.center;
                    // İnce cam parçası zeminden geçmesin
                    box.size = Vector3.Max(bounds.size, Vector3.one * 0.015f);
                }
            }
            // Oyuncunun ve düşmanların ayağına takılmasın
            piece.gameObject.layer = LayerMask.NameToLayer("Ignore Raycast");
            Rigidbody part = piece.gameObject.AddComponent<Rigidbody>();
            part.mass = 0.3f;
            part.linearVelocity = velocity;
            part.angularVelocity = Random.insideUnitSphere * 14f;
            Destroy(piece.gameObject, 60f);
        }

        private void OnDrawGizmos()
        {
            Gizmos.color = new Color(1f, 0.25f, 0.1f);
            Gizmos.DrawSphere(transform.position, 0.04f);
            Gizmos.DrawRay(transform.position, transform.forward * 0.5f);
            // Boş olması gereken yer: 1,2 metre en, 1,7 metre boy
            Gizmos.matrix = transform.localToWorldMatrix;
            Gizmos.DrawWireCube(new Vector3(0f, 0f, 0.85f), new Vector3(1.2f, 0.02f, 1.7f));
        }
    }
}
