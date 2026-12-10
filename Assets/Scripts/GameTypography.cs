using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

[DefaultExecutionOrder(1000)]
internal sealed class GameTypography : MonoBehaviour
{
    private const string Preference = "Elysium.UseExpressway";
    private static GameTypography instance;
    private Font expressway;
    private TMP_FontAsset expresswayTmp;
    private bool useExpressway;
    private float nextRefresh;
    private readonly Dictionary<Text, Font> originalFonts = new();
    private readonly Dictionary<TMP_Text, TMP_FontAsset> originalTmpFonts = new();

    internal static bool UsesExpressway => instance != null && instance.useExpressway;

    internal static Font Resolve(Font original) => UsesExpressway ? instance.expressway : original;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void Create()
    {
        Font font = Resources.Load<Font>("Expressway");
        if (font == null) return;
        var host = new GameObject("Game Typography");
        DontDestroyOnLoad(host);
        instance = host.AddComponent<GameTypography>();
        instance.expressway = font;
        instance.useExpressway = PlayerPrefs.GetInt(Preference, 0) != 0;
    }

    internal static void Toggle()
    {
        if (instance == null) return;
        instance.useExpressway = !instance.useExpressway;
        PlayerPrefs.SetInt(Preference, instance.useExpressway ? 1 : 0);
        PlayerPrefs.Save();
        instance.Refresh();
    }

    private void OnEnable() => SceneManager.sceneUnloaded += ForgetUnloadedLabels;
    private void OnDisable() => SceneManager.sceneUnloaded -= ForgetUnloadedLabels;

    private void ForgetUnloadedLabels(Scene scene)
    {
        var labels = new List<Text>(originalFonts.Keys);
        foreach (var label in labels)
            if (label == null || label.gameObject.scene == scene) originalFonts.Remove(label);
        var tmpLabels = new List<TMP_Text>(originalTmpFonts.Keys);
        foreach (var label in tmpLabels)
            if (label == null || label.gameObject.scene == scene) originalTmpFonts.Remove(label);
    }

    private void LateUpdate()
    {
        if (Time.unscaledTime < nextRefresh) return;
        nextRefresh = Time.unscaledTime + .25f;
        Refresh();
    }

    private void Refresh()
    {
        foreach (var label in FindObjectsByType<Text>(FindObjectsInactive.Include))
        {
            if (label.GetComponentInParent<CityConsole>(true)?.ContainsLabel(label) == true) continue;
            if (!originalFonts.TryGetValue(label, out Font original))
                originalFonts.Add(label, original = label.font);
            Font font = useExpressway ? expressway : original;
            if (label.font != font) label.font = font;
        }

        foreach (var label in FindObjectsByType<TMP_Text>(FindObjectsInactive.Include))
        {
            if (!originalTmpFonts.TryGetValue(label, out TMP_FontAsset original))
                originalTmpFonts.Add(label, original = label.font);
            if (useExpressway && expresswayTmp == null)
            {
                expresswayTmp = TMP_FontAsset.CreateFontAsset(expressway);
                if (expresswayTmp != null) expresswayTmp.isMultiAtlasTexturesEnabled = true;
            }
            TMP_FontAsset font = useExpressway ? expresswayTmp ?? original : original;
            if (font != null && label.font != font) label.font = font;
        }
    }

    private void OnDestroy()
    {
        if (instance == this) instance = null;
        if (expresswayTmp != null) Destroy(expresswayTmp);
    }
}
