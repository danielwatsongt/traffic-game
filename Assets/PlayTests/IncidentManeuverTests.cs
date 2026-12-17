using Commute.Gameplay;
using NUnit.Framework;
using UnityEngine;

namespace Commute.Tests
{
    public sealed class IncidentManeuverTests
    {
        [TestCase(0f, 3.5f, true)]
        [TestCase(0f, 3.5f, false)]
        [TestCase(42f, 1.6f, false)]
        [TestCase(-25f, 2.3f, false)]
        public void OpenRoadRecoveryMovesForwardIntoOriginalLane(float heading, float offset, bool delayedMerge)
        {
            var material = new Material(Shader.Find("Universal Render Pipeline/Lit"));
            try { IncidentAudit.Check(material, heading, offset, delayedMerge); }
            finally { Object.Destroy(material); }
        }

        [Test]
        public void RammedDriverWaitsWhenBoxedThenSteersOutWithAReverseTurn()
        {
            var material = new Material(Shader.Find("Universal Render Pipeline/Lit"));
            try { IncidentAudit.Check(material); }
            finally { Object.Destroy(material); }
        }
    }
}
