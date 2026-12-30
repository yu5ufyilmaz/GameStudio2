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

        // Kar98, M1911 ve G18 için ayrı mermi kutusu yok; tüfek ve tabanca mermisi onları da doldurur.
        public static bool IsAmmoFor(GunType ammo, GunType gun)
        {
            return gun == ammo
                || (gun == GunType.Kar98 && ammo == GunType.Rifle)
                || ((gun == GunType.M1911 || gun == GunType.G18) && ammo == GunType.Pistol);
        }

        // Mermiyi taşınan uygun silaha verir, elde olmasa da; yer yoksa kutu yerinde kalır
        void OnTriggerEnter(Collider other)
        {
            if (
                other.TryGetComponent(out PlayerGunSelector playerGunSelector)
                && playerGunSelector.GiveAmmo(Type, AmmoAmount) > 0
            )
                Destroy(gameObject);
        }
    }
}
