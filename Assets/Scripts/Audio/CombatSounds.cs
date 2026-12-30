using DotGalacticos.Guns;
using DotGalacticos.Melee;
using UnityEngine;

namespace DotGalacticos.Sound
{
    // Eski ses çağrılarını katmanlı olaylara çeviren kısayollar
    public static class CombatSounds
    {
        // MeleeSettings'teki et, darbe, kemik ve savrulma listeleri katmanlı olarak çalar; kalan
        // listeler (oyuncunun sesi, kafanın içi) dosyanın kendisiyle.
        // Kalın perde (düşük pitch) ağır darbe demektir: ağır katmanlar da girer.
        public static void Melee(AudioClip[] clips, Vector3 point, float volume, float pitch, bool isOwn)
        {
            if (clips == null || clips.Length == 0)
                return;
            string name = NameOf(clips);
            float bus = MeleeSettings.Current != null ? MeleeSettings.Current.Volume : 1f;
            if (name != null && GameAudio.Has(name))
            {
                float heavy = Mathf.InverseLerp(1.2f, 0.55f, pitch);
                float strength = Mathf.Clamp01(volume * Mathf.Lerp(0.75f, 1.15f, heavy));
                float tone = Mathf.Lerp(1f, pitch, 0.4f);
                if (isOwn)
                    GameAudio.PlayOwn(name, strength, tone);
                else
                    GameAudio.Play(name, point, strength, tone);
                return;
            }
            AudioClip clip = clips[Random.Range(0, clips.Length)];
            if (isOwn)
                GameAudio.PlayOwnClip(clip, volume * bus, SoundBus.Voice, pitch);
            else
                GameAudio.PlayClip(clip, point, volume * bus, SoundBus.Voice, pitch);
        }

        private static string NameOf(AudioClip[] clips)
        {
            MeleeSettings settings = MeleeSettings.Current;
            if (settings == null)
                return null;
            if (clips == settings.Flesh)
                return "Melee.Flesh";
            if (clips == settings.Thud)
                return "Melee.Thud";
            if (clips == settings.Bone)
                return "Melee.Bone";
            return clips == settings.Whoosh ? "Melee.Whoosh" : null;
        }

        // Silahın mekanik sesi: önce kendi kaydı, sonra ortak olan. Bulunmazsa false.
        public static bool Handling(GunType? gun, string sound, Vector3 position, float volume, bool isOwn)
        {
            string name = gun.HasValue ? "Handling." + gun.Value + "." + sound : null;
            if (!GameAudio.Has(name))
                name = "Handling.Any." + sound;
            if (!GameAudio.Has(name))
                return false;
            if (isOwn)
                GameAudio.PlayOwn(name, volume);
            else
                GameAudio.Play(name, position, volume);
            return true;
        }

        // Bir adım. speed: yürüyenin hızı (m/sn)
        public static void Step(Vector3 feet, float speed, bool isOwn)
        {
            string name = "Step." + StepOn(Surfaces.Under(feet));
            float strength = Mathf.Lerp(0.15f, 1f, Mathf.InverseLerp(0.6f, 4f, speed));
            bool isWet = CombatEffects.HasBlood(feet);
            if (isOwn)
            {
                GameAudio.PlayOwn(name, strength);
                if (isWet)
                    GameAudio.PlayOwn("Step.Blood", strength);
            }
            else
            {
                GameAudio.Play(name, feet, strength);
                if (isWet)
                    GameAudio.Play("Step.Blood", feet, strength);
            }
        }

        private static string StepOn(SurfaceKind kind)
        {
            switch (kind)
            {
                case SurfaceKind.Wood:
                    return "Wood";
                case SurfaceKind.Metal:
                    return "Metal";
                case SurfaceKind.Dirt:
                    return "Dirt";
                case SurfaceKind.Carpet:
                case SurfaceKind.Soft:
                    return "Carpet";
                default:
                    return "Concrete";
            }
        }

        public static void BulletImpact(RaycastHit hit)
        {
            SurfaceKind kind = Surfaces.Of(hit);
            GameAudio.Play("Impact." + (kind == SurfaceKind.Carpet ? SurfaceKind.Soft : kind), hit.point);
        }

        private const float NearMiss = 2.2f;

        // Merminin bu karede aldığı yol kulağın yanından geçtiyse vınlar; geçtiyse true
        public static bool BulletPass(Vector3 from, Vector3 to)
        {
            Vector3 ear = GameAudio.Ear;
            Vector3 way = to - from;
            float length = way.sqrMagnitude;
            if (length < 0.0001f)
                return false;
            float along = Vector3.Dot(ear - from, way) / length;
            // Namludan çıkarken ve henüz yanına varmadan sayılmaz
            if (along <= 0f || along > 1f)
                return false;
            Vector3 nearest = from + way * along;
            float distance = Vector3.Distance(ear, nearest);
            if (distance > NearMiss)
                return false;
            GameAudio.Play("Impact.BulletPass", nearest, Mathf.Lerp(1f, 0.4f, distance / NearMiss));
            return true;
        }
    }
}
