using System.Collections.Generic;
using UnityEngine;

namespace Commute.Gameplay
{
    public sealed partial class CityGeometry
    {
        private void RanchGull(Vector3 basePoint)
        {
            // Face the two busiest arrivals, east on Ranch and south on Lark.
            var rotation = Quaternion.Euler(0, 139, 0);
            var stone = FieldMaterial("Limestone", new Color(.78f, .73f, .64f));
            var mantle = FieldMaterial("Gull grey", new Color(.49f, .58f, .66f));
            var ivory = FieldMaterial("Porcelain", new Color(.98f, .97f, .91f));
            var bronze = FieldMaterial("Gilt bronze", new Color(1f, .55f, .055f));
            var coal = FieldMaterial("Wing tips", new Color(.048f, .07f, .105f));
            var iris = FieldMaterial("Amber iris", new Color(.99f, .78f, .25f));

            // Circular sections along the local Y axis. A tapered profile
            // makes a turned stone base and a low-poly cast sculpture.
            void Solid(string label, Material finish, Vector3 at, Quaternion turn, int sides,
                params (float y, float x, float z)[] profile)
            {
                var v = new Vector3[sides * profile.Length];
                var faces = new List<int>();
                for (int j = 0; j < profile.Length; j++)
                for (int i = 0; i < sides; i++)
                {
                    float a = i * 2 * Mathf.PI / sides;
                    var local = new Vector3(Mathf.Sin(a) * profile[j].x, profile[j].y, Mathf.Cos(a) * profile[j].z);
                    int k = j * sides + i;
                    v[k] = basePoint + rotation * (at + turn * local);
                    if (j == 0) continue;
                    int next = j * sides + (i+1) % sides;
                    Quad(faces, k-sides, next-sides, k, next);
                }
                Surface(label, v, faces, finish, false);
            }

            void Oval(Material finish, Vector3 at, float x, float y, float z, float pitch = 0, float roll = 0)
            {
                Solid("Ranch gull", finish, at, Quaternion.Euler(pitch,0,roll), 16,
                    (-y,0,0),(-.84f*y,.54f*x,.54f*z),(-.5f*y,.87f*x,.87f*z),
                    (0,x,z),(.5f*y,.87f*x,.87f*z),(.84f*y,.54f*x,.54f*z),(y,0,0));
            }

            void Plinth(Material finish, params (float y, float x, float z)[] rings) =>
                Solid("Gull pedestal", finish, Vector3.zero, Quaternion.identity, 24, rings);
            Plinth(stone, (-.5f,6,6),(.35f,6,6),(.4f,5.3f,5.3f),(.75f,5.3f,5.3f),(.8f,4.5f,4.5f));
            Plinth(Dark, (.78f,4.6f,4.6f),(1,4.6f,4.6f),(1.3f,3.4f,3.4f),(3.7f,3.1f,3.1f),(4,3.8f,3.8f));
            Plinth(bronze, (1,4.62f,4.62f),(1.14f,4.15f,4.15f),(1.2f,3.7f,3.7f));
            Plinth(stone, (4,3.8f,3.8f),(4.4f,3.8f,3.8f),(4.45f,0,0));
            var obstacle = new GameObject("Gull pedestal");
            obstacle.transform.SetParent(root, false);
            obstacle.transform.position = basePoint;
            var collider = obstacle.AddComponent<CapsuleCollider>();
            collider.center = Vector3.up * 1.4f;
            collider.radius = 4.7f;
            collider.height = 9.4f;

            Oval(ivory, new Vector3(0,8,0), 2.5f,2.45f,4.8f,-12);
            Oval(mantle, new Vector3(0,9,-1.05f), 2.44f,1.62f,4.25f,-12);
            Oval(ivory, new Vector3(0,9.95f,2.55f), 1.82f,2.65f,1.94f,16);
            Oval(ivory, new Vector3(0,11.9f,3.35f), 2.08f,2.13f,2.25f);
            // The upper bill is hooked over a thinner lower mandible.
            Solid("Upper bill", bronze, new Vector3(0,11.94f,5), Quaternion.Euler(90,0,0), 10,
                (-.4f,.95f,.66f),(.65f,.88f,.58f),(2.8f,.54f,.42f),(3.38f,.24f,.22f),(3.52f,0,0));
            Oval(bronze, new Vector3(0,11.48f,6.53f), .74f,.34f,1.73f);
            Oval(red, new Vector3(0,11.45f,7.87f), .43f,.3f,.41f);
            for (int side = -1; side <= 1; side += 2)
            {
                float x = side;
                Oval(iris, new Vector3(1.76f*x,12.35f,4.23f), .39f,.5f,.48f);
                Oval(coal, new Vector3(1.94f*x,12.37f,4.4f), .3f,.38f,.38f);
                Oval(white, new Vector3(2.09f*x,12.5f,4.62f), .105f,.105f,.105f);
                Oval(bronze, new Vector3(x,5.55f,0), .26f,1.65f,.28f,9);
                Oval(bronze, new Vector3(x,4.57f,.59f), .77f,.23f,1.22f);
                Oval(ivory, new Vector3(.87f*x,7.25f,-4.9f), 1.55f,.38f,2.66f,-5);

                // Swept wings, slate backs, dark primaries and white tips.
                void Wing(Material finish, float start, float y, float z, float angle,
                    float length, float thickness, float chord)
                {
                    Solid("Gull wing", finish, new Vector3(start*x,y,z), Quaternion.Euler(0,0,-x*angle), 12,
                        (-length*.12f,thickness*.65f,chord*.68f),(0,thickness,chord),
                        (length*.55f,thickness*.8f,chord*.76f),(length,thickness*.3f,chord*.21f),
                        (length*1.05f,0,0));
                }
                Wing(ivory,1.4f,8.65f,-.35f,55,9.2f,.92f,3.08f);
                Wing(mantle,1.5f,9.1f,-.47f,55,9.2f,.76f,3.05f);
                Wing(mantle,7.05f,12.95f,-.55f,75,7.5f,.55f,2.15f);
                for (int i=0; i<4; i++)
                {
                    float span = 4.8f - .48f*i;
                    float angle = 75 + i*4;
                    float z = .17f - i*.76f;
                    Wing(coal,11.2f,14.04f,z,angle,span,.32f,.74f);
                    Wing(ivory,11.2f + span*.83f,14.04f + Mathf.Cos(angle*Mathf.Deg2Rad)*span*.86f,
                        z,angle,.94f,.2f,.39f);
                }
            }
        }
    }
}
