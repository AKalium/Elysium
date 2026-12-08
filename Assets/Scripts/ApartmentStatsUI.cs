using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

[DefaultExecutionOrder(100)]
public class ApartmentStatsUI : MonoBehaviour
{
    private GridPlacementSystem grid;
    private GridPlaceable selected;
    internal bool HasSelection => selected != null;
    internal void ClearSelection() => selected = null;
    private Rect panel;
    private Vector2 scroll;
    [System.NonSerialized] private GUIStyle bodyStyle;
    [System.NonSerialized] private GUIStyle titleStyle;
    [System.NonSerialized] private GUIStyle buttonStyle;

    private void UpdatePanelBounds()
    {
        if (selected != null && (selected.IsMayorsOffice ||
            GridPlacementSystem.TryGetBuildingUpgrade(selected, out _, out _)))
        {
            Vector3 point = grid.PlacementCamera.WorldToScreenPoint(selected.transform.position);
            float officeWidth = Mathf.Min(300, Screen.width - 24);
            panel = new Rect(Mathf.Clamp(point.x - officeWidth / 2, 12, Screen.width - officeWidth - 12),
                Mathf.Clamp(Screen.height - point.y, 12, Mathf.Max(12, Screen.height - 172)), officeWidth, 160);
            return;
        }
        float width = Mathf.Min(680, Screen.width - 24);
        float height = Mathf.Min(780, Screen.height - 32);
        panel = new Rect(Screen.width - width - 12, (Screen.height - height) * 0.5f, width, height);
    }
    private static readonly string[] services = { "school", "hospital", "police_station", "fire_station" };
    private readonly string[] labels = { "Education", "Healthcare", "Police", "Fire protection" };

    private void Awake() => grid = GetComponent<GridPlacementSystem>();

    private void OnEnable()
    {
        // GUIStyle contains native state. Recreate it after Unity reloads scripts.
        bodyStyle = null;
        titleStyle = null;
        buttonStyle = null;
    }

    public bool ContainsScreenPoint(Vector2 point)
    {
        UpdatePanelBounds();
        return selected != null && panel.Contains(new Vector2(point.x, Screen.height - point.y));
    }

    public void ProcessSelectionInput()
    {
        UpdatePanelBounds();
        if (Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame)
            selected = null;
        if (Mouse.current == null || !Mouse.current.leftButton.wasPressedThisFrame || !grid.HasMapHover)
            return;
        selected = null;
        scroll = Vector2.zero;
        foreach (var item in grid.GetPlacedObjects())
        {
            if (!new RectInt(item.Anchor, item.Footprint).Contains(grid.HoveredCell)) continue;
            var building = item.Object.GetComponent<GridPlaceable>();
            if (building != null && (building.IsApartment || building.IsMayorsOffice ||
                (!grid.HasBuildingSelection && GridPlacementSystem.TryGetBuildingUpgrade(building, out _, out _))))
                selected = building;
            break;
        }
    }

    public static void CalculateHappiness(GridPlacementSystem grid, GridPlaceable selected,
        out bool[] covered, out int residents, out int workforce, out int working,
        out int unemployment, out int pollution, out int happiness) =>
        CalculateHappiness(grid, selected, out covered, out residents, out workforce, out working,
            out unemployment, out pollution, out happiness, out _, out _);

    internal static void CalculateHappiness(GridPlacementSystem grid, GridPlaceable selected,
        out bool[] covered, out int residents, out int workforce, out int working,
        out int unemployment, out int pollution, out int happiness, out float serviceEffect, out int parkBonus)
    {
        covered = new bool[services.Length];
        float[] missingPenalties = GetMissingServicePenalties(grid);
        foreach (var item in grid.GetPlacedObjects())
        {
            var building = item.Object.GetComponent<GridPlaceable>();
            if (!IsServiceActive(grid, building)) continue;
            string id = building.Definition != null ? building.Definition.BuildingId : building.BuildingTypeId;
            for (int i = 0; i < services.Length; i++)
            {
                if (id != services[i]) continue;
                if (Vector2.Distance(selected.transform.position, building.transform.position) <= (id == "hospital" ? 15 : 12) * grid.CellSize)
                    covered[i] = true;
            }
        }
        residents = selected.ResidentsProvided;
        workforce = Mathf.CeilToInt(residents * 0.66f);
        working = 0;
        foreach (var assignment in GetWorkplaces(grid, selected)) working += assignment.Value;
        unemployment = workforce > 0 ? Mathf.RoundToInt(20f * (workforce - working) / workforce) : 0;
        var pollutionSystem = FindAnyObjectByType<PollutionSystem>();
        pollution = pollutionSystem != null ? Mathf.Min(20, pollutionSystem.TotalPollution / 10) : 0;
        happiness = selected.BaseHappiness - unemployment - pollution;

        serviceEffect = 0;
        for (int i = 0; i < services.Length; i++)
        {
            serviceEffect += covered[i] ? 10 : -missingPenalties[i];

        }
        parkBonus = GetAmenityBonus(grid, selected);
        happiness = Mathf.Clamp(Mathf.RoundToInt(happiness + serviceEffect + parkBonus), 0, 100);
        int day = FindAnyObjectByType<TimeManager>()?.SimulationDay ?? 1;
        happiness = Mathf.Max(0, happiness - selected.WaterIncidentHappinessPenalty(day) -
            (pollutionSystem?.WaterHappinessPenalty ?? 0) - (selected.OutageHappinessPenalty ? 30 : 0) -
            (selected.HasRoaches ? 20 : 0) - (pollutionSystem?.AcidRainHappinessPenalty ?? 0));
    }

    public static float MissingServicePenalty(int normalPenalty, int day) =>
        normalPenalty * (day < CityRuleChanges.FullMissingServicePenaltyDay ? .5f : 1f);

    private static float[] GetMissingServicePenalties(GridPlacementSystem grid)
    {
        var penalties = new float[] { 5, 5, 5, 5 };
        foreach (var item in grid.GetPlacedObjects())
        {
            var building = item.Object.GetComponent<GridPlaceable>();
            if (!IsServiceActive(grid, building) || building.Definition == null) continue;
            for (int i = 0; i < services.Length; i++)
                if (building.Definition.BuildingId == services[i]) penalties[i] = 7;
        }
        var clock = FindAnyObjectByType<TimeManager>();
        int day = clock != null ? clock.SimulationDay : 1;
        for (int i = 0; i < penalties.Length; i++) penalties[i] = MissingServicePenalty((int)penalties[i], day);
        return penalties;
    }

    public static Dictionary<GridPlaceable, int> GetWorkplaces(GridPlacementSystem grid, GridPlaceable selected)
    {
        var result = new Dictionary<GridPlaceable, int>();
        if (grid == null) return result;
        var homes = new List<GridPlaceable>();
        bool industrialHalt = FindAnyObjectByType<PollutionSystem>()?.IndustrialHaltActive == true;
        var employers = new List<GridPlaceable>();
        foreach (var item in grid.GetPlacedObjects())
        {
            var building = item.Object.GetComponent<GridPlaceable>();
            if (building == null || !building.isActiveAndEnabled || !building.IsOperational) continue;
            if (building.ResidentsProvided > 0) homes.Add(building);
            if (building.Definition != null && building.Definition.JobsProvided > 0 &&
                (!industrialHalt || !building.IsIndustrialHaltTarget)) employers.Add(building);
        }
        homes.Sort((a, b) => a.GetEntityId().CompareTo(b.GetEntityId()));
        employers.Sort((a, b) => a.GetEntityId().CompareTo(b.GetEntityId()));
        var filled = new Dictionary<GridPlaceable, int>();
        foreach (var home in homes) filled[home] = 0;
        int nextHome = 0;
        foreach (var employer in employers)
        {
            for (int slot = 0; slot < employer.Definition.JobsProvided; slot++)
            {
                int examined = 0;
                while (examined < homes.Count &&
                    filled[homes[nextHome]] >= Mathf.CeilToInt(homes[nextHome].ResidentsProvided * 0.66f))
                {
                    nextHome = (nextHome + 1) % homes.Count;
                    examined++;
                }
                if (examined == homes.Count) return result;
                var home = homes[nextHome];
                filled[home]++;
                // A null home requests the citywide staffing totals. Allocation must
                // include understaffed services so they can eventually activate.
                if (selected == null || home == selected)
                {
                    result.TryGetValue(employer, out int count);
                    result[employer] = count + 1;
                }
                nextHome = (nextHome + 1) % homes.Count;
            }
        }
        return result;
    }

    public static int GetWorkplaceIncomeBonus(Dictionary<GridPlaceable, int> workplaces)
    {
        int bonus = 0;
        foreach (var entry in workplaces)
        {
            bonus += entry.Value * DailyEconomy.WorkplaceBonusPerWorker(entry.Key.Definition);
        }
        return bonus;
    }

    public static bool IsServiceActive(GridPlacementSystem grid, GridPlaceable building)
    {
        if (building == null || !building.isActiveAndEnabled || !building.IsOperational) return false;
        if (building.IsIndustrialHaltTarget && FindAnyObjectByType<PollutionSystem>()?.IndustrialHaltActive == true)
            return false;
        var data = building.Definition;
        if (data == null || data.Category != BuildingData.BuildingCategory.Services || data.JobsProvided == 0)
            return true;
        var staffing = GetWorkplaces(grid, null);
        staffing.TryGetValue(building, out int assigned);
        return assigned >= data.JobsProvided;
    }

    private static int GetAmenityBonus(GridPlacementSystem grid, GridPlaceable home)
    {
        int bonus = 0;
        int resortBonus = 0;
        int supermarketBonus = 0;
        foreach (var item in grid.GetPlacedObjects())
        {
            var building = item.Object.GetComponent<GridPlaceable>();
            string id = building?.Definition?.BuildingId;
            if (id is not ("park" or "beach_resort" or "supermarket")) continue;
            float radius = id == "beach_resort" ? 10 : 8;
            if (Vector2.Distance(home.transform.position, building.transform.position) > radius * grid.CellSize ||
                !IsServiceActive(grid, building)) continue;
            if (id == "park") bonus += 5;
            else if (id == "beach_resort") resortBonus += 10;
            else supermarketBonus = 8;
        }
        return Mathf.Min(15, bonus) + resortBonus + supermarketBonus;
    }

    private static void SetWhiteText(GUIStyle style)
{
    Color brown = new Color32(55, 42, 32, 255);

    style.normal.textColor = brown;
    style.hover.textColor = brown;
    style.active.textColor = brown;
    style.focused.textColor = brown;
    style.onNormal.textColor = brown;
    style.onHover.textColor = brown;
    style.onActive.textColor = brown;
    style.onFocused.textColor = brown;
}

    private void OnGUI()
    {
        if (DisasterSystem.IsCutsceneOpen || TechTreeUI.IsOpen || CityConsole.IsOpen) return;
        if (selected == null || !selected.isActiveAndEnabled) return;
        if (selected.IsMayorsOffice)
        {
            DrawOfficeUpgrade();
            return;
        }
        if (GridPlacementSystem.TryGetBuildingUpgrade(selected, out string targetResource, out int upgradeCost))
        {
            DrawBuildingUpgrade(Resources.Load<BuildingData>(targetResource), upgradeCost);
            return;
        }
        CalculateHappiness(grid, selected, out var covered, out int residents, out int workforce,
            out int working, out int unemployment, out int pollution, out int happiness);
        int baseHappiness = selected.BaseHappiness;
        int capacity = selected.HousingCapacity;
        int revenueBonus = DailyEconomy.HappinessRevenueBonusPercent(happiness);
        var workplaces = GetWorkplaces(grid, selected);
        int parkBonus = GetAmenityBonus(grid, selected);
        float[] missingPenalties = GetMissingServicePenalties(grid);
        int extraBasePay = 0;
        long workplaceRevenue = 0;
        int day = FindAnyObjectByType<TimeManager>()?.SimulationDay ?? 1;
        bool waterControls = FindAnyObjectByType<PollutionSystem>()?.IsWaterCheckupActive(day) == true;
        foreach (var workplace in workplaces)
        {
            extraBasePay += workplace.Value * DailyEconomy.ExtraBasePayPerWorker(workplace.Key.Definition);
            workplaceRevenue += DailyEconomy.GetWorkplaceRevenue(workplace.Key.Definition, workplace.Value, happiness, waterControls);
        }
        bool hybridEnergy = DailyEconomy.HasHybridEnergyBonus(grid, selected);
        long dailyRevenue = DailyEconomy.GetCitizenIncome(residents, working, happiness, extraBasePay, hybridEnergy) + workplaceRevenue;
        UpdatePanelBounds();
        if (bodyStyle == null)
        {
            bodyStyle = new GUIStyle(GUI.skin.label)
            {
                font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf"),
                fontSize = 26, wordWrap = true,
                padding = new RectOffset(0, 0, 5, 5)
            };
            SetWhiteText(bodyStyle);
            titleStyle = new GUIStyle(bodyStyle) { fontSize = 32, fontStyle = FontStyle.Bold };
            buttonStyle = new GUIStyle(GUI.skin.button) { font = bodyStyle.font, fontSize = 24 };
            SetWhiteText(titleStyle);
            SetWhiteText(buttonStyle);
        }
        bodyStyle.font = titleStyle.font = buttonStyle.font =
            GameTypography.Resolve(Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf"));
        Color previousColor = GUI.color;
        Color previousContentColor = GUI.contentColor;
        GUI.contentColor = new Color32(55, 42, 32, 255);
        GUI.color = new Color32(232, 213, 174, 255);
        GUI.DrawTexture(panel, Texture2D.whiteTexture);
        GUI.color = Color.white;
        GUILayout.BeginArea(new Rect(panel.x + 22, panel.y + 18, panel.width - 44, panel.height - 36));
        GUILayout.BeginHorizontal();
        GUILayout.Label(selected.Definition.BuildingName + " population", titleStyle);
        bool closeRequested = GUILayout.Button("Close", buttonStyle, GUILayout.Width(100), GUILayout.Height(46));
        GUILayout.EndHorizontal();
        GUILayout.Space(12);
        scroll = GUILayout.BeginScrollView(scroll);
        GUILayout.Label("Residents: " + residents + " / " + capacity, bodyStyle);
        DrawApartmentUpgrade(GridPlacementSystem.ApartmentUpgrade.Enlarge);
        DrawApartmentUpgrade(GridPlacementSystem.ApartmentUpgrade.Green);
        DrawApartmentUpgrade(GridPlacementSystem.ApartmentUpgrade.Recycling);
        DrawApartmentUpgrade(GridPlacementSystem.ApartmentUpgrade.HybridEnergy);
        if (selected.IsTemporarilyUnavailable)
            GUILayout.Label("Temporarily unavailable: demolish and rebuild damaged bridges to restore road access. Residents are preserved.", bodyStyle);
        GUILayout.Label("Employed: " + working + " / " + workforce + " workers", bodyStyle);
        GUILayout.Label("Workplaces", titleStyle);
        foreach (var workplace in workplaces)
        {
            Vector2Int cell = grid.GetBuildingCoordinates(workplace.Key.gameObject);
            GUILayout.Label($"{workplace.Key.Definition.BuildingName} ({cell.x}, {cell.y}): {workplace.Value} workers", bodyStyle);
        }
        if (workplaces.Count == 0) GUILayout.Label("No workers assigned.", bodyStyle);
        GUILayout.Label("Average happiness: " + Mathf.Clamp(happiness, 0, 100) + " / 100", titleStyle);
        GUILayout.Space(14);
        GUILayout.Label($"Resident income: ${dailyRevenue:N0}  (+{revenueBonus}% happiness bonus)", bodyStyle);
        if (hybridEnergy)
            GUILayout.Label($"+{DailyEconomy.HybridEnergyRevenueBonus}% resident revenue from Hybrid Energy Apartments.", bodyStyle);
        GUILayout.Label("Workers earn $6/day, $7 at recycling factories, $8 at hybrid factories, $9 at supermarkets, or $10 at biomass factories. Workplace bonuses are $8 at standard factories, $11 at filtered and solar factories, $13 at natural gas factories, $15 at recycling factories, $17 at hybrid factories, $18 at biomass factories, $16 at supermarkets, and $4 at markets. Other residents earn $1/day.", bodyStyle);
        GUILayout.Label("Services require every job to be filled before providing benefits. Upkeep still applies while understaffed.", bodyStyle);
        GUILayout.Label("Revenue bonus: +5% at 40 happiness, then +4 percentage points every 10 happiness, capped at +25% at 90.", bodyStyle);
        GUILayout.Space(14);
        GUILayout.Label("Happiness breakdown", titleStyle);
        GUILayout.Label("Base happiness    +" + baseHappiness, bodyStyle);
        if (selected.IsFoundingApartment)
            GUILayout.Label("Founding bonus fades by 5/day from day 11; base happiness reaches 60 on day 18.", bodyStyle);
        for (int i = 0; i < services.Length; i++)
        {
            GUILayout.Label(labels[i] + (covered[i] ? " available    +10" : " missing    -" + missingPenalties[i]), bodyStyle);
        }
        GUI.color = Color.white;
        GUILayout.Label("Unemployment    -" + unemployment, bodyStyle);
        GUILayout.Label("Nearby amenities    +" + parkBonus, bodyStyle);
        GUILayout.Label("City pollution    -" + pollution, bodyStyle);
        GUILayout.Space(14);
        GUILayout.Label("Hospitals cover 15 tiles; other services cover 12 tiles. 66% of residents are available to work, rounded up.", bodyStyle);
        GUILayout.EndScrollView();
        GUILayout.EndArea();
        if (closeRequested) selected = null;
        GUI.color = previousColor;
        GUI.contentColor = previousContentColor;
    }

    private void DrawApartmentUpgrade(GridPlacementSystem.ApartmentUpgrade upgrade)
    {
        var target = grid.GetApartmentUpgrade(selected, upgrade);
        if (target == null) return;
        bool wasEnabled = GUI.enabled;
        GUI.enabled = wasEnabled && grid.CanUpgradeApartment(selected, target);
        if (GUILayout.Button($"Upgrade to {target.BuildingName} - ${GridPlacementSystem.GetApartmentUpgradeCost(target):N0}",
            buttonStyle) && grid.TryUpgradeApartment(selected, upgrade, out var upgraded))
            selected = upgraded;
        GUI.enabled = wasEnabled;
    }

    private void DrawBuildingUpgrade(BuildingData target, int cost)
    {
        UpdatePanelBounds();
        Color oldColor = GUI.color;
        GUI.color = new Color32(112, 83, 69, 255);
        GUI.DrawTexture(panel, Texture2D.whiteTexture);
        GUI.color = new Color32(243, 233, 211, 255);
        GUI.DrawTexture(new Rect(panel.x + 3, panel.y + 3, panel.width - 6, panel.height - 6), Texture2D.whiteTexture);
        GUI.color = oldColor;

        var label = new GUIStyle(GUI.skin.label)
        {
            font = GameTypography.Resolve(GUI.skin.label.font ?? GUI.skin.font),
            fontSize = 17, alignment = TextAnchor.MiddleCenter
        };
        label.normal.textColor = new Color32(83, 60, 52, 255);
        var button = new GUIStyle(GUI.skin.button)
        {
            font = GameTypography.Resolve(GUI.skin.button.font ?? GUI.skin.font)
        };
        GUI.Label(new Rect(panel.x + 8, panel.y + 12, panel.width - 40, 28), selected.Definition.BuildingName, label);
        if (GUI.Button(new Rect(panel.xMax - 30, panel.y + 8, 22, 24), "X", button))
        {
            selected = null;
            return;
        }

        string status = target == null ? "Upgrade unavailable" :
            !grid.IsBuildingUnlocked(target.BuildingId) ? "Unlock in the Tech Tree first" :
            !grid.HasRequiredMayorsOffice(target) ? $"Requires Mayor's Office Level {GridPlacementSystem.RequiredResearchOfficeLevel(target.BuildingId)}" :
            !selected.IsOperational ? "Building unavailable" : "Upgrade to " + target.BuildingName;
        GUI.Label(new Rect(panel.x + 8, panel.y + 48, panel.width - 16, 28), status, label);

        bool previousEnabled = GUI.enabled;
        GUI.enabled = previousEnabled && grid.CanUpgradeBuilding(selected, target, cost);
        if (GUI.Button(new Rect(panel.x + 16, panel.y + 90, panel.width - 32, 42), $"Upgrade - ${cost:N0}", button) &&
            grid.TryUpgradeBuilding(selected, out var upgraded))
            selected = GridPlacementSystem.TryGetBuildingUpgrade(upgraded, out _, out _) ? upgraded : null;
        GUI.enabled = previousEnabled;
    }

    private void DrawOfficeUpgrade()
    {
        UpdatePanelBounds();
        Color oldColor = GUI.color;
        Color oldContent = GUI.contentColor;
        Color oldBackground = GUI.backgroundColor;
        bool oldEnabled = GUI.enabled;
        GUI.color = new Color32(112, 83, 69, 255);
        GUI.DrawTexture(panel, Texture2D.whiteTexture);
        GUI.color = new Color32(243, 233, 211, 255);
        GUI.DrawTexture(new Rect(panel.x + 3, panel.y + 3, panel.width - 6, panel.height - 6), Texture2D.whiteTexture);
        GUI.color = Color.white;
        GUI.contentColor = new Color32(83, 60, 52, 255);
        var label = new GUIStyle(GUI.skin.label)
        {
            font = GameTypography.Resolve(GUI.skin.label.font ?? GUI.skin.font),
            fontSize = 17, alignment = TextAnchor.MiddleCenter
        };
        var button = new GUIStyle(GUI.skin.button)
        {
            font = GameTypography.Resolve(GUI.skin.button.font ?? GUI.skin.font)
        };
        label.normal.textColor = GUI.contentColor;
        GUI.Label(new Rect(panel.x + 8, panel.y + 12, panel.width - 40, 28),
            "Mayor's Office - Level " + selected.OfficeLevel, label);
        if (GUI.Button(new Rect(panel.xMax - 30, panel.y + 8, 22, 24), "X", button))
        {
            selected = null;
        }
        else
        {
            var wallet = grid.GetComponent<CurrencySystem>();
            if (wallet == null) wallet = FindAnyObjectByType<CurrencySystem>();
            bool maxLevel = selected.OfficeLevel >= GridPlaceable.MaxOfficeLevel;
            GUI.Label(new Rect(panel.x + 8, panel.y + 48, panel.width - 16, 28),
                maxLevel ? "Maximum office level reached" : $"Upgrade to Level {selected.OfficeLevel + 1}", label);
            GUI.enabled = oldEnabled && selected.CanUpgradeOffice(wallet);
            GUI.backgroundColor = new Color32(222, 175, 126, 255);
            if (GUI.Button(new Rect(panel.x + 16, panel.y + 90, panel.width - 32, 42),
                maxLevel ? $"Level {selected.OfficeLevel}" : $"Upgrade - {selected.NextOfficeUpgradePopulation} residents / ${selected.NextOfficeUpgradeCost:N0}", button))
                selected.TryUpgradeOffice(wallet);
        }
        GUI.enabled = oldEnabled;
        GUI.color = oldColor;
        GUI.contentColor = oldContent;
        GUI.backgroundColor = oldBackground;
    }
}
