using System;

namespace Ohajiki
{
    public sealed partial class PlayerSession
    {
        public bool CanApplyShop(ShopCurrency currency,int price,ShopReward[] rewards,out string reason,int quantity=1)
            => PlanShop(currency,price,rewards,quantity,out _,out reason);
        public bool ApplyShop(ShopCurrency currency,int price,ShopReward[] rewards,out string reason,int quantity=1)
        {
            if(!PlanShop(currency,price,rewards,quantity,out long[] balances,out reason))return false;
            Progress.SetShopCoins(balances[0]);Gems=(int)balances[1];ShiningStones=(int)balances[2];EventPoints=(int)balances[3];
            PaidGems=(int)balances[8];
            for(int i=0;i<4;i++)materials[i]=(int)balances[4+i];
            return true;
        }
        bool PlanShop(ShopCurrency currency,int price,ShopReward[] rewards,int quantity,out long[] balances,out string reason)
        {
            balances=new long[]{Progress.Coins,Gems,ShiningStones,EventPoints,materials[0],materials[1],materials[2],materials[3],PaidGems};
            reason=null;
            if(quantity<1 || (currency==ShopCurrency.SimulatedYen && quantity!=1) || price<0 || rewards==null || !Enum.IsDefined(typeof(ShopCurrency),currency))
            {reason="商品設定が不正です";return false;}
            if(currency!=ShopCurrency.SimulatedYen)
            {
                int debit=(int)currency;
                long cost=(long)price*quantity;
                if(balances[debit]<cost) {reason=new[]{"メダル","宝石","輝く石","イベントポイント"}[debit]+"が不足しています";return false;}
                balances[debit]-=cost;
                if(currency==ShopCurrency.Gems)balances[8]=Math.Min(balances[8],balances[1]);
            }
            foreach(var reward in rewards)
            {
                if(reward==null || reward.amount<=0 || !Enum.IsDefined(typeof(ShopRewardKind),reward.kind))
                {reason="付与内容が不正です";return false;}
                bool gemReward=reward.kind==ShopRewardKind.Gems || reward.kind==ShopRewardKind.PaidGems;
                int credit=reward.kind==ShopRewardKind.Medals?0:gemReward?1:
                    reward.kind==ShopRewardKind.ShiningStones?2:reward.kind==ShopRewardKind.EventPoints?3:(int)reward.kind+2;
                long amount=(long)reward.amount*quantity;
                if(balances[credit]>long.MaxValue-amount) {reason="所持数の上限です";return false;}
                balances[credit]+=amount;
                if(gemReward && (reward.kind==ShopRewardKind.PaidGems || currency==ShopCurrency.SimulatedYen && price>0))
                    balances[8]+=amount;
            }
            for(int i=1;i<balances.Length;i++)if(balances[i]>int.MaxValue) {reason="所持数の上限です";return false;}
            return true;
        }
    }
}
