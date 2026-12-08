using UnityEngine;
using UnityEngine.UI;

public class CurrencyHUD : MonoBehaviour
{
    [SerializeField] private CurrencySystem currency;
    [SerializeField] private Text coinsText;
    [SerializeField] private Font pixelFont;

    [Header("Employment Bar")]
    [SerializeField] private Image employmentFill;
    [SerializeField] private Text employmentText;

    [Header("Occupancy Bar")]
    [SerializeField] private Image occupancyFill;
    [SerializeField] private Text occupancyText;

    private GridPlacementSystem grid;
    private DisasterSystem disasters;
    private Button incidentButton;
    private float nextRefresh;

    private void Start()
    {
        grid = FindAnyObjectByType<GridPlacementSystem>();
        disasters = FindAnyObjectByType<DisasterSystem>();
        CreateIncidentButton();

        if (currency != null)
        {
            currency.BalanceChanged += UpdateCoins;
            UpdateCoins(currency.Balance);
        }
    }

    private void LateUpdate()
    {
        if (incidentButton != null)
        {
            bool show = disasters != null && disasters.CanShowIncident;
            if (incidentButton.gameObject.activeSelf != show)
                incidentButton.gameObject.SetActive(show);
        }
        if (Time.unscaledTime < nextRefresh || grid == null) return;
        nextRefresh = Time.unscaledTime + 0.25f;

        int residents = 0, capacity = 0, workers = 0, employed = 0;
        foreach (var item in grid.GetPlacedObjects())
        {
            var home = item.Object.GetComponent<GridPlaceable>();
            if (home == null || !home.IsApartment) continue;
            residents += home.ResidentsProvided;
            capacity += home.HousingCapacity;
            workers += Mathf.CeilToInt(home.ResidentsProvided * 0.66f);
            foreach (var assignment in ApartmentStatsUI.GetWorkplaces(grid, home))
                employed += assignment.Value;
        }

        float employment = workers > 0 ? (float)employed / workers : 0;
        float occupancy = capacity > 0 ? (float)residents / capacity : 0;

        if (employmentFill != null)
            employmentFill.rectTransform.anchorMax = new Vector2(employment, 1);
        if (occupancyFill != null)
            occupancyFill.rectTransform.anchorMax = new Vector2(occupancy, 1);

        if (employmentText != null)
            employmentText.text = $"Employment: {employed}/{workers} ({employment:P0})";

        if (occupancyText != null)
        {
            int unhoused = GameState.Instance?.UnhousedResidents ?? 0;
            occupancyText.text = unhoused > 0
                ? $"Population: {(long)residents + unhoused:N0} ({residents:N0} housed)"
                : $"Occupancy: {residents}/{capacity} ({occupancy:P0})";
        }
    }

    private void CreateIncidentButton()
    {
        if (disasters == null) return;
        RectTransform bar = occupancyFill != null ? occupancyFill.rectTransform.parent as RectTransform
            : occupancyText != null ? occupancyText.rectTransform.parent as RectTransform : null;
        if (bar == null) return;

        var host = new GameObject("Open Pending Incident", typeof(RectTransform), typeof(Image), typeof(Button));
        var rect = (RectTransform)host.transform;
        rect.SetParent(bar, false);
        rect.anchorMin = rect.anchorMax = Vector2.zero;
        rect.pivot = new Vector2(0, 1);
        rect.anchoredPosition = new Vector2(0, -8);
        rect.sizeDelta = new Vector2(44, 36);

        var background = host.GetComponent<Image>();
        background.color = Color.white;
        incidentButton = host.GetComponent<Button>();
        incidentButton.targetGraphic = background;
        incidentButton.onClick.AddListener(disasters.OpenIncident);

        var label = new GameObject("Label", typeof(RectTransform), typeof(Text)).GetComponent<Text>();
        label.rectTransform.SetParent(rect, false);
        label.rectTransform.anchorMin = Vector2.zero;
        label.rectTransform.anchorMax = Vector2.one;
        label.rectTransform.offsetMin = label.rectTransform.offsetMax = Vector2.zero;
        label.font = Resources.Load<Font>("Expressway") ?? Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        label.fontSize = 28;
        label.alignment = TextAnchor.MiddleCenter;
        label.color = new Color32(24, 117, 57, 255);
        label.text = "!";
        label.raycastTarget = false;
        host.SetActive(false);
    }

    private void UpdateCoins(int balance)
    {
        if (coinsText != null && currency != null)
        {
            coinsText.text = "$" + currency.ExactBalance.ToString("N2");
        }
    }

    private void OnDestroy()
    {
        if (currency != null)
        {
            currency.BalanceChanged -= UpdateCoins;
        }
    }
}
