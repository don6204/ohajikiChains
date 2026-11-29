using System;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Ohajiki
{
    public sealed partial class HubView
    {
        int favoritePage;
        static readonly Color SettingsBackground=new Color(.96f,.97f,.91f);
        void SettingsPage()
        {
            Heading("設定","おはじきチェインズ  Ver. "+Application.version);
            var list=ui.Scroll(content,12,24,632,777);
            SettingButton(list,"プロフィール",ShowProfile);
            SettingButton(list,"オプション",ShowOptions);
            SettingButton(list,"戦友",ShowFriends);
            SettingButton(list,"お知らせ",ShowNews);
            SettingButton(list,"図鑑",ShowCatalog);
            SettingButton(list,"データ引継ぎ",()=>{
                OpenModal("BackupLink",new Color(0,0,0,.65f));
                ui.BackupCard(modal,CloseModal);
            });
            SettingButton(list,"お問い合わせ",null);
            SettingButton(list,"ご意見・ご要望",()=>Application.OpenURL("https://forms.cloud.microsoft/r/Upav9XGGnC"));
            SettingButton(list,"公式サイト",null);
            SettingButton(list,"公式X",()=>Application.OpenURL(TitleView.SocialUrl));
            SettingButton(list,"利用規約",null);
            SettingButton(list,"ヘルプ",ShowHelp);
            SettingButton(list,"プライバシーポリシー",null);
            SettingButton(list,"特定商取引法に基づく表記",()=>ShowLegalNotice(null));
            SettingButton(list,"コピーライト",null);
            SettingButton(list,"アカウント初期化",()=>Confirm("アカウント初期化","この端末に保存した進行状況と設定を初期化し、\nタイトルへ戻ります。",()=>ResetRequested?.Invoke()));
            SettingButton(list,"タイトルへ",()=>TitleRequested?.Invoke());
        }
        void SettingButton(RectTransform list,string label,Action action)
        {
            var row=ui.Row(list,64);
            ui.Button(row,label+(action==null?"（準備中）":""),0,0,614,64,action,action!=null);
        }
        void SettingsModal(string title,string name,bool fullScreen=false)
        {
            OpenModal(name,SettingsBackground,fullScreen);
            if(fullScreen)SpiritPanel(modal,"DialogPanel",32,102,656,modal.rect.height-204);
            var heading=SpiritPanel(modal,"DialogTitle",64,1062,592,66,true);
            SpiritText(heading,title,10,4,572,58,34).fontStyle=FontStyles.Bold;
        }
        void ModalBack(Action back=null)
        {ui.Button(modal,"戻る",160,64,400,72,()=>{CloseModal();back?.Invoke();});}
        void ShowFriends()
        {
            SettingsModal("戦友","Friends");
            ui.Button(modal,"プレイヤー検索",64,968,260,72,()=>ShowPlayerIdForm(false));
            ui.Button(modal,"戦友申請",396,968,260,72,ShowFriendRequests);
            ui.Label(modal,$"戦友枠：0 / {session.FriendCapacity}",64,530,592,82,26,null,true);
            ModalBack();
        }
        void ShowFriendRequests()
        {
            SettingsModal("戦友申請","FriendRequests");
            ui.Label(modal,"戦友申請の受信は準備中です。",64,530,592,82,25,null,true);
            ModalBack(ShowFriends);
        }
        void ShowPlayerIdForm(bool forDuel)
        {
            const int idLength=10;
            SettingsModal(forDuel?"プレイヤーIDで対戦":"プレイヤー検索",forDuel?"DuelById":"PlayerSearch");
            ui.Label(modal,$"プレイヤーID（数字{idLength}桁）",64,866,592,60,26);
            var input=CreateSettingsInput("PlayerIdInput");
            input.keyboardType=TouchScreenKeyboardType.NumberPad;
            input.characterLimit=idLength;
            input.onValidateInput=(_,__,c)=>c>='0' && c<='9'?c:'\0';
            var status=ui.Label(modal,"",64,568,592,70,23,null,true);
            var search=ui.Button(modal,forDuel?"対戦を申し込む":"検索",172,668,376,72,()=>{
                status.text=forDuel?"オンライン対戦の申し込みは準備中です。":"プレイヤーの通信検索は準備中です。";
            },false);
            input.onValueChanged.AddListener(value=>{
                search.interactable=value.Length==idLength;
                status.text="";
            });
            ModalBack(forDuel?null:(Action)ShowFriends);
        }
        void ShowInformation(string title,string message)
        {
            SettingsModal(title,"Information");
            ui.Label(modal,message,64,340,592,620,25,null,true);
            ModalBack();
        }
        public void ShowResetFailure(string message)
        {
            SettingsModal("初期化できませんでした","ResetFailure");
            ui.Label(modal,message,64,340,592,620,25,null,true);
            ui.Button(modal,"初期化を再試行",120,180,480,72,()=>{CloseModal();ResetRequested?.Invoke();});
            ModalBack();
        }
        void ShowNews()
        {
            var featured=session.FeaturedEvent();
            ShowInformation("お知らせ",featured==null?"新しいお知らせはありません。":
                (featured.title+"\n"+featured.description).TrimEnd());
        }
        void ShowHelp()=>ShowInformation("遊び方",
            "手札と発射位置を選び、飛ばしたい方向へスワイプ。\n同属性のチャージボールでスキルLv上昇。\n手札長押しでスキルを確認できます。\n\n"+
            "接触ごとに通常攻撃の威力を加算し、\nダメージUIの着弾時にHPへまとめて反映します。\n\n"+
            "エネルギーは5分で1回復。\nヘッダーの＋から宝石で全回復できます。\n\n進行状況はこの端末に自動保存されます。\n戦闘の途中からの再開には対応していません。");
        void CycleFavorite(int delta)
        {
            int count = favoriteDots.Length;
            for (int step = 1; step < count; step++)
            {
                int slot = (favoritePage + delta * step + count) % count;
                if (session.Favorite(slot) < 0) continue;
                favoritePage = slot;
                RefreshHomeFavorite();
                return;
            }
            int emptySlot = (favoritePage + delta + count) % count;
            ChooseFavorite(emptySlot, fromHome: true);
        }
        void PlainLabel(Transform parent,string value,float x,float y,float w,float h,int size=24)
        {
            var label=ui.Label(parent,value,x,y,w,h,size);
            label.richText=false;label.overflowMode=TextOverflowModes.Ellipsis;
        }
        internal void ShowProfile()
        {
            SettingsModal("プロフィール","Profile");
            for(int slot=0;slot<3;slot++)
            {
                int selected=slot,id=session.Favorite(slot);float x=48+slot*208;
                var card=ui.Button(modal,"",x,836,200,220,()=>ChooseFavorite(selected)).transform;
                card.name="Button_Favorite_"+slot;
                ui.Label(card,slot==0?"① プレイヤーアイコン":"お気に入り "+(slot+1),6,174,188,40,15,null,true);
                if(id>=0)
                {
                    var spirit=session.Config.catalog[id];ui.Portrait(card,spirit.portrait,44,54,112,122);
                    var label=ui.Label(card,spirit.displayName,8,8,184,48,20,null,true);
                    label.enableAutoSizing=true;label.fontSizeMin=14;label.fontSizeMax=20;
                }
                else ui.Label(card,"未設定",8,60,184,90,24,HubWidgets.Muted,true);
            }
            ui.Label(modal,"二つ名："+(session.PlayerTitle??"未設定"),48,788,624,46,22,HubWidgets.Muted);
            PlainLabel(modal,session.PlayerName??"名前未設定",48,723,460,64,28);
            ui.Button(modal,"名前変更",520,726,152,60,()=>EditProfileText(true,false));
            PlainLabel(modal,session.Greeting,48,627,460,80);
            ui.Button(modal,"ひとこと変更",520,637,152,60,()=>EditProfileText(false,false));
            ui.Label(modal,"プレイヤーID："+(session.PlayerId??"未発行"),48,552,460,56,23);
            ui.Button(modal,"コピー",520,552,152,56,()=>GUIUtility.systemCopyBuffer=session.PlayerId,session.PlayerId!=null);
            var stats=SpiritPanel(modal,"ProfileStatistics",48,226,624,300,true);
            ui.Label(stats,$"ゲーム開始日　{session.StartedOn:yyyy/MM/dd}\nログイン総日数　{session.LoginDays}日\nキャラクター取得数　{session.AcquiredSpiritCount:N0}\nクエスト挑戦回数　{session.QuestAttempts:N0}\nマルチプレイ回数　{session.MultiplayerCount:N0}",24,16,576,268,24);
            ModalBack(()=>{if(Page==HubPage.Home)Render();});
        }
        void ChooseFavorite(int slot, bool fromHome = false,float scrollPosition=1f)
        {
            SettingsModal("お気に入り "+(slot+1)+" を選ぶ","FavoriteSelection");
            var list=ui.Scroll(modal,48,260,624,790);
            var scroll=list.GetComponentInParent<ScrollRect>();
            foreach(int id in session.FindSpirits(-1,0,0))
            {
                int selected=id;var spirit=session.Config.catalog[id];var row=ui.Row(list,92);
                var button=ui.Button(row,"",0,0,606,92,()=>{
                    if (!session.SetFavorite(slot,selected)) return;
                    if (fromHome)
                    {
                        CloseModal();
                        favoritePage = slot;
                        RefreshHomeFavorite();
                    }
                    else ShowProfile();
                }).transform;
                button.name="Button_FavoriteSpirit_"+id;
                BindSpiritHold(button.GetComponent<Button>(),()=>{
                    float position=scroll.verticalNormalizedPosition;
                    OpenSpiritProfile(selected,()=>ChooseFavorite(slot,fromHome,position));
                });
                ui.Portrait(button,spirit.portrait,12,8,66,76);
                ui.Label(button,spirit.displayName+"　Lv"+session.Level(id),96,0,496,92,24);
            }
            LayoutRebuilder.ForceRebuildLayoutImmediate(list);
            scroll.verticalNormalizedPosition=scrollPosition;
            if(slot>0 && !fromHome)ui.Button(modal,"この枠を未設定にする",100,168,520,64,()=>{session.SetFavorite(slot,-1);ShowProfile();});
            ModalBack(fromHome ? null : (Action)ShowProfile);
        }
        TMP_InputField CreateSettingsInput(string fieldName,float x=64,float y=768,float width=592)
        {
            var fieldRoot=SpiritPanel(modal,fieldName,x,y,width,86,true);
            // TMP creates its selection/caret renderer on enable, after the text and viewport are assigned.
            fieldRoot.gameObject.SetActive(false);
            var fieldSurface=fieldRoot.GetComponent<SpiritMenuPlate>();
            fieldSurface.raycastTarget=true;
            var viewport=ui.Rect(fieldRoot,"TextViewport",16,10,width-32,66);
            viewport.gameObject.AddComponent<RectMask2D>();
            var text=ui.Label(viewport,"",0,0,width-32,66,28);
            // TMP uses the rendered line's ascender and descender for a middle-aligned caret.
            text.alignment=TextAlignmentOptions.Left;
            text.textWrappingMode=TextWrappingModes.PreserveWhitespaceNoWrap;
            var input=fieldRoot.gameObject.AddComponent<TMP_InputField>();
            input.textViewport=viewport;input.textComponent=text;
            input.targetGraphic=fieldSurface;input.lineType=TMP_InputField.LineType.SingleLine;
            input.richText=false;
            input.onFocusSelectAll=false;
            input.caretWidth=3;
            input.caretBlinkRate=0;
            fieldRoot.gameObject.SetActive(true);
            return input;
        }
        void EditProfileText(bool name,bool required,string draftText=null)
        {
            SettingsModal(name?"プレイヤー名を入力":"ひとことを入力",required?"RequiredPlayerName":"ProfileText",fullScreen:required);
            ui.Label(modal,name?$"名前を{PlayerSession.MaxPlayerNameLength}文字以内で入力してください。":"内容を入力して保存してください。",48,930,624,90,25,null,true);
            var input=CreateSettingsInput("ProfileInput");
            input.text=draftText??(name?(session.PlayerName??""):session.Greeting);
            input.stringPosition=input.text.Length;
            input.ActivateInputField();
            var error=ui.Label(modal,"",64,662,592,80,22,new Color(.7f,.14f,.1f),true);
            RectTransform warning=null;
            void WarnNameLength()
            {
                if(warning!=null)return;
                int caret=input.stringPosition;
                var form=modal.GetComponent<CanvasGroup>();
                form.interactable=false;
                warning=ui.Panel(modal,"NameLengthWarning",0,0,modal.rect.width,modal.rect.height,new Color(0,0,0,.6f),true);
                warning.gameObject.AddComponent<CanvasGroup>().ignoreParentGroups=true;
                var box=SpiritPanel(warning,"Dialog",60,(modal.rect.height-282)/2,600,282);
                SpiritText(box,"12文字以上は入力出来ません。",18,112,564,136,32);
                var ok=ui.Button(box,"OK",166,30,268,70,()=>{
                    warning.gameObject.SetActive(false);
                    Destroy(warning.gameObject);
                    warning=null;
                    form.interactable=true;
                    input.stringPosition=Mathf.Clamp(caret,0,input.text.Length);
                    input.Select();
                    input.ActivateInputField();
                },true,HubWidgets.Accent);
                ok.Select();
            }
            if(name)
            {
                string previous=input.text;
                input.onValueChanged.AddListener(value=>{
                    int length=PlayerSession.PlayerNameLength(value);
                    if(warning==null && (length<=PlayerSession.MaxPlayerNameLength || length<PlayerSession.PlayerNameLength(previous))){
                        previous=value;
                        error.text="";
                        return;
                    }
                    input.SetTextWithoutNotify(previous);
                    WarnNameLength();
                });
            }
            ui.Button(modal,required?"冒険をはじめる":"保存",100,530,520,80,()=>{
                if(warning!=null)return;
                if(name && (string.IsNullOrWhiteSpace(input.text) || PlayerSession.PlayerNameLength(input.text)>PlayerSession.MaxPlayerNameLength)){
                    if(PlayerSession.PlayerNameLength(input.text)>PlayerSession.MaxPlayerNameLength){WarnNameLength();return;}
                    error.text="名前を入力してください。";
                    input.ActivateInputField();
                    return;
                }
                if(name)
                {
                    string proposed=input.text.Trim();
                    if(!required && proposed!=session.PlayerName)
                    {
                        Confirm("名前を変更しますか？",session.PlayerName+"　→　"+proposed,()=>{
                            session.SetPlayerName(proposed);
                            ShowProfile();
                        });
                        modalCancelled=()=>EditProfileText(true,false,proposed);
                        return;
                    }
                    session.SetPlayerName(proposed);
                }
                else session.SetGreeting(input.text);
                CloseModal();if(required)Render();else ShowProfile();
            },true,HubWidgets.Accent);
            if(!required)ModalBack(ShowProfile);
        }
        void ShowOptions()
        {
            SettingsModal("オプション","Options");
            ui.Label(modal,"サウンド設定",48,1009,624,49,28);
            string[] channels={"BGM","SE","ボイス"};
            for(int i=0;i<3;i++)
            {
                int channel=i;float y=922-i*126;
                var label=ui.Label(modal,channels[i]+"　"+session.Volume(i),64,y+38,592,48,24);
                var root=ui.Rect(modal,"Volume_"+channels[i],80,y,560,32);
                ui.Panel(root,"Track",0,10,560,12,new Color(.73f,.78f,.73f),true);
                var fillArea=ui.Rect(root,"FillArea",0,10,560,12);
                var fill=ui.Panel(fillArea,"Fill",0,0,560,12,HubWidgets.Accent);
                var handleArea=ui.Rect(root,"HandleArea",12,0,536,32);
                var handle=ui.Panel(handleArea,"Handle",0,0,28,32,SpiritUiSkin.Gold,true);
                var slider=root.gameObject.AddComponent<Slider>();slider.minValue=0;slider.maxValue=100;slider.wholeNumbers=true;
                // Slider drives stretch anchors: fixed size offsets would extend the bar beyond its track.
                fill.sizeDelta=Vector2.zero;fill.anchoredPosition=Vector2.zero;
                handle.sizeDelta=new Vector2(28,0);
                slider.fillRect=fill;slider.handleRect=handle;slider.targetGraphic=handle.GetComponent<Image>();slider.value=session.Volume(i);
                slider.onValueChanged.AddListener(value=>{session.SetVolume(channel,(int)value);label.text=channels[channel]+"　"+(int)value;});
            }
            ui.Label(modal,"通知設定",48,544,624,62,28);
            string[] notices={"対戦申込","運営からの通知","エネルギー満タン"};
            for(int i=0;i<notices.Length;i++)
            {
                int category=i;float y=456-i*92;bool enabled=session.Notification(i);
                ui.Label(modal,notices[i],64,y,324,64,24);
                ui.Button(modal,"ON",412,y,112,64,()=>{session.SetNotification(category,true);ShowOptions();},true,enabled?HubWidgets.Accent:HubWidgets.PanelColor);
                ui.Button(modal,"OFF",540,y,112,64,()=>{session.SetNotification(category,false);ShowOptions();},true,!enabled?HubWidgets.Accent:HubWidgets.PanelColor);
            }
            ModalBack();
        }
        Material catalogGrayscale;
        void OnDestroy() { if(catalogGrayscale)Destroy(catalogGrayscale); }

        void ShowCatalog() => ShowCatalog("",-1,0,1f);
        void ShowCatalog(string query,int element,int rarity,float position)
        {
            SettingsModal("図鑑","Catalog");
            var input=CreateSettingsInput("CatalogSearch",48,954,424);
            var hint=ui.Label(input.textViewport,"名前で検索",0,0,392,66,24,HubWidgets.Muted);
            input.placeholder=hint;
            input.SetTextWithoutNotify(query);
            input.ForceLabelUpdate();
            var list=ui.Scroll(modal,48,176,624,762);
            var scroll=list.GetComponentInParent<ScrollRect>();
            ui.Button(modal,"フィルター",486,959,186,76,()=>{
                float previous=scroll.verticalNormalizedPosition;
                OpenFilters(element,rarity,(e,r)=>ShowCatalog(query,e,r,1f),()=>ShowCatalog(query,element,rarity,previous));
            });
            void Populate(float scrollPosition)
            {
                Clear(list);
                var catalog=session.Config.catalog;
                var ids=Enumerable.Range(0,catalog.Length)
                    .Where(i=>(element<0 || (int)catalog[i].element==element) && (rarity==0 || catalog[i].rarity==rarity) &&
                        catalog[i].displayName.IndexOf(query.Trim(),StringComparison.OrdinalIgnoreCase)>=0)
                    .OrderBy(i=>catalog[i].catalogNumber);
                RectTransform row=null;
                int count=0;
                foreach(int id in ids)
                {
                    var spirit=catalog[id];
                    int column=count++%4;
                    if(column==0)row=ui.Row(list,169);
                    void ViewEntry()
                    {
                        float previous=scroll.verticalNormalizedPosition;
                        OpenSpiritProfile(id,()=>ShowCatalog(query,element,rarity,previous));
                    }
                    var button=ui.Button(row,"",column*154,0,148,169,ViewEntry);
                    button.name="Button_CatalogSpirit_"+id;
                    BindSpiritHold(button,ViewEntry);
                    bool owned=session.Copies(id)>0;
                    if(spirit.portrait)
                    {
                        var image=ui.Portrait(button.transform,spirit.portrait,6,52,136,111);
                        if(!owned)
                        {
                            if(!catalogGrayscale)catalogGrayscale=new Material(Resources.Load<Shader>("UI/CatalogGrayscale"));
                            image.material=catalogGrayscale;
                        }
                    }
                    var ink=owned?HubWidgets.Ink:Color.gray;
                    ui.Label(button.transform,"No."+spirit.catalogNumber.ToString("D4"),3,25,142,27,18,ink,true);
                    var name=ui.Label(button.transform,spirit.displayName,3,2,142,26,18,ink,true);
                    name.enableAutoSizing=true;name.fontSizeMin=12;name.fontSizeMax=18;
                }
                if(count==0)ui.Label(ui.Row(list,80),"該当するスピリターがいません",0,0,606,80,24,null,true);
                LayoutRebuilder.ForceRebuildLayoutImmediate(list);
                scroll.StopMovement();
                scroll.verticalNormalizedPosition=scrollPosition;
            }
            input.onValueChanged.AddListener(value=>{query=value;Populate(1f);});
            Populate(position);
            ModalBack();
        }
        void ShowLegalNotice(Action back)
        {
            SettingsModal("特定商取引法に基づく表記","LegalNotice");
            var list=ui.Scroll(modal,64,260,592,790);var row=ui.Row(list,780);
            ui.Label(row,session.Config.shop?.legalNotice??"販売条件は未設定です。",12,0,560,780,23);
            ModalBack(back);
        }
    }
}
