using System;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
namespace Ohajiki.Tests
{
    public class BattleTests
    {
        BattleTuning tuning;
        [SetUp] public void Setup()
        {
            tuning=ScriptableObject.CreateInstance<BattleTuning>();
            for(int i=0;i<12;i++)
            {
                var spirit=ScriptableObject.CreateInstance<SpiritDefinition>();
                spirit.element=(Element)(i%3); spirit.baseHp=100+i; spirit.skill=Skill.Attack;
                tuning.playerDeck[i]=spirit;
                tuning.enemyDeck[i]=UnityEngine.Object.Instantiate(spirit);
            }
        }
        [TearDown] public void TearDown()
        {
            foreach(var s in tuning.playerDeck) if(s != null) UnityEngine.Object.DestroyImmediate(s);
            foreach(var s in tuning.enemyDeck) if(s != null) UnityEngine.Object.DestroyImmediate(s);
            UnityEngine.Object.DestroyImmediate(tuning);
        }
        [TestCase(0,1)] [TestCase(1,2)] [TestCase(2,2)] [TestCase(3,3)] [TestCase(4,3)]
        [TestCase(5,4)] [TestCase(9,4)] [TestCase(10,5)] [TestCase(30,5)]
        public void EffectLevelMatchesSpec(int count,int expected) => Assert.AreEqual(expected,BattleRules.EffectLevel(count,tuning));
        [Test] public void InspectorValuesDriveRules()
        {
            tuning.effectThresholds=new[]{2,4}; tuning.contactAttackFactor=.5f; tuning.advantage=2;
            Assert.AreEqual(1,BattleRules.EffectLevel(1,tuning));
            Assert.AreEqual(3,BattleRules.EffectLevel(4,tuning));
            Assert.AreEqual(400,BattleRules.ContactDamage(100,4,Element.Fire,Element.Wood,tuning));
        }
        [Test] public void AffinityMatchesAllPairs()
        {
            float[,] expected={{1,.8f,1.2f,1},{1.2f,1,.8f,1},{.8f,1.2f,1,1},{1,1,1,1}};
            for(int a=0;a<4;a++) for(int b=0;b<4;b++)
                Assert.AreEqual(expected[a,b],BattleRules.Affinity((Element)a,(Element)b,tuning),.0001f);
        }
        [TestCase(0,0)] [TestCase(1,10)] [TestCase(4,40)] [TestCase(10,100)]
        public void NormalAttackAddsTheSameFractionPerContact(int contacts,int expected) =>
            Assert.AreEqual(expected,BattleRules.ContactDamage(200,contacts,Element.Fire,Element.Fire,tuning));
        [Test] public void DeckHoldsOtherThreeAndDoesNotRepeatBeforeExhaustion()
        {
            var deck=new SpiritDeck(17); var seen=Enumerable.Range(0,4).Select(deck.CardAt).ToList();
            for(int i=0;i<8;i++) { deck.Replace(0); seen.Add(deck.CardAt(0)); }
            Assert.AreEqual(12,seen.Distinct().Count());
            int[] retained=Enumerable.Range(1,3).Select(deck.CardAt).ToArray();
            for(int i=0;i<100;i++)
            {
                deck.Replace(0);
                CollectionAssert.AreEqual(retained,Enumerable.Range(1,3).Select(deck.CardAt));
                Assert.AreEqual(4,Enumerable.Range(0,4).Select(deck.CardAt).Distinct().Count());
            }
        }
        [Test] public void HpIsSumOfTwelveIncludingGrowth()
        {
            tuning.playerDeck[0].level=3;
            var state=new BattleState(tuning);
            Assert.AreEqual(1286,state.Player.MaxHp);
            Assert.AreEqual(1266,state.Enemy.MaxHp);
        }
        [Test] public void NoAutomaticRetaliationAndActionsAlternate()
        {
            var state=new BattleState(tuning);
            var result=state.Resolve(false,tuning.playerDeck[0],2,0,tuning);
            Assert.Greater(result.normalDamage,0); Assert.Greater(result.skillDamage,0);
            Assert.AreEqual(state.Player.MaxHp,state.Player.Hp); Assert.IsTrue(state.EnemyActsNext);
            Assert.Throws<InvalidOperationException>(()=>state.Resolve(false,tuning.playerDeck[0],0,0,tuning));
            state.Resolve(true,tuning.enemyDeck[0],2,0,tuning);
            Assert.Less(state.Player.Hp,state.Player.MaxHp); Assert.AreEqual(2,state.Turn);
        }
        [Test] public void VictoryBlocksEnemyAction()
        {
            var state=new BattleState(tuning);
            tuning.playerDeck[0].skillPower=new[]{100000f};
            state.Resolve(false,tuning.playerDeck[0],0,0,tuning);
            Assert.IsTrue(state.Won); Assert.AreEqual(state.Player.MaxHp,state.Player.Hp);
            Assert.Throws<InvalidOperationException>(()=>state.Resolve(true,tuning.enemyDeck[0],0,0,tuning));
        }
        [Test] public void EnemyCanDefeatPlayer()
        {
            var state=new BattleState(tuning);
            tuning.enemyDeck[0].skillPower=new[]{100000f};
            state.Resolve(false,tuning.playerDeck[0],0,0,tuning);
            state.Resolve(true,tuning.enemyDeck[0],0,0,tuning);
            Assert.IsTrue(state.Finished); Assert.IsFalse(state.Won); Assert.AreEqual(0,state.Player.Hp);
        }
        [Test] public void FixedAndPercentageGuardLastConfiguredNumberOfEnemyActions()
        {
            var target=new Combatant(1000,Element.Fire);
            target.SetGuard(50,2,false);
            Assert.AreEqual(50,target.Receive(100)); Assert.AreEqual(50,target.Receive(100));
            Assert.AreEqual(100,target.Receive(100)); Assert.AreEqual(0,target.GuardTurns);
            target.SetGuard(.25f,1,true); Assert.AreEqual(75,target.Receive(100));
        }
        [Test] public void RecoveryClampsAndPercentageUsesMaxHp()
        {
            var state=new BattleState(tuning);
            state.Player.Receive(300); var spirit=tuning.playerDeck[0];
            spirit.skill=Skill.PercentHeal; spirit.skillPower=new[]{.1f};
            var result=state.Resolve(false,spirit,0,0,tuning);
            Assert.AreEqual(127,result.healing);
            Assert.AreEqual(0,result.normalDamage); Assert.AreEqual(0,result.skillDamage);
            Assert.AreEqual(173,state.Player.Heal(10000));
        }
        [Test] public void NeutralIsForbiddenForSpiritButKeptInBoard()
        {
            Assert.IsTrue(tuning.Validate(out _));
            tuning.playerDeck[0].element=Element.Neutral;
            Assert.IsFalse(tuning.Validate(out _));
            tuning.elementWeights=new Vector4(0,0,0,1);
            var sim=new ShotSimulation(tuning);
            Assert.IsTrue(sim.Charges.All(c=>c.Element==Element.Neutral));
        }
        [TestCase(250, 1f, 2500)]
        [TestCase(250, 1.5f, 3750)]
        [TestCase(600, 1f, 6000)]
        [TestCase(1250, 1f, 6000)]
        public void LaunchUsesTenTimesSpeedAndRespectsCap(int speed,float modifier,int expected)
        {
            var spirit=tuning.playerDeck[0];
            spirit.baseSpeed=speed;
            var sim=new ShotSimulation(tuning);
            Assert.IsTrue(sim.Launch(Vector2.up*200,spirit,modifier));
            Assert.AreEqual(expected,sim.Velocity.magnitude,.01f);
        }

        [Test] public void BothSidesReflectAndStopInsideBoard()
        {
            foreach(bool enemy in new[]{false,true})
            {
                var sim=new ShotSimulation(tuning);
                foreach(var c in sim.Charges) c.Active=false;
                sim.Prepare(enemy,312);
                var direction=new Vector2(900,enemy?-100:100);
                Assert.IsTrue(sim.Launch(direction,tuning.playerDeck[0]));
                bool bounced=false;
                for(int i=0;i<60*(1+tuning.maximumShotSpeed/tuning.deceleration) && sim.Moving;i++)
                {
                    sim.Tick(1f/60); bounced|=sim.Velocity.x<0;
                    Assert.That(sim.Position.x,Is.InRange(tuning.shotRadius,ShotSimulation.Width-tuning.shotRadius));
                    Assert.That(sim.Position.y,Is.InRange(tuning.shotRadius,ShotSimulation.Height-tuning.shotRadius));
                }
                Assert.IsTrue(bounced); Assert.IsFalse(sim.Moving);
            }
        }
        [TestCase(false)] [TestCase(true)]
        public void BoostedShotContinuesPastEightSecondsUntilItsSpeedReachesZero(bool enemy)
        {
            var spirit=tuning.playerDeck[0];
            spirit.baseSpeed=90; // 900 board units/s before collecting the speed boost.
            tuning.deceleration=200;
            var sim=new ShotSimulation(tuning);
            foreach(var cell in sim.Charges)cell.Active=false;
            sim.Prepare(enemy,312);
            var boost=sim.Charges[0];
            boost.Special=SpecialCharge.SpeedBoost;
            boost.Position=sim.Position;
            boost.Active=true;
            sim.Charges[1].Active=true; // This off-axis cell prevents a refill.
            Assert.IsTrue(sim.Launch(200*(enemy?Vector2.down:Vector2.up),spirit));
            sim.Tick(8.5f);
            Assert.AreEqual(1,sim.Collected);
            Assert.IsTrue(sim.Moving);
            Assert.AreEqual(550,sim.Velocity.magnitude,.5f,"2250 initial speed minus 8.5 seconds of friction");
            sim.Tick(2.7f);
            Assert.IsTrue(sim.Moving,"the last slow part of the trajectory is played");
            Assert.AreEqual(10,sim.Velocity.magnitude,.5f);
            var nearStop=sim.Position;
            sim.Tick(.08f);
            Assert.IsFalse(sim.Moving);
            Assert.AreEqual(Vector2.zero,sim.Velocity);
            Assert.AreNotEqual(nearStop,sim.Position);
            var stopped=sim.Position;
            sim.Tick(1f);
            Assert.AreEqual(stopped,sim.Position);
        }
        [Test] public void BoostedSplitProjectileKeepsShotOpenAfterPrimaryStops()
        {
            var spirit=tuning.playerDeck[0];
            spirit.baseSpeed=60; // 600 board units/s before splitting.
            tuning.deceleration=100;
            var sim=new ShotSimulation(tuning);
            foreach(var cell in sim.Charges)cell.Active=false;
            var split=sim.Charges[0];
            split.Special=SpecialCharge.Split;
            split.Position=new Vector2(sim.Position.x,250);
            split.Active=true;
            Assert.IsTrue(sim.Launch(Vector2.up*200,spirit));
            for(int i=0;i<120 && sim.Projectiles.Count==1;i++)sim.Tick(1f/60);
            Assert.AreEqual(3,sim.Projectiles.Count);
            sim.Tick(.2f);
            var clone=sim.Projectiles[1];
            var boost=sim.Charges[1];
            boost.Special=SpecialCharge.SpeedBoost;
            boost.Position=clone.Position;
            boost.Active=true;
            sim.Tick(.001f);
            Assert.Greater(clone.Velocity.magnitude,sim.Velocity.magnitude*2);
            sim.Tick(8f);
            Assert.IsFalse(sim.Projectiles[0].Active);
            Assert.AreEqual(Vector2.zero,sim.Velocity);
            Assert.IsTrue(sim.Moving && clone.Active);
            var before=clone.Position;
            sim.Tick(.05f);
            Assert.AreNotEqual(before,clone.Position);
            sim.Tick(10f);
            Assert.IsFalse(sim.Moving);
            Assert.IsTrue(sim.Projectiles.All(p=>!p.Active && p.Velocity==Vector2.zero));
        }
        [TestCase(Element.Fire,1)] [TestCase(Element.Water,0)] [TestCase(Element.Neutral,0)]
        public void AllContactsCountButOnlySameElementChargesSkill(Element element,int expected)
        {
            var sim=new ShotSimulation(tuning); foreach(var c in sim.Charges)c.Active=false;
            sim.Charges[0].Active=true; sim.Charges[0].Element=element;
            sim.Charges[0].Special=SpecialCharge.None;
            sim.Charges[0].Position=new Vector2(312,200);
            sim.Launch(Vector2.up*100,tuning.playerDeck[0]);
            // This assertion concerns the first contact, before a later all-clear refill can add more.
            for(int i=0;i<1000 && sim.Moving && sim.Collected==0;i++)sim.Tick(1f/30);
            Assert.AreEqual(1,sim.Collected); Assert.AreEqual(expected,sim.Matched);
        }
        [Test] public void ResetRefillsOnlyClearedCharges()
        {
            var sim=new ShotSimulation(tuning);
            foreach(var c in sim.Charges)c.Element=Element.Neutral;
            tuning.elementWeights=new Vector4(1,0,0,0);
            sim.Charges[0].Active=false;
            sim.ResetBoard();
            Assert.IsTrue(sim.Charges.All(c=>c.Active));
            Assert.AreEqual(Element.Fire,sim.Charges[0].Element);
            Assert.IsTrue(sim.Charges.Skip(1).All(c=>c.Element==Element.Neutral));
            Assert.AreEqual(2,sim.ResetCount);
        }
        [TestCase(0,25)] [TestCase(0,-25)] [TestCase(25,0)] [TestCase(-25,0)]
        [TestCase(20,-15)] [TestCase(-20,-15)] [TestCase(20,15)] [TestCase(-20,15)]
        public void PlayerLaunchesInSwipeDirectionAtMinimumDistance(float x,float y)
        {
            tuning.minimumSwipe=25;
            var sim=new ShotSimulation(tuning);
            var direction=new Vector2(x,y);
            Assert.IsTrue(sim.Launch(direction,tuning.playerDeck[0]));
            Assert.Greater(Vector2.Dot(sim.Velocity.normalized,direction.normalized),.9999f);
        }
        [Test] public void ShortOrInvalidSwipeCannotStartMoving()
        {
            var sim=new ShotSimulation(tuning);
            var origin=sim.Position;
            var directions=new[] { Vector2.zero,Vector2.down*float.Epsilon,Vector2.left*(tuning.minimumSwipe-.01f),
                new Vector2(float.NaN,100),new Vector2(0,float.NegativeInfinity),new Vector2(float.MaxValue,float.MaxValue) };
            foreach(var direction in directions)Assert.IsFalse(sim.Launch(direction,tuning.playerDeck[0]));
            Assert.IsFalse(sim.Launch(Vector2.down*100,tuning.playerDeck[0],float.NaN));
            Assert.IsFalse(sim.Moving);
            Assert.AreEqual(origin,sim.Position);
            Assert.AreEqual(Vector2.zero,sim.Velocity);
        }
        [Test] public void RearwardPlayerShotReflectsOffOwnWall()
        {
            var sim=new ShotSimulation(tuning);
            foreach(var charge in sim.Charges)charge.Active=false;
            float launchY=sim.Position.y;
            Assert.IsTrue(sim.Launch(new Vector2(30,-100),tuning.playerDeck[0]));
            sim.Tick(.005f);
            Assert.Less(sim.Position.y,launchY);
            for(int i=0;i<200 && sim.Position.y<=launchY;i++)
            {
                sim.Tick(.005f);
                Assert.GreaterOrEqual(sim.Position.y,tuning.shotRadius);
            }
            Assert.Greater(sim.Position.y,launchY);
            Assert.Greater(sim.Velocity.y,0);
            Assert.Greater(sim.Velocity.x,0);
        }
        [TestCase(false)] [TestCase(true)]
        public void EnteredShotBouncesOnAllFourInnerEdges(bool enemySide)
        {
            tuning.deceleration = 1;
            var sim = new ShotSimulation(tuning);
            foreach (var charge in sim.Charges) charge.Active = false;
            sim.Prepare(enemySide, 312);
            Assert.IsTrue(sim.Launch(new Vector2(150, enemySide ? -200 : 200), tuning.playerDeck[0]));
            Rect field = sim.FieldCenterBounds;
            bool entered = enemySide, left = false, right = false, bottom = false, top = false;
            for (int i = 0; i < 480; i++)
            {
                var velocity = sim.Velocity;
                sim.Tick(1f / 120);
                entered |= sim.Position.y >= field.yMin && sim.Position.y <= field.yMax;
                if (!entered) continue;
                Assert.That(sim.Position.x, Is.InRange(field.xMin, field.xMax));
                Assert.That(sim.Position.y, Is.InRange(field.yMin, field.yMax));
                left |= velocity.x < 0 && sim.Velocity.x > 0;
                right |= velocity.x > 0 && sim.Velocity.x < 0;
                top |= velocity.y > 0 && sim.Velocity.y < 0;
                bottom |= velocity.y < 0 && sim.Velocity.y > 0;
            }
            Assert.IsTrue(left && right && top && bottom);
            sim.CancelShot();
            sim.Prepare(false, 312);
            float railY = sim.Position.y;
            Assert.IsTrue(sim.Launch(Vector2.down * 300, tuning.playerDeck[0]));
            sim.Tick(.005f);
            Assert.Less(sim.Position.y, railY, "The next shot starts with an open entrance");
        }
        [Test] public void FirstRowSplitCannotSendTheBallOrClonesBackToTheRail()
        {
            tuning.deceleration = 1;
            var sim = new ShotSimulation(tuning);
            foreach (var charge in sim.Charges) charge.Active = false;
            var first = sim.Charges[0];
            first.Active = true;
            first.Special = SpecialCharge.Split;
            sim.Prepare(false, first.Position.x);
            Assert.IsTrue(sim.Launch(Vector2.up * 300, tuning.playerDeck[0]));
            for (int i = 0; i < 240 && sim.Collected == 0; i++) sim.Tick(1f / 1200);
            Assert.AreEqual(tuning.specialSplitTotal, sim.Projectiles.Count);
            float entryY = sim.Position.y;
            Assert.Less(entryY, sim.FieldCenterBounds.yMin, "First contact is during entry");
            var inside = new bool[sim.Projectiles.Count];
            for (int i = 0; i < 600; i++)
            {
                sim.Tick(1f / 240);
                for (int j = 0; j < inside.Length; j++)
                {
                    Vector2 pos = sim.Projectiles[j].Position;
                    inside[j] |= pos.y >= sim.FieldCenterBounds.yMin;
                    Assert.That(pos.y, Is.InRange(inside[j] ? sim.FieldCenterBounds.yMin : entryY, sim.FieldCenterBounds.yMax));
                    Assert.That(pos.x, Is.InRange(sim.FieldCenterBounds.xMin, sim.FieldCenterBounds.xMax));
                }
            }
            Assert.IsTrue(inside.All(value => value), "Every projectile finishes crossing the entrance");
        }
        [Test] public void EnemyDirectionDoesNotDependOnPlayerSwipeSensitivity()
        {
            tuning.minimumSwipe=1000;
            var player=new ShotSimulation(tuning);
            Assert.IsFalse(player.Launch(Vector2.up*300,tuning.playerDeck[0]));
            var enemy=new ShotSimulation(tuning); enemy.Prepare(true,312);
            Assert.IsFalse(enemy.Launch(Vector2.zero,tuning.enemyDeck[0]));
            Assert.IsFalse(enemy.Launch(Vector2.up*300,tuning.enemyDeck[0]));
            Assert.IsTrue(enemy.Launch(Vector2.down*300,tuning.enemyDeck[0]));
            Assert.Less(enemy.Velocity.y,0);
        }
        [TestCase(false,false)] [TestCase(true,false)]
        [TestCase(false,true)] [TestCase(true,true)]
        public void WarpUsesNearestInFieldPointToOpponentsLaunchWithoutChangingVelocity(bool enemySide,bool opponentHasShot)
        {
            var sim=new ShotSimulation(tuning);
            Vector2 opponentPosition=new Vector2(ShotSimulation.Width/2,
                ShotSimulation.Height*(enemySide?tuning.launchInset:1-tuning.launchInset));
            if(opponentHasShot)
            {
                sim.Prepare(!enemySide,470);
                opponentPosition=sim.Position;
                Assert.IsTrue(sim.Launch((enemySide?Vector2.up:Vector2.down)*300,tuning.playerDeck[0]));
                sim.CancelShot();
                sim.Prepare(!enemySide,100); // Preparing a later turn is not a new shot.
            }
            sim.Prepare(enemySide,200);
            foreach(var charge in sim.Charges)charge.Active=false;
            var warp=sim.Charges[0];warp.Active=true;warp.Special=SpecialCharge.Warp;
            warp.Position=new Vector2(200,enemySide?ShotSimulation.Height-200:200);
            Vector2 before=default,after=default,arrival=default;bool triggered=false;
            sim.CollectedCharge+=(index,same)=>before=sim.Velocity;
            sim.SpecialTriggered+=(index,special)=>{after=sim.Velocity;arrival=sim.Position;triggered=true;};
            Assert.IsTrue(sim.Launch((enemySide?Vector2.down:Vector2.up)*300,tuning.playerDeck[0]));
            for(int i=0;i<240&&!triggered&&sim.Moving;i++)sim.Tick(1f/120);
            Assert.IsTrue(triggered,"The shot must actually contact the warp charge");
            opponentPosition.y = Mathf.Clamp(opponentPosition.y, sim.FieldCenterBounds.yMin, sim.FieldCenterBounds.yMax);
            Assert.Less(Vector2.Distance(opponentPosition,arrival),.001f,"Warp keeps the launch column and lands inside the frame");
            Assert.AreEqual(before,after,"Warp preserves the incoming velocity after the normal contact reflection");
            Assert.AreEqual(1,sim.Collected);
        }
        [Test] public void AuthoredChargeProbabilitiesDriveInitialAndRefilledBoards()
        {
            var authored=UnityEditor.AssetDatabase.LoadAssetAtPath<BattleTuning>("Assets/Ohajiki/BattleTuning.asset");
            Assert.IsNotNull(authored);
            Assert.IsTrue(authored.Validate(out string error),error);
            var sim=new ShotSimulation(authored);int[] counts=new int[7];int total=0;
            for(int board=0;board<1000;board++)
            {
                foreach(var charge in sim.Charges){counts[(int)charge.Special]++;total++;charge.Active=false;}
                sim.ResetBoard();
            }
            float normal=1-authored.specialChargeProbabilities.Sum();
            for(int i=0;i<counts.Length;i++)
            {
                float expected=i==0?normal:authored.specialChargeProbabilities[i-1];
                float observed=counts[i]/(float)total;
                Assert.That(observed,Is.EqualTo(expected).Within(.005f),((SpecialCharge)i).ToString());
                TestContext.WriteLine($"{(SpecialCharge)i}: {counts[i]}/{total} = {observed:P3}; configured {expected:P1}");
            }
        }
        [Test] public void IncompleteAuthoredDeckIsRejectedWithoutReplacingRemainingCards()
        {
            var original=tuning.playerDeck.ToArray();
            var retained=tuning.playerDeck.Skip(1).ToArray();
            tuning.playerDeck[0]=null;
            try
            {
                // Exercise the actual Editor bootstrap path without loading/saving a scene.
                var builder=AppDomain.CurrentDomain.GetAssemblies()
                    .Select(a=>a.GetType("PrototypeBuilder")).First(t=>t != null);
                var configure=builder.GetMethod("ConfigureDeck",System.Reflection.BindingFlags.Static|System.Reflection.BindingFlags.NonPublic);
                configure.Invoke(null,new object[]{tuning,new Sprite[3]});
                Assert.IsNull(tuning.playerDeck[0]);
                CollectionAssert.AreEqual(retained,tuning.playerDeck.Skip(1));
                Assert.IsFalse(tuning.Validate(out _));
            }
            finally { tuning.playerDeck=original; }
        }
        [TestCase(1,100)] [TestCase(2,550)] [TestCase(9,900)] [TestCase(10,1200)]
        [TestCase(19,1740)] [TestCase(20,2300)] [TestCase(29,2975)] [TestCase(30,4000)] [TestCase(49,5900)]
        public void RankTableTransitionsUseCurrentRank(int target,int required)
        {
            var p=new PlayerProgress();
            while(p.Rank<target)p.Award(p.Needed(tuning),0,tuning);
            Assert.AreEqual(required,p.Needed(tuning));
        }
        [Test] public void RewardsAccumulateAndCapCanBeExtended()
        {
            var p=new PlayerProgress(); p.Award(50,500,tuning); p.Award(50,500,tuning);
            Assert.AreEqual(2,p.Rank); Assert.AreEqual(1000,p.Coins); Assert.AreEqual(100,p.TotalExperience);
            p.Award(1000000,0,tuning); Assert.AreEqual(50,p.Rank);
            tuning.maxRank=60;
            tuning.rankBands=tuning.rankBands.Concat(new[]{new RankBand(60,1000,100)}).ToArray();
            p.Award(0,0,tuning); Assert.AreEqual(60,p.Rank);
        }
    }
}
