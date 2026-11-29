using System;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace Ohajiki
{
    public sealed partial class HubView
    {
        public QuestCategory SelectedCategory { get; private set; }
        public string SelectedQuestId { get; private set; }
        static readonly string[] StageLandscapes={"UI/HomeScreen/Courtyard","UI/SunnyRuins","UI/SpiritGrove"};
        public void OpenQuestCategory(QuestCategory category)
        { SelectedCategory=category;Navigate(HubPage.QuestList); }
        public void OpenQuest(string id)
        { SelectedQuestId=id;Navigate(HubPage.QuestDetail); }
        void QuestMenu()
        {
            var board = skin.Image(content, "QuestMenuBoard", Resources.Load<Sprite>("UI/QuestMenuAdventure"),
                -32, -30, 720, 1026, Color.white).rectTransform;
            QuestCategoryButton(board, QuestCategory.Main, new Rect(328, 354, 458, 594));
            QuestCategoryButton(board, QuestCategory.Showdown, new Rect(33, 389, 289, 430));
            QuestCategoryButton(board, QuestCategory.Challenge, new Rect(794, 389, 289, 430));
            QuestCategoryButton(board, QuestCategory.Materials, new Rect(33, 834, 289, 431));
            QuestCategoryButton(board, QuestCategory.Event, new Rect(328, 962, 458, 303));
            QuestCategoryButton(board, QuestCategory.Practice, new Rect(794, 834, 289, 431));

            var featured = session.Config.quests.quests.Where(q => q.banner != null && session.QuestAvailable(q.id, out _))
                .OrderByDescending(q => q.category == QuestCategory.Event || q.category == QuestCategory.Showdown)
                .FirstOrDefault();
            if (featured != null)
            {
                var banner = QuestMenuImage(board, "Button_QuestFeatured", featured.banner, new Rect(76, 83, 964, 217));
                banner.preserveAspect = true;
                ChromeButton(banner, () => OpenQuest(featured.id));
            }
        }

        // Card and banner bounds use the top-left of the 1117 x 1409 generated artwork.
        Image QuestMenuImage(RectTransform board, string name, Sprite sprite, Rect bounds)
        {
            var image = skin.Image(board, name, sprite, 0, 0, 0, 0, Color.white);
            var rect = image.rectTransform;
            rect.anchorMin = new Vector2(bounds.xMin / 1117f, 1 - bounds.yMax / 1409f);
            rect.anchorMax = new Vector2(bounds.xMax / 1117f, 1 - bounds.yMin / 1409f);
            rect.offsetMin = rect.offsetMax = Vector2.zero;
            return image;
        }

        void QuestCategoryButton(RectTransform board, QuestCategory category, Rect bounds)
        {
            var overlay = QuestMenuImage(board, "Button_QuestCategory_" + category, skin.FlatPlate, bounds);
            overlay.type = Image.Type.Sliced;
            var button = ChromeButton(overlay, () => OpenQuestCategory(category));
            var colors = button.colors;
            colors.normalColor = colors.selectedColor = Color.clear;
            colors.highlightedColor = new Color(1, 1, 1, .10f);
            colors.pressedColor = new Color(.23f, .12f, .05f, .22f);
            colors.disabledColor = new Color(.25f, .22f, .17f, .43f);
            button.colors = colors;
            button.interactable = session.Config.quests.quests.Any(q => q.category == category && session.QuestAvailable(q.id, out _));
        }
        void QuestList()
        {
            Heading(QuestCatalog.CategoryName(SelectedCategory));
            var list=ui.Scroll(content,0,130,656,716);
            var entries=session.Config.quests.quests.Where(q=>q.category==SelectedCategory).OrderBy(q=>q.order).ThenBy(q=>q.difficulty);
            foreach(var group in entries.GroupBy(q=>SelectedCategory==QuestCategory.Showdown?q.groupId:q.id))
            {
                var q=group.FirstOrDefault(v=>session.QuestAvailable(v.id,out _))??group.First();
                DrawQuestRow(list,q);
            }
            SpiritButton(content,"種類選択へ",168,40,320,68,()=>Navigate(HubPage.Quests));
        }

        void DrawQuestRow(RectTransform list,QuestDefinition quest)
        {
            const float height=176;
            bool available=session.QuestAvailable(quest.id,out string reason);
            bool cleared=session.IsCleared(quest.id);
            var row=ui.Row(list,height);
            var card=SpiritPlate(row,"Button_Quest_"+quest.id,4,1,640,height-2,
                available&&!cleared?SpiritMenuPlate.Face.Panel:SpiritMenuPlate.Face.Card);
            BindSpiritButton(card,()=>OpenQuest(quest.id),available);

            string title=quest.title;
            string number="";
            int space=title.IndexOfAny(new[]{' ','　'});
            if(space>0 && char.IsDigit(title[0]) && title.Substring(0,space).Contains("-"))
            {
                number=title.Substring(0,space);
                title=title.Substring(space+1).TrimStart();
            }
            var thumbnail=ui.Rect(card,"StageArt",14,15,128,144);
            thumbnail.gameObject.AddComponent<RectMask2D>();
            Color tint=available?Color.white:new Color(.72f,.72f,.68f);
            if(quest.banner)
            {
                float badgeHeight=number.Length>0?39:0;
                var art=skin.Image(thumbnail,"Stage banner",quest.banner,0,badgeHeight,128,144-badgeHeight,tint);
                art.preserveAspect=true;
            }
            else
            {
                int index=(Mathf.Max(1,quest.order)-1)%StageLandscapes.Length;
                var scene=Resources.Load<Sprite>(StageLandscapes[index]);
                if(scene)
                {
                    Vector2 size=scene.rect.size;
                    size*=Mathf.Max(128/size.x,144/size.y);
                    skin.Image(thumbnail,"Stage landscape",scene,(128-size.x)*.5f,(144-size.y)*.5f,size.x,size.y,tint);
                }
            }
            if(number.Length>0)
            {
                skin.Image(thumbnail,"Stage number band",null,0,0,128,39,new Color32(82,34,21,233));
                var stamp=SpiritText(thumbnail,number,2,1,124,37,27);
                stamp.color=Color.white;
            }
            SpiritText(card,title,158,110,460,53,32,false);
            bool grouped=quest.category==QuestCategory.Showdown;
            string status=grouped?"易・普通・難　/　スピリター獲得":
                $"エネルギー {quest.energyCost}　　EXP {quest.experience}"+(!quest.useMasterRewards?$"　メダル {quest.medals}":"");
            if(!grouped)ChromeArt(card,"Energy",158,75,21,27);
            var info=SpiritText(card,status,grouped?158:183,71,grouped?460:435,35,21,false);
            info.color=HubWidgets.Muted;
            skin.Image(card,"Divider",null,158,65,458,1,new Color32(191,166,117,255));
            if(cleared)
            {
                var clear=SpiritText(card,"CLEAR",158,14,92,39,18,false);
                clear.color=new Color32(62,104,48,255);
            }
            if(available && !cleared)
            {
                var call=SpiritPlate(card,"Challenge",424,10,190,47,SpiritMenuPlate.Face.Button);
                SpiritText(call,"挑戦する　›",3,2,184,44,23);
            }
            else
            {
                var action=SpiritText(card,available?"もう一度挑戦　›":reason,cleared?253:158,9,cleared?364:459,49,22,false);
                action.alignment=TMPro.TextAlignmentOptions.MidlineRight;
                action.color=available?new Color32(111,34,28,255):HubWidgets.Muted;
            }
        }
        void QuestDetail()
        {
            var q=session.Config.quests.Find(SelectedQuestId);
            if(q==null){Navigate(HubPage.Quests);return;}
            Heading(q.title,QuestCatalog.CategoryName(q.category)+(session.IsCleared(q.id)?"　/　CLEAR":""));
            if(q.category==QuestCategory.Showdown)
            {
                int i=0;
                foreach(var variant in session.Config.quests.quests.Where(x=>x.groupId==q.groupId&&x.category==QuestCategory.Showdown).OrderBy(x=>x.difficulty))
                {
                    string id=variant.id;
                    ui.Button(content,variant.DifficultyLabel+(session.IsCleared(id)?"　済":""),i++*222,735,210,65,()=>OpenQuest(id),true,
                        q.id==id?HubWidgets.Accent:HubWidgets.PanelColor);
                }
            }
            else if(!string.IsNullOrWhiteSpace(q.description))
            {
                var description=SpiritPanel(content,"StageDescription",12,713,632,84,true);
                SpiritText(description,q.description,15,5,602,74,22,false);
            }
            var card=SpiritPanel(content,"Quest summary",12,265,632,430);
            string enemyLevels=q.preserveEnemyLevels&&q.enemyDeck!=null&&q.enemyDeck.Length>0?
                (q.enemyDeck.Min(s=>s.level)==q.enemyDeck.Max(s=>s.level)?q.enemyDeck[0].level.ToString():
                    q.enemyDeck.Min(s=>s.level)+"〜"+q.enemyDeck.Max(s=>s.level)):q.enemyLevel.ToString();
            SpiritText(card,$"{q.DifficultyLabel}　敵の主属性：{elementNames[(int)q.enemyElement]}　Lv{enemyLevels}".TrimStart(),22,355,q.enemyPortrait!=null?500:588,50,25,false);
            if(q.useEnemyPortrait)ui.Portrait(card,q.enemyPortrait,526,350,66,66);
            ChromeArt(card,"Energy",25,312,23,30);
            SpiritText(card,$"消費エネルギー {q.energyCost}　（現在 {session.Energy}/{session.MaximumEnergy}）",53,299,557,48,23,false);
            skin.Image(card,"Divider",null,24,293,584,1,new Color32(191,166,117,255));
            string reward=$"クリア報酬\nEXP {q.experience}　メダル {q.medals:N0}";
            if(q.materialCount>0)reward+=$"\n{elementNames[q.materialType]}パワー ×{q.materialCount}";
            if(q.eventPoints>0)reward+=$"\nイベントポイント {q.eventPoints}";
            if(q.gems>0 || q.shiningStones>0)reward+=$"\n宝石 {q.gems} / 輝く石 {q.shiningStones}";
            if(q.firstClearGems>0)reward+=$"\n初回：宝石 {q.firstClearGems}"+(session.IsCleared(q.id)?"（獲得済み）":"");
            if(q.rewardSpiritIndex>=0)reward+=$"\n{session.Config.catalog[q.rewardSpiritIndex].displayName}　{q.spiritDropChance*100:0}%"+
                (q.firstClearSpirit?" / 初回確定":"");
            if(q.useMasterRewards)
            {
                reward=$"クリア報酬\nEXP {q.experience}";
                foreach(var entry in q.masterRewards)
                {
                    string name=entry.spiritIndex>=0?session.Config.catalog[entry.spiritIndex].displayName:PlayerSession.QuestRewardName(entry.itemKind);
                    string count=entry.min==entry.max?entry.min.ToString():entry.min+"〜"+entry.max;
                    reward+=$"\n{name} ×{count}"+(entry.probability<1?$"　{entry.probability*100:0.#}%":"");
                }
                if(q.firstClearGems>0)reward+=$"\n初回：宝石 {q.firstClearGems}"+(session.IsCleared(q.id)?"（獲得済み）":"");
                if(q.firstClearSpirit)reward+="\n初回スピリター1体確定（重複なし）";
            }
            if(q.IsPractice)reward+="\nクリア条件：敵HPが0になった後にリタイア";
            var rewardList=ui.Scroll(card,20,13,592,270);
            var rewardRow=ui.Row(rewardList,0);
            var rewardLabel=ui.Label(rewardRow,reward,3,0,576,270,22);
            float rewardHeight=Mathf.Max(256,rewardLabel.GetPreferredValues(reward,576,Mathf.Infinity).y+12);
            rewardRow.GetComponent<LayoutElement>().preferredHeight=rewardHeight;
            rewardLabel.rectTransform.sizeDelta=new Vector2(576,rewardHeight);
            var deckInfo=SpiritPanel(content,"Departure deck",32,141,592,102,true);
            SpiritText(deckInfo,$"マイデッキ {session.ActiveDeck+1}　HP {session.DeckHp:N0}",12,2,568,98,25);
            bool open=session.QuestAvailable(q.id,out string reason);
            SpiritButton(content,"戻る",12,38,188,76,()=>OpenQuestCategory(q.category));
            SpiritButton(content,"出撃する",213,38,431,76,()=>RequestQuest(q.id),open,29);
            if(!open)SpiritText(content,reason,12,0,632,42,20);
        }
        public void RequestQuest(string id)
        {
            if(!session.QuestAvailable(id,out string reason)){Render();Message(reason);return;}
            var q=session.Config.quests.Find(id);
            if(q.energyCost>session.MaximumEnergy){Message("ランクを上げて最大エネルギーを増やしてください。");return;}
            if(session.Energy<q.energyCost){RequestEnergyRefill(()=>RequestQuest(id));return;}
            ConfirmStageChallenge(q.DisplayTitle,q.energyCost,()=>QuestRequested?.Invoke(id));
        }
        internal void RequestStandardBattle()
        {
            int cost=session.Config.battleEnergyCost;
            if(session.Energy<cost){RequestEnergyRefill(RequestStandardBattle);return;}
            ConfirmStageChallenge("スピリットバトル",cost,()=>BattleRequested?.Invoke());
        }
        void ConfirmStageChallenge(string title,int cost,Action start)
        {
            string body=$"{title}\nマイデッキ {session.ActiveDeck+1}　HP {session.DeckHp:N0}\n消費エネルギー {cost}　（{session.Energy} → {session.Energy-cost}）";
            Confirm("このステージに挑戦しますか？",body,start,acceptLabel:"挑戦する");
        }
        public void RequestEnergyRefill(Action after=null)
        {
            if(session.Energy>=session.MaximumEnergy){Message("エネルギーは満タンです。");return;}
            Confirm("エネルギーを回復しますか？",$"宝石 {session.Config.energyRefillGems}個で {session.MaximumEnergy} まで回復\n所持宝石 {session.Gems}個",()=>{
                if(!session.TryRefillEnergy(out string reason)){Render();Message(reason);return;}
                Render();Message("エネルギーが回復しました。");after?.Invoke();
            });
        }
    }
}
