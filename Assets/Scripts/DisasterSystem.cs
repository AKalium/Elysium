using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using TMPro;

/// <summary>Schedules in-scene Dawny cutscenes for disasters, milestones, and new city rules.</summary>
internal enum BuildingIncidentKind
{
    WaterFailure, MachineryFailure, PollutedWater, PowerOutage, RoachInfestation, AcidRain,
    HousingCrisis, SustainabilityGrant, ApartmentFire, IndustrialFire, Investment, InvestmentScandal
}

public sealed class DisasterSystem : MonoBehaviour
{
    private const string DawnyPreference = "Elysium.DawnyNotifications";
    internal static bool DawnyNotificationsEnabled => PlayerPrefs.GetInt(DawnyPreference, 1) != 0;

    internal static void ToggleDawnyNotifications()
    {
        PlayerPrefs.SetInt(DawnyPreference, DawnyNotificationsEnabled ? 0 : 1);
        PlayerPrefs.Save();
    }

    private static readonly int[] PopulationMilestones = { 25, 50, 100 };

    public const int FirstDisasterDay = 16;
    internal const int FirstRandomEventDay = 11;
    internal const int FirstIndustrialFireDay = 30;
    private const int FirstDisasterTestDay = 8;
    public const int FloodPollutionThreshold = 100;
    public const int FirePollutionThreshold = 150;

    public static bool MeetsNaturalDisasterThreshold(DisasterKind kind, int day, int totalPollution) =>
        day >= FirstDisasterDay && totalPollution >=
        (kind == DisasterKind.Fire ? FirePollutionThreshold : FloodPollutionThreshold);
    [SerializeField] private TimeManager clock;
    [SerializeField] private PollutionSystem pollution;
    [SerializeField] private GridPlacementSystem grid;
    [SerializeField] private IntroDialogue dialoguePrefab;
    [SerializeField] private Texture2D[] idleForms;
    [SerializeField] private Texture2D[] talkingForms;
    [SerializeField] private Rect[] portraitUVs = {
        new Rect(0.06f, 0, 0.45f, 0.92f),
        new Rect(0.53f, 0, 0.44f, 0.92f),
        new Rect(0.51f, 0, 0.37f, 1f) };
    [SerializeField, Range(0, 1)] private float dailyChance = 0.1f;
    [SerializeField, Min(0)] private int cooldownDays = 3;
    [SerializeField] private bool enableTestKeys = true;
    [SerializeField, Min(0.01f)] private float fadeSeconds = 2f;
    private int lastDisasterDay = -1000;
    private bool pendingDailyRoll;
    private const int InspectionCost = 50;
    private const int TemporaryRepairCost = 20;
    private const int ImportMachinesCost = 80;
    private const int FixMachinesCost = 50;
    private const int WaterCheckupCost = 150;
    private const int DrinkingWaterCost = 200;
    private const int PowerLineRepairCost = 80;
    private const int TemporaryBatteriesCost = 30;
    private const int CitywideRoachCleanupCost = 200;
    private const int LocalPestControlCost = 50;
    private const int AcidRainLimeCost = 300;
    private const int HousingFundCost = 10;
    private const int HousingFundChance = 70;
    private const int HousingSubsidyChance = 30;
    private const int SustainabilityGrantAmount = 500;
    private const int FirefighterCost = 50;
    private const int ImprovisedFireResponseCost = 200;
    private const int GreenApartmentFireResponseCost = 150;
    private const int IndustrialFirefighterCost = 100;
    private const int FullInvestmentAmount = 500;
    private const int LimitedInvestmentAmount = 250;
    private const int InvestmentReviewDays = 5;
    private const int StandardIncidentWeight = 4;
    private const string ImprovisedFireResponseName = "Put out the fire (not exactly professionally)";

    private static int GetImprovisedFireResponseCost(GridPlaceable apartment) =>
        apartment?.Definition?.BuildingId is "green_apartment" or "green_larger_apartment"
            ? GreenApartmentFireResponseCost : ImprovisedFireResponseCost;
    private const int ImportedMachinesBonus = 10;
    private const int BrokenMachinesPenalty = -30;
    private const int InspectionDays = 30;
    private const int BaseRandomEventChance = 10;
    private const int RandomEventChanceStep = 3;
    private const int MaximumMissedRandomEventRolls = (100 - BaseRandomEventChance) / RandomEventChanceStep;
    private int missedRandomEventRolls;
    private int waterInspectionsThroughDay;
    private int incidentDay;
    private readonly List<CitySave.PendingIncident> queuedIncidents = new();
    private readonly List<CitySave.InvestmentReview> investmentReviews = new();
    private readonly List<int> unacknowledgedInvestmentLosses = new();
    private BuildingIncidentKind incidentKind;
    private bool roachesEradicated;
    private bool incidentPanelClosed;
    private Vector2Int incidentAnchor;
    private bool ownsPause;
    private bool previousPaused;
    private float previousTimeScale;
    private GameObject overlay;
    private IntroDialogue conversation;
    private int milestonesReached;
    private int milestonesShown;
    private int cityRuleAnnouncementsShown;
    public static bool IsCutsceneOpen { get; private set; }
    public string LastSummary { get; private set; }
    private float summaryUntil;

    internal void CaptureSchedule(CitySave save)
    {
        RecordPopulationMilestones();
        save.lastDisasterDay = lastDisasterDay;
        save.pendingDisasterRoll = pendingDailyRoll;
        save.missedRandomEventRolls = missedRandomEventRolls;
        save.waterInspectionsThroughDay = waterInspectionsThroughDay;
        save.waterIncidentDay = incidentDay;
        save.waterIncidentPanelClosed = incidentPanelClosed;
        save.machineryIncident = incidentKind == BuildingIncidentKind.MachineryFailure;
        save.pollutedWaterIncident = incidentKind == BuildingIncidentKind.PollutedWater;
        save.powerOutageIncident = incidentKind == BuildingIncidentKind.PowerOutage;
        save.roachIncident = incidentKind == BuildingIncidentKind.RoachInfestation;
        save.acidRainIncident = incidentKind == BuildingIncidentKind.AcidRain;
        save.housingCrisisIncident = incidentKind == BuildingIncidentKind.HousingCrisis;
        save.sustainabilityGrantIncident = incidentKind == BuildingIncidentKind.SustainabilityGrant;
        save.apartmentFireIncident = incidentKind == BuildingIncidentKind.ApartmentFire;
        save.industrialFireIncident = incidentKind == BuildingIncidentKind.IndustrialFire;
        save.investmentIncident = incidentKind == BuildingIncidentKind.Investment;
        save.investmentScandalIncident = incidentKind == BuildingIncidentKind.InvestmentScandal;
        save.investmentReviews = new List<CitySave.InvestmentReview>(investmentReviews);
        save.unacknowledgedInvestmentLosses = new List<int>(unacknowledgedInvestmentLosses);
        save.queuedIncidents = new List<CitySave.PendingIncident>(queuedIncidents);
        save.roachesEradicated = roachesEradicated;
        save.waterIncidentAnchor = incidentAnchor;
        save.populationMilestonesReached = milestonesReached;
        save.populationMilestonesShown = milestonesShown;
        save.cityRuleAnnouncementsShown = cityRuleAnnouncementsShown;
        save.usesDay16AnnouncementOrder = true;
        save.usesDay11AnnouncementOrder = true;
    }

    internal void RestoreSchedule(CitySave save)
    {
        lastDisasterDay = save.lastDisasterDay;
        pendingDailyRoll = save.pendingDisasterRoll;
        missedRandomEventRolls = Mathf.Clamp(save.missedRandomEventRolls, 0, MaximumMissedRandomEventRolls);
        waterInspectionsThroughDay = save.waterInspectionsThroughDay;
        incidentDay = save.waterIncidentDay == save.day ? save.waterIncidentDay : 0;
        incidentPanelClosed = save.waterIncidentPanelClosed;
        roachesEradicated = save.roachesEradicated;
        incidentKind = save.investmentScandalIncident ? BuildingIncidentKind.InvestmentScandal :
            save.investmentIncident ? BuildingIncidentKind.Investment :
            save.industrialFireIncident ? BuildingIncidentKind.IndustrialFire :
            save.apartmentFireIncident ? BuildingIncidentKind.ApartmentFire :
            save.sustainabilityGrantIncident ? BuildingIncidentKind.SustainabilityGrant :
            save.housingCrisisIncident ? BuildingIncidentKind.HousingCrisis :
            save.acidRainIncident ? BuildingIncidentKind.AcidRain :
            save.roachIncident ? BuildingIncidentKind.RoachInfestation :
            save.powerOutageIncident ? BuildingIncidentKind.PowerOutage :
            save.pollutedWaterIncident ? BuildingIncidentKind.PollutedWater :
            save.machineryIncident ? BuildingIncidentKind.MachineryFailure : BuildingIncidentKind.WaterFailure;
        incidentAnchor = save.waterIncidentAnchor;
        queuedIncidents.Clear();
        if (save.queuedIncidents != null) queuedIncidents.AddRange(save.queuedIncidents);
        investmentReviews.Clear();
        if (save.investmentReviews != null) investmentReviews.AddRange(save.investmentReviews);
        unacknowledgedInvestmentLosses.Clear();
        if (save.unacknowledgedInvestmentLosses != null)
            unacknowledgedInvestmentLosses.AddRange(save.unacknowledgedInvestmentLosses);
        if (incidentDay == 0) ShowNextIncident();
        milestonesReached = Mathf.Clamp(save.populationMilestonesReached, 0, PopulationMilestones.Length);
        milestonesShown = Mathf.Clamp(save.populationMilestonesShown, 0, milestonesReached);
        cityRuleAnnouncementsShown = Mathf.Clamp(save.cityRuleAnnouncementsShown, 0, CityRuleChanges.Announcements.Length);
        // Older saves counted the day 8 disaster notice before the factory notice.
        if (!save.usesDay16AnnouncementOrder && save.day < FirstDisasterDay && cityRuleAnnouncementsShown >= 3)
            cityRuleAnnouncementsShown--;
        else if (save.usesDay16AnnouncementOrder && !save.usesDay11AnnouncementOrder && cityRuleAnnouncementsShown == 3)
            cityRuleAnnouncementsShown = 2;
        if (save.day < CityRuleChanges.FullMissingServicePenaltyDay)
            cityRuleAnnouncementsShown = Mathf.Min(cityRuleAnnouncementsShown, CityRuleChanges.Announcements.Length - 1);
    }

    private void Awake()
    {
        if (clock == null) clock = FindAnyObjectByType<TimeManager>();
        if (pollution == null) pollution = FindAnyObjectByType<PollutionSystem>();
        if (grid == null) grid = FindAnyObjectByType<GridPlacementSystem>();
    }
    private void OnEnable()
    {
        if (clock == null) return;
        clock.DayEnding += ResolveUnansweredDayEffects;
        clock.DayStarted += BeginDay;
    }

    private void OnDisable()
    {
        if (clock != null)
        {
            clock.DayEnding -= ResolveUnansweredDayEffects;
            clock.DayStarted -= BeginDay;
        }
        StopAllCoroutines();
        if (conversation != null) Destroy(conversation.gameObject);
        if (overlay != null) Destroy(overlay);
        ReleasePause();
    }
    private void BeginDay(int day)
    {
        pollution?.RecoverWaterHappiness();
        pollution?.ClearAcidRainBelowThreshold();
        while (incidentDay > 0 && incidentDay < day) IgnoreIncident(day);
        pendingDailyRoll = true;
        if (grid == null) return;
        ReviewInvestments(day);
        QueueInvestmentScandal();
        if (pollution?.SustainabilityGrantAvailable == true)
        {
            var offices = FindIncidentTargets(BuildingIncidentKind.SustainabilityGrant);
            if (offices.Count > 0) StartBuildingIncident(offices, BuildingIncidentKind.SustainabilityGrant);
        }
        if (grid.HousingShortageDays >= GridPlacementSystem.HousingCrisisDays)
        {
            var offices = FindIncidentTargets(BuildingIncidentKind.HousingCrisis);
            if (offices.Count > 0)
            {
                StartBuildingIncident(offices, BuildingIncidentKind.HousingCrisis);
                grid.HousingShortageDays = 0;
            }
        }
        foreach (var placement in grid.GetPlacedObjects())
        {
            var building = placement.Object.GetComponent<GridPlaceable>();
            if (building == null) continue;
            building.IndustrialFireDisabled = false;
            if (!building.PowerLinesUnfixed) continue;
            building.PowerDisabled = false;
            OpenBuildingIncident(placement.Anchor, BuildingIncidentKind.PowerOutage);
        }
        if (pollution?.AcidRainRepeat != true) return;
        var cityHalls = FindIncidentTargets(BuildingIncidentKind.AcidRain);
        if (cityHalls.Count == 0) return;
        StartBuildingIncident(cityHalls, BuildingIncidentKind.AcidRain);
    }

    private void ReviewInvestments(int day)
    {
        if (pollution == null || grid.Wallet == null) return;
        while (investmentReviews.Count > 0 && investmentReviews[0].dueDay <= day)
        {
            var review = investmentReviews[0];
            investmentReviews.RemoveAt(0);
            int increase = pollution.TotalPollution - review.initialPollution;
            int adjustment = increase > 30 ? -500 : increase > 10 ? -250 : increase <= 0 ? 250 : 0;
            if (adjustment == 0) continue;
            grid.Wallet.ApplySettlement(adjustment);
            if (adjustment < 0) unacknowledgedInvestmentLosses.Add(-adjustment);
        }
    }

    private void QueueInvestmentScandal()
    {
        if (unacknowledgedInvestmentLosses.Count == 0 ||
            (incidentDay > 0 && IsInvestmentScandal) ||
            queuedIncidents.Exists(incident => incident.kind == BuildingIncidentKind.InvestmentScandal)) return;
        var offices = FindIncidentTargets(BuildingIncidentKind.InvestmentScandal);
        if (offices.Count > 0) StartBuildingIncident(offices, BuildingIncidentKind.InvestmentScandal);
    }

    private void ResolveUnansweredDayEffects()
    {
        if (incidentDay != clock.Day) return;
        for (int i = queuedIncidents.Count - 1; i >= 0; i--)
        {
            var incident = queuedIncidents[i];
            if (!RequiresEndOfDaySettlement(incident.kind)) continue;
            queuedIncidents.RemoveAt(i);
            ApplyIncidentDefault(incident.kind, incident.anchor, clock.Day);
        }
        if (RequiresEndOfDaySettlement(incidentKind)) IgnoreIncident(clock.Day);
    }

    private static bool RequiresEndOfDaySettlement(BuildingIncidentKind kind) =>
        kind is BuildingIncidentKind.PowerOutage or BuildingIncidentKind.AcidRain or BuildingIncidentKind.IndustrialFire;

    private bool WaterInspectionsActive => clock.Day <= waterInspectionsThroughDay;

    internal string DescribeCityEffects(out bool recurring)
    {
        var effects = new List<string>();
        var repeats = new List<string>();
        if (clock != null && WaterInspectionsActive)
            effects.Add($"Water inspections block water events through day {waterInspectionsThroughDay}.");
        if (clock != null && pollution?.IsWaterCheckupActive(clock.Day) == true)
            effects.Add($"Water checkup cuts Tier 1 and 2 factory income by 10% through day {pollution.WaterCheckupThroughDay}.");
        if (pollution != null)
        {
            if (pollution.WaterHappinessPenalty > 0)
            {
                int recovery = (pollution.WaterHappinessWithHospital > 0 ? 2 : 0) +
                    (pollution.WaterHappinessWithoutHospital > 0 ? 4 : 0);
                effects.Add($"Polluted water reduces citywide happiness by {pollution.WaterHappinessPenalty}. Recovers by up to {recovery} per day below 50 pollution.");
            }
            if (pollution.AcidRainUpkeep == 10)
                effects.Add("Acid rain treatment adds $10 upkeep per building until pollution drops below 120.");
            if (pollution.AcidRainUpkeep == 15)
                effects.Add("Acid rain adds $15 upkeep per building and reduces citywide happiness by 50 today.");
            if (pollution.IndustrialHaltActive)
                effects.Add("Factories and markets earn no revenue and emit no pollution today.");
            if (pollution.AcidRainRepeat)
                repeats.Add("Acid rain returns at City Hall if the next day's pollution is above 120.");
        }
        if (roachesEradicated)
            effects.Add("Citywide pest control prevents natural roach infestations for the rest of the game.");
        if (grid != null)
        {
            if (grid.ApartmentDiscounts > 0)
                effects.Add($"Housing subsidies available: {grid.ApartmentDiscounts}. Each saves ${GridPlacementSystem.HousingDiscount} on a new apartment.");
            foreach (var placement in grid.GetPlacedObjects())
            {
                var building = placement.Object.GetComponent<GridPlaceable>();
                if (building == null || !building.PowerLinesUnfixed) continue;
                var cell = placement.Anchor;
                repeats.Add($"Power outage at {building.Definition?.BuildingName} ({cell.x}, {cell.y}) returns each day until repaired.");
            }
        }
        recurring = repeats.Count > 0;
        string current = effects.Count == 0 ? "No active citywide effects." : string.Join("\n\n", effects);
        string recurrent = recurring ? string.Join("\n\n", repeats) : "No recurring events.";
        return $"<b>Active citywide effects</b>\n{current}\n\n<b>Recurring events</b>\n{recurrent}";
    }
    private bool IsMachineryIncident => incidentKind == BuildingIncidentKind.MachineryFailure;
    private bool IsPollutedWaterIncident => incidentKind == BuildingIncidentKind.PollutedWater;
    private bool IsPowerOutage => incidentKind == BuildingIncidentKind.PowerOutage;
    private bool IsRoachInfestation => incidentKind == BuildingIncidentKind.RoachInfestation;
    private bool IsSustainabilityGrant => incidentKind == BuildingIncidentKind.SustainabilityGrant;
    private bool IsApartmentFire => incidentKind == BuildingIncidentKind.ApartmentFire;
    private bool IsIndustrialFire => incidentKind == BuildingIncidentKind.IndustrialFire;
    private bool IsFireIncident => IsApartmentFire || IsIndustrialFire;
    private bool IsInvestment => incidentKind == BuildingIncidentKind.Investment;
    private bool IsInvestmentScandal => incidentKind == BuildingIncidentKind.InvestmentScandal;
    private bool HasSingleIncidentChoice => IsSustainabilityGrant || IsInvestmentScandal;
    private bool HasTwoIncidentChoices => IsFireIncident || IsInvestment;
    private int CurrentInvestmentLoss => unacknowledgedInvestmentLosses.Count > 0 ? unacknowledgedInvestmentLosses[0] : 0;
    private bool IsAcidRain => incidentKind == BuildingIncidentKind.AcidRain;

    private bool HasHospital()
    {
        foreach (var placement in grid.GetPlacedObjects())
            if (placement.Object.GetComponent<GridPlaceable>()?.Definition?.BuildingId == "hospital")
                return true;
        return false;
    }

    private GridPlaceable IncidentBuilding()
        => incidentDay > 0 ? FindIncidentBuilding(incidentKind, incidentAnchor) : null;

    private GridPlaceable FindIncidentBuilding(BuildingIncidentKind kind, Vector2Int anchor)
    {
        var building = grid != null ? grid.BuildingAt(anchor) : null;
        if (building == null) return null;
        bool matches = kind switch
        {
            BuildingIncidentKind.PollutedWater or BuildingIncidentKind.AcidRain or BuildingIncidentKind.HousingCrisis or
                BuildingIncidentKind.SustainabilityGrant or BuildingIncidentKind.Investment or
                BuildingIncidentKind.InvestmentScandal => building.IsMayorsOffice,
            BuildingIncidentKind.MachineryFailure or BuildingIncidentKind.IndustrialFire => building.IsFactory,
            BuildingIncidentKind.PowerOutage => building.CanHavePowerOutage,
            _ => building.IsApartment
        };
        return matches ? building : null;
    }

    private void IgnoreIncident(int day)
    {
        ApplyIncidentDefault(incidentKind, incidentAnchor, day);
        ShowNextIncident();
    }

    private void ApplyIncidentDefault(BuildingIncidentKind kind, Vector2Int anchor, int day)
    {
        var building = FindIncidentBuilding(kind, anchor);
        if (building == null) return;
        if (kind == BuildingIncidentKind.IndustrialFire)
        {
            ResolveIndustrialFire(building, firefighters: false);
            return;
        }
        if (kind == BuildingIncidentKind.ApartmentFire)
        {
            grid.Wallet.ApplySettlement(-GetImprovisedFireResponseCost(building));
            ResolveApartmentFire(building, firefighters: false);
            return;
        }
        if (kind is BuildingIncidentKind.HousingCrisis or BuildingIncidentKind.SustainabilityGrant or
            BuildingIncidentKind.Investment or BuildingIncidentKind.InvestmentScandal) return;
        if (kind == BuildingIncidentKind.AcidRain)
        {
            pollution.AcidRainIgnoredDay = day;
            pollution.AcidRainRepeat = true;
            return;
        }
        if (kind == BuildingIncidentKind.RoachInfestation)
        {
            building.HasRoaches = true;
            return;
        }
        if (kind == BuildingIncidentKind.PowerOutage)
        {
            if (building.IsMayorsOffice)
            {
                grid.Wallet.ApplySettlement(-PowerLineRepairCost);
                building.PowerLinesUnfixed = false;
            }
            else if (building.IsResidentialBuilding)
                building.OutageHappinessPenalty = true;
            else
                building.PowerDisabled = true;
            return;
        }
        if (kind == BuildingIncidentKind.PollutedWater)
        {
            if (HasHospital())
                pollution.WaterHappinessWithHospital = Mathf.Min(100, pollution.WaterHappinessWithHospital + 10);
            else
                pollution.WaterHappinessWithoutHospital = Mathf.Min(100, pollution.WaterHappinessWithoutHospital + 20);
            return;
        }
        if (kind == BuildingIncidentKind.MachineryFailure)
        {
            building.MachineryProfitPercent = BrokenMachinesPenalty;
            building.MachineryProfitStartDay = day;
            return;
        }
        building.WaterIncidentPenalty = Mathf.Min(100, building.WaterIncidentHappinessPenalty(day) + 50);
        building.WaterIncidentResolvedDay = day;
        building.RemoveResidents(1);
        GameState.Instance?.RefreshPopulation();
    }

    internal void CancelIncidentFor(GameObject building)
    {
        queuedIncidents.RemoveAll(incident => FindIncidentBuilding(incident.kind, incident.anchor)?.gameObject == building);
        var target = IncidentBuilding();
        if (target != null && target.gameObject == building) ShowNextIncident();
    }

    private void RollBuildingIncident()
    {
        var eligible = new List<(BuildingIncidentKind Kind, List<Vector2Int> Targets)>();
        foreach (var kind in new[] { BuildingIncidentKind.WaterFailure, BuildingIncidentKind.MachineryFailure,
            BuildingIncidentKind.PollutedWater, BuildingIncidentKind.PowerOutage, BuildingIncidentKind.RoachInfestation,
            BuildingIncidentKind.AcidRain, BuildingIncidentKind.ApartmentFire, BuildingIncidentKind.IndustrialFire,
            BuildingIncidentKind.Investment })
        {
            if (kind == BuildingIncidentKind.AcidRain && pollution?.AcidRainRepeat == true) continue;
            var targets = FindIncidentTargets(kind);
            if (targets.Count > 0) eligible.Add((kind, targets));
        }
        if (eligible.Count == 0) return;
        int chance = BaseRandomEventChance + missedRandomEventRolls * RandomEventChanceStep;
        if (Random.Range(0, 100) >= chance)
        {
            missedRandomEventRolls++;
            return;
        }
        missedRandomEventRolls = 0;
        int totalWeight = 0;
        foreach (var entry in eligible) totalWeight += IncidentWeight(entry.Kind);
        int pick = Random.Range(0, totalWeight);
        var selected = eligible[0];
        foreach (var entry in eligible)
        {
            pick -= IncidentWeight(entry.Kind);
            if (pick >= 0) continue;
            selected = entry;
            break;
        }
        bool waterEvent = selected.Kind is BuildingIncidentKind.WaterFailure or BuildingIncidentKind.PollutedWater;
        if (!waterEvent || !WaterInspectionsActive)
            StartBuildingIncident(selected.Targets, selected.Kind);
    }

    private static int IncidentWeight(BuildingIncidentKind kind) =>
        kind == BuildingIncidentKind.IndustrialFire ? 1 : StandardIncidentWeight;

    internal bool TryForceBuildingIncident(BuildingIncidentKind kind)
    {
        if (clock == null) return false;
        var candidates = FindIncidentTargets(kind, forced: true);
        if (candidates.Count == 0) return false;
        pendingDailyRoll = false;
        missedRandomEventRolls = 0;
        Vector2Int anchor = candidates[Random.Range(0, candidates.Count)];
        if (incidentDay > 0 && (incidentKind != kind || incidentAnchor != anchor))
            queuedIncidents.Insert(0, new CitySave.PendingIncident { kind = incidentKind, anchor = incidentAnchor });
        queuedIncidents.RemoveAll(incident => incident.kind == kind && incident.anchor == anchor);
        SetCurrentIncident(anchor, kind, clock.Day);
        if (kind == BuildingIncidentKind.PowerOutage) grid.BuildingAt(anchor).PowerLinesUnfixed = true;
        if (kind == BuildingIncidentKind.SustainabilityGrant && pollution != null)
            pollution.SustainabilityGrantAvailable = true;
        return true;
    }

    private List<Vector2Int> FindIncidentTargets(BuildingIncidentKind kind, bool forced = false)
    {
        var candidates = new List<Vector2Int>();
        if (grid == null) return candidates;
        if (!forced && kind == BuildingIncidentKind.IndustrialFire && clock.Day < FirstIndustrialFireDay) return candidates;
        if (kind == BuildingIncidentKind.RoachInfestation && roachesEradicated && !forced) return candidates;
        if (kind == BuildingIncidentKind.Investment && pollution == null) return candidates;
        if (kind == BuildingIncidentKind.AcidRain && (pollution == null ||
            (!forced && (pollution.AcidRainLime || pollution.TotalPollution <= PollutionSystem.AcidRainThreshold))))
            return candidates;
        if (kind == BuildingIncidentKind.PollutedWater && (pollution == null || (!forced && pollution.TotalPollution <= 50)))
            return candidates;
        foreach (var placement in grid.GetPlacedObjects())
        {
            var building = placement.Object.GetComponent<GridPlaceable>();
            if (building == null || (!forced && (!building.isActiveAndEnabled || !building.IsOperational))) continue;
            bool eligible = kind switch
            {
                BuildingIncidentKind.PollutedWater or BuildingIncidentKind.AcidRain or BuildingIncidentKind.HousingCrisis or
                    BuildingIncidentKind.SustainabilityGrant or BuildingIncidentKind.Investment or
                    BuildingIncidentKind.InvestmentScandal => building.IsMayorsOffice,
                BuildingIncidentKind.MachineryFailure => building.IsFactory && (forced || building.MachineryProfitPercentForDay(clock.Day) == 0),
                BuildingIncidentKind.PowerOutage => building.CanHavePowerOutage && (forced || !building.PowerLinesUnfixed),
                BuildingIncidentKind.RoachInfestation => building.IsApartment,
                BuildingIncidentKind.ApartmentFire => building.IsApartment,
                BuildingIncidentKind.IndustrialFire => building.IsFactory,
                _ => building.IsApartment && (forced || building.ResidentsProvided > 0)
            };
            if (eligible)
                candidates.Add(placement.Anchor);
        }
        return candidates;
    }

    private void StartBuildingIncident(List<Vector2Int> candidates, BuildingIncidentKind kind)
        => OpenBuildingIncident(candidates[Random.Range(0, candidates.Count)], kind);

    private void OpenBuildingIncident(Vector2Int anchor, BuildingIncidentKind kind)
    {
        if (kind == BuildingIncidentKind.PowerOutage) grid.BuildingAt(anchor).PowerLinesUnfixed = true;
        if (incidentDay == 0) SetCurrentIncident(anchor, kind, clock.Day);
        else queuedIncidents.Add(new CitySave.PendingIncident { kind = kind, anchor = anchor });
    }

    private void SetCurrentIncident(Vector2Int anchor, BuildingIncidentKind kind, int day)
    {
        incidentAnchor = anchor;
        incidentDay = day;
        incidentKind = kind;
        incidentPanelClosed = false;
    }

    private void ShowNextIncident()
    {
        int day = incidentDay > 0 ? incidentDay : clock.Day;
        incidentDay = 0;
        while (queuedIncidents.Count > 0)
        {
            var next = queuedIncidents[0];
            queuedIncidents.RemoveAt(0);
            if (FindIncidentBuilding(next.kind, next.anchor) == null) continue;
            SetCurrentIncident(next.anchor, next.kind, day);
            return;
        }
    }

    private void RecordPopulationMilestones()
    {
        int population = GameState.Instance != null ? GameState.Instance.Population : 0;
        while (milestonesReached < PopulationMilestones.Length && population >= PopulationMilestones[milestonesReached])
            milestonesReached++;
    }

    private bool AnotherScreenOpen()
    {
        if (CityConsole.IsOpen || IsCutsceneOpen || clock == null || clock.Paused || Time.timeScale == 0) return true;
        var budget = FindAnyObjectByType<EconomyBudgetUI>();
        return (budget != null && budget.IsReportOpen) || FindAnyObjectByType<IntroDialogue>() != null;
    }

    private void Update()
    {
        // Count after placement has initialized the apartment's residents.
        RecordPopulationMilestones();
        bool notificationsEnabled = DawnyNotificationsEnabled;
        if (!notificationsEnabled && clock != null)
        {
            milestonesShown = milestonesReached;
            while (cityRuleAnnouncementsShown < CityRuleChanges.Announcements.Length &&
                clock.Day >= CityRuleChanges.Announcements[cityRuleAnnouncementsShown].Day)
                cityRuleAnnouncementsShown++;
        }
        if (AnotherScreenOpen()) return;
        bool canPlayDialogue = notificationsEnabled && dialoguePrefab != null &&
            FindAnyObjectByType<TutorialUI>()?.IsOpen != true;
        if (canPlayDialogue && cityRuleAnnouncementsShown < CityRuleChanges.Announcements.Length)
        {
            var announcement = CityRuleChanges.Announcements[cityRuleAnnouncementsShown];
            if (clock.Day >= announcement.Day)
            {
                StartCoroutine(PlayDawnyCutscene(announcement.Message, onFinished: () => cityRuleAnnouncementsShown++));
                return;
            }
        }

        // var selected = EventSystem.current != null ? EventSystem.current.currentSelectedGameObject : null;
        // bool typing = selected != null && (selected.GetComponent<InputField>() != null || selected.GetComponent<TMP_InputField>() != null);
        // var keyboard = Keyboard.current;
        // if (enableTestKeys && !typing && keyboard != null)
        // {
        //     if (keyboard.kKey.wasPressedThisFrame) { Trigger(DisasterKind.Fire); return; }
        //     if (keyboard.lKey.wasPressedThisFrame) { Trigger(DisasterKind.Flood); return; }
        // }
        if (milestonesShown < milestonesReached && canPlayDialogue)
        {
            int residents = PopulationMilestones[milestonesShown];
            StartCoroutine(PlayDawnyCutscene($"You reached {residents} residents!", onFinished: () => milestonesShown++));
            return;
        }

        if (!pendingDailyRoll) return;
        pendingDailyRoll = false;
        if (clock.Day < FirstRandomEventDay) return;
        // if (clock.Day - lastDisasterDay > cooldownDays && pollution != null)
        // {
        //     bool flood = MeetsNaturalDisasterThreshold(DisasterKind.Flood, clock.Day, pollution.TotalPollution) && Random.value < dailyChance;
        //     bool fire = MeetsNaturalDisasterThreshold(DisasterKind.Fire, clock.Day, pollution.TotalPollution) && Random.value < dailyChance;
        //     if (flood || fire)
        //     {
        //         var kind = flood && fire ? (Random.value < 0.5f ? DisasterKind.Flood : DisasterKind.Fire)
        //             : fire ? DisasterKind.Fire : DisasterKind.Flood;
        //         missedRandomEventRolls = 0;
        //         Trigger(kind);
        //         return;
        //     }
        // }
        RollBuildingIncident();
    }

    public static int DamageCount(DisasterKind kind, int eligibleCount) => eligibleCount <= 0 ? 0 :
        Mathf.Min(eligibleCount, kind == DisasterKind.Fire ? Mathf.CeilToInt(eligibleCount / 6f)
            : Mathf.Max(2, Mathf.CeilToInt(eligibleCount / 12f)));

    public List<GridPlaceable> EligibleBuildings(DisasterKind? kind = null)
    {
        var result = new List<GridPlaceable>();
        if (grid == null) return result;
        foreach (var item in grid.GetPlacedObjects())
        {
            if (item.Object == null) continue;
            var building = item.Object.GetComponent<GridPlaceable>();
            if (building == null || !building.isActiveAndEnabled || !building.IsOperational) continue;
            string id = building.Definition != null ? building.Definition.BuildingId : building.BuildingTypeId;
            if (building.Category == BuildingCategory.MayorsOffice || id == "city_hall" || id == "mayors_office") continue;
            if (building.IsRoad && !(kind == DisasterKind.Flood && building.IsBridge && !building.IsStoneBridge)) continue;
            result.Add(building);
        }
        return result;
    }

    // Manual triggers bypass pollution thresholds and cooldown, but respect the
    // first-week grace period and modal screens.
    public bool Trigger(DisasterKind kind)
    {
        bool notificationsEnabled = DawnyNotificationsEnabled;
        if (AnotherScreenOpen() || (notificationsEnabled && dialoguePrefab == null) || clock.Day < FirstDisasterTestDay)
            return false;
        if (kind == DisasterKind.Flood && WaterInspectionsActive) return false;
        var candidates = EligibleBuildings(kind);
        if (candidates.Count == 0)
        {
            LastSummary = "No undamaged buildings are available for this disaster.";
            summaryUntil = Time.unscaledTime + 5;
            return false;
        }
        lastDisasterDay = clock.Day;
        pendingDailyRoll = false;
        if (notificationsEnabled)
        {
            StartCoroutine(PlayDawnyCutscene(() => ApplyDisaster(kind, candidates),
                () => summaryUntil = Time.unscaledTime + 8));
        }
        else
        {
            ApplyDisaster(kind, candidates);
            summaryUntil = Time.unscaledTime + 8;
        }
        return true;
    }

    private string ApplyDisaster(DisasterKind kind, List<GridPlaceable> candidates)
    {
        int count = DamageCount(kind, candidates.Count);
        var selectedTargets = new List<GridPlaceable>(count);
        for (int i = 0; i < count; i++)
        {
            int pick = Random.Range(i, candidates.Count);
            (candidates[i], candidates[pick]) = (candidates[pick], candidates[i]);
            selectedTargets.Add(candidates[i]);
        }
        int damaged = ApplySelectedTargets(kind, selectedTargets, out int saved);
        string savedText = kind == DisasterKind.Fire ? $" {saved} saved by fire stations." : "";
        LastSummary = $"{(kind == DisasterKind.Fire ? "Fire" : "Flood")}: {damaged} structures damaged.{savedText} Demolish and rebuild damaged bridges to restore access. Disconnected buildings are temporarily unavailable.";
        return $"{(kind == DisasterKind.Fire ? "There was a fire" : "There was a small flood")} in Elysium. {damaged} structure{(damaged == 1 ? " is" : "s are")} damaged.{savedText} Demolish and rebuild damaged structures. Buildings cut off by a damaged bridge are preserved and will reactivate when road access is restored.";
    }

    private IEnumerator PlayDawnyCutscene(string line, System.Action onFinished) =>
        PlayDawnyCutscene(() => line, onFinished);

    private IEnumerator PlayDawnyCutscene(System.Func<string> getLine, System.Action onFinished)
    {
        previousPaused = clock.Paused;
        previousTimeScale = Time.timeScale;
        ownsPause = true;
        IsCutsceneOpen = true;
        clock.Paused = true;
        Time.timeScale = 0;
        overlay = new GameObject("Dawny Cutscene Fade", typeof(RectTransform), typeof(Canvas), typeof(GraphicRaycaster));
        var canvas = overlay.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 30000;
        var shade = new GameObject("Black", typeof(RectTransform), typeof(Image));
        shade.transform.SetParent(overlay.transform, false);
        var rect = shade.GetComponent<RectTransform>();
        rect.anchorMin = Vector2.zero; rect.anchorMax = Vector2.one;
        rect.offsetMin = rect.offsetMax = Vector2.zero;
        var image = shade.GetComponent<Image>();
        yield return Fade(image, 0, 1);

        string line = getLine();
        // Instantiate inactive so configuration happens before the dialogue starts.
        var holder = new GameObject("Dawny Conversation Holder");
        holder.SetActive(false);
        conversation = Instantiate(dialoguePrefab, holder.transform);
        int total = pollution != null ? pollution.TotalPollution : 0;
        int form = total >= FirePollutionThreshold ? 2 : total >= FloodPollutionThreshold ? 1 : 0;
        conversation.ConfigureConversation(line, idleForms[form], talkingForms[form], portraitUVs[form]);
        foreach (var uiCanvas in conversation.GetComponentsInChildren<Canvas>(true)) uiCanvas.sortingOrder = 30001;
        conversation.transform.SetParent(null, false);
        Destroy(holder);
        conversation.gameObject.SetActive(true);
        while (conversation != null && conversation.gameObject.activeSelf) yield return null;
        if (conversation != null) Destroy(conversation.gameObject);
        yield return Fade(image, 1, 0);
        Destroy(overlay);
        ReleasePause();
        onFinished?.Invoke();
    }

    public bool HasFireCoverage(GridPlaceable target)
    {
        if (grid == null || target == null) return false;
        foreach (var item in grid.GetPlacedObjects())
        {
            var station = item.Object.GetComponent<GridPlaceable>();
            if (station == null || station.Definition?.BuildingId != "fire_station" ||
                !ApartmentStatsUI.IsServiceActive(grid, station)) continue;
            if (Vector2.Distance(target.transform.position, station.transform.position) <= 12 * grid.CellSize)
                return true;
        }
        return false;
    }

    public int ApplySelectedTargets(DisasterKind kind, IReadOnlyList<GridPlaceable> selected, out int saved)
    {
        // Snapshot protection before any damage changes staffing or destroys a
        // station. Selection is already complete; saved targets are never replaced.
        var protectedTargets = new bool[selected.Count];
        for (int i = 0; i < selected.Count; i++)
            protectedTargets[i] = kind == DisasterKind.Fire && HasFireCoverage(selected[i]);
        saved = 0;
        int damaged = 0;
        for (int i = 0; i < selected.Count; i++)
        {
            var target = selected[i];
            if (target == null || !target.gameObject.activeInHierarchy || target.IsDamaged) continue;
            if (protectedTargets[i] && Random.value < .5f) { saved++; continue; }
            var damage = target.GetComponent<DisasterDamage>() ?? target.gameObject.AddComponent<DisasterDamage>();
            damage.Apply(kind);
            if (damage.IsDamaged) damaged++;
        }
        return damaged;
    }

    private IEnumerator Fade(Image image, float from, float to)
    {
        float elapsed = 0;
        while (elapsed < fadeSeconds)
        {
            image.color = new Color(0, 0, 0, Mathf.Lerp(from, to, elapsed / fadeSeconds));
            elapsed += Time.unscaledDeltaTime;
            yield return null;
        }
        image.color = new Color(0, 0, 0, to);
    }

    private void ReleasePause()
    {
        if (!ownsPause) return;
        if (clock != null) clock.Paused = previousPaused;
        Time.timeScale = previousTimeScale;
        ownsPause = false;
        IsCutsceneOpen = false;
    }

    private void OnGUI()
    {
        if (CanShowIncident)
        {
            if (incidentPanelClosed) DrawWaterIncidentMarker();
            else DrawBuildingIncident();
        }
        else if (incidentDragControl != 0)
        {
            if (GUIUtility.hotControl == incidentDragControl) GUIUtility.hotControl = 0;
            incidentDragControl = 0;
        }
        if (IsCutsceneOpen || Time.unscaledTime >= summaryUntil || string.IsNullOrEmpty(LastSummary)) return;
        var style = new GUIStyle(GUI.skin.box)
        {
            font = GameTypography.Resolve(GUI.skin.box.font ?? GUI.skin.font)
        };
        GUI.Box(new Rect(20, Screen.height - 80, Mathf.Min(700, Screen.width - 40), 60), LastSummary, style);
    }

    internal bool CanShowIncident => incidentDay > 0 && !CityPauseMenu.BlocksGameplayInput &&
        !IsCutsceneOpen && FindAnyObjectByType<EconomyBudgetUI>()?.IsReportOpen != true &&
        IncidentBuilding() != null;

    internal void OpenIncident()
    {
        if (CanShowIncident) incidentPanelClosed = false;
    }

    private static readonly Color32 IncidentInk = new Color32(41, 49, 47, 255);
    private static readonly Color32 IncidentFrame = new Color32(89, 94, 78, 255);
    private static readonly Color32 IncidentPaper = new Color32(249, 247, 234, 255);
    private static readonly Color32 IncidentInset = new Color32(238, 228, 202, 255);
    private static readonly Color32 IncidentTeal = new Color32(39, 98, 99, 255);
    private static readonly Color32 IncidentMuted = new Color32(101, 98, 83, 255);
    private Font incidentFont;
    private Vector2? movedIncidentPosition;
    private Vector2 incidentDragOffset;
    private int incidentDragControl;
    private bool CompactIncidentLayout => Screen.width < 720 && Screen.height > Screen.width;

    private Rect IncidentPanel
    {
        get
        {
            float width = CompactIncidentLayout ? 480 : 960;
            float height = IncidentContentHeight + (queuedIncidents.Count > 0 ? 46 : 0);
            float scale = Mathf.Min(1f, (Screen.width - 24f) / width, (Screen.height - 36f) / height);
            var size = new Vector2(width * scale, height * scale);
            Vector2 position = movedIncidentPosition ?? (new Vector2(Screen.width, Screen.height) - size) / 2f;
            position.x = Mathf.Clamp(position.x, 0, Mathf.Max(0, Screen.width - size.x));
            position.y = Mathf.Clamp(position.y, 0, Mathf.Max(0, Screen.height - size.y));
            return new Rect(position, size);
        }
    }

    private float IncidentContentHeight => !CompactIncidentLayout ? 414
        : HasSingleIncidentChoice ? 342 : HasTwoIncidentChoices ? 528 : 714;

    internal static bool ContainsIncidentScreenPoint(Vector2 point)
    {
        var system = FindAnyObjectByType<DisasterSystem>();
        if (system == null || !system.CanShowIncident) return false;
        Rect bounds = system.incidentPanelClosed ? system.IncidentMarker : system.IncidentPanel;
        return bounds.Contains(new Vector2(point.x, Screen.height - point.y));
    }

    private Rect IncidentMarker
    {
        get
        {
            var apartment = IncidentBuilding();
            var camera = grid.PlacementCamera;
            if (apartment == null || camera == null) return Rect.zero;
            var renderer = apartment.GetComponentInChildren<SpriteRenderer>();
            Vector3 center = renderer != null ? renderer.bounds.center : apartment.transform.position;
            Vector3 point = camera.WorldToScreenPoint(center);
            if (point.z <= 0 || !camera.pixelRect.Contains(new Vector2(point.x, point.y))) return Rect.zero;
            return new Rect(point.x - 31, Screen.height - point.y - 21, 62, 42);
        }
    }

    private void DrawWaterIncidentMarker()
    {
        Rect marker = IncidentMarker;
        if (marker.width == 0) return;
        bool reopen = GUI.Button(marker, new GUIContent("", "Resolve building incident"), GUIStyle.none);
        PaintIncidentRect(marker, Color.white);
        IncidentLabel(marker, "[ ! ]", 30, new Color32(24, 117, 57, 255), TextAnchor.MiddleCenter);
        if (reopen) OpenIncident();
    }

    private void DrawBuildingIncident()
    {
        bool compact = CompactIncidentLayout;
        float width = compact ? 480 : 960;
        var panel = IncidentPanel;
        float scale = panel.width / width;
        DragIncidentPanel(panel, scale);
        panel = IncidentPanel;
        var originalMatrix = GUI.matrix;
        GUI.matrix = Matrix4x4.TRS(panel.position, Quaternion.identity, new Vector3(scale, scale, 1));

        DrawIncidentHeader(width, compact);
        float cardWidth = compact || HasSingleIncidentChoice ? width : HasTwoIncidentChoices ? (width - 12) / 2 : (width - 24) / 3;
        float cardHeight = compact ? 178 : 250;
        Rect Card(int index) => new Rect(compact ? 0 : index * (cardWidth + 12),
            164 + (compact ? index * (cardHeight + 8) : 0), cardWidth, cardHeight);

        var wallet = grid.Wallet;
        (string title, int cost, string details, string action) first = incidentKind switch
        {
            BuildingIncidentKind.Investment => ("Accept the investment", 0,
                "Promise to maintain the city's sustainability in exchange for the full investment.", "Accept and make promises"),
            BuildingIncidentKind.InvestmentScandal => ("I'm Appalled!", 0,
                $"The city lost ${CurrentInvestmentLoss}. Up to five residents leave the city.", "I'm Appalled!"),
            BuildingIncidentKind.ApartmentFire => ("Call the firefighters", FirefighterCost,
                "An active fire station must cover this apartment. The apartment loses up to 2 residents.", "Call firefighters"),
            BuildingIncidentKind.IndustrialFire => ("Call the firefighters", IndustrialFirefighterCost,
                "Requires fire station coverage. Adds 5 pollution and shuts down this factory for the day.", "Call firefighters"),
            BuildingIncidentKind.SustainabilityGrant => ("Government grant", 0,
                $"Your city earned ${SustainabilityGrantAmount} for maintaining its sustainability rating.", "Accept the grant"),
            BuildingIncidentKind.HousingCrisis => ("Set up Housing Fund", HousingFundCost,
                $"{HousingFundChance}% chance to save ${GridPlacementSystem.HousingDiscount} on your next apartment.", "Set up fund"),
            BuildingIncidentKind.AcidRain => ("Add lime", AcidRainLimeCost,
                "Neutralize the acid. Upkeep rises by $10 per building until pollution drops below 120.", "Add lime"),
            BuildingIncidentKind.RoachInfestation => ("Citywide cleanup", CitywideRoachCleanupCost,
                "Clear roaches from buildings and sewers permanently. 50% chance of adding 5 pollution.", "Hire cleanup crews"),
            BuildingIncidentKind.PowerOutage => ("Fix the power lines", PowerLineRepairCost,
                "Restore electricity and end the outage.", "Fix the lines"),
            BuildingIncidentKind.PollutedWater => ("Pollutant checkup", WaterCheckupCost,
                $"Remove 20 pollution. Machine stoppages cut Tier 1 and 2 factory income by 10% for {PollutionSystem.WaterCheckupDays} days.", "Check the water"),
            BuildingIncidentKind.MachineryFailure => ("Import new machines", ImportMachinesCost,
                $"Factory profit increases by {ImportedMachinesBonus}% for {GridPlaceable.MachineryEffectDays} days, even after upgrades.", "Import machines"),
            _ => ("Fix & inspect", InspectionCost,
                $"Repair the water system and launch city-wide inspections. Prevents water events for {InspectionDays} days.", "Approve inspections")
        };
        (string title, int cost, string details, string action) second = incidentKind switch
        {
            BuildingIncidentKind.Investment => ("Accept limited investment", 0,
                "Take a smaller investment without making a sustainability commitment.", "Accept limited investment"),
            BuildingIncidentKind.ApartmentFire => (ImprovisedFireResponseName, GetImprovisedFireResponseCost(IncidentBuilding()),
                "Use an improvised response. The apartment loses up to 4 residents.", "Put out the fire"),
            BuildingIncidentKind.IndustrialFire => ("Nothing we can do as amateurs", 0,
                "Adds 15 pollution. The factory is ruined. Demolition refunds only 20% of construction costs.", "Leave the factory"),
            BuildingIncidentKind.HousingCrisis => ("Request subsidies", 0,
                $"{HousingSubsidyChance}% chance to save ${GridPlacementSystem.HousingDiscount} on your next apartment.", "Request subsidies"),
            BuildingIncidentKind.AcidRain => ("Industrial halt", 0,
                "Factories and markets shut down today. They earn no revenue and emit no pollution.", "Halt industry"),
            BuildingIncidentKind.RoachInfestation => ("Call pest control", LocalPestControlCost,
                "Remove roaches from the affected apartment building.", "Call pest control"),
            BuildingIncidentKind.PowerOutage => ("Use batteries", TemporaryBatteriesCost,
                "Supply temporary power today. The outage returns tomorrow.", "Use batteries"),
            BuildingIncidentKind.PollutedWater => ("Import drinking water", DrinkingWaterCost,
                "Bring in clean drinking water from other cities.", "Import water"),
            BuildingIncidentKind.MachineryFailure => ("Fix it", FixMachinesCost, "Repair the existing machinery.", "Make the repair"),
            _ => ("Temporary repair", TemporaryRepairCost, "Restore water service to the apartment.", "Make the repair")
        };
        string defaultDetails = incidentKind switch
        {
            BuildingIncidentKind.HousingCrisis => "Close the request without a subsidy.",
            BuildingIncidentKind.AcidRain => "Upkeep rises by $15 per building and citywide happiness falls by 50 for the day.",
            BuildingIncidentKind.RoachInfestation => "The infestation reduces this building’s happiness by 20.",
            BuildingIncidentKind.PowerOutage => DescribeUnansweredOutage(),
            BuildingIncidentKind.PollutedWater => HasHospital()
                ? "City-wide happiness drops by 10 and recovers by 2 each day pollution is below 50."
                : "City-wide happiness drops by 20 and recovers by 4 each day pollution is below 50.",
            BuildingIncidentKind.MachineryFailure =>
                $"Factory profit drops by {-BrokenMachinesPenalty}% for {GridPlaceable.MachineryEffectDays} days.",
            _ => "The apartment loses 50 happiness and one resident. Happiness recovers by 15 each day."
        };

        string firstAmount = incidentKind switch
        {
            BuildingIncidentKind.SustainabilityGrant => $"+${SustainabilityGrantAmount}",
            BuildingIncidentKind.Investment => $"+${FullInvestmentAmount}",
            BuildingIncidentKind.InvestmentScandal => $"-${CurrentInvestmentLoss}",
            _ => "$" + first.cost
        };
        string secondAmount = IsInvestment ? $"+${LimitedInvestmentAmount}" : "$" + second.cost;
        bool fireCoverage = !IsFireIncident || HasFireCoverage(IncidentBuilding());
        bool rebuild = DrawIncidentCard(Card(0), first.title, firstAmount, first.details, first.action,
            fireCoverage && (first.cost == 0 || (wallet != null && wallet.CanAfford(first.cost))), compact,
            fireCoverage ? "Insufficient funds" : "Outside fire station coverage");
        bool patch = !HasSingleIncidentChoice && DrawIncidentCard(Card(1), second.title, secondAmount, second.details, second.action,
            second.cost == 0 || (wallet != null && wallet.CanAfford(second.cost)), compact);
        bool ignore = !HasSingleIncidentChoice && !HasTwoIncidentChoices && DrawIncidentCard(Card(2), "Do nothing", "Free",
            defaultDetails, "Leave unresolved", true, compact);
        bool next = false;
        if (queuedIncidents.Count > 0)
        {
            float y = IncidentContentHeight;
            var footer = new Rect(0, y + 6, width, 40);
            var nextButton = new Rect(width - 148, y + 10, 138, 32);
            next = GUI.Button(nextButton, GUIContent.none, GUIStyle.none);
            PaintIncidentRect(footer, IncidentPaper);
            PaintIncidentRect(nextButton, IncidentTeal);
            IncidentLabel(new Rect(12, y + 6, width - 172, 40), $"{queuedIncidents.Count + 1} pending events", 18, IncidentInk);
            IncidentLabel(nextButton, "Next event", 18, Color.white, TextAnchor.MiddleCenter);
        }

        GUI.matrix = originalMatrix;
        if (rebuild || patch) RepairIncident(rebuild ? first.cost : second.cost, rebuild);
        else if (ignore) IgnoreIncident(IsMachineryIncident ? clock.Day + 1 : clock.Day);
        else if (next)
        {
            queuedIncidents.Add(new CitySave.PendingIncident { kind = incidentKind, anchor = incidentAnchor });
            ShowNextIncident();
        }
    }

    private void DragIncidentPanel(Rect panel, float scale)
    {
        var input = Event.current;
        int control = GUIUtility.GetControlID(FocusType.Passive);
        var header = new Rect(panel.x, panel.y, panel.width - 54 * scale, 76 * scale);
        switch (input.GetTypeForControl(control))
        {
            case EventType.MouseDown when input.button == 0 && header.Contains(input.mousePosition):
                incidentDragOffset = input.mousePosition - panel.position;
                incidentDragControl = control;
                GUIUtility.hotControl = control;
                input.Use();
                break;
            case EventType.MouseDrag when GUIUtility.hotControl == control:
                movedIncidentPosition = input.mousePosition - incidentDragOffset;
                input.Use();
                break;
            case EventType.MouseUp when GUIUtility.hotControl == control:
                GUIUtility.hotControl = 0;
                incidentDragControl = 0;
                input.Use();
                break;
        }
    }

    private string DescribeUnansweredOutage()
    {
        var building = IncidentBuilding();
        if (building.IsMayorsOffice) return $"City Hall pays ${PowerLineRepairCost} to fix the lines.";
        if (building.IsResidentialBuilding) return "This building loses 30 happiness until the lines are fixed.";
        return "The building shuts down for the day. The outage returns tomorrow.";
    }

    private void DrawIncidentHeader(float width, bool compact)
    {
        PaintIncidentRect(new Rect(0, 0, width, 152), IncidentFrame);
        PaintIncidentRect(new Rect(2, 2, width - 4, 148), IncidentPaper);
        PaintIncidentRect(new Rect(10, 10, 132, 132), new Color32(211, 229, 222, 255));

        var renderer = IncidentBuilding()?.GetComponentInChildren<SpriteRenderer>();
        if (renderer != null && renderer.sprite != null)
        {
            var sprite = renderer.sprite;
            var uv = UnityEngine.Sprites.DataUtility.GetOuterUV(sprite);
            float scale = Mathf.Min(112 / sprite.rect.width, 112 / sprite.rect.height);
            Vector2 size = sprite.rect.size * scale;
            GUI.DrawTextureWithTexCoords(new Rect(76 - size.x / 2, 76 - size.y / 2, size.x, size.y),
                sprite.texture, Rect.MinMaxRect(uv.x, uv.y, uv.z, uv.w));
        }

        string category = incidentKind switch
        {
            BuildingIncidentKind.Investment or BuildingIncidentKind.InvestmentScandal => "CITY HALL  /  INVESTMENT",
            BuildingIncidentKind.ApartmentFire or BuildingIncidentKind.IndustrialFire => "CITY SERVICES  /  FIRE",
            BuildingIncidentKind.SustainabilityGrant => "CITY SERVICES  /  SUSTAINABILITY",
            BuildingIncidentKind.HousingCrisis => "CITY SERVICES  /  HOUSING",
            BuildingIncidentKind.AcidRain => "NATURE  /  POLLUTION",
            BuildingIncidentKind.RoachInfestation => "NATURE  /  PESTS",
            BuildingIncidentKind.PowerOutage => "CITY SERVICES  /  ELECTRICITY",
            BuildingIncidentKind.MachineryFailure => "INDUSTRY  /  MACHINERY",
            _ => "CITY SERVICES  /  WATER"
        };
        IncidentLabel(new Rect(156, 9, width - 166, 24), category, 14, IncidentTeal);
        string title = incidentKind switch
        {
            BuildingIncidentKind.Investment => "Investment",
            BuildingIncidentKind.InvestmentScandal => "Scandal!",
            BuildingIncidentKind.ApartmentFire => "Apartment fire",
            BuildingIncidentKind.IndustrialFire => "Industrial fire",
            BuildingIncidentKind.SustainabilityGrant => "Sustainability grant",
            BuildingIncidentKind.HousingCrisis => "Housing crisis",
            BuildingIncidentKind.AcidRain => "Acid rain",
            BuildingIncidentKind.RoachInfestation => "Roach infestation",
            BuildingIncidentKind.PowerOutage => "Power outage",
            BuildingIncidentKind.PollutedWater => "Polluted water supply",
            BuildingIncidentKind.MachineryFailure => "Machinery failure",
            _ => "Water system failure"
        };
        IncidentLabel(new Rect(156, 33, width - 166, 39), title, compact ? 28 : 36, IncidentInk);
        var close = new Rect(width - 45, 10, 35, 26);
        bool closePanel = GUI.Button(close, new GUIContent("", "Close incident panel"), GUIStyle.none);
        PaintIncidentRect(close, close.Contains(Event.current.mousePosition) ? IncidentPaper : IncidentInset);
        IncidentLabel(close, "×", 23, IncidentInk, TextAnchor.MiddleCenter);
        if (closePanel) incidentPanelClosed = true;
        PaintIncidentRect(new Rect(156, 78, width - 166, 64), IncidentInset);
        string location = $"({incidentAnchor.x}, {incidentAnchor.y})";
        string description = incidentKind switch
        {
            BuildingIncidentKind.Investment => "Investors have chosen your city for an investment in sustainable living.",
            BuildingIncidentKind.InvestmentScandal => "National TV reports that the mayor took the investment and broke the city's sustainability promises.",
            BuildingIncidentKind.ApartmentFire or BuildingIncidentKind.IndustrialFire =>
                $"Fire has broken out at {IncidentBuilding()?.Definition?.BuildingName} {location}.",
            BuildingIncidentKind.SustainabilityGrant =>
                "The government has offered your city a sustainability grant.",
            BuildingIncidentKind.HousingCrisis => $"For {GridPlacementSystem.HousingCrisisDays} days, people have been unable to move in because housing is full.",
            BuildingIncidentKind.AcidRain => "City Hall reports acid rain across the city.",
            BuildingIncidentKind.RoachInfestation => $"Roaches have infested {IncidentBuilding()?.Definition?.BuildingName} {location}.",
            BuildingIncidentKind.PowerOutage => $"Power outage at {IncidentBuilding()?.Definition?.BuildingName} {location}.",
            BuildingIncidentKind.PollutedWater => $"City Hall {location} reports pollutants in the drinking water.",
            BuildingIncidentKind.MachineryFailure => $"Machinery has failed at factory {location}.",
            _ => $"Apartment {location} has lost water service."
        };
        string deadline = HasSingleIncidentChoice ? "" : IsInvestment ? " The offer expires at midnight."
            : IsIndustrialFire ? " The factory is ruined at midnight if unanswered."
            : IsApartmentFire ? " Defaults to Put out the fire at midnight."
            : " Defaults to Do nothing at midnight.";
        IncidentLabel(new Rect(166, 83, width - 186, 50), description + deadline,
            compact ? 16 : 20, IncidentInk);
    }

    private bool DrawIncidentCard(Rect card, string title, string price, string description,
        string action, bool available, bool compact, string unavailable = "Insufficient funds")
    {
        bool enabled = GUI.enabled;
        GUI.enabled = enabled && available;
        bool selected = GUI.Button(card, GUIContent.none, GUIStyle.none);
        GUI.enabled = enabled;
        bool hovered = available && card.Contains(Event.current.mousePosition);
        Color accent = hovered ? IncidentTeal : IncidentFrame;

        PaintIncidentRect(card, accent);
        PaintIncidentRect(new Rect(card.x + 2, card.y + 2, card.width - 4, card.height - 4), IncidentPaper);
        int titleSize = title == ImprovisedFireResponseName ? 19 : 24;
        IncidentLabel(new Rect(card.x + 14, card.y + 8, card.width - 90, 42), title, titleSize, IncidentInk);
        IncidentLabel(new Rect(card.xMax - 76, card.y + 10, 62, 38), price, 21, IncidentTeal, TextAnchor.MiddleRight);

        var details = new Rect(card.x + 9, card.y + 54, card.width - 18, card.height - 110);
        PaintIncidentRect(details, IncidentInset);
        IncidentLabel(new Rect(details.x + 10, details.y + 8, details.width - 20, details.height - 16),
            description, compact ? 17 : 20, IncidentInk, TextAnchor.UpperLeft);

        var footer = new Rect(card.x + 9, card.yMax - 47, card.width - 18, 37);
        PaintIncidentRect(footer, available ? IncidentTeal : IncidentMuted);
        IncidentLabel(footer, available ? action : unavailable, 18, Color.white, TextAnchor.MiddleCenter);
        return selected;
    }

    private void IncidentLabel(Rect area, string text, int size, Color color, TextAnchor alignment = TextAnchor.MiddleLeft)
    {
        if (incidentFont == null) incidentFont = Resources.Load<Font>("Expressway");
        var style = new GUIStyle(GUI.skin.label)
        {
            font = incidentFont ?? GUI.skin.font,
            fontSize = size,
            alignment = alignment,
            wordWrap = true,
            padding = new RectOffset(0, 0, 0, 0),
            normal = { textColor = color },
            hover = { textColor = color },
            active = { textColor = color },
            focused = { textColor = color }
        };
        GUI.Label(area, text, style);
    }

    private static void PaintIncidentRect(Rect area, Color color)
    {
        Color original = GUI.color;
        GUI.color = color;
        GUI.DrawTexture(area, Texture2D.whiteTexture);
        GUI.color = original;
    }
    private void RepairIncident(int cost, bool firstOption)
    {
        var building = IncidentBuilding();
        if (building == null || (IsFireIncident && firstOption && !HasFireCoverage(building)) ||
            (cost > 0 && !grid.Wallet.TrySpend(cost))) return;
        ApplyIncidentResponse(building, firstOption);
        ShowNextIncident();
        QueueInvestmentScandal();
    }

    private void ApplyIncidentResponse(GridPlaceable building, bool firstOption)
    {
        if (IsInvestment)
        {
            if (firstOption)
            {
                investmentReviews.Add(new CitySave.InvestmentReview
                {
                    dueDay = clock.Day + InvestmentReviewDays,
                    initialPollution = pollution.TotalPollution
                });
            }
            grid.Wallet.AddFunds(firstOption ? FullInvestmentAmount : LimitedInvestmentAmount);
            return;
        }
        if (IsInvestmentScandal)
        {
            if (unacknowledgedInvestmentLosses.Count == 0) return;
            unacknowledgedInvestmentLosses.RemoveAt(0);
            GameState.Instance?.RemoveCityResidents(grid, 5);
            return;
        }
        if (IsIndustrialFire)
        {
            ResolveIndustrialFire(building, firefighters: firstOption);
            return;
        }
        if (IsApartmentFire)
        {
            ResolveApartmentFire(building, firefighters: firstOption);
            return;
        }
        if (IsSustainabilityGrant)
        {
            grid.Wallet.AddFunds(SustainabilityGrantAmount);
            if (pollution != null) pollution.SustainabilityGrantAvailable = false;
            return;
        }
        if (incidentKind == BuildingIncidentKind.HousingCrisis)
        {
            grid.ReportHousingSubsidy(Random.Range(0, 100) < (firstOption ? HousingFundChance : HousingSubsidyChance));
            return;
        }
        if (IsAcidRain)
        {
            pollution.AcidRainRepeat = !firstOption;
            if (firstOption) pollution.AcidRainLime = true;
            else pollution.AcidRainHaltDay = clock.Day;
            return;
        }
        if (IsRoachInfestation)
        {
            building.HasRoaches = false;
            if (firstOption)
            {
                roachesEradicated = true;
                foreach (var placement in grid.GetPlacedObjects())
                    if (placement.Object.GetComponent<GridPlaceable>() is GridPlaceable placeable)
                        placeable.HasRoaches = false;
                if (Random.Range(0, 2) == 0) pollution?.AddPollution(5);
            }
            return;
        }
        if (!firstOption) return;
        if (IsPowerOutage)
        {
            building.PowerLinesUnfixed = false;
            building.PowerDisabled = false;
            building.OutageHappinessPenalty = false;
        }
        else if (IsPollutedWaterIncident)
        {
            pollution.BeginWaterCheckup(clock.Day);
        }
        else if (IsMachineryIncident)
        {
            building.MachineryProfitPercent = ImportedMachinesBonus;
            building.MachineryProfitStartDay = clock.Day + 1;
        }
        else waterInspectionsThroughDay = clock.Day + InspectionDays;
    }

    private static void ResolveApartmentFire(GridPlaceable apartment, bool firefighters)
    {
        apartment.RemoveResidents(firefighters ? 2 : 4);
        GameState.Instance?.RefreshPopulation();
    }

    private void ResolveIndustrialFire(GridPlaceable factory, bool firefighters)
    {
        pollution?.AddPollution(firefighters ? 5 : 15);
        if (firefighters)
        {
            factory.IndustrialFireDisabled = true;
            return;
        }
        (factory.GetComponent<DisasterDamage>() ?? factory.gameObject.AddComponent<DisasterDamage>())
            .Apply(DisasterKind.IndustrialFire);
    }
}
