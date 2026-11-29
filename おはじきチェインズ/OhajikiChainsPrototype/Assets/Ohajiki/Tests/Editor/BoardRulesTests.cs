using System.Linq;
using NUnit.Framework;
using UnityEngine;

namespace Ohajiki.Tests
{
    public class BoardRulesTests
    {
        BattleTuning tuning;
        SpiritDefinition spirit;
        [SetUp] public void Setup()
        {
            tuning=Object.Instantiate(UnityEditor.AssetDatabase.LoadAssetAtPath<BattleTuning>("Assets/Ohajiki/BattleTuning.asset"));
            tuning.deceleration=1;
            tuning.specialChargeProbabilities=new float[6];
            spirit=ScriptableObject.CreateInstance<SpiritDefinition>();spirit.baseSpeed=60; // Keep the board fixtures at 600 units/s.
        }
        [TearDown] public void Cleanup(){Object.DestroyImmediate(spirit);Object.DestroyImmediate(tuning);}
        ShotSimulation ClearBoard(bool enemy=false)
        {
            var sim=new ShotSimulation(tuning);
            foreach(var charge in sim.Charges){charge.Special=SpecialCharge.VerticalMissile;charge.Element=spirit.element;}
            sim.Charges[enemy?56:0].Special=SpecialCharge.HorizontalMissile;
            sim.Charges[enemy?49:9].Special=SpecialCharge.HorizontalMissile;
            sim.Prepare(enemy,52);
            Assert.IsTrue(sim.Launch((enemy?Vector2.down:Vector2.up)*300,spirit));
            for(int i=0;i<3000&&sim.AllClearCount==0;i++)sim.Tick(.001f);
            Assert.AreEqual(1,sim.AllClearCount);
            return sim;
        }
        [Test] public void AuthoredBoardHas64NonOverlappingCellsInsideBothLaunchLines()
        {
            Assert.AreEqual(8,tuning.boardRows);Assert.AreEqual(8,tuning.boardColumns);
            var sim=new ShotSimulation(tuning);Assert.AreEqual(64,sim.Charges.Length);
            Assert.AreEqual(64,sim.Charges.Select(c=>c.Position).Distinct().Count());
            float diameter=tuning.chargeRadius*2;
            for(int i=0;i<64;i++)for(int j=i+1;j<64;j++)
            {
                var delta=sim.Charges[i].Position-sim.Charges[j].Position;
                Assert.IsTrue(Mathf.Abs(delta.x)>=diameter||Mathf.Abs(delta.y)>=diameter,"Charge cells overlap");
            }
            Assert.Greater(sim.Charges.Min(c=>c.Position.y)-tuning.chargeRadius,ShotSimulation.Height*tuning.launchInset+tuning.shotRadius);
            Assert.Less(sim.Charges.Max(c=>c.Position.y)+tuning.chargeRadius,ShotSimulation.Height*(1-tuning.launchInset)-tuning.shotRadius);
            // The user's shot area extends beyond the ball footprint: the input strip is +/-42.
            // Include the decorative rim and a visible gap, not just the collision radius.
            float rimRadius=tuning.chargeRadius*56f/54f;
            Assert.Greater(sim.Charges.Min(c=>c.Position.y)-rimRadius,ShotSimulation.Height*tuning.launchInset+42+8);
            Assert.Less(sim.Charges.Max(c=>c.Position.y)+rimRadius,548-8);
        }
        [TestCase(false)] [TestCase(true)]
        public void MissileCascadeClears64OnlyOnceForEitherSide(bool enemy)
        {
            var sim=ClearBoard(enemy);Assert.IsTrue(sim.Charges.All(c=>!c.Active));
            Assert.AreEqual(64,sim.Collected);Assert.AreEqual(64,sim.Matched);Assert.AreEqual(64,sim.WeightedContacts);
            Assert.AreEqual(320,BattleRules.ContactDamage(100,sim.WeightedContacts,Element.Fire,Element.Fire,tuning));
            sim.Tick(.1f);Assert.AreEqual(1,sim.AllClearCount);Assert.AreEqual(1,sim.ResetCount);
        }
        [TestCase(false)] [TestCase(true)]
        public void RocketsTravelOutwardAndCollectOnArrivalEvenWhenTheSpiritStops(bool vertical)
        {
            var sim = new ShotSimulation(tuning);
            foreach (var charge in sim.Charges) charge.Active = false;
            int origin = 3 * tuning.boardColumns + 3;
            int stride = vertical ? tuning.boardColumns : 1;
            var source = sim.Charges[origin];
            source.Active = true;
            source.Special = vertical ? SpecialCharge.VerticalMissile : SpecialCharge.HorizontalMissile;
            source.Element = Element.Water;
            sim.Charges[0].Active = true; // Outside both lines.
            sim.SpecialTriggered += (index, _) => {
                if (index != origin) return;
                for (int d = 1; d <= 2; d++)
                {
                    sim.Charges[origin - stride * d].Active = true;
                    sim.Charges[origin + stride * d].Active = true;
                }
                // Stop the spirit by friction within this 1 ms contact step.
                tuning.deceleration = 1000000;
            };
            sim.Prepare(false, source.Position.x);
            Assert.IsTrue(sim.Launch(Vector2.up * 300, spirit));
            for (int i = 0; i < 1000 && sim.Collected == 0; i++) sim.Tick(.001f);
            Assert.IsFalse(sim.Projectiles[0].Active);
            Assert.IsTrue(sim.Moving);
            Assert.AreEqual(2, sim.Rockets.Count);
            Assert.AreEqual(1, sim.Collected, "Launch consumes only the origin");
            Vector2 axis = vertical ? Vector2.up : Vector2.right;
            CollectionAssert.AreEquivalent(new[] { -axis, axis }, sim.Rockets.Select(r => r.Direction));
            sim.Tick(.05f);
            foreach (var rocket in sim.Rockets)
            {
                Assert.AreEqual(source.Element, rocket.Element);
                int neighbor = origin + (rocket.Direction == axis ? stride : -stride);
                Assert.Less(Vector2.Distance(rocket.Position,
                    Vector2.Lerp(source.Position, sim.Charges[neighbor].Position, .5f)), 1f);
            }
            var paused = sim.Rockets.Select(r => r.Position).ToArray();
            sim.Tick(0);
            CollectionAssert.AreEqual(paused, sim.Rockets.Select(r => r.Position));
            Assert.AreEqual(1, sim.Collected);
            sim.Tick(.06f);
            Assert.AreEqual(3, sim.Collected);
            Assert.IsFalse(sim.Charges[origin - stride].Active || sim.Charges[origin + stride].Active);
            Assert.IsTrue(sim.Charges[origin - stride * 2].Active && sim.Charges[origin + stride * 2].Active);
            sim.Tick(.1f);
            Assert.AreEqual(5, sim.Collected);
            sim.Tick(2f);
            Assert.IsFalse(sim.Moving);
            Assert.IsEmpty(sim.Rockets);
            Assert.IsTrue(sim.Charges[0].Active);
        }
        [Test] public void CancellingAnInFlightRocketLeavesUnreachedCellsUntouched()
        {
            var sim = new ShotSimulation(tuning);
            sim.Charges[0].Special = SpecialCharge.HorizontalMissile;
            sim.Prepare(false, sim.Charges[0].Position.x);
            Assert.IsTrue(sim.Launch(Vector2.up * 300, spirit));
            for (int i = 0; i < 1000 && sim.Collected == 0; i++) sim.Tick(.001f);
            Assert.AreEqual(2, sim.Rockets.Count);
            sim.CancelShot();
            sim.Tick(5);
            Assert.IsEmpty(sim.Rockets);
            Assert.AreEqual(1, sim.Collected);
            Assert.IsTrue(sim.Charges[1].Active);
        }
        [TestCase(false)] [TestCase(true)]
        public void AllClearKeepsBoardEmptyUntilActionEnds(bool enemy)
        {
            var sim=ClearBoard(enemy);
            var damage=sim.WeightedContacts;
            sim.Tick(8);
            Assert.IsTrue(sim.Moving);
            Assert.AreEqual(1,sim.ResetCount);
            Assert.IsTrue(sim.Charges.All(c=>!c.Active));
            Assert.AreEqual(1,sim.AllClearCount);
            Assert.AreEqual(64,sim.Collected);
            Assert.AreEqual(damage,sim.WeightedContacts);
            sim.CancelShot();
            sim.ResetBoard();
            Assert.IsTrue(sim.Charges.All(c=>c.Active));
        }
        [Test] public void CancelledShotNeverRunsThePendingRefill()
        {
            var sim=ClearBoard();sim.Tick(2);sim.CancelShot();sim.Tick(6);
            Assert.AreEqual(1,sim.ResetCount);Assert.IsFalse(sim.ClearedThisShot);
            sim.ResetBoard();Assert.IsTrue(sim.Charges.All(c=>c.Active));
            Assert.IsTrue(sim.Launch(Vector2.up*300,spirit));sim.Tick(.1f);Assert.AreEqual(2,sim.ResetCount);
        }
        [Test] public void NaturallyStoppedShotDoesNotRefillAtTheFiveSecondBoundary()
        {
            var sim=ClearBoard();
            tuning.deceleration=sim.Velocity.magnitude;
            sim.Tick(6);
            Assert.IsFalse(sim.Moving);Assert.AreEqual(1,sim.ResetCount);Assert.IsFalse(sim.ClearedThisShot);
        }
        [Test] public void NoSimulationTimeLeavesAllClearAgeUnchanged()
        {
            var sim=ClearBoard();sim.Tick(2);float age=sim.SecondsSinceAllClear;
            sim.Tick(0);sim.Tick(float.NaN);sim.Tick(-1);
            Assert.AreEqual(age,sim.SecondsSinceAllClear);Assert.AreEqual(1,sim.ResetCount);
        }
        [Test] public void OneRemainingChargePreventsAnAllClear()
        {
            var sim=new ShotSimulation(tuning);
            foreach(var charge in sim.Charges)charge.Active=false;
            sim.Charges[0].Active=true;sim.Charges[0].Position=sim.Position+Vector2.up*5;
            sim.Charges[63].Active=true;
            Assert.IsTrue(sim.Launch(Vector2.up*300,spirit));sim.Tick(.001f);
            Assert.AreEqual(1,sim.Collected);Assert.AreEqual(0,sim.AllClearCount);Assert.IsFalse(sim.ClearedThisShot);
        }
    }
}
