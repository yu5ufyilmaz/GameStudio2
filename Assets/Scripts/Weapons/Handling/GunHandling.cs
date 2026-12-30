using DotGalacticos.Sound;
using System.Collections.Generic;
using UnityEngine;

namespace DotGalacticos.Guns
{
    // Eldeki silahın hareketleri: şarjör değiştirme, sürgünün ve tamburun ateşle oynaması.
    // Silah hep görüşte kalır; sol el ve parçalar GunClips'teki kliplere göre gider. Kolları buna göre
    // büken FirstPersonView, mermiyi ve parçaları yöneten bu sınıftır.
    public sealed class GunHandling
    {
        private enum ChamberState
        {
            Empty,
            Loaded,
            Spent,
        }

        private const string SoundFolder = "GunSounds/";

        // Sürgünün ve kurma topuzunun geri gidişi (metre)
        private const float SlideTravel = 0.045f;
        private const float BoltTravel = 0.06f;

        // Tambur: ateşlenen yuva ile elin fişek sürdüğü yuvanın açısı (derece)
        private const float FiringAngle = 118f;
        private const float LoadingAngle = 160f;
        private static readonly float[] ChamberAngles = { 118f, 61f, -2f, -58f, -121f, 178f };

        private readonly GunScriptableObject gun;
        private readonly CharacterController owner;
        private readonly Queue<GunClip> queue = new Queue<GunClip>();
        private readonly ChamberState[] chambers;
        private GunClip clip;
        private float time;
        private int nextCue;
        private int shotCount;
        private bool shouldStop;

        // Son mermiden sonra sürgü geride kalır
        private bool isLocked;
        private float recoilTime = 10f;
        private float cylinderAngle;
        private float cylinderTarget;

        private Vector3 nudge;
        private Vector3 nudgeSpeed;

        public GunRig Rig { get; }
        public HandGrip RightGrip { get; }
        public HandGrip LeftGrip { get; }

        // Sol el bir tutuştan diğerine geçerken
        public Placement LeftWrist { get; private set; }
        public HandGrip LeftFrom { get; private set; }
        public HandGrip LeftTo { get; private set; }
        public float LeftBlend { get; private set; }

        // Silahın normal duruşuna göre yeri
        public Placement Gun { get; private set; } = Placement.Identity;

        public bool IsReloading => clip != null;

        // Kameranın küçük sarsıntısı (derece)
        public Vector3 CameraAngles => nudge;

        public GunHandling(GunScriptableObject gun, CharacterController owner)
        {
            this.gun = gun;
            this.owner = owner;
            shotCount = gun.ShotCount;
            Rig = new GunRig(gun.Type, gun.Model.transform);

            switch (gun.Type)
            {
                case GunType.Pistol:
                    RightGrip = GunGrips.PistolGrip;
                    LeftGrip = GunGrips.PistolSupport;
                    break;
                case GunType.Shotgun:
                    RightGrip = GunGrips.ShotgunGrip;
                    LeftGrip = GunGrips.ShotgunForearm;
                    break;
                case GunType.Kar98:
                    RightGrip = GunGrips.Kar98Grip;
                    LeftGrip = GunGrips.Kar98Forend;
                    break;
                case GunType.M1911:
                    RightGrip = GunGrips.M1911Grip;
                    LeftGrip = GunGrips.M1911Support;
                    break;
                case GunType.G18:
                    RightGrip = GunGrips.G18Grip;
                    LeftGrip = GunGrips.G18Support;
                    break;
                default:
                    RightGrip = GunGrips.RifleGrip;
                    LeftGrip = GunGrips.RifleHandguard;
                    break;
            }
            LeftFrom = LeftTo = LeftGrip;

            chambers = new ChamberState[Rig.Shells.Length];
            isFresh = true;
        }

        // Son mermiden sonra sürgüsü geride kalan tabancalar
        private bool LocksOpen => gun.Type == GunType.M1911 || gun.Type == GunType.G18;

        // Mermi sayısı silah ele alındıktan hemen sonra yükleniyor; ilk karede okunur.
        private bool isFresh;

        private void ReadAmmo()
        {
            isFresh = false;
            int count = gun.AmmoConfig.CurrentClipAmmo;
            isLocked = LocksOpen && count == 0;
            for (int i = 0; i < chambers.Length; i++)
                chambers[i] = i < chambers.Length - count ? ChamberState.Spent : ChamberState.Loaded;
            TurnTo(ChamberState.Loaded, FiringAngle);
            cylinderAngle = cylinderTarget;
        }

        #region Şarjör

        // Şarjör değiştirmeyi başlatır, yaklaşık süresini döndürür.
        public float BeginReload()
        {
            if (isFresh)
                ReadAmmo();
            AmmoScriptableObject ammo = gun.AmmoConfig;
            shouldStop = false;
            queue.Clear();
            GunClips.Reload(
                gun.Type,
                ammo.CurrentClipAmmo == 0,
                Mathf.Min(ammo.ClipSize - ammo.CurrentClipAmmo, ammo.CurrentAmmo),
                queue
            );

            float duration = 0f;
            foreach (GunClip next in queue)
                duration += next.Duration;
            Play(queue.Dequeue(), 0f);
            return duration;
        }

        // İki tabancadan birinin doldurulması; öteki elle aynı anda başlamasın diye bekleyebilir
        public float BeginOneHanded(float delay)
        {
            if (isFresh)
                ReadAmmo();
            shouldStop = false;
            queue.Clear();
            GunClip reload = GunClips.OneHanded(gun.Type, gun.AmmoConfig.CurrentClipAmmo == 0);
            if (delay <= 0f)
            {
                Play(reload, 0f);
                return reload.Duration;
            }
            queue.Enqueue(reload);
            Play(new GunClip(delay), 0f);
            return delay + reload.Duration;
        }

        // Fişek fişek dolan silah, elindeki fişeği sürüp kapanır.
        public void StopEarly()
        {
            shouldStop = true;
        }

        // Silah fırlatılırken yarım kalan doldurma bırakılır; mermi verilmemişse verilmez
        public void Abort()
        {
            clip = null;
            queue.Clear();
        }

        // Kameraya küçük bir itme (derece)
        public void Nudge(Vector3 angles)
        {
            nudgeSpeed += angles * 30f;
        }

        private void Play(GunClip next, float elapsed)
        {
            clip = next;
            time = elapsed;
            nextCue = 0;
        }

        private void PlayCues()
        {
            while (clip != null && nextCue < clip.Cues.Count && clip.Cues[nextCue].Time <= time)
            {
                GunClip.Cue cue = clip.Cues[nextCue++];
                if (cue.IsMoment)
                    Act(cue.Moment);
                else if (cue.Sound != null)
                    PlaySound(cue.Sound, cue.Volume);
                else
                    nudgeSpeed += cue.Nudge * 30f;
            }
        }

        private void Act(GunMoment moment)
        {
            Transform model = gun.Model.transform;
            Vector3 down = -model.up;
            Vector3 back = model.forward;
            switch (moment)
            {
                case GunMoment.Loaded:
                    Load();
                    break;
                case GunMoment.DropMagazine:
                    Rig.Drop(GunPart.Magazine, down * 1.1f + back * 0.15f, model.right * 2.5f, owner);
                    break;
                case GunMoment.HideMagazine:
                    Rig.Show(GunPart.Magazine, false);
                    break;
                case GunMoment.ShowMagazine:
                    Rig.Show(GunPart.Magazine, true);
                    break;
                case GunMoment.Released:
                    isLocked = false;
                    break;
                case GunMoment.EjectCases:
                    for (int i = 0; i < chambers.Length; i++)
                    {
                        if (chambers[i] != ChamberState.Spent)
                            continue;
                        chambers[i] = ChamberState.Empty;
                        GunRig.Drop(
                            Rig.Shells[i],
                            back * Random.Range(0.8f, 1.2f) + down * 0.3f - model.right * Random.Range(-0.15f, 0.15f),
                            new Vector3(Random.Range(-6f, 6f), Random.Range(-6f, 6f), Random.Range(-6f, 6f)),
                            owner,
                            0.03f
                        );
                    }
                    break;
                case GunMoment.TurnToEmpty:
                    TurnTo(ChamberState.Empty, LoadingAngle);
                    break;
                case GunMoment.TurnToLoaded:
                    TurnTo(ChamberState.Loaded, FiringAngle);
                    break;
                case GunMoment.ShowShell:
                    Rig.Show(GunPart.Shell, true);
                    break;
                case GunMoment.HideShell:
                    Rig.Show(GunPart.Shell, false);
                    break;
            }
        }

        // Mermi sayısı, şarjör görüntüde yerine oturduğunda değişir; yarıda kesilen dolum mermi vermez.
        private void Load()
        {
            AmmoScriptableObject ammo = gun.AmmoConfig;
            if (chambers.Length == 0)
            {
                ammo.Reload();
                return;
            }
            int chamber = System.Array.IndexOf(chambers, ChamberState.Empty);
            if (chamber >= 0)
                chambers[chamber] = ChamberState.Loaded;
            if (ammo.CanReload())
            {
                ammo.CurrentClipAmmo++;
                ammo.CurrentAmmo--;
            }
        }

        #endregion

        private void TurnTo(ChamberState state, float angle)
        {
            int chamber = System.Array.IndexOf(chambers, state);
            if (chamber >= 0)
                cylinderTarget = cylinderAngle + Mathf.DeltaAngle(cylinderAngle, angle - ChamberAngles[chamber]);
        }

        private void OnFired()
        {
            recoilTime = 0f;
            isLocked = LocksOpen && gun.AmmoConfig.CurrentClipAmmo == 0;
            int chamber = System.Array.IndexOf(chambers, ChamberState.Loaded);
            if (chamber < 0)
                return;
            chambers[chamber] = ChamberState.Spent;
            TurnTo(ChamberState.Loaded, FiringAngle);
        }

        public void Update(float deltaTime)
        {
            if (isFresh)
                ReadAmmo();
            if (gun.ShotCount != shotCount)
            {
                shotCount = gun.ShotCount;
                OnFired();
            }
            recoilTime += deltaTime;
            cylinderAngle = Mathf.Lerp(cylinderAngle, cylinderTarget, 1f - Mathf.Exp(-16f * deltaTime));

            // Sarsıntı küçük adımlarla ilerler, düşük kare hızında taşmasın
            int steps = Mathf.Max(1, Mathf.CeilToInt(deltaTime / 0.008f));
            for (int i = 0; i < steps; i++)
            {
                float step = deltaTime / steps;
                nudgeSpeed += (nudge * -220f - nudgeSpeed * 22f) * step;
                nudge += nudgeSpeed * step;
            }

            if (clip == null)
                return;

            time += deltaTime;
            PlayCues();
            while (clip != null && time >= clip.Duration)
            {
                float rest = time - clip.Duration;
                clip = null;
                if (queue.Count == 0)
                    break;
                // Son klip kapanıştır; kesilen dolum ona atlar
                while (shouldStop && queue.Count > 1)
                    queue.Dequeue();
                Play(queue.Dequeue(), rest);
                PlayCues();
            }
        }

        // pivot: silahın etrafında döndüğü yer (kabza). Önce silah, sonra parçalar, en son el yerleşir;
        // el parçayı tutuyorsa onunla gider.
        public void Pose(Vector3 pivot)
        {
            if (clip != null && clip.Gun.Count > 0)
                Gun = GunClip.Sample(
                    clip.Gun, time, key => new Placement(key.Offset, Quaternion.Euler(key.Angles)), out _, out _, out _);
            else
                Gun = Placement.Identity;
            Gun = new Placement(pivot + Gun.Position - Gun.Rotation * pivot, Gun.Rotation);

            foreach (GunPart part in Rig.All)
                Rig.Place(part, PlaceOf(part));
            for (int i = 0; i < chambers.Length; i++)
                Rig.Shells[i].gameObject.SetActive(chambers[i] != ChamberState.Empty);

            if (clip == null || clip.Hand.Count == 0)
            {
                LeftFrom = LeftTo = LeftGrip;
                LeftBlend = 0f;
                LeftWrist = Gun * new Placement(LeftGrip.Position, LeftGrip.Rotation);
                return;
            }

            LeftWrist = Gun * GunClip.Sample(
                clip.Hand,
                time,
                key => FrameOf(key.On) * new Placement(
                    key.Grip.Position + key.Offset, Quaternion.Euler(key.Angles) * key.Grip.Rotation),
                out GunClip.Key from,
                out GunClip.Key to,
                out float blend
            );
            LeftFrom = from.Grip;
            LeftTo = to.Grip;
            LeftBlend = blend;
        }

        // Parçaların ve elin bağlandığı uzay, silahın uzayında
        private Placement FrameOf(GunPart on)
        {
            switch (on)
            {
                case GunPart.Gun:
                    return Placement.Identity;
                case GunPart.Body:
                    return Gun.Inverse;
                default:
                    return Rig.PlaceOf(on);
            }
        }

        private Placement PlaceOf(GunPart part)
        {
            Vector3 pivot = Rig.PivotOf(part);
            if (clip != null && clip.Parts.TryGetValue(part, out List<GunClip.Key> keys))
                return GunClip.Sample(
                    keys, time, key => FrameOf(key.On) * Placement.Around(pivot, key.Offset, key.Angles),
                    out _, out _, out _);

            Vector3 offset = Vector3.zero;
            Vector3 angles = Vector3.zero;
            switch (part)
            {
                case GunPart.Slide:
                    offset.z = -SlideTravel * (isLocked ? Mathf.Clamp01(recoilTime / 0.03f)
                        // Seri atışta sürgü bir sonraki mermiden önce yerine dönmeli
                        : gun.Type == GunType.G18 ? Recoil(0.02f, 0.035f)
                        : Recoil(0.03f, 0.07f));
                    break;
                case GunPart.Bolt:
                    offset.z = -BoltTravel * Recoil(0.025f, 0.05f);
                    break;
                case GunPart.Cylinder:
                    angles.z = cylinderAngle;
                    break;
            }
            return FrameOf(Rig.ParentOf(part)) * Placement.Around(pivot, offset, angles);
        }

        // Atışta hızla geri, yayla ileri: 0-1-0
        private float Recoil(float back, float forward)
        {
            if (recoilTime < back)
                return recoilTime / back;
            return 1f - Mathf.SmoothStep(0f, 1f, (recoilTime - back) / forward);
        }

        private static readonly Dictionary<string, AudioClip> Sounds = new Dictionary<string, AudioClip>();

        public void PlaySound(string name, float volume = 1f)
        {
            PlaySound(name, gun.Model.transform.position, volume, gun.Type, owner != null);
        }

        // type: silahın kendi kaydı çalsın diye; isOwn: oyuncunun elindeki silah
        public static void PlaySound(string name, Vector3 position, float volume = 1f, GunType? type = null, bool isOwn = false)
        {
            if (CombatSounds.Handling(type, name, position, volume, isOwn))
                return;
            if (!Sounds.TryGetValue(name, out AudioClip sound) || sound == null)
                Sounds[name] = sound = Resources.Load<AudioClip>(SoundFolder + name);
            GameAudio.PlayClip(sound, position, volume, SoundBus.Foley);
        }
    }
}
