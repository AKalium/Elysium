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
            "factory" => FactoryPollutionForDay(day),
            "filtered factory" => FilteredFactoryPollutionForDay(day),
            "natural gas factory" => NaturalGasFactoryPollutionForDay(day),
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
        if (definition != null && definition.BuildingId == "recycling_center")
        {
            int residentialCount = GameState.Instance != null
                ? GameState.Instance.ResidentialCount
                : 0;
            return residentialCount / 3;
        }
        return Mathf.Max(0, pollutionRemovalPerDay);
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
}