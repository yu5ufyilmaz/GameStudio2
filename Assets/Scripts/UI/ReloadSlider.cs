using UnityEngine;
using UnityEngine.UI;

// Eski doldurma çubuğu. Dolumu artık GameHud nişangâhın çevresinde gösteriyor; bu sahnedeki çubuğu kapalı tutar.
public class ReloadSlider : MonoBehaviour
{
    [SerializeField]
    private Slider reloadSlider; // Slider referansı

    private void Start()
    {
        if (reloadSlider != null)
            reloadSlider.gameObject.SetActive(false);
    }
}
