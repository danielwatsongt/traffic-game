using System.Collections;
using Commute.Gameplay;
using Commute.Simulation;
using UnityEngine;

namespace Commute.Presentation
{
    public sealed partial class CommuteGame
    {
        private static bool Submerged(Vector3 p) =>
            p.y < -.18f && BreakwaterLand.IsSea(p.x, p.z) ||
            p.x >= -3150 && p.y < BreakwaterLand.RiverLevel(p.x) - .18f &&
            Mathf.Abs(p.z - BreakwaterLand.RiverZ(p.x)) < 60 ||
            CityGeometry.InPond(p);

        // Empty-road physics fixture for material response and recovery, run
        // independently of the three active population measurements.
        private IEnumerator CoastAudit()
        {
            yield return null;
            enabled = false;
            manualDrive = true;
            player.Scripted = true;
            director.Command("Enable", value: 0);
            Physics.simulationMode = SimulationMode.Script;
            Physics.SyncTransforms();
            int errors = 0;
            void Require(bool valid, string note)
            {
                if (valid) return;
                ++errors;
                Debug.LogError("COAST " + note);
            }

            Vector3 Beach(float inland, float z) =>
                new(-5060 + (z + 3800) * 140 / 1450 + inland, 0, z);
            int walk = 0;
            for (int i = 0; i < 30; i++)
            {
                Vector3 deck = Beach(118, -3800 + i * 34 + 17);
                if (Physics.Raycast(deck + Vector3.up * 20, Vector3.down, out _, 40, 1 << PlayerCar.SidewalkLayer))
                    walk++;
            }
            Require(walk == 30, $"strand walk {walk}/30");
            world.MovePromenade(Beach(118, -3200), traffic.Tick);
            int pedestrians = world.LocalBoardwalkWalkers;
            world.MovePromenade(commuteStart, traffic.Tick);
            Require(pedestrians > 0 && world.LocalBoardwalkWalkers == 0, "promenade activation");
            float Trial(float inland)
            {
                var sand = Beach(inland, -3500);
                var along = Beach(inland, -3400) - sand;
                if (!Physics.Raycast(sand + Vector3.up * 10, Vector3.down, out var hit, 20, 1 << 10) ||
                    !hit.collider.TryGetComponent<BeachSand>(out _) || !player.TryRecover(hit.point, along, 1 << 10))
                {
                    Require(false, "sand approach " + sand);
                    return 0;
                }
                player.DriveForSmokeTest(1, 0, 0);
                for (int frame = 0; frame < 300; frame++)
                {
                    player.PhysicsStep();
                    Physics.Simulate(PhysicsTick);
                }
                return Vector3.Dot(player.Body.position - hit.point, along.normalized);
            }
            float wet = Trial(8);
            yield return null;
            float dry = Trial(80);
            Require(wet > 3 && wet < dry, $"traction wet={wet} dry={dry}");

            int recovered = 0;
            foreach (var site in new[] { Beach(-90, -3500) - Vector3.up * .7f,
                new Vector3(-5380, -2, 4300), new Vector3(800, .3f, BreakwaterLand.RiverZ(800)),
                new Vector3(-2860, BreakwaterLand.Height(-2860, 2140) - 3, 2140) })
            {
                player.Teleport(site, Quaternion.identity);
                bool success = Submerged(site) && Recover();
                var target = player.Body.position;
                float distance = Vector3.Distance(site, target);
                bool safe = success && !Submerged(target) && distance < 1200 && !BreakwaterLand.IsSea(target.x, target.z) &&
                    Physics.Raycast(target, Vector3.down, 1.5f, 1 << 9);
                Require(safe, $"recovery from {site} to {target}");
                if (safe) recovered++;
                Debug.Log($"COAST bank from={site} to={target} distance={distance:F1} safe={safe}");
            }
            Debug.Log($"BREAKWATER coast audit walk={walk}/30 local={pedestrians} wet={wet:F1}m dry={dry:F1}m recoveries={recovered}/4 failures={errors}");
            Application.Quit(errors == 0 ? 0 : 5);
        }
    }
}
