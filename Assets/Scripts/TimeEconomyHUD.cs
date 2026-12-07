using UnityEngine;
using UnityEngine.UI;

/// <summary>Presentation-only clock. UI artists can edit the linked prefab and label.</summary>
public class TimeEconomyHUD : MonoBehaviour
{
    [SerializeField] private TimeManager clock;
    [SerializeField] private Text timeLabel;
    [SerializeField] private RectTransform panel;
    [SerializeField] private bool showDay = true;
    [SerializeField] private Button speedButton;
    [SerializeField] private Text speedLabel;
    [SerializeField] private Font techTreeFont;
    [SerializeField, Tooltip("Assign sprites for Tech Tree tiles. Empty slots show a square placeholder.")]
    private TechTreeUI.NodeIcons techTreeIcons = new();
    private TechTreeUI techTree;

    public string DisplayText => clock == null ? "" :
        (showDay ? $"Day {clock.Day}  |  {clock.DisplayTime}" : clock.DisplayTime) +
        (clock.Paused || Time.timeScale == 0f ? "  |  PAUSED" : "");

    private void Awake()
    {
        if (clock == null) clock = FindAnyObjectByType<TimeManager>();
    }

    private void Start()
    {
        if (panel == null || techTreeFont == null) return;
        techTree = panel.gameObject.AddComponent<TechTreeUI>();
        techTree.Initialize(panel, clock, speedButton, techTreeIcons);
    }

    private void OnEnable()
    {
        if (speedButton != null) speedButton.onClick.AddListener(CycleSpeed);
        RefreshDisplay();
    }

    private void OnDisable()
    {
        if (speedButton != null) speedButton.onClick.RemoveListener(CycleSpeed);
    }

    private void CycleSpeed()
    {
        if (clock != null) clock.CycleSpeed();
        RefreshDisplay();
    }

    private void LateUpdate()
    {
        RefreshDisplay();
    }

    private void RefreshDisplay()
    {
        if (timeLabel != null) timeLabel.text = DisplayText;
        if (speedLabel != null) speedLabel.text = clock == null ? "1×" : $"{clock.Speed:0}×";
        if (speedButton != null) speedButton.interactable = clock != null && !clock.FoundingPaused;
    }

    public bool ContainsScreenPoint(Vector2 position) => isActiveAndEnabled && panel != null &&
        (RectTransformUtility.RectangleContainsScreenPoint(panel, position) ||
            (techTree != null && techTree.ContainsScreenPoint(position)));
}
