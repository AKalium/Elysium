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
        public Sprite officeLevelThree;
        public Sprite recyclingFactory;
        public Sprite hybridFactory;
        public Sprite recyclingApartments;
        public Sprite beachResort;
        public Sprite resourceRecoveryCenter;
        public Sprite officeLevelFour;
        public Sprite biomassFactory;
        public Sprite circularApartments;
        public Sprite landReclamation;
    }

    private Font font;
    private NodeIcons icons;
    private RectTransform launcher;
    private RectTransform effectsLauncher;
    private RectTransform effectsPanel;
    private Text effectsLabel;
    private Text effectsBody;
    private ScrollRect effectsScroll;
    private DisasterSystem disasters;
    private float nextEffectsRefresh;
    private Button reclamationButton;
    private Text reclamationStatus;
    private Color reclamationButtonColor;
    private RectTransform overlay;
    private RectTransform treeContent;
    private ScrollRect treeScroll;
    private const float TileHalfHeight = .043f;
    private TimeManager clock;
    private GridPlacementSystem grid;
    private CurrencySystem wallet;
    private EconomyBudgetUI budget;
    private TutorialUI tutorial;
    private Text requirements;
    private Text upgradeLabel;
    private Button upgradeButton;
    private Button levelThreeButton;
    private Text levelThreeLabel;
    private Button levelFourButton;
    private Text levelFourLabel;
    private readonly List<(string Id, string Name, Button Button, Text Label)> unlockNodes = new();
    private GridPlaceable office;
    private bool previousPaused;
    private float previousScale;

    internal void Initialize(RectTransform clockPanel, TimeManager cityClock, Button style, NodeIcons nodeIcons)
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
        disasters = FindAnyObjectByType<DisasterSystem>();

        launcher = CreateRect("Tech Tree Button", clockPanel, 0, 1, 0, 1);
        launcher.pivot = Vector2.zero;
        launcher.anchoredPosition = new Vector2(0, 8);
        launcher.sizeDelta = new Vector2(126, 46);
        var button = MakeButton(launcher, style.image.color, Open);
        button.image.sprite = style.image.sprite;
        button.image.type = style.image.type;
        button.colors = style.colors;
        var sample = style.GetComponentInChildren<Text>();
        var label = Label(launcher, "Tech Tree", sample.color, 22, .04f, .02f, .96f, .98f);
        label.font = Resources.Load<Font>("ElysiumFonts/PixelifySans-VariableFont_wght") ?? font;

        var reclamation = CreateRect("Land Reclamation Button", clockPanel, 0, 1, 0, 1);
        reclamation.pivot = Vector2.zero;
        reclamation.anchoredPosition = new Vector2(134, 8);
        reclamation.sizeDelta = new Vector2(46, 46);
        reclamationButton = MakeButton(reclamation, style.image.color, () => grid?.ToggleReclamationMode());
        reclamationButtonColor = style.image.color;
        Box(reclamation, new Color32(47, 103, 131, 255), .16f, .16f, .84f, .84f);
        var sand = new Color32(235, 200, 127, 255);
        Box(reclamation, sand, .16f, .16f, .62f, .37f);
        Box(reclamation, sand, .16f, .37f, .45f, .58f);
        Box(reclamation, Ink, .62f, .57f, .69f, .78f);
        Box(reclamation, Ink, .55f, .64f, .76f, .71f);
        reclamation.gameObject.SetActive(false);

        var status = CreateRect("Land Reclamation Status", clockPanel, 0, 1, 0, 1);
        status.pivot = Vector2.zero;
        status.anchoredPosition = new Vector2(134, 60);
        status.sizeDelta = new Vector2(330, 56);
        AddImage(status, Surface);
        reclamationStatus = Label(status, "", Ink, 18, .03f, 0, .97f, 1);
        reclamationStatus.font = label.font;
        status.gameObject.SetActive(false);

        BuildCityEffects(clockPanel, style, sample.color);
        BuildTree((RectTransform)canvas.rootCanvas.transform);
    }

    internal bool ContainsScreenPoint(Vector2 pointer) =>
        (launcher != null && RectTransformUtility.RectangleContainsScreenPoint(launcher, pointer)) ||
        (effectsLauncher != null && RectTransformUtility.RectangleContainsScreenPoint(effectsLauncher, pointer)) ||
        (effectsPanel != null && effectsPanel.gameObject.activeInHierarchy &&
         RectTransformUtility.RectangleContainsScreenPoint(effectsPanel, pointer)) ||
        (reclamationButton != null && reclamationButton.gameObject.activeInHierarchy &&
         RectTransformUtility.RectangleContainsScreenPoint((RectTransform)reclamationButton.transform, pointer)) ||
        (reclamationStatus != null && reclamationStatus.gameObject.activeInHierarchy &&
         RectTransformUtility.RectangleContainsScreenPoint((RectTransform)reclamationStatus.transform.parent, pointer));

    private void BuildCityEffects(RectTransform clockPanel, Button style, Color textColor)
    {
        effectsLauncher = CreateRect("City Effects Button", clockPanel, 0, 1, 0, 1);
        effectsLauncher.pivot = Vector2.zero;
        effectsLauncher.anchoredPosition = new Vector2(0, 60);
        effectsLauncher.sizeDelta = new Vector2(126, 46);
        var button = MakeButton(effectsLauncher, style.image.color, ToggleCityEffects);
        button.image.sprite = style.image.sprite;
        button.image.type = style.image.type;
        button.colors = style.colors;
        effectsLabel = Label(effectsLauncher, "City Effects", textColor, 20, .04f, .02f, .96f, .98f);

        effectsPanel = CreateRect("City Effects", clockPanel, 0, 1, 0, 1);
        effectsPanel.pivot = Vector2.zero;
        effectsPanel.anchoredPosition = new Vector2(0, 112);
        effectsPanel.sizeDelta = new Vector2(420, 250);
        AddImage(effectsPanel, Surface);
        var viewport = CreateRect("Effects Viewport", effectsPanel, .04f, .05f, .96f, .95f);
        AddImage(viewport, Color.clear).raycastTarget = true;
        viewport.gameObject.AddComponent<RectMask2D>();

        var body = CreateRect("Effects Text", viewport, 0, 1, 1, 1);
        body.pivot = new Vector2(.5f, 1);
        effectsBody = body.gameObject.AddComponent<Text>();
        effectsBody.font = font;
        effectsBody.fontSize = 18;
        effectsBody.color = Ink;
        effectsBody.alignment = TextAnchor.UpperLeft;
        effectsBody.verticalOverflow = VerticalWrapMode.Overflow;
        effectsBody.raycastTarget = false;

        effectsScroll = effectsPanel.gameObject.AddComponent<ScrollRect>();
        effectsScroll.viewport = viewport;
        effectsScroll.content = body;
        effectsScroll.horizontal = false;
        effectsScroll.movementType = ScrollRect.MovementType.Clamped;
        effectsScroll.scrollSensitivity = 28;
        effectsPanel.gameObject.SetActive(false);
    }

    private bool CityEffectsBlocked => CityPauseMenu.BlocksGameplayInput || DisasterSystem.IsCutsceneOpen ||
        (budget != null && budget.IsReportOpen) || (tutorial != null && tutorial.IsOpen);

    private void ToggleCityEffects()
    {
        if (CityEffectsBlocked) return;
        bool show = !effectsPanel.gameObject.activeSelf;
        effectsPanel.gameObject.SetActive(show);
        if (!show) return;
        RefreshCityEffects();
        effectsScroll.verticalNormalizedPosition = 1;
    }

    private void RefreshCityEffects()
    {
        bool recurring = false;
        string description = disasters != null ? disasters.DescribeCityEffects(out recurring)
            : "No active citywide effects or recurring events.";
        effectsLabel.text = recurring ? "City Effects !" : "City Effects";
        if (!effectsPanel.gameObject.activeSelf) return;
        effectsBody.text = description;
        effectsBody.rectTransform.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, effectsBody.preferredHeight);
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

        var viewport = CreateRect("Tech Tree Viewport", overlay, .025f, .035f, .96f, .85f);
        viewport.gameObject.AddComponent<Image>().color = Color.clear;
        viewport.gameObject.AddComponent<RectMask2D>();
        var scrollContent = CreateRect("Scrollable Tech Tree", viewport, 0, -.81f, 1, 1);
        scrollContent.pivot = new Vector2(.5f, 1);
        treeContent = CreateRect("Tech Tree Content", scrollContent, 0, .30f, 1, 1);
        treeScroll = viewport.gameObject.AddComponent<ScrollRect>();
        treeScroll.viewport = viewport;
        treeScroll.content = scrollContent;
        treeScroll.horizontal = false;
        treeScroll.movementType = ScrollRect.MovementType.Clamped;
        treeScroll.scrollSensitivity = 35;

        var track = CreateRect("Tech Tree Scrollbar", overlay, .965f, .035f, .984f, .85f);
        AddImage(track, Surface).raycastTarget = true;
        var slideArea = CreateRect("Sliding Area", track, .18f, 0, .82f, 1);
        var handle = CreateRect("Handle", slideArea, 0, 0, 1, 1);
        var scrollbar = track.gameObject.AddComponent<Scrollbar>();
        scrollbar.handleRect = handle;
        scrollbar.targetGraphic = AddImage(handle, Line);
        scrollbar.direction = Scrollbar.Direction.BottomToTop;
        treeScroll.verticalScrollbar = scrollbar;

        Column("INDUSTRY", .14f);
        Column("HOUSING", .38f);
        Column("CITY HALL", .62f);
        Column("SERVICES", .86f);
        Box(treeContent, Line, .045f, .90f, .955f, .904f);

        Label(treeContent, "LEVEL 1", Green, 20, .035f, .838f, .965f, .887f);
        Node("Factory", icons.factory, .14f, .78f, true);
        Node("Apartment", icons.apartment, .38f, .78f, true);
        Node("Mayor's Office", icons.mayorsOffice, .62f, .78f, true);
        Node("School, Hospital\nPolice, Fire, Park", icons.basicServices, .86f, .78f, true);

        AddTierDivider($"LEVEL 2   /   {GridPlaceable.OfficeUpgradePopulation} POPULATION   /   ${GridPlaceable.OfficeUpgradeCost:N0}", .655f);
        foreach (float x in new[] { .14f, .38f, .62f, .86f })
        {
            Box(treeContent, Line, x - .001f, .681f, x + .001f, .737f);
            Box(treeContent, Line, x - .001f, x == .38f ? .605f : .583f, x + .001f, .629f);
        }

        AddUnlockNode("filtered factory", "Filtered Factory", icons.filteredFactory, .14f, .54f);
        Box(treeContent, Line, .139f, .473f, .141f, .497f);
        AddUnlockNode("natural gas factory", "Natural Gas Factory", icons.naturalGasFactory, .14f, .43f);
        Box(treeContent, Line, .33f, .604f, .43f, .607f);
        Box(treeContent, Line, .329f, .583f, .331f, .605f);
        Box(treeContent, Line, .429f, .583f, .431f, .605f);
        AddUnlockNode("green_apartment", "Green Apartment",
            icons.greenApartment ?? Resources.Load<BuildingData>("GreenApartment")?.BuildingIcon, .33f, .54f, .0475f);
        AddUnlockNode("larger_apartment", "Enlarged Apartment",
            icons.largerApartment ?? Resources.Load<BuildingData>("LargerApartment")?.BuildingIcon, .43f, .54f, .0475f);
        AddUnlockNode("recycling_center", "Recycling Center", icons.recyclingCenter, .86f, .54f);
        AddUnlockNode("water_park", "Water Park", icons.waterPark, .86f, .43f);
        AddUnlockNode("stone_bridge", "Stone Bridge", icons.stoneBridge, .86f, .32f);

        var upgrade = CreateTile("Upgrade Mayor's Office", .62f, .54f);
        upgradeButton = MakeButton(upgrade, Available, () => Upgrade(2));
        AddNodeIcon(upgrade, icons.officeUpgrade);
        upgradeLabel = Label(upgrade, "Upgrade Mayor's Office", Ink, 22, .32f, 0, .98f, 1);

        Box(treeContent, Line, .139f, .148f, .141f, .387f);
        Box(treeContent, Line, .329f, .403f, .331f, .497f);
        Box(treeContent, Line, .429f, .403f, .431f, .497f);
        Box(treeContent, Line, .33f, .402f, .43f, .405f);
        Box(treeContent, Line, .379f, .148f, .381f, .404f);
        Box(treeContent, Line, .619f, .49f, .621f, .497f);
        Box(treeContent, Line, .619f, .148f, .621f, .405f);
        requirements = Label(treeContent, "", Muted, 19, .50f, .405f, .74f, .49f);

        AddTierDivider($"LEVEL 3   /   {GridPlaceable.OfficeLevelThreePopulation} POPULATION   /   ${GridPlaceable.OfficeLevelThreeCost:N0}", .215f);
        AddUnlockNode("recycling factory", "Recycling Factory",
            icons.recyclingFactory ?? Resources.Load<BuildingData>("RecyclingFactory")?.BuildingIcon, .14f, .105f);
        Box(treeContent, Line, .139f, .038f, .141f, .062f);
        AddUnlockNode("hybrid factory", "Hybrid Factory",
            icons.hybridFactory ?? Resources.Load<BuildingData>("HybridFactory")?.BuildingIcon, .14f, -.005f);
        AddUnlockNode("recycling_apartments", "Recycling Apartments",
            icons.recyclingApartments ?? Resources.Load<BuildingData>("RecyclingApartments")?.BuildingIcon, .38f, .105f);
        AddUnlockNode("beach_resort", "Beach Resort",
            icons.beachResort ?? Resources.Load<BuildingData>("BeachResort")?.BuildingIcon, .86f, .105f);
        AddUnlockNode("resource_recovery_center", "Resource Recovery Center",
            icons.resourceRecoveryCenter ?? Resources.Load<BuildingData>("ResourceRecoveryCenter")?.BuildingIcon, .86f, -.005f);
        var levelThreeUpgrade = CreateTile("Upgrade Mayor's Office to Level 3", .62f, .105f);
        levelThreeButton = MakeButton(levelThreeUpgrade, Available, () => Upgrade(3));
        AddNodeIcon(levelThreeUpgrade, icons.officeLevelThree ?? Resources.Load<Sprite>("MayorsOfficeLevel3"));
        levelThreeLabel = Label(levelThreeUpgrade, "Upgrade to Level 3", Ink, 22, .32f, 0, .98f, 1);

        Box(treeContent, Line, .139f, -.197f, .141f, -.048f);
        Box(treeContent, Line, .379f, -.197f, .381f, .062f);
        Box(treeContent, Line, .619f, -.197f, .621f, .062f);
        Box(treeContent, Line, .859f, -.197f, .861f, -.048f);
        AddTierDivider($"LEVEL 4   /   {GridPlaceable.OfficeLevelFourPopulation} POPULATION   /   ${GridPlaceable.OfficeLevelFourCost:N0}", -.13f);
        AddUnlockNode("biomass_factory", "Biomass Factory",
            icons.biomassFactory ?? Resources.Load<BuildingData>("BiomassFactory")?.BuildingIcon, .14f, -.24f);
        AddUnlockNode("hybrid_energy_apartments", "Hybrid Energy Apartments",
            Resources.Load<BuildingData>("HybridEnergyApartments")?.BuildingIcon, .38f, -.24f);
        AddUnlockNode("land_reclamation", "Land Reclamation", icons.landReclamation, .86f, -.24f);
        AddUnlockNode("supermarket", "Supermarket", Resources.Load<BuildingData>("Supermarket")?.BuildingIcon, .86f, -.35f);
        var levelFourUpgrade = CreateTile("Upgrade Mayor's Office to Level 4", .62f, -.24f);
        levelFourButton = MakeButton(levelFourUpgrade, Available, () => Upgrade(4));
        AddNodeIcon(levelFourUpgrade, icons.officeLevelFour ?? GridPlaceable.LoadOfficeSprite(4));
        levelFourLabel = Label(levelFourUpgrade, "Upgrade to Level 4", Ink, 22, .32f, 0, .98f, 1);
        overlay.gameObject.SetActive(false);
    }

    private void AddTierDivider(string title, float y)
    {
        Box(treeContent, Green, .045f, y - .002f, .955f, y + .002f);
        var divider = CreateRect(title, treeContent, .28f, y - .026f, .72f, y + .026f);
        AddImage(divider, Available);
        Label(divider, title, Ink, 24, 0, 0, 1, 1);
    }

    private void Column(string title, float x) =>
        Label(treeContent, title, Ink, 22, x - .11f, .907f, x + .11f, .981f);

    private RectTransform CreateTile(string name, float x, float y, float halfWidth = .10f) =>
        CreateRect(name, treeContent, x - halfWidth, y - TileHalfHeight, x + halfWidth, y + TileHalfHeight);

    private void Node(string name, Sprite icon, float x, float y, bool available)
    {
        var rect = CreateTile(name, x, y);
        AddImage(rect, available ? Available : Surface);
        AddNodeIcon(rect, icon);
        Label(rect, name, Ink, 22, .32f, 0, .98f, 1);
    }

    private void AddUnlockNode(string id, string name, Sprite icon, float x, float y, float halfWidth = .10f)
    {
        var rect = CreateTile(name, x, y, halfWidth);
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
        Canvas.ForceUpdateCanvases();
        treeScroll.verticalNormalizedPosition = 1;
    }

    private void Upgrade(int level)
    {
        if (office != null && office.OfficeLevel == level - 1) office.TryUpgradeOffice(wallet);
        RefreshUpgrade();
    }

    private void RefreshUpgrade()
    {
        bool upgraded = office != null && office.OfficeLevel >= 2;
        upgradeLabel.text = upgraded ? "Mayor's Office Level 2" : "Upgrade Mayor's Office";
        upgradeButton.interactable = office != null && office.OfficeLevel == 1 && office.CanUpgradeOffice(wallet);
        bool levelThreeReached = office != null && office.OfficeLevel >= 3;
        levelThreeLabel.text = levelThreeReached ? "Mayor's Office Level 3" :
            upgraded ? "Upgrade to Level 3" : "Requires Level 2";
        levelThreeButton.interactable = upgraded && !levelThreeReached && office.CanUpgradeOffice(wallet);
        bool levelFourReached = office != null && office.OfficeLevel >= 4;
        levelFourLabel.text = levelFourReached ? "Mayor's Office Level 4" :
            levelThreeReached ? "Upgrade to Level 4" : "Requires Level 3";
        levelFourButton.interactable = levelThreeReached && !levelFourReached && office.CanUpgradeOffice(wallet);
        int researchOfficeLevel = grid == null ? 0 : grid.HasOperationalOffice(4) ? 4 :
            grid.HasOperationalOffice(3) ? 3 : grid.HasOperationalOffice(2) ? 2 : 0;
        foreach (var node in unlockNodes)
        {
            int officeLevel = GridPlacementSystem.RequiredResearchOfficeLevel(node.Id);
            int cost = GridPlacementSystem.ResearchCost(node.Id);
            bool hasOffice = researchOfficeLevel >= officeLevel;
            bool unlocked = grid != null && grid.IsBuildingUnlocked(node.Id);
            bool meetsPrerequisite = grid != null && grid.MeetsTechPrerequisite(node.Id);
            bool canBuy = hasOffice && wallet != null && wallet.CanAfford(cost) && meetsPrerequisite;
            node.Button.targetGraphic.color = unlocked || canBuy ? Available : Surface;
            node.Button.interactable = canBuy && !unlocked;
            string status = unlocked ? "Unlocked" : !hasOffice ? $"Requires Level {officeLevel}" :
                !meetsPrerequisite ? node.Id switch
                {
                    "recycling factory" => "Requires Natural Gas Factory",
                    "hybrid factory" => "Requires Recycling Factory",
                    "recycling_apartments" => "Requires Green and Enlarged Apartments",
                    "hybrid_energy_apartments" => "Requires Recycling Apartments",
                    "resource_recovery_center" => "Requires Recycling Center",
                    _ => "Requires Filtered Factory"
                } :
                $"Unlock • ${cost:N0}";
            node.Label.text = node.Name + "\n" + status;
        }

        int population = GameState.Instance?.Population ?? 0;
        requirements.text = office == null ? "Build a Mayor's Office" :
            !office.IsOperational ? "Mayor's Office unavailable" :
            levelFourReached ? $"Research funds: ${wallet?.Balance ?? 0:N0}" :
            $"{population}/{office.NextOfficeUpgradePopulation} population  /  ${wallet?.Balance ?? 0:N0}";
    }

    private void LateUpdate()
    {
        if (active == this && Keyboard.current?.escapeKey.wasPressedThisFrame == true) Close();
        if (effectsPanel != null)
        {
            if (effectsPanel.gameObject.activeSelf &&
                (CityEffectsBlocked || Keyboard.current?.escapeKey.wasPressedThisFrame == true))
                effectsPanel.gameObject.SetActive(false);
            if (Time.unscaledTime >= nextEffectsRefresh)
            {
                nextEffectsRefresh = Time.unscaledTime + .5f;
                RefreshCityEffects();
            }
        }
        if (reclamationButton == null || grid == null) return;
        reclamationButton.gameObject.SetActive(grid.IsBuildingUnlocked("land_reclamation"));
        reclamationButton.image.color = grid.IsReclaiming ? Green : reclamationButtonColor;
        reclamationStatus.transform.parent.gameObject.SetActive(grid.IsReclaiming);
        if (grid.IsReclaiming)
        {
            string details = grid.ReclamationError ?? "Select an adjacent sea tile";
            reclamationStatus.text = $"${GridPlacementSystem.ReclamationTileCost:N0} per tile · " +
                $"{grid.ReclamationTilesRemaining}/{GridPlacementSystem.DailyReclamationLimit} left today\n{details}";
        }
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

    private void OnDisable()
    {
        Close();
        if (effectsPanel != null) effectsPanel.gameObject.SetActive(false);
    }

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
