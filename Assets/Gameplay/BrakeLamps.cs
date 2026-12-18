using UnityEngine;

namespace Commute.Gameplay
{
    // A single rear-facing mesh per car. The whole traffic pool shares
    // geometry and materials, with no lights, colliders or per-frame allocations.
    internal sealed class BrakeLamps
    {
        private readonly Mesh pair;
        private readonly Material dark, bright;

        public BrakeLamps(Material paint)
        {
            dark = CityGeometry.Tint(paint, new Color(.32f, .025f, .02f));
            bright = CityGeometry.Tint(paint, new Color(3, .08f, .035f));
            pair = new Mesh { name = "Brake lamps" };
            pair.vertices = new[] {
                new Vector3(-.46f, 0), new Vector3(-.46f, .14f), new Vector3(-.24f, 0), new Vector3(-.24f, .14f),
                new Vector3(.24f, 0), new Vector3(.24f, .14f), new Vector3(.46f, 0), new Vector3(.46f, .14f)
            };
            pair.triangles = new[] { 0,1,2, 2,1,3, 4,5,6, 6,5,7 };
            pair.RecalculateNormals();
        }

        public Renderer Attach(Transform parent, Vector3 localPosition, float width = 1)
        {
            var lamps = new GameObject("Brake lamps");
            lamps.transform.SetParent(parent, false);
            lamps.transform.localPosition = localPosition;
            lamps.transform.localScale = new Vector3(width, 1, 1);
            lamps.AddComponent<MeshFilter>().sharedMesh = pair;
            var renderer = lamps.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = dark;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return renderer;
        }

        public void Set(Renderer lamps, bool braking)
        {
            var material = braking ? bright : dark;
            if (lamps.sharedMaterial != material) lamps.sharedMaterial = material;
        }

        public void Dispose()
        {
            Object.Destroy(pair);
            Object.Destroy(dark);
            Object.Destroy(bright);
        }
    }
}
