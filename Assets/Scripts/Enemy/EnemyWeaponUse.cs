using DotGalacticos.Guns;
using UnityEngine;

// Bir düşmanın elindeki silahı nasıl kullandığı: seri, mesafe, hasar, şarjör. Oyuncunun silah dosyalarındaki
// değerler oyuncu içindir (hızlı, isabetli); düşmanınkiler çatışma okunabilsin diye ayrı tutulur.
public sealed class EnemyWeaponUse
{
    public readonly GunScriptableObject Gun;

    public float Interval = 0.45f; // Seri içindeki atış arası (saniye)
    public int BurstMin = 1;
    public int BurstMax = 3;
    public float RestMin = 0.6f; // Seriler arası (saniye)
    public float RestMax = 1.2f;
    public float AimTime = 0.45f; // Görünce ilk mermiye kadar (saniye)
    public int Pellets = 1;
    public float PelletSpread; // derece
    public float Damage = 10f; // Mermi ya da saçma başına
    public float Error = 2.6f; // Sakin nişanda sapma (derece)
    public float Closest = 4f; // Bu kadar yakına kendisi girmez (metre)
    public float Ideal = 9f;
    public float Farthest = 22f;
    public float ReloadTime = 1.9f;
    public float ShotVolume = 1f;
    public bool WorksBolt; // Her atıştan sonra sürgü çeker

    public int ClipSize { get; private set; }
    public int Clip { get; private set; }
    public int Spare { get; private set; }

    public bool IsOut => Clip <= 0 && Spare <= 0;
    public bool NeedsReload => Clip <= 0 && Spare > 0;
    public bool CanReload => Clip < ClipSize && Spare > 0;

    public EnemyWeaponUse(GunScriptableObject gun)
    {
        Gun = gun;
        int spareClips = 1;
        switch (gun.Type)
        {
            case GunType.Rifle:
                Interval = 0.13f;
                BurstMin = 3;
                BurstMax = 6;
                RestMin = 0.7f;
                RestMax = 1.5f;
                AimTime = 0.5f;
                Damage = 6f;
                Error = 3f;
                Closest = 5f;
                Ideal = 11f;
                Farthest = 28f;
                ReloadTime = 2.4f;
                break;
            case GunType.Shotgun:
                Interval = 0.95f;
                BurstMax = 2;
                RestMin = 0.8f;
                RestMax = 1.4f;
                AimTime = 0.55f;
                Pellets = 8;
                PelletSpread = 3.6f;
                Damage = 5f;
                Error = 2f;
                Closest = 2.4f;
                Ideal = 5f;
                Farthest = 11f;
                ReloadTime = 3f;
                spareClips = 2;
                break;
            case GunType.Kar98:
                Interval = 1.5f;
                BurstMax = 1;
                RestMin = 1.1f;
                RestMax = 1.8f;
                AimTime = 0.9f;
                Damage = 34f;
                Error = 1.1f;
                Closest = 8f;
                Ideal = 17f;
                Farthest = 45f;
                ReloadTime = 2.9f;
                WorksBolt = true;
                spareClips = 2;
                break;
            case GunType.G18:
                Interval = 0.1f;
                BurstMin = 3;
                BurstMax = 5;
                RestMin = 0.7f;
                RestMax = 1.4f;
                Damage = 5f;
                Error = 3.6f;
                Closest = 3f;
                Ideal = 7f;
                Farthest = 18f;
                break;
            case GunType.M1911:
                spareClips = Random.Range(1, 3);
                break;
            default:
                // Sonradan eklenen silah: kendi dosyasındaki hız ve saçma sayısından çıkarılır
                if (gun.ShootConfig != null)
                {
                    Pellets = Mathf.Max(1, Mathf.RoundToInt(gun.ShootConfig.BulletPerShoot));
                    PelletSpread = Pellets > 1 ? 3.6f : 0f;
                    Damage = Pellets > 1 ? 5f : gun.ShootConfig.FireRate < 0.18f ? 6f : 10f;
                    Interval = Mathf.Max(gun.ShootConfig.FireRate * 1.3f, 0.11f);
                    if (Interval < 0.25f)
                    {
                        BurstMin = 3;
                        BurstMax = 6;
                    }
                }
                if (gun.Place == GunPlace.FirstHand)
                    ReloadTime = 2.6f;
                break;
        }
        ClipSize = Mathf.Max(1, gun.AmmoConfig != null ? gun.AmmoConfig.OriginalClipSize : 7);
        Clip = ClipSize;
        Spare = ClipSize * spareClips;
    }

    public void Fired()
    {
        Clip = Mathf.Max(0, Clip - 1);
    }

    public void Reloaded()
    {
        int taken = Mathf.Min(ClipSize - Clip, Spare);
        Clip += taken;
        Spare -= taken;
    }

    // Yerden aldığı silahta kalan mermi
    public void SetAmmo(int clip, int spare)
    {
        Clip = Mathf.Clamp(clip, 0, ClipSize);
        Spare = Mathf.Max(0, spare);
    }
}
