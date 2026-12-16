using Commute.Simulation;
using UnityEngine;
using System.Linq;

namespace Commute.Presentation
{
    public sealed partial class CommuteGame
    {
        private bool showFleet;
        private void FleetPanel(FleetSettings fleet)
        {
            if (!fleet.Enabled) return;
            if (GUILayout.Button(showFleet ? "Hide fleet settings" : "Fleet settings")) showFleet = !showFleet;
            if (!showFleet) return;
            fleet.CollectionDay = GUILayout.Toggle(fleet.CollectionDay, "Collection day");
            fleet.FleetSize = Mathf.RoundToInt(Slider("Collection trucks", fleet.FleetSize, 0, 15));
            fleet.StopTicks = Mathf.RoundToInt(20 * Slider("Stop seconds", fleet.StopTicks * Traffic.Dt, 1, 25));
            fleet.Characters = GUILayout.Toggle(fleet.Characters, "New recurring drivers");
            fleet.Motorcycles = GUILayout.Toggle(fleet.Motorcycles, "Motorcycle arrivals");
            fleet.MotorcycleShare = Slider("Motorcycle share", fleet.MotorcycleShare, 0, .25f);
            fleet.FilteringSpeed = Slider("Filtering m/s", fleet.FilteringSpeed, 1, 10);
            fleet.RiderCaution = Slider("Rider caution", fleet.RiderCaution, .5f, 2);
            fleet.Police = GUILayout.Toggle(fleet.Police, "Traffic breaks");
            fleet.PoliceChance = Slider("Break chance", fleet.PoliceChance, 0, 1);
            fleet.PoliceIntensity = Slider("Break intensity", fleet.PoliceIntensity, 0, 1);
            fleet.PoliceHoldTicks = Mathf.RoundToInt(20 * Slider("Break seconds", fleet.PoliceHoldTicks * Traffic.Dt, 2, 24));
            fleet.PoliceCooldown = Mathf.RoundToInt(20 * Slider("Cooldown seconds", fleet.PoliceCooldown * Traffic.Dt, 10, 300));
            fleet.PoliceRoad = Mathf.RoundToInt(Slider("Road (-1 auto)", fleet.PoliceRoad, -1, graph.Lanes.Max(l => l.Road)));
        }
    }
}
