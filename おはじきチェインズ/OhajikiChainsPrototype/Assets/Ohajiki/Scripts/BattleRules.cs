using System;
using System.Collections.Generic;
using UnityEngine;
namespace Ohajiki
{
    public static class BattleRules
    {
        // First contact is full attack; subsequent contacts add the configured rate linearly.
        public static double HitDamageMultiplier(int hitNumber,double increment=.05)=>hitNumber<=0?0:1+(hitNumber-1)*increment;
        public static double ContactWeight(int contacts,double increment=.05)=>contacts<=0?0:contacts+contacts*(contacts-1d)*increment*.5;
        // Keep long combos monotone at the integer HP representation limit.
        public static int RoundDamage(double amount)=>amount<=0?0:amount>=int.MaxValue?int.MaxValue:(int)Math.Round(amount,MidpointRounding.ToEven);
        public static int EffectLevel(int count, BattleTuning tuning)
        {
            int level = 1; foreach (int threshold in tuning.effectThresholds) if (count >= threshold) level++;
            return level;
        }
        public static float Affinity(Element attack, Element target, BattleTuning tuning)
        {
            if (attack == target || attack == Element.Neutral || target == Element.Neutral) return MasterConstants.GetFloat("BattleRules.neutralAffinity",1);
            return (attack == Element.Fire && target == Element.Wood) || (attack == Element.Wood && target == Element.Water) ||
                (attack == Element.Water && target == Element.Fire) ? tuning.advantage : tuning.disadvantage;
        }
        public static int ContactDamage(int attack, int contacts, Element element, Element target, BattleTuning tuning) =>
            ContactDamage((float)attack, contacts, element, target, tuning);
        public static int ContactDamage(float attack,int contacts,Element element,Element target,BattleTuning tuning)=>
            ContactDamage(attack,ContactWeight(contacts,tuning.contactAttackFactor),element,target,tuning);
        // damageWeight already includes each contact's own boost and hit multiplier.
        public static int ContactDamage(float attack,double damageWeight,Element element,Element target,BattleTuning tuning)=>
            attack<=0 || damageWeight<=0?0:
            RoundDamage(attack*damageWeight*Affinity(element,target,tuning));
        public static int TotalHp(SpiritDefinition[] spirits)
        { int hp = 0; foreach (var spirit in spirits) hp += spirit.Hp; return hp; }
    }
    public sealed class SpiritDeck
    {
        public const int Size = 12, HandSize = 4;
        readonly List<int> draw = new List<int>(), discard = new List<int>();
        readonly System.Random random;
        readonly int[] hand = new int[HandSize];
        public int CardAt(int slot) => hand[slot];
        public int DrawCount => draw.Count;
        public SpiritDeck(int seed)
        {
            random = new System.Random(seed);
            for (int i = 0; i < Size; i++) draw.Add(i);
            Shuffle(); for (int i = 0; i < HandSize; i++) hand[i] = Take();
        }
        void Shuffle()
        {
            for (int i = draw.Count - 1; i > 0; i--) { int j = random.Next(i + 1); int tmp = draw[i]; draw[i] = draw[j]; draw[j] = tmp; }
        }
        int Take() { int index = draw.Count - 1, card = draw[index]; draw.RemoveAt(index); return card; }
        public void Replace(int slot)
        {
            discard.Add(hand[slot]);
            if (draw.Count == 0) { draw.AddRange(discard); discard.Clear(); Shuffle(); }
            hand[slot] = Take();
        }
    }
    public sealed class Combatant
    {
        public int MaxHp { get; }
        public int Hp { get; private set; }
        public Element Element { get; set; }
        public int GuardTurns { get; private set; }
        public float GuardValue { get; private set; }
        public bool PercentGuard { get; private set; }
        public float AllClearAttackMultiplier { get; private set; } = 1;
        float nextAllClearAttackMultiplier = 1;
        internal void QueueAllClearBonus(float multiplier) => nextAllClearAttackMultiplier = multiplier;
        public float AttackMultiplier => attackBoost * attackReduction * AllClearAttackMultiplier;
        public float SpeedMultiplier => speedBoost * speedReduction;
        public float AttackBoost => attackBoost;
        public float SpeedBoost => speedBoost;
        public float AttackReduction => attackReduction;
        public float SpeedReduction => speedReduction;
        public int AttackBoostTurns { get; private set; }
        public int SpeedBoostTurns { get; private set; }
        public int AttackReductionTurns { get; private set; }
        public int SpeedReductionTurns { get; private set; }
        float attackBoost = 1, speedBoost = 1, attackReduction = 1, speedReduction = 1;
        public void SetAttackBoost(float multiplier, int turns)
        { attackBoost = Mathf.Max(1, multiplier); AttackBoostTurns = Mathf.Max(1, turns); }
        public void SetSpeedBoost(float multiplier, int turns)
        { speedBoost = Mathf.Max(1, multiplier); SpeedBoostTurns = Mathf.Max(1, turns); }
        public void SetAttackReduction(float multiplier, int turns)
        { attackReduction = Mathf.Clamp(multiplier, MasterConstants.GetFloat("Combatant.minimumReductionMultiplier",.05f), 1); AttackReductionTurns = Mathf.Max(1, turns); }
        public void SetSpeedReduction(float multiplier, int turns)
        { speedReduction = Mathf.Clamp(multiplier, MasterConstants.GetFloat("Combatant.minimumReductionMultiplier",.05f), 1); SpeedReductionTurns = Mathf.Max(1, turns); }
        public void Cleanse()
        {
            attackReduction = speedReduction = 1;
            AttackReductionTurns = SpeedReductionTurns = 0;
        }
        internal void ConsumeStatusTurn()
        {
            AllClearAttackMultiplier = nextAllClearAttackMultiplier;
            nextAllClearAttackMultiplier = 1;
            if (AttackBoostTurns > 0 && --AttackBoostTurns == 0) attackBoost = 1;
            if (SpeedBoostTurns > 0 && --SpeedBoostTurns == 0) speedBoost = 1;
            if (AttackReductionTurns > 0 && --AttackReductionTurns == 0) attackReduction = 1;
            if (SpeedReductionTurns > 0 && --SpeedReductionTurns == 0) speedReduction = 1;
        }
        public int ReceiveTrap(int rawDamage) => ApplyDamage(MitigatedDamage(rawDamage));
        public Combatant(int hp, Element element) { MaxHp = Hp = hp; Element = element; }
        public int Heal(int amount) { int heal = Mathf.Min(Mathf.Max(0, amount), MaxHp - Hp); Hp += heal; return heal; }
        public void SetGuard(float value, int turns, bool percent) { GuardValue = Mathf.Max(0,value); GuardTurns = Mathf.Max(1,turns); PercentGuard = percent; }
        public int MitigatedDamage(int rawDamage)
        {
            float amount = Mathf.Max(0, rawDamage);
            if (GuardTurns > 0)
            {
                amount = PercentGuard ? amount * (1 - Mathf.Clamp01(GuardValue)) : Mathf.Max(0, amount - GuardValue);
            }
            return BattleRules.RoundDamage(amount);
        }
        internal int ApplyDamage(int amount) {int damage=Mathf.Min(Hp,Mathf.Max(0,amount));Hp-=damage;return damage;}
        internal void ConsumeGuardTurn() {if(GuardTurns>0 && --GuardTurns==0)GuardValue=0;}
        public int Receive(int rawDamage) {int damage=ApplyDamage(MitigatedDamage(rawDamage));ConsumeGuardTurn();return damage;}
    }
    public struct ActionResult
    {
        public bool enemy;
        public int contacts, matched, level, normalDamage, skillDamage, appliedDamage, healing;
        public int normalAfterGuard,skillAfterGuard,appliedNormalDamage,appliedSkillDamage;
        public int normalGuardReduction,skillGuardReduction;
        public bool guarding;
        public string statusEffect;
        public string Summary => $"通常 {normalDamage} ＋ スキル {skillDamage} → {appliedDamage} ダメージ" + (healing > 0 ? $" / 回復 {healing}" : "");
    }
    public sealed class BattleState
    {
        public Combatant Player { get; }
        public Combatant Enemy { get; }
        public int Turn { get; private set; } = 1;
        public bool Practice { get; }
        public bool Finished => recordedWin.HasValue || Player.Hp <= 0 || (!Practice && Enemy.Hp <= 0);
        public bool Won => recordedWin ?? (Enemy.Hp <= 0 && Player.Hp>0);
        public bool EnemyActsNext { get; private set; }
        public bool ActionPending => pendingSpirit!=null;
        SpiritDefinition pendingSpirit;
        Combatant pendingSource,pendingTarget;
        ActionResult pendingResult;
        float pendingPower;
        SpiritDefinition contactSpirit;
        bool contactEnemy;
        int contactRawDamage,contactAppliedDamage;
        SpiritDefinition activeShotSpirit;
        bool activeShotEnemy;
        readonly float allClearAttackMultiplier;
        public void RecordAllClear()
        {
            if (!ShotInProgress) return;
            (activeShotEnemy ? Enemy : Player).QueueAllClearBonus(allClearAttackMultiplier);
        }
        bool? recordedWin;
        public bool ShotInProgress=>activeShotSpirit!=null;
        bool IsActiveShot(bool enemy,SpiritDefinition spirit)=>ShotInProgress && activeShotEnemy==enemy && activeShotSpirit==spirit;
        // Only an already launched shot may continue after defeat. New turns remain blocked.
        public void BeginShot(bool enemy,SpiritDefinition spirit)
        {
            if(Finished || ActionPending || ShotInProgress || enemy!=EnemyActsNext)
                throw new InvalidOperationException("Cannot start this shot");
            if(spirit==null || !spirit.IsValid)throw new ArgumentException("Invalid acting spirit");
            activeShotEnemy=enemy;activeShotSpirit=spirit;
        }
        // Spec 11 B61: first side to reach zero loses, even while its turn finishes.
        public void RecordDefeat()
        {
            if(recordedWin.HasValue)return;
            if(Player.Hp<=0)recordedWin=false;
            else if(!Practice && Enemy.Hp<=0)recordedWin=true;
        }
        public BattleState(BattleTuning tuning, bool practice=false)
        {
            Practice=practice;
            allClearAttackMultiplier=tuning.allClearAttackMultiplier;
            Player = new Combatant(BattleRules.TotalHp(tuning.playerDeck), tuning.playerDeck[0].element);
            Enemy = new Combatant(BattleRules.TotalHp(tuning.enemyDeck), tuning.enemyDeck[0].element);
        }
        public void ContinuePractice()
        {
            if(!Practice || Enemy.Hp>0 || ActionPending)throw new InvalidOperationException("Practice target is not defeated");
            EnemyActsNext=false;Turn++;
        }
        public ActionResult Resolve(bool enemy, SpiritDefinition spirit, int contacts, int matched, BattleTuning tuning)
        {
            ResolveNormal(enemy,spirit,contacts,matched,tuning);
            return ResolveSkill();
        }
        public ActionResult ResolveNormal(bool enemy, SpiritDefinition spirit, int contacts, int matched, BattleTuning tuning) =>
            ResolveNormal(enemy, spirit, contacts, matched, tuning, BattleRules.ContactWeight(contacts,tuning.contactAttackFactor));
        // Legacy model API; the game controller now settles at damage-flight arrival instead.
        // Cumulative mitigation preserves one action's
        // fixed guard budget and percentage rounding instead of charging them per hit.
        public int ApplyContactDamage(bool enemy,SpiritDefinition spirit,int cumulativeRawDamage)
        {
            if(ActionPending || (Finished && !IsActiveShot(enemy,spirit)) || enemy!=EnemyActsNext ||
                (ShotInProgress && !IsActiveShot(enemy,spirit)))
                throw new InvalidOperationException("Not this side's active shot");
            if(spirit==null || !spirit.IsValid)throw new ArgumentException("Invalid acting spirit");
            if(contactSpirit!=null && (contactSpirit!=spirit || contactEnemy!=enemy))
                throw new InvalidOperationException("Contact damage belongs to another shot");
            if(cumulativeRawDamage<contactRawDamage)
                throw new ArgumentOutOfRangeException(nameof(cumulativeRawDamage));
            var target=enemy?Player:Enemy;
            int delta=target.MitigatedDamage(cumulativeRawDamage)-target.MitigatedDamage(contactRawDamage);
            int applied=target.ApplyDamage(delta);
            RecordDefeat();
            contactSpirit=spirit;contactEnemy=enemy;contactRawDamage=cumulativeRawDamage;contactAppliedDamage+=applied;
            return applied;
        }
        public ActionResult ResolveNormal(bool enemy, SpiritDefinition spirit, int contacts, int matched, BattleTuning tuning, double damageWeight)
        {
            if (ActionPending || (Finished && !IsActiveShot(enemy,spirit)) || enemy != EnemyActsNext ||
                (ShotInProgress && !IsActiveShot(enemy,spirit))) throw new InvalidOperationException("Not this side's turn");
            if(spirit==null || !spirit.IsValid)throw new ArgumentException("Invalid acting spirit");
            var source = enemy ? Enemy : Player; var target = enemy ? Player : Enemy;
            source.Element = spirit.element;
            var result = new ActionResult { enemy = enemy, contacts = contacts, matched = matched, level = BattleRules.EffectLevel(matched, tuning) };
            result.normalDamage = BattleRules.ContactDamage(spirit.Attack * source.AttackMultiplier, damageWeight, spirit.element, target.Element, tuning);
            if(contactSpirit!=null && (contactSpirit!=spirit || contactEnemy!=enemy || result.normalDamage<contactRawDamage))
                throw new InvalidOperationException("Contact damage does not match the completed shot");
            float power = spirit.Power(result.level), affinity = BattleRules.Affinity(spirit.element, target.Element, tuning);
            switch (spirit.skill)
            {
                case Skill.Attack: result.skillDamage = Mathf.RoundToInt(power * affinity * source.AttackMultiplier); break;
                case Skill.PercentAttack: result.skillDamage = Mathf.RoundToInt(target.MaxHp * Mathf.Clamp01(power) * affinity * source.AttackMultiplier); break;
            }
            // Snapshot one action's mitigation. A fixed guard budget and percentage rounding
            // are shared by both stages, and its duration is consumed only after the skill.
            result.normalAfterGuard=target.MitigatedDamage(result.normalDamage);
            int combined=BattleRules.RoundDamage((double)result.normalDamage+result.skillDamage);
            result.skillAfterGuard=target.MitigatedDamage(combined)-result.normalAfterGuard;
            if(target.GuardTurns>0)
            {
                // Measure guard before HP clamping, so overkill never counts as blocked damage.
                result.normalGuardReduction=Math.Max(0,result.normalDamage-result.normalAfterGuard);
                result.skillGuardReduction=Math.Max(0,combined-result.normalDamage-result.skillAfterGuard);
            }
            int alreadyMitigated=target.MitigatedDamage(contactRawDamage);
            result.appliedNormalDamage=contactAppliedDamage+target.ApplyDamage(result.normalAfterGuard-alreadyMitigated);
            result.appliedDamage=result.appliedNormalDamage;
            RecordDefeat();
            contactSpirit=null;contactRawDamage=contactAppliedDamage=0;
            pendingSpirit=spirit;pendingSource=source;pendingTarget=target;pendingResult=result;pendingPower=power;
            return result;
        }
        public ActionResult ResolveSkill()
        {
            if(!ActionPending)throw new InvalidOperationException("Normal attack must resolve before the skill");
            RecordDefeat();
            var result=pendingResult;
            // Existing effects cover this action. Newly granted effects start with the next one.
            pendingSource.ConsumeStatusTurn();
            switch(pendingSpirit.skill)
            {
                case Skill.AttackUp:
                    pendingSource.SetAttackBoost(pendingPower,pendingSpirit.statusTurns);
                    result.statusEffect="攻撃力アップ";break;
                case Skill.SpeedUp:
                    pendingSource.SetSpeedBoost(pendingPower,pendingSpirit.statusTurns);
                    result.statusEffect="スピードアップ";break;
                case Skill.Cleanse:
                    pendingSource.Cleanse();result.statusEffect="悪効果解除";break;
                case Skill.AttackDown:
                    pendingTarget.SetAttackReduction(pendingPower,pendingSpirit.statusTurns);
                    result.statusEffect="敵の攻撃力ダウン";break;
                case Skill.SpeedDown:
                    pendingTarget.SetSpeedReduction(pendingPower,pendingSpirit.statusTurns);
                    result.statusEffect="敵のスピードダウン";break;
                case Skill.Heal: result.healing=pendingSource.Heal(Mathf.RoundToInt(pendingPower));break;
                case Skill.PercentHeal: result.healing=pendingSource.Heal(Mathf.RoundToInt(pendingSource.MaxHp*Mathf.Clamp01(pendingPower)));break;
                case Skill.Guard: pendingSource.SetGuard(pendingPower,pendingSpirit.guardTurns,false);result.guarding=true;break;
                case Skill.PercentGuard: pendingSource.SetGuard(pendingPower,pendingSpirit.guardTurns,true);result.guarding=true;break;
            }
            result.appliedSkillDamage=pendingTarget.ApplyDamage(result.skillAfterGuard);
            result.appliedDamage+=result.appliedSkillDamage;pendingTarget.ConsumeGuardTurn();
            RecordDefeat();
            EnemyActsNext=!result.enemy;if(result.enemy)Turn++;
            pendingSpirit=null;pendingSource=pendingTarget=null;
            activeShotSpirit=null;
            return result;
        }
    }
}
