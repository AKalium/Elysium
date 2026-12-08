using System;
using System.Globalization;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

[DefaultExecutionOrder(-100)]
internal sealed class CityConsole : MonoBehaviour
{
    private static CityConsole active;
    internal static bool IsOpen => active != null;

    private GameState city;
    private CurrencySystem wallet;
    private GridPlacementSystem grid;
    private RectTransform overlay;
    private InputField input;
    private ScrollRect scroll;
    private RectTransform transcript;
    private Font font;
    private bool refocusPrompt;

    internal bool ContainsLabel(Text label) => overlay != null && label.transform.IsChildOf(overlay);

    internal void Initialize(GameState state, CurrencySystem currency, GridPlacementSystem placement)
    {
        city = state;
        wallet = currency;
        grid = placement;
    }

    private void Update()
    {
        var keyboard = Keyboard.current;
        if (keyboard == null) return;

        if (active == this)
        {
            if (refocusPrompt)
            {
                refocusPrompt = false;
                FocusPrompt();
            }
            if (keyboard.enterKey.wasPressedThisFrame || keyboard.numpadEnterKey.wasPressedThisFrame)
                Submit();
            return;
        }

        if (!keyboard.backquoteKey.wasPressedThisFrame || CityPauseMenu.BlocksGameplayInput ||
            DisasterSystem.IsCutsceneOpen || FindAnyObjectByType<IntroDialogue>() != null ||
            FindAnyObjectByType<EconomyBudgetUI>()?.IsReportOpen == true)
            return;

        if (overlay == null) Build();
        active = this;
        openedFrame = Time.frameCount;
        overlay.gameObject.SetActive(true);
        FocusPrompt();
    }

    private void LateUpdate()
    {
        if (active != this || Keyboard.current == null) return;
        var keyboard = Keyboard.current;
        if (keyboard.escapeKey.wasPressedThisFrame ||
            (keyboard.backquoteKey.wasPressedThisFrame && Time.frameCount != openedFrame))
            Close();
    }

    private int openedFrame;

    private void Submit()
    {
        string command = input.text;
        string result = RunCommand(command);
        AddTranscriptLine("PS > " + command);
        if (!string.IsNullOrEmpty(result)) AddTranscriptLine(result);
        input.transform.SetAsLastSibling();
        input.text = "";
        // The input field processes the same Enter and deactivates later in this frame.
        refocusPrompt = active == this;
    }

    private string RunCommand(string command)
    {
        string[] parts = command.Split((char[])null, StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 0) return "";
        if (parts.Length == 2 && parts[0].Equals("tri", StringComparison.OrdinalIgnoreCase))
        {
            BuildingIncidentKind? kind = parts[1].ToLowerInvariant() switch
            {
                "mfl" => BuildingIncidentKind.MachineryFailure,
                "wfa" => BuildingIncidentKind.WaterFailure,
                "pws" => BuildingIncidentKind.PollutedWater,
                "poa" => BuildingIncidentKind.PowerOutage,
                "rif" => BuildingIncidentKind.RoachInfestation,
                "acr" => BuildingIncidentKind.AcidRain,
                "hcs" => BuildingIncidentKind.HousingCrisis,
                "gsg" => BuildingIncidentKind.SustainabilityGrant,
                "apf" => BuildingIncidentKind.ApartmentFire,
                "idf" => BuildingIncidentKind.IndustrialFire,
                "inv" => BuildingIncidentKind.Investment,
                _ => null
            };
            if (!kind.HasValue) return "";
            if (FindAnyObjectByType<DisasterSystem>()?.TryForceBuildingIncident(kind.Value) != true)
            {
                if (kind == BuildingIncidentKind.PollutedWater)
                    return "Place City Hall before triggering polluted water.";
                if (kind == BuildingIncidentKind.MachineryFailure)
                    return "Place a factory before triggering machinery failure.";
                if (kind == BuildingIncidentKind.PowerOutage)
                    return "Place a non-park building before triggering a power outage.";
                if (kind == BuildingIncidentKind.RoachInfestation)
                    return "Place an apartment before triggering a roach infestation.";
                if (kind == BuildingIncidentKind.AcidRain)
                    return "Place City Hall before triggering acid rain.";
                if (kind == BuildingIncidentKind.HousingCrisis)
                    return "Place City Hall before triggering a housing crisis.";
                if (kind == BuildingIncidentKind.SustainabilityGrant)
                    return "Place City Hall before triggering a sustainability grant.";
                if (kind == BuildingIncidentKind.ApartmentFire)
                    return "Place an apartment before triggering an apartment fire.";
                if (kind == BuildingIncidentKind.IndustrialFire)
                    return "Place a factory before triggering an industrial fire.";
                if (kind == BuildingIncidentKind.Investment)
                    return "Place City Hall before triggering an investment offer.";
                return "Place an apartment before triggering a water failure.";
            }
            Close();
            return kind.Value switch
            {
                BuildingIncidentKind.PollutedWater => "Triggered pollution in the city water supply.",
                BuildingIncidentKind.MachineryFailure => "Triggered a machinery failure.",
                BuildingIncidentKind.PowerOutage => "Triggered a power outage.",
                BuildingIncidentKind.RoachInfestation => "Triggered a roach infestation.",
                BuildingIncidentKind.AcidRain => "Triggered acid rain.",
                BuildingIncidentKind.HousingCrisis => "Triggered a housing crisis.",
                BuildingIncidentKind.SustainabilityGrant => "Triggered a government sustainability grant.",
                BuildingIncidentKind.ApartmentFire => "Triggered an apartment fire.",
                BuildingIncidentKind.IndustrialFire => "Triggered an industrial fire.",
                BuildingIncidentKind.Investment => "Triggered an investment offer.",
                _ => "Triggered a water system failure."
            };
        }
        if (parts.Length == 1 && parts[0].Equals("sin", StringComparison.OrdinalIgnoreCase))
        {
            return FindAnyObjectByType<TutorialUI>(FindObjectsInactive.Include)?.SkipNewPlayerGuide() == true
                ? "Skipped the new player guide."
                : "";
        }
        if (parts.Length == 1 && parts[0].Equals("rall", StringComparison.OrdinalIgnoreCase))
        {
            int completed = grid.CompleteAllResearch();
            return completed > 0 ? $"Completed all research ({completed} new unlocks)." : "All research is already complete.";
        }
        if (parts.Length == 2 &&
            int.TryParse(parts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out int amount) && amount > 0)
        {
            if (parts[0].Equals("dlr", StringComparison.OrdinalIgnoreCase))
            {
                int before = wallet.Balance;
                wallet.AddFunds(amount);
                return $"Added ${(long)wallet.Balance - before:N0}. Balance: ${wallet.Balance:N0}.";
            }
            else if (parts[0].Equals("pop", StringComparison.OrdinalIgnoreCase))
            {
                int added = city.AddConsoleResidents(amount);
                return $"Added {added:N0} residents. Population: {city.Population:N0}.";
            }
            else if (parts[0].Equals("plu", StringComparison.OrdinalIgnoreCase))
            {
                var pollution = FindAnyObjectByType<PollutionSystem>();
                if (pollution == null) return "";
                int before = pollution.TotalPollution;
                pollution.AddPollution(amount);
                return $"Added {pollution.TotalPollution - before:N0} pollution. Total: {pollution.TotalPollution:N0}.";
            }
        }
        return "";
    }

    private void AddTranscriptLine(string value)
    {
        var row = CreateTranscriptRow("Transcript Line");
        AddText(value, row, 1, 1, 20);
    }

    private RectTransform CreateTranscriptRow(string name)
    {
        var row = CreateRegion(name, transcript, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
        row.gameObject.AddComponent<LayoutElement>().preferredHeight = 29;
        return row;
    }

    private void FocusPrompt()
    {
        LayoutRebuilder.ForceRebuildLayoutImmediate(transcript);
        Canvas.ForceUpdateCanvases();
        scroll.StopMovement();
        scroll.verticalNormalizedPosition = 0;
        input.Select();
        input.ActivateInputField();
    }

    private void Build()
    {
        font = Font.CreateDynamicFontFromOSFont(new[] { "Consolas", "Courier New", "monospace" }, 20)
            ?? Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        overlay = new GameObject("Developer Console", typeof(RectTransform), typeof(Canvas),
            typeof(CanvasScaler), typeof(GraphicRaycaster)).GetComponent<RectTransform>();
        overlay.SetParent(transform, false);
        var canvas = overlay.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 20000;
        var scaler = overlay.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1280, 720);

        var shade = CreateRegion("Backdrop", overlay, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
        shade.gameObject.AddComponent<Image>().color = new Color32(12, 16, 15, 185);
        var panel = CreateRegion("Console Panel", shade, new Vector2(.15f, .57f), new Vector2(.85f, .93f),
            Vector2.zero, Vector2.zero);
        panel.gameObject.AddComponent<Image>().color = Color.black;

        var viewport = CreateRegion("Console Viewport", panel, Vector2.zero, Vector2.one,
            new Vector2(16, 12), new Vector2(-16, -12));
        viewport.gameObject.AddComponent<RectMask2D>();
        transcript = CreateRegion("Console Transcript", viewport, new Vector2(0, 1), Vector2.one,
            Vector2.zero, Vector2.zero);
        transcript.pivot = new Vector2(.5f, 1);
        var layout = transcript.gameObject.AddComponent<VerticalLayoutGroup>();
        layout.childControlHeight = true;
        layout.childControlWidth = true;
        layout.childForceExpandHeight = false;
        var fitter = transcript.gameObject.AddComponent<ContentSizeFitter>();
        fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
        scroll = panel.gameObject.AddComponent<ScrollRect>();
        scroll.viewport = viewport;
        scroll.content = transcript;
        scroll.horizontal = false;
        scroll.movementType = ScrollRect.MovementType.Clamped;
        scroll.scrollSensitivity = 30;

        var field = CreateTranscriptRow("Command");
        var prompt = AddText("PS > ", field, 1, 1, 20).rectTransform;
        prompt.anchorMin = Vector2.zero;
        prompt.anchorMax = new Vector2(0, 1);
        prompt.offsetMax = new Vector2(60, 0);
        var background = field.gameObject.AddComponent<Image>();
        background.color = Color.clear;
        input = field.gameObject.AddComponent<InputField>();
        input.targetGraphic = background;
        input.textComponent = AddText("", field, 1, 1, 20);
        input.textComponent.rectTransform.anchorMin = Vector2.zero;
        input.textComponent.rectTransform.anchorMax = Vector2.one;
        input.textComponent.rectTransform.offsetMin = new Vector2(60, 0);
        input.textComponent.rectTransform.offsetMax = Vector2.zero;
        input.characterLimit = 64;
        input.onValidateInput += (_, _, character) => character == '`' ? '\0' : character;
    }

    private Text AddText(string value, RectTransform parent, float top, float height, int size)
    {
        var rect = CreateRegion("Label", parent, new Vector2(0, top - height), new Vector2(1, top),
            Vector2.zero, Vector2.zero);
        var label = rect.gameObject.AddComponent<Text>();
        label.font = font;
        label.text = value;
        label.fontSize = size;
        label.resizeTextForBestFit = true;
        label.resizeTextMinSize = 10;
        label.resizeTextMaxSize = size;
        label.alignment = TextAnchor.MiddleLeft;
        label.color = Color.white;
        label.raycastTarget = false;
        label.supportRichText = false;
        return label;
    }

    private static RectTransform CreateRegion(string name, RectTransform parent, Vector2 minimum, Vector2 maximum,
        Vector2 insetMinimum, Vector2 insetMaximum)
    {
        var rect = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
        rect.SetParent(parent, false);
        rect.anchorMin = minimum;
        rect.anchorMax = maximum;
        rect.offsetMin = insetMinimum;
        rect.offsetMax = insetMaximum;
        return rect;
    }

    private void Close()
    {
        if (active != this) return;
        active = null;
        refocusPrompt = false;
        input.DeactivateInputField();
        EventSystem.current?.SetSelectedGameObject(null);
        overlay.gameObject.SetActive(false);
    }

    private void OnDisable() => Close();
}
