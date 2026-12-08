using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.EventSystems;

[RequireComponent(typeof(ApartmentStatsUI))]
public class GridPlacementSystem : MonoBehaviour {
    internal const int TechUnlockCost = 250;
    private const int AdvancedTechUnlockCost = 500;
    private static readonly string[] TierFourProjects = { "biomass_factory", "hybrid_energy_apartments", "land_reclamation", "supermarket" };
    internal const int ApartmentUpgradeCost = 50;
    internal enum ApartmentUpgrade { Enlarge, Green, Recycling, HybridEnergy }
    private readonly HashSet<string> unlockedBuildings = new(System.StringComparer.Ordinal);
    [SerializeField] private DailyEconomy economy;
    private TimeEconomyHUD timeHUD;
    private EconomyBudgetUI budgetUI;
    [SerializeField] private Camera targetCamera;
    [SerializeField] private PerlinNoiseMap terrain;
    internal const int ReclamationTileCost = 300;
    internal const int DailyReclamationLimit = 5;
    private TimeManager reclamationClock;
    private int reclamationDay;
    private int reclaimedTilesToday;
    internal bool IsReclaiming { get; private set; }
    internal string ReclamationError { get; private set; }
    private int CurrentCityDay => reclamationClock != null ? reclamationClock.Day : 1;
    internal int ReclamationTilesRemaining =>
        reclamationDay == CurrentCityDay ? DailyReclamationLimit - reclaimedTilesToday : DailyReclamationLimit;
    [SerializeField, Min(0.01f)] private float cellSize = 1f;
    [SerializeField, Min(1)] private int gridWidth = 100;
    [SerializeField, Min(1)] private int gridHeight = 100;
    [SerializeField] private Vector2 gridOrigin = new Vector2(-48f, -48f);
    [SerializeField] private GameObject[] placeablePrefabs = new GameObject[0];
    [SerializeField] private CurrencySystem currency;
    internal CurrencySystem Wallet => currency;
    internal GridPlaceable BuildingAt(Vector2Int cell) =>
        cellOwners.TryGetValue(cell, out var owner) && owner != null ? owner.GetComponent<GridPlaceable>() : null;
    [SerializeField] private BuildingStoreUI storeUI;
    [SerializeField] private Color gridColor = new Color(0.1f, 0.1f, 0.1f, 0.3f);
    [SerializeField] private Color validPlacementColor = new Color(0.2f, 1f, 0.2f, 0.9f);
    [SerializeField] private Color invalidPlacementColor = new Color(1f, 0.2f, 0.2f, 0.9f);

    private readonly Dictionary<Vector2Int, GameObject> cellOwners = new();
    private readonly Dictionary<GameObject, List<Vector2Int>> objectCells = new();
    private readonly Dictionary<GameObject, int> paidCosts = new();
    private static readonly Vector2Int[] NeighborDirections =
        { Vector2Int.left, Vector2Int.right, Vector2Int.up, Vector2Int.down };
    private Mesh previewMesh;
    private Mesh gridMesh;
    private Material previewMaterial;
    private Material gridMaterial;
    private MeshRenderer previewRenderer;
    private GameObject ghostPreview;
private SpriteRenderer ghostRenderer;
private int ghostPrefabIndex = -1;

[SerializeField] private Color validGhostColor =
    new Color(0.4f, 1f, 0.4f, 0.5f);

[SerializeField] private Color invalidGhostColor =
    new Color(1f, 0.3f, 0.3f, 0.5f);
    private int selectedPrefabIndex = -1;
    public bool HasBuildingSelection => selectedPrefabIndex >= 0;
    private readonly HashSet<GameObject> pausePurchases = new();
    public void EndPauseRefunds() => pausePurchases.Clear();
    private void LateUpdate()
    {
        if (Time.timeScale > 0f) pausePurchases.Clear();
    }
    private int DemolitionRefund(GameObject building, int cost) =>
        building.GetComponent<DisasterDamage>()?.IsRuinedFactory == true ? cost / 5 :
        Time.timeScale == 0f && pausePurchases.Contains(building)
            ? cost : currency.CalculateDemolitionRefund(cost);

    private int freeRoadsUsed;
    private int foundingApartmentsUsed;
    internal const int HousingDiscount = 25;
    internal const int HousingCrisisDays = 5;
    internal int HousingShortageDays { get; set; }
    internal int ApartmentDiscounts { get; private set; }

    internal void ReportHousingSubsidy(bool awarded)
    {
        if (awarded)
        {
            ApartmentDiscounts++;
            storeUI?.RefreshPrices();
        }
        storeUI?.ShowMessage(awarded
            ? $"Housing subsidy approved. Save ${HousingDiscount} on your next apartment."
            : "No apartment discount was awarded.");
    }
    public int FreeRoadsRemaining => Mathf.Max(0, 10 - freeRoadsUsed);
    private Vector2Int hoveredCell;
    private Vector2Int hoveredFootprint = Vector2Int.one;
    private bool hasHoveredCell;
    private bool hoveredCellIsValid;
    private bool roadStrokeActive;
    private Vector2Int lastRoadCell;
    private readonly HashSet<Vector2Int> roadStrokeVisited = new();
    private bool demolitionStrokeActive;
    private Vector2Int lastDemolitionCell;
    private readonly HashSet<Vector2Int> demolitionStrokeVisited = new();
    private readonly HashSet<Vector2Int> connectedRoads = new();
    private bool roadNetworkDirty = true;
    private bool restoredMap;
    private RoadNetworkVisuals roadVisuals;
    public int MapVersion { get; private set; }
    public float CellSize => cellSize;
    public Rect WorldBounds => new Rect(gridOrigin, new Vector2(gridWidth, gridHeight) * cellSize);
    public Camera PlacementCamera => targetCamera;
    public bool HasMapHover => hasHoveredCell;
    public Vector2Int HoveredCell => hoveredCell;
    public Vector2Int ToCityCoordinates(Vector2Int cell) => cell - CentralRoadCell;
    public Vector2Int FromCityCoordinates(Vector2Int coordinates) => coordinates + CentralRoadCell;

    //AUDIO
    private AudioSource _Speaker;
    [SerializeField] private AudioClip _Clip;

    public Vector2Int GetBuildingCoordinates(GameObject building)
    {
        return objectCells.TryGetValue(building, out var cells) && cells.Count > 0
            ? ToCityCoordinates(cells[0]) : ToCityCoordinates(WorldToCell(building.transform.position));
    }

    private bool cityFounded;
    private Vector2Int? startingRoadCell;
    public Vector2Int CentralRoadCell => startingRoadCell ?? new Vector2Int(gridWidth / 2, gridHeight / 2);

    private Vector2Int FindStartingRoadCell()
    {
        var center = new Vector2Int(gridWidth / 2, gridHeight / 2);
        if (!IsWaterCell(center)) return center;

        var closest = center;
        int closestDistance = int.MaxValue;
        for (int x = 0; x < gridWidth; x++)
        for (int y = 0; y < gridHeight; y++)
        {
            int distance = Mathf.Abs(x - center.x) + Mathf.Abs(y - center.y);
            if (distance >= closestDistance) continue;
            var candidate = new Vector2Int(x, y);
            if (IsWaterCell(candidate)) continue;
            closest = candidate;
            closestDistance = distance;
        }
        return closest;
    }

    private void Start()
    {
        if (restoredMap || CitySaveSlots.PendingLoad != null || IsRoadAt(CentralRoadCell)) return;
        var stoneBridgePrefab = Resources.Load<BuildingData>("StoneBridge")?.BuildingPrefab;
        foreach (var prefab in placeablePrefabs)
        {
            if (prefab == null || prefab.name != "road") continue;
            if (!TryPlaceInternal(prefab, CentralRoadCell, true, out _))
                Debug.LogError("Could not create the starting central road.", this);
            for (int i = 1; i < 75; i++)
            {
                var tile = new Vector2Int(i,0);
                tile += CentralRoadCell;
                var startingPrefab = IsWaterCell(tile) ? stoneBridgePrefab : prefab;
                TryPlaceInternal(startingPrefab, tile, true, out _);
            }
            return;
        }
        Debug.LogError("GridPlacementSystem needs a road prefab for the starting central road.", this);
    }

    private void OnEnable() { if (roadVisuals != null) roadVisuals.enabled = true; }
    private void OnDisable()
    {
        ResetStrokes();
        if (roadVisuals != null) roadVisuals.enabled = false;
    }
    private void OnApplicationFocus(bool focused) { if (!focused) ResetStrokes(); }

    private void ResetStrokes() { ResetRoadStroke(); ResetDemolitionStroke(); }

    private void Awake() 
    {
        if (terrain == null) terrain = FindAnyObjectByType<PerlinNoiseMap>();
        reclamationClock = FindAnyObjectByType<TimeManager>();
        var bridge = Resources.Load<BuildingData>("Bridge");
        if (bridge != null) RegisterBuilding(bridge);
        var stoneBridge = Resources.Load<BuildingData>("StoneBridge");
        if (stoneBridge != null) RegisterBuilding(stoneBridge);
        var waterPark = Resources.Load<BuildingData>("WaterPark");
        if (waterPark != null) RegisterBuilding(waterPark);
        var solarFactory = Resources.Load<BuildingData>("SolarFactory");
        if (solarFactory != null) RegisterBuilding(solarFactory);
        var filteredFactory = Resources.Load<BuildingData>("FilteredFactory");
        if (filteredFactory != null) RegisterBuilding(filteredFactory);
        var naturalGasFactory = Resources.Load<BuildingData>("NaturalGasFactory");
        if (naturalGasFactory != null) RegisterBuilding(naturalGasFactory);
        var recyclingFactory = Resources.Load<BuildingData>("RecyclingFactory");
        if (recyclingFactory != null) RegisterBuilding(recyclingFactory);
        var hybridFactory = Resources.Load<BuildingData>("HybridFactory");
        if (hybridFactory != null) RegisterBuilding(hybridFactory);
        var biomassFactory = Resources.Load<BuildingData>("BiomassFactory");
        if (biomassFactory != null) RegisterBuilding(biomassFactory);
        var supermarket = Resources.Load<BuildingData>("Supermarket");
        if (supermarket != null) RegisterBuilding(supermarket);
        var largerApartment = Resources.Load<BuildingData>("LargerApartment");
        if (largerApartment != null) RegisterBuilding(largerApartment);
        var greenApartment = Resources.Load<BuildingData>("GreenApartment");
        if (greenApartment != null) RegisterBuilding(greenApartment);
        var greenLargerApartment = Resources.Load<BuildingData>("GreenLargerApartment");
        if (greenLargerApartment != null) RegisterBuilding(greenLargerApartment);
        var recyclingApartments = Resources.Load<BuildingData>("RecyclingApartments");
        if (recyclingApartments != null) RegisterBuilding(recyclingApartments);
        var hybridEnergyApartments = Resources.Load<BuildingData>("HybridEnergyApartments");
        if (hybridEnergyApartments != null) RegisterBuilding(hybridEnergyApartments);
        var beachResort = Resources.Load<BuildingData>("BeachResort");
        if (beachResort != null) RegisterBuilding(beachResort);
        var recoveryCenter = Resources.Load<BuildingData>("ResourceRecoveryCenter");
        if (recoveryCenter != null) RegisterBuilding(recoveryCenter);
        startingRoadCell = FindStartingRoadCell();

        //initialize audio
        _Speaker = GetComponent<AudioSource>();

        if(_Speaker == null)
            Debug.Log("Jinkies");
        else
            _Speaker.clip = _Clip;
        
        //rest of the code
        if (GetComponent<ApartmentStatsUI>() == null) gameObject.AddComponent<ApartmentStatsUI>();
        if (economy == null) economy = FindAnyObjectByType<DailyEconomy>();
        timeHUD = FindAnyObjectByType<TimeEconomyHUD>();
        budgetUI = FindAnyObjectByType<EconomyBudgetUI>();
        if (currency == null) currency = GetComponent<CurrencySystem>();
        if (currency == null) currency = FindAnyObjectByType<CurrencySystem>();
        if (currency == null) currency = gameObject.AddComponent<CurrencySystem>();
        if (targetCamera == null)
        {
            targetCamera = Camera.main;
        }

        if (targetCamera == null)
        {
            Debug.LogError("GridPlacementSystem needs a camera, but no camera was assigned or tagged MainCamera.", this);
            enabled = false;
            return;
        }

        CreateGridVisual();
        CreatePlacementPreview();
        CreateGhostPreview();
    }

    private void Update()
{
    if (DisasterSystem.IsCutsceneOpen || CityPauseMenu.BlocksGameplayInput)
    {
        hasHoveredCell = false;
        if (IsReclaiming) UpdatePlacementPreview();
        ResetStrokes();
        return;
    }
    if (IsReclaiming)
    {
        UpdateReclamation();
        return;
    }
    UpdateSelection();
    UpdateHoveredCell();
    GetComponent<ApartmentStatsUI>().ProcessSelectionInput();
    UpdatePlacementPreview();
    UpdateGhostPreview();
    HandlePlacementInput();
    HandleDeletionInput();
}

    internal void ToggleReclamationMode()
    {
        if (!IsReclaiming && !IsBuildingUnlocked("land_reclamation")) return;
        IsReclaiming = !IsReclaiming;
        ReclamationError = null;
        if (IsReclaiming) storeUI?.CloseStore();
        SelectPlaceable(-1);
        GetComponent<ApartmentStatsUI>().ClearSelection();
        hasHoveredCell = false;
        UpdatePlacementPreview();
        UpdateGhostPreview();
    }

    private void UpdateReclamation()
    {
        var mouse = Mouse.current;
        if (Keyboard.current?.escapeKey.wasPressedThisFrame == true ||
            mouse?.rightButton.wasPressedThisFrame == true)
        {
            ToggleReclamationMode();
            return;
        }

        UpdateHoveredCell();
        if (hasHoveredCell && mouse.leftButton.wasPressedThisFrame)
        {
            ReclamationError = ReclamationFailure(hoveredCell);
            if (ReclamationError == null && currency.TrySpend(ReclamationTileCost))
            {
                terrain.ReclaimAt(CellToWorld(hoveredCell));
                if (reclamationDay != CurrentCityDay) reclaimedTilesToday = 0;
                reclamationDay = CurrentCityDay;
                reclaimedTilesToday++;
                MapVersion++;
                RebuildGridVisual();
                hoveredCellIsValid = false;
            }
        }
        UpdatePlacementPreview();
    }

    private string ReclamationFailure(Vector2Int cell)
    {
        if (terrain == null || !FitsGrid(cell, Vector2Int.one) || cellOwners.ContainsKey(cell) ||
            !terrain.CanReclaimAt(CellToWorld(cell)))
            return "Choose an empty sea tile.";
        if (ReclamationTilesRemaining <= 0) return "Daily limit reached.";
        if (!currency.CanAfford(ReclamationTileCost)) return $"You need ${ReclamationTileCost:N0}.";
        foreach (var direction in NeighborDirections)
        {
            var neighbor = cell + direction;
            if (FitsGrid(neighbor, Vector2Int.one) &&
                (terrain.IsLandAt(CellToWorld(neighbor)) ||
                 (cellOwners.TryGetValue(neighbor, out var owner) &&
                  owner.GetComponent<GridPlaceable>().IsBridge)))
                return null;
        }
        return "Choose a tile next to land or a bridge.";
    }

    private void OnDestroy() 
    {
        if (previewMesh != null)
        {
            Destroy(previewMesh);
        }

        if (gridMesh != null)
        {
            Destroy(gridMesh);
        }

        if (previewMaterial != null)
        {
            Destroy(previewMaterial);
        }

        if (gridMaterial != null)
        {
            Destroy(gridMaterial);
        }
    }

    public Vector2Int WorldToCell(Vector2 worldPosition) 
    {
        return new Vector2Int(
            Mathf.FloorToInt((worldPosition.x - gridOrigin.x) / cellSize),
            Mathf.FloorToInt((worldPosition.y - gridOrigin.y) / cellSize));
    }

    public Vector3 CellToWorld(Vector2Int cell) 
    {
        return new Vector3(
            gridOrigin.x + (cell.x + 0.5f) * cellSize,
            gridOrigin.y + (cell.y + 0.5f) * cellSize,
            0f);
    }

    public bool TryPlace(GameObject prefab, Vector2Int cell, out GameObject placedObject) 
        => TryPlaceInternal(prefab, cell, false, out placedObject);

    private bool TryPlaceInternal(GameObject prefab, Vector2Int cell, bool startingRoad, out GameObject placedObject)
    {
        placedObject = null;
        if (prefab == null || (IsReclaiming && !startingRoad))
        {
            return false;
        }

        var definition = prefab.GetComponent<GridPlaceable>()?.Definition;
        if (!startingRoad && definition != null && !IsBuildingUnlocked(definition.BuildingId))
        {
            storeUI?.ShowMessage("Unlock " + definition.BuildingName + " in the Tech Tree first.");
            return false;
        }
        if (!startingRoad && !HasRequiredMayorsOffice(definition))
        {
            if (storeUI != null) storeUI.ShowMessage(OfficeRequirementMessage(definition));
            return false;
        }

        if (HasReachedBuildingLimit(prefab))
    {
    if (storeUI != null)
    {
        storeUI.ShowMessage("This building has reached its placement limit!");
    }

    return false;
    }
        Vector2Int footprint = GetFootprint(prefab);
        int cost = GetConstructionCost(prefab);
        if (cost < 0) return false;
        if (startingRoad) cost = 0;
        else if (cost > 0 && !currency.CanAfford(cost)) return false;
        var placeable = prefab.GetComponent<GridPlaceable>();
        if (!CanPlace(cell, footprint, placeable))
    {
    if (storeUI != null)
    {
        storeUI.ShowMessage(IsBeachResort(placeable)
            ? "Beach Resorts need a clear 3 × 3 area with sand at the center and at least two sea tiles."
            : "Can't place building here!");
    }

    return false;
}

        if ((placeable == null || !placeable.IsRoad) && !HasCentralRoadAccess(cell, footprint))
        {
            if (storeUI != null)
            {
                storeUI.ShowMessage("Buildings need a road connected to the central road!");
            }
            return false;
        }

        placedObject = CreatePlacement(prefab, cell, footprint);
        if (cost > 0 && !currency.TrySpend(cost))
        {
            Destroy(placedObject);
            placedObject = null;
            return false;
        }

        RegisterPlacement(placedObject, cell, footprint, cost);
        if (placeable != null && placeable.IsApartment && ApartmentDiscounts > 0)
        {
            ApartmentDiscounts--;
            storeUI?.RefreshPrices();
        }
        if (definition?.BuildingId == "city_hall") cityFounded = true;
        if (prefab.name == "road" && freeRoadsUsed < 10) freeRoadsUsed++;
        var placedBuilding = placedObject.GetComponent<GridPlaceable>();
        placedBuilding?.InitializeConstructionDay(FindAnyObjectByType<TimeManager>()?.Day ?? 1);
        if (placedBuilding != null && placedBuilding.Definition != null &&
            placedBuilding.Definition.BuildingId == "apartment" && foundingApartmentsUsed < 3)
        {
            placedBuilding.InitializeFoundingApartment();
            foundingApartmentsUsed++;
        }
        else if (placedBuilding != null && placedBuilding.IsApartment)
            placedBuilding.InitializeEmptyApartment();
        GameState.Instance?.RefreshPopulation();
        if (Time.timeScale == 0f) pausePurchases.Add(placedObject);

        if (placedBuilding != null && placedBuilding.IsRoad)
        {
            roadNetworkDirty = true;
            SetRoadSprite(placedObject, cell, footprint, false);    
            RestoreRoadAccess();
        }

        MapVersion++;
        return true;
    }

    private GameObject CreatePlacement(GameObject prefab, Vector2Int cell, Vector2Int footprint)
    {
        Vector3 position = new Vector3(
            gridOrigin.x + (cell.x + footprint.x * 0.5f) * cellSize,
            gridOrigin.y + (cell.y + footprint.y * 0.5f) * cellSize,
            prefab.transform.position.z);
        return Instantiate(prefab, position, prefab.transform.rotation);
    }

    private void RegisterPlacement(GameObject building, Vector2Int anchor, Vector2Int footprint, int cost)
    {
        var cells = new List<Vector2Int>(footprint.x * footprint.y);
        for (int x = 0; x < footprint.x; x++)
        {
            for (int y = 0; y < footprint.y; y++)
            {
                var cell = anchor + new Vector2Int(x, y);
                cellOwners.Add(cell, building);
                cells.Add(cell);
            }
        }

        objectCells.Add(building, cells);
        paidCosts.Add(building, cost);
    }

    internal void CaptureMap(CitySave save)
    {
        terrain?.CaptureTerrain(save);
        save.startingRoadCell = CentralRoadCell;
        save.reclamationDay = reclamationDay;
        save.reclaimedTilesToday = reclaimedTilesToday;
        save.balance = currency.ExactBalance;
        save.cityFounded = cityFounded;
        save.unhousedResidents = GameState.Instance?.UnhousedResidents ?? 0;
        save.unlockedBuildings = new List<string>(unlockedBuildings);
        save.freeRoadsUsed = freeRoadsUsed;
        save.foundingApartmentsUsed = foundingApartmentsUsed;
        save.housingShortageDays = HousingShortageDays;
        save.apartmentDiscounts = ApartmentDiscounts;
        save.hasPreviousDayStats = HasPreviousDayStats;
        save.previousHappiness = PreviousHappiness;
        save.previousEmployment = PreviousEmployment;
        save.previousOccupancy = PreviousOccupancy;
        save.previousPollution = PreviousPollution;
        save.placements = new List<CitySave.Placement>(objectCells.Count);
        foreach (var item in GetPlacedObjects())
        {
            var building = item.Object.GetComponent<GridPlaceable>();
            var damage = item.Object.GetComponent<DisasterDamage>();
            save.placements.Add(new CitySave.Placement
            {
                buildingId = building.Definition.BuildingId,
                anchor = item.Anchor,
                footprint = item.Footprint,
                paidCost = paidCosts[item.Object],
                constructionDay = building.ConstructionDay,
                residents = building.SavedResidents,
                waterIncidentResolvedDay = building.WaterIncidentResolvedDay,
                waterIncidentPenalty = building.WaterIncidentPenalty,
                machineryProfitPercent = building.MachineryProfitPercent,
                machineryProfitStartDay = building.MachineryProfitStartDay,
                powerLinesUnfixed = building.PowerLinesUnfixed,
                powerDisabled = building.PowerDisabled,
                industrialFireDisabled = building.IndustrialFireDisabled,
                outageHappinessPenalty = building.OutageHappinessPenalty,
                hasRoaches = building.HasRoaches,
                foundingApartment = building.IsFoundingApartment,
                officeLevel = building.IsMayorsOffice ? building.OfficeLevel : 0,
                pausePurchase = save.keyboardPaused && pausePurchases.Contains(item.Object),
                damaged = damage != null && damage.IsDamaged,
                disaster = damage != null ? damage.Disaster : default
            });
        }
    }

    internal void RestoreMap(CitySave save)
    {
        // Validate the whole layout before changing scene state. A snapshot can
        // contain disconnected roads and service buildings with a damaged prerequisite.
        var prefabs = new Dictionary<string, GameObject>(System.StringComparer.Ordinal);
        foreach (var prefab in placeablePrefabs)
        {
            var definition = prefab != null ? prefab.GetComponent<GridPlaceable>()?.Definition : null;
            if (definition != null && !string.IsNullOrEmpty(definition.BuildingId))
                prefabs.Add(definition.BuildingId, prefab);
        }

        var occupied = new HashSet<Vector2Int>();
        foreach (var entry in save.placements)
        {
            if (entry == null || string.IsNullOrEmpty(entry.buildingId) ||
                !prefabs.TryGetValue(entry.buildingId, out var prefab) ||
                (entry.footprint != GetFootprint(prefab) &&
                    !(entry.buildingId == "supermarket" && entry.footprint == new Vector2Int(2, 2))) ||
                !FitsGrid(entry.anchor, entry.footprint) ||
                entry.paidCost < 0 || entry.residents < 0 ||
                (entry.damaged && !System.Enum.IsDefined(typeof(DisasterKind), entry.disaster)))
                throw new System.IO.InvalidDataException("The save contains an invalid or unavailable building.");

            var placeable = prefab.GetComponent<GridPlaceable>();
            if (entry.damaged && placeable.IsRoad &&
                (!placeable.IsBridge || placeable.IsStoneBridge || entry.disaster != DisasterKind.Flood))
                throw new System.IO.InvalidDataException("The save contains invalid road damage.");

            for (int x = 0; x < entry.footprint.x; x++)
                for (int y = 0; y < entry.footprint.y; y++)
                    if (!occupied.Add(entry.anchor + new Vector2Int(x, y)))
                        throw new System.IO.InvalidDataException("The save contains overlapping buildings.");
        }

        if (restoredMap || objectCells.Count != 0)
            throw new System.InvalidOperationException("A saved city must be restored into a fresh scene.");

        terrain?.RestoreTerrain(save);
        if (save.hasTerrainSeed && FitsGrid(save.startingRoadCell, Vector2Int.one))
            startingRoadCell = save.startingRoadCell;
        reclamationDay = save.reclamationDay;
        reclaimedTilesToday = Mathf.Clamp(save.reclaimedTilesToday, 0, DailyReclamationLimit);
        RebuildGridVisual();

        var gameState = GameState.Instance;
        if (gameState != null) gameState.RestoringMap = true;
        try
        {
            foreach (var entry in save.placements)
            {
                var building = CreatePlacement(prefabs[entry.buildingId], entry.anchor, entry.footprint);
                RegisterPlacement(building, entry.anchor, entry.footprint, entry.paidCost);
                var placeable = building.GetComponent<GridPlaceable>();
                if (placeable.Footprint != entry.footprint)
                    placeable.RestoreLegacyFootprint(entry.footprint);
                placeable.RestoreResidents(entry.residents, entry.foundingApartment);
                placeable.WaterIncidentResolvedDay = entry.waterIncidentResolvedDay;
                placeable.WaterIncidentPenalty = Mathf.Clamp(entry.waterIncidentPenalty, 0, 100);
                placeable.MachineryProfitPercent = Mathf.Clamp(entry.machineryProfitPercent, -30, 10);
                placeable.MachineryProfitStartDay = entry.machineryProfitStartDay;
                placeable.PowerLinesUnfixed = entry.powerLinesUnfixed;
                placeable.PowerDisabled = entry.powerLinesUnfixed && entry.powerDisabled;
                placeable.IndustrialFireDisabled = entry.industrialFireDisabled;
                placeable.OutageHappinessPenalty = entry.powerLinesUnfixed && entry.outageHappinessPenalty;
                placeable.HasRoaches = entry.hasRoaches;
                placeable.RestoreOfficeLevel(entry.officeLevel);
                placeable.InitializeConstructionDay(entry.constructionDay);
                if (entry.pausePurchase && save.keyboardPaused) pausePurchases.Add(building);
            }

            foreach (var entry in save.placements)
            {
                if (entry.damaged)
                {
                    var building = cellOwners[entry.anchor];
                    (building.GetComponent<DisasterDamage>() ?? building.AddComponent<DisasterDamage>()).Apply(entry.disaster);
                }
            }
        }
        finally
        {
            if (gameState != null) gameState.RestoringMap = false;
        }

        freeRoadsUsed = save.freeRoadsUsed;
        foundingApartmentsUsed = save.foundingApartmentsUsed;
        HousingShortageDays = Mathf.Clamp(save.housingShortageDays, 0, HousingCrisisDays);
        ApartmentDiscounts = Mathf.Max(0, save.apartmentDiscounts);
        HasPreviousDayStats = save.hasPreviousDayStats;
        PreviousHappiness = save.previousHappiness;
        PreviousEmployment = save.previousEmployment;
        PreviousOccupancy = save.previousOccupancy;
        PreviousPollution = save.previousPollution;
        cityFounded = save.cityFounded || save.placements.Exists(entry =>
            !prefabs[entry.buildingId].GetComponent<GridPlaceable>().IsRoad);
        unlockedBuildings.Clear();
        if (save.unlockedBuildings != null)
        {
            unlockedBuildings.UnionWith(save.unlockedBuildings.FindAll(RequiresTechUnlock));
            if (save.unlockedBuildings.Contains("circular_apartments"))
                unlockedBuildings.Add("hybrid_energy_apartments");
        }
        else
            foreach (var entry in save.placements)
                if (RequiresTechUnlock(entry.buildingId)) unlockedBuildings.Add(entry.buildingId);
        currency.RestoreBalance(save.balance);
        storeUI?.RefreshAvailability();
        foreach (var item in GetPlacedObjects())
            if (item.IsRoad) SetRoadSprite(item.Object, item.Anchor, item.Footprint, true);

        roadNetworkDirty = true;
        restoredMap = true;
        MapVersion++;
        gameState?.RestoreUnhousedResidents(save.unhousedResidents);
        gameState?.RefreshPopulation();
    }

    internal static bool TryGetBuildingUpgrade(GridPlaceable building, out string targetResource, out int cost)
    {
        switch (building?.Definition?.BuildingId)
        {
            case "market":
                targetResource = "Supermarket";
                cost = 1150;
                return true;
            case "factory":
                targetResource = "FilteredFactory";
                cost = 130;
                return true;
            case "filtered factory":
                targetResource = "NaturalGasFactory";
                cost = 150;
                return true;
            case "natural gas factory":
                targetResource = "RecyclingFactory";
                cost = 150;
                return true;
            case "recycling factory":
                targetResource = "HybridFactory";
                cost = 250;
                return true;
            case "hybrid factory":
                targetResource = "BiomassFactory";
                cost = 500;
                return true;
            case "recycling_center":
                targetResource = "ResourceRecoveryCenter";
                cost = 350;
                return true;
            default:
                targetResource = null;
                cost = 0;
                return false;
        }
    }

    internal bool CanUpgradeBuilding(GridPlaceable building, BuildingData target, int cost) =>
        building != null && building.IsOperational && objectCells.ContainsKey(building.gameObject) &&
        target != null && IsBuildingUnlocked(target.BuildingId) && HasRequiredMayorsOffice(target) &&
        currency != null && currency.CanAfford(cost);

    internal bool TryUpgradeBuilding(GridPlaceable building, out GridPlaceable upgraded)
    {
        upgraded = null;
        if (!TryGetBuildingUpgrade(building, out string resource, out int cost)) return false;
        var target = Resources.Load<BuildingData>(resource);
        if (!CanUpgradeBuilding(building, target, cost)) return false;
        return TryReplaceBuilding(building, target, cost, out upgraded);
    }

    internal bool TryUpgradeApartment(GridPlaceable apartment, ApartmentUpgrade upgrade, out GridPlaceable upgraded)
    {
        upgraded = null;
        var target = GetApartmentUpgrade(apartment, upgrade);
        if (!CanUpgradeApartment(apartment, target)) return false;
        return TryReplaceBuilding(apartment, target, GetApartmentUpgradeCost(target), out upgraded);
    }

    internal static int GetApartmentUpgradeCost(BuildingData target) =>
        target.BuildingId == "hybrid_energy_apartments" ? 150 : ApartmentUpgradeCost;

    internal BuildingData GetApartmentUpgrade(GridPlaceable apartment, ApartmentUpgrade upgrade)
    {
        string resource = (apartment?.Definition?.BuildingId, upgrade) switch
        {
            ("apartment", ApartmentUpgrade.Enlarge) => "LargerApartment",
            ("apartment", ApartmentUpgrade.Green) => "GreenApartment",
            ("larger_apartment", ApartmentUpgrade.Green) or ("green_apartment", ApartmentUpgrade.Enlarge) => "GreenLargerApartment",
            ("green_larger_apartment", ApartmentUpgrade.Recycling) => "RecyclingApartments",
            ("recycling_apartments", ApartmentUpgrade.HybridEnergy) => "HybridEnergyApartments",
            _ => null
        };
        var target = resource != null ? Resources.Load<BuildingData>(resource) : null;
        return target != null && IsBuildingUnlocked(target.BuildingId) ? target : null;
    }

    internal bool CanUpgradeApartment(GridPlaceable apartment, BuildingData target) =>
        apartment != null && apartment.IsApartment && target != null &&
        apartment.IsOperational && objectCells.ContainsKey(apartment.gameObject) &&
        HasRequiredMayorsOffice(target) && currency != null && currency.CanAfford(GetApartmentUpgradeCost(target));

    private bool TryReplaceBuilding(GridPlaceable building, BuildingData target, int cost, out GridPlaceable upgraded)
    {
        upgraded = null;
        if (target == null) return false;
        var prefab = target.BuildingPrefab;
        var targetPlaceable = prefab != null ? prefab.GetComponent<GridPlaceable>() : null;
        if (targetPlaceable == null || targetPlaceable.Definition != target ||
            targetPlaceable.Footprint != building.Footprint) return false;

        var original = building.gameObject;
        var cells = objectCells[original];
        var replacement = CreatePlacement(prefab, cells[0], building.Footprint);
        if (!currency.TrySpend(cost))
        {
            Destroy(replacement);
            return false;
        }

        upgraded = replacement.GetComponent<GridPlaceable>();
        upgraded.InitializeConstructionDay(building.ConstructionDay);
        if (building.IsApartment)
            upgraded.RestoreResidents(building.SavedResidents, building.IsFoundingApartment);
        upgraded.WaterIncidentResolvedDay = building.WaterIncidentResolvedDay;
        upgraded.WaterIncidentPenalty = building.WaterIncidentPenalty;
        upgraded.MachineryProfitPercent = building.MachineryProfitPercent;
        upgraded.MachineryProfitStartDay = building.MachineryProfitStartDay;
        upgraded.PowerLinesUnfixed = building.PowerLinesUnfixed;
        upgraded.PowerDisabled = building.PowerDisabled;
        upgraded.IndustrialFireDisabled = building.IndustrialFireDisabled;
        upgraded.OutageHappinessPenalty = building.OutageHappinessPenalty;
        upgraded.HasRoaches = building.HasRoaches;
        foreach (var cell in cells) cellOwners[cell] = replacement;
        objectCells.Remove(original);
        objectCells.Add(replacement, cells);
        paidCosts.Add(replacement, paidCosts[original] + cost);
        paidCosts.Remove(original);
        if (pausePurchases.Remove(original)) pausePurchases.Add(replacement);
        original.SetActive(false);
        if (Application.isPlaying) Destroy(original);
        else DestroyImmediate(original);
        if (upgraded.IsApartment) GameState.Instance?.RefreshPopulation();
        MapVersion++;
        return true;
    }

    public bool TryUpgradeBridge(Vector2Int cell)
    {
        if (!cellOwners.TryGetValue(cell, out var owner) || owner == null) return false;
        var bridge = owner.GetComponent<GridPlaceable>();
        if (bridge == null || !bridge.IsBridge || bridge.IsStoneBridge) return false;
        if (bridge.IsDamaged)
        {
            storeUI?.ShowMessage("Demolish and rebuild damaged bridges before upgrading.");
            return false;
        }
        var stone = Resources.Load<BuildingData>("StoneBridge");
        if (stone == null) return false;
        if (!IsBuildingUnlocked(stone.BuildingId))
        {
            storeUI?.ShowMessage("Unlock Stone Bridge in the Tech Tree first.");
            return false;
        }
        if (!HasRequiredMayorsOffice(stone))
        {
            storeUI?.ShowMessage(OfficeRequirementMessage(stone));
            return false;
        }
        var source = stone.BuildingPrefab != null
            ? stone.BuildingPrefab.GetComponent<SpriteChanger>() : null;
        var changer = owner.GetComponent<SpriteChanger>();
        if (source == null || changer == null || currency == null) return false;
        if (!currency.TrySpend(GridPlaceable.BridgeUpgradeCost))
        {
            storeUI?.ShowMessage("Upgrading a wooden bridge to stone costs $100.");
            return false;
        }
        bridge.UpgradeBridgeDefinition(stone);
        changer.UseSpritesFrom(source);
        paidCosts.TryGetValue(owner, out int paid);
        paidCosts[owner] = paid + GridPlaceable.BridgeUpgradeCost;
        // Keep the existing pause-purchase status: upgrading an old bridge does
        // not make its original cost eligible for a full paused refund.
        var anchor = objectCells[owner][0];
        SetRoadSprite(owner, anchor, bridge.Footprint, false);
        owner.transform.localScale = stone.BuildingPrefab.transform.localScale;
        MapVersion++;
        storeUI?.ShowMessage("Bridge upgraded to flood-resistant stone for $100.");
        return true;
    }

    public void DestroyBuilding(Vector2Int cell) 
    {
        if (!cellOwners.TryGetValue(cell, out GameObject placedObject)) 
        {
            return;
        }

        bool removedRoad = IsRoadAt(cell);
        FindAnyObjectByType<DisasterSystem>()?.CancelIncidentFor(placedObject);
        var affected = new HashSet<GameObject>();
        if (removedRoad && objectCells.TryGetValue(placedObject, out var roadCells))
        {
            foreach (var roadCell in roadCells)
                foreach (var direction in NeighborDirections)
                    if (cellOwners.TryGetValue(roadCell + direction, out var neighbor) && neighbor != placedObject)
                        affected.Add(neighbor);
        }

        if (objectCells.TryGetValue(placedObject, out List<Vector2Int> cells)) 
        {
            foreach (Vector2Int occupiedCell in cells)
            {
                if (cellOwners.TryGetValue(occupiedCell, out GameObject owner) &&
                    owner == placedObject)
                {
                    cellOwners.Remove(occupiedCell);
                }
            }

            objectCells.Remove(placedObject);
        }

        placedObject.SetActive(false);
        GameState.Instance?.RefreshPopulation();
        if (paidCosts.TryGetValue(placedObject, out int paidCost)) 
        {
            paidCosts.Remove(placedObject);
            currency.AddFunds(DemolitionRefund(placedObject, paidCost));
            pausePurchases.Remove(placedObject);
        }
        if (Application.isPlaying) Destroy(placedObject);
        else DestroyImmediate(placedObject);

        foreach (var neighbor in affected)
        {
            if (neighbor == null || !objectCells.TryGetValue(neighbor, out var neighborCells) || neighborCells.Count == 0) continue;
            var anchor = neighborCells[0];
            var footprint = GetFootprint(neighbor);
            if (IsRoadAt(anchor)) SetRoadSprite(neighbor, anchor, footprint, true);
        }
        if (removedRoad)
        {
            roadNetworkDirty = true;
            RemoveBuildingsWithoutCentralAccess();
        }
        MapVersion++;
    }

    public bool HasPreviousDayStats { get; private set; }
    public float PreviousHappiness { get; private set; }
    public float PreviousEmployment { get; private set; }
    public float PreviousOccupancy { get; private set; }
    public int PreviousPollution { get; private set; }

    public static string DailyChange(float current, float previous, bool available, string unit = "")
    {
        if (!available) return "(0" + unit + ")";
        float change = Mathf.Round(current - previous);
        return "(" + change.ToString("+0;-0;0") + unit + ")";
    }

    public void CapturePreviousDayStats()
    {
        int population = 0, capacity = 0, workforce = 0, employed = 0;
        long happinessTotal = 0;
        foreach (var item in GetPlacedObjects())
        {
            var home = item.Object.GetComponent<GridPlaceable>();
            if (home == null || !home.IsApartment) continue;
            capacity += home.HousingCapacity;
            ApartmentStatsUI.CalculateHappiness(this, home, out _, out int residents,
                out int workers, out int working, out _, out _, out int happiness);
            population += residents;
            workforce += workers;
            employed += working;
            happinessTotal += (long)residents * happiness;
        }
        PreviousHappiness = population > 0 ? (float)happinessTotal / population : 0;
        PreviousEmployment = workforce > 0 ? 100f * employed / workforce : 0;
        PreviousOccupancy = capacity > 0 ? 100f * population / capacity : 0;
        var pollution = FindAnyObjectByType<PollutionSystem>();
        PreviousPollution = pollution != null ? pollution.TotalPollution : 0;
        HasPreviousDayStats = true;
    }

    public void AddDailyResidents() => UpdateDailyPopulation(0);

    public string UpdateDailyPopulation(int completedDay, double dailyNetIncome = 0)
    {
        var vacancies = new List<GridPlaceable>();
        var departures = new Dictionary<GridPlaceable, int>();
        int unhappyDepartures = 0, unemployedDepartures = 0;
        int happinessArrivals = 0, earningsArrivals = 0;
        long weightedHappiness = 0;
        long population = 0;
        foreach (var item in GetPlacedObjects())
        {
            var home = item.Object.GetComponent<GridPlaceable>();
            if (home == null || !home.IsApartment || !home.isActiveAndEnabled) continue;
            if (home.ResidentsProvided < home.HousingCapacity) vacancies.Add(home);
            if (home.ResidentsProvided == 0) continue;
            ApartmentStatsUI.CalculateHappiness(this, home, out _, out int residents,
                out _, out int employed, out _, out _, out int happiness);
            int leaving = 0;
            if (residents >= 5)
            {
                if (completedDay >= CityRuleChanges.LowHappinessDepartureDay && happiness < 30) { leaving += 2; unhappyDepartures += 2; }
                if (completedDay >= CityRuleChanges.UnemploymentDepartureDay && employed == 0) { leaving += 2; unemployedDepartures += 2; }
            }
            if (leaving > 0) departures.Add(home, leaving);
            weightedHappiness += (long)happiness * residents;
            population += residents;
        }
        // Compare the unrounded, resident-weighted average strictly above 50.
        bool attractsResidents = population > 0 && weightedHappiness > 50 * population;
        // All departure decisions use the same end-of-day population and job allocation.
        foreach (var departure in departures)
        {
            departure.Key.RemoveResidents(departure.Value);
            if (!vacancies.Contains(departure.Key)) vacancies.Add(departure.Key);
        }
        int incomeArrivals = dailyNetIncome > 150
            ? 1 + 2 * (int)System.Math.Floor((dailyNetIncome - 150) / 400) : 0;
        int arrivals = (attractsResidents ? 3 : 0) + incomeArrivals;
        for (int i = 0; i < arrivals && vacancies.Count > 0; i++)
        {
            int index = Random.Range(0, vacancies.Count);
            var home = vacancies[index];
            home.TryAddResident();
            if (attractsResidents && i < 3) happinessArrivals++;
            else earningsArrivals++;
            if (home.ResidentsProvided >= home.HousingCapacity) vacancies.RemoveAt(index);
        }
        var state = GameState.Instance;
        population += state?.UnhousedResidents ?? 0;
        state?.RefreshPopulation();
        int arrived = happinessArrivals + earningsArrivals;
        if (completedDay > 0)
            HousingShortageDays = arrivals > arrived ? Mathf.Min(HousingCrisisDays, HousingShortageDays + 1) : 0;
        int departed = unhappyDepartures + unemployedDepartures;
        long closing = population + arrived - departed;
        var summary = new System.Text.StringBuilder();
        summary.AppendLine($"Population at midnight: {population} to {closing} ({(arrived - departed).ToString("+0;-0;0")})");
        summary.AppendLine($"Arrivals: +{arrived}");
        summary.AppendLine($"  Happiness above 50: +{happinessArrivals}");
        summary.AppendLine($"  Net income incentive: +{earningsArrivals}");
        summary.AppendLine($"Departures: -{departed}");
        summary.AppendLine($"  Happiness below 30: -{unhappyDepartures}");
        summary.AppendLine($"  Zero employment: -{unemployedDepartures}");
        if (arrivals > arrived)
            summary.AppendLine($"{arrivals - arrived} potential arrivals could not move in because housing was full.");
        summary.AppendLine("These changes cover the midnight population update.");
        return summary.ToString();
    }

    private void HandleDeletionInput() 
    {
        Mouse mouse = Mouse.current;
        if (mouse == null) { ResetDemolitionStroke(); return; }
        ProcessDemolitionInput(hoveredCell, hasHoveredCell,
            mouse.rightButton.wasPressedThisFrame, mouse.rightButton.isPressed);
    }

    private void ProcessDemolitionInput(Vector2Int cell, bool pointerOnMap, bool pressed, bool held)
    {
        if ((!held && !pressed) || !pointerOnMap ||
            cell.x < 0 || cell.y < 0 || cell.x >= gridWidth || cell.y >= gridHeight)
        {
            ResetDemolitionStroke();
            return;
        }
        if (pressed)
        {
            ResetDemolitionStroke();
            demolitionStrokeActive = true;
            lastDemolitionCell = cell;
            demolitionStrokeVisited.Add(cell);
            // A single right-click still demolishes any building. Subsequent
            // cells in a held stroke erase roads only.
            if (RoadSelected)
            {
                if (IsRoadAt(cell)) DestroyBuilding(cell);
            }
            else DestroyBuilding(cell);
        }
        else if (demolitionStrokeActive)
        {
            foreach (var step in TraceStroke(lastDemolitionCell, cell))
                EraseRoadCell(step);
            lastDemolitionCell = cell;
        }
    }

    private void EraseRoadCell(Vector2Int cell)
    {
        if (demolitionStrokeVisited.Add(cell) && IsRoadAt(cell)) DestroyBuilding(cell);
    }

    private void ResetRoadStroke()
    {
        roadStrokeActive = false;
        roadStrokeVisited.Clear();
    }

    private static IEnumerable<Vector2Int> TraceStroke(Vector2Int from, Vector2Int to)
    {
        int dx = Mathf.Abs(to.x - from.x);
        int dy = Mathf.Abs(to.y - from.y);
        int stepX = from.x < to.x ? 1 : -1;
        int stepY = from.y < to.y ? 1 : -1;
        int error = dx - dy;
        var cell = from;
        while (cell != to)
        {
            int doubledError = error * 2;
            if (doubledError > -dy)
            {
                error -= dy;
                cell.x += stepX;
                yield return cell;
            }
            if (doubledError < dx)
            {
                error += dx;
                cell.y += stepY;
                yield return cell;
            }
        }
    }

    private void ResetDemolitionStroke()
    {
        demolitionStrokeActive = false;
        demolitionStrokeVisited.Clear();
    }

    public int RegisterBuilding(BuildingData building)
    {
        int index = System.Array.IndexOf(placeablePrefabs, building.BuildingPrefab);
        if (index >= 0) return index;
        index = placeablePrefabs.Length;
        System.Array.Resize(ref placeablePrefabs, index + 1);
        placeablePrefabs[index] = building.BuildingPrefab;
        return index;
    }

    public bool IsCellOccupied(Vector2Int cell) 
    {
        return cellOwners.ContainsKey(cell);
    }

    public void SelectPlaceable(int index) 
    {
        ResetStrokes();
        if (IsReclaiming || index < 0 || index >= placeablePrefabs.Length || placeablePrefabs[index] == null)
        {
            selectedPrefabIndex = -1;
            return;
        }
        selectedPrefabIndex = index;
    }
    public bool HasRequiredMayorsOffice(BuildingData definition)
    {
        if (!cityFounded && definition != null && definition.BuildingId != "city_hall" &&
            definition.BuildingId != "road") return false;
        if (definition == null || definition.BuildingId == "city_hall" ||
            definition.BuildingId == "road" || definition.BuildingId == "park" ||
            (definition.Category != BuildingData.BuildingCategory.Services && !RequiresTechUnlock(definition.BuildingId))) return true;
        return HasOperationalOffice(RequiresTechUnlock(definition.BuildingId)
            ? RequiredResearchOfficeLevel(definition.BuildingId) : 1);
    }

    internal bool HasOperationalOffice(int level)
    {
        foreach (var building in FindObjectsByType<GridPlaceable>())
        {
            if (!building.isActiveAndEnabled || building.gameObject.scene != gameObject.scene) continue;
            if (building.IsMayorsOffice && building.IsOperational &&
                building.OfficeLevel >= level) return true;
        }
        return false;
    }

    public static string OfficeRequirementMessage(BuildingData definition) =>
        definition != null && RequiresTechUnlock(definition.BuildingId)
            ? $"Upgrade the Mayor's Office to level {RequiredResearchOfficeLevel(definition.BuildingId)} to build {definition.BuildingName}."
            : "Place the free Mayor's Office next to a connected road first.";

    internal static int RequiredResearchOfficeLevel(string id) => IsTierFourProject(id) ? 4 :
        id is "recycling factory" or "hybrid factory" or "recycling_apartments" or "beach_resort" or
            "resource_recovery_center" ? 3 : 2;

    internal static int ResearchCost(string id) =>
        id == "land_reclamation" ? 1000 :
        RequiredResearchOfficeLevel(id) >= 4 ? AdvancedTechUnlockCost : TechUnlockCost;

    private static bool IsTierFourProject(string id) => System.Array.IndexOf(TierFourProjects, id) >= 0;

    internal static bool RequiresTechUnlock(string id) => id is "recycling_center" or "water_park" or
        "solar factory" or "filtered factory" or "natural gas factory" or "stone_bridge" or "larger_apartment" or
        "green_apartment" or "green_larger_apartment" or "recycling factory" or "hybrid factory" or
        "recycling_apartments" or "beach_resort" or "resource_recovery_center" || IsTierFourProject(id);

    private const string LevelFourSolarFactory = "solar factory";

    internal bool MeetsTechPrerequisite(string id) => id switch
    {
        "natural gas factory" => IsBuildingUnlocked("filtered factory"),
        "recycling factory" => IsBuildingUnlocked("natural gas factory"),
        "hybrid factory" => IsBuildingUnlocked("recycling factory"),
        "recycling_apartments" => IsBuildingUnlocked("green_larger_apartment"),
        "hybrid_energy_apartments" => IsBuildingUnlocked("recycling_apartments"),
        "resource_recovery_center" => IsBuildingUnlocked("recycling_center"),
        _ => true
    };

    internal bool IsBuildingUnlocked(string id) => id == "green_larger_apartment"
        ? IsBuildingUnlocked("green_apartment") && IsBuildingUnlocked("larger_apartment")
        : id != LevelFourSolarFactory && MeetsTechPrerequisite(id) &&
            (!RequiresTechUnlock(id) || unlockedBuildings.Contains(id));

    internal bool TryUnlockBuilding(string id)
    {
        if (!IsResearchProject(id) ||
            !MeetsTechPrerequisite(id) ||
            currency == null || !HasOperationalOffice(RequiredResearchOfficeLevel(id)) ||
            !unlockedBuildings.Add(id)) return false;
        if (!currency.TrySpend(ResearchCost(id)))
        {
            unlockedBuildings.Remove(id);
            return false;
        }
        storeUI?.RefreshAvailability();
        return true;
    }

    private static bool IsResearchProject(string id) =>
        id != LevelFourSolarFactory && id != "green_larger_apartment" && RequiresTechUnlock(id);

    internal int CompleteAllResearch()
    {
        int completed = 0;
        foreach (var prefab in placeablePrefabs)
        {
            if (prefab == null) continue;
            string id = prefab.GetComponent<GridPlaceable>()?.Definition?.BuildingId;
            if (IsResearchProject(id) && unlockedBuildings.Add(id)) completed++;
        }
        foreach (string id in TierFourProjects)
            if (unlockedBuildings.Add(id)) completed++;
        storeUI?.RefreshAvailability();
        return completed;
    }

private bool HasReachedBuildingLimit(GameObject prefab)
{
    if (prefab == null || GameState.Instance == null)
        return false;

    GridPlaceable placeable = prefab.GetComponent<GridPlaceable>();

    if (placeable == null || placeable.MaxAllowed == 0)
        return false;

    if (string.IsNullOrEmpty(placeable.BuildingTypeId))
    {
        Debug.LogWarning("Limited building is missing a Building Type ID.", prefab);
        return true;
    }

    int existing = GameState.Instance.CountBuildingsOfType(
        placeable.BuildingTypeId);

    return existing >= placeable.MaxAllowed;
}
    private bool FitsGrid(Vector2Int anchor, Vector2Int footprint) =>
        anchor.x >= 0 && anchor.y >= 0 &&
        anchor.x <= gridWidth - footprint.x && anchor.y <= gridHeight - footprint.y;

    private static bool IsBeachResort(GridPlaceable building) =>
        building != null && building.Definition?.BuildingId == "beach_resort";

    private bool CanPlace(Vector2Int anchor, Vector2Int footprint, GridPlaceable building)
    {
        if (!FitsGrid(anchor, footprint))
        {
            return false;
        }

        bool beachResort = IsBeachResort(building);
        if (beachResort && (terrain == null ||
            !terrain.IsSandAt(CellToWorld(anchor + new Vector2Int(1, 1))))) return false;

        bool requiresWater = building != null && building.RequiresWater;
        int seaTiles = 0;
        for (int x = 0; x < footprint.x; x++)
        {
            for (int y = 0; y < footprint.y; y++)
            {
                Vector2Int cell = anchor + new Vector2Int(x, y);
                bool water = IsWaterCell(cell);
                if (cellOwners.ContainsKey(cell) || (!beachResort && water != requiresWater))
                {
                    return false;
                }
                if (water) seaTiles++;
            }
        }

        return !beachResort || seaTiles >= 2;
    }

    private bool IsWaterCell(Vector2Int cell) => terrain != null && terrain.IsWaterAt(CellToWorld(cell));

    private bool HasCentralRoadAccess(Vector2Int anchor, Vector2Int footprint)
    {
        RebuildRoadNetwork();
        return BordersRoadNetwork(anchor, footprint, connectedRoads);
    }

    private static bool BordersRoadNetwork(Vector2Int anchor, Vector2Int footprint, ISet<Vector2Int> roads)
    {
        for (int x = 0; x < footprint.x; x++)
        {
            if (roads.Contains(anchor + new Vector2Int(x, -1)) ||
                roads.Contains(anchor + new Vector2Int(x, footprint.y)))
            {
                return true;
            }
        }

        for (int y = 0; y < footprint.y; y++)
        {
            if (roads.Contains(anchor + new Vector2Int(-1, y)) ||
                roads.Contains(anchor + new Vector2Int(footprint.x, y)))
            {
                return true;
            }
        }

        return false;
    }

    public bool IsRoadConnected(Vector2Int cell)
    {
        RebuildRoadNetwork();
        return connectedRoads.Contains(cell);
    }

    private void RebuildRoadNetwork()
    {
        if (!roadNetworkDirty) return;
        roadNetworkDirty = false;
        FloodRoadNetwork(connectedRoads, null);
    }

    private void FloodRoadNetwork(HashSet<Vector2Int> result, ISet<Vector2Int> excluded)
    {
        result.Clear();
        if (!IsUsableRoadAt(CentralRoadCell) || (excluded != null && excluded.Contains(CentralRoadCell))) return;
        var frontier = new Queue<Vector2Int>();
        result.Add(CentralRoadCell);
        frontier.Enqueue(CentralRoadCell);
        while (frontier.Count > 0)
        {
            var cell = frontier.Dequeue();
            foreach (var direction in NeighborDirections)
            {
                var next = cell + direction;
                if ((excluded == null || !excluded.Contains(next)) && IsUsableRoadAt(next) && result.Add(next)) frontier.Enqueue(next);
            }
        }
    }

    public IReadOnlyList<PlacedMapObject> GetPlacedObjects()
    {
        var result = new List<PlacedMapObject>();
        foreach (var entry in objectCells)
            if (entry.Key != null && entry.Key.activeInHierarchy && entry.Value.Count > 0)
                result.Add(new PlacedMapObject(entry.Key, entry.Value[0], GetFootprint(entry.Key), IsRoadAt(entry.Value[0])));
        return result.AsReadOnly();
    }

    public DemolitionPlan PreviewDemolition(Vector2Int cell)
    {
        var direct = new HashSet<GameObject>();
        if (cellOwners.TryGetValue(cell, out var target) && target != null) direct.Add(target);
        return BuildDemolitionPlan(direct);
    }

    public DemolitionPlan PreviewRoadDemolition(Vector2Int from, Vector2Int to)
    {
        var direct = new HashSet<GameObject>();
        if (from.x < 0 || from.y < 0 || to.x < 0 || to.y < 0 || from.x >= gridWidth ||
            from.y >= gridHeight || to.x >= gridWidth || to.y >= gridHeight) return BuildDemolitionPlan(direct);
        if (IsRoadAt(from)) direct.Add(cellOwners[from]);
        foreach (var cell in TraceStroke(from, to))
            if (IsRoadAt(cell)) direct.Add(cellOwners[cell]);
        return BuildDemolitionPlan(direct);
    }

    private DemolitionPlan BuildDemolitionPlan(HashSet<GameObject> targets)
    {
        if (targets.Count == 0) return new DemolitionPlan(System.Array.Empty<PlacedMapObject>(), 0, false);
        // Simulate removal in a separate network. Never disable objects, spend
        // money, alter occupancy, or mutate the live connectivity cache.
        var removedRoadCells = new HashSet<Vector2Int>();
        foreach (var target in targets)
            if (objectCells.TryGetValue(target, out var cells) && cells.Count > 0 && IsRoadAt(cells[0]))
                foreach (var cell in cells) removedRoadCells.Add(cell);
        var snapshot = GetPlacedObjects();
        if (removedRoadCells.Count > 0)
        {
            var remainingNetwork = new HashSet<Vector2Int>();
            FloodRoadNetwork(remainingNetwork, removedRoadCells);
            foreach (var item in snapshot)
                if (!item.IsRoad && item.Object.GetComponent<GridPlaceable>()?.IsTemporarilyUnavailable != true &&
                    !BordersRoadNetwork(item.Anchor, item.Footprint, remainingNetwork)) targets.Add(item.Object);
        }
        var result = new List<PlacedMapObject>();
        long refund = 0;
        foreach (var item in snapshot)
            if (targets.Contains(item.Object))
            {
                result.Add(item);
                if (paidCosts.TryGetValue(item.Object, out int cost)) refund += DemolitionRefund(item.Object, cost);
            }
        result.Sort((a, b) => a.Anchor.x != b.Anchor.x ? a.Anchor.x.CompareTo(b.Anchor.x) : a.Anchor.y.CompareTo(b.Anchor.y));
        return new DemolitionPlan(result, refund, removedRoadCells.Contains(CentralRoadCell));
    }

    private void RemoveBuildingsWithoutCentralAccess()
    {
        RebuildRoadNetwork();
        var disconnected = new List<Vector2Int>();
        foreach (var entry in objectCells)
        {
            if (entry.Key == null || entry.Value.Count == 0) continue;
            var anchor = entry.Value[0];
            if (!IsRoadAt(anchor) && entry.Key.GetComponent<GridPlaceable>()?.IsTemporarilyUnavailable != true &&
                !HasCentralRoadAccess(anchor, GetFootprint(entry.Key))) disconnected.Add(anchor);
        }
        foreach (var anchor in disconnected) DestroyBuilding(anchor);
    }

    private bool IsRoadAt(Vector2Int cell)
    {
        return cellOwners.TryGetValue(cell, out GameObject owner) &&
            owner != null && owner.activeInHierarchy && owner.GetComponent<GridPlaceable>()?.IsRoad == true;
    }

    private bool IsUsableRoadAt(Vector2Int cell) => IsRoadAt(cell) &&
        !cellOwners[cell].GetComponent<GridPlaceable>().IsDamaged;

    // Disaster disconnections preserve occupancy and stored residents. They must
    // also survive demolition of the damaged bridge during its replacement.
    public void RefreshDisasterRoadAccess()
    {
        roadNetworkDirty = true;
        RebuildRoadNetwork();
        foreach (var item in GetPlacedObjects())
        {
            var building = item.Object.GetComponent<GridPlaceable>();
            if (building != null && !building.IsRoad)
                building.SetTemporarilyUnavailable(!HasCentralRoadAccess(item.Anchor, item.Footprint));
        }
        MapVersion++;
        GameState.Instance?.RefreshPopulation();
    }

    private void RestoreRoadAccess()
    {
        RebuildRoadNetwork();
        foreach (var item in GetPlacedObjects())
        {
            var building = item.Object.GetComponent<GridPlaceable>();
            if (building != null && building.IsTemporarilyUnavailable && HasCentralRoadAccess(item.Anchor, item.Footprint))
                building.SetTemporarilyUnavailable(false);
        }
        GameState.Instance?.RefreshPopulation();
    }

    private Vector2Int GetFootprint(GameObject prefab) 
    {
        GridPlaceable placeable = prefab.GetComponent<GridPlaceable>();
        return placeable != null ? placeable.Footprint : Vector2Int.one;
    }

    private int GetConstructionCost(GameObject prefab) 
    {
        int index = System.Array.IndexOf(placeablePrefabs, prefab);
        return GetConstructionCost(index);
    }

    public int GetConstructionCost(int index)
    {
        // Refuse unpriced prefabs instead of accidentally granting free buildings.
        if (index < 0 || index >= placeablePrefabs.Length || placeablePrefabs[index] == null) return -1;
        var placeable = placeablePrefabs[index].GetComponent<GridPlaceable>();
        if (placeable == null || placeable.Definition == null) return -1;
        if (placeablePrefabs[index].name == "road" && FreeRoadsRemaining > 0) return 0;
        return Mathf.Max(0, placeable.Definition.Price - (placeable.IsApartment && ApartmentDiscounts > 0 ? HousingDiscount : 0));
    }

    private void UpdateSelection() 
    {
        Keyboard keyboard = Keyboard.current;
        Mouse mouse = Mouse.current;
        if (keyboard == null) 
        {
            return;
        }

        if (keyboard.escapeKey.wasPressedThisFrame || (mouse != null && mouse.rightButton.isPressed))
        {
            SelectPlaceable(-1);
            return;
        }

        Key[] numberKeys = {
            Key.Digit1, Key.Digit2, Key.Digit3,
            Key.Digit4, Key.Digit5, Key.Digit6,
            Key.Digit7, Key.Digit8, Key.Digit9
        };

        for (int i = 0; i < numberKeys.Length && i < placeablePrefabs.Length; i++) 
        {
            if (keyboard[numberKeys[i]].wasPressedThisFrame) 
            {
                SelectPlaceable(i);
                return;
            }
        }
    }

    public bool IsPointerOverUI(Vector2 pointer)
    {
        var apartmentStats = GetComponent<ApartmentStatsUI>();
        return (EventSystem.current != null && EventSystem.current.IsPointerOverGameObject()) ||
            DisasterSystem.ContainsIncidentScreenPoint(pointer) ||
            (apartmentStats != null && apartmentStats.ContainsScreenPoint(pointer)) ||
            (timeHUD != null && timeHUD.ContainsScreenPoint(pointer)) ||
            (budgetUI != null && budgetUI.ContainsScreenPoint(pointer)) ||
            (roadVisuals != null && roadVisuals.ContainsLegendScreenPoint(pointer));
    }

    private void UpdateHoveredCell() 
    {
        Mouse mouse = Mouse.current;
        hasHoveredCell = false;
        if (mouse == null) return;
        Vector2 pointer = mouse.position.ReadValue();
        if (IsPointerOverUI(pointer)) return;

        Ray ray = targetCamera.ScreenPointToRay(pointer);
        Plane placementPlane = new Plane(Vector3.forward, Vector3.zero);
        if (!placementPlane.Raycast(ray, out float distance)) 
        {
            return;
        }

        Vector3 worldPosition = ray.GetPoint(distance);
        hoveredCell = WorldToCell(worldPosition);
        if (IsReclaiming)
        {
            hoveredFootprint = Vector2Int.one;
            hasHoveredCell = FitsGrid(hoveredCell, hoveredFootprint);
            hoveredCellIsValid = hasHoveredCell && ReclamationFailure(hoveredCell) == null;
            return;
        }
        hoveredFootprint = selectedPrefabIndex >= 0
            ? GetFootprint(placeablePrefabs[selectedPrefabIndex])
            : Vector2Int.one;
        var placeable = selectedPrefabIndex >= 0
            ? placeablePrefabs[selectedPrefabIndex].GetComponent<GridPlaceable>()
            : null;
        hoveredCellIsValid = selectedPrefabIndex >= 0 &&
    CanPlace(hoveredCell, hoveredFootprint, placeable) &&
    !HasReachedBuildingLimit(placeablePrefabs[selectedPrefabIndex]) &&
    HasRequiredMayorsOffice(placeable?.Definition) &&
    ((placeable != null && placeable.IsRoad) ||
        HasCentralRoadAccess(hoveredCell, hoveredFootprint)) &&
        (GetConstructionCost(selectedPrefabIndex) == 0 ||
         currency.CanAfford(GetConstructionCost(selectedPrefabIndex)));

hasHoveredCell = true;
}


    private bool RoadSelected => selectedPrefabIndex >= 0 &&
        placeablePrefabs[selectedPrefabIndex] != null &&
        placeablePrefabs[selectedPrefabIndex].GetComponent<GridPlaceable>()?.IsRoad == true;

    private void HandlePlacementInput()
    {
        Mouse mouse = Mouse.current;
        if (mouse == null || mouse.rightButton.isPressed)
        {
            ResetRoadStroke();
            return;
        }
        ProcessPlacementInput(hoveredCell, hasHoveredCell,
            mouse.leftButton.wasPressedThisFrame, mouse.leftButton.isPressed);
    }

    private void ProcessPlacementInput(Vector2Int cell, bool pointerOnMap, bool pressed, bool held)
    {
        // A click on an existing wooden bridge is an upgrade action even when
        // no store item is selected. Holding the mouse does not repeat it.
        if (pressed && pointerOnMap && cellOwners.TryGetValue(cell, out var existing) &&
            existing != null && existing.GetComponent<GridPlaceable>() is GridPlaceable bridge &&
            bridge.IsBridge && !bridge.IsStoneBridge)
        {
            ResetRoadStroke();
            TryUpgradeBridge(cell);
            return;
        }
        if ((!pressed && !held) || !pointerOnMap ||
            selectedPrefabIndex < 0 || cell.x < 0 || cell.y < 0 ||
            cell.x >= gridWidth || cell.y >= gridHeight)
        {
            ResetRoadStroke();
            return;
        }
        if (!RoadSelected)
        {
            ResetRoadStroke();
            if (pressed) TryPlace(placeablePrefabs[selectedPrefabIndex], cell, out _);
            return;
        }
        if (pressed)
        {
            ResetRoadStroke();
            roadStrokeActive = true;
            lastRoadCell = cell;
            PaintRoadCell(cell);
        }
        else if (roadStrokeActive)
        {
            foreach (var step in TraceStroke(lastRoadCell, cell))
            {
                PaintRoadCell(step);
                if (!roadStrokeActive) break;
            }
            lastRoadCell = cell;
        }
    }

    private void PaintRoadCell(Vector2Int cell)
    {
        var prefab = placeablePrefabs[selectedPrefabIndex];
        if (prefab.GetComponent<GridPlaceable>()?.IsBridge != true && IsWaterCell(cell))
        {
            ResetRoadStroke();
            return;
        }

        if (!roadStrokeVisited.Add(cell) || IsCellOccupied(cell)) return;
        TryPlace(prefab, cell, out _);
    }

    private void CreateGridVisual() 
    {
        Shader shader = Shader.Find("Sprites/Default");
        if (shader == null)
        {
            Debug.LogError("Could not find the Sprites/Default shader for the grid visual.", this);
            return;
        }

        GameObject gridObject = new GameObject("Grid Visual");
        MeshFilter meshFilter = gridObject.AddComponent<MeshFilter>();
        MeshRenderer meshRenderer = gridObject.AddComponent<MeshRenderer>();
        gridMesh = new Mesh { name = "Placement Grid", indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
        RebuildGridVisual();
        meshFilter.sharedMesh = gridMesh;
        gridMaterial = new Material(shader) { color = gridColor };
        meshRenderer.sharedMaterial = gridMaterial;
        meshRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        meshRenderer.receiveShadows = false;
    }

    private void RebuildGridVisual()
    {
        if (gridMesh == null) return;
        gridMesh.Clear();
        var vertices = new List<Vector3>();
        var waterCells = new bool[gridWidth, gridHeight];
        for (int x = 0; x < gridWidth; x++)
            for (int y = 0; y < gridHeight; y++)
                waterCells[x, y] = IsWaterCell(new Vector2Int(x, y));

        for (int x = 0; x <= gridWidth; x++) 
        {
            float worldX = gridOrigin.x + x * cellSize;
            for (int y = 0; y < gridHeight; y++)
            {
                if (x > 0 && x < gridWidth && waterCells[x - 1, y] && waterCells[x, y]) continue;
                float worldY = gridOrigin.y + y * cellSize;
                vertices.Add(new Vector3(worldX, worldY, -0.05f));
                vertices.Add(new Vector3(worldX, worldY + cellSize, -0.05f));
            }
        }

        for (int y = 0; y <= gridHeight; y++) 
        {
            float worldY = gridOrigin.y + y * cellSize;
            for (int x = 0; x < gridWidth; x++)
            {
                if (y > 0 && y < gridHeight && waterCells[x, y - 1] && waterCells[x, y]) continue;
                float worldX = gridOrigin.x + x * cellSize;
                vertices.Add(new Vector3(worldX, worldY, -0.05f));
                vertices.Add(new Vector3(worldX + cellSize, worldY, -0.05f));
            }
        }

        int[] indices = new int[vertices.Count];
        for (int i = 0; i < indices.Length; i++) indices[i] = i;
        gridMesh.SetVertices(vertices);
        gridMesh.SetIndices(indices, MeshTopology.Lines, 0);
        gridMesh.RecalculateBounds();
    }

    private void CreateGhostPreview()
{
    ghostPreview = new GameObject("Building Ghost Preview");
    ghostRenderer = ghostPreview.AddComponent<SpriteRenderer>();

    // Keep the preview visible above regular buildings.
    ghostRenderer.sortingOrder = 100;

    // The ghost is initially hidden.
    ghostPreview.SetActive(false);
}

private void UpdateGhostPreview()
{
    if (ghostPreview == null)
        return;

    bool showGhost = hasHoveredCell && selectedPrefabIndex >= 0;

    if (!showGhost)
    {
        ghostPreview.SetActive(false);
        return;
    }

    GameObject prefab = placeablePrefabs[selectedPrefabIndex];

    if (prefab == null)
    {
        ghostPreview.SetActive(false);
        return;
    }

    // Update the sprite when the selected building changes.
    if (ghostPrefabIndex != selectedPrefabIndex)
    {
        SpriteRenderer prefabRenderer = prefab.GetComponent<SpriteRenderer>();

        if (prefabRenderer == null)
        {
            ghostPreview.SetActive(false);
            return;
        }

        ghostRenderer.sprite = prefab.GetComponent<GridPlaceable>()?.IsStoneBridge == true
            ? SpriteChanger.StoneConnectionSprite(3) : prefabRenderer.sprite;
        ghostRenderer.flipX = prefabRenderer.flipX;
        ghostRenderer.flipY = prefabRenderer.flipY;

        ghostPreview.transform.localScale = prefab.transform.localScale;
        ghostPreview.transform.rotation = prefab.transform.rotation;

        ghostPrefabIndex = selectedPrefabIndex;
    }

    // Match the position used when actually placing the building.
    Vector2Int footprint = GetFootprint(prefab);

    ghostPreview.transform.position = new Vector3(
        gridOrigin.x + (hoveredCell.x + footprint.x * 0.5f) * cellSize,
        gridOrigin.y + (hoveredCell.y + footprint.y * 0.5f) * cellSize,
        prefab.transform.position.z
    );

    ghostRenderer.color = hoveredCellIsValid
        ? validGhostColor
        : invalidGhostColor;

    ghostPreview.SetActive(true);
}

    private void CreatePlacementPreview() 
    {
        GameObject previewObject = new GameObject("Placement Preview");
        MeshFilter meshFilter = previewObject.AddComponent<MeshFilter>();
        previewRenderer = previewObject.AddComponent<MeshRenderer>();
        previewMesh = new Mesh { name = "Placement Preview" };
        meshFilter.sharedMesh = previewMesh;

        Shader shader = Shader.Find("Sprites/Default");
        if (shader == null)
        {
            Debug.LogError("Could not find the Sprites/Default shader for the placement preview.", this);
            return;
        }

        previewMaterial = new Material(shader);
        previewRenderer.sharedMaterial = previewMaterial;
        previewRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        previewRenderer.receiveShadows = false;
        previewObject.SetActive(false);
    }

    private void UpdatePlacementPreview() 
    {
        if (previewRenderer == null || previewMesh == null)
        {
            return;
        }

        bool inspectingDemolition = Keyboard.current != null && (Keyboard.current.leftShiftKey.isPressed || Keyboard.current.rightShiftKey.isPressed);
        bool showPreview = hasHoveredCell && (IsReclaiming || (selectedPrefabIndex >= 0 && !inspectingDemolition));
        previewRenderer.gameObject.SetActive(showPreview);
        if (!showPreview)
        {
            return;
        }

        float left = gridOrigin.x + hoveredCell.x * cellSize;
        float bottom = gridOrigin.y + hoveredCell.y * cellSize;
        float right = left + hoveredFootprint.x * cellSize;
        float top = bottom + hoveredFootprint.y * cellSize;
        previewMesh.vertices = new[]
        {
            new Vector3(left, bottom, -0.02f),
            new Vector3(right, bottom, -0.02f),
            new Vector3(right, top, -0.02f),
            new Vector3(left, top, -0.02f)
        };
        previewMesh.SetIndices(new[] { 0, 1, 1, 2, 2, 3, 3, 0 }, MeshTopology.Lines, 0);
        previewMesh.RecalculateBounds();
        previewMaterial.color = hoveredCellIsValid
            ? validPlacementColor
            : invalidPlacementColor;
    }

    private void SetRoadSprite(GameObject road, Vector2Int cell, Vector2Int footprint, bool cycle)
    {
        Vector2Int rightCell = cell + Vector2Int.right * footprint.x;
        Vector2Int leftCell = cell + Vector2Int.left;
        Vector2Int upCell = cell + Vector2Int.up * footprint.y;
        Vector2Int downCell = cell + Vector2Int.down;
        bool right = false;
        bool left = false;
        bool up = false;
        bool down = false;

        if (IsRoadAt(rightCell))
        {
            right = true;
            if (!cycle) SetRoadSprite(cellOwners[rightCell], rightCell, footprint, true);
        }
        if (IsRoadAt(leftCell))
        {
            left = true;
            if (!cycle) SetRoadSprite(cellOwners[leftCell], leftCell, footprint, true);
        }
        if (IsRoadAt(upCell))
        {
            up = true;
            if (!cycle) SetRoadSprite(cellOwners[upCell], upCell, footprint, true);
        }
        if (IsRoadAt(downCell))
        {
            down = true;
            if (!cycle) SetRoadSprite(cellOwners[downCell], downCell, footprint, true);
        }

        if (road.GetComponent<GridPlaceable>()?.IsBridge == true)
        {
            int connections = (right ? 1 : 0) | (left ? 2 : 0) | (up ? 4 : 0) | (down ? 8 : 0);
            road.GetComponent<SpriteChanger>().ChangeSprite(connections);
            return;
        }

        if ((right && left && up) || (right && left && down) || (right && up && down) || (left && up && down))
        {
            SpriteChanger spriteChanger = road.GetComponent<SpriteChanger>();
            spriteChanger.ChangeSprite(10);
        }
        else if (right && up)
        {
            SpriteChanger spriteChanger = road.GetComponent<SpriteChanger>();
            spriteChanger.ChangeSprite(2);
        }
        else if (right && down)
        {
            SpriteChanger spriteChanger = road.GetComponent<SpriteChanger>();
            spriteChanger.ChangeSprite(3);
        }
        else if (left && up)
        {
            SpriteChanger spriteChanger = road.GetComponent<SpriteChanger>();
            spriteChanger.ChangeSprite(4);
        }
        else if (left && down)
        {
            SpriteChanger spriteChanger = road.GetComponent<SpriteChanger>();
            spriteChanger.ChangeSprite(5);
        }
        else if (right && left)
        {
            SpriteChanger spriteChanger = road.GetComponent<SpriteChanger>();
            spriteChanger.ChangeSprite(0);
        }
        else if (up && down)
        {
            SpriteChanger spriteChanger = road.GetComponent<SpriteChanger>();
            spriteChanger.ChangeSprite(1);
        }
        else if (right)
        {
            SpriteChanger spriteChanger = road.GetComponent<SpriteChanger>();
            spriteChanger.ChangeSprite(6);
        }
        else if (left)
        {
            SpriteChanger spriteChanger = road.GetComponent<SpriteChanger>();
            spriteChanger.ChangeSprite(7);
        }
        else if (up)
        {
            SpriteChanger spriteChanger = road.GetComponent<SpriteChanger>();
            spriteChanger.ChangeSprite(8);
        }
        else if (down)
        {
            SpriteChanger spriteChanger = road.GetComponent<SpriteChanger>();
            spriteChanger.ChangeSprite(9);
        }
        else
        {
            // Restore the default road graphic when its last neighbor is removed.
            road.GetComponent<SpriteChanger>().ChangeSprite(0);
        }
    }

    private void OnValidate() 
    {
        cellSize = Mathf.Max(0.01f, cellSize);
        gridWidth = Mathf.Max(1, gridWidth);
        gridHeight = Mathf.Max(1, gridHeight);
    }
}
