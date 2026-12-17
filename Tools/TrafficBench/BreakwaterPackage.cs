using System.Diagnostics;
using System.Security.Cryptography;
using System.Text.Json;
using Commute.Simulation;

// Content-addressed authoring export. Global dense lane numbers are intentionally
// confined to the binding index. A changed ID must not invalidate distant chunks.
internal static class BreakwaterPackage
{
    public static void Publish(RoadNetwork graph, string directory)
    {
        if (!graph.IsBreakwater) throw new ArgumentException("Use --breakwater.");
        var clock = Stopwatch.StartNew();
        var manifest = graph.Manifest;
        var names = new string[graph.Lanes.Length];
        foreach (var (key, id) in manifest.LaneBindings) names[id] = key;
        string chunks = Path.Combine(directory, "chunks");
        Directory.CreateDirectory(chunks);
        int written = 0, retained = 0;
        long bytes = 0;
        string Store(byte[] data)
        {
            string hash = Convert.ToHexString(SHA256.HashData(data));
            string file = Path.Combine(chunks, hash + ".json");
            bytes += data.Length;
            if (File.Exists(file) && File.ReadAllBytes(file).AsSpan().SequenceEqual(data))
                retained++;
            else
            {
                string temporary = file + "." + Guid.NewGuid().ToString("N");
                File.WriteAllBytes(temporary, data);
                File.Move(temporary, file, true);
                written++;
            }
            return hash;
        }

        // Store each through lane and the actual legal turn paths once regardless
        // of how many collision/detail cells need its seam.
        static int[] Point(System.Numerics.Vector3 p) => new[]
        {
            (int)MathF.Round(p.X*100), (int)MathF.Round(p.Y*100), (int)MathF.Round(p.Z*100)
        };
        var bindings = new List<object>();
        foreach (var (key, id) in manifest.LaneBindings.OrderBy(p => p.Key, StringComparer.Ordinal))
        {
            Lane lane = graph.Lanes[id];
            var exits = graph.LegalMovements[id].OrderBy(i => names[i], StringComparer.Ordinal)
                .Select(i => new { to = names[i], path = graph.Movement(id,i).Points.Select(Point) });
            string chunk = Store(JsonSerializer.SerializeToUtf8Bytes(new
            {
                key, lane.Width, lane.Speed, lane.Class, control = graph.Controls[lane.To],
                path = lane.Points.Select(Point), exits
            }));
            bindings.Add(new { key, id, chunk });
        }
        var tiles = new List<object>();
        foreach (var tile in manifest.Tiles.Values.OrderBy(t => t.East).ThenBy(t => t.North))
        {
            foreach (var key in tile.Keys)
                if (key.StartsWith("lane/",StringComparison.Ordinal) && !manifest.LaneBindings.ContainsKey(key))
                    throw new InvalidDataException("Unresolved " + key);
            string chunk = Store(JsonSerializer.SerializeToUtf8Bytes(new
            {
                tile.East, tile.North, hash = tile.Hash.ToString("x16"), tile.Keys
            }));
            tiles.Add(new { tile.East, tile.North, chunk });
        }
        var facilities = graph.Facilities.Select(f => new
        {
            f.Name, f.Kind, f.Floors, f.PerFloor, lane = names[f.Approach.Id], f.EntryAlong, f.ExitAlong,
            bays = Enumerable.Range(0,f.Capacity).Select(i => Point(f.Bay(i)))
        });
        var gates = graph.Rail.Crossings.Select(g => new { g.Id, at = Point(g.Position),
            lanes = g.Lanes.Select(l => names[l.Lane]) });
        var places = graph.Trips.Places.OrderBy(p => p.Key, StringComparer.Ordinal)
            .Select(p => new { name = p.Key, at = Point(graph.Nodes[p.Value]) });
        byte[] index = JsonSerializer.SerializeToUtf8Bytes(new
        {
            BreakwaterManifest.Version, manifest.Fingerprint, BreakwaterManifest.TileSize,
            coordinates = "XYZ centimetres, Y up. Speeds and offsets in metres and seconds.",
            bindings, tiles, facilities, gates, places
        });
        // Publish the new index only when every referenced chunk is in place.
        string indexFile = Path.Combine(directory, "index-" + Convert.ToHexString(SHA256.HashData(index)) + ".json");
        if (!File.Exists(indexFile) || !File.ReadAllBytes(indexFile).AsSpan().SequenceEqual(index))
        {
            string tmp = indexFile + "." + Guid.NewGuid().ToString("N");
            File.WriteAllBytes(tmp,index);
            File.Move(tmp,indexFile,true);
        }
        Console.WriteLine($"Package {Path.GetFileName(indexFile)} {manifest.Fingerprint} | {bindings.Count} lanes " +
            $"{tiles.Count} tiles | written {written}, retained {retained}, {bytes+index.Length} bytes, " +
            $"export {clock.ElapsedMilliseconds} ms, unresolved 0");
    }
}
