using UnityEngine;

public class GridPlaceable : MonoBehaviour
{
    [SerializeField] private Vector2Int footprint = Vector2Int.one;
    [SerializeField] private BuildingCategory category;
    public BuildingCategory Category => category;
    [SerializeField] private BuildingData definition;
    public BuildingData Definition => definition;
    public bool IsStoneBridge => definition != null && definition.BuildingId == "stone_bridge";
    public bool RequiresWater => IsBridge || (definition != null && definition.BuildingId == "water_park");
    public bool IsBridge => definition != null && (definition.BuildingId == "bridge" || IsStoneBridge);
    public bool IsMayorsOffice => category == BuildingCategory.MayorsOffice ||
        (definition != null && definition.BuildingId == "city_hall");
    public int OfficeLevel { get; private set; } = 1;
    public const int OfficeUpgradeCost = 750;
    public const int OfficeUpgradePopulation = 50;
    public const int OfficeLevelThreeCost = 3000;
    public const int OfficeLevelThreePopulation = 150;
    public const int OfficeLevelFourCost = 10_000;
    public const int OfficeLevelFourPopulation = 200;
    public const int MaxOfficeLevel = 4;
    public const int BridgeUpgradeCost = 100;
    internal void UpgradeBridgeDefinition(BuildingData stone) => definition = stone;

    internal int NextOfficeUpgradeCost => OfficeLevel switch
    {
        1 => OfficeUpgradeCost,
        2 => OfficeLevelThreeCost,
        _ => OfficeLevelFourCost
    };
    internal int NextOfficeUpgradePopulation => OfficeLevel switch
    {
        1 => OfficeUpgradePopulation,
        2 => OfficeLevelThreePopulation,
        _ => OfficeLevelFourPopulation
    };

    public bool CanUpgradeOffice(CurrencySystem wallet) =>
        IsMayorsOffice && OfficeLevel < MaxOfficeLevel && IsOperational &&
        (GameState.Instance?.Population ?? 0) >= NextOfficeUpgradePopulation &&
        wallet != null && wallet.CanAfford(NextOfficeUpgradeCost);

    public bool TryUpgradeOffice(CurrencySystem wallet)
    {
        if (!CanUpgradeOffice(wallet)) return false;
        int level = OfficeLevel + 1;
        var sprite = LoadOfficeSprite(level);
        var renderer = GetComponent<SpriteRenderer>();
        if (sprite == null || renderer == null || renderer.sprite == null || !wallet.TrySpend(NextOfficeUpgradeCost)) return false;
        ApplyOfficeUpgrade(renderer, sprite, level);
        return true;
    }

    internal void RestoreOfficeLevel(int level)
    {
        if (!IsMayorsOffice || level <= OfficeLevel || level > MaxOfficeLevel) return;
        var renderer = GetComponent<SpriteRenderer>();
        var sprite = LoadOfficeSprite(level);
        if (renderer != null && renderer.sprite != null && sprite != null)
            ApplyOfficeUpgrade(renderer, sprite, level);
    }

    internal static Sprite LoadOfficeSprite(int level) =>
        Resources.Load<Sprite>($"MayorsOfficeLevel{level}") ??
        (level == 4 ? Resources.Load<Sprite>("MayorsOfficeLevel3") : null);

    private void ApplyOfficeUpgrade(SpriteRenderer renderer, Sprite sprite, int level)
    {
        OfficeLevel = level;
        Vector3 size = renderer.sprite.bounds.size;
        Vector3 scale = transform.localScale;
        renderer.sprite = sprite;
        transform.localScale = new Vector3(scale.x * size.x / sprite.bounds.size.x,
            scale.y * size.y / sprite.bounds.size.y, scale.z);
    }
    public bool IsRoad => definition != null && (definition.BuildingId == "road" || IsBridge);
    [Header("Placement Limits")]
[Tooltip("Maximum number of this building allowed. 0 means unlimited.")]
[SerializeField, Min(0)] private int maxAllowed = 0;

public int MaxAllowed => maxAllowed;
[Tooltip("Unique ID shared by all instances of this building type.")]
[SerializeField] private string buildingTypeId;

public string BuildingTypeId => buildingTypeId;
    [Tooltip("Population contributed while this house is active. Use 0 for non-housing buildings.")]
    [SerializeField, Min(0)] private int residentsProvided;
    public bool IsTemporarilyUnavailable { get; private set; }
    public bool IsDamaged => TryGetComponent<DisasterDamage>(out var damage) && damage.IsDamaged;
    public bool IsOperational => !IsTemporarilyUnavailable && !IsDamaged && !PowerDisabled && !IndustrialFireDisabled;
    internal bool IndustrialFireDisabled { get; set; }
    internal bool PowerLinesUnfixed { get; set; }
    internal bool PowerDisabled { get; set; }
    internal bool OutageHappinessPenalty { get; set; }
    internal bool HasRoaches { get; set; }
    internal bool CanHavePowerOutage => Definition != null && !IsRoad &&
        Definition.BuildingId is not ("park" or "water_park");
    internal bool IsResidentialBuilding => IsApartment || Category == BuildingCategory.Residential;
    public void SetTemporarilyUnavailable(bool unavailable)
    {
        if (IsTemporarilyUnavailable == unavailable) return;
        IsTemporarilyUnavailable = unavailable;
        // Direct disaster damage keeps its own red/blue tint.
        if (!IsDamaged)
            foreach (var renderer in GetComponentsInChildren<SpriteRenderer>(true))
                renderer.color = unavailable ? new Color32(155, 155, 155, 255) : Color.white;
    }
    public int ResidentsProvided => IsOperational ? Mathf.Max(0, residentsProvided) : 0;

    internal int SavedResidents => residentsProvided;
    internal int WaterIncidentResolvedDay { get; set; }
    internal int WaterIncidentPenalty { get; set; }
    internal const int MachineryEffectDays = 10;
    internal int MachineryProfitPercent { get; set; }
    internal int MachineryProfitStartDay { get; set; }

    internal int MachineryProfitPercentForDay(int day) =>
        IsFactory && MachineryProfitStartDay > 0 && day >= MachineryProfitStartDay &&
        day - MachineryProfitStartDay < MachineryEffectDays ? MachineryProfitPercent : 0;

    internal bool IsFactory => Definition?.BuildingId is "factory" or "solar factory" or "filtered factory" or
        "natural gas factory" or "recycling factory" or "hybrid factory" or "biomass_factory";
    internal bool IsIndustrialHaltTarget => IsFactory || Definition?.BuildingId is "market" or "supermarket";

    internal int WaterIncidentHappinessPenalty(int day) => WaterIncidentResolvedDay <= 0 ? 0 :
        Mathf.Max(0, WaterIncidentPenalty - 15 * Mathf.Clamp(day - WaterIncidentResolvedDay, 0, 7));

    internal void RestoreResidents(int residents, bool foundingApartment)
    {
        residentsProvided = residents;
        IsFoundingApartment = foundingApartment;
    }

    public bool IsApartment => Definition != null &&
        Definition.BuildingId is "apartment" or "larger_apartment" or "green_apartment" or "green_larger_apartment" or
            "recycling_apartments" or "hybrid_energy_apartments";

    public bool IsFoundingApartment { get; private set; }
    [SerializeField, Min(1)] private int constructionDay = 1;
    public int ConstructionDay => constructionDay;
    public void InitializeConstructionDay(int day) => constructionDay = Mathf.Max(1, day);
    private int CurrentSimulationDay => FindAnyObjectByType<TimeManager>()?.SimulationDay ?? 1;
    public static int FoundingBaseHappiness(int day) => 60 + Mathf.Clamp(40 - 5 * Mathf.Max(0, day - 10), 0, 40);
    public int BaseHappiness => IsFoundingApartment ? FoundingBaseHappiness(CurrentSimulationDay) : 60;
    public double UpkeepForDay(int day) => Definition == null ? 0 :
        Definition.BuildingId == "factory" && day - constructionDay < 10 ? 0 : Definition.DailyUpkeep;
    public int HousingCapacity => !IsOperational ? 0 : IsApartment
        ? Mathf.Max(Definition.BuildingId switch
        {
            "hybrid_energy_apartments" => 20,
            "larger_apartment" or "green_larger_apartment" or "recycling_apartments" => 15,
            _ => 10
        }, ResidentsProvided)
        : ResidentsProvided;

    public void InitializeFoundingApartment()
    {
        IsFoundingApartment = true;
        residentsProvided = 8;
    }

    public void InitializeEmptyApartment() => residentsProvided = 0;

    public bool TryAddResident()
    {
        if (!IsOperational || !IsApartment || ResidentsProvided >= HousingCapacity) return false;
        residentsProvided++;
        return true;
    }

    internal int FillVacancies(int count)
    {
        if (!IsApartment || !IsOperational) return 0;
        int added = Mathf.Min(count, HousingCapacity - ResidentsProvided);
        residentsProvided += added;
        return added;
    }

    public void RemoveResidents(int count)
    {
        residentsProvided = Mathf.Max(0, ResidentsProvided - Mathf.Max(0, count));
    }

    private void OnEnable() => GameState.Instance?.RefreshPopulation();
    private void OnDisable() => GameState.Instance?.RefreshPopulation();

    public Vector2Int Footprint => new Vector2Int(
        Mathf.Max(1, footprint.x),
        Mathf.Max(1, footprint.y));

    internal void RestoreLegacyFootprint(Vector2Int savedFootprint)
    {
        Vector3 scale = transform.localScale;
        scale.x *= (float)savedFootprint.x / Footprint.x;
        scale.y *= (float)savedFootprint.y / Footprint.y;
        transform.localScale = scale;
        footprint = savedFootprint;
    }

    private void OnValidate()
    {
        footprint.x = Mathf.Max(1, footprint.x);
        footprint.y = Mathf.Max(1, footprint.y);
    }
}
