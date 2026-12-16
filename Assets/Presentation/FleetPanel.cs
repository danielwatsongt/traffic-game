using Commute.Simulation;
using UnityEngine;
using System.Linq;

namespace Commute.Presentation
{
    public sealed partial class CommuteGame
    {
        private bool showFleet;
        private bool? collectionOverride;
        private int? truckOverride;
        private float? bikeOverride;
        private void ApplyFleetSchedule(FleetSettings fleet)
        {
            if (collectionOverride.HasValue) fleet.CollectionDay = collectionOverride.Value;
            if (truckOverride.HasValue) fleet.FleetSize = truckOverride.Value;
            if (bikeOverride.HasValue) fleet.MotorcycleShare = bikeOverride.Value;
        }
        private void FleetPanel(FleetSettings fleet)
        {
            if (!fleet.Enabled) return;
            if (GUILayout.Button(showFleet ? "Hide fleet settings" : "Fleet settings")) showFleet = !showFleet;
            if (!showFleet) return;
            if (GUILayout.Button("Next start · " + (collectionOverride == null ? "Seeded schedule" :
                collectionOverride.Value ? "Collection day" : "Ordinary day")))
                collectionOverride = collectionOverride == null ? true : collectionOverride.Value ? false : (bool?)null;
            int trucks = Mathf.RoundToInt(Slider("Trucks on restart", truckOverride ?? fleet.FleetSize, 0, 15));
            if (trucks != (truckOverride ?? fleet.FleetSize)) truckOverride = trucks;
            fleet.StopTicks = Mathf.RoundToInt(20 * Slider("Stop seconds", fleet.StopTicks * Traffic.Dt, 1, 15));
            fleet.Characters = GUILayout.Toggle(fleet.Characters, "New recurring drivers");
            fleet.Motorcycles = GUILayout.Toggle(fleet.Motorcycles, "Motorcycle arrivals");
            float share = Slider("Motorcycle share", fleet.MotorcycleShare, 0, .25f);
            if (!Mathf.Approximately(share, fleet.MotorcycleShare))
            {
                bikeOverride = share;
                fleet.MotorcycleShare = share;
            }
            if (GUILayout.Button("Restore seeded fleet on restart"))
            {
                collectionOverride = null;
                truckOverride = null;
                bikeOverride = null;
            }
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
