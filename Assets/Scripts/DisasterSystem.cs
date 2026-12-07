using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using TMPro;

/// <summary>Schedules in-scene Dawny cutscenes for disasters, milestones, and new city rules.</summary>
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

    public const int FirstDisasterDay = 8;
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
        save.populationMilestonesReached = milestonesReached;
        save.populationMilestonesShown = milestonesShown;
        save.cityRuleAnnouncementsShown = cityRuleAnnouncementsShown;
    }

    internal void RestoreSchedule(CitySave save)
    {
        lastDisasterDay = save.lastDisasterDay;
        pendingDailyRoll = save.pendingDisasterRoll;
        milestonesReached = Mathf.Clamp(save.populationMilestonesReached, 0, PopulationMilestones.Length);
        milestonesShown = Mathf.Clamp(save.populationMilestonesShown, 0, milestonesReached);
        cityRuleAnnouncementsShown = Mathf.Clamp(save.cityRuleAnnouncementsShown, 0, CityRuleChanges.Announcements.Length);
        if (save.day < CityRuleChanges.FullMissingServicePenaltyDay)
            cityRuleAnnouncementsShown = Mathf.Min(cityRuleAnnouncementsShown, CityRuleChanges.Announcements.Length - 1);
    }

    private void Awake()
    {
        if (clock == null) clock = FindAnyObjectByType<TimeManager>();
        if (pollution == null) pollution = FindAnyObjectByType<PollutionSystem>();
        if (grid == null) grid = FindAnyObjectByType<GridPlacementSystem>();
    }
    private void OnEnable() { if (clock != null) clock.Midnight += QueueDailyRoll; }

    private void OnDisable()
    {
        if (clock != null) clock.Midnight -= QueueDailyRoll;
        StopAllCoroutines();
        if (conversation != null) Destroy(conversation.gameObject);
        if (overlay != null) Destroy(overlay);
        ReleasePause();
    }
    private void QueueDailyRoll(int day) => pendingDailyRoll = true;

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

        var selected = EventSystem.current != null ? EventSystem.current.currentSelectedGameObject : null;
        bool typing = selected != null && (selected.GetComponent<InputField>() != null || selected.GetComponent<TMP_InputField>() != null);
        var keyboard = Keyboard.current;
        if (enableTestKeys && !typing && keyboard != null)
        {
            if (keyboard.kKey.wasPressedThisFrame) { Trigger(DisasterKind.Fire); return; }
            if (keyboard.lKey.wasPressedThisFrame) { Trigger(DisasterKind.Flood); return; }
        }
        if (milestonesShown < milestonesReached && canPlayDialogue)
        {
            int residents = PopulationMilestones[milestonesShown];
            StartCoroutine(PlayDawnyCutscene($"You reached {residents} residents!", onFinished: () => milestonesShown++));
            return;
        }

        if (!pendingDailyRoll) return;
        pendingDailyRoll = false;
        if (clock.Day - lastDisasterDay <= cooldownDays || pollution == null) return;
        bool flood = MeetsNaturalDisasterThreshold(DisasterKind.Flood, clock.Day, pollution.TotalPollution) && Random.value < dailyChance;
        bool fire = MeetsNaturalDisasterThreshold(DisasterKind.Fire, clock.Day, pollution.TotalPollution) && Random.value < dailyChance;
        if (flood || fire)
            Trigger(flood && fire ? (Random.value < 0.5f ? DisasterKind.Flood : DisasterKind.Fire)
                : fire ? DisasterKind.Fire : DisasterKind.Flood);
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
        if (AnotherScreenOpen() || (notificationsEnabled && dialoguePrefab == null) || clock.Day < FirstDisasterDay)
            return false;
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
        if (IsCutsceneOpen || Time.unscaledTime >= summaryUntil || string.IsNullOrEmpty(LastSummary)) return;
        var style = new GUIStyle(GUI.skin.box)
        {
            font = GameTypography.Resolve(GUI.skin.box.font ?? GUI.skin.font)
        };
        GUI.Box(new Rect(20, Screen.height - 80, Mathf.Min(700, Screen.width - 40), 60), LastSummary, style);
    }
}
