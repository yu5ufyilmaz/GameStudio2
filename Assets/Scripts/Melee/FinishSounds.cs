using UnityEngine;

namespace DotGalacticos.Melee
{
    // Çevresel ve sessiz infazların sesleri, an an. Şimdilik eldeki yumruk seslerinden kurulu;
    // yeni ses geldiğinde yalnız bu dosyadaki ilgili satır değişir.
    public static class FinishSounds
    {
        private static MeleeSettings Set => MeleeSettings.Current;

        private static void At(AudioClip[] clips, Vector3 point, float volume, float pitch) => MeleeSettings.PlayAt(clips, point, volume, pitch);

        public static void Seize(Vector3 at)
        {
            At(Set.Flesh, at, 0.7f, 0.75f);
            At(Set.Thud, at, 0.6f, 0.9f);
        }

        public static void Swing(Vector3 at) => At(Set.Whoosh, at, 0.8f, 0.75f);

        // Kafa sert bir kenara çarptı
        public static void Impact(Vector3 at, float force)
        {
            At(Set.Thud, at, 1f, 0.68f - 0.12f * force);
            At(Set.Bone, at, 1f, 1f - 0.16f * force);
            At(Set.Flesh, at, 0.8f, 0.7f);
        }

        // Çatlayan porselen ya da cam
        public static void Crack(Vector3 at) => At(Set.Bone, at, 0.9f, 1.7f);

        // Kopan musluk, dağılan ayna
        public static void Shatter(Vector3 at)
        {
            At(Set.Bone, at, 1f, 1.95f);
            At(Set.Bone, at, 0.9f, 1.5f);
            At(Set.Thud, at, 1f, 1.3f);
        }

        public static void Sizzle(Vector3 at) => At(Set.Whoosh, at, 0.35f, 0.4f);

        public static void Hook(Vector3 at)
        {
            At(Set.Flesh, at, 1f, 0.55f);
            At(Set.Bone, at, 0.9f, 0.6f);
        }

        // Sessiz infaz: hepsi kısık, uzaktan duyulmaz
        public static void Muffle(Vector3 at) => At(Set.Flesh, at, 0.3f, 0.6f);

        public static void NeckQuiet(Vector3 at)
        {
            At(Set.Bone, at, 0.55f, 0.95f);
            At(Set.Flesh, at, 0.25f, 0.6f);
        }

        public static void LayDown(Vector3 at) => At(Set.Thud, at, 0.18f, 0.6f);
    }
}
