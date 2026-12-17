using System.Collections.Generic;
using UnityEngine;

namespace Commute.Gameplay
{
    public sealed partial class CityGeometry
    {
        private Material holstein, muzzle, barnPaint;

        private void DisposeFarmModels()
        {
            if (hoofMaterial != null) Object.Destroy(hoofMaterial);
            if (holstein != null) Object.Destroy(holstein);
            if (muzzle != null) Object.Destroy(muzzle);
            if (barnPaint != null) Object.Destroy(barnPaint);
        }

        // Send trim straight to the existing spatial batches. Only the main
        // bodies need a GameObject and collision, never hooves or door braces.
        private static readonly List<int> FarmFaces = new()
        {
            0,1,2, 1,3,2, 4,5,6, 5,7,6, 8,9,10, 9,11,10,
            12,13,14, 13,15,14, 16,17,18, 17,19,18, 20,21,22, 21,23,22
        };

        private void FarmDetail(Vector3 center, Quaternion rotation, Vector3 size, Material material)
        {
            var vertices = new Vector3[24];
            var x = rotation * Vector3.right * (size.x * .5f);
            var y = rotation * Vector3.up * (size.y * .5f);
            var z = rotation * Vector3.forward * (size.z * .5f);
            Face(0, z, x, y);
            Face(4, -z, -x, y);
            Face(8, x, y, z);
            Face(12, -x, -y, z);
            Face(16, y, z, x);
            Face(20, -y, -z, x);
            Surface("Farm trim", vertices, FarmFaces, material, false);

            void Face(int start, Vector3 offset, Vector3 u, Vector3 v)
            {
                var p = center + offset;
                vertices[start] = p - u - v;
                vertices[start + 1] = p + u - v;
                vertices[start + 2] = p - u + v;
                vertices[start + 3] = p + u + v;
            }
        }

        private void FarmCow(Vector3 ground, Quaternion facing, int variant)
        {
            holstein ??= Tint(white, new Color(.065f, .054f, .052f));
            muzzle ??= Tint(white, new Color(.91f, .55f, .51f));
            var black = holstein;
            bool grazing = variant % 3 != 0;
            float spot = ((variant & 3) - 1.5f) * .1f;
            Vector3 At(float x, float y, float z) => ground + facing * new Vector3(x, y, z);
            // Keep all markings and limbs on the moving body, out of the
            // static frontage batches, including after a collision.
            var model = new GameObject("Pasture cow");
            model.transform.SetParent(root, false);
            model.transform.SetPositionAndRotation(ground, facing);
            void Detail(Vector3 position, Quaternion rotation, Vector3 size, Material paint)
            {
                var obj = GameObject.CreatePrimitive(PrimitiveType.Cube);
                DisableVisualCollider(obj);
                obj.transform.SetParent(model.transform, false);
                obj.transform.SetPositionAndRotation(position, rotation);
                obj.transform.localScale = size;
                obj.GetComponent<Renderer>().sharedMaterial = paint;
            }
            void Part(Vector3 position, Vector3 size, Material paint) => Detail(position, facing, size, paint);

            Part(At(0, 1.02f, 0), new Vector3(.77f, .82f, 1.75f), white);
            // A saddle and staggered flank patches break up the silhouette.
            Part(At(0, 1.24f, spot), new Vector3(.79f, .41f, .49f), black);
            Part(At(0, 1.1f, -.68f), new Vector3(.8f, .69f, .42f), black);
            Part(At(0, .64f, -.4f), new Vector3(.4f, .26f, .34f), muzzle);
            for (int side = -1; side <= 1; side += 2)
            {
                Part(At(.39f * side, .94f + side * spot, spot + .1f * side),
                    new Vector3(.036f, .39f, .35f), black);
                for (int end = -1; end <= 1; end += 2)
                {
                    // Sink each hoof just below its own patch of sloping pasture.
                    var foot = At(.26f * side, 0, .61f * end + .055f * side * end);
                    foot.y = TerrainSurface(foot) - .035f;
                    float height = Mathf.Max(.24f, ground.y + .7f - foot.y);
                    Part(foot + Vector3.up * (height / 2), new Vector3(.145f, height, .17f), white);
                    Part(foot + Vector3.up * .09f, new Vector3(.17f, .18f, .2f), black);
                }
            }
            Part(At(.1f, .91f, -.91f), new Vector3(.06f, .88f, .06f), white);
            Part(At(.1f, .48f, -.91f), new Vector3(.095f, .19f, .1f), black);

            var head = At(0, grazing ? .46f : 1.34f, 1.13f);
            var neck = At(0, 1.13f, .68f);
            Detail((neck + head) / 2, Quaternion.LookRotation(head - neck),
                new Vector3(.45f, .43f, (head - neck).magnitude), black);
            var tilt = facing * Quaternion.Euler(grazing ? 50 : 13, spot * 90, 0);
            void Head(Vector3 p, Vector3 size, Material paint) =>
                Detail(head + tilt * p, tilt, size, paint);
            Head(Vector3.zero, new Vector3(.41f, .44f, .47f), black);
            Head(new Vector3(0, .04f, .24f), new Vector3(.12f, .35f, .025f), white);
            Head(new Vector3(0, -.1f, .285f), new Vector3(.4f, .21f, .18f), muzzle);
            for (int side = -1; side <= 1; side += 2)
            {
                Head(new Vector3(side * .28f, .16f, -.07f), new Vector3(.23f, .1f, .17f), black);
                Head(new Vector3(side * .204f, .05f, .095f), new Vector3(.022f, .066f, .074f), white);
                Head(new Vector3(side * .22f, .05f, .11f), new Vector3(.018f, .05f, .046f), black);
                Head(new Vector3(side * .12f, -.085f, .377f), new Vector3(.052f, .04f, .012f), black);
            }
            pasture.Add((CowBody(model), ground, facing));
        }

        private void FarmBarn(Vector3 ground, Quaternion facing) => FarmBuilding(ground, facing, true);
        private void FarmHouse(Vector3 ground, Quaternion facing) => FarmBuilding(ground, facing, false);

        private void FarmBuilding(Vector3 ground, Quaternion facing, bool barn)
        {
            barnPaint ??= Tint(white, new Color(.64f, .145f, .095f));
            var walls = barn ? barnPaint : buildings[3];
            var shingles = barn ? Dark : roof;
            float width = barn ? 6.4f : 4.35f, depth = barn ? 8.4f : 4.35f;
            float eave = barn ? 5.6f : 3.45f, rise = barn ? 3.35f : 2.15f;
            Vector3 At(float x, float y, float z) => ground + facing * new Vector3(x, y, z);
            void Trim(float x, float y, float z, Vector3 size, Material paint, float roll = 0) =>
                FarmDetail(At(x, y, z), facing * Quaternion.Euler(0, 0, roll), size, paint);

            float baseY = ground.y - .4f;
            for (int x = -1; x <= 1; x += 2)
            for (int z = -1; z <= 1; z += 2)
                baseY = Mathf.Min(baseY, TerrainSurface(At(width * x, 0, depth * z)) - .15f);
            float height = ground.y + eave - baseY;
            Box(barn ? "Barn" : "Farmhouse", At(0, eave - height / 2, 0),
                new Vector3(width * 2, height, depth * 2), walls).transform.rotation = facing;

            float pitch = Mathf.Atan2(rise, width) * Mathf.Rad2Deg;
            float slope = Mathf.Sqrt(width * width + rise * rise);
            for (int side = -1; side <= 1; side += 2)
            {
                Surface("Gable", new[] { At(-width * side, eave, depth * side),
                    At(width * side, eave, depth * side), At(0, eave + rise, depth * side) },
                    new List<int> { 0, 1, 2 }, walls, false);
                Trim(width * .5f * side, eave + rise / 2, 0,
                    new Vector3(slope + .64f, .2f, depth * 2 + .72f), shingles, -side * pitch);
                Trim(width * .5f * side, eave + rise / 2, depth + .365f,
                    new Vector3(slope + .64f, .24f, .08f), white, -side * pitch);
                Trim(width * side, eave * .5f, depth, new Vector3(.22f, eave, .2f), white);
                for (int i = -1; i <= 1; i++)
                    Trim(width * side, eave * .55f, i * depth * .62f, new Vector3(.12f, 1.2f, 1.5f), signBlue);
                if (barn)
                {
                    Trim(2.68f * side, 2.2f, depth + .09f, new Vector3(.23f, 4.4f, .2f), white);
                    Trim(0, 2.12f, depth + .17f, new Vector3(6.58f, .19f, .07f), white, side * 39);
                }
                else
                {
                    Trim(2.42f * side, 1.72f, depth + .05f, new Vector3(1.85f, 1.68f, .13f), white);
                    Trim(2.42f * side, 1.72f, depth + .13f, new Vector3(1.59f, 1.4f, .08f), signBlue);
                    Trim(2.42f * side, 1.72f, depth + .18f, new Vector3(.1f, 1.43f, .06f), white);
                }
            }
            Trim(0, eave - .12f, depth + .06f, new Vector3(2 * width, .2f, .16f), white);
            if (barn)
            {
                Trim(0, 2.13f, depth + .045f, new Vector3(5.31f, 4.29f, .12f), roof);
                Trim(0, 4.38f, depth + .16f, new Vector3(6.42f, .26f, .18f), white);
                Trim(0, eave + .95f, depth + .06f, new Vector3(1.75f, 1.55f, .15f), white);
                Trim(0, eave + .95f, depth + .15f, new Vector3(1.4f, 1.24f, .1f), Dark);
            }
            else
            {
                Trim(0, 1.25f, depth + .08f, new Vector3(1.3f, 2.5f, .2f), Dark);
                Trim(-2.5f, eave + 1.25f, -1.9f, new Vector3(.84f, 3.35f, .84f), barnPaint);
            }
        }
    }
}
