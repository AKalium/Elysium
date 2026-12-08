using System;
using System.Collections.Generic;
using UnityEngine;

public enum BuildingCategory { Neither, Residential, Economic, MayorsOffice }

[RequireComponent(typeof(TimeManager))]
[DefaultExecutionOrder(-100)]
public class DailyEconomy : MonoBehaviour
{
    internal const int HybridEnergyRevenueBonus = 5;
    internal const int HybridEnergyRadius = 3;
    [SerializeField] private CurrencySystem currency;
    private TimeManager clock;
    private long standaloneBalance;
    public long Balance => currency != null ? currency.Balance : standaloneBalance;
    public double ExactBalance => currency != null ? currency.ExactBalance : standaloneBalance;
    public long LastIncome => LastReport?.Income ?? 0;
    public double LastUpkeep => LastReport?.Upkeep ?? 0;
    public double LastNet => LastReport?.Net ?? 0;
    public BudgetReport LastReport { get; private set; }
    public event Action<long> BalanceChanged;
    public event Action<BudgetReport> DaySettled;

    private void Awake()
    {
        clock = GetComponent<TimeManager>();
        if (currency == null) currency = FindAnyObjectByType<CurrencySystem>();
        standaloneBalance = CurrencySystem.StartingBalance;
    }
    private void OnEnable()
    {
        clock.Midnight += SettleDay;
        if (currency != null) currency.BalanceChanged += NotifyBalance;
    }
    private void OnDisable()
    {
        if (clock != null) clock.Midnight -= SettleDay;
        if (currency != null) currency.BalanceChanged -= NotifyBalance;
    }
    private void NotifyBalance(int value) => BalanceChanged?.Invoke(value);

    // Both forecasts and payouts use the exact same active-building snapshot.
    public BudgetReport Forecast()
    {
        var counts = new Dictionary<BuildingData, int>();
        var incomes = new Dictionary<BuildingData, long>();
        var upkeeps = new Dictionary<BuildingData, double>();
        var adjustedFactoryIncome = new Dictionary<GridPlaceable, long>();
        var profitAdjustments = new Dictionary<BuildingData, double>();
        int day = clock.SimulationDay;
        var grid = FindAnyObjectByType<GridPlacementSystem>();
        var pollution = FindAnyObjectByType<PollutionSystem>();
        bool waterControls = pollution?.IsWaterCheckupActive(day) == true;
        foreach (var building in FindObjectsByType<GridPlaceable>())
        {
            if (!building.isActiveAndEnabled || building.gameObject.scene != gameObject.scene) continue;
            var data = building.Definition;
            if (data == null) continue;
            int acidRainUpkeep = building.IsRoad ? 0 : pollution?.AcidRainUpkeep ?? 0;
            if (!building.IsOperational && acidRainUpkeep == 0) continue;
            counts.TryGetValue(data, out int count);
            counts[data] = count + 1;
            upkeeps.TryGetValue(data, out double buildingUpkeep);
            upkeeps[data] = buildingUpkeep + acidRainUpkeep + (building.IsOperational ? building.UpkeepForDay(day) : 0);
            incomes.TryAdd(data, 0);
            if (!building.IsOperational) continue;
            int happiness = 0;
            int employed = 0;
            if (building.IsApartment && grid != null &&
                grid.gameObject.scene == building.gameObject.scene)
                ApartmentStatsUI.CalculateHappiness(grid, building, out _, out _,
                    out _, out employed, out _, out _, out happiness);
            if (building.IsApartment)
            {
                int extraBasePay = 0;
                foreach (var workplace in ApartmentStatsUI.GetWorkplaces(grid, building))
                {
                    var employer = workplace.Key.Definition;
                    extraBasePay += workplace.Value * ExtraBasePayPerWorker(employer);
                    incomes.TryGetValue(employer, out long employerIncome);
                    long revenue = GetWorkplaceRevenue(employer, workplace.Value, happiness, waterControls);
                    incomes[employer] = employerIncome + revenue;
                    if (workplace.Key.MachineryProfitPercentForDay(day) != 0)
                    {
                        adjustedFactoryIncome.TryGetValue(workplace.Key, out long factoryIncome);
                        adjustedFactoryIncome[workplace.Key] = factoryIncome + revenue;
                    }
                }
                incomes[data] += GetCitizenIncome(building.ResidentsProvided, employed, happiness, extraBasePay,
                    HasHybridEnergyBonus(grid, building));
            }
        }
        foreach (var entry in adjustedFactoryIncome)
        {
            var factory = entry.Key;
            double profit = Math.Max(0, entry.Value - factory.UpkeepForDay(day));
            profitAdjustments.TryGetValue(factory.Definition, out double adjustment);
            profitAdjustments[factory.Definition] = adjustment +
                profit * factory.MachineryProfitPercentForDay(day) / 100;
        }
        var lines = new List<BudgetReport.Line>();
        double net = 0;
        foreach (var entry in counts)
        {
            long income = incomes[entry.Key];
            double upkeep = upkeeps[entry.Key];
            profitAdjustments.TryGetValue(entry.Key, out double adjustment);
            var line = new BudgetReport.Line(entry.Key.BuildingName, entry.Value, income, upkeep, adjustment);
            lines.Add(line);
            net += line.Net;
        }
        lines.Sort((a, b) => string.Compare(a.Name, b.Name, StringComparison.Ordinal));
        return new BudgetReport(clock.Day + 1, ExactBalance, Math.Max(int.MinValue, Math.Min(int.MaxValue, ExactBalance + net)), lines);
    }

    public static int HappinessRevenueBonusPercent(int happiness)
    {
        if (happiness < 40) return 0;
        return 5 + 4 * ((Math.Min(happiness, 90) - 40) / 10);
    }

    internal static bool HasHybridEnergyBonus(GridPlacementSystem grid, GridPlaceable home)
    {
        if (grid == null || home == null || !home.IsApartment || !home.IsOperational ||
            grid.gameObject.scene != home.gameObject.scene) return false;
        float radius = HybridEnergyRadius * grid.CellSize;
        Vector2 position = home.transform.position;
        foreach (var item in grid.GetPlacedObjects())
        {
            var provider = item.Object.GetComponent<GridPlaceable>();
            if (provider != null && provider.isActiveAndEnabled && provider.IsOperational &&
                provider.Definition?.BuildingId == "hybrid_energy_apartments" &&
                ((Vector2)provider.transform.position - position).sqrMagnitude <= radius * radius)
                return true;
        }
        return false;
    }

    public static long GetCitizenIncome(int residents, int employed, int happiness, int workplaceBonus = 0,
        bool hybridEnergy = false)
    {
        residents = Math.Max(0, residents);
        employed = Math.Max(0, Math.Min(residents, employed));
        long baseIncome = (long)employed * 6 + (residents - employed) + Math.Max(0, workplaceBonus);
        int bonus = HappinessRevenueBonusPercent(happiness);
        int energyMultiplier = hybridEnergy ? 100 + HybridEnergyRevenueBonus : 100;
        // Apply both modifiers before rounding the apartment's resident income.
        return (baseIncome * (100 + bonus) * energyMultiplier + 5_000) / 10_000;
    }

    public static int WorkplaceBonusPerWorker(BuildingData employer)
    {
        if (employer == null) return 0;
        switch (employer.BuildingId)
        {
            case "factory": return 8;
            case "solar factory":
            case "filtered factory": return 11;
            case "natural gas factory": return 13;
            case "recycling factory": return 15;
            case "hybrid factory": return 17;
            case "biomass_factory": return 18;
            case "supermarket": return 16;
            case "market": return 4;
            default: return 0;
        }
    }

    internal static int ExtraBasePayPerWorker(BuildingData employer) => employer?.BuildingId switch
    {
        "recycling factory" => 1,
        "hybrid factory" => 2,
        "biomass_factory" => 4,
        "supermarket" => 3,
        _ => 0
    };

    public static long GetWorkplaceRevenue(BuildingData employer, int workers, int happiness)
        => GetWorkplaceRevenue(employer, workers, happiness, waterControls: false);

    internal static long GetWorkplaceRevenue(BuildingData employer, int workers, int happiness, bool waterControls)
    {
        int extra = WorkplaceBonusPerWorker(employer);
        long earnings = (long)Math.Max(0, workers) * extra;
        int incomePercent = waterControls && employer?.BuildingId is "factory" or "filtered factory" or
            "natural gas factory" ? 90 : 100;
        return (earnings * (100 + HappinessRevenueBonusPercent(happiness)) * incomePercent + 5_000) / 10_000;
    }

    private void SettleDay(int day)
    {
        var forecast = Forecast();
        double opening = ExactBalance;
        if (currency != null) currency.ApplySettlement(forecast.Net);
        else
        {
            standaloneBalance = BudgetReport.ClampBalance(standaloneBalance, forecast.Net);
            BalanceChanged?.Invoke(Balance);
        }
        // Publish only after the shared wallet has received the settlement.
        LastReport = new BudgetReport(day, opening, ExactBalance, forecast.Lines);
    }

    public void CompleteDayReport(string populationSummary)
    {
        if (LastReport == null) return;
        LastReport = new BudgetReport(LastReport.Day, LastReport.OpeningBalance,
            LastReport.ClosingBalance, LastReport.Lines, populationSummary);
        DaySettled?.Invoke(LastReport);
    }
}
