using UnityEngine;
using UnityEngine.UI;

public class HealthBar : MonoBehaviour
{
    public Slider slider;

    void Start()
    {
        // Eski çubuk kapalı; canı artık GameHud gösteriyor
        GameObject bar = GameObject.Find("HealthBar");
        if (bar != null)
            slider = bar.GetComponent<Slider>();
    }

    public void SetHealth(int health)
    {
        if (slider != null)
            slider.value = health;
    }
}
