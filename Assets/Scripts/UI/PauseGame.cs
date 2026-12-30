using System.Collections;
using UnityEngine;

// Esc duraklatma menüsünü, Tab günah kartlarını açar. İkisi de oyunu durdurur.
public class PauseGame : MonoBehaviour
{
    public GameObject TutorialImage;

    public GameObject AimImage;
    private PauseMenu pauseMenu;
    private SinsBackdrop sinsBackdrop;
    private SinMenu sinMenu;
    private Animator sinMenuAnimator;
    private bool isPaused = false; // Oyun duraklatma durumu
    private bool isTab = false;

    void Start()
    {
        AimImage = GameObject.Find("AimImage");
        sinMenu = GetComponentInChildren<SinMenu>();
        if (sinMenu != null)
            sinMenuAnimator = sinMenu.GetComponent<Animator>();
        Time.timeScale = 1f;
    }

    void Update()
    {
        // Yükleme sırasında menü açılmasın
        if (LoadingScreen.IsVisible)
            return;

        if (Input.GetKeyDown(KeyCode.Escape))
        {
            if (isTab)
                ResumeGame2();
            else if (!isPaused)
                PauseGameMenu();
            else if (!pauseMenu.GoBack())
                ResumeGame();
        }
        else if (Input.GetKeyDown(KeyCode.Tab) && !isPaused)
        {
            if (isTab)
                ResumeGame2();
            else
                PauseGameMenu2();
        }
    }

    void PauseGameMenu()
    {
        // Video ya da başka bir şey oyunu zaten durdurduysa karışma
        if (Time.timeScale == 0f)
            return;
        isPaused = true;
        Freeze(true);
        if (pauseMenu == null)
            pauseMenu = PauseMenu.Create(ResumeGame);
        pauseMenu.Open();
    }

    public void ResumeGame()
    {
        if (!isPaused)
            return;
        pauseMenu.Close();
        // Menüye yapılan tıklama silahı ateşlemesin
        StartCoroutine(ReleaseNextFrame());
    }

    private IEnumerator ReleaseNextFrame()
    {
        yield return null;
        isPaused = false;
        Freeze(false);
    }

    void ResumeGame2()
    {
        isTab = false;
        Freeze(false);
        sinsBackdrop.Hide();
        if (sinMenuAnimator != null)
            sinMenuAnimator.SetTrigger("Close"); // Kapatma animasyonunu başlat
    }

    public void PauseGameMenu2()
    {
        if (isPaused || isTab || Time.timeScale == 0f)
            return;
        isTab = true;
        if (TutorialImage != null)
            TutorialImage.SetActive(false);
        Freeze(true);
        if (sinsBackdrop == null)
            sinsBackdrop = SinsBackdrop.Create(GetComponent<Canvas>().sortingOrder);
        sinsBackdrop.Show(index => sinMenu != null && sinMenu.HasCard(index));

        if (sinMenu == null)
            return;
        foreach (Animator child in sinMenu.GetComponentsInChildren<Animator>())
            child.SetTrigger("Normal");
        sinMenuAnimator.SetTrigger("Open"); // Açılma animasyonunu başlat
    }

    private void Freeze(bool isFrozen)
    {
        Time.timeScale = isFrozen ? 0f : 1f;
        if (AimImage != null)
            AimImage.SetActive(!isFrozen);
        Cursor.visible = isFrozen;
        Cursor.lockState = isFrozen ? CursorLockMode.Confined : CursorLockMode.Locked;
    }
}
