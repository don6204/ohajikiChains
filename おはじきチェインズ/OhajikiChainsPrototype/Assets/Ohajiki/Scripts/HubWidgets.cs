using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Ohajiki
{
    public sealed class HubWidgets
    {
        readonly TMP_FontAsset font;
        readonly SpiritUiSkin skin;
        readonly bool spiritMenu;
        public static readonly Color Ink = SpiritUiSkin.Ink;
        public static readonly Color Muted = SpiritUiSkin.Muted;
        public static readonly Color PanelColor = SpiritUiSkin.Panel;
        public static readonly Color Accent = SpiritUiSkin.Accent;
        public static readonly Color[] Elements = {new Color(.85f,.23f,.08f), new Color(.02f,.43f,.68f), new Color(.13f,.48f,.18f)};
        public HubWidgets(TMP_FontAsset font,SpiritUiSkin skin=null,bool spiritMenu=false)
        { this.font=font;this.skin=skin;this.spiritMenu=spiritMenu; }
        public RectTransform Rect(Transform parent,string name,float x,float y,float width,float height)
        {
            var rt=new GameObject(name,typeof(RectTransform)).GetComponent<RectTransform>(); rt.SetParent(parent,false);
            rt.anchorMin=rt.anchorMax=rt.pivot=Vector2.zero;
            rt.anchoredPosition=new Vector2(x,y); rt.sizeDelta=new Vector2(width,height); return rt;
        }
        public RectTransform Panel(Transform parent,string name,float x,float y,float width,float height,Color color,bool raycast=false)
        {
            var rt=Rect(parent,name,x,y,width,height);
            var image=rt.gameObject.AddComponent<UnityEngine.UI.Image>(); image.color=color; image.raycastTarget=raycast;
            if(skin!=null && width>30 && height>20 && width<710 && name!="Viewport")skin.Frame(image);
            return rt;
        }
        public TMP_Text Label(Transform parent,string text,float x,float y,float w,float h,int size=24,Color? color=null,bool center=false)
        {
            var label=Rect(parent,"Text",x,y,w,h).gameObject.AddComponent<TextMeshProUGUI>();
            label.parseCtrlCharacters = false;
            label.font=font; label.text=text; label.fontSize=size; label.color=color??Ink;
            label.raycastTarget=false; label.textWrappingMode=TextWrappingModes.Normal;
            label.alignment=center?TextAlignmentOptions.Center:TextAlignmentOptions.MidlineLeft;
            if(size>=26)label.fontStyle=FontStyles.Bold;
            return label;
        }
        public TMP_Text SpiritText(Transform parent,string text,float x,float y,float w,float h,int size,bool center=true)
        {
            var label=Label(parent,text,x,y,w,h,size,new Color32(40,36,25,255),center);
            label.richText=false;
            label.enableAutoSizing=true;
            label.fontSizeMin=Mathf.Min(size,Mathf.Max(12,size*.73f));
            label.fontSizeMax=size;
            label.overflowMode=TextOverflowModes.Ellipsis;
            return label;
        }

        public RectTransform Plate(Transform parent,string name,float x,float y,float w,float h,SpiritMenuPlate.Face face)
        {
            var rect=Rect(parent,name,x,y,w,h);
            var plate=rect.gameObject.AddComponent<SpiritMenuPlate>();
            plate.raycastTarget=false;
            plate.face=face;
            return rect;
        }
        public UnityEngine.UI.Button Button(Transform parent,string title,float x,float y,float w,float h,Action action,bool enabled=true,Color? color=null)
        {
            bool themed=spiritMenu && (!color.HasValue || color.Value.a>0);
            var face=color==Accent?SpiritMenuPlate.Face.Primary:color==PanelColor?SpiritMenuPlate.Face.Card:
                color.HasValue && color.Value.r>.9f && color.Value.b<.45f?SpiritMenuPlate.Face.Amber:SpiritMenuPlate.Face.Button;
            var rt=themed?Plate(parent,"Button_"+title,x,y,w,h,face):Panel(parent,"Button_"+title,x,y,w,h,color??PanelColor,true);
            rt.pivot=new Vector2(.5f,.5f);rt.anchoredPosition+=new Vector2(w*.5f,h*.5f);
            var button=rt.gameObject.AddComponent<UnityEngine.UI.Button>();
            button.targetGraphic=rt.GetComponent<UnityEngine.UI.Graphic>();button.targetGraphic.raycastTarget=true;button.interactable=enabled;

            button.onClick.AddListener(()=>action?.Invoke());
            Color fill=color??PanelColor;
            Color textColor=themed?(face==SpiritMenuPlate.Face.Primary?Color.white:Ink):fill.grayscale<.57f?Color.white:Ink;
            var label=Label(rt,title,6,0,w-12,h,themed?23:20,enabled?textColor:Muted,true);
            if(themed)
            {
                label.fontStyle=FontStyles.Bold;
                label.enableAutoSizing=true;label.fontSizeMin=14;label.fontSizeMax=23;
            }
            if(skin!=null)rt.gameObject.AddComponent<UiButtonMotion>();
            return button;
        }
        public void CatalogNumber(Transform parent, SpiritDefinition spirit, float x, float y, float w, float h, int fontSize)
        {
            var plate = Plate(parent,"CatalogNumber",x,y,w,h,SpiritMenuPlate.Face.Card);
            string number = spirit.catalogNumber > 0 ? spirit.catalogNumber.ToString("D4") : "―";
            SpiritText(plate,"図鑑番号　"+number,10,1,w-16,h-2,fontSize,center:false);
        }

        public void ElementMark(Transform parent, Element element, float x, float y, float size)
        {
            string suffix = element == Element.Wood ? "Tree" : element.ToString();
            var badge = skin.Image(parent,"ElementBadge",skin.Circle,x,y,size,size,new Color32(70,47,32,255)).rectTransform;
            Color tint = element == Element.Fire ? new Color32(255,154,143,255) :
                element == Element.Water ? new Color32(154,218,255,255) : new Color32(187,235,150,255);
            skin.Image(badge,"Face",skin.Circle,2,2,size-4,size-4,tint);
            var mark = Rect(badge,"ElementMark",0,0,size,size).gameObject.AddComponent<UnityEngine.UI.Image>();
            mark.sprite = Resources.Load<Sprite>("UI/AttributeMark_"+suffix);
            mark.preserveAspect = true;
            mark.raycastTarget = false;
            mark.enabled = mark.sprite != null;
        }

        public UnityEngine.UI.Image Portrait(Transform parent,Sprite sprite,float x,float y,float w,float h)
        {
            var box=Rect(parent,"Portrait",x,y,w,h);
            box.pivot=new Vector2(.5f,.5f);
            box.anchoredPosition+=new Vector2(w*.5f,h*.5f);
            var image=box.gameObject.AddComponent<UnityEngine.UI.Image>();
            image.sprite=sprite; image.enabled=sprite!=null; image.preserveAspect=true; image.raycastTarget=false;
            return image;
        }
        public void BackupCard(RectTransform overlay,Action close)
        {
            var panel=Panel(overlay,"Backup card",54,(overlay.rect.height-526)*.5f,612,526,SpiritUiSkin.Paper,true);
            Label(panel,"バックアップ連携",32,414,548,70,35,SpiritUiSkin.Ink,true);
            Label(panel,"連携機能は準備中です",32,362,548,42,22,SpiritUiSkin.Muted,true);
            Button(panel,"Apple ID 連携",50,256,512,76,null,false);
            Button(panel,"Google 連携",50,152,512,76,null,false);
            Button(panel,"閉じる",155,41,302,72,close,true,SpiritUiSkin.Accent);
        }
        internal const float ScrollbarGutter = 18f;

        internal void AddRightScrollbar(ScrollRect scroll)
        {
            var hit = Rect(scroll.transform,"VerticalScrollbar",0,0,0,0);
            hit.anchorMin = new Vector2(1,0);
            hit.anchorMax = Vector2.one;
            hit.offsetMin = new Vector2(-ScrollbarGutter,0);
            hit.offsetMax = Vector2.zero;
            hit.gameObject.AddComponent<Image>().color = Color.clear;

            var track = Plate(hit,"Track",0,0,0,0,SpiritMenuPlate.Face.Primary);
            track.anchorMax = Vector2.one;
            track.offsetMin = new Vector2(3,1);
            track.offsetMax = new Vector2(-3,-1);
            var handle = Plate(track,"Handle",0,0,0,0,SpiritMenuPlate.Face.Amber);
            var bar = hit.gameObject.AddComponent<Scrollbar>();
            bar.targetGraphic = handle.GetComponent<SpiritMenuPlate>();
            bar.direction = Scrollbar.Direction.BottomToTop;
            bar.handleRect = handle;
            scroll.verticalScrollbar = bar;
            scroll.verticalScrollbarVisibility = ScrollRect.ScrollbarVisibility.AutoHide;
        }

        public RectTransform Scroll(Transform parent,float x,float y,float w,float h)
        {
            // Keep fixed-width rows intact and share the extra rail width between panel margins.
            var root=Rect(parent,"Scroll",Mathf.Max(0,x-ScrollbarGutter*.5f),y,w+ScrollbarGutter,h);
            var scroll=root.gameObject.AddComponent<UnityEngine.UI.ScrollRect>();
            var viewport=Panel(root,"Viewport",0,0,w,h,Color.white,true);
            viewport.gameObject.AddComponent<UnityEngine.UI.Mask>().showMaskGraphic=false;
            var content=Rect(viewport,"Content",0,0,w,0);
            content.anchorMin=new Vector2(0,1); content.anchorMax=new Vector2(1,1); content.pivot=new Vector2(.5f,1);
            content.sizeDelta=Vector2.zero;
            var layout=content.gameObject.AddComponent<UnityEngine.UI.VerticalLayoutGroup>();
            layout.childControlWidth=true; layout.childControlHeight=true; layout.childForceExpandHeight=false;
            layout.childForceExpandWidth=true; layout.spacing=12; layout.padding=new RectOffset(4,4,4,4);
            var fit=content.gameObject.AddComponent<UnityEngine.UI.ContentSizeFitter>(); fit.verticalFit=UnityEngine.UI.ContentSizeFitter.FitMode.PreferredSize;
            scroll.viewport=viewport; scroll.content=content; scroll.horizontal=false; scroll.vertical=true;
            scroll.movementType=UnityEngine.UI.ScrollRect.MovementType.Clamped; scroll.scrollSensitivity=32;
            AddRightScrollbar(scroll);
            return content;
        }
        public RectTransform Row(Transform content,float height)
        {
            var row=Rect(content,"Row",0,0,640,height);
            var layout=row.gameObject.AddComponent<UnityEngine.UI.LayoutElement>(); layout.preferredHeight=height;
            return row;
        }
    }
}
