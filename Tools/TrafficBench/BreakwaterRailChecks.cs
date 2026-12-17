using Commute.Simulation;
using System.Numerics;

internal static class BreakwaterRailChecks
{
    public static void Run(RoadNetwork graph)
    {
        var layout = graph.Rail;
        if (!layout.Breakwater || layout.Crossings.Length != 9) throw new Exception("Expected nine gates");
        foreach (var gate in layout.Crossings)
        {
            float error = Vector3.Distance(gate.Position, layout.LinePoint(gate.Line, gate.Along, 0));
            Console.WriteLine($"{gate.Id} {gate.Position} track offset {error:F2}m, lanes {gate.Lanes.Length}");
            if (error > .6f) throw new Exception("Misaligned gate " + gate.Id);
        }
        for (int line = 0; line < 3; line++)
        {
            float grade=0;
            for (float s=0;s<layout.LineLength(line)-10;s+=5)
                grade=Math.Max(grade,Math.Abs(layout.LinePoint(line,s,0).Y-layout.LinePoint(line,s+10,0).Y)*10);
            if (grade >= (line == 0 ? 1.5f : 4f)) throw new Exception($"Grade {grade:F2}% on line {line}");
            Console.WriteLine($"Line {line}: {layout.LineLength(line):F0}m, {layout.LineStations(line).Length} stations, max 10m grade {grade:F2}%");
        }
        // Check the track pair as an envelope, including the transition
        // above both Wash carriageways. Exclude only protected gate boxes.
        var nearby = new HashSet<int>();
        int sampled = 0;
        float separation = float.PositiveInfinity;
        for (int line = 0; line < layout.Lines; line++)
        for (float s = 0; s < layout.LineLength(line); s += 2)
        {
            var p = layout.LinePoint(line, s, 0);
            graph.Nearby(p, 10, nearby);
            foreach (int id in nearby)
            {
                var lane = graph.Lanes[id];
                if (layout.Crossings.Any(c => c.Road == lane.Road && Vector3.DistanceSquared(c.Position, p) < 40 * 40))
                    continue;
                lane.Project(p, out var q);
                var delta = p - q;
                if (delta.X * delta.X + delta.Z * delta.Z > 8.1f * 8.1f) continue;
                sampled++;
                separation = Math.Min(separation, Math.Abs(delta.Y));
                if (Math.Abs(delta.Y) < 7.8f)
                    throw new Exception($"Clearance {delta.Y:F2} m line {line} at {s:F0} m on {lane.Name} lane {id}");
            }
        }
        if (sampled == 0) throw new Exception("Missing road and rail overlap samples.");
        Console.WriteLine($"Rail deck checks {sampled} across tracks and lanes, minimum separation {separation:F2} m");
        int doubles=0;
        foreach (int seed in new[]{197,311,509})
        {
            var a=new RailService(layout,seed);
            var b=new RailService(layout,seed);
            var clear=new int[9]; var held=new int[9]; var last=new bool[9]; var occupied=new bool[9];
            var stations=new HashSet<(int,int)>();
            int max=0;
            for(int tick=1;tick<=144000;tick++)
            {
                if(tick==20) { a.Request(false,-1); b.Request(false,-1); }
                a.Step(tick,occupied); b.Step(tick,occupied);
                for(int i=0;i<9;i++)
                {
                    var g=a.Gates[i]; var r=b.Gates[i];
                    if ((g.Phase,g.Claims,g.Arm,g.RemainingSeconds)!=(r.Phase,r.Claims,r.Arm,r.RemainingSeconds))
                        throw new Exception("Replay mismatch");
                    if(g.WarningTick==tick && held[i]==0)held[i]=tick+500;
                    if(g.Occupied && (!g.Protected || occupied[i])) throw new Exception("Fouled gate "+i);
                    if(g.Occupied && !last[i])clear[i]++;
                    last[i]=g.Occupied;
                    if(g.Closed)max=Math.Max(max,tick-g.WarningTick);
                    if(g.Claims==12 && a.Trains[2].Direction!=a.Trains[3].Direction && g.Protected) doubles++;
                    occupied[i]=tick<held[i];
                }
                foreach(var t in a.Trains)
                {
                    if(t.Station>=0)stations.Add((t.Line,t.Station));
                    if(t.Center!=b.Trains[t.Id].Center)throw new Exception("Consist replay mismatch");
                }
                var x=a.Trains[0];var y=a.Trains[1];
                if(Vector3.Distance(layout.LinePoint(x.Line,x.Center,x.Direction),layout.LinePoint(y.Line,y.Center,y.Direction))<4)
                    throw new Exception($"Shared line overlap {tick}");
            }
            Console.WriteLine($"seed={seed} gate passages={string.Join(",",clear)} longest closure={max*.05:F1}s platform calls={stations.Count}");
            if(clear.Min()==0 || max>3600 || stations.Count!=13)throw new Exception("No service or discharge");
        }
        Console.WriteLine($"Simultaneous opposing freight protection ticks: {doubles}");
        if(doubles==0)throw new Exception("No opposing overlap");
    }
}
