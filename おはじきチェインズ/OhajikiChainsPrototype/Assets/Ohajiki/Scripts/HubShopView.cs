using System;
using System.Linq;
using UnityEngine;

namespace Ohajiki
{
    public sealed partial class HubView
    {
        bool purchaseMode;
        int shopTab;
        static readonly string[] rewardNames={"メダル","無償宝石","火パワー","水パワー","木パワー","全パワー","輝く石","イベントポイント","有償宝石"};
        string RewardText(ShopProduct product,int quantity=1) => product.category==ShopCategory.Premium?
            $"毎日 宝石{session.Shop.Config.premiumDailyGems}個 / 購入月の月末まで":
            string.Join(" / ",product.rewards.Select(r=>$"{(r.kind==ShopRewardKind.Gems && product.currency==ShopCurrency.SimulatedYen?"有償宝石":rewardNames[(int)r.kind])} {(long)r.amount*quantity:N0}"));
        static string PriceText(ShopProduct product,int quantity=1)
        {
            if(product.currency==ShopCurrency.SimulatedYen)return $"価格 {product.price:N0}円";
            return new[]{"メダル","宝石","輝く石","イベントポイント"}[(int)product.currency]+$" {(long)product.price*quantity:N0}";
        }
        string LimitText(ShopProduct product)
        {
            int remaining=session.Shop.Remaining(product);
            string limit=remaining==int.MaxValue?"回数制限なし":$"残り {remaining}回";
            if(product.limitPeriod==ShopLimitPeriod.Daily)limit+=" / 本日";
            if(product.limitPeriod==ShopLimitPeriod.Monthly || product.category==ShopCategory.Premium)limit+=" / 今月";
            if(!string.IsNullOrEmpty(product.availableUntil))limit+=$" / {product.availableUntil} 0時まで";
            return limit;
        }
        void ShopPage()
        {
            var shop=session.Shop;
            Heading("ショップ",$"輝く石 {session.ShiningStones:N0}　イベントポイント {session.EventPoints:N0}");
            if(shop==null) {Message("ショップデータが未設定です");return;}
            ui.Button(content,"交換",16,741,304,64,()=>{purchaseMode=false;shopTab=0;Render();},true,purchaseMode?HubWidgets.PanelColor:HubWidgets.Accent);
            ui.Button(content,"購入",336,741,304,64,()=>{purchaseMode=true;shopTab=0;Render();},true,purchaseMode?HubWidgets.Accent:HubWidgets.PanelColor);
            string[] tabs=purchaseMode?new[]{"オススメ","パック購入","宝石購入","プレミアム"}:new[]{"アイテム","メダル","宝石交換","イベント"};
            for(int i=0;i<4;i++)
            {
                int index=i;bool open=purchaseMode || i!=3 || shop.EventOpen;
                ui.Button(content,tabs[i]+(!open?"\n開催前":""),16+i*159,658,149,59,()=>{shopTab=index;Render();},open,shopTab==i?HubWidgets.Accent:HubWidgets.PanelColor);
            }
            if(purchaseMode && shopTab==3) {PremiumPage();return;}
            var category=purchaseMode?(shopTab==1?ShopCategory.Packs:ShopCategory.GemsPurchase):
                new[]{ShopCategory.Items,ShopCategory.Medals,ShopCategory.GemsExchange,ShopCategory.Event}[shopTab];
            var products=(purchaseMode && shopTab==0?shop.Config.products.Where(p=>p.recommended && p.currency==ShopCurrency.SimulatedYen):
                shop.Config.products.Where(p=>p.category==category)).Where(p=>p.enabled).OrderBy(p=>p.discounted).ToArray();
            var list=ui.Scroll(content,0,10,656,624);
            if(products.Length==0)
            {var row=ui.Row(list,160);var empty=SpiritPanel(row,"Empty store",4,4,640,148,true);SpiritText(empty,"商品を準備中です",12,12,616,124,26);}
            foreach(var product in products)ShopRow(list,product,purchaseMode && shopTab<=1);

        }
        void ShopRow(Transform list,ShopProduct product,bool banner)
        {
            float height=banner?211:140;
            var row=ui.Row(list,height);
            var panel=SpiritPanel(row,"Product_"+product.id,4,2,640,height-3,true);
            var art=SpiritPanel(panel,"Product art",13,(height-98)*.5f,92,98,true);
            if(banner && product.portraitIndex>=0 && product.portraitIndex<session.Config.catalog.Length)
                ui.Portrait(art,session.Config.catalog[product.portraitIndex].portrait,4,4,84,90);
            else if(product.rewards.Length==1)
            {
                var kind=product.rewards[0].kind;
                if(kind==ShopRewardKind.Medals || kind==ShopRewardKind.Gems)
                    ChromeArt(art,kind==ShopRewardKind.Medals?"Medal":"Gem",7,8,78,80);
            }
            SpiritText(panel,product.title,116,height-53,505,40,29,false);
            // Currency exchange titles already state the exact reward. Other products list their contents.
            bool namedCurrency=product.rewards.Length==1 &&
                ((product.rewards[0].kind==ShopRewardKind.Medals && product.title==$"メダル {product.rewards[0].amount:N0}枚") ||
                 (product.rewards[0].kind==ShopRewardKind.Gems && product.title==$"宝石 {product.rewards[0].amount:N0}個"));
            if(!namedCurrency)
                SpiritText(panel,RewardText(product),116,banner?height-99:69,banner?496:338,banner?44:22,banner?21:17,false);
            if(banner)
                SpiritText(panel,product.discounted && product.originalPrice>product.price?$"通常 {product.originalPrice:N0}円 → 割引中":product.description,116,71,492,43,18,false);
            bool currencyIcon=product.currency==ShopCurrency.Gems || product.currency==ShopCurrency.Medals;
            if(currencyIcon)ChromeArt(panel,product.currency==ShopCurrency.Gems?"Gem":"Medal",117,39,22,25);
            SpiritText(panel,PriceText(product),currencyIcon?143:116,34,currencyIcon?287:314,36,22,false);
            var limit=SpiritText(panel,LimitText(product),116,6,320,28,17,false);
            limit.color=HubWidgets.Muted;
            bool available=session.Shop.CanPurchase(product,out string reason);
            SpiritButton(panel,available?(purchaseMode?"購入する":"交換する"):reason,447,20,175,55,()=>ShowShopConfirmation(product.id),available,22);
        }
        void PremiumPage()
        {
            var shop=session.Shop;var product=shop.Config.products.FirstOrDefault(p=>p.category==ShopCategory.Premium);
            if(product==null) {Message("プレミアムパスは準備中です");return;}
            var banner=SpiritPanel(content,"PremiumPass",16,161,624,468);
            ChromeArt(banner,"Gem",280,369,64,68);
            SpiritText(banner,product.title,20,300,584,60,37);
            SpiritText(banner,$"ログイン報酬　毎日 宝石 {shop.Config.premiumDailyGems}個",20,242,584,55,31);
            SpiritText(banner,"購入月の月末まで有効\n毎月1日更新 / 自動更新なし",20,145,584,86,22);
            SpiritText(banner,$"{shop.Today:yyyy年M月}分　{product.price:N0}円",20,82,584,54,29);
            bool available=shop.CanPurchase(product,out string reason);
            SpiritButton(content,shop.PremiumActive?"購入済み":available?"プレミアムパスを購入":reason,96,53,464,79,()=>ShowShopConfirmation(product.id),available,25);

        }
        public void ShowShopConfirmation(string id) => ShowShopConfirmation(id,1);
        void ShowShopConfirmation(string id,int quantity)
        {
            var quote=session.Shop.Prepare(id,out string reason,quantity);
            if(quote==null) {Message(reason);return;}
            // Close the old modal before attaching this quote's cancellation callback.
            OpenModal("ShopConfirmation",new Color(0,0,0,.9f));
            modalCancelled=()=>session.Shop.Cancel(quote);
            var product=quote.Product;bool cash=product.currency==ShopCurrency.SimulatedYen;
            var box=SpiritPanel(modal,"Dialog",48,300,624,680);
            ui.Label(box,cash?"仮購入しますか？（請求なし）":"このアイテムと交換しますか？",24,570,576,80,29,null,true);
            ui.Label(box,product.title,24,475,576,80,27,null,true);
            ui.Label(box,RewardText(product,quantity),30,355,564,105,23,HubWidgets.Muted,true);
            ui.Label(box,(cash?"":"合計　")+PriceText(product,quantity),24,282,576,60,31,null,true);
            ui.Label(box,LimitText(product),24,228,576,46,19,HubWidgets.Muted,true);
            if(!cash)
            {
                int max=session.Shop.MaximumQuantity(product);
                ui.Button(box,"－",28,130,88,72,()=>ShowShopConfirmation(id,quantity-1),quantity>1);
                ui.Label(box,$"{quantity:N0} 回",120,130,226,72,28,null,true);
                ui.Button(box,"＋",350,130,88,72,()=>ShowShopConfirmation(id,quantity+1),quantity<max);
                ui.Button(box,"最大",454,130,142,72,()=>ShowShopConfirmation(id,max),quantity<max);
            }
            if(cash)ui.Button(box,"特定商取引法に基づく表記",80,106,464,40,()=>ShowLegalNotice(()=>ShowShopConfirmation(id)));
            ui.Button(box,"いいえ",28,28,250,76,CloseModal);
            ui.Button(box,"はい",304,28,292,76,()=>{
                DismissModal(false);
                bool ok=session.Shop.Confirm(quote,out string message);Render();
                if(ok)ShowShopResult(product,quantity);else Message(message);
            },true,HubWidgets.Accent);
        }
        void ShowShopResult(ShopProduct product,int quantity)
        {
            OpenModal("ShopResult",SpiritUiSkin.Paper,fullScreen:true);
            var result=SpiritPanel(modal,"Receipt",48,286,624,708);
            SpiritText(result,product.currency==ShopCurrency.SimulatedYen?"テスト購入が完了しました":"交換しました",20,586,584,90,38);
            skin.Image(result,"Divider",null,48,575,528,2,new Color32(191,166,117,255));
            SpiritText(result,quantity>1?$"{product.title} × {quantity:N0}":product.title,25,488,574,70,31);
            SpiritText(result,RewardText(product,quantity),25,361,574,124,25);
            SpiritText(result,$"有償宝石 {session.PaidGems:N0}　無償宝石 {session.FreeGems:N0}\nメダル {session.Progress.Coins:N0}　輝く石 {session.ShiningStones:N0}",25,233,574,110,25);
            SpiritButton(result,"閉じる",138,35,348,76,()=>{CloseModal();Render();});
        }
    }
}
