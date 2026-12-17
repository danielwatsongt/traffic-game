using Commute.Simulation;

internal static class BreakwaterGuideChecks
{
    public static int Run(RoadNetwork graph)
    {
        if (!graph.IsBreakwater) throw new ArgumentException("Use --breakwater");
        int problems = 0;
        void Require(bool ok, string message)
        {
            if (ok) return;
            if (++problems <= 24) Console.Error.WriteLine(message);
        }
        var routing = new PlayerRouting(graph);
        var traffic = new Traffic(graph, 197, 0);
        int movements = 0, circles = 0, forks = 0, newLanes = 0, express = 0;
        var signal = graph.Lanes.Where(l => graph.Controls[l.To] == Control.Signal).ToArray();
        foreach (var lane in graph.Lanes)
        {
            if (graph.Controls[lane.To] == Control.Roundabout && lane.Class != RoadClass.Circulating)
            {
                string choice = BreakwaterGuides.CircleAssignment(graph,lane);
                if (graph.Lanes[graph.LegalMovements[lane.Id].Single()].Name == "Ranch Circle")
                {
                    string exit = lane.Name == "Lark" ? "2nd" : lane.Points[0].X > lane.Points[^1].X ? "1st" : "3rd";
                    Require(choice == "Perimeter W / " + exit, $"Wrong Ranch exit from {lane.Id}");
                }
                Console.WriteLine($"Circle {lane.Id} {choice}");
                circles++;
            }
            if (lane.Name == "Narrows")
            {
                string continuation = BreakwaterGuides.NarrowsExit(graph,lane);
                Require(continuation is "Wash" or "Perimeter" or "Coast", "No destination " + lane.Id);
            }
            if (lane.Name?.StartsWith("Exit 9 Crown") == true)
            {
                Require(BreakwaterGuides.AddedLane(graph,lane), "Misleading lane addition " + lane.Name);
                newLanes++;
            }
            int[] movementsHere = graph.LegalMovements[lane.Id];
            foreach (int id in movementsHere)
            {
                movements++;
                var exit = graph.Lanes[id];
                var route = new PlayerRoute(graph, new[] {
                    routing.Departures(lane.Id, 0).First(),
                    routing.Departures(id, 0).First()
                }, 0, -1);
                var message = RouteGuidance.Describe(route).upcoming;
                bool immediate = message?.ToLane == id;
                if (graph.Controls[lane.To] is Control.Signal or Control.Priority)
                {
                    var turn = BreakwaterGuides.Turn(graph,lane,exit);
                    Require(immediate ? message?.Arrow == turn : turn == ManeuverArrow.Straight,
                        $"Sign/GPS mismatch {lane.Id}->{id} turn={turn}");
                }
                if (lane.Road == graph.Trips.ExpressRoad || exit.Road == graph.Trips.ExpressRoad)
                {
                    bool entering = exit.Road == graph.Trips.ExpressRoad;
                    Require(immediate && message?.Arrow == (entering ? ManeuverArrow.SlightLeft : ManeuverArrow.SlightRight)
                        && message?.RoadName.Contains(entering ? "B / 11 / S" : "9 Crown") == true,
                        $"Express assignment mismatch {lane.Id}->{id}");
                    express++;
                }
                if ((lane.Freeway || lane.Distributor) && exit.Class == RoadClass.Ramp &&
                        (!lane.Distributor || !exit.Distributor) ||
                    lane.Name == "Narrows" && exit.Name != lane.Name || exit.Name?.StartsWith("Exit 9 Crown") == true)
                {
                    var label = BreakwaterGuides.Destination(graph, lane, exit);
                    Require(immediate && message?.RoadName == label &&
                        message?.Arrow == BreakwaterGuides.ForkSide(graph,lane,exit) && !label.Contains("flyover"),
                        $"Freeway assignment mismatch {lane.Id}->{id} {label}");
                    Console.WriteLine($"Fork {lane.Id}->{id} {message?.Arrow} {label}");
                    forks++;
                }
            }
        }
        int states = 0;
        var nodes = signal.GroupBy(l => l.To).ToArray();
        var cleared = new HashSet<int>();
        var amber = new HashSet<int>();
        var green = new HashSet<int>();
        var protectedLeft = new HashSet<int>();
        for (int tick = 0; tick < 960; ++tick)
        {
            traffic.Step(Array.Empty<Obstacle>());
            foreach (var junction in nodes)
                if (junction.All(l => traffic.SignalFor(l) == SignalAspect.Red)) cleared.Add(junction.Key);
            foreach (var lane in signal)
            {
                var aspect = traffic.SignalFor(lane);
                if (aspect == SignalAspect.Amber) amber.Add(lane.Id);
                if (aspect == SignalAspect.Green) green.Add(lane.Id);
                foreach (int id in graph.LegalMovements[lane.Id])
                {
                    var exit = graph.Lanes[id];
                    bool arrow = aspect == SignalAspect.LeftArrow && graph.SignalLeftTurn(lane,exit);
                    if (arrow) protectedLeft.Add(lane.Id);
                    if ((arrow || aspect == SignalAspect.Green) != traffic.SignalAllows(lane,exit))
                        Require(false, $"NPC conflict {lane.Id}->{id} at tick {tick}");
                    states++;
                }
            }
        }
        Require(newLanes == 2 && express == 2 && forks > 0 && circles > 0,
            $"Expected both Crown lane additions, express and both circles");
        Require(cleared.Count == nodes.Length && amber.Count == signal.Length && green.Count == signal.Length &&
            protectedLeft.Count > 0, "Incomplete signal cycle");
        Console.WriteLine($"Approaches={graph.Lanes.Length} movements={movements} circles={circles} " +
            $"forks={forks} added={newLanes} express={express} signalTests={states} protected={protectedLeft.Count} " +
            $"amber={amber.Count} green={green.Count} allRed={cleared.Count}/{nodes.Length} problems={problems}");
        return problems == 0 ? 0 : 1;
    }
}
