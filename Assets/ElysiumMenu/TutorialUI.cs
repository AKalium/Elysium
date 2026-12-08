using UnityEngine;
using UnityEngine.UI;

public class TutorialUI : MonoBehaviour
{
    public GameObject tutorialPanel;

    [SerializeField] private AudioClip _Clip;

    [SerializeField] private Texture2D dawnyPortrait;

    private TimeManager clock;
    private GridPlacementSystem grid;
    private Text checklist;
    private GameObject card;
    private int lastMapVersion = -1;

    internal void BeginFounding(TimeManager cityClock, GridPlacementSystem placement)
    {
        clock = cityClock;
        grid = placement;
        clock.BeginFoundingPause();
        if (!IsOpen) ShowFoundingTip();
    }

    private void LateUpdate()
    {
        if (clock == null || !clock.FoundingPaused || IsOpen || CityPauseMenu.BlocksGameplayInput ||
            lastMapVersion == grid.MapVersion) return;
        lastMapVersion = grid.MapVersion;
        bool office = false, apartment = false, market = false;
        foreach (var item in grid.GetPlacedObjects())
        {
            switch (item.Object.GetComponent<GridPlaceable>()?.Definition?.BuildingId)
            {
                case "city_hall": office = true; break;
                case "apartment": apartment = true; break;
                case "market": market = true; break;
            }
        }
        if (office && apartment && market)
        {
            FinishFounding();
            return;
        }
        string Count(bool placed) => placed ? "1/1" : "0/1";
        checklist.text = $"Mayor's Office  {Count(office)}     Apartment  {Count(apartment)}     Market  {Count(market)}";
    }

    internal bool IsOpen => tutorialPanel != null && tutorialPanel.activeInHierarchy;

    public void CloseTutorial()
    {
        if (!IsOpen) return;
        tutorialPanel.SetActive(false);
        if (clock != null && clock.FoundingPaused)
            ShowFoundingTip();

        if (_Clip == null) return;

        if (!TryGetComponent<AudioSource>(out var speaker))
        {
            speaker = gameObject.AddComponent<AudioSource>();
            speaker.playOnAwake = false;
        }

        speaker.PlayOneShot(_Clip);
    }

    internal void SkipTutorial() => tutorialPanel.SetActive(false);

    internal bool SkipNewPlayerGuide()
    {
        if (!IsOpen && (clock == null || !clock.FoundingPaused)) return false;
        if (IsOpen) SkipTutorial();
        if (clock != null && clock.FoundingPaused) FinishFounding();
        return true;
    }

    private void FinishFounding()
    {
        clock.FinishFoundingPause();
        Destroy(card);
    }

    private void ShowFoundingTip()
    {
        card = new GameObject("Dawny founding tip", typeof(RectTransform), typeof(Image), typeof(Shadow));
        var rect = (RectTransform)card.transform;
        rect.SetParent(tutorialPanel.transform.parent, false);
        rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(.5f, 1);
        rect.anchoredPosition = new Vector2(0, -96);
        rect.sizeDelta = new Vector2(760, 176);
        card.GetComponent<Image>().color = new Color32(248, 232, 196, 255);

        var head = new GameObject("Dawny portrait", typeof(RectTransform), typeof(RawImage)).GetComponent<RawImage>();
        head.rectTransform.SetParent(rect, false);
        head.rectTransform.anchorMin = head.rectTransform.anchorMax = new Vector2(0, .5f);
        head.rectTransform.anchoredPosition = new Vector2(72, 0);
        head.rectTransform.sizeDelta = new Vector2(120, 125);
        head.gameObject.SetActive(DisasterSystem.DawnyNotificationsEnabled);
        head.texture = dawnyPortrait;
        head.uvRect = new Rect(.145f, .625f, .245f, .305f);
        head.raycastTarget = false;

        var classicFont = Resources.Load<Font>("ElysiumFonts/PixelifySans-VariableFont_wght")
            ?? Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");

        Text AddText(string value, int size, Vector2 position, Vector2 dimensions)
        {
            var text = new GameObject("Label", typeof(RectTransform), typeof(Text)).GetComponent<Text>();
            text.rectTransform.SetParent(rect, false);
            text.rectTransform.anchorMin = text.rectTransform.anchorMax = text.rectTransform.pivot = Vector2.up;
            text.rectTransform.anchoredPosition = position;
            text.rectTransform.sizeDelta = dimensions;
            text.font = classicFont;
            text.fontSize = size;
            text.resizeTextForBestFit = true;
            text.resizeTextMinSize = 16;
            text.resizeTextMaxSize = size;
            text.color = new Color32(58, 44, 32, 255);
            text.text = value;
            text.raycastTarget = false;
            return text;
        }

        float left = DisasterSystem.DawnyNotificationsEnabled ? 145 : 20;
        float width = 740 - left;
        string heading = DisasterSystem.DawnyNotificationsEnabled ? "Dawny" : "Found your city";
        AddText(heading, 28, new Vector2(left, -10), new Vector2(width, 38)).fontStyle = FontStyle.Bold;
        AddText("Extend the road if you need room. Start with the free Mayor's Office. Time will resume when all three buildings are in place.", 24,
            new Vector2(left, -51), new Vector2(width, 90));
        checklist = AddText("", 22, new Vector2(left, -139), new Vector2(width, 34));
    }
}
