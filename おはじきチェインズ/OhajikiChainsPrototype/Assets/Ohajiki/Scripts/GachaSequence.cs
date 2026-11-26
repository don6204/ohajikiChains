using System;
using TMPro;
using UnityEngine;
namespace Ohajiki
{
    public enum SummonPhase { Approach, AwaitTap, Drop, Release, Reveal }
    public sealed class GachaSequence : MonoBehaviour
    {
        public SummonPhase Phase { get; private set; }
        public int RevealIndex { get; private set; }
        public GachaReceipt Receipt { get; private set; }
        public GachaStage3D Stage { get; private set; }
        HubWidgets ui;SpiritUiSkin skin;PlayerSession session;Action finished;
        RectTransform revealLayer,art;
        UnityEngine.UI.Image flash,halo;
        UnityEngine.UI.Image[] rays;
        UnityEngine.UI.Button next,skip;
        UnityEngine.UI.Button tapSurface;
        TMP_Text stageTitle,stageSubtitle,rarity;
        CanvasGroup revealGroup;
        const float RevealPortraitY=754f;
        float age,clock;
        bool complete;
        public void Initialize(HubWidgets ui,SpiritUiSkin skin,PlayerSession session,GachaReceipt receipt,Action finished)
        {
            this.ui=ui;this.skin=skin;this.session=session;Receipt=receipt;this.finished=finished;
            var root=(RectTransform)transform;
            var size=root.rect.size;
            Stage=gameObject.AddComponent<GachaStage3D>();Stage.Initialize(root,ui,skin.Glow.texture);
            revealLayer=ui.Rect(root,"Summon reveal",0,0,size.x,size.y);
            revealGroup=revealLayer.gameObject.AddComponent<CanvasGroup>();
            halo=skin.Image(root,"Release radiance",skin.Glow,360,640,900,900,Color.clear,true);
            rays=new UnityEngine.UI.Image[MasterConstants.GetInt("GachaSequence.releaseRayCount",24)];
            for(int i=0;i<rays.Length;i++)rays[i]=skin.Image(root,"Release spark",i%2==0?skin.Star:skin.Shard,360,640,20,80,Color.clear,true);
            flash=skin.Image(root,"Warm release flash",null,0,0,0,0,Color.clear);
            flash.rectTransform.anchorMax=Vector2.one;
            stageTitle=ui.Label(root,"精霊の遺跡",36,size.y-162,648,80,43,Color.white,true);skin.Text(stageTitle,true);
            stageSubtitle=ui.Label(root,"SPIRIT SUMMON",40,size.y-214,640,52,22,new Color(1,.92f,.5f),true);skin.Text(stageSubtitle,true);
            var tapRect=ui.Rect(root,"Button_タップ！",0,0,size.x,size.y);
            var tapImage=tapRect.gameObject.AddComponent<UnityEngine.UI.Image>();
            tapImage.color=Color.clear;
            tapSurface=tapRect.gameObject.AddComponent<UnityEngine.UI.Button>();
            tapSurface.targetGraphic=tapImage;
            tapSurface.transition=UnityEngine.UI.Selectable.Transition.None;
            tapSurface.onClick.AddListener(()=>{if(Phase==SummonPhase.AwaitTap)Begin(SummonPhase.Drop);});
            var prompt=ui.Label(tapRect,"タップ！",0,(size.y-140)*.5f,size.x,140,76,Color.white,true);
            skin.Text(prompt,true);
            skip=ui.Button(root,"スキップ",530,-77,156,58,Skip,true,SpiritUiSkin.Paper);
            var skipRect=(RectTransform)skip.transform;
            skipRect.anchorMin=skipRect.anchorMax=Vector2.up;
            Begin(SummonPhase.Approach);
        }
        SpiritDefinition Current=>session.Config.catalog[Receipt.SpiritIds[RevealIndex]];
        void Begin(SummonPhase phase)
        {
            Phase=phase;age=0;
            flash.color=halo.color=Color.clear;foreach(var ray in rays)ray.color=Color.clear;
            bool film=phase!=SummonPhase.Reveal;
            tapSurface.gameObject.SetActive(phase==SummonPhase.AwaitTap);
            Stage.Show(film);revealLayer.gameObject.SetActive(!film);
            stageTitle.gameObject.SetActive(film);stageSubtitle.gameObject.SetActive(film);
            if(film)
            {
                if(phase==SummonPhase.Drop)Stage.SetOrbRarity(Current.rarity);
                Stage.Film(phase,0,clock);
                stageTitle.text=(phase==SummonPhase.Approach || phase==SummonPhase.AwaitTap)?"精霊の遺跡":phase==SummonPhase.Drop?"想いが、宿る。":"解き放て！";
                stageSubtitle.text=Receipt.SpiritIds.Count==10?$"SPIRIT SUMMON  {RevealIndex+1} / 10":"SPIRIT SUMMON";
            }
            else BuildReveal();
        }
        void ClearReveal(){foreach(Transform child in revealLayer){child.gameObject.SetActive(false);Destroy(child.gameObject);}}
        void BuildReveal()
        {
            ClearReveal();skin.Backdrop(revealLayer,false);
            var spirit=Current;
            skin.Halo(revealLayer,new Vector2(360,RevealPortraitY),575,spirit.rarity>=4?SpiritUiSkin.Gold:HubWidgets.Elements[(int)spirit.element]);
            var namePlate=ui.Plate(revealLayer,"Result name plate",40,235,640,214,SpiritMenuPlate.Face.Panel);
            var portrait=skin.Image(revealLayer,"Full spirit reveal",spirit.portrait,360,RevealPortraitY,510,480,Color.white,true);
            portrait.preserveAspect=true;portrait.enabled=spirit.portrait!=null;art=portrait.rectTransform;
            var newText=ui.Label(revealLayer,Receipt.NewSpirits[RevealIndex]?"NEW SPIRIT!":"SPIRIT GET!",40,1132,640,70,44,SpiritUiSkin.Gold,true);skin.Text(newText,true);
            rarity=ui.Label(revealLayer,new string('★',spirit.rarity),42,1056,636,76,42,SpiritUiSkin.Gold,true);skin.Text(rarity,true);
            ui.Label(namePlate,spirit.displayName+(Receipt.Quantities[RevealIndex]>1?" ×"+Receipt.Quantities[RevealIndex]:""),22,112,596,84,40,SpiritUiSkin.Ink,true);
            ui.Label(namePlate,"を手に入れた",22,63,596,49,25,SpiritUiSkin.Muted,true);
            ui.Label(namePlate,$"{new[]{"火","水","木"}[(int)spirit.element]}属性　/　★{spirit.rarity}"+
                (Receipt.SpiritIds.Count==10?$"　 {RevealIndex+1} / 10":""),22,13,596,49,24,SpiritUiSkin.Ink,true);
            next=ui.Button(revealLayer,"つぎへ",130,135,460,86,Next,true,SpiritUiSkin.Accent);
            next.interactable=false;revealGroup.alpha=0;
        }
        public void Skip()
        {
            if(complete)return;
            if(Receipt.SpiritIds.Count==10)Finish();
            else if(Phase!=SummonPhase.Reveal)Begin(SummonPhase.Reveal);
        }
        public void Next()
        {
            if(complete || Phase!=SummonPhase.Reveal || age<MasterConstants.GetFloat("GachaSequence.revealNextDelay",.45f))return;
            if(RevealIndex+1==Receipt.SpiritIds.Count){Finish();return;}
            RevealIndex++;Begin(SummonPhase.Drop);
        }
        void Finish(){if(complete)return;complete=true;finished?.Invoke();}
        void Update()
        {
            if(Receipt==null || complete)return;
            float dt=Mathf.Min(Time.unscaledDeltaTime,.05f);age+=dt;clock+=dt;
            float duration=Phase==SummonPhase.Approach?MasterConstants.GetFloat("GachaSequence.approachSeconds",3.5f):
                Phase==SummonPhase.Drop?MasterConstants.GetFloat("GachaSequence.dropSeconds",1.25f):MasterConstants.GetFloat("GachaSequence.releaseSeconds",.7f);
            if(Phase==SummonPhase.AwaitTap)Stage.Film(Phase,1,clock);
            else if(Phase==SummonPhase.Approach || Phase==SummonPhase.Drop || Phase==SummonPhase.Release)
            {
                Stage.Film(Phase,Mathf.Clamp01(age/duration),clock);
                if(age>=duration)Begin((SummonPhase)((int)Phase+1));
            }
            if(Phase==SummonPhase.Reveal)
            {
                revealGroup.alpha=Mathf.Clamp01(age/MasterConstants.GetFloat("GachaSequence.revealFadeSeconds",.22f));next.interactable=age>=MasterConstants.GetFloat("GachaSequence.revealNextDelay",.45f);
                art.localScale=Vector3.one*(1+MasterConstants.GetFloat("GachaSequence.revealScalePunch",.23f)*Mathf.Exp(-age*MasterConstants.GetFloat("GachaSequence.revealScaleDecay",6)));
                art.anchoredPosition=new Vector2(360,RevealPortraitY+Mathf.Sin(clock*1.5f)*5);
                rarity.maxVisibleCharacters=Mathf.Clamp(1+Mathf.FloorToInt(age/MasterConstants.GetFloat("GachaSequence.rarityCharacterInterval",.14f)),1,Current.rarity);
            }
            float burst=Phase==SummonPhase.Release?Mathf.Sin(Mathf.Clamp01(age/MasterConstants.GetFloat("GachaSequence.releaseSeconds",.7f))*Mathf.PI):
                Phase==SummonPhase.Reveal?Mathf.Max(0,1-age/MasterConstants.GetFloat("GachaSequence.revealHaloFadeSeconds",.8f)):0;
            flash.color=new Color(1,.96f,.7f,Phase==SummonPhase.Release?burst*MasterConstants.GetFloat("GachaSequence.releaseFlashAlpha",.65f):0);
            halo.color=new Color(1,.86f,.3f,burst*MasterConstants.GetFloat("GachaSequence.haloMaxAlpha",.75f));
            for(int i=0;i<rays.Length;i++)
            {
                float a=i*Mathf.PI*2/rays.Length+clock*.12f;
                rays[i].rectTransform.anchoredPosition=new Vector2(360+Mathf.Cos(a)*(180+(1-burst)*260),680+Mathf.Sin(a)*(220+(1-burst)*330));
                rays[i].rectTransform.localRotation=Quaternion.Euler(0,0,a*Mathf.Rad2Deg-90);
                rays[i].rectTransform.sizeDelta=new Vector2(i%2==0?26:12,i%2==0?26:130)*(.6f+burst*.6f);
                rays[i].color=new Color(1,.86f,.25f,burst);
            }
        }
    }
}
