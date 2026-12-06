using UnityEngine;
using UnityEngine.UI;

public class CityHappinessHUD : MonoBehaviour
{
    [SerializeField] private GridPlacementSystem grid;
    [SerializeField] private Text happinessText;
    [SerializeField] private Image happinessBarFill;
    [SerializeField] private Text breakdownText;

    private float nextRefresh;

    private void Update()
    {
        if (grid == null || Time.unscaledTime < nextRefresh) return;
        nextRefresh = Time.unscaledTime + 0.25f;

        int totalResidents = 0;
        double totalHappiness = 0;
        double totalBase = 0;
        double totalServices = 0;
        double totalParks = 0;
        double totalUnemployment = 0;
        double totalPollution = 0;

        foreach (var item in grid.GetPlacedObjects())
        {
            var home = item.Object.GetComponent<GridPlaceable>();
            if (home == null || home.ResidentsProvided == 0) continue;

            ApartmentStatsUI.CalculateHappiness(grid, home, out _, out int residents, out _, out _,
                out int unemployment, out int pollution, out int happiness, out float services, out int parks);

            totalResidents += residents;
            totalHappiness += (double)happiness * residents;
            totalBase += (double)home.BaseHappiness * residents;
            totalServices += (double)services * residents;
            totalParks += (double)parks * residents;
            totalUnemployment += (double)unemployment * residents;
            totalPollution += (double)pollution * residents;
        }

        double average = totalResidents == 0 ? 0 : totalHappiness / totalResidents;
        if (happinessText != null) happinessText.text = $"Happiness: {average:0} / 100";
        if (happinessBarFill != null) happinessBarFill.fillAmount = (float)(average / 100);
        if (breakdownText == null) return;

        breakdownText.text = totalResidents == 0 ? "HAPPINESS BREAKDOWN\n\nNo residents yet." :
            "HAPPINESS BREAKDOWN\n\n" +
            $"Base happiness: +{totalBase / totalResidents:0.0}\n" +
            $"Public services: {totalServices / totalResidents:+0.0;-0.0;0.0}\n" +
            $"Nearby parks and resorts: +{totalParks / totalResidents:0.0}\n" +
            $"Unemployment: -{totalUnemployment / totalResidents:0.0}\n" +
            $"Pollution: -{totalPollution / totalResidents:0.0}\n\n" +
            $"Overall happiness: {average:0} / 100";
    }
}
