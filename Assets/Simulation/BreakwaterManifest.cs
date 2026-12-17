using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Numerics;

namespace Commute.Simulation
{
    // Persistent identities are surveyed ports and names; dense lane IDs belong to one bake.
    public sealed class BreakwaterManifest
    {
        public const int Version = 2, TileSize = 250;
        public sealed class Tile
        {
            public readonly int East, North;
            public readonly ulong Hash;
            public readonly string[] Keys;
            internal Tile(int e,int n,ulong hash,string[] keys)
            {
                East=e; North=n; Hash=hash; Keys=keys;
            }
        }

        private const ulong Offset = 14695981039346656037ul;
        private static ulong Mix(ulong h,int v) => unchecked((h^(uint)v)*1099511628211ul);
        private static ulong HashString(ulong h,string key)
        {
            foreach(char c in key)h=Mix(h,c);
            return Mix(h,-1);
        }
        private static int Cm(float value) => (int)MathF.Round(value*100);
        private static ulong HashPoint(ulong h,Vector3 v) => Mix(Mix(Mix(h,Cm(v.X)),Cm(v.Y)),Cm(v.Z));
        public static string Port(Vector3 p) => FormattableString.Invariant($"{Cm(p.X)}/{Cm(p.Z)}/{Cm(p.Y)}");
        public readonly Dictionary<string,int> LaneBindings = new(StringComparer.Ordinal);
        public readonly Dictionary<(int east,int north),Tile> Tiles = new();
        public readonly string Fingerprint;
        public int Reused { get; private set; }

        internal BreakwaterManifest(RoadNetwork graph, BreakwaterManifest prior)
        {
            // Group dependencies by spatial extent. Include 40m from each road edge for
            // terrain grading, neighboring crossing protection and connector approaches.
            var cells=new Dictionary<(int,int),Dictionary<string,ulong>>();
            void Include(Vector3 p,float margin,string key,ulong hash)
            {
                int TileOf(float x) => (int)MathF.Floor(x/TileSize);
                for(int x=TileOf(p.X-margin);x<=TileOf(p.X+margin);x++)
                for(int z=TileOf(p.Z-margin);z<=TileOf(p.Z+margin);z++)
                {
                    if(!cells.TryGetValue((x,z),out var records))cells[(x,z)]=records=new Dictionary<string,ulong>();
                    records[key]=hash;
                }
            }
            var names=new string[graph.Lanes.Length];
            foreach(var l in graph.Lanes)
            {
                string key=FormattableString.Invariant($"lane/{l.Name}/{Port(graph.Nodes[l.From])}/{Port(graph.Nodes[l.To])}/{l.Side}");
                LaneBindings.Add(key,l.Id);
                names[l.Id]=key;
            }
            foreach(var lane in graph.Lanes)
            {
                string key=names[lane.Id];
                ulong hash=Mix(Mix(Mix(Offset,Cm(lane.Speed)),Cm(lane.Width)),(int)lane.Class);
                hash=Mix(hash,(int)graph.Controls[lane.To]);
                foreach(var p in lane.Points)hash=HashPoint(hash,p);
                foreach(int next in graph.LegalMovements[lane.Id].OrderBy(i=>names[i],StringComparer.Ordinal))
                {
                    hash=HashString(hash,names[next]);
                    var connector=graph.Movement(lane.Id,next);
                    foreach(var p in connector.Points)hash=HashPoint(hash,p);
                }
                for(int i=0;i<lane.Points.Length;i+=4)Include(lane.Points[i],55,key,hash);
                Include(lane.Points[^1],55,key,hash);
                foreach(int next in graph.LegalMovements[lane.Id])
                    foreach(var p in graph.Movement(lane.Id,next).Points)Include(p,15,key,hash);
            }
            foreach(var facility in graph.Facilities)
            {
                string key="facility/"+names[facility.Approach.Id]+"/"+Cm(facility.EntryAlong).ToString(CultureInfo.InvariantCulture);
                ulong hash=Mix(Mix(HashPoint(Offset,facility.Origin),facility.PerFloor),facility.Floors);
                Include(facility.Origin,facility.Capacity>1?145:22,key,Mix(hash,(int)facility.Kind));
            }
            foreach(var pair in graph.Trips.Places)
                Include(graph.Nodes[pair.Value],25,"place/"+pair.Key,HashPoint(Offset,graph.Nodes[pair.Value]));
            foreach(var gate in graph.Rail.Crossings)
            {
                ulong hash=HashPoint(Offset,gate.Position);
                foreach(var b in gate.Lanes)hash=HashString(hash,names[b.Lane]);
                Include(gate.Position,100,"gate/"+gate.Id,hash);
            }
            for(int i=0;i<graph.Rail.Lines;i++)
            {
                for(float s=0;s<graph.Rail.LineLength(i);s+=20)
                {
                    var p=graph.Rail.LinePoint(i,s,0);
                    Include(p,25,FormattableString.Invariant($"track/{i}/{s}"),HashPoint(Offset,p));
                }
            }
            ulong package=Mix(Offset,Version);
            foreach(var id in cells.Keys.OrderBy(k=>k.Item1).ThenBy(k=>k.Item2))
            {
                var records=cells[id];
                var keys=records.Keys.OrderBy(k=>k,StringComparer.Ordinal).ToArray();
                ulong hash=Offset;
                foreach(var key in keys)
                {
                    ulong v=records[key];
                    hash=Mix(Mix(HashString(hash,key),(int)v),(int)(v>>32));
                }
                package=Mix(Mix(Mix(Mix(package,id.Item1),id.Item2),(int)hash),(int)(hash>>32));
                if(prior!=null && prior.Tiles.TryGetValue(id,out var cached) && cached.Hash==hash)
                {
                    Tiles.Add(id,cached);
                    Reused++;
                }
                else Tiles.Add(id,new Tile(id.Item1,id.Item2,hash,keys));
            }
            Fingerprint=package.ToString("x16",CultureInfo.InvariantCulture);
        }
    }

    public sealed partial class RoadNetwork
    {
        public BreakwaterManifest Manifest { get; private set; }
        public BreakwaterManifest CompileManifest(BreakwaterManifest previous=null)
        {
            if(!IsBreakwater) throw new InvalidOperationException("Legacy layout uses the original fixture.");
            return Manifest=new BreakwaterManifest(this,previous);
        }
    }
}
