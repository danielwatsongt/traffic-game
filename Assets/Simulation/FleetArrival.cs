using System;

namespace Commute.Simulation
{
    public sealed partial class Traffic
    {
        private sealed class Approach
        {
            public Lane Source;
            public int[] Route;
            public float Station;
        }

        // Search backwards from the encounter, through legal turns. The hidden
        // spawn needs enough driving to fill the lead time imposed by visibility.
        private Approach Intercept(Lane target, float seconds, float pace)
        {
            if (seconds < 4 || seconds > 105 || VisibilityCenter == null) return null;
            int budget = 80;
            var reverse = new int[14];
            return Search(target, 0, seconds);

            Approach Search(Lane exit, int depth, float remaining)
            {
                if (depth >= reverse.Length || --budget < 0) return null;
                reverse[depth] = exit.Id;
                foreach (int incoming in Network.Incoming[exit.From])
                {
                    var lane = Network.Lanes[incoming];
                    if (lane.From == exit.To || lane.From == target.To ||
                        Network.PlayerOnly(lane) || !Network.AllowsMovement(lane.Id, exit.Id)) continue;
                    bool repeats = false;
                    for (int i = 0; i < depth; ++i)
                        if (Network.Lanes[reverse[i]].From == lane.From) repeats = true;
                    if (repeats) continue;
                    float speed = Math.Max(3, Math.Min(lane.Speed * pace, speeds[incoming]));
                    float turn = ObservedSignalDelay(lane) +
                        Network.Movement(incoming, exit.Id).Length / Math.Min(speed, lane.Freeway ? 23 : 8);
                    float launch = speed / 5;
                    if (lane.Length > 72 && remaining > turn)
                    {
                        float station = Math.Clamp(lane.Length - (remaining - turn - launch) * speed, 14, lane.Length - 48);
                        float arrival = (lane.Length - station) / speed + turn + launch;
                        if (Math.Abs(arrival - remaining) <= 6 && SpawnClear(lane, station))
                        {
                            var path = new int[depth + 1];
                            for (int i = 0; i <= depth; ++i) path[i] = reverse[depth - i];
                            return new Approach { Source = lane, Station = station, Route = path };
                        }
                    }
                    float earlier = remaining - lane.Length / speed - turn;
                    if (earlier < 4) continue;
                    var candidate = Search(lane, depth + 1, earlier);
                    if (candidate != null) return candidate;
                }
                return null;
            }
        }
    }
}
