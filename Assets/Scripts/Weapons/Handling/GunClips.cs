using System.Collections.Generic;

namespace DotGalacticos.Guns
{
    // Şarjör değiştirme hareketleri. Yarım şarjör çıkarılıp cebe konur, boş şarjör yere bırakılır ve silah
    // kurulur. Silah göze yaklaşır, namlu ileri bakmaya devam eder; ağır parçalar yerine otururken silah sarsılır.
    public static class GunClips
    {
        private const GunPart Body = GunPart.Body;
        private const GunPart Gun = GunPart.Gun;
        private const GunPart Mag = GunPart.Magazine;

        public static void Reload(GunType type, bool isEmpty, int missing, Queue<GunClip> clips)
        {
            switch (type)
            {
                case GunType.Pistol:
                    clips.Enqueue(isEmpty ? PistolEmpty() : PistolTactical());
                    break;
                case GunType.M1911:
                    clips.Enqueue(isEmpty ? M1911Empty() : M1911Tactical());
                    break;
                case GunType.G18:
                    clips.Enqueue(isEmpty ? G18Empty() : G18Tactical());
                    break;
                case GunType.Shotgun:
                    clips.Enqueue(ShotgunOpen());
                    for (int i = 0; i < missing; i++)
                        clips.Enqueue(ShotgunRound());
                    clips.Enqueue(ShotgunClose());
                    break;
                default:
                    clips.Enqueue(isEmpty ? RifleEmpty() : RifleTactical());
                    break;
            }
        }

        #region Tüfek

        private static GunClip RifleTactical()
        {
            HandGrip hold = GunGrips.RifleHandguard;
            HandGrip mag = GunGrips.RifleMagazine;
            return new GunClip(2.3f)
                .Hold(0f, 0f, 0f, 0f, 0f, 0f, 0f)
                .Hold(0.34f, 0.015f, 0.09f, 0.06f, -12f, 14f, -21f)
                .Hold(0.52f, 0.015f, 0.082f, 0.06f, -10f, 14f, -23f)
                .Hold(1.0f, 0.01f, 0.095f, 0.05f, -14f, 15f, -24f)
                .Hold(1.38f, 0.015f, 0.09f, 0.055f, -13f, 14f, -22f)
                .Hold(1.47f, 0.015f, 0.103f, 0.05f, -15f, 14f, -21f)
                .Hold(1.66f, 0.02f, 0.085f, 0.06f, -10f, 13f, -18f)
                .Hold(2.2f, 0f, 0f, 0f, 0f, 0f, 0f)
                .Left(0f, hold)
                .Left(0.06f, hold)
                .Left(0.4f, mag, Mag)
                .Left(1.54f, mag, Mag)
                .Left(1.74f, mag, Gun, -0.05f, -0.02f, 0.05f, 0f, 0f, 0f, true)
                .Left(2.06f, hold)
                .Move(Mag, 0f, Gun, 0f, 0f, 0f)
                .Move(Mag, 0.46f, Gun, 0f, 0f, 0f)
                .Move(Mag, 0.62f, Gun, 0f, -0.1f, 0.012f, 4f, 0f, 0f, true)
                .Move(Mag, 0.9f, Body, -0.13f, -0.42f, -0.12f, 25f, 0f, -20f)
                .Move(Mag, 0.96f, Body, -0.13f, -0.42f, -0.12f, 25f, 0f, -20f)
                .Move(Mag, 1.24f, Gun, -0.012f, -0.135f, 0.02f, 7f, 0f, -4f, true)
                .Move(Mag, 1.36f, Gun, 0f, -0.075f, 0.008f, 2f, 0f, 0f, true)
                .Move(Mag, 1.46f, Gun, 0f, 0f, 0f)
                .Sound(0.44f, "RifleMagOut")
                .Sound(1.3f, "MagTouch", 0.7f)
                .Sound(1.44f, "RifleMagIn")
                .At(1.46f, GunMoment.Loaded)
                .Nudge(1.46f, -0.5f, 0f, 0.3f);
        }

        private static GunClip RifleEmpty()
        {
            HandGrip hold = GunGrips.RifleHandguard;
            HandGrip mag = GunGrips.RifleMagazine;
            HandGrip bolt = GunGrips.RifleBolt;
            return new GunClip(2.95f)
                .Hold(0f, 0f, 0f, 0f, 0f, 0f, 0f)
                .Hold(0.24f, 0.025f, 0.085f, 0.07f, -13f, 13f, -25f)
                .Hold(0.4f, 0.015f, 0.085f, 0.06f, -11f, 14f, -21f)
                .Hold(0.85f, 0.01f, 0.095f, 0.05f, -14f, 15f, -24f)
                .Hold(1.12f, 0.015f, 0.09f, 0.055f, -13f, 14f, -22f)
                .Hold(1.21f, 0.015f, 0.103f, 0.05f, -15f, 14f, -21f)
                .Hold(1.66f, -0.05f, 0.04f, 0.08f, -4f, 7f, 20f)
                .Hold(1.86f, -0.055f, 0.035f, 0.05f, -7f, 9f, 24f)
                .Hold(2.0f, -0.045f, 0.042f, 0.082f, -2f, 6f, 18f)
                .Hold(2.24f, -0.03f, 0.015f, 0f, -2f, 3f, 8f, true)
                .Hold(2.85f, 0f, 0f, 0f, 0f, 0f, 0f)
                .Left(0f, hold)
                .Left(0.2f, hold)
                .Left(0.52f, mag, Mag)
                .Left(1.28f, mag, Mag)
                .Left(1.5f, bolt, Gun, -0.08f, 0.02f, 0.03f, 0f, 0f, 0f, true)
                .Left(1.7f, bolt, GunPart.Bolt)
                .Left(1.9f, bolt, GunPart.Bolt)
                .Left(2.06f, bolt, Gun, -0.04f, 0.03f, -0.05f, 0f, 0f, 0f, true)
                .Left(2.28f, hold, Gun, -0.11f, 0.03f, -0.04f, 0f, 0f, 0f, true)
                .Left(2.62f, hold)
                .Move(Mag, 0f, Gun, 0f, 0f, 0f)
                .Move(Mag, 0.2f, Gun, 0f, 0f, 0f)
                .Move(Mag, 0.201f, Body, -0.13f, -0.42f, -0.12f, 25f, 0f, -20f)
                .Move(Mag, 0.64f, Body, -0.13f, -0.42f, -0.12f, 25f, 0f, -20f)
                .Move(Mag, 0.98f, Gun, -0.012f, -0.135f, 0.02f, 7f, 0f, -4f, true)
                .Move(Mag, 1.1f, Gun, 0f, -0.075f, 0.008f, 2f, 0f, 0f, true)
                .Move(Mag, 1.2f, Gun, 0f, 0f, 0f)
                .Move(GunPart.Bolt, 0f, Gun, 0f, 0f, 0f)
                .Move(GunPart.Bolt, 1.74f, Gun, 0f, 0f, 0f)
                .Move(GunPart.Bolt, 1.88f, Gun, 0f, 0f, -0.062f)
                .Move(GunPart.Bolt, 1.92f, Gun, 0f, 0f, -0.062f)
                .Move(GunPart.Bolt, 1.97f, Gun, 0f, 0f, 0f)
                .Sound(0.18f, "RifleMagOut")
                .At(0.2f, GunMoment.DropMagazine)
                .Sound(1.04f, "MagTouch", 0.7f)
                .Sound(1.18f, "RifleMagIn")
                .At(1.2f, GunMoment.Loaded)
                .Nudge(1.2f, -0.5f, 0f, 0.3f)
                .Sound(1.76f, "BoltBack")
                .Nudge(1.86f, 0.2f, 0f, -0.4f)
                .Sound(1.93f, "BoltForward")
                .Nudge(1.96f, -0.4f, 0f, 0.3f);
        }

        #endregion

        #region Tabancalar

        private static GunClip PistolTactical() =>
            PistolMagazine(new GunClip(1.95f), GunGrips.PistolSupport, GunGrips.PistolMagazine, GunGrips.PistolPush, 0.87f, 0.49f, false)
                .Hold(1.85f, 0f, 0f, 0f, 0f, 0f, 0f)
                .Left(1.46f, GunGrips.PistolSupport, Gun, -0.06f, -0.05f, -0.01f, 0f, 0f, 0f, true)
                .Left(1.74f, GunGrips.PistolSupport);

        private static GunClip M1911Tactical() =>
            PistolMagazine(new GunClip(1.95f), GunGrips.M1911Support, GunGrips.M1911Magazine, GunGrips.M1911Push, 0.96f, 0.27f, false)
                .Hold(1.85f, 0f, 0f, 0f, 0f, 0f, 0f)
                .Left(1.46f, GunGrips.M1911Support, Gun, -0.06f, -0.05f, -0.01f, 0f, 0f, 0f, true)
                .Left(1.74f, GunGrips.M1911Support);

        private static GunClip G18Tactical() =>
            PistolMagazine(new GunClip(1.95f), GunGrips.G18Support, GunGrips.G18Magazine, GunGrips.G18Push, 0.95f, 0.32f, false)
                .Hold(1.85f, 0f, 0f, 0f, 0f, 0f, 0f)
                .Left(1.46f, GunGrips.G18Support, Gun, -0.06f, -0.05f, -0.01f, 0f, 0f, 0f, true)
                .Left(1.74f, GunGrips.G18Support);

        // Kabzaya giren şarjör: up/ahead kabzanın yönü. Silah çeneye doğru çekilir, tetik korkuluğunun
        // içinden bakılacak gibi yatar.
        private static GunClip PistolMagazine(
            GunClip clip, HandGrip hold, HandGrip mag, HandGrip push, float up, float ahead, bool isEmpty)
        {
            // Boş şarjör yere düşer, el doğrudan yenisine gider
            float s = isEmpty ? -0.28f : 0f;
            clip.Hold(0f, 0f, 0f, 0f, 0f, 0f, 0f)
                .Hold(0.26f, -0.03f, 0.075f, -0.07f, -17f, -8f, -16f)
                .Hold(0.8f + s, -0.035f, 0.085f, -0.08f, -21f, -10f, -20f)
                .Hold(1.14f + s, -0.03f, 0.075f, -0.075f, -18f, -9f, -17f)
                .Hold(1.22f + s, -0.03f, 0.092f, -0.078f, -21f, -9f, -15f)
                .Hold(1.36f + s, -0.028f, 0.078f, -0.07f, -16f, -8f, -13f)
                .Left(0f, hold)
                .Left(isEmpty ? 0.2f : 0.04f, hold);
            if (isEmpty)
                clip.Left(0.5f, mag, Mag)
                    .Move(Mag, 0f, Gun, 0f, 0f, 0f)
                    .Move(Mag, 0.2f, Gun, 0f, 0f, 0f)
                    .Move(Mag, 0.201f, Body, -0.1f, -0.36f, -0.12f, 20f, 0f, -15f)
                    .Move(Mag, 0.54f, Body, -0.1f, -0.36f, -0.12f, 20f, 0f, -15f)
                    .Sound(0.17f, "PistolMagOut")
                    .At(0.2f, GunMoment.DropMagazine);
            else
                clip.Left(0.36f, mag, Mag)
                    .Move(Mag, 0f, Gun, 0f, 0f, 0f)
                    .Move(Mag, 0.24f, Gun, 0f, 0f, 0f)
                    .Move(Mag, 0.38f, Gun, 0f, -0.075f * up, -0.075f * ahead, 0f, 0f, 0f, true)
                    .Move(Mag, 0.7f, Body, -0.1f, -0.36f, -0.12f, 20f, 0f, -15f)
                    .Move(Mag, 0.74f, Body, -0.1f, -0.36f, -0.12f, 20f, 0f, -15f)
                    .Sound(0.2f, "PistolMagOut");
            return clip
                .Move(Mag, 1.0f + s, Gun, -0.006f, -0.128f * up, -0.128f * ahead, 5f, 0f, -4f, true)
                .Move(Mag, 1.1f + s, Gun, 0f, -0.07f * up, -0.07f * ahead, 0f, 0f, 0f, true)
                .Move(Mag, 1.2f + s, Gun, 0f, 0f, 0f)
                .Left(1.08f + s, mag, Mag)
                .Left(1.18f + s, push, Mag)
                .Left(1.27f + s, push, Mag)
                .Sound(1.06f + s, "MagTouch", 0.6f)
                .Sound(1.17f + s, "PistolMagIn")
                .At(1.2f + s, GunMoment.Loaded)
                .Nudge(1.2f + s, -0.45f, 0f, 0.2f);
        }

        // Sürgü geride kilitli: şarjör girince sol el sürgüyü üstten kavrar, çeker ve bırakır.
        private static GunClip M1911Empty() =>
            RackSlide(
                PistolMagazine(
                    new GunClip(2.2f), GunGrips.M1911Support, GunGrips.M1911Magazine, GunGrips.M1911Push, 0.96f, 0.27f, true),
                GunGrips.M1911Support, GunGrips.M1911Slide);

        private static GunClip G18Empty() =>
            RackSlide(
                PistolMagazine(
                    new GunClip(2.2f), GunGrips.G18Support, GunGrips.G18Magazine, GunGrips.G18Push, 0.95f, 0.32f, true),
                GunGrips.G18Support, GunGrips.G18Slide);

        private static GunClip RackSlide(GunClip clip, HandGrip hold, HandGrip rack)
        {
            return clip
                .Hold(1.38f, -0.035f, 0.05f, -0.055f, -7f, -10f, 8f)
                .Hold(1.5f, -0.035f, 0.048f, -0.068f, -9f, -11f, 9f)
                .Hold(1.61f, -0.03f, 0.052f, -0.035f, -4f, -8f, 6f)
                .Hold(2.1f, 0f, 0f, 0f, 0f, 0f, 0f)
                .Left(1.12f, rack, Gun, -0.1f, -0.06f, 0.02f, 0f, 0f, 25f, true)
                .Left(1.25f, rack, Gun, -0.05f, 0.025f, 0.01f, 0f, 0f, 8f, true)
                .Left(1.38f, rack, GunPart.Slide)
                .Left(1.51f, rack, GunPart.Slide)
                .Left(1.64f, rack, Gun, -0.04f, 0.02f, -0.055f, 0f, 0f, 0f, true)
                .Left(1.82f, hold, Gun, -0.06f, -0.01f, -0.01f, 0f, 0f, 0f, true)
                .Left(2.0f, hold)
                .Move(GunPart.Slide, 0f, Gun, 0f, 0f, -0.045f)
                .Move(GunPart.Slide, 1.4f, Gun, 0f, 0f, -0.045f)
                .Move(GunPart.Slide, 1.49f, Gun, 0f, 0f, -0.05f)
                .Move(GunPart.Slide, 1.52f, Gun, 0f, 0f, -0.05f)
                .Move(GunPart.Slide, 1.565f, Gun, 0f, 0f, 0f)
                .Sound(1.42f, "SlideBack", 0.7f)
                .Sound(1.53f, "SlideForward")
                .At(1.56f, GunMoment.Released)
                .Nudge(1.56f, -0.4f, 0f, 0.25f);
        }

        // Soldaki kurma kolu aşağı çekilir ve yayıyla geri kalkar.
        private static GunClip PistolEmpty()
        {
            HandGrip crank = GunGrips.PistolCrank;
            return PistolMagazine(
                    new GunClip(2.35f), GunGrips.PistolSupport, GunGrips.PistolMagazine, GunGrips.PistolPush, 0.87f, 0.49f, true)
                .Hold(1.4f, -0.015f, 0.055f, -0.05f, -8f, 8f, -10f)
                .Hold(1.6f, -0.015f, 0.045f, -0.05f, -3f, 8f, -12f)
                .Hold(1.72f, -0.012f, 0.052f, -0.045f, -6f, 6f, -8f)
                .Hold(2.25f, 0f, 0f, 0f, 0f, 0f, 0f)
                .Left(1.18f, crank, Gun, -0.07f, -0.04f, -0.05f, 0f, 0f, 0f, true)
                .Left(1.38f, crank, GunPart.Crank)
                .Left(1.62f, crank, GunPart.Crank)
                .Left(1.8f, crank, Gun, -0.06f, -0.06f, -0.02f, 0f, 0f, 0f, true)
                .Left(2.12f, GunGrips.PistolSupport)
                .Move(GunPart.Crank, 0f, Gun, 0f, 0f, 0f)
                .Move(GunPart.Crank, 1.42f, Gun, 0f, 0f, 0f)
                .Move(GunPart.Crank, 1.58f, Gun, 0f, 0f, 0f, -42f)
                .Move(GunPart.Crank, 1.64f, Gun, 0f, 0f, 0f, -42f)
                .Move(GunPart.Crank, 1.71f, Gun, 0f, 0f, 0f)
                .Sound(1.45f, "BoltBack", 0.8f)
                .Sound(1.65f, "BoltForward", 0.8f)
                .Nudge(1.7f, -0.35f, 0f, 0.2f);
        }

        // İki elde birer tabanca varken el boş değil: şarjör bilek savrularak düşürülür, namlu yukarı bakan silah
        // kemerde dik duran yenisinin üstüne bastırılır. Sürgü geride kaldıysa mandalı başparmak indirir.
        // Hareket sağ el için yazılı; sol elde aynası oynar.
        public static GunClip OneHanded(GunType type, bool isEmpty)
        {
            bool isLocked = isEmpty && type != GunType.Pistol;
            var clip = new GunClip(OneHandedTime)
                .Hold(0f, 0f, 0f, 0f, 0f, 0f, 0f)
                // Yana yatırıp savurur
                .Hold(0.24f, 0.01f, 0.05f, -0.03f, -24f, -6f, 26f)
                .Hold(0.36f, 0.025f, 0.02f, -0.01f, -10f, -4f, 40f)
                .Hold(0.52f, 0.02f, 0.035f, -0.03f, -22f, -5f, 24f)
                // Kemere iner, bastırır
                .Hold(1.02f, -0.015f, -0.1f, -0.13f, -52f, -8f, 6f)
                .Hold(1.16f, -0.015f, -0.165f, -0.14f, -54f, -8f, 5f)
                .Hold(1.28f, -0.015f, -0.155f, -0.14f, -53f, -8f, 5f)
                .Hold(1.66f, -0.005f, 0.04f, -0.05f, -20f, -4f, 12f)
                .Hold(1.76f, -0.005f, 0.035f, -0.055f, -16f, -4f, 12f)
                .Hold(OneHandedTime, 0f, 0f, 0f, 0f, 0f, 0f)
                .Sound(0.3f, "PistolMagOut")
                .At(0.34f, GunMoment.DropMagazine)
                .At(0.34f, GunMoment.HideMagazine)
                .Nudge(0.34f, 0.25f, 0f, -0.3f)
                .Sound(1.04f, "MagTouch", 0.6f)
                .At(1.1f, GunMoment.ShowMagazine)
                .Sound(1.13f, "PistolMagIn")
                .At(1.16f, GunMoment.Loaded)
                .Nudge(1.16f, 0.5f, 0f, 0.2f);
            if (isLocked)
                clip.Sound(1.66f, "SlideForward")
                    .At(1.68f, GunMoment.Released)
                    .Nudge(1.7f, -0.3f, 0f, 0.15f);
            return clip;
        }

        private const float OneHandedTime = 2.15f;

        #endregion

        #region Pompalı

        // Tambur sola açılır, boş kovanlar iticiyle dökülür, fişekler tek tek sürülür, tambur kapanır.
        private const float CraneX = -0.112f;
        private const float CraneY = -0.03f;
        private const float CraneRoll = 18f;

        private static GunClip ShotgunOpen()
        {
            HandGrip hold = GunGrips.ShotgunForearm;
            HandGrip cylinder = GunGrips.ShotgunCylinder;
            HandGrip eject = GunGrips.ShotgunEjector;
            return new GunClip(1.4f)
                .Hold(0f, 0f, 0f, 0f, 0f, 0f, 0f)
                .Hold(0.34f, 0.02f, 0.03f, 0f, -8f, 6f, -6f)
                .Hold(0.56f, 0.03f, 0.04f, 0f, -14f, 8f, -14f)
                .Hold(0.86f, 0.03f, 0.07f, -0.02f, -30f, 9f, -12f)
                .Hold(0.96f, 0.03f, 0.062f, -0.035f, -32f, 9f, -12f)
                .Hold(1.4f, 0.02f, 0.115f, 0.05f, 9f, 9f, -8f)
                .Left(0f, hold)
                .Left(0.05f, hold)
                .Left(0.3f, cylinder, GunPart.Crane)
                .Left(0.54f, cylinder, GunPart.Crane)
                .Left(0.68f, eject, GunPart.Ejector, -0.03f, -0.03f, 0.06f, 0f, 0f, 0f, true)
                .Left(0.84f, eject, GunPart.Ejector)
                .Left(0.97f, eject, GunPart.Ejector)
                .Left(1.1f, eject, GunPart.Ejector, -0.05f, -0.06f, 0.05f, 0f, 0f, 0f, true)
                .Left(1.4f, GunGrips.ShotgunShell, Body, -0.16f, -0.36f, -0.1f)
                .Move(GunPart.Crane, 0f, Gun, 0f, 0f, 0f)
                .Move(GunPart.Crane, 0.34f, Gun, 0f, 0f, 0f)
                .Move(GunPart.Crane, 0.43f, Gun, -0.045f, -0.04f, 0f, 0f, 0f, 6f, true)
                .Move(GunPart.Crane, 0.55f, Gun, CraneX, CraneY, 0f, 0f, 0f, CraneRoll)
                .Move(GunPart.Ejector, 0f, GunPart.Crane, 0f, 0f, 0f)
                .Move(GunPart.Ejector, 0.86f, GunPart.Crane, 0f, 0f, 0f)
                .Move(GunPart.Ejector, 0.93f, GunPart.Crane, 0f, 0f, -0.026f)
                .Move(GunPart.Ejector, 0.98f, GunPart.Crane, 0f, 0f, -0.026f)
                .Move(GunPart.Ejector, 1.05f, GunPart.Crane, 0f, 0f, 0f)
                .Move(GunPart.Shell, 0f, Body, -0.16f, -0.36f, -0.1f)
                .Sound(0.32f, "BoltBack", 0.8f)
                .Nudge(0.54f, 0f, -0.2f, 0.3f)
                .Sound(0.88f, "ShellOut")
                .At(0.92f, GunMoment.EjectCases)
                .Nudge(0.92f, 0.3f, 0f, 0f)
                .At(1.15f, GunMoment.TurnToEmpty)
                .At(1.38f, GunMoment.ShowShell);
        }

        // Fişeğin tamburdaki yeri: LoadingAngle'daki yuva
        private static GunClip ShotgunRound()
        {
            HandGrip shell = GunGrips.ShotgunShell;
            const GunPart Shell = GunPart.Shell;
            const float x = 0.0409f;
            const float y = 0.0379f;
            return new GunClip(0.72f)
                .Hold(0f, 0.02f, 0.115f, 0.05f, 9f, 9f, -8f)
                .Hold(0.34f, 0.02f, 0.117f, 0.05f, 10f, 9f, -9f)
                .Hold(0.44f, 0.021f, 0.114f, 0.057f, 8f, 9f, -7f)
                .Hold(0.72f, 0.02f, 0.115f, 0.05f, 9f, 9f, -8f)
                .Left(0f, shell, Shell)
                .Left(0.43f, shell, Shell)
                .Left(0.5f, shell, GunPart.Crane, x - 0.012f, y, -0.05f, 0f, 0f, 0f, true)
                .Left(0.72f, shell, Body, -0.16f, -0.36f, -0.1f)
                .Move(GunPart.Crane, 0f, Gun, CraneX, CraneY, 0f, 0f, 0f, CraneRoll)
                .Move(Shell, 0f, Body, -0.16f, -0.36f, -0.1f)
                .Move(Shell, 0.24f, GunPart.Crane, x - 0.01f, y - 0.01f, -0.085f, 6f, 6f, 0f, true)
                .Move(Shell, 0.32f, GunPart.Crane, x, y, -0.055f, 0f, 0f, 0f, true)
                .Move(Shell, 0.42f, GunPart.Crane, x, y, 0f)
                .Move(Shell, 0.43f, GunPart.Crane, x, y, 0f)
                .Move(Shell, 0.72f, Body, -0.16f, -0.36f, -0.1f)
                .At(0f, GunMoment.ShowShell)
                .At(0f, GunMoment.TurnToEmpty)
                .Sound(0.33f, "ShellIn")
                .At(0.42f, GunMoment.Loaded)
                .At(0.42f, GunMoment.HideShell)
                .Nudge(0.42f, 0f, 0f, 0.15f);
        }

        private static GunClip ShotgunClose()
        {
            HandGrip cylinder = GunGrips.ShotgunCylinder;
            return new GunClip(0.95f)
                .Hold(0f, 0.02f, 0.115f, 0.05f, 9f, 9f, -8f)
                .Hold(0.3f, 0.02f, 0.08f, 0.02f, -4f, 8f, -12f)
                .Hold(0.44f, 0.018f, 0.045f, 0f, -6f, 4f, 2f)
                .Hold(0.9f, 0f, 0f, 0f, 0f, 0f, 0f)
                .Left(0f, GunGrips.ShotgunShell, Body, -0.16f, -0.36f, -0.1f)
                .Left(0.26f, cylinder, GunPart.Crane)
                .Left(0.46f, cylinder, GunPart.Crane)
                .Left(0.8f, GunGrips.ShotgunForearm)
                .Move(GunPart.Crane, 0f, Gun, CraneX, CraneY, 0f, 0f, 0f, CraneRoll)
                .Move(GunPart.Crane, 0.28f, Gun, CraneX, CraneY, 0f, 0f, 0f, CraneRoll)
                .Move(GunPart.Crane, 0.36f, Gun, -0.05f, -0.036f, 0f, 0f, 0f, 6f, true)
                .Move(GunPart.Crane, 0.42f, Gun, 0f, 0f, 0f)
                .At(0f, GunMoment.HideShell)
                .At(0.02f, GunMoment.TurnToLoaded)
                .Sound(0.39f, "BoltForward")
                .Nudge(0.42f, 0f, 0.25f, -0.45f);
        }

        #endregion
    }
}
