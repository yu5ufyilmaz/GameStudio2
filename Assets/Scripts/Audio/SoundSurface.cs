using UnityEngine;

namespace DotGalacticos.Sound
{
    // Malzemenin adından anlaşılmayan yüzeyler için: objeye ekle, neyden yapıldığını seç.
    // Altındaki bütün parçalar için de geçerlidir.
    [AddComponentMenu("Sins/Sound Surface")]
    public class SoundSurface : MonoBehaviour
    {
        [Tooltip("Adım, mermi ve yankı sesi buna göre çıkar")]
        public SurfaceKind Kind = SurfaceKind.Wood;
    }
}
