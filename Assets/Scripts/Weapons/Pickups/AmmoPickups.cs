using UnityEngine;

namespace DotGalacticos.Guns.Demo
{
    [RequireComponent(typeof(Collider))]
    public class AmmoPickups : MonoBehaviour
    {
        public GunType Type;
        public int AmmoAmount = 5;
        public Vector3 SpinDirection = Vector3.up;

        void Update()
        {
            transform.Rotate(SpinDirection);
        }

        private bool IsAmmoFor(GunType gun)
        {
            return IsAmmoFor(Type, gun);
        }

        // Kar98 ve M1911 için ayrı mermi kutusu yok; tüfek ve tabanca mermisi onları da doldurur.
        public static bool IsAmmoFor(GunType ammo, GunType gun)
        {
            return gun == ammo
                || (gun == GunType.Kar98 && ammo == GunType.Rifle)
                || (gun == GunType.M1911 && ammo == GunType.Pistol);
        }

        void OnTriggerEnter(Collider other)
        {
            if (
                other.TryGetComponent(out PlayerGunSelector playerGunSelector)
                && IsAmmoFor(playerGunSelector.ActiveGun.Type)
            )
            {
                playerGunSelector.ActiveGun.AmmoConfig.AddAmmo(AmmoAmount);
                Destroy(gameObject);
            }
        }
    }
}
