using UnityEngine;



public class PollutionSystem : MonoBehaviour
{
    [SerializeField, Min(0)]
    private int naturalDecayPerDay = 7;
    
    [SerializeField] private TimeManager clock;
    
    public int TotalPollution { get; private set; }
    public int LastDailyPollution { get; private set; }
    internal const int SustainabilityPollutionLimit = 30;
    internal const int SustainabilityGrantDays = 10;
    internal int SustainabilityCleanDays { get; private set; }
    internal bool SustainabilityThresholdExceeded { get; private set; }
    internal bool SustainabilityGrantAvailable { get; set; }
    internal const int AcidRainThreshold = 120;
    internal bool AcidRainLime { get; set; }
    internal bool AcidRainRepeat { get; set; }
    internal int AcidRainHaltDay { get; set; }
    internal int AcidRainIgnoredDay { get; set; }
    internal int AcidRainUpkeep => AcidRainIgnoredDay == clock?.SimulationDay ? 15 : AcidRainLime ? 10 : 0;
    internal int AcidRainHappinessPenalty => AcidRainIgnoredDay == clock?.SimulationDay ? 50 : 0;
    internal bool IndustrialHaltActive => AcidRainHaltDay == clock?.SimulationDay;
    internal const int WaterCheckupDays = 5;
    internal int WaterCheckupThroughDay { get; private set; }
    internal bool IsWaterCheckupActive(int day) => day > 0 && day <= WaterCheckupThroughDay;

    internal void BeginWaterCheckup(int day)
    {
        ReducePollution(20);
        WaterCheckupThroughDay = day + WaterCheckupDays - 1;
    }
    internal int WaterHappinessWithHospital { get; set; }
    internal int WaterHappinessWithoutHospital { get; set; }
    internal int WaterHappinessPenalty => WaterHappinessWithHospital + WaterHappinessWithoutHospital;

    internal void ReducePollution(int amount)
    {
        TotalPollution = Mathf.Max(0, TotalPollution - amount);
        ClearAcidRainBelowThreshold();
    }

    internal void ClearAcidRainBelowThreshold()
    {
        if (TotalPollution >= AcidRainThreshold) return;
        AcidRainLime = false;
        AcidRainRepeat = false;
    }
    internal void AddPollution(int amount)
    {
        TotalPollution = (int)System.Math.Min(int.MaxValue, (long)TotalPollution + amount);
        SustainabilityThresholdExceeded |= TotalPollution > SustainabilityPollutionLimit;
    }

    internal void RecoverWaterHappiness()
    {
        if (TotalPollution >= 50) return;
        WaterHappinessWithHospital = Mathf.Max(0, WaterHappinessWithHospital - 2);
        WaterHappinessWithoutHospital = Mathf.Max(0, WaterHappinessWithoutHospital - 4);
    }

    internal void RestorePollution(CitySave save)
    {
        TotalPollution = save.totalPollution;
        LastDailyPollution = save.lastDailyPollution;
        SustainabilityCleanDays = Mathf.Clamp(save.sustainabilityCleanDays, 0, SustainabilityGrantDays);
        SustainabilityThresholdExceeded = save.sustainabilityThresholdExceeded || TotalPollution > SustainabilityPollutionLimit;
        SustainabilityGrantAvailable = save.sustainabilityGrantAvailable;
        AcidRainLime = save.acidRainLime;
        AcidRainRepeat = save.acidRainRepeat;
        AcidRainHaltDay = save.acidRainHaltDay;
        AcidRainIgnoredDay = save.acidRainIgnoredDay;
        WaterCheckupThroughDay = save.waterPollutionControls && save.waterCheckupThroughDay == 0
            ? save.day + WaterCheckupDays - 1
            : save.waterCheckupThroughDay;
        WaterHappinessWithHospital = Mathf.Clamp(save.waterHappinessWithHospital, 0, 100);
        WaterHappinessWithoutHospital = Mathf.Clamp(save.waterHappinessWithoutHospital, 0, 100);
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
            if (IndustrialHaltActive && placeable != null && placeable.IsIndustrialHaltTarget) continue;
            if (placeable != null && !ApartmentStatsUI.IsServiceActive(grid, placeable)) continue;

            if (building.gameObject.scene != gameObject.scene)
                continue;

            // Midnight supplies the new day; emissions belong to the day just completed.
            dailyTotal += building.GetPollutionForDay(day - 1) - building.GetPollutionRemovalForDay();
        }

        LastDailyPollution = dailyTotal;
        bool cleanDay = !SustainabilityThresholdExceeded && TotalPollution <= SustainabilityPollutionLimit;
        TotalPollution = Mathf.Max(
            0,
            TotalPollution + dailyTotal - naturalDecayPerDay
        );
        SustainabilityThresholdExceeded = TotalPollution > SustainabilityPollutionLimit;
        SustainabilityCleanDays = cleanDay && !SustainabilityThresholdExceeded
            ? Mathf.Min(SustainabilityGrantDays, SustainabilityCleanDays + 1) : 0;
        if (SustainabilityCleanDays >= SustainabilityGrantDays && !SustainabilityGrantAvailable)
        {
            SustainabilityGrantAvailable = true;
            SustainabilityCleanDays = 0;
        }

        Debug.Log(
            $"Day {day}: +{dailyTotal} pollution. " +
            $"Total: {TotalPollution}");
    }
}
