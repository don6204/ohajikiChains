using System;
using TMPro;
using UnityEngine;
namespace Ohajiki
{
    public sealed partial class HubView
    {
        public GachaSequence GachaMovie { get; private set; }
        public int FeaturedSpiritId { get; private set; }
        UnityEngine.UI.Image featuredArt;
        TMP_Text featuredName,featuredPosition;
        GachaReceipt gachaResult;
        int featuredPage;
        float featuredTimer,featuredFade;
        int[] FeaturedIds()
        {
            var banner=session.Config.banners[selectedBanner];
            return banner.featuredIndices!=null && banner.featuredIndices.Length>0?banner.featuredIndices:new[]{banner.featuredIndex};
        }
        void BuildBannerDetail()
        {
            var banner=session.Config.banners[selectedBanner];
            Heading(banner.title);
            SpiritPanel(content,"SummonBanner",8,244,640,557);
            skin.Halo(content,new Vector2(328,591),385,SpiritUiSkin.Gold);
            var portrait=ui.Rect(content,"Featured portrait",138,375,380,425);
            featuredArt=portrait.gameObject.AddComponent<UnityEngine.UI.Image>();featuredArt.raycastTarget=false;featuredArt.preserveAspect=true;
            featuredName=ui.Label(content,"",40,317,576,65,31,null,true);
            featuredPosition=ui.Label(content,"",170,758,316,40,17,HubWidgets.Muted,true);
            featuredPage=0;ChangeFeatured(0);
            if(FeaturedIds().Length>1)
            {
                ui.Button(content,"＜",12,560,62,74,()=>ChangeFeatured(-1));
                ui.Button(content,"＞",582,560,62,74,()=>ChangeFeatured(1));
            }
            ui.Label(content,banner.description,32,250,592,65,20,HubWidgets.Muted,true);
            bool open=session.BannerOpen(selectedBanner);
            string currency(int count)=>session.IsPaidDraw(selectedBanner,count)?"有償宝石":"宝石";
            string single=(session.FirstSingleUsed(selectedBanner)?"1連":"初回1連")+$"\n{currency(1)} {session.GachaCost(selectedBanner,1)}個";
            ui.Button(content,single,14,137,300,96,()=>RequestGacha(1),open,HubWidgets.Accent).name="Button_GachaSingle";
            ui.Button(content,$"10連　{currency(10)} {session.GachaCost(selectedBanner,10)}個\nおまけ 無償宝石{session.Config.tenBonusGems}個",342,137,300,96,()=>RequestGacha(10),open,new Color(.96f,.68f,.18f)).name="Button_GachaTen";
            ui.Button(content,"戻る",14,49,190,66,()=>Navigate(HubPage.Gacha));
            ui.Button(content,"排出率・排出内容",224,49,418,66,ShowRates);

        }
        void ChangeFeatured(int delta)
        {
            int[] ids=FeaturedIds();featuredPage=(featuredPage+delta+ids.Length)%ids.Length;
            FeaturedSpiritId=ids[featuredPage];var spirit=session.Config.catalog[FeaturedSpiritId];
            featuredArt.sprite=spirit.portrait;featuredArt.enabled=spirit.portrait!=null;featuredName.text=$"{new string('★',spirit.rarity)}  {spirit.displayName}";
            var banner=session.Config.banners[selectedBanner];
            bool hasPickup=string.IsNullOrEmpty(banner.masterId)||(banner.featuredIndices!=null&&banner.featuredIndices.Length>0);
            featuredPosition.text=hasPickup?$"PICK UP  {featuredPage+1} / {ids.Length}":"登場スピリター";
            featuredTimer=0;featuredFade=0;
        }
        void UpdateFeatured()
        {
            if(Page!=HubPage.Banner || HasModal || featuredArt==null)return;
            featuredTimer+=Time.unscaledDeltaTime;featuredFade=Mathf.Min(1,featuredFade+Time.unscaledDeltaTime*4);
            featuredArt.color=new Color(1,1,1,featuredFade);
            featuredArt.rectTransform.localScale=Vector3.one*Mathf.Lerp(.94f,1,Mathf.SmoothStep(0,1,featuredFade));
            if(featuredTimer>=session.Config.featuredCycleSeconds && FeaturedIds().Length>1)ChangeFeatured(1);
        }
        void ShowDrawFailure(string reason)
        {
            if(reason.StartsWith(PlayerSession.InsufficientGemsMessage,StringComparison.Ordinal) ||
                reason.StartsWith(PlayerSession.InsufficientPaidGemsMessage,StringComparison.Ordinal))
                Confirm("ガチャを引けません",reason,()=>{purchaseMode=true;shopTab=2;Open(HubPage.Shop);},
                    fullScreen:true,acceptLabel:"宝石購入へ");
            else Message(reason);
        }
        public void RequestGacha(int count)
        {
            if(GachaMovie!=null || HasModal)return;
            if(!session.CanDraw(selectedBanner,count,out string error))
            {
                ShowDrawFailure(error);
                return;
            }
            int banner=selectedBanner; int quotedCost=session.GachaCost(banner,count);
            bool paidOnly=session.IsPaidDraw(banner,count);
            string currencyName=paidOnly?"有償宝石":"宝石";
            bool confirmed=false;
            Confirm($"{count}連ガチャを引きますか？",$"{currencyName} {quotedCost}個を使います。\n所持　有償 {session.PaidGems}個 ／ 無償 {session.FreeGems}個"+
                (count==10?$"\nおまけ：無償宝石{session.Config.tenBonusGems}個":""),()=>
            {
                if(confirmed || GachaMovie!=null)return;
                confirmed=true;
                // Recheck at confirmation: closed banners or a stale quote must not spend.
                if(session.GachaCost(banner,count)!=quotedCost || session.IsPaidDraw(banner,count)!=paidOnly){Render();Message("消費する宝石が変わりました。もう一度確認してください。");return;}
                if(!session.TryDraw(banner,count,out var receipt,out var failure)){Render();ShowDrawFailure(failure);return;}
                OpenModal("SummonMovie",SpiritUiSkin.Paper,fullScreen:true);
                GachaMovie=modal.gameObject.AddComponent<GachaSequence>();
                GachaMovie.Initialize(ui,skin,session,receipt,()=>
                {
                    GachaMovie=null;
                    gachaResult=receipt.SpiritIds.Count==10?receipt:null;
                    Open(gachaResult==null?HubPage.Gacha:HubPage.GachaResult);
                });
            },fullScreen:true,acceptLabel:"はい",cancelLabel:"いいえ");
        }
        void BuildGachaResult()
        {
            Heading("ガチャ結果");
            var grid=SpiritPanel(content,"Ten summon results",0,346,656,361);
            const int columns=5, width=120, height=160, gap=7;
            for(int i=0;i<gachaResult.SpiritIds.Count;i++)
            {
                int id=gachaResult.SpiritIds[i];
                var spirit=session.Config.catalog[id];
                int x=14+(i%columns)*(width+gap);
                int y=185-(i/columns)*(height+10);
                var card=SpiritPanel(grid,"Result "+i,x,y,width,height,true);
                BindSpiritHold(BindSpiritButton(card,null,true),()=>OpenSpiritProfile(id));
                var stars=SpiritText(card,new string('★',spirit.rarity),3,122,width-6,32,21);
                stars.color=new Color32(130,72,10,255);
                if(spirit.portrait)DeckFace(card,spirit.portrait,5,7,width-10,110);
                if(gachaResult.Quantities[i]>1)
                {
                    var quantity=SpiritPanel(card,"Quantity",56,3,60,27,true);
                    SpiritText(quantity,"×"+gachaResult.Quantities[i],2,0,56,27,17);
                }
            }
            SpiritButton(content,"つぎへ",146,95,364,91,()=>Navigate(HubPage.Gacha),size:36);
        }
        void OnDisable()
        {
            // The receipt is already committed; interruption cannot grant or refund twice.
            if(GachaMovie!=null){GachaMovie=null;CloseModal();}
        }
    }
}
