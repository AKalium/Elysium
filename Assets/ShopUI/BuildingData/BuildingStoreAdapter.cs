
using System;
using UnityEngine;

public class BuildingStoreAdapter : MonoBehaviour
{
    [Serializable]
    public class BuildingMapping
    {
        public BuildingData building;
        public int placementIndex;
    }

    [Header("Placement System")]
    [SerializeField] private GridPlacementSystem placementSystem;
    internal bool IsReclaiming => placementSystem != null && placementSystem.IsReclaiming;

    [Header("Building Mappings")]
    [SerializeField] private BuildingMapping[] mappings;

    public int GetPlacementCost(BuildingData building)
    {
        if (placementSystem == null || building == null || mappings == null) return -1;
        foreach (var mapping in mappings)
            if (mapping != null && mapping.building == building)
                return placementSystem.GetConstructionCost(mapping.placementIndex);
        return -1;
    }

    public void RegisterBuilding(BuildingData building)
    {
        if (placementSystem == null) placementSystem = FindAnyObjectByType<GridPlacementSystem>();
        if (placementSystem == null) return;
        int index = placementSystem.RegisterBuilding(building);
        if (mappings == null) mappings = new BuildingMapping[0];
        foreach (var mapping in mappings)
        {
            if (mapping == null || mapping.building != building) continue;
            mapping.placementIndex = index;
            return;
        }
        System.Array.Resize(ref mappings, mappings.Length + 1);
        mappings[mappings.Length - 1] = new BuildingMapping { building = building, placementIndex = index };
    }

    public bool HasRequiredMayorsOffice(BuildingData building) =>
        placementSystem != null && placementSystem.HasRequiredMayorsOffice(building);

    internal bool IsBuildingUnlocked(BuildingData building) =>
        building != null && (!GridPlacementSystem.RequiresTechUnlock(building.BuildingId) ||
            (placementSystem != null && placementSystem.IsBuildingUnlocked(building.BuildingId)));

    public bool SelectBuilding(BuildingData building)
    {
        if (placementSystem == null || IsReclaiming || !IsBuildingUnlocked(building) || GetPlacementCost(building) < 0)
        {
            Debug.LogWarning("Missing placement system or building data.");
            return false;
        }

        foreach (BuildingMapping mapping in mappings)
        {
            if (mapping.building == building)
            {
                placementSystem.SelectPlaceable(mapping.placementIndex);

                Debug.Log("Placement activated: " + building.BuildingName);
                return true;
            }
        }

        Debug.LogWarning(
            "No placement mapping found for: " + building.BuildingName
        );

        return false;
    }
}
