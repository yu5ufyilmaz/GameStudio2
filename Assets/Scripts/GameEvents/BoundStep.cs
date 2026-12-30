using System.Collections;
using DotGalacticos.Guns.Demo;
using DotGalacticos.Melee;
using DotGalacticos.Sound;
using UnityEngine;

namespace DotGalacticos.Events
{
    // Oyuncu bölüme sandalyeye bağlı başlar. Önce sandalyeyi iki yana sallayıp devirir (A, D), sonra yerde
    // ipleri koparır (Q). Sırtı dönük bekleyen düşman, sandalye devrilince döner. Sandalye bu adımın altındaki küplerdir; adımın baktığı yön oyuncunun baktığı yöndür.
    // Olayın başından beri bağlıdır, bu adım oynayınca kurtulmaya başlayabilir.
    [StepName("Sandalyeye bağlı başlangıç")]
    [AddComponentMenu("Sins/Event Steps/Bound To Chair")]
    public class BoundStep : EventStep
    {
        // Yerdeki kırık parçalar yürüyene takılmaz
        private const int LooseLayer = 10;
        private const int WalkerMask = (1 << 6) | (1 << 9) | (1 << 10);

        [Tooltip("Sandalyeyi devirmek için kaç kez sallanır")]
        [SerializeField]
        private int rocks = 7;

        [Tooltip("İpleri koparmak için Q'ya kaç kez basılır")]
        [SerializeField]
        private int pulls = 6;

        [Tooltip("Bağlıyken başını iki yana en çok bu kadar çevirir (derece)")]
        [SerializeField]
        private float neck = 65f;

        private const float LowestLook = 18f;

        private PlayerMelee melee;
        private FirstPersonView view;
        private ThirdPersonController body;

        public override void Prepare(GameEvent owner)
        {
            if (owner.IsFinished)
                return;
            melee = FindPlayer<PlayerMelee>();
            view = FindPlayer<FirstPersonView>();
            body = FindPlayer<ThirdPersonController>();
            if (melee != null)
                melee.Bind();
        }

        public override void Skip(GameEvent owner)
        {
            // Kayıttan dönüldü: sandalye çoktan kırılmış
            foreach (Transform piece in transform)
                piece.gameObject.SetActive(false);
        }

        // Oyuncu ölürse ya da olay kapanırsa eli kolu bağlı kalmasın
        private void OnDisable()
        {
            if (melee != null && melee.IsBound)
                melee.Unbind();
        }

        private void LateUpdate()
        {
            if (melee == null || !melee.IsBound || Time.timeScale == 0f)
                return;
            float yaw = Mathf.DeltaAngle(transform.eulerAngles.y, view.EyeAngles.y);
            float pitch = Mathf.DeltaAngle(0f, view.EyeAngles.x);
            body.Turn(Mathf.Clamp(yaw, -neck, neck) - yaw, Mathf.Min(pitch, LowestLook) - pitch);
        }

        public override IEnumerator Play(GameEvent owner)
        {
            if (melee == null || !melee.IsBound)
                yield break;
            LessonHud hud = LessonHud.Get();

            // Aynı yana üst üste basmak sallamaz; durunca sandalye yavaş yavaş yerine oturur
            hud.Show("[A] [D] Rock the chair", "His back is turned. Left, right, left, right. Do not stop.");
            float swing = 0f;
            float last = 0f;
            while (swing < rocks)
            {
                float way = Input.GetKeyDown(KeyCode.A) ? -1f : Input.GetKeyDown(KeyCode.D) ? 1f : 0f;
                if (way != 0f && way != last && Time.timeScale > 0f)
                {
                    last = way;
                    swing += 1f;
                    float power = swing / rocks;
                    view.Melee.CameraReturn = 9f;
                    view.Melee.PushCamera(new Vector3(0.6f, 1.5f * way, -way * (3f + 9f * power)));
                    GameAudio.Play("Step.Wood", transform.position, 0.5f + 0.5f * power, 0.95f - 0.2f * power);
                }
                swing = Mathf.Max(0f, swing - 0.9f * Time.deltaTime);
                hud.Fill(swing / rocks);
                yield return null;
            }

            melee.Topple();
            hud.Hide();
            view.Melee.CameraReturn = 6f;
            view.Melee.PushCamera(new Vector3(-4f, 3f * last, -22f * last));
            yield return new WaitForSeconds(0.28f);
            Break(last);
            TurnGuards(owner);
            GameAudio.Play("Impact.Wood", transform.position, 1f, 0.7f);
            GameAudio.Play("Finish.HeadOnWood", transform.position, 0.8f, 0.8f);
            GameAudio.PlayOwn("Body.Fall");
            view.Flinch.Hit(new Vector3(7f, 0f, 8f * last), new Vector3(0f, -0.05f, 0f), 0.08f);
            yield return new WaitForSeconds(0.8f);

            hud.Show("[Q] Tear the ropes", "The chair is in pieces. The ropes are loose.");
            for (int pulled = 0; pulled < pulls; )
            {
                if (Input.GetKeyDown(KeyCode.Q) && Time.timeScale > 0f)
                {
                    pulled++;
                    float side = pulled % 2 == 0 ? 1f : -1f;
                    view.Melee.CameraReturn = 14f;
                    view.Melee.PushCamera(new Vector3(-2.2f, 1.2f * side, 2.5f * side));
                    GameAudio.PlayOwn("Finish.Struggle", 0.6f + 0.06f * pulled);
                    hud.Fill((float)pulled / pulls);
                }
                yield return null;
            }
            GameAudio.PlayOwn("Foley.Raise");
            hud.Hide();
            melee.Unbind();
            yield return new WaitForSeconds(0.5f);
        }

        // Sırtı dönük bekleyenler gürültüye döner
        private void TurnGuards(GameEvent owner)
        {
            foreach (EnemyController enemy in owner.Enemies)
            {
                if (IsDead(enemy) || !enemy.IsPassive)
                    continue;
                Vector3 way = transform.position - enemy.transform.position;
                way.y = 0f;
                if (way.sqrMagnitude > 0.01f)
                    enemy.HoldPost(enemy.transform.position, Quaternion.LookRotation(way));
            }
        }

        // Sandalye parçalarına ayrılır
        private void Break(float side)
        {
            foreach (Transform piece in transform)
            {
                piece.gameObject.layer = LooseLayer;
                if (!piece.TryGetComponent(out Collider _))
                    piece.gameObject.AddComponent<BoxCollider>();
                if (!piece.TryGetComponent(out Rigidbody loose))
                    loose = piece.gameObject.AddComponent<Rigidbody>();
                loose.mass = 2f;
                loose.excludeLayers = WalkerMask;
                Vector3 away = transform.right * side * 1.2f + Random.insideUnitSphere * 1.6f;
                loose.AddForce(away + Vector3.up, ForceMode.VelocityChange);
                loose.AddTorque(Random.insideUnitSphere * 6f, ForceMode.VelocityChange);
            }
        }

        protected override void OnDrawGizmos()
        {
            Gizmos.color = new Color(1f, 0.6f, 0.1f, 0.9f);
            Gizmos.DrawWireCube(transform.position + Vector3.up * 0.65f, new Vector3(0.5f, 1.3f, 0.5f));
            Gizmos.DrawRay(transform.position + Vector3.up * 1.05f, transform.forward);
        }
    }
}
