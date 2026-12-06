using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

public sealed class TechTreeUI : MonoBehaviour
{
    private static readonly Color Ink = new Color32(244, 241, 229, 255);
    private static readonly Color Muted = new Color32(165, 174, 168, 255);
    private static readonly Color Green = new Color32(158, 224, 153, 255);
    private static readonly Color Surface = new Color32(33, 38, 37, 255);
    private static readonly Color Line = new Color32(75, 89, 81, 255);
    private static readonly Color Available = new Color32(47, 70, 55, 255);
    private static TechTreeUI active;
    internal static bool IsOpen => active != null;

    [System.Serializable]
    internal sealed class NodeIcons
    {
        public Sprite factory;
        public Sprite apartment;
        public Sprite mayorsOffice;
        public Sprite basicServices;
        public Sprite filteredFactory;
        public Sprite naturalGasFactory;
        public Sprite greenApartment;
        public Sprite largerApartment;
        public Sprite recyclingCenter;
        public Sprite waterPark;
        public Sprite stoneBridge;
        public Sprite officeUpgrade;
    }

    private Font font;
    private NodeIcons icons;
    private RectTransform launcher;
    private RectTransform dayNightButton;
    private RectTransform fontButton;
    private RectTransform dawnyButton;
    private Text dayNightLabel;
    private Text fontLabel;
    private Text dawnyLabel;
    private RectTransform overlay;
    private TimeManager clock;
    private GridPlacementSystem grid;
    private CurrencySystem wallet;
    private EconomyBudgetUI budget;
    private TutorialUI tutorial;
    private Text requirements;
    private Text upgradeLabel;
    private Button upgradeButton;
    private readonly List<(string Id, string Name, Button Button, Text Label)> unlockNodes = new();
    private GridPlaceable office;
    private bool previousPaused;
    private float previousScale;

    internal void Initialize(RectTransform clockPanel, TimeManager cityClock, NodeIcons nodeIcons)
    {
        var canvas = clockPanel.GetComponentInParent<Canvas>();
        if (canvas == null) return;
        font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        clock = cityClock;
        icons = nodeIcons ?? new NodeIcons();
        grid = FindAnyObjectByType<GridPlacementSystem>();
        wallet = grid != null ? grid.GetComponent<CurrencySystem>() : null;
        budget = FindAnyObjectByType<EconomyBudgetUI>();
        tutorial = FindAnyObjectByType<TutorialUI>();

        launcher = CreateRect("Tech Tree Button", clockPanel, 0, 1, 0, 1);
        launcher.pivot = Vector2.zero;
        launcher.anchoredPosition = new Vector2(0, 8);
        launcher.sizeDelta = new Vector2(46, 46);
        MakeButton(launcher, Available, Open);
        // Draw a tree icon out of UI rectangles so it renders independently of font glyphs.
        Box(launcher, Ink, .42f, .59f, .58f, .75f);
        Box(launcher, Ink, .48f, .43f, .52f, .60f);
        Box(launcher, Ink, .29f, .42f, .71f, .46f);
        Box(launcher, Ink, .23f, .24f, .39f, .40f);
        Box(launcher, Ink, .61f, .24f, .77f, .40f);

        dayNightButton = CreateSettingButton(clockPanel, "Toggle Day/Night", 54, ToggleDayNight);
        dayNightLabel = Label(dayNightButton, "", Ink, 13, 0, 0, 1, 1);
        fontButton = CreateSettingButton(clockPanel, "Toggle Game Font", 108, ToggleFont);
        fontLabel = Label(fontButton, "", Ink, 13, 0, 0, 1, 1);
        dawnyButton = CreateSettingButton(clockPanel, "Toggle Dawny Notifications", 162, ToggleDawny);
        dawnyLabel = Label(dawnyButton, "", Ink, 13, 0, 0, 1, 1);
        RefreshSettings();

        BuildTree((RectTransform)canvas.rootCanvas.transform);
    }

    internal bool ContainsScreenPoint(Vector2 pointer) =>
        ContainsPointer(launcher, pointer) || ContainsPointer(dayNightButton, pointer) ||
        ContainsPointer(fontButton, pointer) || ContainsPointer(dawnyButton, pointer);

    private static bool ContainsPointer(RectTransform rect, Vector2 pointer) =>
        rect != null && rect.gameObject.activeInHierarchy &&
        RectTransformUtility.RectangleContainsScreenPoint(rect, pointer);

    private RectTransform CreateSettingButton(RectTransform panel, string name, int offset, UnityEngine.Events.UnityAction action)
    {
        var rect = CreateRect(name, panel, 0, 1, 0, 1);
        rect.pivot = Vector2.zero;
        rect.anchoredPosition = new Vector2(offset, 8);
        rect.sizeDelta = new Vector2(46, 46);
        MakeButton(rect, Available, action);
        return rect;
    }

    private void ToggleDayNight()
    {
        clock?.ToggleDayNightVisuals();
        RefreshSettings();
    }

    private void ToggleFont()
    {
        GameTypography.Toggle();
        RefreshSettings();
    }

    private void RefreshSettings()
    {
        dayNightLabel.text = clock != null && clock.DayNightEnabled ? "CYCLE\nON" : "DAY\nONLY";
        fontLabel.text = GameTypography.UsesExpressway ? "FONT\nNEW" : "FONT\nCLASSIC";
        dawnyLabel.text = DisasterSystem.DawnyNotificationsEnabled ? "DAWNY\nON" : "DAWNY\nOFF";
    }

    private void ToggleDawny()
    {
        DisasterSystem.ToggleDawnyNotifications();
        RefreshSettings();
    }

    private void BuildTree(RectTransform root)
    {
        overlay = CreateRect("Tech Tree", root, 0, 0, 1, 1);
        overlay.gameObject.AddComponent<Image>().color = new Color32(19, 22, 21, 250);
        var canvas = overlay.gameObject.AddComponent<Canvas>();
        canvas.overrideSorting = true;
        canvas.sortingOrder = 110;
        overlay.gameObject.AddComponent<GraphicRaycaster>();

        Label(overlay, "Tech Tree", Ink, 52, .22f, .86f, .78f, .98f);
        var close = CreateRect("Close Tech Tree", overlay, .93f, .90f, .98f, .97f);
        MakeButton(close, Surface, Close);
        Label(close, "X", Ink, 26, 0, 0, 1, 1);

        Box(overlay, Line, .04f, .79f, .96f, .794f);
        Column("INDUSTRY", .14f);
        Column("HOUSING", .38f);
        Column("CITY HALL", .62f);
        Column("SERVICES", .86f);

        Label(overlay, "LEVEL 1", Green, 20, .035f, .66f, .965f, .71f);
        Node("Factory", icons.factory, .14f, .58f, true);
        Node("Apartment", icons.apartment, .38f, .58f, true);
        Node("Mayor's Office", icons.mayorsOffice, .62f, .58f, true);
        Node("School, Hospital\nPolice, Fire, Park", icons.basicServices, .86f, .58f, true);

        Box(overlay, Green, .045f, .485f, .955f, .489f);
        var divider = CreateRect("Level 2 Requirements", overlay, .28f, .455f, .72f, .52f);
        AddImage(divider, Available);
        Label(divider, $"LEVEL 2   /   {GridPlaceable.OfficeUpgradePopulation} POPULATION   /   ${GridPlaceable.OfficeUpgradeCost:N0}",
            Ink, 24, 0, 0, 1, 1);
        foreach (float x in new[] { .14f, .38f, .62f, .86f })
        {
            Box(overlay, Line, x - .001f, .489f, x + .001f, .535f);
            Box(overlay, Line, x - .001f, .39f, x + .001f, .455f);
        }

        AddUnlockNode("filtered factory", "Filtered Factory", icons.filteredFactory, .14f, .35f);
        Box(overlay, Line, .139f, .282f, .141f, .307f);
        AddUnlockNode("natural gas factory", "Natural Gas Factory", icons.naturalGasFactory, .14f, .24f);
        Box(overlay, Line, .33f, .388f, .43f, .391f);
        Box(overlay, Line, .329f, .37f, .331f, .39f);
        Box(overlay, Line, .429f, .37f, .431f, .39f);
        PlannedHousing("Green\nApartment", icons.greenApartment, .28f);
        PlannedHousing("Larger\nApartment", icons.largerApartment, .38f);
        Label(overlay, "Planned", Muted, 18, .28f, .255f, .48f, .29f);
        AddUnlockNode("recycling_center", "Recycling Center", icons.recyclingCenter, .86f, .35f);
        AddUnlockNode("water_park", "Water Park", icons.waterPark, .86f, .24f);
        AddUnlockNode("stone_bridge", "Stone Bridge", icons.stoneBridge, .86f, .13f);

        var upgrade = CreateRect("Upgrade Mayor's Office", overlay, .52f, .307f, .72f, .393f);
        upgradeButton = MakeButton(upgrade, Available, Upgrade);
        AddNodeIcon(upgrade, icons.officeUpgrade);
        upgradeLabel = Label(upgrade, "Upgrade Mayor's Office", Ink, 22, .32f, 0, .98f, 1);
        requirements = Label(overlay, "", Muted, 19, .50f, .215f, .74f, .305f);
        overlay.gameObject.SetActive(false);
    }

    private void Column(string title, float x) =>
        Label(overlay, title, Ink, 22, x - .11f, .72f, x + .11f, .79f);

    private void PlannedHousing(string name, Sprite icon, float x)
    {
        var rect = CreateRect(name, overlay, x, .29f, x + .095f, .372f);
        AddImage(rect, Surface);
        AddNodeIcon(rect, icon);
        Label(rect, name, Muted, 20, .32f, 0, .98f, 1);
    }

    private void Node(string name, Sprite icon, float x, float y, bool available)
    {
        var rect = CreateRect(name, overlay, x - .10f, y - .042f, x + .10f, y + .042f);
        AddImage(rect, available ? Available : Surface);
        AddNodeIcon(rect, icon);
        Label(rect, name, Ink, 22, .32f, 0, .98f, 1);
    }

    private void AddUnlockNode(string id, string name, Sprite icon, float x, float y)
    {
        var rect = CreateRect(name, overlay, x - .10f, y - .043f, x + .10f, y + .043f);
        var button = MakeButton(rect, Surface, () =>
        {
            grid?.TryUnlockBuilding(id);
            RefreshUpgrade();
        });
        AddNodeIcon(rect, icon);
        Text label = Label(rect, "", Ink, 20, .32f, 0, .98f, 1);
        unlockNodes.Add((id, name, button, label));
    }

    private static void AddNodeIcon(RectTransform node, Sprite sprite)
    {
        var slot = CreateRect("Icon Slot", node, .04f, .12f, .28f, .88f);
        var square = CreateRect("Square Icon", slot, 0, 0, 1, 1);
        var aspect = square.gameObject.AddComponent<AspectRatioFitter>();
        aspect.aspectMode = AspectRatioFitter.AspectMode.FitInParent;
        aspect.aspectRatio = 1;

        var image = AddImage(square, sprite != null ? Color.white : Line);
        image.sprite = sprite;
        image.preserveAspect = true;
        if (sprite != null) return;

        // A geometric placeholder stays visible with either game font.
        Box(square, Green, .20f, .22f, .36f, .48f);
        Box(square, Green, .42f, .22f, .58f, .62f);
        Box(square, Green, .64f, .22f, .80f, .77f);
    }

    private void Open()
    {
        if (IsOpen || clock == null || CityPauseMenu.BlocksGameplayInput || DisasterSystem.IsCutsceneOpen ||
            (budget != null && budget.IsReportOpen) || (tutorial != null && tutorial.IsOpen)) return;

        previousPaused = clock.Paused;
        previousScale = Time.timeScale;
        active = this;
        clock.Paused = true;
        Time.timeScale = 0;

        office = null;
        if (grid != null)
        {
            foreach (var item in grid.GetPlacedObjects())
            {
                var candidate = item.Object.GetComponent<GridPlaceable>();
                if (candidate == null || !candidate.IsMayorsOffice) continue;
                if (office == null || candidate.OfficeLevel > office.OfficeLevel)
                    office = candidate;
            }
        }
        RefreshUpgrade();
        EventSystem.current?.SetSelectedGameObject(null);
        overlay.gameObject.SetActive(true);
    }

    private void Upgrade()
    {
        if (office != null) office.TryUpgradeOffice(wallet);
        RefreshUpgrade();
    }

    private void RefreshUpgrade()
    {
        bool upgraded = office != null && office.OfficeLevel >= 2;
        upgradeLabel.text = upgraded ? "Mayor's Office Level 2" : "Upgrade Mayor's Office";
        upgradeButton.interactable = office != null && office.CanUpgradeOffice(wallet);
        bool canResearch = grid != null && grid.HasOperationalOffice(2);
        bool canAfford = wallet != null && wallet.CanAfford(GridPlacementSystem.TechUnlockCost);
        foreach (var node in unlockNodes)
        {
            bool unlocked = grid != null && grid.IsBuildingUnlocked(node.Id);
            bool meetsPrerequisite = grid != null && grid.MeetsTechPrerequisite(node.Id);
            bool canBuy = canResearch && canAfford && meetsPrerequisite;
            node.Button.targetGraphic.color = unlocked || canBuy ? Available : Surface;
            node.Button.interactable = canBuy && !unlocked;
            string status = unlocked ? "Unlocked" : !meetsPrerequisite ? "Requires Filtered Factory" :
                canResearch ? $"Unlock • ${GridPlacementSystem.TechUnlockCost:N0}" : "Requires Level 2";
            node.Label.text = node.Name + "\n" + status;
        }

        int population = GameState.Instance?.Population ?? 0;
        requirements.text = upgraded ? (canResearch
                ? $"Research funds: ${wallet?.Balance ?? 0:N0}" : "Mayor's Office unavailable") :
            office == null ? "Build a Mayor's Office" :
            !office.IsOperational ? "Mayor's Office unavailable" :
            $"{population}/{GridPlaceable.OfficeUpgradePopulation} population  /  ${wallet?.Balance ?? 0:N0}";
    }

    private void LateUpdate()
    {
        if (active == this && Keyboard.current?.escapeKey.wasPressedThisFrame == true) Close();
    }

    private void Close()
    {
        if (active != this) return;
        active = null;
        overlay.gameObject.SetActive(false);
        if (clock != null) clock.Paused = previousPaused;
        Time.timeScale = previousScale;
        EventSystem.current?.SetSelectedGameObject(null);
    }

    private void OnDisable() => Close();

    private void OnDestroy()
    {
        if (overlay != null) Destroy(overlay.gameObject);
    }

    private static RectTransform CreateRect(string name, RectTransform parent,
        float left, float bottom, float right, float top)
    {
        var rect = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
        rect.SetParent(parent, false);
        rect.anchorMin = new Vector2(left, bottom);
        rect.anchorMax = new Vector2(right, top);
        rect.offsetMin = Vector2.zero;
        rect.offsetMax = Vector2.zero;
        return rect;
    }

    private static Image AddImage(RectTransform rect, Color color)
    {
        var image = rect.gameObject.AddComponent<Image>();
        image.color = color;
        image.raycastTarget = false;
        return image;
    }

    private static void Box(RectTransform parent, Color color, float l, float b, float r, float t) =>
        AddImage(CreateRect("Line", parent, l, b, r, t), color);

    private static Button MakeButton(RectTransform rect, Color color, UnityEngine.Events.UnityAction action)
    {
        var image = AddImage(rect, color);
        image.raycastTarget = true;
        var button = rect.gameObject.AddComponent<Button>();
        button.targetGraphic = image;
        button.onClick.AddListener(action);
        return button;
    }

    private Text Label(RectTransform parent, string value, Color color, int size,
        float l, float b, float r, float t)
    {
        var label = CreateRect("Label", parent, l, b, r, t).gameObject.AddComponent<Text>();
        label.font = font;
        label.text = value;
        label.color = color;
        label.alignment = TextAnchor.MiddleCenter;
        label.fontSize = size;
        label.resizeTextForBestFit = true;
        label.resizeTextMinSize = 10;
        label.resizeTextMaxSize = size;
        label.raycastTarget = false;
        return label;
    }
}
