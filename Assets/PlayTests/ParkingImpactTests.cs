using Commute.Gameplay;
using NUnit.Framework;
using UnityEngine;

namespace Commute.Tests
{
    public sealed class ParkingImpactTests
    {
        [Test]
        public void ParkedCarsCanBePushedRemainObstaclesAndResetOnRestart()
        {
            var template = new Material(Shader.Find("Universal Render Pipeline/Lit"));
            try { ParkingAudit.Check(template); }
            finally { Object.Destroy(template); }
        }
    }
}
