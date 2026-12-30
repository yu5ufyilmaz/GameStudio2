using DotGalacticos.Sound;
using UnityEngine;

namespace DotGalacticos.Melee
{
    // Çevresel ve sessiz infazların sesleri, an an. Katmanlar Resources/Audio/Finish altında ayarlanır.
    public static class FinishSounds
    {
        private static MeleeSettings Set => MeleeSettings.Current;

        public static void Seize(Vector3 at)
        {
            MeleeSettings.PlayAt(Set.Flesh, at, 0.7f, 0.75f);
            MeleeSettings.PlayAt(Set.Thud, at, 0.5f, 0.9f);
        }

        public static void Swing(Vector3 at) => MeleeSettings.PlayAt(Set.Whoosh, at, 0.8f, 0.75f);

        // Kafa sert bir yere çarptı. Lavabo ve aynada Crack ile Shatter vuruşu da taşır.
        public static void Impact(FinishKind kind, Vector3 at, float force)
        {
            if (kind == FinishKind.Basin || kind == FinishKind.Mirror)
                return;
            GameAudio.Play(kind == FinishKind.Edge ? "Finish.HeadOnWood" : "Finish.HeadOnSteel", at, Mathf.Clamp01(0.42f + 0.33f * force));
        }

        public static void Crack(FinishKind kind, Vector3 at) =>
            GameAudio.Play(kind == FinishKind.Mirror ? "Finish.GlassCrack" : "Finish.PorcelainCrack", at, 0.85f);

        // Kopan musluk, dağılan ayna
        public static void Shatter(FinishKind kind, Vector3 at)
        {
            GameAudio.Play(kind == FinishKind.Mirror ? "Finish.GlassBreak" : "Finish.PorcelainBreak", at);
            if (kind == FinishKind.Basin)
                GameAudio.Play("Finish.WaterBurst", at);
        }

        // Yüz ateşe basılıyken; bir kez çağrılır, bir buçuk saniye sürer
        public static void Sizzle(Vector3 at) => GameAudio.Play("Finish.Sizzle", at);

        public static void Hook(Vector3 at) => GameAudio.Play("Finish.HookIn", at);

        public static void Chain(Vector3 at, float strength) => GameAudio.Play("Finish.Chain", at, strength);

        // Sessiz infaz: hepsi kısık, uzaktan duyulmaz
        public static void Muffle(Vector3 at) => GameAudio.Play("Finish.Struggle", at);

        public static void NeckQuiet(Vector3 at) => GameAudio.Play("Finish.NeckSnap", at, 0.8f);

        public static void LayDown(Vector3 at) => GameAudio.Play("Finish.BodyLower", at);
    }
}
