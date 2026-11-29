using System;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;

namespace Ohajiki
{
    public enum HubPage { Home, Spirits, Deck, UpgradeList, UpgradeDetail, Materials, Gacha, Banner, Shop, Settings, Quests, QuestList, QuestDetail, Evolution, SpiritProfile, GachaResult, Missions, Versus }
    public sealed partial class HubView : MonoBehaviour
    {
        public event Action BattleRequested;
        public event Action<string> QuestRequested;
        public event Action TitleRequested;
        public event Action ResetRequested;
        public HubPage Page { get; private set; }
        public bool HasModal => modal != null;
        internal bool HasFullScreenModal { get; private set; }
        public string LastMessage { get; private set; }
        PlayerSession session;
        BattleTuning battleTuning;
        HubWidgets ui;
        SpiritUiSkin skin;
        Canvas canvas;
        CanvasGroup interaction;
        Action modalCancelled;
        float calendarTimer;
        RectTransform screen,content,modal;

        UnityEngine.UI.Button[] navigation;
        List<int> draft;
        int elementFilter=-1,rarityFilter,sort,selectedSpirit,selectedMaterial,quantity=1,selectedBanner;
        int lastWidth,lastHeight;
        readonly string[] elementNames={"火","水","木","全"};
        public void Initialize(PlayerSession player,BattleTuning tuning,TMP_FontAsset font)
        {
            session=player; battleTuning=tuning;
            skin=gameObject.AddComponent<SpiritUiSkin>();skin.Initialize();ui=new HubWidgets(font,skin,spiritMenu:true);
            canvas=gameObject.AddComponent<Canvas>(); canvas.renderMode=RenderMode.ScreenSpaceOverlay;
            gameObject.AddComponent<UnityEngine.UI.GraphicRaycaster>();
            var events=new GameObject("HubEventSystem",typeof(EventSystem),typeof(InputSystemUIInputModule));
            events.transform.SetParent(transform);
            events.GetComponent<InputSystemUIInputModule>().inputOverride=events.AddComponent<ProfileImeInput>();
            screen=ui.Panel(transform,"HomeScreen",0,0,720,1280,Color.white);
            screen.gameObject.AddComponent<UnityEngine.UI.RectMask2D>();
            interaction=screen.gameObject.AddComponent<CanvasGroup>();
            screen.anchorMin=screen.anchorMax=screen.pivot=new Vector2(.5f,.5f); screen.anchoredPosition=Vector2.zero;
            content=ui.Rect(screen,"PageContent",32,174,656,940);

            CreateNavigation();
            Navigate(HubPage.Home); Resize();
            if(!session.HasPlayerName)EditProfileText(true,true);
        }
        void Update()
        {
            Resize();calendarTimer-=Time.unscaledDeltaTime;
            UpdateFeatured();
            if(calendarTimer<=0)
            {
                calendarTimer=1;
                bool calendarChanged=session.Shop!=null && session.Shop.RefreshCalendar();
                bool missionAccessChanged=Page==HubPage.Missions && displayedMissionPass!=HasMissionPass;
                if(!HasModal && (calendarChanged || missionAccessChanged))Render();
                if(!HasModal && Page==HubPage.Home && session.HasPlayerName)ShowAvailableLoginBonus();
            }
        }
        void RefreshNavigation()
        {
            bool showNavigation=!SpiritDetailPage && !HasFullScreenModal;
            if(footerChrome.gameObject.activeSelf!=showNavigation)footerChrome.gameObject.SetActive(showNavigation);
        }
        void Resize()
        {
            if(lastWidth==Screen.width && lastHeight==Screen.height)return;
            lastWidth=Screen.width; lastHeight=Screen.height;
            canvas.scaleFactor=Mathf.Min(Screen.width/720f,Screen.height/1280f);
        }
        public void Navigate(HubPage destination)
        {
            if(!session.HasPlayerName && HasModal)return;
            if(GachaMovie!=null)return;
            if(Page==HubPage.Deck && draft!=null && !draft.SequenceEqual(session.DeckCopy()) && destination!=HubPage.Deck)
            {
                Confirm("編集中の変更を破棄しますか？","確定していない編成は保存されません。",()=>{draft=null; Open(destination);}); return;
            }
            Open(destination);
        }
        void Open(HubPage destination)
        {
            CloseModal();
            if(Page==HubPage.Spirits && (destination==HubPage.UpgradeList || destination==HubPage.Evolution))
                ResetGrowthSelection();
            if(destination==HubPage.GachaResult && gachaResult==null)destination=HubPage.Gacha;
            if(destination!=HubPage.GachaResult && !(Page==HubPage.GachaResult && destination==HubPage.SpiritProfile))
                gachaResult=null;
            if(destination==HubPage.Missions && Page!=destination)missionTab=NormalMissionTab;
            Page=destination;
            if(Page==HubPage.Deck) { draft=session.DeckCopy().ToList(); elementFilter=-1; rarityFilter=0; sort=0; deckScrollPosition=1f; }
            Render();
        }
        public void Refresh() => Render();
        public void Message(string value)
        {
            LastMessage=value;
            if(!string.IsNullOrEmpty(value))ShowInformation("お知らせ",value);
        }
        void Clear(Transform parent)
        {
            foreach(Transform child in parent) { child.gameObject.SetActive(false); Destroy(child.gameObject); }
        }
        void Render()
        {
            if(GachaMovie!=null)return;
            Clear(content); CloseModal();
            bool spiritPage=ConfigureSpiritLayout();
            if(!spiritPage && Page!=HubPage.Home && Page!=HubPage.Quests)
            {
                bool courtyard=Page==HubPage.Shop || Page==HubPage.Gacha || Page==HubPage.GachaResult || Page==HubPage.Banner;
                var art=Resources.Load<Sprite>(courtyard?"UI/HomeScreen/Courtyard":"UI/SpiritGrove");
                if(Page==HubPage.Banner)
                    PageBackdrop(art,"AdventureScenery",-content.anchoredPosition.x,-content.anchoredPosition.y,screen.rect.width,screen.rect.height);
                else
                    PageBackdrop(art,"AdventureScenery",-32,-31,720,1027);
            }
            session.Shop?.RefreshCalendar();
            LastMessage="";
            switch(Page)
            {
                case HubPage.Missions: Missions(); break;
                case HubPage.Versus: VersusMenu(); break;
                case HubPage.Home: Home(); break;
                case HubPage.Spirits: Spirits(); break;
                case HubPage.SpiritProfile: SpiritProfile(); break;
                case HubPage.Deck: EditDeck(); break;
                case HubPage.UpgradeList: UpgradeList(); break;
                case HubPage.UpgradeDetail: UpgradeDetail(); break;
                case HubPage.Materials: Materials(); break;
                case HubPage.Evolution: Evolution(); break;
                case HubPage.Gacha: Gacha(); break;
                case HubPage.GachaResult: BuildGachaResult(); break;
                case HubPage.Banner: BannerDetail(); break;
                case HubPage.Shop: ShopPage(); break;
                case HubPage.Settings: SettingsPage(); break;
                case HubPage.Quests: QuestMenu(); break;
                case HubPage.QuestList: QuestList(); break;
                case HubPage.QuestDetail: QuestDetail(); break;
            }
        }
        void Heading(string title,string subtitle=null)
        {
            var plaque=SpiritPanel(content,"PageTitle",56,862,544,89);
            SpiritText(plaque,title,12,5,520,79,39).fontStyle=FontStyles.Bold;
            if(string.IsNullOrEmpty(subtitle))return;
            var caption=SpiritPanel(content,"PageSubtitle",28,813,600,44,true);
            SpiritText(caption,subtitle,10,2,580,40,21);
        }
        void Spirits()
        {
            var deck = SpiritPanel(content,"SpiritDeckPreview",132,457,456,484);
            SpiritText(deck,"現在のデッキ",58,412,340,68,34).fontStyle = FontStyles.Bold;
            SpiritText(deck,$"{session.ActiveDeck+1} / {session.Config.deckSlots}",370,426,65,35,16);
            FillDeckSlots(deck,session.DeckCopy(),18,401,98,116,9,OpenSpiritProfile);
            SpiritMenuArtButton("＜","Previous",36,618,93,104,()=>CycleDisplayedDeck(-1));
            SpiritMenuArtButton("＞","Next",589,618,93,104,()=>CycleDisplayedDeck(1));

            SpiritMenuArtButton("デッキ編成　→","Deck",49,313,612,119,()=>Navigate(HubPage.Deck));
            SpiritMenuArtButton("スピリター強化　→","Enhance",47,184,305,114,()=>Navigate(HubPage.UpgradeList));
            SpiritMenuArtButton("スピリター進化","Evolve",359,184,310,115,()=>Navigate(HubPage.Evolution));
            SpiritMenuArtButton("売却","Sell",47,53,305,120,()=>Message("売却は現在利用できません。"));
            SpiritMenuArtButton("図鑑","Catalog",359,53,310,120,ShowCatalog);
        }

        void CycleDisplayedDeck(int offset)
        {
            session.SwitchDeck(offset);
            Render();
        }

        void SpiritMenuArtButton(string label,string spriteName,float x,float y,float w,float h,Action action)
        {
            var sprite = Resources.Load<Sprite>("UI/SpiritMenu/"+spriteName);
            if(sprite==null)
            {
                SpiritButton(content,label,x,y,w,h,action);
                return;
            }
            var image = skin.Image(content,"Button_"+label,sprite,x,y,w,h,Color.white);
            ChromeButton(image,action);
        }
        void Gacha()
        {
            Heading("ガチャ");
            var list=ui.Scroll(content,0,15,656,790);
            for(int i=0;i<session.Config.banners.Length;i++)
            {
                int index=i;var banner=session.Config.banners[i];var spirit=session.Config.catalog[banner.featuredIndex];
                var row=ui.Row(list,208);
                var card=SpiritPanel(row,"Button_Banner_"+index,8,1,632,202);
                BindSpiritButton(card,()=>{selectedBanner=index;Open(HubPage.Banner);},true);
                var art=string.IsNullOrEmpty(banner.masterId)?spirit.portrait:banner.bannerTexture;
                if(!art)art=Resources.Load<Sprite>("UI/HomeScreen/Gacha");
                ui.Portrait(card,art,22,24,142,154);
                SpiritText(card,banner.title,184,123,420,58,33,false).fontStyle=FontStyles.Bold;
                SpiritText(card,banner.description,184,65,420,55,19,false);
                SpiritText(card,session.BannerOpen(i)?"詳細を見る　›":"開催期間外",184,18,420,44,21,false).color=new Color32(115,23,34,255);
            }

        }
        void BannerDetail()
        {
            BuildBannerDetail();
        }
        void ShowRates()
        {
            OpenModal("TrialRates",new Color(.025f,.07f,.1f,1));
            ui.Label(modal,"排出率・排出内容",48,1063,624,68,32,null,true);
            var list=ui.Scroll(modal,48,240,624,803);var banner=session.Config.banners[selectedBanner];var pool=banner.pool;
            if(GachaRules.UsesRarity(banner))for(int star=5;star>=1;star--)
            {var row=ui.Row(list,52);ui.Label(row,$"★{star}　{banner.rarityWeights[star-1]}%",8,0,600,52,26,HubWidgets.Ink);}
            foreach(var group in pool.GroupBy(e=>e.spiritIndex).Where(g=>GachaRules.Probability(session.Config,banner,g.Key)>0)
                .OrderByDescending(g=>session.Config.catalog[g.Key].rarity))
            {
                var row=ui.Row(list,65);
                ui.Label(row,$"{session.Config.catalog[group.Key].displayName}　{GachaRules.Probability(session.Config,banner,group.Key)*100:0.##}%",8,0,600,65,22);
            }
            ui.Button(modal,"閉じる",160,125,400,72,CloseModal);
        }
        void Confirm(string title,string body,Action yes,bool fullScreen=false,string acceptLabel="決定",string cancelLabel="戻る")
        {
            OpenModal("Confirmation",new Color(0,0,0,.82f),fullScreen);
            bool handled=false;
            void Accept()
            {
                if(handled)return;
                handled=true;
                DismissModal(false);
                yes();
            }
            if(SpiritDetailPage)
            {
                var dialog=SpiritPanel(modal,"Dialog",56,458,608,364);
                SpiritText(dialog,title,22,240,564,82,31);
                SpiritText(dialog,body,26,126,556,98,23);
                SpiritButton(dialog,"決定",30,30,262,76,Accept);
                SpiritButton(dialog,"戻る",316,30,262,76,CloseModal);
                return;
            }
            var box=SpiritPanel(modal,"Dialog",48,412,624,400);
            ui.Label(box,title,28,278,568,78,29,null,true);
            ui.Label(box,body,28,145,568,119,23,HubWidgets.Muted,true);
            ui.Button(box,cancelLabel,28,38,250,76,CloseModal);
            ui.Button(box,acceptLabel,304,38,292,76,Accept,true,HubWidgets.Accent);
        }
        void OpenModal(string name,Color background,bool fullScreen=false)
        {
            bool page=background.a>.95f;
            float height=fullScreen?screen.rect.height:screen.rect.height-PlayerStatusHeader.Height;
            CreateModalSurface(name,page?SpiritUiSkin.Paper:new Color(.19f,.24f,.21f,.65f),height,fullScreen);
            if(page && name!="SummonMovie")
            {
                skin.Backdrop(modal,false);
                if(!fullScreen)SpiritPanel(modal,"DialogPanel",32,102,656,height-113);
            }
        }
        void CreateModalSurface(string name,Color tint,float height,bool hideNavigation)
        {
            CloseModal();
            HasFullScreenModal=hideNavigation;
            RefreshNavigation();
            modal=ui.Panel(screen,name,0,0,screen.rect.width,height,tint,true);
            modal.gameObject.AddComponent<UnityEngine.UI.RectMask2D>();
            modal.gameObject.AddComponent<CanvasGroup>().ignoreParentGroups=true;
            interaction.interactable=false;
            EventSystem.current?.SetSelectedGameObject(null);
        }
        void CloseModal() => DismissModal(true);
        void DismissModal(bool cancel)
        {
            if(modal==null)return;
            var callback=modalCancelled;modalCancelled=null;
            modal.gameObject.SetActive(false);Destroy(modal.gameObject);modal=null;
            HasFullScreenModal=false;
            RefreshNavigation();
            interaction.interactable=true;EventSystem.current?.SetSelectedGameObject(null);
            if(cancel)callback?.Invoke();
        }
    }
}
