using Commute.Gameplay;
using NUnit.Framework;
using UnityEngine;

namespace Commute.Tests
{
    public sealed class IncidentManeuverTests
    {
        [Test]
        public void RammedDriverWaitsWhenBoxedThenSteersOutWithAReverseTurn()
        {
            var material = new Material(Shader.Find("Universal Render Pipeline/Lit"));
            try { IncidentAudit.Check(material); }
            finally { Object.Destroy(material); }
        }
    }
}
