using TMPro;
using UnityEngine;
using UnityEngine.UI;

// Göstergede bir silah yuvası
public struct HudGun
{
    public bool IsOwned;
    public bool IsActive;
    public Sprite Icon;
    public string Name;
    public int Clip;
    public int ClipSize;
    public int Reserve;

    // İkinci tabanca: taşınıyor / elde
    public bool HasLeft;
    public bool IsDual;
    public Sprite LeftIcon;
    public int LeftClip;
    public int LeftClipSize;
}

// Oyun içi göstergenin çizimi. Oyunu tanımaz; değerleri GameHud verir.
// Sol altta can ve öfke mührü, sağ altta iki silah yuvası ve mermi, ortada nişangâh.
public class HudView : MonoBehaviour
{
    private const float Margin = 64f;
    private const float HealthWidth = 400f;
    private const float AmmoWidth = 260f;
    private const int MaxPips = 40;
    private const float CalmAfter = 6f;
    private const float CalmAlpha = 0.55f;
    private const float LowHealth = 0.35f;
    private const float HitTime = 0.22f;
    private const float KillTime = 0.45f;
    private const float DamageTime = 1.4f;

    private class Slot
    {
        public RectTransform Root;
        public Image Icon;

        // Arkadaki ikinci tabanca
        public Image Twin;
        public Image Line;
        public TextMeshProUGUI Key;
        public TextMeshProUGUI Name;
        public float MaxWidth;
        public float Light;
        public HudGun Gun;
    }

    private CanvasGroup all;
    private float allGoal = 1f;

    private CanvasGroup healthGroup;
    private Image healthFill;
    private Image healthTrail;
    private TextMeshProUGUI healthText;
    private Image bloodEdge;
    private float health = 1f;
    private float healthShown = 1f;
    private float trailWait;
    private float flash;
    private float healthCalm;

    private Image sigil;
    private Image sigilFire;
    private Image sigilGlow;
    private float rage;
    private float rageShown;
    private bool isEnraged;

    private CanvasGroup gunGroup;
    private readonly Slot[] slots = new Slot[2];
    private RectTransform ammoRoot;
    private CanvasGroup ammoGroup;
    private TextMeshProUGUI clipText;
    private TextMeshProUGUI leftClipText;
    private Image clipDivider;
    private TextMeshProUGUI reserveText;
    private readonly Image[] pips = new Image[MaxPips];
    private HudGun ammo;
    private bool hasAmmo;
    private float gunCalm;

    private CanvasGroup aimGroup;
    private readonly RectTransform[] ticks = new RectTransform[4];
    private CanvasGroup tickGroup;
    private Image reloadBack;
    private Image reloadFill;
    private KeyText reloadHint;
    private float aimGoal;
    private bool hasTicks;
    private float spread;
    private float spreadGoal;
    private float reload = -1f;

    private CanvasGroup hitGroup;
    private readonly RectTransform[] hitTicks = new RectTransform[4];
    private readonly Image[] hitImages = new Image[4];
    private float hitLeft;
    private float hitLength = HitTime;

    private readonly Image[] damageArcs = new Image[4];
    private readonly float[] damageLeft = new float[4];

    public int DamageArcs => damageArcs.Length;

    public static HudView Create(Transform parent)
    {
        var root = new GameObject("Hud");
        root.transform.SetParent(parent, false);
        var view = root.AddComponent<HudView>();
        view.Build();
        return view;
    }

    #region Değerler

    // Menü, video ya da ölüm sırasında gösterge kaybolur
    public void SetVisible(bool isVisible)
    {
        allGoal = isVisible ? 1f : 0f;
    }

    public void SetHealth(int value, int max)
    {
        float share = max > 0 ? Mathf.Clamp01((float)value / max) : 0f;
        if (Mathf.Approximately(share, health) && healthText.text.Length > 0)
            return;
        if (share < health)
        {
            flash = Mathf.Min(1f, flash + 0.35f + (health - share) * 2f);
            trailWait = 0.45f;
        }
        health = share;
        healthCalm = 0f;
        healthText.text = value.ToString();
    }

    public void SetRage(float share, bool enraged)
    {
        rage = Mathf.Clamp01(share);
        isEnraged = enraged;
    }

    public void SetGun(int index, HudGun gun)
    {
        Slot slot = slots[index];
        HudGun old = slot.Gun;
        if (gun.IsOwned != old.IsOwned || gun.Icon != old.Icon || gun.Name != old.Name || gun.LeftIcon != old.LeftIcon || gun.HasLeft != old.HasLeft)
            DressSlot(slot, gun);
        if (gun.IsOwned != old.IsOwned || gun.IsActive != old.IsActive || gun.Icon != old.Icon || gun.Clip != old.Clip
            || gun.LeftClip != old.LeftClip || gun.IsDual != old.IsDual)
            gunCalm = 0f;
        slot.Gun = gun;
        if (gun.IsActive)
            SetAmmo(gun);
        else if (!slots[0].Gun.IsActive && !slots[1].Gun.IsActive)
            hasAmmo = false;
    }

    // 0-1 doluyor, eksi değer: doldurma yok
    public void SetReload(float share)
    {
        reload = share;
    }

    // Silahla nişangâh, eller boşken sadece nokta
    public void SetCrosshair(bool isVisible, bool isArmed, float spreadPixels)
    {
        aimGoal = isVisible ? 1f : 0f;
        hasTicks = isArmed;
        spreadGoal = spreadPixels;
    }

    // Ateş edince nişangâh bir an açılır
    public void Kick(float pixels)
    {
        spread = Mathf.Min(spread + pixels, Mathf.Max(46f, spreadGoal + pixels));
    }

    public void ShowHit(bool isKill)
    {
        // Öldüren vuruşun işareti, hemen ardından gelen sıradan vuruşla silinmesin
        if (!isKill && hitLeft > HitTime)
            return;
        hitLength = isKill ? KillTime : HitTime;
        hitLeft = hitLength;
        foreach (Image tick in hitImages)
            tick.color = isKill ? UiKit.Ember : UiKit.Bone;
    }

    public void ShowDamage(int index)
    {
        damageLeft[index] = DamageTime;
    }

    // Açı ekranın üstünden saat yönünde derece: 0 ön, 90 sağ
    public void TurnDamage(int index, float angle)
    {
        damageArcs[index].rectTransform.localRotation = Quaternion.Euler(0f, 0f, -angle);
    }

    public bool IsDamageShown(int index)
    {
        return damageLeft[index] > 0f;
    }

    #endregion

    #region Hareket

    public void Tick(float deltaTime)
    {
        all.alpha = Mathf.MoveTowards(all.alpha, allGoal, 6f * deltaTime);
        TendHealth(deltaTime);
        TendRage(deltaTime);
        TendGuns(deltaTime);
        TendAim(deltaTime);
        TendDamage(deltaTime);
    }

    private void TendHealth(float deltaTime)
    {
        healthFill.fillAmount = health;
        trailWait -= deltaTime;
        if (healthShown < health)
            healthShown = health;
        else if (trailWait <= 0f)
            healthShown = Mathf.MoveTowards(healthShown, health, 0.7f * deltaTime);
        healthTrail.fillAmount = healthShown;

        bool isLow = health < LowHealth;
        healthCalm = isLow || rage > 0.3f ? 0f : healthCalm + deltaTime;
        healthGroup.alpha = Mathf.MoveTowards(healthGroup.alpha, healthCalm > CalmAfter ? CalmAlpha : 1f, 2f * deltaTime);
        healthText.color = isLow ? UiKit.Ember : UiKit.Bone;

        flash = Mathf.MoveTowards(flash, 0f, 1.6f * deltaTime);
        // Can azaldıkça kenarlar kanlanır ve kalp gibi atar
        float low = Mathf.InverseLerp(LowHealth, 0.08f, health);
        float beat = Mathf.Pow(Mathf.Abs(Mathf.Sin(Time.time * (2.6f + 1.4f * low))), 6f);
        float edge = Mathf.Max(flash * 0.35f, low * (0.55f + 0.25f * beat));
        bloodEdge.enabled = edge > 0.01f;
        bloodEdge.color = UiKit.Fade(UiKit.DriedBlood, edge);
    }

    // Öfkenin çubuğu yok: mühür kor gibi yanmaya başlar
    private void TendRage(float deltaTime)
    {
        rageShown = Mathf.MoveTowards(rageShown, isEnraged ? 1f : rage * 0.8f, 1.8f * deltaTime);
        float flicker = 0.82f + 0.18f * Mathf.PerlinNoise(Time.time * 7f, 0.3f);
        sigilFire.color = UiKit.Fade(isEnraged ? UiKit.Ember : UiKit.Blood, rageShown * flicker);
        sigilGlow.enabled = rageShown > 0.01f;
        sigilGlow.color = UiKit.Fade(UiKit.Blood, rageShown * rageShown * 0.75f * flicker);
        float beat = isEnraged ? 0.05f * Mathf.Abs(Mathf.Sin(Time.time * 5f)) : 0f;
        sigil.rectTransform.localScale = Vector3.one * (1f + beat);
    }

    private void TendGuns(float deltaTime)
    {
        gunCalm = reload >= 0f ? 0f : gunCalm + deltaTime;
        gunGroup.alpha = Mathf.MoveTowards(gunGroup.alpha, gunCalm > CalmAfter ? CalmAlpha : 1f, 2f * deltaTime);
        ammoGroup.alpha = Mathf.MoveTowards(ammoGroup.alpha, hasAmmo ? 1f : 0f, 8f * deltaTime);
        foreach (Slot slot in slots)
        {
            slot.Light = Mathf.MoveTowards(slot.Light, slot.Gun.IsActive ? 1f : 0f, 7f * deltaTime);
            float alpha = slot.Gun.IsOwned ? Mathf.Lerp(0.38f, 1f, slot.Light) : 0.22f;
            slot.Icon.color = UiKit.Fade(UiKit.Bone, alpha);
            if (slot.Twin != null)
                slot.Twin.color = UiKit.Fade(UiKit.Bone, slot.Gun.IsDual ? alpha * 0.6f : 0.2f);
            slot.Name.color = UiKit.Fade(UiKit.Bone, alpha);
            slot.Key.color = UiKit.Fade(UiKit.Bone, Mathf.Lerp(0.45f, 1f, slot.Light));
            slot.Line.color = slot.Gun.IsOwned
                ? UiKit.Fade(Color.Lerp(UiKit.Bone, UiKit.Ember, slot.Light), Mathf.Lerp(0.2f, 1f, slot.Light))
                : UiKit.Fade(UiKit.Bone, 0.12f);
        }
    }

    private void TendAim(float deltaTime)
    {
        // Nişan alınınca nişangâh hemen kaybolur
        aimGroup.alpha = Mathf.MoveTowards(aimGroup.alpha, aimGoal, (aimGoal > 0f ? 7f : 16f) * deltaTime);
        bool isReloading = reload >= 0f;
        spread = Mathf.Lerp(spread, spreadGoal, 1f - Mathf.Exp(-11f * deltaTime));
        tickGroup.alpha = Mathf.MoveTowards(tickGroup.alpha, hasTicks && !isReloading ? 1f : 0f, 8f * deltaTime);
        for (int i = 0; i < ticks.Length; i++)
            ticks[i].anchoredPosition = Way(i * 90f) * (spread + 6f);

        reloadBack.enabled = isReloading;
        reloadFill.enabled = isReloading;
        reloadFill.fillAmount = Mathf.Clamp01(reload);
        bool isDry = hasAmmo && !isReloading && ammo.Clip == 0 && ammo.LeftClip == 0;
        reloadHint.Show(!isDry ? null : ammo.Reserve > 0 ? "[R] Reload" : "No ammo");

        hitLeft -= deltaTime;
        float hit = Mathf.Clamp01(hitLeft / hitLength);
        hitGroup.alpha = Mathf.Sqrt(hit);
        float reach = hitLength > HitTime ? Mathf.Lerp(20f, 12f, hit) : Mathf.Lerp(15f, 10f, hit);
        for (int i = 0; i < hitTicks.Length; i++)
            hitTicks[i].anchoredPosition = Way(45f + i * 90f) * reach;
    }

    private void TendDamage(float deltaTime)
    {
        for (int i = 0; i < damageArcs.Length; i++)
        {
            damageLeft[i] -= deltaTime;
            float share = Mathf.Clamp01(damageLeft[i] / DamageTime);
            damageArcs[i].enabled = share > 0f;
            damageArcs[i].color = UiKit.Fade(UiKit.Ember, 0.85f * Mathf.Min(1f, share * 2f));
        }
    }

    private static Vector2 Way(float angle)
    {
        float radians = angle * Mathf.Deg2Rad;
        return new Vector2(Mathf.Sin(radians), Mathf.Cos(radians));
    }

    #endregion

    #region Kurulum

    private void Build()
    {
        UiKit.MakeCanvas(gameObject, 2, false);
        all = gameObject.AddComponent<CanvasGroup>();
        all.alpha = 0f;
        all.blocksRaycasts = false;

        bloodEdge = UiKit.Picture(
            UiKit.Stretch(UiKit.Box(transform, "Blood Edge", UiKit.Center, UiKit.Center, Vector2.zero, Vector2.zero)),
            UiKit.Load("blood_edge"),
            Color.clear
        );
        BuildHealth();
        BuildGuns();
        BuildAim();
    }

    private void BuildHealth()
    {
        Vector2 corner = Vector2.zero;
        RectTransform root = UiKit.Box(transform, "Health", corner, corner, new Vector2(Margin, Margin - 12f), new Vector2(540f, 100f));
        healthGroup = root.gameObject.AddComponent<CanvasGroup>();
        Shadow(root, new Vector2(230f, 40f), new Vector2(900f, 330f));

        Vector2 sigilSpot = new Vector2(48f, 50f);
        sigilGlow = UiKit.Picture(UiKit.Box(root, "Glow", corner, UiKit.Center, sigilSpot, new Vector2(230f, 230f)), UiKit.Load("soft_spot"), Color.clear);
        sigil = UiKit.Picture(
            UiKit.Box(root, "Sigil", corner, UiKit.Center, sigilSpot, new Vector2(92f, 92f)), UiKit.Load("sin_wrath"), UiKit.Fade(UiKit.Bone, 0.5f));
        sigilFire = UiKit.Picture(
            UiKit.Stretch(UiKit.Box(sigil.rectTransform, "Fire", UiKit.Center, UiKit.Center, Vector2.zero, Vector2.zero)), UiKit.Load("sin_wrath"), Color.clear);

        var middle = new Vector2(0f, 0.5f);
        var barSpot = new Vector2(116f, 24f);
        var barSize = new Vector2(HealthWidth, 26f);
        Sprite brush = UiKit.Load("brush_bar");
        UiKit.Picture(UiKit.Box(root, "Back", corner, middle, barSpot + new Vector2(-4f, 0f), barSize + new Vector2(10f, 8f)), brush, new Color(0f, 0f, 0f, 0.7f));
        healthTrail = UiKit.Bar(UiKit.Box(root, "Trail", corner, middle, barSpot, barSize), brush, UiKit.Fade(UiKit.Bone, 0.75f));
        healthFill = UiKit.Bar(UiKit.Box(root, "Fill", corner, middle, barSpot, barSize), brush, UiKit.Blood);
        healthText = UiKit.Text(
            UiKit.Box(root, "Value", corner, middle, new Vector2(118f, 66f), new Vector2(160f, 50f)),
            UiKit.BodyFont, 50f, UiKit.Bone, TextAlignmentOptions.Left);
        healthText.text = string.Empty;
    }

    private void BuildGuns()
    {
        var corner = new Vector2(1f, 0f);
        RectTransform root = UiKit.Box(transform, "Guns", corner, corner, new Vector2(-Margin, Margin - 12f), new Vector2(420f, 200f));
        gunGroup = root.gameObject.AddComponent<CanvasGroup>();
        Shadow(root, new Vector2(-150f, 70f), new Vector2(900f, 460f));

        slots[0] = BuildSlot(root, "1", -146f, 190f);
        slots[1] = BuildSlot(root, "2", 0f, 116f);

        ammoRoot = UiKit.Box(root, "Ammo", corner, corner, Vector2.zero, new Vector2(AmmoWidth, 110f));
        ammoGroup = ammoRoot.gameObject.AddComponent<CanvasGroup>();
        ammoGroup.alpha = 0f;
        var right = new Vector2(1f, 0.5f);
        reserveText = UiKit.Text(
            UiKit.Box(ammoRoot, "Reserve", corner, right, new Vector2(0f, 48f), new Vector2(76f, 50f)),
            UiKit.BodyFont, 40f, UiKit.Ash, TextAlignmentOptions.Right);
        clipText = UiKit.Text(
            UiKit.Box(ammoRoot, "Clip", corner, right, new Vector2(-88f, 58f), new Vector2(160f, 90f)),
            UiKit.BodyFont, 88f, UiKit.Bone, TextAlignmentOptions.Right);
        leftClipText = UiKit.Text(
            UiKit.Box(ammoRoot, "Left Clip", corner, right, new Vector2(-196f, 58f), new Vector2(110f, 90f)),
            UiKit.BodyFont, 88f, UiKit.Bone, TextAlignmentOptions.Right);
        clipDivider = UiKit.Picture(
            UiKit.Box(ammoRoot, "Divider", corner, right, new Vector2(-181f, 58f), new Vector2(3f, 44f)), null, UiKit.Fade(UiKit.Bone, 0.3f));
        leftClipText.enabled = clipDivider.enabled = false;
        for (int i = 0; i < pips.Length; i++)
        {
            pips[i] = UiKit.Picture(UiKit.Box(ammoRoot, "Pip", corner, corner, Vector2.zero, new Vector2(4f, 12f)), null, UiKit.Bone);
            pips[i].enabled = false;
        }
    }

    // Eldeki silahın altı kırmızı çizilir, öteki soluk durur
    private static Slot BuildSlot(RectTransform root, string key, float right, float width)
    {
        var corner = new Vector2(1f, 0f);
        var slot = new Slot { MaxWidth = width - 30f };
        slot.Root = UiKit.Box(root, "Slot " + key, corner, corner, new Vector2(right, 128f), new Vector2(width, 62f));
        slot.Twin = UiKit.Picture(UiKit.Box(slot.Root, "Twin", corner, corner, new Vector2(-9f, 24f), Vector2.zero), null, UiKit.Bone);
        slot.Twin.preserveAspect = true;
        slot.Twin.enabled = false;
        slot.Icon = UiKit.Picture(UiKit.Box(slot.Root, "Icon", corner, corner, new Vector2(0f, 12f), Vector2.zero), null, UiKit.Bone);
        slot.Icon.preserveAspect = true;
        slot.Icon.enabled = false;
        slot.Name = UiKit.Text(
            UiKit.Box(slot.Root, "Name", corner, corner, new Vector2(0f, 12f), new Vector2(slot.MaxWidth, 40f)),
            UiKit.BodyFont, 30f, UiKit.Bone, TextAlignmentOptions.Right);
        slot.Key = UiKit.Text(
            UiKit.Box(slot.Root, "Key", Vector2.zero, Vector2.zero, new Vector2(0f, 8f), new Vector2(20f, 30f)),
            UiKit.BodyFont, 26f, UiKit.Bone, TextAlignmentOptions.Left);
        slot.Key.text = key;
        slot.Line = UiKit.Picture(UiKit.Box(slot.Root, "Line", corner, corner, Vector2.zero, new Vector2(width, 3f)), null, UiKit.Bone);
        return slot;
    }

    private static void DressSlot(Slot slot, HudGun gun)
    {
        bool hasIcon = gun.IsOwned && gun.Icon != null;
        slot.Icon.enabled = hasIcon;
        slot.Name.text = gun.IsOwned && !hasIcon ? gun.Name : string.Empty;
        slot.Twin.enabled = gun.HasLeft && gun.LeftIcon != null;
        if (slot.Twin.enabled)
            Dress(slot.Twin, gun.LeftIcon, slot.MaxWidth);
        if (hasIcon)
            Dress(slot.Icon, gun.Icon, slot.MaxWidth);
    }

    private static void Dress(Image image, Sprite icon, float maxWidth)
    {
        image.sprite = icon;
        Vector2 size = icon.rect.size;
        image.rectTransform.sizeDelta = size * Mathf.Min(maxWidth / size.x, 42f / size.y);
    }

    private void SetAmmo(HudGun gun)
    {
        if (hasAmmo && gun.Clip == ammo.Clip && gun.Reserve == ammo.Reserve && gun.ClipSize == ammo.ClipSize
            && gun.IsDual == ammo.IsDual && gun.LeftClip == ammo.LeftClip && gun.LeftClipSize == ammo.LeftClipSize)
            return;
        hasAmmo = true;
        ammo = gun;
        clipText.text = gun.Clip.ToString();
        reserveText.text = gun.Reserve.ToString();
        clipText.color = ClipColor(gun.Clip, gun.ClipSize);
        leftClipText.enabled = clipDivider.enabled = gun.IsDual;
        leftClipText.text = gun.LeftClip.ToString();
        leftClipText.color = ClipColor(gun.LeftClip, gun.LeftClipSize);
        reserveText.color = gun.Reserve == 0 ? UiKit.Ember : UiKit.Ash;

        // Şarjördeki her mermi bir çentik
        // İki tabancada sağ yarı sağdakinin, sol yarı soldakinin
        int most = gun.IsDual ? MaxPips / 2 : MaxPips;
        float room = gun.IsDual ? AmmoWidth * 0.5f - 8f : AmmoWidth;
        int used = ShowPips(0, gun.Clip, Mathf.Clamp(gun.ClipSize, 0, most), 0f, room);
        if (gun.IsDual)
            used = ShowPips(used, gun.LeftClip, Mathf.Clamp(gun.LeftClipSize, 0, most), -AmmoWidth * 0.5f - 8f, room);
        for (int i = used; i < pips.Length; i++)
            pips[i].enabled = false;
    }

    private static Color ClipColor(int clip, int size) => clip <= Mathf.Max(1, size / 4) ? UiKit.Ember : UiKit.Bone;

    // first: ilk çentiğin sırası. Kullanılan çentiklerin sonunu döndürür.
    private int ShowPips(int first, int clip, int count, float right, float room)
    {
        float step = count > 0 ? Mathf.Min(16f, room / count) : 0f;
        float width = Mathf.Max(2f, step - 3f);
        for (int i = 0; i < count; i++)
        {
            Image pip = pips[first + i];
            pip.enabled = true;
            pip.rectTransform.sizeDelta = new Vector2(width, 12f);
            pip.rectTransform.anchoredPosition = new Vector2(right - i * step, 0f);
            pip.color = UiKit.Fade(UiKit.Bone, i < clip ? 0.95f : 0.18f);
        }
        return first + count;
    }

    private void BuildAim()
    {
        for (int i = 0; i < damageArcs.Length; i++)
        {
            damageArcs[i] = UiKit.Picture(
                UiKit.Box(transform, "Damage Arc", UiKit.Center, UiKit.Center, Vector2.zero, new Vector2(520f, 520f)), UiKit.Load("damage_arc"), Color.clear);
            damageArcs[i].enabled = false;
        }

        RectTransform root = UiKit.Box(transform, "Crosshair", UiKit.Center, UiKit.Center, Vector2.zero, new Vector2(100f, 100f));
        aimGroup = root.gameObject.AddComponent<CanvasGroup>();
        aimGroup.alpha = 0f;
        Dot(root, 8f, new Color(0f, 0f, 0f, 0.55f));
        Dot(root, 5f, UiKit.Bone);

        RectTransform tickRoot = UiKit.Box(root, "Ticks", UiKit.Center, UiKit.Center, Vector2.zero, Vector2.zero);
        tickGroup = tickRoot.gameObject.AddComponent<CanvasGroup>();
        for (int i = 0; i < ticks.Length; i++)
            ticks[i] = Mark(tickRoot, i * 90f, 10f, out _);

        var ringSize = new Vector2(58f, 58f);
        reloadBack = UiKit.Picture(UiKit.Box(root, "Reload Back", UiKit.Center, UiKit.Center, Vector2.zero, ringSize), UiKit.Load("ring"), new Color(0f, 0f, 0f, 0.5f));
        reloadFill = UiKit.Picture(UiKit.Box(root, "Reload", UiKit.Center, UiKit.Center, Vector2.zero, ringSize), UiKit.Load("ring"), UiKit.Bone);
        reloadFill.type = Image.Type.Filled;
        reloadFill.fillMethod = Image.FillMethod.Radial360;
        reloadFill.fillOrigin = (int)Image.Origin360.Top;
        reloadHint = KeyText.Create(transform, "Reload Hint", UiKit.Center, new Vector2(0f, -88f), 34f, true);

        RectTransform hitRoot = UiKit.Box(transform, "Hit", UiKit.Center, UiKit.Center, Vector2.zero, Vector2.zero);
        hitGroup = hitRoot.gameObject.AddComponent<CanvasGroup>();
        hitGroup.alpha = 0f;
        for (int i = 0; i < hitTicks.Length; i++)
            hitTicks[i] = Mark(hitRoot, 45f + i * 90f, 13f, out hitImages[i]);
    }

    private static void Dot(RectTransform root, float size, Color color)
    {
        UiKit.Picture(UiKit.Box(root, "Dot", UiKit.Center, UiKit.Center, Vector2.zero, new Vector2(size, size)), UiKit.Load("dot"), color);
    }

    // Merkezden dışa bakan, koyu kenarlı kısa çizgi
    private static RectTransform Mark(RectTransform root, float angle, float length, out Image line)
    {
        RectTransform rect = UiKit.Box(root, "Tick", UiKit.Center, new Vector2(0.5f, 0f), Vector2.zero, new Vector2(2.5f, length));
        rect.localRotation = Quaternion.Euler(0f, 0f, -angle);
        UiKit.Picture(UiKit.Box(rect, "Edge", UiKit.Center, UiKit.Center, Vector2.zero, new Vector2(5f, length + 2.5f)), null, new Color(0f, 0f, 0f, 0.5f));
        line = UiKit.Picture(UiKit.Box(rect, "Line", UiKit.Center, UiKit.Center, Vector2.zero, new Vector2(2.5f, length)), null, UiKit.Bone);
        return rect;
    }

    private static void Shadow(RectTransform root, Vector2 position, Vector2 size)
    {
        var corner = new Vector2(position.x < 0f ? 1f : 0f, 0f);
        UiKit.Picture(UiKit.Box(root, "Shadow", corner, UiKit.Center, position, size), UiKit.Load("soft_spot"), new Color(0f, 0f, 0f, 0.6f));
    }

    #endregion
}
