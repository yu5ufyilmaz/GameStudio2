using UnityEngine;

// Çatışma efektlerinin malzemeleri ve miktarları. Oyun bunu Resources/Combat/CombatEffects dosyasından okur.
[CreateAssetMenu(menuName = "Combat/Combat Effects", fileName = "CombatEffects")]
public class CombatEffectsSettings : ScriptableObject
{
    [Header("Kan")]
    [Tooltip("Havada uçan damlalar")]
    public Material BloodDrop;

    [Tooltip("Vuruş anındaki ince kan bulutu (4x4 kare)")]
    public Material BloodMist;

    [Tooltip("Duvara ve yere sıçrayan lekeler")]
    public Material[] BloodSplats;

    [Tooltip("Cesedin altında yayılan göl")]
    public Material BloodPool;

    [Header("Bedendeki yaralar")]
    [Tooltip("Mermi deliği")]
    public Material BulletWound;

    [Tooltip("Deliğin çevresinde kumaşa yayılan kan")]
    public Material BloodSoak;

    [Tooltip("Kopan yerin modeli (deri, kas, kemik) ve etrafa saçılan et parçaları")]
    public Material Stump;

    [Header("Yumruk yiyen yüz")]
    public Material FaceBruise;

    [Tooltip("Yarılan deri ve aşağı akan kan; resmin üstü yüzün üstüdür")]
    public Material FaceCut;
    public Material FaceNose;

    [Range(0f, 3f)]
    [Tooltip("Genel kan miktarı. 0 kanı kapatır.")]
    public float BloodAmount = 1f;

    [Min(1)]
    public int MaxBloodStains = 120;

    [Header("Mermi")]
    [Tooltip("Mermi izi")]
    public Material Tracer;

    [Tooltip("Namlu alevi (2x2 kare)")]
    public Material MuzzleFlash;
    public Material Spark;

    [Tooltip("Çarpan merminin kaldırdığı toz (4x4 kare)")]
    public Material Dust;
    public Material Debris;
    public Material BulletHole;

    [Min(1)]
    public int MaxBulletHoles = 80;
}
