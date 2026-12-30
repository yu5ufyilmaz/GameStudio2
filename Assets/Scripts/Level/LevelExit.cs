using UnityEngine;

// Bölümün çıkışı: oyuncu bu kutuya girince bölüm biter
[RequireComponent(typeof(BoxCollider))]
public class LevelExit : MonoBehaviour
{
    [SerializeField]
    private LevelRunner Level;

    private void OnTriggerEnter(Collider other)
    {
        if (other.CompareTag("Player"))
            Level.Finish();
    }
}
