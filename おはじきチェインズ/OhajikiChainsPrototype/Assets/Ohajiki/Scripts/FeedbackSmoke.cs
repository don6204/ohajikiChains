using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using TMPro;
using UnityEngine;
namespace Ohajiki
{
    // Explicit command-line runtime check; never attached in a normal game session.
    public sealed class FeedbackSmoke : MonoBehaviour
    {
        PrototypeBattle battle;
        BattleTuning tuning;
        string output;
        SpiritDefinition[] originalEnemyDeck, durableEnemies;
        int[] originalPlayerHp;
        readonly List<BattlePhase> phases=new List<BattlePhase>();
        public void Begin(PrototypeBattle owner,BattleTuning config){battle=owner;tuning=config;StartCoroutine(Run());}
        void Check(bool condition,string message){if(!condition){Application.Quit(2);throw new InvalidOperationException("FEEDBACK SMOKE: "+message);}}
        void Capture(string name) => ScreenCapture.CaptureScreenshot(Path.Combine(output,name+".png"));
        void CheckHpBars()
        {
            var player=(RectTransform)battle.View.transform.Find("Screen/PlayerFill");
            var enemy=(RectTransform)battle.View.transform.Find("Screen/Enemy/EnemyFill");
            Check(player!=null && enemy!=null,"both HP bars exist");
            var playerTrack=(RectTransform)battle.View.transform.Find("Screen/PlayerBar");
            var enemyTrack=(RectTransform)battle.View.transform.Find("Screen/Enemy/EnemyBar");
            Check(Mathf.Abs(player.rect.width-playerTrack.rect.width*battle.State.Player.Hp/battle.State.Player.MaxHp)<.001f &&
                Mathf.Abs(enemy.rect.width-enemyTrack.rect.width*battle.State.Enemy.Hp/battle.State.Enemy.MaxHp)<.001f,
                "HP bars match model immediately, without gradual drain");
        }
        void CheckHpBarShake()
        {
            var player=(RectTransform)battle.View.transform.Find("Screen/PlayerBar");
            var enemy=(RectTransform)battle.View.transform.Find("Screen/Enemy/EnemyBar");
            var playerFill=(RectTransform)battle.View.transform.Find("Screen/PlayerFill");
            var enemyFill=(RectTransform)battle.View.transform.Find("Screen/Enemy/EnemyFill");
            var playerHome=player.anchoredPosition;var enemyHome=enemy.anchoredPosition;
            var boardHome=battle.View.Board.anchoredPosition;
            var enemyPanel=(RectTransform)enemy.parent;var panelHome=enemyPanel.anchoredPosition;
            foreach(bool enemyAttack in new[]{false,true})
            {
                var result=new ActionResult{enemy=enemyAttack,appliedNormalDamage=10};
                battle.View.ShowNormalImpact(result);
                battle.View.AnimateAction(BattlePhase.NormalImpact,0,battle.PlayerCard,Vector2.zero,enemyAttack);
                var struck=enemyAttack?player:enemy;
                var home=enemyAttack?playerHome:enemyHome;
                Check(struck.anchoredPosition.x==home.x && struck.anchoredPosition.y>home.y,"struck bar moves straight up on arrival");
                Check((enemyAttack?enemy:player).anchoredPosition==(enemyAttack?enemyHome:playerHome),"other HP bar remains still");
                Check(playerFill.anchoredPosition==player.anchoredPosition && enemyFill.anchoredPosition==enemy.anchoredPosition,"HP fills and tracks move together");
                Check(battle.View.ScreenPosition==Vector2.zero && battle.View.Board.anchoredPosition==boardHome && enemyPanel.anchoredPosition==panelHome,"only HP bars move, not screen, board or enemy panel");
                battle.View.AdvanceHpShake(1f/24);
                Check(struck.anchoredPosition.x==home.x && struck.anchoredPosition.y<home.y,"struck bar crosses below its resting position");
                result.appliedSkillDamage=10;
                battle.View.ShowSkillImpact(result,battle.PlayerCard);
                Check(struck.anchoredPosition.y>home.y,"a second hit restarts the vertical shake");
                battle.View.AdvanceHpShake(.5f);
                Check(player.anchoredPosition==playerHome && enemy.anchoredPosition==enemyHome,"HP bars return exactly to their starting positions");
                result.appliedNormalDamage=0;battle.View.ShowNormalImpact(result);
                battle.View.AnimateAction(BattlePhase.NormalImpact,0,battle.PlayerCard,Vector2.zero,enemyAttack);
                Check(player.anchoredPosition==playerHome && enemy.anchoredPosition==enemyHome,"zero normal damage does not shake HP bars");
                result.appliedSkillDamage=0;battle.View.ShowSkillImpact(result,battle.PlayerCard);
                battle.View.AnimateAction(BattlePhase.Impact,0,battle.PlayerCard,Vector2.zero,enemyAttack);
                Check(player.anchoredPosition==playerHome && enemy.anchoredPosition==enemyHome,"support or zero skill damage does not shake HP bars");
            }
            battle.View.AnimateAction(BattlePhase.Ready,0,battle.PlayerCard,Vector2.zero,false);
            var sim=battle.Simulation;
            var trapper=Instantiate(battle.PlayerCard);
            trapper.actionSkill=ActionSkill.Trap;
            trapper.trapTargetElement=battle.EnemyCard.element;
            trapper.trapDamage=10;
            foreach(var cell in sim.Charges)cell.Active=false;
            Check(sim.Launch(Vector2.up*200,trapper),"trap fixture launches");
            for(int i=0;i<3000 && sim.Moving;i++)sim.Tick(.02f);
            Check(sim.Traps.Count==1,"trap placed at shot end");
            sim.Prepare(true,312);
            sim.Traps[0].Position=sim.Position;
            int before=battle.State.Enemy.Hp;
            Check(sim.Launch(Vector2.down*200,battle.EnemyCard),"opposing ball launches onto trap");
            sim.Tick(.001f);
            Check(battle.State.Enemy.Hp<before && enemy.anchoredPosition.y>enemyHome.y &&
                enemy.anchoredPosition.x==enemyHome.x && player.anchoredPosition==playerHome,"trap HP loss shakes only the target vertically");
            Destroy(trapper);
            battle.Restart();
            Check(enemy.anchoredPosition==enemyHome,"retry clears a trap shake");
        }
        void CheckImpactReadout(int damage,int guarded=0)
        {
            var panel=battle.View.transform.Find("Screen/Impact readout");
            Check(panel!=null && panel.gameObject.activeInHierarchy,"impact readout is visible");
            var texts=panel.GetComponentsInChildren<TMP_Text>();
            var digits=texts.SingleOrDefault(text=>text.text==damage.ToString("N0"));
            Check(texts.Any(text=>text.text=="DAMAGE") && digits!=null,"impact readout shows the applied damage");
            CheckDamageTint(digits,damage);
            var guardCaption=texts.SingleOrDefault(text=>text.text.Contains("ガード"));
            Check(guarded>0 ? guardCaption!=null && guardCaption.text.Contains(guarded.ToString("N0")) : guardCaption==null,
                "impact identifies only damage prevented by guard");
        }
        void CheckDamageTint(TMP_Text digits,int damage)
        {
            digits.ForceMeshUpdate();
            var info=digits.textInfo;
            var colors=new List<Color32>();
            for(int i=0;i<info.characterCount;i++)
            {
                var glyph=info.characterInfo[i];
                if(!glyph.isVisible)continue;
                var meshColors=info.meshInfo[glyph.materialReferenceIndex].colors32;
                for(int corner=0;corner<4;corner++)colors.Add(meshColors[glyph.vertexIndex+corner]);
            }
            Check(colors.Count>0 && colors.All(c=>c.a>0),"damage digits have visible vertices");
            Color32 expected=DamageTextTint.ForDamage(damage,battle.View.Feedback.DamageColorStep);
            float stroke=digits.fontMaterial.GetFloat(ShaderUtilities.ID_FaceDilate);
            Check(Mathf.Approximately(stroke,.4f*Mathf.InverseLerp(9000,12000,damage)),
                "damage stroke follows the dark-red transition for "+damage);
            Check(colors.All(c=>c.r==expected.r && c.g==expected.g && c.b==expected.b),
                "all visible digits use the expected single damage color for "+damage);
        }
        void CheckDamageLayout(RectTransform bank)
        {
            Canvas.ForceUpdateCanvases();
            var label=bank.GetComponentInChildren<TMP_Text>();label.ForceMeshUpdate();
            Check(!label.isTextOverflowing && label.textInfo.lineCount==1,"damage digits fit on one line");
            var burst=bank.GetComponentInChildren<DamageCounterBurst>();
            Check(burst!=null && !burst.raycastTarget,"comic burst renders behind the number without intercepting input");
            var mesh=burst.canvasRenderer.GetMesh();
            Check(mesh!=null && mesh.colors32.Length>0 &&
                mesh.colors32.Contains((Color32)Color.white) && mesh.colors32.Distinct().Count()==2,
                "rendered burst contains just its white fill and fixed ink outline");
            var corners=new Vector3[4];burst.rectTransform.GetWorldCorners(corners);
            foreach(var corner in corners)Check(corner.x>=0 && corner.x<=Screen.width && corner.y>=0 && corner.y<=Screen.height,"damage burst stays on screen at maximum size");
            var enemyPanel=(RectTransform)battle.View.transform.Find("Screen/Enemy");
            var enemyCorners=new Vector3[4];enemyPanel.GetWorldCorners(enemyCorners);
            Check(corners[1].y<enemyCorners[0].y,"growing damage UI stays clear of the enemy HP panel");
            var skill=(RectTransform)battle.View.transform.Find("Screen/EffectLevelViewport");
            var skillCorners=new Vector3[4];skill.GetWorldCorners(skillCorners);
            Check(corners[0].x>skillCorners[2].x,"growing damage UI stays to the right of the skill level");
        }
        void PrepareDurableCombatants()
        {
            // The presentation test needs both damage stages and a complete enemy turn,
            // even when increased special-ball rates would finish a real battle early.
            // Player cards already belong to the session loadout; enemy assets are shared.
            originalPlayerHp=tuning.playerDeck.Select(s=>s.baseHp).ToArray();
            foreach(var spirit in tuning.playerDeck)spirit.baseHp=50000;
            originalEnemyDeck=tuning.enemyDeck;
            durableEnemies=originalEnemyDeck.Select(s=>Instantiate(s)).ToArray();
            foreach(var spirit in durableEnemies)spirit.baseHp=50000;
            tuning.enemyDeck=durableEnemies;
        }
        void OnDisable()
        {
            // App disables the battle before disposing its loadout. Restore ownership first.
            if(tuning!=null)
            {
                if(originalEnemyDeck!=null)tuning.enemyDeck=originalEnemyDeck;
                if(originalPlayerHp!=null)
                    for(int i=0;i<originalPlayerHp.Length;i++)if(tuning.playerDeck[i]!=null)tuning.playerDeck[i].baseHp=originalPlayerHp[i];
            }
            if(durableEnemies!=null)foreach(var spirit in durableEnemies)if(spirit!=null)Destroy(spirit);
            durableEnemies=originalEnemyDeck=null;originalPlayerHp=null;
        }
        void CheckLevelTextLayout(TMP_Text[] texts)
        {
            Canvas.ForceUpdateCanvases();
            foreach(var text in texts)
            {
                text.ForceMeshUpdate();
                Check(!text.isTextOverflowing && text.textInfo.lineCount==1,
                    "skill level text fits one line: "+text.text);
            }
            var enemyPanel=battle.View.GetComponentsInChildren<RectTransform>().FirstOrDefault(rect=>rect.name=="Enemy");
            Check(enemyPanel!=null,"enemy status panel visible");
            foreach(var text in enemyPanel.GetComponentsInChildren<TMP_Text>())
            {
                text.ForceMeshUpdate();
                Check(!text.isTextOverflowing && (string.IsNullOrEmpty(text.text) || text.textInfo.lineCount==1),
                    "enemy text fits one line: "+text.text);
            }
        }

        void CheckStatusChip(string name,params string[] expected)
        {
            var chip=battle.View.GetComponentsInChildren<RectTransform>(true).Single(rect=>rect.name==name);
            if(expected.Length==0)
            {
                Check(!chip.gameObject.activeInHierarchy,"expired effect is hidden: "+name);
                return;
            }
            var label=chip.GetComponentInChildren<TMP_Text>();
            Check(label!=null && label.isActiveAndEnabled,"active effect is visible: "+name);
            label.ForceMeshUpdate();
            var visible=string.Concat(label.text.Where(c=>!char.IsWhiteSpace(c)));
            Check(expected.All(token=>visible.Contains(token)) && !label.isTextOverflowing,"readable effect and remaining actions: "+name+" / "+visible);
            var corners=new Vector3[4];
            chip.GetWorldCorners(corners);
            Check(corners.All(point=>point.x>=-.5f && point.x<=Screen.width+.5f && point.y>=-.5f && point.y<=Screen.height+.5f),
                "status chip fits the battle screen: "+name);
        }

        void CheckStatusLayout()
        {
            Canvas.ForceUpdateCanvases();
            CheckStatusChip("PlayerGuardEffect","固定","75","残2回");
            CheckStatusChip("EnemyGuardEffect","割合","50%","残3回");
            CheckStatusChip("PlayerAttackBoostEffect","攻撃","+25%","残2回");
            CheckStatusChip("PlayerSpeedBoostEffect","速度","+30%","残3回");
            CheckStatusChip("EnemyAttackBoostEffect","攻撃","+50%","残3回");
            CheckStatusChip("EnemySpeedBoostEffect","速度","+25%","残2回");
            CheckStatusChip("PlayerSpeedReductionEffect","速度","-20%","残1回");
            CheckStatusChip("EnemyAttackReductionEffect","攻撃","-10%","残1回");
        }
        IEnumerator CheckDeferredDefeat(bool enemy)
        {
            battle.View.HideOverlay();battle.Restart();
            battle.PlayerCard.actionSkill=ActionSkill.None;
            battle.PlayerCard.skill=Skill.Attack;battle.PlayerCard.skillPower=new[]{70f};
            foreach(var s in tuning.enemyDeck)s.actionSkill=ActionSkill.None;
            foreach(var c in battle.Simulation.Charges)c.Active=false;
            var target=enemy?battle.State.Player:battle.State.Enemy;
            target.Receive(target.MaxHp-1);
            long coinsBefore=battle.Progress.Coins;
            if(!enemy)PlaceContact(0,Vector2.up);
            Check(battle.Shoot(Vector2.up*200),"deferred defeat fixture launch");
            if(enemy)
            {
                float waitEnemy=Time.time+12;
                while(battle.Phase!=BattlePhase.EnemyShot && Time.time<waitEnemy)yield return null;
                Check(battle.Phase==BattlePhase.EnemyShot,"enemy turn fixture started");
                PlaceContact(0,battle.Simulation.Velocity.normalized);
            }
            float hitDeadline=Time.time+2;
            while(battle.Simulation.Collected==0 && Time.time<hitDeadline)yield return null;
            var shotPhase=enemy?BattlePhase.EnemyShot:BattlePhase.PlayerShot;
            Check(battle.Simulation.Collected>0 && target.Hp==1 && battle.Phase==shotPhase && battle.Simulation.Moving,"lethal accumulated damage leaves HP unchanged during the shot");
            Check(!battle.View.OverlayVisible && battle.State.ShotInProgress && !battle.State.Finished,"no result before damage arrival");
            CheckHpBars();
            string name=enemy?"10-player-zero":"09-enemy-zero";
            Capture(name+"-before-settlement");
            PlaceContact(1,battle.Simulation.Velocity.normalized);
            battle.TogglePause();Vector2 frozen=battle.Simulation.Position;
            yield return new WaitForSeconds(.2f);
            Check(battle.Phase==shotPhase && battle.Simulation.Position==frozen && target.Hp==1 && !battle.View.OverlayVisible,"pause does not apply accumulated damage");
            battle.TogglePause();
            var actual=new List<BattlePhase>();var previous=shotPhase;
            float deadline=Time.time+12;
            while(battle.Phase!=BattlePhase.Finished && Time.time<deadline)
            {
                Check(!battle.View.OverlayVisible && battle.Progress.Coins==coinsBefore,"no scene/result or reward before turn completion");
                Check(battle.Phase!=BattlePhase.Ready && battle.Phase!=BattlePhase.EnemyThinking,"no following side starts after defeat");
                if(battle.Phase==shotPhase || battle.Phase==BattlePhase.Charging || battle.Phase==BattlePhase.DamageFlight)
                    Check(target.Hp==1 && !battle.State.Finished,"HP remains unchanged through shot, zone and flight");
                else Check(target.Hp==0 && battle.State.Won==!enemy,"arrival settlement preserves the first defeat");
                CheckHpBars();
                if(battle.Phase!=previous)
                {
                    previous=battle.Phase;actual.Add(previous);
                    if(previous==BattlePhase.DamageFlight)Capture(name+"-before-arrival");
                    if(previous==BattlePhase.NormalImpact)
                    {
                        CheckImpactReadout(1);
                        Capture(name+"-settled-impact");
                    }
                    if(previous==BattlePhase.CutIn)Capture(name+"-cutin");
                    if(previous==BattlePhase.Impact)Capture(name+"-skill");
                }
                yield return null;
            }
            Check(actual.SequenceEqual(new[]{BattlePhase.Charging,BattlePhase.DamageFlight,BattlePhase.NormalImpact,BattlePhase.CutIn,BattlePhase.Impact}),"lethal shot completes zone, flight, impact, slide and skill in order");
            Check(battle.Phase==BattlePhase.Finished && battle.View.OverlayVisible,"result opens only after the skill presentation");
            Check(battle.LastAction.contacts>=2 && battle.View.Feedback.ContactCount>=2,"the full shot contributes to settlement");
            Check(battle.View.Feedback.DisplayedDamage==battle.LastAction.normalDamage,"lethal shot keeps the complete damage total");
            Check(!battle.State.ActionPending && !battle.State.ShotInProgress && battle.State.Won==!enemy,"turn fully resolved with original outcome");
            long coinsAfter=battle.Progress.Coins;
            yield return new WaitForSeconds(.2f);
            Check(battle.Progress.Coins==coinsAfter,"result reward granted once");
            Capture(name+"-result");yield return null;
            battle.View.HideOverlay();battle.Restart();
            Check(!battle.State.Finished && !battle.State.ShotInProgress,"retry clears deferred defeat");
        }
        void PlaceContact(int index,Vector2 direction)
        {
            var charge=battle.Simulation.Charges[index];
            charge.Active=true;charge.Special=SpecialCharge.None;
            charge.Position=battle.Simulation.Position+direction*5;
        }
        IEnumerator CheckFullyGuardedNormalHit()
        {
            battle.Restart();
            var actor=battle.PlayerCard;
            actor.skill=Skill.Attack;actor.skillPower=new[]{120f};actor.actionSkill=ActionSkill.None;
            foreach(var charge in battle.Simulation.Charges)charge.Active=false;
            PlaceContact(0,Vector2.up);
            var target=battle.State.Enemy;
            int hpBefore=target.Hp;
            int raw=BattleRules.ContactDamage(actor.Attack,1,actor.element,target.Element,tuning);
            const int skillReduction=20;
            target.SetGuard(raw+skillReduction,1,false);
            Check(battle.Shoot(Vector2.up*200),"fully guarded fixture launches");
            float deadline=Time.time+15;
            while(battle.Phase!=BattlePhase.NormalImpact && Time.time<deadline)
            {
                Check(target.Hp==hpBefore,"full block is not applied early");
                if(battle.Phase==BattlePhase.DamageFlight)
                    Check(battle.View.Feedback.DisplayedDamage==raw,"full block still sends the unreduced number");
                yield return null;
            }
            Check(battle.Phase==BattlePhase.NormalImpact && battle.LastAction.normalDamage==raw &&
                target.Hp==hpBefore && target.GuardTurns==1,"the complete normal hit is absorbed");
            CheckImpactReadout(0,raw);
            Capture("11-guard-full-block");
            while(battle.Phase!=BattlePhase.Impact && Time.time<deadline)yield return null;
            var action=battle.LastAction;
            Check(battle.Phase==BattlePhase.Impact && action.skillDamage>skillReduction &&
                hpBefore-target.Hp==action.skillDamage-skillReduction,"skill uses the rest of the fixed guard once");
            CheckImpactReadout(hpBefore-target.Hp,skillReduction);
            Check(target.GuardTurns==0,"fixed guard expires after the whole opposing action");
            CheckStatusChip("EnemyGuardEffect");
        }
        IEnumerator CheckLethalSkill()
        {
            battle.Restart();battle.PlayerCard.actionSkill=ActionSkill.None;
            battle.PlayerCard.skill=Skill.Attack;battle.PlayerCard.skillPower=new[]{70f};
            foreach(var c in battle.Simulation.Charges)c.Active=false;
            battle.State.Enemy.Receive(battle.State.Enemy.MaxHp-1);
            Check(battle.Shoot(Vector2.up*200),"lethal skill fixture launch");
            float deadline=Time.time+12;
            while(battle.State.Enemy.Hp>0 && Time.time<deadline)yield return null;
            Check(battle.State.Enemy.Hp==0 && battle.Phase==BattlePhase.Impact && !battle.View.OverlayVisible,"lethal skill starts its presentation before the result");
            yield return new WaitForSeconds(tuning.impactSeconds*.4f);
            Check(battle.Phase==BattlePhase.Impact && !battle.View.OverlayVisible,"skill presentation is not cut short");
            while(battle.Phase!=BattlePhase.Finished && Time.time<deadline)yield return null;
            Check(battle.Phase==BattlePhase.Finished && battle.State.Won,"lethal skill finishes at turn end");
            battle.View.HideOverlay();battle.Restart();
        }
        IEnumerator Run()
        {
            // Match the battle's 50 ms frame limit for phase deadlines and animation waits.
            // The smoke runner enforces a separate wall-clock timeout for a hung player.
            Time.maximumDeltaTime=Mathf.Min(Time.maximumDeltaTime,.05f);
            bool recordFrames=Environment.GetCommandLineArgs().Contains("--feedback-frames");
            yield return new WaitForSeconds(.8f);
            Screen.SetResolution(480,800,FullScreenMode.Windowed);yield return new WaitForSeconds(.3f);
            Screen.SetResolution(540,960,FullScreenMode.Windowed);yield return new WaitForSeconds(.3f);
            output=Path.GetFullPath(Path.Combine(Application.dataPath,"..","Smoke","Feedback"));
            Directory.CreateDirectory(output);
            if(recordFrames)Directory.CreateDirectory(Path.Combine(output,"Frames"));
            PrepareDurableCombatants();
            battle.View.HideOverlay();battle.Restart();
            // Isolate presentation so numeric feedback can be inspected at controlled values.
            battle.enabled=false;
            CheckHpBarShake();
            var feedback=battle.View.Feedback;
            feedback.BeginShot(false,Element.Fire);feedback.SetDamageCounterVisible(true);
            yield return new WaitForSeconds(.1f);
            Color yellow=feedback.DamageNumberColor,background=feedback.DamageCounterColor;
            var bankPosition=feedback.BankPosition;var bankRotation=feedback.BankRotation;
            var numberPosition=feedback.DamageNumberPosition;var restingScale=feedback.BankScale;
            Check(yellow.r>.7f && yellow.g>.7f && yellow.b>.5f,"damage digits start pale yellow");
            var bank=feedback.transform.Find("Damage counter");
            Check(bank!=null && bank.GetComponentsInChildren<TMP_Text>().Length==1,"counter contains damage number");
            Check(feedback.DisplayedDamage==0,"zero damage before first contact");
            int contact=0;
            foreach(int damage in new[]{32,33,34})
            {
                feedback.Contact(new Vector2(320,330),Element.Fire,true,++contact,0,damage);
                Check(feedback.DisplayedDamage==damage,"damage updates immediately, independently of hit count");
                Check(bank.GetComponentInChildren<TMP_Text>().text==damage.ToString(),"visible text is exact damage");
                Check(feedback.BankScale.x/restingScale.x>1.2f && feedback.DamageNumberScale==Vector3.one,
                    "burst and digits share the same contact pop");
                Check(Vector2.Distance(feedback.DamageNumberPosition,numberPosition)<.001f && feedback.BankPosition==bankPosition && feedback.BankRotation==bankRotation,"pop keeps all centers fixed");
                yield return new WaitForEndOfFrame();Capture("00-damage-"+damage+"-pop");yield return null;
                yield return new WaitForSeconds(.045f);
                Check(Vector2.Distance(feedback.DamageNumberPosition,numberPosition)>.001f && feedback.BankPosition==bankPosition,"only digits shake");
                feedback.SetPaused(true);var frozen=feedback.BankScale;var frozenPosition=feedback.DamageNumberPosition;
                yield return new WaitForSeconds(.2f);Check(feedback.BankScale==frozen && feedback.DamageNumberPosition==frozenPosition,"pause freezes burst and digits");
                feedback.SetPaused(false);yield return new WaitForSeconds(.3f);
                Check(feedback.DamageNumberScale==Vector3.one && feedback.BankScale==restingScale,"pop settles to same size");
                float centerError=Vector2.Distance(feedback.DamageNumberPosition,numberPosition);
                Debug.Log($"DAMAGE DIGIT REST error={centerError:R} UI units");
                Check(centerError<.001f,"digits return to center (within subpixel layout precision)");
                Check(feedback.DamageNumberColor.g<yellow.g && feedback.DamageCounterColor==background,"digits progress toward red; burst color stays fixed");
                Capture("00-damage-"+damage+"-settled");yield return null;
            }
            int[] damageSteps={0,499,500,999,1000,2499,2500,1000000,int.MaxValue};
            float[] scales={1,1,1.1f,1.1f,1.2f,1.4f,1.5f,1.5f,1.5f};
            for(int i=0;i<damageSteps.Length;i++)
            {
                feedback.BeginShot(false,Element.Fire);feedback.SetDamageCounterVisible(true);
                feedback.Contact(Vector2.zero,Element.Fire,false,1,0,damageSteps[i]);
                Check(Mathf.Abs(feedback.DamageSizeMultiplier-scales[i])<.0001f,"500 damage size boundary "+damageSteps[i]);
                Check(feedback.BankPosition==bankPosition && feedback.BankRotation==bankRotation,"growth keeps the burst center fixed");
                CheckDamageLayout((RectTransform)bank);
                yield return new WaitForSeconds(.25f);
                Check(Mathf.Abs(feedback.BankScale.x/restingScale.x-scales[i])<.0001f,"burst and digits settle at the shared damage tier");
                CheckDamageLayout((RectTransform)bank);
                Capture("00-size-"+damageSteps[i]);yield return null;
            }
            feedback.BeginShot(false,Element.Fire);feedback.SetDamageCounterVisible(true);
            for(int hits=4;hits<=128;hits++)feedback.Contact(Vector2.zero,Element.Fire,false,hits,0,hits*1000);
            Check(feedback.DisplayedDamage==128000,"rapid and refill contacts never lose accumulated damage");
            feedback.LockTotal(1234567);
            Check(feedback.DisplayedDamage==1234567 && bank.GetComponentInChildren<TMP_Text>().text==1234567.ToString("N0"),"locking shows the exact final damage");
            feedback.BeginShot(false,Element.Fire);
            feedback.SetDamageCounterVisible(true);
            Check(feedback.DamageColorStep==3000,"release damage colors are spaced 3000 apart");
            Color[] anchors={new Color32(255,247,166,255),new Color32(255,224,20,255),
                new Color32(255,125,10,255),new Color32(255,32,19,255),new Color32(163,16,35,255)};
            for(int tier=0;tier<anchors.Length;tier++)
            {
                int damage=tier*3000;
                feedback.Contact(Vector2.zero,Element.Fire,false,tier+1,0,damage);
                Check(feedback.DamageNumberColor==anchors[tier] && feedback.DamageCounterColor==background,"damage color at "+damage);
                CheckDamageTint(bank.GetComponentInChildren<TMP_Text>(),damage);
                yield return new WaitForSeconds(.25f);Capture("00-damage-color-"+damage);yield return null;
                if(tier+1<anchors.Length)
                {
                    feedback.LockTotal(damage+1500);
                    if(tier==3)
                    {
                        CheckDamageTint(bank.GetComponentInChildren<TMP_Text>(),10500);
                        yield return new WaitForSeconds(.25f);Capture("00-damage-color-10500");yield return null;
                    }
                    Check(feedback.DamageNumberColor==Color.Lerp(anchors[tier],anchors[tier+1],.5f),"smooth midpoint at "+(damage+1500));
                }
            }
            feedback.LockTotal(int.MaxValue);
            Check(feedback.DamageNumberColor==anchors[4],"high damage caps at dark red");
            var flying=feedback.transform.Find("Flying damage number").GetComponent<TMP_Text>();
            foreach(int amount in new[]{2999,3000,3001,5999,6000,6001,8999,9000,9001,11999,12000,12001,int.MaxValue,0,5064})
            {
                feedback.BeginShot(true,Element.Water);
                feedback.LockTotal(amount);
                feedback.AnimateDamageFlight(.75f,true);
                Check(flying.gameObject.activeInHierarchy && flying.text==amount.ToString("N0"),
                    "the flying digits show the locked damage for "+amount);
                CheckDamageTint(flying,amount);
            }
            yield return new WaitForSeconds(.8f);Capture("00-flight-5064");yield return null;
            feedback.BeginShot(true,Element.Water);
            Check(feedback.DisplayedDamage==0 && feedback.DamageNumberScale==Vector3.one && feedback.DamageNumberColor==yellow && feedback.BankScale==restingScale,"enemy shot resets damage, size, color and pulse");

            // Display a deterministic reference frame through the normal view and feedback APIs.
            var fixture=new ShotSimulation(tuning);
            foreach(var charge in fixture.Charges)charge.Active=false;
            fixture.Charges[0].Active=true;
            fixture.Charges[0].Element=battle.PlayerCard.element;
            fixture.Charges[0].Special=SpecialCharge.None;
            fixture.Charges[0].Position=fixture.Position+Vector2.up*5;
            Check(fixture.Launch(Vector2.up*200,battle.PlayerCard),"reference fixture launch");
            fixture.Tick(.001f);fixture.CancelShot();
            Check(fixture.Matched==1 && BattleRules.EffectLevel(fixture.Matched,tuning)==2,"reference fixture level two");
            for(int i=0;i<fixture.Charges.Length;i++)
            {
                var source=battle.Simulation.Charges[i];
                var target=fixture.Charges[i];
                target.Active=source.Active;target.Element=source.Element;
                target.Position=source.Position;target.Special=source.Special;
            }
            feedback.BeginShot(false,battle.PlayerCard.element);
            battle.State.Player.SetGuard(75,2,false);
            battle.State.Player.SetAttackBoost(1.25f,2);
            battle.State.Player.SetSpeedBoost(1.3f,3);
            battle.State.Player.SetSpeedReduction(.8f,1);
            battle.State.Enemy.SetGuard(.5f,3,true);
            battle.State.Enemy.SetAttackBoost(1.5f,3);
            battle.State.Enemy.SetSpeedBoost(1.25f,2);
            battle.State.Enemy.SetAttackReduction(.9f,1);
            battle.View.Refresh(fixture,battle.Deck,battle.State,tuning,battle.SelectedSlot,true,
                battle.PlayerCard,battle.EnemyCard,BattlePhase.PlayerShot,false,battle.Progress);
            feedback.Contact(fixture.Charges[0].Position,battle.PlayerCard.element,true,32,1,1000);
            yield return new WaitForSeconds(1.2f);
            Check(feedback.DisplayedDamage==1000,"reference frame shows 1000 damage from 32 hits");
            var levelPanel=battle.View.GetComponentsInChildren<RectTransform>().FirstOrDefault(rect=>rect.name=="EffectLevel");
            Check(levelPanel!=null,"left skill level panel visible");
            var levelTexts=levelPanel.GetComponentsInChildren<TMP_Text>();
            Check(levelTexts.Any(text=>text.text.EndsWith("あと2個")) && levelTexts.Any(text=>text.text=="ノーマルスキル") &&
                levelTexts.Any(text=>text.text=="LV2"),"left panel shows normal skill and LV2");
            CheckLevelTextLayout(levelTexts);
            feedback.Contact(fixture.Charges[0].Position,battle.PlayerCard.element,true,33,1,2500);
            yield return new WaitForSeconds(.25f);CheckDamageLayout((RectTransform)bank);
            CheckStatusLayout();
            Capture("00d-reference-2500-damage-lv2");yield return null;
            Screen.SetResolution(480,800,FullScreenMode.Windowed);
            yield return new WaitForSeconds(.3f);
            CheckLevelTextLayout(levelTexts);
            CheckDamageLayout((RectTransform)bank);
            CheckStatusLayout();
            Capture("00e-reference-480x800");yield return null;
            Screen.SetResolution(720,900,FullScreenMode.Windowed);
            yield return new WaitForSeconds(.3f);
            CheckLevelTextLayout(levelTexts);
            CheckDamageLayout((RectTransform)bank);
            CheckStatusLayout();
            Capture("00f-reference-720x900");yield return null;
            Screen.SetResolution(540,960,FullScreenMode.Windowed);
            yield return new WaitForSeconds(.3f);
            battle.enabled=true;battle.Restart();
            CheckStatusChip("PlayerGuardEffect");
            CheckStatusChip("EnemyGuardEffect");
            CheckStatusChip("PlayerAttackBoostEffect");
            CheckStatusChip("EnemySpeedBoostEffect");
            Check(!battle.View.Feedback.DamageCounterVisible,"damage bank hidden before shot");
            Check(FindObjectsByType<AudioSource>(FindObjectsSortMode.None).Length==0,"silent battle");
            // Session loadouts are cloned. This fixture does not edit the user's spirit assets.
            battle.PlayerCard.skill=Skill.Attack;battle.PlayerCard.skillPower=new[]{70f};
            // Keep one contact large enough to show both guard reduction and remaining HP damage.
            battle.PlayerCard.baseAttack=300;
            battle.EnemyCard.baseAttack=300;
            battle.State.Enemy.SetGuard(.25f,2,true);
            battle.State.Player.SetGuard(5,2,false);
            int enemyHp=battle.State.Enemy.Hp,playerHp=battle.State.Player.Hp;
            var playerHpBar=(RectTransform)battle.View.transform.Find("Screen/PlayerBar");
            var enemyHpBar=(RectTransform)battle.View.transform.Find("Screen/Enemy/EnemyBar");
            // Use the actual resting layout; RectTransform can round authored coordinates.
            var playerHpBarHome=playerHpBar.anchoredPosition;var enemyHpBarHome=enemyHpBar.anchoredPosition;
            Debug.Log($"HP BAR BASELINES player=({playerHpBarHome.x:R},{playerHpBarHome.y:R}) enemy=({enemyHpBarHome.x:R},{enemyHpBarHome.y:R})");
            Debug.Log("FEEDBACK BUILD: flight-arrival HP settlement, target HP bar shake only, damage UI 500 damage/+10% max1.5, contact damage factor="+tuning.contactAttackFactor+", damageColorStep="+feedback.DamageColorStep);
            Capture("01-ready");yield return null;
            PlaceContact(0,new Vector2(100,450).normalized);
            Check(battle.Shoot(new Vector2(100,450)),"launch");
            Check(battle.View.Feedback.DamageCounterVisible,"damage bank appears on shot");
            bool pausedOnce=false,pausedImpact=false,sawEffects=false;int shakenSides=0;
            int frame=0,contacts=0;float nextCapture=0,cutInAt=-1,flightAt=-1,deadline=Time.time+40;
            BattlePhase prior=battle.Phase;
            while(Time.time<deadline)
            {
                Check(battle.View.ScreenPosition==Vector2.zero,"screen remains stationary during shots and both damage stages");
                CheckHpBars();
                var phase=battle.Phase;bool captured=false;
                if(phase==BattlePhase.PlayerShot || phase==BattlePhase.EnemyShot || phase==BattlePhase.Charging || phase==BattlePhase.DamageFlight)
                {
                    bool enemy=battle.Simulation.EnemySide;
                    var target=enemy?battle.State.Player:battle.State.Enemy;
                    Check(target.Hp==(enemy?playerHp:enemyHp),"HP stays unchanged through shot, zone and damage flight");
                    Check(!battle.State.ActionPending && battle.State.ShotInProgress,"normal settlement waits for arrival");
                    Check(!battle.View.transform.Find("Screen/Impact readout").gameObject.activeInHierarchy,
                        "the post-guard result is hidden until HP settlement");
                    if(phase==BattlePhase.DamageFlight)
                    {
                        var actor=enemy?battle.EnemyCard:battle.PlayerCard;
                        var source=enemy?battle.State.Enemy:battle.State.Player;
                        int raw=BattleRules.ContactDamage(actor.Attack*source.AttackMultiplier,battle.Simulation.WeightedContacts,actor.element,target.Element,tuning);
                        Check(raw>target.MitigatedDamage(raw) && feedback.DisplayedDamage==raw &&
                            flying.gameObject.activeInHierarchy && flying.text==raw.ToString("N0"),
                            $"guarded flight raw={raw}, mitigated={target.MitigatedDamage(raw)}, displayed={feedback.DisplayedDamage}, flying={flying.text}, visible={flying.gameObject.activeInHierarchy}");
                    }
                }
                if(phase==BattlePhase.DamageFlight || phase==BattlePhase.NormalImpact || phase==BattlePhase.CutIn)
                {
                    Check(!feedback.DamageCounterVisible,"flight and impact replace the counter without overlapping damage numbers");
                    if(phase!=BattlePhase.DamageFlight)
                    {
                        int before=battle.Simulation.EnemySide?playerHp:enemyHp;
                        int now=battle.Simulation.EnemySide?battle.State.Player.Hp:battle.State.Enemy.Hp;
                        Check(before-now==battle.LastAction.appliedNormalDamage && battle.State.ActionPending,
                            "normal damage applies once at arrival and is not repeated during impact or slide");
                    }
                }
                if(phase==BattlePhase.DamageFlight)
                    Check(battle.View.Feedback.DamageVisualsVisible,"damage flight is visible");
                if(phase==BattlePhase.NormalImpact)
                {
                    CheckImpactReadout(battle.LastAction.appliedNormalDamage,battle.LastAction.normalDamage-battle.LastAction.normalAfterGuard);
                    bool enemy=battle.Simulation.EnemySide;
                    var bar=(RectTransform)battle.View.transform.Find(enemy?"Screen/PlayerBar":"Screen/Enemy/EnemyBar");
                    var home=enemy?playerHpBarHome:enemyHpBarHome;
                    if(bar.anchoredPosition!=home)shakenSides|=enemy?2:1;
                    if(!pausedImpact && battle.LastAction.appliedNormalDamage>0)
                    {
                        pausedImpact=true;battle.TogglePause();var frozenBar=bar.anchoredPosition;
                        int frozenHp=battle.State.Enemy.Hp;Capture("04a-hp-bar-shake-paused");
                        yield return new WaitForSeconds(.2f);
                        Check(bar.anchoredPosition==frozenBar && battle.State.Enemy.Hp==frozenHp,"pause freezes HP bar shake without repeated damage");
                        battle.TogglePause();
                    }
                }
                if(phase==BattlePhase.CutIn)
                {
                    Check(Vector2.Distance(playerHpBar.anchoredPosition,playerHpBarHome)<.001f && Vector2.Distance(enemyHpBar.anchoredPosition,enemyHpBarHome)<.001f,
                        $"both HP bars settle before character slide: player={playerHpBar.anchoredPosition} enemy={enemyHpBar.anchoredPosition}");
                }
                if(phase==BattlePhase.Impact)
                {
                    Check(!feedback.DamageCounterVisible,"skill readout stays clear of the accumulated damage counter");
                    var spirit=battle.Simulation.EnemySide?battle.EnemyCard:battle.PlayerCard;
                    if(spirit.skill==Skill.Attack || spirit.skill==Skill.PercentAttack)
                        CheckImpactReadout(battle.LastAction.appliedSkillDamage,battle.LastAction.skillDamage-battle.LastAction.skillAfterGuard);
                }
                if(battle.Simulation.Collected>contacts && phase==BattlePhase.PlayerShot)
                {
                    contacts=battle.Simulation.Collected;
                    Check(battle.View.Feedback.ContactCount==contacts,"contact count");
                    Check(battle.View.Feedback.DisplayedDamage==battle.View.Feedback.DamageTarget,"real shot displays cumulative damage immediately");
                    Check(battle.View.Feedback.DamageTarget==BattleRules.ContactDamage(battle.PlayerCard.Attack*battle.State.Player.AttackMultiplier,battle.Simulation.WeightedContacts,battle.PlayerCard.element,battle.State.Enemy.Element,tuning),"damage counter");
                    sawEffects|=battle.View.Feedback.ActiveBursts>0;
                    if(!pausedOnce)
                    {
                        pausedOnce=true;battle.TogglePause();float number=battle.View.Feedback.DisplayedDamage;
                        var position=battle.Simulation.Position;int bursts=battle.View.Feedback.ActiveBursts;
                        int frozenHp=battle.State.Enemy.Hp;
                        Capture("02-contact");captured=true;yield return new WaitForSeconds(.25f);
                        Check(battle.Simulation.Position==position && battle.View.Feedback.DisplayedDamage==number && battle.View.Feedback.ActiveBursts==bursts,"pause freezes effects");
                        Check(battle.State.Enemy.Hp==frozenHp,"pause does not settle the shot");
                        Check(battle.View.Feedback.DamageCounterVisible,"paused shot keeps damage bank");
                        battle.TogglePause();
                    }
                }
                if(phase!=prior)
                {
                    phases.Add(phase);prior=phase;Debug.Log($"FEEDBACK PHASE {phase} player={battle.State.Player.Hp} enemy={battle.State.Enemy.Hp} pending={battle.State.ActionPending}");
                    if(phase==BattlePhase.CutIn)Debug.Log($"HP BAR REST playerError={Vector2.Distance(playerHpBar.anchoredPosition,playerHpBarHome):R} enemyError={Vector2.Distance(enemyHpBar.anchoredPosition,enemyHpBarHome):R} UI units");
                    if(phase==BattlePhase.EnemyThinking)Check(!battle.View.Feedback.DamageCounterVisible,"enemy waiting hides damage bank");
                    if(phase==BattlePhase.EnemyShot)
                    {
                        PlaceContact(0,battle.Simulation.Velocity.normalized);
                        Check(battle.View.Feedback.DamageCounterVisible,"enemy shot shows damage bank");
                    }
                    if(phase==BattlePhase.NormalImpact || phase==BattlePhase.CutIn)
                    {
                        Check(battle.State.ActionPending,"pending normal action");
                        int before=battle.Simulation.EnemySide?playerHp:enemyHp;
                        int now=battle.Simulation.EnemySide?battle.State.Player.Hp:battle.State.Enemy.Hp;
                        Check(before-now==battle.LastAction.appliedNormalDamage,"normal-only HP loss before skill");
                    }
                    if(phase==BattlePhase.Impact)
                    {
                        Check(!battle.State.ActionPending,"skill completes action");
                        if(!battle.Simulation.EnemySide)Check(enemyHp-battle.State.Enemy.Hp==battle.LastAction.appliedDamage && battle.LastAction.appliedSkillDamage>0,"skill-only second HP loss");
                    }
                    if(!battle.Simulation.EnemySide)
                    {
                        if(phase==BattlePhase.DamageFlight)flightAt=Time.time;
                        if(phase==BattlePhase.Charging){Capture("03-total");captured=true;}
                        if(phase==BattlePhase.NormalImpact){Capture("04-normal");captured=true;}
                        if(phase==BattlePhase.CutIn)cutInAt=Time.time;
                        if(phase==BattlePhase.Impact){Capture("06-skill");captured=true;}
                    }
                }
                if(phase==BattlePhase.CutIn && cutInAt>=0 && Time.time-cutInAt>tuning.cutInSeconds*.6f)
                {Capture("05-cutin");captured=true;cutInAt=-1;}
                if(phase==BattlePhase.DamageFlight && flightAt>=0 && Time.time-flightAt>tuning.damageFlightSeconds*.5f)
                {Capture("03b-damage-flight");captured=true;flightAt=-1;}
                if(recordFrames && !captured && !battle.Simulation.EnemySide && Time.time>=nextCapture && phase!=BattlePhase.Ready)
                {nextCapture=Time.time+.05f;Capture("Frames/"+(frame++).ToString("D3"));}
                if(phase==BattlePhase.Ready && battle.State.Turn==2)break;
                yield return null;
            }
            var expected=new[]{BattlePhase.Charging,BattlePhase.DamageFlight,BattlePhase.NormalImpact,BattlePhase.CutIn,BattlePhase.Impact,BattlePhase.EnemyThinking,BattlePhase.EnemyShot,BattlePhase.Charging,BattlePhase.DamageFlight,BattlePhase.NormalImpact,BattlePhase.CutIn,BattlePhase.Impact,BattlePhase.Ready};
            Check(phases.Count==expected.Length,"phase count: "+string.Join(",",phases));
            for(int i=0;i<expected.Length;i++)Check(phases[i]==expected[i],"phase order "+i);
            Check(sawEffects && pausedOnce && battle.Simulation.ResetCount>=3,"effects, pause, action-end and optional all-clear refills");
            Check(pausedImpact && shakenSides==3,"target-only HP shake verified on both sides and while paused");
            Check(!battle.View.Feedback.DamageCounterVisible,"next turn hides damage bank");
            Capture("07-next-turn-hidden");
            yield return null;
            Check(battle.View.Feedback.ActiveBursts<=battle.View.Feedback.PoolCapacity,"bounded effect pool");
            battle.Restart();Check(battle.View.Feedback.DamageTarget==0 && battle.View.Feedback.ActiveBursts==0 && !battle.State.ActionPending,"restart cleanup");
            Check(!battle.View.Feedback.DamageCounterVisible,"retry hides damage bank");
            {
                float oldDeceleration=tuning.deceleration;
                float fastest=tuning.playerDeck.Concat(tuning.enemyDeck).Max(card=>card.Speed);
                tuning.deceleration=fastest*ShotSimulation.BoardSpeedMultiplier/1.5f;
                yield return CheckFullyGuardedNormalHit();
                yield return CheckDeferredDefeat(false);
                yield return CheckDeferredDefeat(true);
                yield return CheckLethalSkill();
                tuning.deceleration=oldDeceleration;
            }
            // Check effect objects/audio are released when the player exits during a shot.
            battle.Shoot(new Vector2(100,450));yield return new WaitForSeconds(.5f);
            var app=FindFirstObjectByType<PrototypeApp>();
            app.ReturnHome();
            // Destruction of this component cancels its coroutine; the app owns the final check.
            app.gameObject.AddComponent<FeedbackExitCheck>().Finish();
        }
    }
    public sealed class FeedbackExitCheck : MonoBehaviour
    {
        public void Finish()=>StartCoroutine(Check());
        IEnumerator Check()
        {
            yield return new WaitForSeconds(.4f);
            if(FindObjectsByType<BattleFeedback>(FindObjectsSortMode.None).Length!=0 || FindObjectsByType<AudioSource>(FindObjectsSortMode.None).Length!=0)
            {Debug.LogError("FEEDBACK SMOKE: home cleanup");Application.Quit(2);yield break;}
            Debug.Log("FEEDBACK SMOKE PASS: HP held through shot, zone and flight; applied once on damage arrival on both sides; short target-only HP bar shake, stationary screen/board/enemy panel, no shake for zero damage, exact bar reset and pause; white burst and damage digits pulse and grow together, 500 damage/+10% max1.5, 3 resolutions, zero HP waits for complete impact/slide/skill, no early result/reward or following turn, retry and cleanup.");
            Application.Quit(0);
        }
    }
}
