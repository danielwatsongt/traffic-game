using System;
using System.Linq;
using Commute.Simulation;
using UnityEngine;

namespace Commute.Presentation
{
    public sealed partial class CommuteGame
    {
        private int stopGroup, stopIndex;
        private static readonly string[] Groups = { "Garage", "Lot", "Place" };
        private string[] stopNames;
        private ParkingFacility[] stopFacilities;

        private void DrawDestinationPicker()
        {
            if (testing || !graph.IsBreakwater || run.Arrival >= 0) return;
            GUILayout.BeginHorizontal();
            GUILayout.Label("GPS  " + (gps.Destination?.Name ?? "Work"));
            if (GUILayout.Button("Clear to work"))
            {
                gps.ResetDestination();
                RefreshNavigationAfterPlacement();
            }
            GUILayout.EndHorizontal();
            int group = GUILayout.Toolbar(stopGroup,Groups);
            if (group != stopGroup || stopNames == null)
            {
                stopGroup = group;
                stopIndex = 0;
                var kind = group == 0 ? FacilityKind.Garage : FacilityKind.Lot;
                stopFacilities = graph.Facilities.Where(f => f.Kind == kind).ToArray();
                stopNames = group == 2
                    ? graph.Trips.Places.Keys.OrderBy(name=>name,StringComparer.Ordinal).ToArray()
                    : stopFacilities.Select(f=>f.Name).ToArray();
            }
            if (stopNames.Length == 0) return;
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("<", GUILayout.Width(30))) stopIndex = (stopIndex+stopNames.Length-1)%stopNames.Length;
            GUILayout.Label(stopNames[stopIndex]);
            if (GUILayout.Button(">", GUILayout.Width(30))) stopIndex = (stopIndex+1)%stopNames.Length;
            if (GUILayout.Button("Route"))
            {
                if (group == 2) gps.SetDestination(stopNames[stopIndex]);
                else gps.SetDestination(stopFacilities[stopIndex]);
                RefreshNavigationAfterPlacement();
            }
            GUILayout.EndHorizontal();
            GUILayout.Label("Only parking at work ends the commute.");
        }
    }
}
