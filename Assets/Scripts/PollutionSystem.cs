using UnityEngine;



public class PollutionSystem : MonoBehaviour
{
    [SerializeField, Min(0)]
    private int naturalDecayPerDay = 7;
    
    [SerializeField] private TimeManager clock;
    
    public int TotalPollution { get; private set; }
    public int LastDailyPollution { get; private set; }

    internal void RestorePollution(CitySave save)
    {
        TotalPollution = save.totalPollution;
        LastDailyPollution = save.lastDailyPollution;
    }

    private void OnEnable()
    {
        if (clock != null)
            clock.Midnight += AddDailyPollution;
    }

    private void OnDisable()
    {
        if (clock != null)
            clock.Midnight -= AddDailyPollution;
    }

    private void AddDailyPollution(int day)
    {
        int dailyTotal = 0;
        var grid = FindAnyObjectByType<GridPlacementSystem>();

        var buildings = FindObjectsByType<BuildingPollution>(
            FindObjectsSortMode.None);

        foreach (var building in buildings)
        {
            if (!building.isActiveAndEnabled)
                continue;
            var placeable = building.GetComponentInParent<GridPlaceable>();
            if (placeable != null && !ApartmentStatsUI.IsServiceActive(grid, placeable)) continue;

            if (building.gameObject.scene != gameObject.scene)
                continue;

            // Midnight supplies the new day; emissions belong to the day just completed.
            dailyTotal += building.GetPollutionForDay(day - 1) - building.GetPollutionRemovalForDay();
        }

        LastDailyPollution = dailyTotal;
        TotalPollution = Mathf.Max(
            0,
            TotalPollution + dailyTotal - naturalDecayPerDay
        );

        Debug.Log(
            $"Day {day}: +{dailyTotal} pollution. " +
            $"Total: {TotalPollution}");
    }
}
