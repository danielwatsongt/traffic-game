using System.Collections.Generic;
using Commute.Simulation;
using UnityEngine;

namespace Commute.Gameplay
{
    public sealed partial class CityGeometry
    {
        private Transform ferryBoat;
        private readonly List<Transform> bridgeLeaves = new(), gateArms = new();
        private readonly List<BoxCollider> gateLocks = new();
        private readonly List<Renderer> bridgeLights = new();
        private readonly Collider[] spanHits = new Collider[64];

        // Moving pieces must stay out of the static scenery and pavement batches.
        private static Transform BridgePart(Transform parent, string name, Vector3 local, Vector3 size,
            Material material, int layer = -1)
        {
            var part = GameObject.CreatePrimitive(PrimitiveType.Cube);
            part.name = name;
            part.transform.SetParent(parent, false);
            part.transform.localPosition = local;
            part.transform.localScale = size;
            part.GetComponent<Renderer>().sharedMaterial = material;
            if (layer < 0) DisableVisualCollider(part);
            else part.layer = layer;
            return part.transform;
        }

        private void BuildDrawbridge(WestDrawbridge span)
        {
            var street = span.Street;
            var forward = Unity(span.Forward);
            var center = Unity(span.Center) + Vector3.up * City.RoadHeight;
            float half = street.HalfPavement;
            float length = span.HalfSpan;
            var deck = street.Pavement;
            foreach (bool north in new[] { false, true })
            {
                // Stop the welded road, markings, shell and rails at each hinge.
                var path = north ? deck[span.North..] : deck[..(span.South + 1)];
                var grade = north ? street.CrossGrade[span.North..] : street.CrossGrade[..(span.South + 1)];
                Strip(path, -half, half, City.RoadHeight, Road, true, grade: grade, bridge: true);
                foreach (int side in new[] { -1, 1 })
                {
                    float stripe = side * .145f, edge = side * (half - .35f), divider = side * street.Width;
                    Strip(path, stripe - .065f, stripe + .065f, City.RoadHeight + .018f, Stripe, false, grade: grade);
                    Strip(path, edge - .075f, edge + .075f, City.RoadHeight + .019f, white, false, grade: grade);
                    Strip(path, divider - .07f, divider + .07f, City.RoadHeight + .019f, white, false, true, grade);
                    Vector3 Rim(int i) => Unity(City.DeckPoint(street, i, side * (half - .1f)));
                    int first = north ? span.North : 0;
                    int last = north ? deck.Length - 1 : span.South;
                    for (int i = first; i < last; i++) GuardrailSegment(Rim(i), Rim(i + 1));
                }
                for (int i = 6; i < path.Length - 4; i += 15)
                    if (Mathf.Abs(path[i].Z - span.Center.Z) > 65) Support(Unity(path[i]), 2.1f, roads);

                var bank = new GameObject("West bridge approach").transform;
                bank.SetParent(root, false);
                bank.SetPositionAndRotation(center, Quaternion.LookRotation(north ? -forward : forward));
                var pivot = new GameObject("Bascule hinge").transform;
                pivot.SetParent(bank, false);
                pivot.localPosition = new Vector3(0, 0, -length);
                bridgeLeaves.Add(pivot);
                BridgePart(pivot, "Moving roadway", new Vector3(0, -.45f, length/2),
                    new Vector3(half*2, .9f, length), Road, 9);
                BridgePart(bank, "Pier", new Vector3(0, -5.1f, -length-2), new Vector3(half*2, 8, 4), Concrete);
                for (int side = -1; side <= 1; side += 2)
                {
                    void Line(float x, float z, float run, Material material) =>
                        BridgePart(pivot, "Leaf marking", new Vector3(side*x, .018f, z), new Vector3(.14f,.008f,run), material);
                    Line(.145f, length/2, length, Stripe);
                    Line(half-.35f, length/2, length, white);
                    for (float z = 4; z < length-2; z += 8) Line(street.Width, z, 4, white);
                    BridgePart(pivot, "Moving railing", new Vector3(side*(half-.1f), .39f, length/2),
                        new Vector3(.32f,.98f,length), Concrete, 0);
                    BridgePart(pivot, "Steel girder", new Vector3(side*5,-1, length/2), new Vector3(1,.5f,length), signBlue);
                    var pedestal = new Vector3(side*(half+.5f), 0, -length-2);
                    BridgePart(bank, "Hinge housing", pedestal + Vector3.up * 1.25f, new Vector3(1.65f,5,4), signBlue, 0);
                    BridgePart(bank, "Safety cap", pedestal + Vector3.up * 3.82f, new Vector3(1.8f,.24f,4.2f), Stripe);

                    float gate = -span.GateDistance;
                    var foot = new Vector3(side*half, 0, gate);
                    BridgePart(bank, "Gate post", foot + Vector3.up * 2, new Vector3(.48f,4,.5f), Dark, 0);
                    var arm = new GameObject("Bridge gate").transform;
                    arm.SetParent(bank, false);
                    arm.localPosition = foot + Vector3.up * 1.04f;
                    gateArms.Add(arm);
                    for (int j=0; j<12; j++)
                        BridgePart(arm, "Reflector", new Vector3(-side*half*(j+.5f)/12,0,0),
                            new Vector3(half/12,.28f,.2f), j%2 == 0 ? white : red);
                    for (int j=0; j<2; j++)
                    {
                        var lamp = foot + new Vector3(-side*(.15f + .68f*j),3.55f,-.42f);
                        BridgePart(bank,"Warning housing",lamp,new Vector3(.7f,.74f,.32f),Dark);
                        bridgeLights.Add(BridgePart(bank,"Bridge light",lamp - Vector3.forward*.19f,
                            new Vector3(.52f,.52f,.1f),Dark).GetComponent<Renderer>());
                    }
                }
                var barrier = bank.gameObject.AddComponent<BoxCollider>();
                barrier.center = new Vector3(0, 1, -span.GateDistance);
                barrier.size = new Vector3(2*half,2,.36f);
                barrier.enabled = false;
                gateLocks.Add(barrier);
                BridgePart(bank, "Stop bar", new Vector3(half/2,.025f,-span.GateDistance-3),
                    new Vector3(half-.5f,.012f,.5f), white);
                var post = bank.TransformPoint(new Vector3(half+.2f,0,-span.GateDistance-14));
                Sign("DRAWBRIDGE", post + Vector3.up*6.4f - bank.right*4, bank.forward, signBlue, 7, roads, post);
            }

            ferryBoat = new GameObject("River ferry").transform;
            ferryBoat.SetParent(root, false);
            void Hull(string name, float y, float z, float w, float h, float d, Material paint) =>
                BridgePart(ferryBoat, name, new Vector3(0,y,z), new Vector3(w,h,d), paint);
            Hull("Hull", .45f,0, 9,2.1f,25, signBlue);
            Hull("Waterline", .32f,0,9.1f,.32f,25.1f, red);
            Hull("Passenger deck",2.6f,0,8,2.4f,21,white);
            Hull("Windows",3,0,8.1f,1,21.1f,Dark);
            Hull("Promenade",4,0,9,.4f,23,white);
            Hull("Wheelhouse",5.2f,4,6,2.3f,8,white);
            Hull("Bridge windows",5.6f,4,6.1f,1,8.1f,Dark);
            Hull("Roof",6.5f,4,6.6f,.3f,8.6f,signBlue);
            Hull("Funnel",5.7f,-5,2.2f,3.2f,3,red);
            Hull("Funnel cap",7.4f,-5,2.3f,.55f,3.1f,Dark);
            Hull("Mast",8,3,.18f,3,.18f,white);
            for (int i = -4; i <= 4; i++)
                Hull("Window mullions",3,i*2.25f,8.2f,1.1f,.16f,white);
            for (int side = -1; side <= 1; side += 2)
                BridgePart(ferryBoat, "Wake", new Vector3(5*side,.1f,-8),new Vector3(.58f,.15f,23),white)
                    .localRotation = Quaternion.Euler(0,-side*6,0);
        }

        public void CheckDrawbridge(Traffic traffic)
        {
            var ferry = traffic.Ferry;
            if (ferry == null || !ferry.Closed || ferry.LiftFraction > 0) return;
            var span = ferry.Layout;
            int count = Physics.OverlapBoxNonAlloc(Unity(span.Center) + Vector3.up * 1.7f,
                new Vector3(span.Street.HalfPavement, 2.2f, span.GateDistance - .35f), spanHits,
                Quaternion.LookRotation(Unity(span.Forward)), ~PlayerCar.GroundLayers, QueryTriggerInteraction.Ignore);
            ferry.PhysicalOccupancy = count == spanHits.Length;
            for (int i=0; i<count; i++)
                if (spanHits[i].attachedRigidbody != null) ferry.PhysicalOccupancy = true;
        }

        private void UpdateDrawbridge(Traffic traffic)
        {
            var ferry = traffic.Ferry;
            if (ferry == null || !ferryBoat) return;
            foreach (var leaf in bridgeLeaves)
                leaf.localRotation = Quaternion.Euler(-78 * ferry.LiftFraction, 0, 0);
            foreach (var arm in gateArms)
                arm.localRotation = Quaternion.Euler(0, 0, -Mathf.Sign(arm.localPosition.x)*90*(1-ferry.GateFraction));
            foreach (var barrier in gateLocks) barrier.enabled = ferry.GateFraction >= 1;
            for (int i=0; i<bridgeLights.Count; i++)
                bridgeLights[i].sharedMaterial = ferry.Closed && (traffic.Tick/7)%2 == i%2 ? red : Dark;
            float x = ferry.Layout.Center.X + ferry.FerryOffset;
            float z = BreakwaterLand.RiverZ(x);
            var direction = new Vector3(4,0,BreakwaterLand.RiverZ(x+2)-BreakwaterLand.RiverZ(x-2));
            ferryBoat.SetPositionAndRotation(new Vector3(x,BreakwaterLand.RiverLevel(x),z),
                Quaternion.LookRotation(direction * ferry.Heading));
        }
    }
}
