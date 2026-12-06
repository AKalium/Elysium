using UnityEngine.EventSystems;
using System;
using UnityEngine;
using UnityEngine.UI;
using TMPro;

public class BuildingCardUI : MonoBehaviour,
    IPointerEnterHandler, IPointerExitHandler
{
    private static readonly Color32 CardTextColor = new Color32(64, 43, 31, 255);

    [Header("UI References")]
    [SerializeField] private Image buildingIcon;
    [SerializeField] private Text buildingName;
    [SerializeField] private Text buildingPrice;
    [SerializeField] private Button selectButton;
    [SerializeField] private Font pixelFont;

    private BuildingData buildingData;
    private TimeManager clock;
    private int displayedPollution = int.MinValue;
    [SerializeField] private Image cardBackground;

    [SerializeField] private Color normalColor = Color.white;
    [SerializeField] private Color selectedColor = new Color(0.85f, 0.65f, 0.45f, 1f);

    public void SetSelected(bool selected)
    {
        if (cardBackground != null)
        {
            cardBackground.color = selected ? selectedColor : normalColor;
        }
    }

    public event Action<BuildingData> OnBuildingSelected;

    public void Setup(BuildingData data, int? placementCost = null)
    {
        if (data == null)
        {
            Debug.LogWarning("BuildingCardUI: Missing building data.");
            return;
        }

        buildingData = data;
        foreach (var label in GetComponentsInChildren<Text>(true))
            label.color = CardTextColor;
        foreach (var label in GetComponentsInChildren<TMP_Text>(true))
            label.color = CardTextColor;

        RefreshJobsBadge(data.JobsProvided);
        displayedPollution = int.MinValue;
        RefreshPollutionBadge();

        if (buildingName != null) buildingName.text = data.BuildingName;

        int cost = placementCost ?? data.Price;
        {
            buildingPrice.text = cost < 0 ? "Unavailable" :
                $"${cost:N0}\n<size=12>Upkeep ${data.DailyUpkeep:#,0.#} / day{(data.BuildingId == "factory" ? " after 10 days" : "")}</size>";

            buildingPrice.resizeTextForBestFit = true;
            buildingPrice.resizeTextMinSize = 14;
            buildingPrice.resizeTextMaxSize = 18;
        }

        if (selectButton != null) selectButton.interactable = cost >= 0;

        if (data.BuildingIcon != null && buildingIcon != null)
        {
            buildingIcon.sprite = data.BuildingIcon;
            buildingIcon.preserveAspect = true;
            buildingIcon.enabled = true;
        }
        else if (buildingIcon != null)
        {
            buildingIcon.enabled = false;
        }

        if (buildingPrice != null)
        {
            buildingPrice.text = cost < 0 ? "Unavailable" :
                $"${cost:N0}\n<size=12>Upkeep ${data.DailyUpkeep:#,0.#} / day{(data.BuildingId == "factory" ? " after 10 days" : "")}</size>";
            buildingPrice.resizeTextForBestFit = true;
            buildingPrice.resizeTextMinSize = 14;
            buildingPrice.resizeTextMaxSize = 18;
        }

        
    }

    private void RefreshJobsBadge(int jobs)
    {
        Transform existing = transform.Find("JobsBadge");
        if (existing == null && jobs == 0) return;
        if (existing == null)
        {
            var badge = new GameObject("JobsBadge", typeof(RectTransform), typeof(Image), typeof(LayoutElement));
            badge.transform.SetParent(transform, false);
            badge.GetComponent<LayoutElement>().ignoreLayout = true;
            var rect = badge.GetComponent<RectTransform>();
            rect.anchorMin = rect.anchorMax = new Vector2(0, 1);
            rect.pivot = new Vector2(0, 1);
            rect.anchoredPosition = new Vector2(6, -6);
            rect.sizeDelta = new Vector2(32, 32);
            var background = badge.GetComponent<Image>();
            background.raycastTarget = false;

            var textObject = new GameObject("Count", typeof(RectTransform), typeof(Text));
            textObject.transform.SetParent(rect, false);
            var textRect = textObject.GetComponent<RectTransform>();
            textRect.anchorMin = Vector2.zero;
            textRect.anchorMax = Vector2.one;
            textRect.offsetMin = textRect.offsetMax = Vector2.zero;

            var text = textObject.GetComponent<Text>();
            if (pixelFont != null) text.font = pixelFont;
            else if (buildingName != null && buildingName.font != null) text.font = buildingName.font; // MEOW
            else text.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");

            text.fontSize = 18;
            text.fontStyle = FontStyle.Bold;
            text.alignment = TextAnchor.MiddleCenter;
            text.raycastTarget = false;
            existing = rect;
        }
        existing.gameObject.SetActive(jobs > 0);
        existing.SetAsLastSibling();
        existing.GetComponent<Image>().color = new Color32(24, 46, 62, 255);
        var label = existing.GetComponentInChildren<Text>(true);
        if (label != null)
        {
            label.color = Color.white;
            label.text = jobs.ToString();
        }
    }

    private void LateUpdate() => RefreshPollutionBadge();

    private void RefreshPollutionBadge()
    {
        if (buildingData == null) return;
        if (clock == null) clock = FindAnyObjectByType<TimeManager>();
        var pollution = buildingData.BuildingPrefab != null
            ? buildingData.BuildingPrefab.GetComponent<BuildingPollution>() : null;
        int amount = pollution != null ? pollution.GetPollutionForDay(clock != null ? clock.Day : 1) : 0;
        int removal = pollution != null ? pollution.GetPollutionRemovalForDay() : 0;
        bool removesPollution = pollution != null && pollution.PollutionRemovalPerDay > 0;
        if (removesPollution)
            amount = -removal;
        if (displayedPollution == amount) return;
        displayedPollution = amount;
        Transform existing = transform.Find("PollutionBadge");
        if (existing == null && amount == 0 && !removesPollution) return;
        if (existing == null)
        {
            var badge = new GameObject("PollutionBadge", typeof(RectTransform), typeof(Image), typeof(LayoutElement));
            badge.transform.SetParent(transform, false);
            badge.GetComponent<LayoutElement>().ignoreLayout = true;
            var rect = badge.GetComponent<RectTransform>();
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(1, 1);
            rect.anchoredPosition = new Vector2(-6, -6);
            rect.sizeDelta = new Vector2(32, 32);
            var background = badge.GetComponent<Image>();
            background.color = new Color32(180, 35, 35, 255);
            background.raycastTarget = false;
            var textObject = new GameObject("Count", typeof(RectTransform), typeof(Text));
            textObject.transform.SetParent(rect, false);
            var textRect = textObject.GetComponent<RectTransform>();
            textRect.anchorMin = Vector2.zero;
            textRect.anchorMax = Vector2.one;
            textRect.offsetMin = textRect.offsetMax = Vector2.zero;
            var text = textObject.GetComponent<Text>();
            if (pixelFont != null) text.font = pixelFont;
            else if (buildingName != null && buildingName.font != null) text.font = buildingName.font;
            else text.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");

            text.fontSize = 18;
            text.fontStyle = FontStyle.Bold;
            text.alignment = TextAnchor.MiddleCenter;
            text.raycastTarget = false;
            existing = rect;
        }
        existing.gameObject.SetActive(amount != 0 || removesPollution);
        existing.GetComponent<Image>().color = removesPollution
            ? new Color32(87, 181, 100, 255) : Color.red;
        existing.SetAsLastSibling();
        var label = existing.GetComponentInChildren<Text>(true);
        if (label != null)
        {
            label.color = removesPollution ? Color.black : Color.white;
            label.text = Mathf.Abs(amount).ToString();
        }
    }

    private void OnEnable()
    {
        if (selectButton != null) selectButton.onClick.AddListener(HandleSelection);
    }

    private void OnDisable()
    {
        if (selectButton != null) selectButton.onClick.RemoveListener(HandleSelection);
    }

    public event Action<BuildingCardUI, BuildingData> OnCardHovered;
    public event Action<BuildingCardUI> OnCardUnhovered;

    public void OnPointerEnter(PointerEventData eventData)
    {
        if (buildingData != null)
            OnCardHovered?.Invoke(this, buildingData);
    }

    public void OnPointerExit(PointerEventData eventData)
    {
        OnCardUnhovered?.Invoke(this);
    }

    private void HandleSelection()
    {
        if (buildingData == null)
        {
            Debug.LogWarning("No building assigned to this card.");
            return;
        }

        OnBuildingSelected?.Invoke(buildingData);

        Debug.Log("Selected building: " + buildingData.BuildingName);
    }
}
