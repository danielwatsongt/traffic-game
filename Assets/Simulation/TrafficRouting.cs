using System;
using System.Collections.Generic;
using System.Numerics;

namespace Commute.Simulation
{
    public sealed partial class RoadNetwork
    {
        // NPC routes use the exact ordering and admissible heuristic of Route.
        // A simulation owns one workspace. No scratch state lives on the graph,
        // which can be shared by several independent traffic/replay runs.
        internal sealed class TrafficRouting
        {
            private readonly RoadNetwork graph;
            private readonly float[] distance;
            private readonly int[] previous;
            private readonly List<(float score, int node, float cost)> pending;

            internal TrafficRouting(RoadNetwork graph)
            {
                this.graph = graph;
                distance = new float[graph.Nodes.Length];
                previous = new int[graph.Nodes.Length];
                pending = new List<(float, int, float)>(graph.Nodes.Length);
            }

            internal int[] Find(int start, int destination, Func<Lane, float> cost, int avoidFirstReturn,
                bool includePlayerReturns = false)
            {
                if (start == destination) return Array.Empty<int>();
                pending.Clear();
                Array.Fill(distance, float.PositiveInfinity);
                distance[start] = 0;
                pending.Add((0, start, 0));
                while (pending.Count != 0)
                {
                    var next = Pop();
                    if (next.cost != distance[next.node]) continue;
                    if (next.node == destination) return Path(start, destination);
                    foreach (int id in graph.Outgoing[next.node])
                    {
                        var lane = graph.Lanes[id];
                        if (!includePlayerReturns && graph.PlayerOnly(lane) ||
                            next.node == start && lane.To == avoidFirstReturn) continue;
                        float candidate = next.cost + Math.Max(lane.Length / lane.Speed, cost(lane));
                        if (candidate >= distance[lane.To]) continue;
                        distance[lane.To] = candidate;
                        previous[lane.To] = id;
                        float estimate = Vector3.Distance(graph.Nodes[lane.To], graph.Nodes[destination]) *
                            graph.secondsPerMeter;
                        Push((candidate + estimate, lane.To, candidate));
                    }
                }
                return Array.Empty<int>();
            }

            private int[] Path(int start, int destination)
            {
                int count = 0;
                for (int node = destination; node != start; node = graph.Lanes[previous[node]].From) count++;
                var path = new int[count];
                for (int node = destination; node != start; node = graph.Lanes[previous[node]].From)
                    path[--count] = previous[node];
                return path;
            }

            // Strict distance relaxation prevents identical entries. Older
            // distances for the same node are discarded on removal.
            private void Push((float score, int node, float cost) item)
            {
                int index = pending.Count;
                pending.Add(item);
                while (index > 0)
                {
                    int parent = (index - 1) / 2;
                    if (pending[parent].CompareTo(item) <= 0) break;
                    pending[index] = pending[parent];
                    index = parent;
                }
                pending[index] = item;
            }

            private (float score, int node, float cost) Pop()
            {
                var result = pending[0];
                int last = pending.Count - 1;
                var item = pending[last];
                pending.RemoveAt(last);
                if (last == 0) return result;
                int index = 0;
                while (index * 2 + 1 < last)
                {
                    int child = index * 2 + 1;
                    if (child + 1 < last && pending[child + 1].CompareTo(pending[child]) < 0) child++;
                    if (pending[child].CompareTo(item) >= 0) break;
                    pending[index] = pending[child];
                    index = child;
                }
                pending[index] = item;
                return result;
            }
        }
    }
}
