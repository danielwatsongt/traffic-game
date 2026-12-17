using System.Numerics;
using Commute.Simulation;

// Compare physical delivery along the same prescribed wrong-way path. The
// driver is an obstacle, not a Unity rigidbody, so this does not measure delay.
internal static class WrongWayCheck
{
    public static void Run(RoadNetwork graph, int seed, int population, bool enabled)
    {
        var ramp = graph.Lanes.Single(l => l.Name == "D4 A northeast on-ramp");
        var sim = new Traffic(graph, seed, population);
        sim.ConfigureFleet(seed);
        for (int i = 0; i < 600; i++)
        {
            sim.Step(Array.Empty<Obstacle>());
            if (i >= 274 && sim.Active >= population * .99) break;
        }
        sim.InitialFill = false;
        var position = ramp.Points[^1];
        sim.VisibilityCenter = position;
        for (int i = 0; i < 6400; i++) sim.Step(Array.Empty<Obstacle>());

        var director = new DirectorSuite(seed).Director;
        director.Begin(sim.Tick);
        director.Command("Intensity", value: enabled ? 100 : 0);
        var facing = Vector3.UnitZ;
        // No occlusion assumptions. Certify only points behind the player.
        sim.OutsideCamera = p => Vector3.Dot(p - position, facing) < -15;
        float station = ramp.Length;
        int initial = sim.Count(ramp.Id);
        var crossings = new HashSet<int>();
        float peakOffset = 0;
        for (int i = 0; i < 440 && station >= 0; i++)
        {
            var point = ramp.At(station, out var forward);
            var right = Vector3.Normalize(new Vector3(forward.Z, 0, -forward.X));
            float speed = Math.Min(26, 4 + Math.Max(0, i - 18) * .18f);
            facing = i < 18 ? right : -forward;
            position = point - (i < 18 ? (5.2f - i * .27f) * right : Vector3.Zero);
            sim.VisibilityCenter = sim.SpawnExclusion = position;
            sim.PhysicalFootprints.Clear();
            sim.PhysicalFootprints.Add(new PhysicalFootprint(position, facing, true, facing * speed));
            sim.Step(i < 18 ? Array.Empty<Obstacle>() :
                new[] { new Obstacle(ramp.Id, station - 2.2f - speed * .15f, station + 2.2f, -speed, null, true) });
            director.Step(sim, -1, 0, speed, 580 - i * Traffic.Dt);
            if (sim.Active > population) throw new InvalidOperationException("Population exceeded");
            foreach (var car in sim.OnLane(ramp.Id))
            {
                if (car.InJunction || car.Lane != ramp.Id) continue;
                if (Math.Abs(station - car.Along) < 5) crossings.Add(car.Id);
                peakOffset = Math.Max(peakOffset, Math.Abs(car.AvoidanceOffset));
            }
            if (i >= 18) station -= speed * Traffic.Dt;
        }
        director.Command("Clear");
        var power = director.Powers.Single(p => p.Id == "wrong-way");
        foreach (var ev in director.Events)
            if (ev.Kind == "Started" || ev.Kind == "Outcome") Console.WriteLine(ev);
        Console.WriteLine($"D4 seed={seed} target={population} enabled={enabled} initial={initial} " +
            $"starts={power.Starts} encounters={power.Encounters} passed={crossings.Count} " +
            $"reactions={sim.HeadOnReactions} pullOvers={sim.PullOvers} peakOffset={peakOffset:F2} active={sim.Active}");
    }
}
