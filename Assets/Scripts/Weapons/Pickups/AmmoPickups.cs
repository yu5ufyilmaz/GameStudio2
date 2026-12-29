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

        // Kar98 için ayrı mermi kutusu yok, tüfek mermisi onu da doldurur.
        private bool IsAmmoFor(GunType gun)
        {
            return gun == Type || (gun == GunType.Kar98 && Type == GunType.Rifle);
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
