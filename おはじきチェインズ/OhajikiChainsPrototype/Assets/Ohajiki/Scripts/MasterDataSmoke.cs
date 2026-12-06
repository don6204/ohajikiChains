using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;

namespace Ohajiki
{
    public sealed class MasterDataSmoke : MonoBehaviour
    {
        PrototypeApp app;string output;
        public void Run(PrototypeApp owner){app=owner;StartCoroutine(Guard(Flow()));}
        static void Require(bool value,string message){if(!value)throw new InvalidOperationException(message);}
        IEnumerator Guard(IEnumerator flow)
        {
            var stack=new Stack<IEnumerator>();stack.Push(flow);
            while(stack.Count>0)
            {
                object next;
                try{if(!stack.Peek().MoveNext()){stack.Pop();continue;}next=stack.Peek().Current;if(next is IEnumerator child){stack.Push(child);continue;}}
                catch(Exception e){Debug.LogError("MASTER SMOKE FAIL: "+e);Application.Quit(29);yield break;}
                yield return next;
            }
        }
        IEnumerator Capture(string name,GameObject root)
        {
            yield return new WaitForEndOfFrame();Canvas.ForceUpdateCanvases();UiSmokeChecks.Validate(root);
            ScreenCapture.CaptureScreenshot(Path.Combine(output,name+".png"));yield return null;yield return new WaitForEndOfFrame();
        }
        static void Click(Transform root, string name)
        {
            var button = root.GetComponentsInChildren<UnityEngine.UI.Button>().Single(b => b.name == name && b.IsInteractable());
            ExecuteEvents.Execute(button.gameObject, new PointerEventData(EventSystem.current) { button = PointerEventData.InputButton.Left },
                ExecuteEvents.pointerClickHandler);
        }
        IEnumerator VerifyBattleMenu(QuestDefinition quest)
        {
            var battle = app.Battle;
            var view = battle.View;
            var name = view.transform.Find("Screen/BattleHeader/StageName").GetComponent<TMP_Text>();
            Require(name.text == quest.DisplayTitle, "stage name follows selected quest");
            var menu = view.transform.Find("Screen/BattleMenu");
            Require(!menu.gameObject.activeSelf && battle.Shoot(Vector2.up * 300), "battle starts with menu closed");
            Click(view.transform, "MenuButton");
            Require(menu.gameObject.activeSelf && battle.Paused, "menu pauses an active shot");
            Vector2 stopped = battle.Simulation.Position;
            yield return Capture("05-battle-menu", view.gameObject);
            Require(battle.Simulation.Position == stopped, "shot stays still in menu");
            Click(menu, "ResumeButton");
            yield return new WaitForSeconds(.12f);
            Require(!menu.gameObject.activeSelf && !battle.Paused && battle.Simulation.Position != stopped, "menu resumes the same shot");
            Click(view.transform, "MenuButton");
            Click(menu, "RetryButton");
            Require(app.Battle == null && app.Hub.HasModal && app.Hub.SelectedQuestId == quest.id, "retry opens quest confirmation");
            Click(app.Hub.transform, "Button_挑戦する");
            yield return new WaitForSeconds(.3f);
            Require(app.Battle != null && app.Battle.Phase == BattlePhase.Ready, "confirmed retry starts a fresh battle");
            Click(app.Battle.View.transform, "MenuButton");
            Click(app.Battle.View.transform, "ExitButton");
            yield return null;
            Require(app.Battle == null && app.Hub.Page == HubPage.QuestList, "retire returns to quest selection");
            Debug.Log("BATTLE MENU PASS: stage title, pause/resume shot, confirmed retry and retirement.");
        }
        static void VerifyLoginMissions(MasterGameData master)
        {
            var date = new DateTimeOffset(2026,11,26,12,0,0,TimeSpan.FromHours(9));
            var player = new PlayerSession(master.home,master.battle,()=>date);
            var first = player.VisibleMissions(1);
            Require(first.Count == 2 && first[0].CanClaim && !first[1].CanClaim,"first login unlocks seven-day goal");
            long medals = player.Progress.Coins;
            int gems = player.FreeGems;
            Require(player.ClaimMissions(1,first[0].Definition.id,out _) && player.Progress.Coins == medals+5000,"single login reward");
            for (int day=2;day<=50;day++)
            {
                date=date.AddDays(1);
                Require(player.LoginDays==day,"distinct login days");
            }
            var rows=player.VisibleMissions(1);
            Require(rows.Select(s=>s.Definition.target).SequenceEqual(new[]{1,7,30,50}) && rows.Count(s=>s.CanClaim)==3,"all login milestones");
            Require(player.ClaimMissions(1,null,out _) && player.Progress.Coins==medals+10000 &&
                player.FreeGems==gems+5000 && player.PaidGems==5000,"bulk reward uses correct wallets");
            var resumed=new PlayerSession(master.home,master.battle,()=>date);
            Require(resumed.RestoreSave(BinarySaveCodec.Decode(BinarySaveCodec.Encode(player.CaptureSave())),out _) &&
                resumed.VisibleMissions(1).All(s=>s.Claimed) && !resumed.ClaimMissions(1,null,out _),"saved missions cannot pay twice");
            Debug.Log("MISSION REWARDS PASS: four login milestones, single/bulk payout, free/paid wallets and persisted claims.");
        }

        IEnumerator VerifyRankUp(Transform page, int before, int after, bool skip)
        {
            var rank=page.Find("RankUp");
            var next=page.Find("Button_つぎへ").gameObject;
            Require(rank && !rank.gameObject.activeSelf, "reward presentation starts before rank-up");
            if(skip) Click(page,"SkipAnimation");
            float deadline=Time.realtimeSinceStartup+8;
            while(!rank.gameObject.activeSelf && Time.realtimeSinceStartup<deadline)
            {
                Require(!next.activeSelf,"next stays hidden while rewards appear");
                yield return null;
            }
            Require(rank.gameObject.activeSelf && !next.activeSelf,"rank-up precedes next");
            Require(page.Find("Rewards").GetComponentsInChildren<CanvasGroup>().All(group=>group.alpha==1),
                "all reward rows are revealed before rank-up");
            if(skip)
                Click(page,"SkipAnimation");
            else
            {
                var group=rank.GetComponent<CanvasGroup>();
                var newRank=rank.Find("Announcement/NewRank");
                var ring=newRank.Find("GoldRing").GetComponent<UnityEngine.UI.Image>();
                Vector3 startScale=newRank.localScale;
                bool scaled=false, captured=false;
                while(rank.gameObject.activeSelf && Time.realtimeSinceStartup<deadline)
                {
                    Require(!next.activeSelf,"next is hidden throughout rank animation");
                    scaled|=Vector3.Distance(newRank.localScale,startScale)>.01f;
                    if(!captured && group.alpha>=.99f && scaled && Mathf.Approximately(ring.fillAmount,1) &&
                        newRank.GetComponentInChildren<TMP_Text>().text==after.ToString())
                    {
                        Require(rank.GetComponentsInChildren<TMP_Text>().Any(t=>t.text==before.ToString()),
                            "rank announcement shows the pre-clear rank");
                        yield return Capture("06a-rank-up",page.gameObject);
                        captured=true;
                    }
                    yield return null;
                }
                Require(captured && scaled,"new rank visibly animates and reaches its announced value");
            }
            Require(!rank.gameObject.activeSelf && next.activeSelf,"finishing rank-up reveals next");
        }

        IEnumerator Flow()
        {
            output=Path.GetFullPath(Path.Combine(Application.dataPath,"..","SmokeMaster"));Directory.CreateDirectory(output);
            yield return new WaitForSeconds(.8f);Screen.SetResolution(480,800,FullScreenMode.Windowed);yield return new WaitForSeconds(.3f);
            Screen.SetResolution(540,960,FullScreenMode.Windowed);yield return new WaitForSeconds(.3f);
            var data=app.Master;Require(data!=null&&data.sourceHash.Length==64,"generated master is loaded");
            Debug.Log("MASTER SNAPSHOT: SHA256 "+data.sourceHash+" / specialChargeProbabilities="+
                string.Join(",",data.battle.specialChargeProbabilities.Select(p=>p.ToString("R",System.Globalization.CultureInfo.InvariantCulture))));
            Debug.Log("MASTER ATTACKS: "+string.Join(",",data.home.catalog.Select(s=>s.baseAttack))+" / contactAttackFactor="+
                data.battle.contactAttackFactor.ToString("R",System.Globalization.CultureInfo.InvariantCulture));
            Require(ReferenceEquals(app.Session.Config,data.home),"session uses imported catalog");
            VerifyLoginMissions(data);
            Require(data.home.catalog.Length==25&&data.home.quests.quests.Length==25&&data.npcs.Length==25,"master counts survive serialization");
            var added=data.home.catalog.Single(s=>s.masterId=="SP2000_0024");
            Require(added.catalogNumber==25 && added.displayName=="福天神" && added.IsValid && added.baseHp==950 &&
                added.baseAttack==113 && added.baseSpeed==76 && added.Power(5)==3000,"Fukutenjin's master values survive serialization");
            Require(data.home.catalog[0].Power(5)==3000&&data.home.catalog[8].Power(5)==1.7f,"new skill values survive build");
            Require(data.home.catalog.All(s=>s.portrait==null || s.portrait.texture!=null && s.portrait.rect.width>0 && s.portrait.rect.height>0),
                "registered spirit portraits have renderable textures");
            var byId=data.home.catalog.ToDictionary(s=>s.masterId);
            Require(data.npcs.SelectMany(n=>n.deck).All(s=>s.portrait==byId[s.masterId].portrait),
                "NPC and player spirits share their master's registered or blank portrait");
            Debug.Log("MASTER PORTRAITS: "+data.home.catalog.Count(s=>s.portrait!=null)+" / "+data.home.catalog.Length);
            Require(data.home.catalog[7].IsValid&&data.home.catalog[7].Power(5)==0,"null cleanse magnitude is usable");
            Require(data.battle.boardRows==8&&MasterConstants.GetInt("PlayerSession.initialOwnedCopies",99)==1,"constants loaded from bundle");
            yield return Capture("01-title",app.Title.gameObject);
            app.StartGame();yield return new WaitForSeconds(.3f);yield return Capture("02-home",app.Hub.gameObject);
            app.Hub.Navigate(HubPage.Spirits);
            var deck=app.Hub.transform.Find("HomeScreen/PageContent/SpiritDeckPreview");
            int spiritId=app.Session.DeckCopy()[0];
            // Exercise a grown spirit so a profile that accidentally uses Lv1 master values fails.
            app.Session.AwardBattleExperience(new[]{spiritId},(int)Math.Ceiling(
                app.Session.ExperienceToNextLevel(spiritId)/app.Session.Config.battleSpiritExperienceMultiplier));
            Require(app.Session.Level(spiritId)>1,"profile fixture has grown");
            Click(deck,"Spirit_"+spiritId);
            Require(app.Hub.Page==HubPage.SpiritProfile,"deck opens selected spirit profile");
            var profileLabels=app.Hub.GetComponentsInChildren<TMP_Text>();
            var currentLevel=app.Hub.transform.Find("HomeScreen/PageContent/CurrentLevel").GetComponentInChildren<TMP_Text>();
            Require(currentLevel.text=="Lv "+app.Session.Level(spiritId),"profile displays the selected spirit's owned level");
            Require(profileLabels.Any(t=>t.text==data.home.catalog[spiritId].displayName) &&
                profileLabels.Count(t=>t.text.StartsWith("Lv") && t.text.Contains("威力"))==5,"five skill levels for selected master spirit");
            Require(profileLabels.Any(t=>t.text==$"図鑑番号　{data.home.catalog[spiritId].catalogNumber:D4}") &&
                app.Hub.GetComponentsInChildren<UnityEngine.UI.Image>().Any(i=>i.name=="ElementMark" && i.sprite),
                "master profile displays its catalog number and attribute icon");
            var stats=app.Hub.transform.Find("HomeScreen/PageContent/CurrentStats");
            using(var loadout=new BattleLoadout(app.Session,data.battle))
            {
                var character=loadout.Tuning.playerDeck[0];
                Require(stats.Find("HP").GetComponent<TMP_Text>().text==character.Hp.ToString("N0") &&
                    stats.Find("攻撃力").GetComponent<TMP_Text>().text==character.Attack.ToString("N0") &&
                    stats.Find("移動速度").GetComponent<TMP_Text>().text==character.Speed.ToString("#,0.##"),
                    "profile values agree with leveled battle stats");
            }
            yield return Capture("02a-spirit-profile",app.Hub.gameObject);
            var profile=app.Hub.transform.Find("HomeScreen/PageContent");
            Click(app.Hub.transform,"Button_キャラ紹介");
            var intro=app.Hub.GetComponentsInChildren<TMP_Text>().Single(t=>t.name=="IntroductionText");
            Require(!stats.gameObject.activeInHierarchy && intro.text==data.home.catalog[spiritId].description &&
                !profile.Find("NormalSkill").gameObject.activeSelf && !profile.Find("ActionSkill").gameObject.activeSelf,
                "document replaces both skill panels with the selected spirit's master description");
            yield return Capture("02b-spirit-introduction",app.Hub.gameObject);
            Click(app.Hub.transform,"Button_キャラ紹介");
            Require(stats.gameObject.activeInHierarchy && profile.Find("NormalSkill").gameObject.activeSelf && profile.Find("ActionSkill").gameObject.activeSelf &&
                !intro.isActiveAndEnabled,"document toggles back to the skills");
            Click(app.Hub.transform,"Button_ProfileTap");
            Require(app.Hub.Page==HubPage.Spirits,"returns to spirit menu");
            app.Hub.Navigate(HubPage.Gacha);yield return new WaitForSeconds(.2f);yield return Capture("03-gacha",app.Hub.gameObject);
            Require(Math.Abs(GachaRules.Probability(data.home,data.home.banners[0],0)-1.0/24)<1e-9,"master weight distribution");
            Require(app.Session.GachaCost(0,1)==1&&app.Session.GachaCost(0,10)==50,"per-banner imported prices");
            const string questId="QUEST0000_0003_LV0";
            app.Hub.OpenQuest(questId);
            int energy=app.Session.Energy;
            Click(app.Hub.transform,"Button_出撃する");
            Require(app.Hub.HasModal && app.Battle==null && app.Session.Energy==energy,"entry waits for confirmation");
            yield return Capture("04a-stage-confirmation",app.Hub.gameObject);
            Click(app.Hub.transform.Find("HomeScreen/Confirmation"),"Button_戻る");
            Require(!app.Hub.HasModal && app.Hub.Page==HubPage.QuestDetail && app.Session.Energy==energy,"cancel keeps stage and energy");
            Click(app.Hub.transform,"Button_出撃する");
            Click(app.Hub.transform,"Button_挑戦する");
            Require(app.Battle!=null && app.Session.Energy==energy-data.home.quests.Find(questId).energyCost,"confirm charges once");
            yield return new WaitForSeconds(.4f);
            Require(app.Battle!=null&&app.Battle.EnemyCard.level==50,"NPC slot level50 enters battle");
            Require(app.GetComponents<AudioSource>().Length==0,"battle has no temporary audio sources");
            yield return Capture("04-battle",app.Battle.View.gameObject);
            yield return VerifyBattleMenu(data.home.quests.Find("QUEST0000_0003_LV0"));
            const string stageId="QUEST0000_0000_LV0";
            var stage=data.home.quests.Find(stageId);
            var progress=app.Session.Progress;
            for(int attempt=0;attempt<4;attempt++)
            {
                bool win=attempt<3, rankUp=attempt<2;
                if(rankUp)
                    progress.Award((int)(progress.Needed(data.battle)-progress.RankExperience)-1,0,data.battle);
                int rankBefore=progress.Rank, gems=app.Session.Gems;
                long coins=progress.Coins;
                app.EnterQuest(stageId);yield return null;yield return null;
                var run=app.Session.ActiveQuestRun;
                var battle=app.Battle;
                Require(battle.Shoot(Vector2.up*420),"result fixture launch");
                var loser=win?battle.State.Enemy:battle.State.Player;
                loser.Receive(loser.MaxHp);
                float deadline=Time.realtimeSinceStartup+55;
                while(battle.Phase!=BattlePhase.Finished && Time.realtimeSinceStartup<deadline)yield return null;
                var page=battle.View.transform.Find("Screen/Overlay/StageResult");
                Require(page && !page.Find("Button_つぎへ").gameObject.activeSelf,"next hidden during presentation");
                Require(page.Find("StageTitle").GetComponentInChildren<TMP_Text>().text==stage.DisplayTitle+" 結果","actual quest title");
                Require((progress.Rank>rankBefore)==rankUp,"actual award matches rank scenario");
                if(rankUp)
                    yield return VerifyRankUp(page,rankBefore,progress.Rank,attempt==1);
                else if(win)
                {
                    Require(!page.Find("RankUp"),"clear without rank gain has no announcement");
                    Click(page,"SkipAnimation");
                    Require(app.Battle==battle && page.Find("Button_つぎへ").gameObject.activeSelf,"one tap skips without leaving");
                }
                else
                {
                    Require(!page.Find("RankUp"),"defeat has no rank announcement");
                    yield return new WaitForSecondsRealtime(2);
                    Require(page.Find("Button_つぎへ").gameObject.activeSelf,"next appears after natural completion");
                }
                var labels=page.GetComponentsInChildren<TMP_Text>();
                Require(labels.Any(l=>l.text==(win?"勝利！":"敗北")) && labels.Any(l=>l.text==(win?stage.experience:0).ToString("N0")),"outcome and final EXP");
                Require(win?labels.Any(l=>l.text=="×500"):labels.Any(l=>l.text=="獲得した報酬はありません"),"earned reward or empty state");
                Require(progress.Coins==coins+(win?500:0) && app.Session.Gems==gems+(attempt==0?stage.firstClearGems:0),"actual rewards granted once");
                Require(app.Session.CompleteQuest(run,true,data.battle)==null,"no duplicate reward commit");
                if(attempt==0 || !win)yield return Capture(win?"06-stage-result":"07-stage-defeat",battle.View.gameObject);
                Click(page,"Button_つぎへ");yield return null;
                Require(app.Battle==null && app.Hub.Page==HubPage.QuestList,"next returns to stage selection");
            }
            Debug.Log("RESULT RANK PASS: natural animation, skipped rewards and rank-up, separate next tap, ordinary win and defeat.");
            Debug.Log("MASTER SMOKE PASS: imported snapshot, 25 spirits including Fukutenjin, 25 NPC decks and quests, null art/cleanse, skills, constants, weighted gachas/prices, NPC level50, rewards and idempotency.");
            Application.Quit(0);
        }
    }
}
