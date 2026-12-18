using System.Collections.Generic;
using System.Linq;
using Commute.Simulation;
using UnityEngine;

namespace Commute.Gameplay
{
    public sealed partial class CityGeometry
    {
        // A protected left is a separate three-aperture arrow head. Circular green
        // permits turns subject to yielding. Arrow green is reserved for protection.
        private sealed class LaneHead
        {
            public Lane Lane;
            public Renderer[] Circles, Arrows;
            public SignalAspect? Last;
        }

        private readonly List<LaneHead> heads = new();

        private readonly HashSet<int> stopBars = new(), yields = new();

        private void BreakwaterApproach(Lane lane, bool stop, bool yield)
        {
            if (stop) stopBars.Add(lane.Id);
            if (yield) yields.Add(lane.Id);
            var street = city.Streets[lane.Road];

            void Board(float station, string label, bool reverse, Material plate)
            {
                var at = Unity(lane.At(station, out var direction));
                var heading = Unity(direction);
                var right = Vector3.Cross(Vector3.up, heading).normalized;
                float offset = lane.Width * (street.OneWay ? lane.Side - (street.Lanes - 1) * .5f :
                    lane.Side + .5f);
                var support = at + right * (street.HalfPavement - offset + .78f);
                Sign(label, support + Vector3.up * 2.5f, reverse ? -heading : heading, plate, 3.25f, roads, support);
            }

            if (yield && lane.Length > 45)
            {
                var mark = Unity(lane.At(lane.Length - 36, out var bearing));
                var right = Vector3.Cross(Vector3.up, Unity(bearing)).normalized;
                var support = mark + right * (street.HalfPavement - (lane.Side + .5f) * lane.Width + 1);
                Sign(BreakwaterGuides.CircleAssignment(roads, lane).ToUpperInvariant(),
                    mark + Vector3.up * 6, Unity(bearing), signBlue, lane.Width - .1f, roads, support);
            }
            if (lane.Id != roads.OutsideLane[lane.Id]) return;
            if (street.OneWay && !street.Divided && !street.Freeway && street.Class != RoadClass.Ramp &&
                street.Class != RoadClass.Circulating && lane.Length > 36)
            {
                Board(8, "ONE WAY  ↑", false, Dark);
                Board(lane.Length - 8, "DO NOT ENTER", true, red);
            }
            if (lane.Name == "Ranch" && lane.Points[0].X > lane.Points[^1].X &&
                roads.LegalMovements[lane.Id].Any(id => roads.Lanes[id].Name == "Ranch slip"))
                Board(lane.Length - 70, "PERIMETER W  →", false, signBlue);
            if (roads.Controls[lane.To] == Control.Priority && roads.ApproachHasPriority(lane))
                Board(Mathf.Max(12, lane.Length - 50), "PRIORITY", false, signBlue);
            if ((street.Freeway && lane.Length > 450 || !street.Freeway && lane.Length > 150) &&
                street.Class != RoadClass.Circulating)
            {
                int speed = Mathf.RoundToInt(lane.Speed * 3.6f);
                Board(38, $"LIMIT {speed} KM/H", false, Dark);
            }
        }

        private void BreakwaterSignal(Lane lane, Vector3 end, Vector3 forward, Vector3 right)
        {
            const float height = 6.25f;
            var up = Vector3.up;
            var road = city.Streets[lane.Road];
            forward = Vector3.ProjectOnPlane(forward, up).normalized;
            var rotation = Quaternion.LookRotation(forward);
            var position = end + up * height + forward * 3;
            var permitted = roads.LegalMovements[lane.Id];
            bool left = false, straight = false, turnRight = false, returns = false;
            foreach (var id in permitted)
            {
                var exit = roads.Lanes[id];
                switch (BreakwaterGuides.Turn(roads, lane, exit))
                {
                    case ManeuverArrow.Left: left = true; break;
                    case ManeuverArrow.Right: turnRight = true; break;
                    case ManeuverArrow.UTurn:
                        returns = true;
                        left |= roads.SignalLeftTurn(lane, exit);
                        break;
                    default: straight = true; break;
                }
            }

            if (lane.Id == roads.OutsideLane[lane.Id])
            {
                int count = roads.Incoming[lane.To].Count(id => roads.Lanes[id].Road == lane.Road);
                var top = position + right * (lane.Width * .5f + 1.8f) + up * .87f;
                float arm = lane.Width * (count - .5f) + 2.5f;
                // A lateral search alone can end in a neighbouring lane at
                // skewed interchanges. Also step back along the approach and
                // cantilever forward to keep the lamps over their stop lines.
                const float poleHeight = height + .87f;
                Vector3 pole = top;
                bool found = false;
                for (int step = 0; step <= 30 && !found; step++)
                for (int back = 0; back <= Mathf.Min(step, 12); back++)
                {
                    float extension = (step - back) * .8f;
                    var candidate = top + right * extension - forward * back;
                    if (!ClearOfRoads(roads, candidate - up * poleHeight, .33f, poleHeight)) continue;
                    pole = candidate;
                    arm += extension;
                    top += right * extension;
                    found = true;
                    if (back > 0)
                    {
                        var boom = Box("Mast return", (pole + top) * .5f, new Vector3(.18f, .18f, back), Dark);
                        boom.transform.rotation = rotation;
                    }
                    break;
                }
                if (!found) Debug.LogWarning($"No clear signal support for lane {lane.Id}");
                Box("Signal pole", pole - up * poleHeight * .5f, new Vector3(.2f, poleHeight, .2f), Dark);
                var beam = Box("Mast arm", top - right * (arm * .5f), new Vector3(arm, .18f, .18f), Dark);
                beam.transform.rotation = rotation;
                var cross = roads.Outgoing[lane.To].Select(id => roads.Lanes[id])
                    .FirstOrDefault(other => other.Road != lane.Road && other.To != lane.From &&
                        !string.IsNullOrEmpty(other.Name) && (roads.SignalLeftTurn(lane, other) || IsRight(other)));
                if (cross != null)
                    Sign(cross.Name.ToUpperInvariant(), top + up * .68f - right * 2, forward, signBlue, 4, roads, top);
            }

            bool IsRight(Lane other)
            {
                other.At(0, out var h);
                return Vector3.Dot(right, Unity(h)) > .35f;
            }

            var head = new LaneHead { Lane = lane, Circles = Lenses(position, false) };
            if (left) head.Arrows = Lenses(position - right * .75f, true);
            heads.Add(head);
            string assignment = (returns ? "U " : "") + (left ? "← " : "") + (straight ? "↑ " : "") + (turnRight ? "→" : "");
            if (assignment.Length == 0) return;
            // Place the lane assignment upstream of the stop line, keeping the
            // destination sign and lamps visible for the final approach.
            var board = Unity(lane.At(Mathf.Max(3, lane.Length - 56), out var bearing));
            float lateral = lane.Width * (road.OneWay ? lane.Side - (road.Lanes - 1) * .5f : lane.Side + .5f);
            var support = board + Vector3.Cross(up, Unity(bearing)).normalized * (road.HalfPavement - lateral + 1);
            if (lane.Length >= 90 && road.Lanes > 1)
                Sign(assignment.Trim(), board + up * height, Unity(bearing), signBlue, 2.35f, roads, support);

            var arrowPoint = lane.At(Mathf.Max(3, lane.Length - 17), out var travel);
            var heading = Unity(travel);
            var side = Vector3.Cross(up, heading).normalized;
            var mark = Unity(arrowPoint) + up * (City.RoadHeight + .035f);
            if (lane.Length < 23) return;
            Line(mark - heading * 2, mark);
            if (straight) Arrow(heading);
            if (left) Arrow(-side);
            if (turnRight) Arrow(side);

            void Line(Vector3 a, Vector3 b) =>
                Strip(new[] { Numeric(a), Numeric(b) }, -.12f, .12f, 0, white, false);

            void Arrow(Vector3 vector)
            {
                Vector3 tip = mark + vector * 1.32f;
                Vector3 spread = Vector3.Cross(up, vector) * .42f;
                Line(mark, tip - vector * .48f);
                Surface("Lane assignment", new[] { tip, tip - vector * .65f + spread,
                    tip - vector * .65f - spread }, new List<int> { 0, 1, 2 }, white, false);
            }

            Renderer[] Lenses(Vector3 center, bool arrow)
            {
                var housing = Box(arrow ? "Arrow housing" : "Signal housing", center,
                    new Vector3(arrow ? .78f : .62f, 1.68f, .37f), Dark);
                housing.transform.rotation = rotation;
                var lenses = new Renderer[3];
                for (int slot = 0; slot < 3; slot++)
                {
                    var lens = center - forward * .203f + up * ((1 - slot) * .52f);
                    var vertices = new List<Vector3>();
                    var triangles = new List<int>();
                    Vector3 Point(float x, float y) => lens + right * x + up * y;
                    if (arrow)
                    {
                        vertices.AddRange(new[] { Point(-.32f, 0), Point(-.05f, .22f), Point(-.05f, .075f),
                            Point(.30f, .075f), Point(.30f, -.075f), Point(-.05f, -.075f), Point(-.05f, -.22f) });
                        triangles.AddRange(new[] { 0, 1, 6, 2, 3, 4, 2, 4, 5 });
                    }
                    else
                    {
                        vertices.Add(lens);
                        for (int n = 0; n < 12; n++)
                        {
                            float angle = n * Mathf.PI / 6;
                            vertices.Add(Point(.21f * Mathf.Sin(angle), .21f * Mathf.Cos(angle)));
                            triangles.Add(0); triangles.Add(n + 1); triangles.Add(1 + (n + 1) % 12);
                        }
                    }
                    lenses[slot] = MakeMesh(arrow ? "Protected turn lamp" : "Circular lamp",
                        vertices.ToArray(), triangles, Dark, false).GetComponent<Renderer>();
                }
                return lenses;
            }
        }

        private void UpdateBreakwaterSignals(Traffic traffic)
        {
            foreach (var head in heads)
            {
                var aspect = traffic.SignalFor(head.Lane);
                if (head.Last == aspect) continue;
                head.Last = aspect;
                bool protectedTurn = aspect == SignalAspect.LeftArrow;
                head.Circles[0].sharedMaterial = aspect == SignalAspect.Red || protectedTurn ? red : Dark;
                head.Circles[1].sharedMaterial = aspect == SignalAspect.Amber ? amber : Dark;
                head.Circles[2].sharedMaterial = aspect == SignalAspect.Green ? green : Dark;
                if (head.Arrows == null) continue;
                head.Arrows[0].sharedMaterial = aspect == SignalAspect.Red ? red : Dark;
                head.Arrows[1].sharedMaterial = aspect == SignalAspect.Amber ? amber : Dark;
                head.Arrows[2].sharedMaterial = protectedTurn ? green : Dark;
            }
        }
    }
}
