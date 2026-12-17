using System.Collections.Generic;
using Commute.Simulation;
using UnityEngine;

namespace Commute.Gameplay
{
    public sealed partial class CityGeometry
    {
        // The path, portal indices and vertical pitch are shared with the
        // traffic constraints. No independent resampling across the crown.
        private void Tunnel(City.Street street, int first, int last)
        {
            var points = street.Pavement;
            var liner = new List<Vector3>();
            var faces = new List<int>();
            var rock = new List<Vector3>();
            var rockFaces = new List<int>();
            float half = street.HalfPavement + 2.7f;
            float distance = 0, nextLight = 8;
            for (int i = first; i <= last; i++)
            {
                var up = Vector3.up;
                var p = Unity(points[i]) + up * City.RoadHeight;
                var right = Unity(City.Right(points, i));
                var forward = Vector3.Cross(right, up).normalized;
                if (i != first) distance += System.Numerics.Vector3.Distance(points[i - 1], points[i]);
                if (distance >= nextLight)
                {
                    var panel = Box("Tunnel lamp", p + up * 7.02f, new Vector3(3.2f, .11f, .93f), white);
                    panel.transform.rotation = Quaternion.LookRotation(forward);
                    nextLight = distance + 24;
                }

                // Reinforced frame. The paired corner chamfers leave more than
                // 5.5 m clear over the sidewalk and 7 m over travel lanes.
                int start = liner.Count;
                liner.Add(p - right * half - up * 2);
                liner.Add(p - right * half + up * 5.7f);
                liner.Add(p - right * (half - 1.3f) + up * 7.1f);
                liner.Add(p + right * (half - 1.3f) + up * 7.1f);
                liner.Add(p + right * half + up * 5.7f);
                liner.Add(p + right * half - up * 2);
                int outside = rock.Count;
                float cover = Mathf.Clamp(BreakwaterLand.Height(p.x, p.z) - p.y, 9.5f, 40);
                float factor = Mathf.Clamp01(Mathf.Min(i - first, last - i) / 12f);
                cover = Mathf.Lerp(9, cover, factor);
                for (int j = -3; j <= 3; j++)
                {
                    var shoulder = p + right * (j * 17);
                    shoulder.y = j == 0 ? p.y + cover :
                        Mathf.Abs(j) == 1 ? p.y + cover * .88f :
                        Mathf.Abs(j) == 2 ? Mathf.Max(p.y + cover * .56f, TerrainSurface(shoulder)) :
                        TerrainSurface(shoulder) - 1.5f;
                    rock.Add(shoulder);
                }
                if (i > first)
                {
                    for (int j = 0; j < 5; j++)
                        Quad(faces, start - 6 + j, start - 5 + j, start + j, start + j + 1);
                    for (int j = 0; j < 6; j++)
                        Quad(rockFaces, outside - 7 + j, outside + j, outside - 6 + j, outside + j + 1);
                }
                if (i != first && i != last) continue;
                var q = Quaternion.LookRotation(forward);
                for (int sign = -1; sign <= 1; sign += 2)
                {
                    var wing = Box("Portal wing", p + right * (sign * (half + 5)) + up * 3,
                        new Vector3(10, 11, 4), Concrete);
                    wing.transform.rotation = q;
                }
                var crown = Box("Tunnel portal", p + up * 8, new Vector3(2 * half + 1, 2, 4), Concrete);
                crown.transform.rotation = q;
                var toward = forward * (i == first ? 1 : -1);
                Sign(street.Name.ToUpperInvariant() + " TUNNEL   /   5 M", p + up * 7.98f - toward * 2.16f,
                    toward, signBlue, 8, roads, p + right * (half + 2));
            }
            MakeMesh("Bore lining", liner.ToArray(), faces, Concrete, true);
            MakeMesh("Excavated ridge", rock.ToArray(), rockFaces, CutStone(), true).layer = 8;
        }
    }
}
