using UnityEngine;

public enum DisasterKind { Flood, Fire, IndustrialFire }

/// <summary>Leaves occupancy and selling intact while disabling building contributions.</summary>
public sealed class DisasterDamage : MonoBehaviour
{
    private SpriteRenderer ruinRenderer;
    [SerializeField] private bool isDamaged;
    [SerializeField] private DisasterKind disaster;
    public bool IsDamaged => isDamaged;
    public DisasterKind Disaster => disaster;
    internal bool IsRuinedFactory => isDamaged && disaster == DisasterKind.IndustrialFire;

    public void Apply(DisasterKind kind)
    {
        if (kind == DisasterKind.Flood && GetComponent<GridPlaceable>()?.IsStoneBridge == true) return;
        if (isDamaged) return;
        isDamaged = true;
        disaster = kind;
        ApplyTint();
        if (GetComponent<GridPlaceable>()?.IsRoad == true)
            FindAnyObjectByType<GridPlacementSystem>()?.RefreshDisasterRoadAccess();
        GameState.Instance?.RefreshPopulation();
    }

    private void Start() { if (isDamaged) ApplyTint(); }

    private void ApplyTint()
    {
        if (IsRuinedFactory)
        {
            if (ruinRenderer != null) return;
            var ruin = Resources.Load<Sprite>("RuinedFactory");
            var renderer = GetComponentInChildren<SpriteRenderer>(true);
            if (ruin != null && renderer != null)
            {
                ShowFactoryRuin(ruin, renderer);
                return;
            }
        }
        Color tint = disaster is DisasterKind.Fire or DisasterKind.IndustrialFire
            ? new Color32(255, 95, 95, 255) : new Color32(90, 150, 255, 255);
        foreach (var renderer in GetComponentsInChildren<SpriteRenderer>(true))
            renderer.color = tint;
    }

    private void ShowFactoryRuin(Sprite ruin, SpriteRenderer factoryRenderer)
    {
        var visual = new GameObject("Ruined Factory Visual");
        visual.layer = factoryRenderer.gameObject.layer;
        visual.transform.SetParent(factoryRenderer.transform, false);
        var factory = factoryRenderer.sprite;
        if (factory != null)
        {
            // Keep the foundation at the original factory's ground position.
            float scale = factory.bounds.size.x / ruin.bounds.size.x;
            float centerX = factory.bounds.center.x - ruin.bounds.center.x * scale;
            float groundY = factory.bounds.min.y - ruin.bounds.min.y * scale;
            visual.transform.localScale = new Vector3(scale, scale, 1);
            visual.transform.localPosition = new Vector3(centerX, groundY, 0);
        }

        ruinRenderer = visual.AddComponent<SpriteRenderer>();
        ruinRenderer.sprite = ruin;
        ruinRenderer.sharedMaterial = factoryRenderer.sharedMaterial;
        ruinRenderer.sortingLayerID = factoryRenderer.sortingLayerID;
        ruinRenderer.sortingOrder = factoryRenderer.sortingOrder + 1;
        ruinRenderer.spriteSortPoint = SpriteSortPoint.Pivot;
        factoryRenderer.enabled = false;
    }
}
