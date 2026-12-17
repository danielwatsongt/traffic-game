using System.Collections.Generic;
using Commute.Simulation;
using UnityEngine;
using N3 = System.Numerics.Vector3;

namespace Commute.Gameplay
{
    public sealed partial class CityGeometry
    {
        private float EarthHeight(float x, float z)
        {
            float height = city.GroundAt(x, z);
            if (city.IsBreakwater) height = CivicGrade(x, z, AirfieldGrade(x, z, BeachLevel(x, z, height)));
            if (city.StreetWorks != null && city.StreetWorks.NearDrainage(x, z, 0))
                height += city.StreetWorks.DrainageHeight(x, z);
            if (city.Rail != null && city.Rail.TryGround(x, z, out float ceiling))
                height = Mathf.Min(height, ceiling);
            if (roads.Workplace is { } site)
            {
                var p = site.Local(new N3(x, height, z));
                float t = Mathf.Min(Mathf.Min(p.X + 25, 84 - p.X), Mathf.Min(p.Y - 3, 62 - p.Y));
                if (t > 0) height = Mathf.Lerp(height, site.World(p).Y - .25f, Mathf.Clamp01(t / 3));
            }
            return height;
        }

        // Replace coarse cells with a two-metre grid around cuts. Interpolate the outer
        // seam against non-subdivided neighbours. Both wheel contact and rendering
        // use this mesh, with no coarse triangles underneath the drainage depression.
        private Vector3[] TerrainCells(Vector3[] corners, List<int> indices, int resolution, float spacing)
        {
            bool Fine(float x, float z) =>
                roads.Workplace?.Reserved(new N3(x, 0, z), spacing) == true ||
                city.StreetWorks != null && city.StreetWorks.NearDrainage(x, z, spacing) ||
                city.Rail != null && !city.IsBreakwater && city.Rail.Intersects(new N3(x, 0, z), spacing);

            List<Vector3> patch = null;
            int steps = (int)(spacing / 2);
            for (int z = 0; z < resolution; z++)
            for (int x = 0; x < resolution; x++)
            {
                int i = z * (resolution + 1) + x;
                var origin = corners[i];
                float cx = origin.x + spacing * .5f, cz = origin.z + spacing * .5f;
                if (!Fine(cx, cz))
                {
                    Quad(indices, i, i + resolution + 1, i + 1, i + resolution + 2);
                    continue;
                }
                patch ??= new List<Vector3>(corners);
                int first = patch.Count;
                bool south = Fine(cx, cz - spacing), north = Fine(cx, cz + spacing);
                bool west = Fine(cx - spacing, cz), east = Fine(cx + spacing, cz);
                var se = corners[i + 1];
                var nw = corners[i + resolution + 1];
                var ne = corners[i + resolution + 2];
                for (int v = 0; v <= steps; v++)
                for (int u = 0; u <= steps; u++)
                {
                    float px = origin.x + u * 2, pz = origin.z + v * 2;
                    float h;
                    if (v == 0 && !south) h = Mathf.Lerp(origin.y, se.y, (float)u / steps);
                    else if (v == steps && !north) h = Mathf.Lerp(nw.y, ne.y, (float)u / steps);
                    else if (u == 0 && !west) h = Mathf.Lerp(origin.y, nw.y, (float)v / steps);
                    else if (u == steps && !east) h = Mathf.Lerp(se.y, ne.y, (float)v / steps);
                    else h = EarthHeight(px, pz) - .035f;
                    patch.Add(new Vector3(px, h, pz));
                    if (v == steps || u == steps) continue;
                    int j = first + v * (steps + 1) + u;
                    Quad(indices, j, j + steps + 1, j + 1, j + steps + 2);
                }
            }
            return patch?.ToArray() ?? corners;
        }

        private bool CrossingOpening(City.Street street, int i)
        {
            if (city.Rail == null) return false;
            foreach (var crossing in city.Rail.Crossings)
            {
                if (city.Streets[crossing.Road] != street) continue;
                var mid = (street.Pavement[i] + street.Pavement[i + 1]) * .5f;
                if (N3.Distance(mid, crossing.Position) < crossing.HalfWidth + 6) return true;
            }
            return false;
        }
    }
}
