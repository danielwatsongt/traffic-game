using System.Collections.Generic;
using Commute.Simulation;
using UnityEngine;
using N3 = System.Numerics.Vector3;

namespace Commute.Gameplay
{
    public sealed partial class CityGeometry
    {
        // Authoring-time only. A logical lane can be several kilometres long.
        // Give a five-metre barrier sample constant local projection work.
        private readonly Dictionary<(int x, int z), List<(Lane lane, int index)>> laneSegments = new();
        private const int ProjectionCell = 24;
        private static int CellAt(float x) => Mathf.FloorToInt(x / ProjectionCell);

        // The continuous height query alone cannot guarantee that a coarse
        // terrain triangle stays under an oblique lane. Reserve a ceiling for
        // the four corners of every terrain cell touched by the wheel paths.
        private readonly Dictionary<(int x, int z), float> cutCeilings = new();
        private const int TerrainStep = 12;

        private void CoverRoad(Lane lane)
        {
            var path = lane.Points;
            for (int i = 1; i < path.Length; i++)
            {
                var a = path[i - 1];
                var b = path[i];
                float ceiling = Mathf.Min(a.Y, b.Y) - .08f;
                int x0 = Mathf.FloorToInt((Mathf.Min(a.X, b.X) - 1.4f) / TerrainStep);
                int x1 = Mathf.FloorToInt((Mathf.Max(a.X, b.X) + 1.4f) / TerrainStep) + 1;
                int z0 = Mathf.FloorToInt((Mathf.Min(a.Z, b.Z) - 1.4f) / TerrainStep);
                int z1 = Mathf.FloorToInt((Mathf.Max(a.Z, b.Z) + 1.4f) / TerrainStep) + 1;
                for (int x = x0; x <= x1; x++)
                for (int z = z0; z <= z1; z++)
                {
                    if (!cutCeilings.TryGetValue((x, z), out float existing) || existing > ceiling)
                        cutCeilings[(x, z)] = ceiling;
                }
            }
        }

        private void IndexLaneSegments()
        {
            foreach (var lane in roads.Lanes)
            {
                CoverRoad(lane);
                foreach (int next in roads.LegalMovements[lane.Id]) CoverRoad(roads.Movement(lane.Id, next));
            }
            foreach (var lane in roads.Lanes)
            for (int i = 1; i < lane.Points.Length; i++)
            {
                N3 a = lane.Points[i - 1], b = lane.Points[i];
                int left = CellAt(Mathf.Min(a.X, b.X)), right = CellAt(Mathf.Max(a.X, b.X));
                int bottom = CellAt(Mathf.Min(a.Z, b.Z)), top = CellAt(Mathf.Max(a.Z, b.Z));
                for (int x = left; x <= right; x++)
                for (int z = bottom; z <= top; z++)
                {
                    if (!laneSegments.TryGetValue((x, z), out var cell))
                        laneSegments.Add((x, z), cell = new List<(Lane, int)>());
                    cell.Add((lane, i));
                }
            }
        }

        private bool AboveFreeway(Vector3 p)
        {
            const float reach = 10;
            for (int x = CellAt(p.x - reach); x <= CellAt(p.x + reach); x++)
            for (int z = CellAt(p.z - reach); z <= CellAt(p.z + reach); z++)
            {
                if (!laneSegments.TryGetValue((x, z), out var cell)) continue;
                foreach (var (lane, index) in cell)
                {
                    if (!lane.Freeway) continue;
                    var delta = lane.Points[index] - Numeric(p);
                    if (delta.Y < 1 && delta.Y > -24 && delta.X * delta.X + delta.Z * delta.Z < reach * reach)
                        return true;
                }
            }
            return false;
        }

        private enum Check { Rail, Stripe, Lot }

        private bool TouchesSegment(N3 point, Check check, City.Street own = null,
            float radius = 0, float height = 0)
        {
            float range = check == Check.Rail ? RailClearance : radius + 6;
            int left = CellAt(point.X - range), right = CellAt(point.X + range);
            int bottom = CellAt(point.Z - range), top = CellAt(point.Z + range);
            for (int x = left; x <= right; x++)
            for (int z = bottom; z <= top; z++)
            {
                if (!laneSegments.TryGetValue((x, z), out var cell)) continue;
                foreach (var (lane, index) in cell)
                {
                    var street = city.Streets[lane.Road];
                    if (check == Check.Stripe && (street == own || !IsFreeFlow(street))) continue;
                    var a = lane.Points[index - 1];
                    var b = lane.Points[index];
                    float dx = b.X - a.X, dz = b.Z - a.Z;
                    float px = point.X - a.X, pz = point.Z - a.Z;
                    float t = Mathf.Clamp01((dx * px + dz * pz) / Mathf.Max(.00001f, dx * dx + dz * dz));
                    float dy = a.Y + t * (b.Y - a.Y) - point.Y;
                    float clearance;
                    if (check == Check.Lot)
                    {
                        if (dy - .8f > height || dy + 2.1f < 0) continue;
                        clearance = radius + lane.Width * .5f + 1.4f;
                    }
                    else if (check == Check.Rail)
                    {
                        if (Mathf.Abs(dy) >= 2.5f) continue;
                        clearance = RailClearance;
                    }
                    else
                    {
                        if (Mathf.Abs(dy) > .14f) continue;
                        float station = lane.Distances[index - 1] + t * (lane.Distances[index] - lane.Distances[index - 1]);
                        if (station < .1f || station > lane.Length - .1f) continue;
                        clearance = lane.Width * .49f + (lane.Id == roads.OutsideLane[lane.Id] ? street.Shoulder : 0);
                    }
                    px -= dx * t;
                    pz -= dz * t;
                    if (px * px + pz * pz < clearance * clearance) return true;
                }
            }
            return false;
        }
    }
}
