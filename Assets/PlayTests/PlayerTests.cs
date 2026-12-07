
using System.Collections;
using Commute.Gameplay;
using Commute.Presentation;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace Commute.Tests
{
    public sealed class PlayerTests
    {
        [UnityTest]
        public IEnumerator SceneRestartsAndPlayerRespondsToThrottle()
        {
            yield return SceneManager.LoadSceneAsync(0);
            var game = Object.FindAnyObjectByType<CommuteGame>();
            var car = Object.FindAnyObjectByType<PlayerCar>();
            Assert.That(game, Is.Not.Null);
            Assert.That(car, Is.Not.Null);
            car.Scripted = true;
            car.DriveForSmokeTest(.7f, 0, .18f);
            Vector3 initial = car.Body.position;
            for (int i = 0; i < 100; i++) yield return new WaitForFixedUpdate();
            Assert.That(Vector3.Distance(initial, car.Body.position), Is.GreaterThan(4));
            Assert.That(Mathf.Abs(car.Body.position.y - initial.y), Is.LessThan(6));

            yield return SceneManager.LoadSceneAsync(0);
            var restarted = Object.FindAnyObjectByType<PlayerCar>();
            Assert.That(restarted, Is.Not.Null);
            Assert.That(restarted.Scripted, Is.False);
            Assert.That(Vector3.Distance(initial, restarted.Body.position), Is.LessThan(2));
        }
    }
}

