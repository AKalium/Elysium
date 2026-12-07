using UnityEngine;

public enum PollutionTier
{
    CleanEnergy,
    MediumPollution,
    HighPollution
}

public class BuildingPollution : MonoBehaviour
{
    [SerializeField]
    private PollutionTier tier;

    [SerializeField, Min(0)]
    private int pollutionPerDay;

    [SerializeField, Min(0)] private int pollutionRemovalPerDay;
    public int PollutionRemovalPerDay => Mathf.Max(0, pollutionRemovalPerDay);

    public PollutionTier Tier => tier;
    public int PollutionPerDay => Mathf.Max(0, pollutionPerDay);

    public int GetPollutionForDay(int day)
    {
        var building = GetComponent<GridPlaceable>();
        return building?.Definition?.BuildingId switch
        {
            "apartment" or "larger_apartment" => day <= 30 ? 1 : 2,
            "green_apartment" or "green_larger_apartment" => 0,
            "factory" => FactoryPollutionForDay(day),
            "filtered factory" => FilteredFactoryPollutionForDay(day),
            "natural gas factory" => NaturalGasFactoryPollutionForDay(day),
            "recycling factory" => RecyclingFactoryPollutionForDay(day),
            "hybrid factory" => HybridFactoryPollutionForDay(day),
            "biomass_factory" => BiomassFactoryPollutionForDay(day),
            _ => PollutionPerDay
        };
    }

    internal const int InitialFactoryPollution = 8;
    internal const int FirstFactoryPollutionIncreaseDay = 13;
    internal const int FactoryPollutionIncreaseInterval = 3;
    internal const int MaximumFactoryPollution = 17;
    private const int FilteredFactoryReduction = 2;
    internal const int MaximumFactoryPollutionDay = FirstFactoryPollutionIncreaseDay +
        (MaximumFactoryPollution - InitialFactoryPollution - 1) * FactoryPollutionIncreaseInterval;

    public int GetPollutionRemovalForDay()
    {
        var definition = GetComponent<GridPlaceable>()?.Definition;
        int residents = GameState.Instance != null ? GameState.Instance.Population : 0;
        return definition?.BuildingId switch
        {
            "recycling_center" => Mathf.Min(15, residents / 5),
            "resource_recovery_center" => Mathf.Min(24, (residents / 7) * 2),
            _ => PollutionRemovalPerDay
        };
    }

    public static int FactoryPollutionForDay(int day)
    {
        if (day < FirstFactoryPollutionIncreaseDay) return InitialFactoryPollution;
        int increases = 1 + (day - FirstFactoryPollutionIncreaseDay) / FactoryPollutionIncreaseInterval;
        return Mathf.Min(MaximumFactoryPollution, InitialFactoryPollution + increases);
    }

    public static int FilteredFactoryPollutionForDay(int day) =>
        FactoryPollutionForDay(day) - FilteredFactoryReduction;

    private const int InitialNaturalGasPollution = 5;
    private const int FirstNaturalGasIncreaseDay = 16;
    private const int NaturalGasIncreaseInterval = 4;
    private const int MaximumNaturalGasPollution = 15;

    public static int NaturalGasFactoryPollutionForDay(int day)
    {
        if (day < FirstNaturalGasIncreaseDay) return InitialNaturalGasPollution;
        int increases = 1 + (day - FirstNaturalGasIncreaseDay) / NaturalGasIncreaseInterval;
        return Mathf.Min(MaximumNaturalGasPollution, InitialNaturalGasPollution + increases);
    }

    internal static int RecyclingFactoryPollutionForDay(int day) =>
        day < 31 ? 4 : Mathf.Min(14, 5 + (day - 31) / 4);

    internal static int HybridFactoryPollutionForDay(int day) =>
        day < 41 ? 3 : Mathf.Min(13, 4 + (day - 41) / 5);

    internal static int BiomassFactoryPollutionForDay(int day) =>
        day <= 50 ? 2 : Mathf.Min(12, 3 + (day - 51) / 6);
}
