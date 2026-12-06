using System;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
namespace Ohajiki
{
    // Called only by explicit smoke modes. Verify decoration does not intercept input.
    public static class UiSmokeChecks
    {
        public static void Validate(GameObject root)
        {
            if(UnityEngine.Object.FindObjectsByType<AudioSource>(FindObjectsSortMode.None).Length!=0)Fail("Unexpected audio source");
            if(!root.activeInHierarchy)Fail("Check must target the active screen");
            ValidatePlayerChrome(root.GetComponentInParent<PrototypeApp>());
            var battle=root.GetComponent<BattleView>();
            if(battle!=null && battle.OverlayVisible)root=root.transform.Find("Screen/Overlay").gameObject;
            var events=EventSystem.current;if(events==null)Fail("Missing EventSystem");
            var hits=new List<RaycastResult>();int tested=0;
            var upgradeAction=root.transform.Find("HomeScreen/PageContent/Button_強化") as RectTransform;
            foreach(var scroll in root.GetComponentsInChildren<ScrollRect>())
            {
                if(!scroll.vertical || scroll.content.rect.height<=scroll.viewport.rect.height+1)continue;
                var bar=scroll.verticalScrollbar;
                if(!bar || !bar.isActiveAndEnabled || !bar.handleRect || !bar.handleRect.gameObject.activeInHierarchy)
                    Fail("Missing visible scrollbar for overflowing list: "+scroll.name);
                var track=(RectTransform)bar.transform;
                Vector3 center=scroll.viewport.InverseTransformPoint(track.TransformPoint(track.rect.center));
                if(center.x<scroll.viewport.rect.xMax-1)
                    Fail("Scrollbar is not on the right edge of "+scroll.name);
            }
            foreach(var button in root.GetComponentsInChildren<UnityEngine.UI.Button>())
            {
                if(!button.gameObject.activeInHierarchy || !button.IsInteractable())continue;
                var rect=(RectTransform)button.transform;
                Vector2 point=RectTransformUtility.WorldToScreenPoint(null,rect.TransformPoint(rect.rect.center));
                if(point.x<0 || point.x>=Screen.width || point.y<0 || point.y>=Screen.height)continue;
                var scroll=button.GetComponentInParent<UnityEngine.UI.ScrollRect>();
                if(scroll!=null&&!RectTransformUtility.RectangleContainsScreenPoint(scroll.viewport,point,null))continue;
                hits.Clear();events.RaycastAll(new PointerEventData(events){position=point},hits);
                // The pinned enhancement button intentionally receives taps over partially scrolled cards.
                if(scroll && scroll.name=="OwnedSpiritGrid" && upgradeAction &&
                    RectTransformUtility.RectangleContainsScreenPoint(upgradeAction,point,null) &&
                    hits.Count>0 && hits[0].gameObject.transform.IsChildOf(upgradeAction))continue;
                if(hits.Count==0 || !hits[0].gameObject.transform.IsChildOf(button.transform))Fail("Button center blocked: "+button.name);
                tested++;
            }
            foreach(var text in root.GetComponentsInChildren<TMP_Text>())
                if(text.isTextOverflowing)Debug.LogWarning("UI OVERFLOW: "+text.text.Replace('\n',' '));
            Debug.Log($"UI CHECK: {tested} visible buttons raycast correctly, no audio sources, {Screen.width}x{Screen.height}");
        }

        static void ValidatePlayerChrome(PrototypeApp app)
        {
            var ornaments=app.GetComponentsInChildren<Image>().Where(i=>i.name=="HomeHeaderOrnaments" && i.isActiveAndEnabled).ToArray();
            var movie=app.Hub!=null?app.Hub.GachaMovie:null;
            var enhancement=app.Hub!=null?app.Hub.transform.Find("HomeScreen/EnhancementMovie") as RectTransform:null;
            bool enhancing=enhancement!=null && enhancement.gameObject.activeInHierarchy;
            var drawConfirmation=app.Hub!=null && app.Hub.Page==HubPage.Banner
                ? app.Hub.GetComponentsInChildren<RectTransform>().FirstOrDefault(t=>t.name=="Confirmation" && app.Hub.HasFullScreenModal)
                : null;
            bool shopResult=app.Hub!=null && app.Hub.GetComponentsInChildren<RectTransform>().Any(t=>t.name=="ShopResult");
            var nameEntry=app.Hub!=null?app.Hub.GetComponentsInChildren<RectTransform>().FirstOrDefault(t=>t.name=="RequiredPlayerName"):null;
            if(nameEntry!=null)
            {
                var hiddenHeader=app.GetComponentInChildren<PlayerStatusHeader>(true);
                if(hiddenHeader==null || ornaments.Length!=0 || hiddenHeader.GetComponentsInChildren<Graphic>().Any(g=>g.isActiveAndEnabled))
                    Fail("First-time name entry must hide all account header graphics");
                var targets=hiddenHeader.GetComponentsInChildren<Button>(true);
                if(targets.Length==0)Fail("Cannot verify header hit areas during first-time name entry");
                var results=new List<RaycastResult>();
                foreach(var target in targets)
                {
                    var rect=(RectTransform)target.transform;
                    Vector2 position=RectTransformUtility.WorldToScreenPoint(null,rect.TransformPoint(rect.rect.center));
                    EventSystem.current.RaycastAll(new PointerEventData(EventSystem.current){position=position},results);
                    if(results.Any(hit=>hit.gameObject.transform.IsChildOf(hiddenHeader.transform)))
                        Fail("Hidden header intercepts first-time name entry at "+target.name);
                }
                return;
            }
            if(app.Battle!=null || app.Title!=null || drawConfirmation!=null || movie!=null || shopResult || enhancing)
            {
                if(ornaments.Length!=0 || app.GetComponentsInChildren<RectTransform>().Any(t=>t.name=="Footer"))
                    Fail("Full-screen presentations must hide the account header and home navigation");
                if(app.Battle!=null)ValidateFullScreen((RectTransform)app.Battle.View.transform.Find("Screen"));
                if(enhancing)ValidateFullScreen(enhancement);
                if(drawConfirmation!=null)ValidateFullScreen(drawConfirmation);
                if(app.Title!=null)
                {
                    var title=(RectTransform)app.Title.transform.Find("TitleScreen/TitleContent");
                    ValidateFullScreen(title);
                    var start=(RectTransform)title.Find("Button_TAP TO START");
                    if(start.rect.size!=title.rect.size)Fail("Title start surface must use the full screen");
                }
                if(movie!=null)
                {
                    bool result=movie.Phase==SummonPhase.Reveal;
                    var surface=(RectTransform)movie.transform.Find(result?"Summon reveal":"3D summon film");
                    if(!surface.gameObject.activeInHierarchy)Fail("Missing visible summon surface during "+movie.Phase);
                    ValidateFullScreen((RectTransform)movie.transform);
                    ValidateFullScreen(surface);
                }
                return;
            }
            if(ornaments.Length!=1)Fail("Expected one visible player header, found "+ornaments.Length);
            var art=ornaments[0];
            if(art.sprite!=Resources.Load<Sprite>("UI/HomeScreen/HomeLacquerHeader") || !art.sprite || art.raycastTarget)
                Fail("Player header artwork is missing or intercepts input");
            var corners=new Vector3[4];art.rectTransform.GetWorldCorners(corners);
            if(corners.Any(p=>p.x<-.5f || p.y<-.5f || p.x>Screen.width+.5f || p.y>Screen.height+.5f))
                Fail("Player header is outside the visible screen");

            var header=art.transform.parent;
            var labels=header.GetComponentsInChildren<TMP_Text>();
            var session=app.Session;
            void Readout(string name,string value)
            {
                var text=labels.Single(t=>t.name==name);
                text.ForceMeshUpdate();
                if(text.text!=value || text.isTextOverflowing || !text.textInfo.characterInfo.Any(c=>c.isVisible))
                    Fail($"Header {name} should display '{value}', currently '{text.text}'");
            }
            Readout("PlayerName",session.PlayerName??"名前");
            Readout("RankValue",session.Progress.Rank.ToString());
            Readout("MedalValue",session.Progress.Coins.ToString("N0"));
            Readout("GemValue",session.Gems.ToString("N0"));
            var energy=labels.Single(t=>t.name=="EnergyValue");
            var gauge=header.GetComponentsInChildren<Image>().Single(i=>i.name=="EnergyFill");
            var labelCenter=energy.rectTransform.TransformPoint(energy.rectTransform.rect.center);
            energy.ForceMeshUpdate();
            if(string.Concat(energy.text.Where(c=>!char.IsWhiteSpace(c)))!=$"{session.Energy}/{session.MaximumEnergy}" ||
                Mathf.Abs(gauge.fillAmount-Mathf.Clamp01((float)session.Energy/session.MaximumEnergy))>.001f ||
                !gauge.rectTransform.rect.Contains(gauge.rectTransform.InverseTransformPoint(labelCenter)) || energy.isTextOverflowing)
                Fail("Player header must show the current energy fraction inside the gauge");
            bool allowInput=app.Hub!=null && app.Hub.isActiveAndEnabled && !app.Hub.HasModal;
            var hits=new List<RaycastResult>();
            foreach(var button in header.GetComponentsInChildren<Button>())
            {
                var rect=(RectTransform)button.transform;
                var pointer=new PointerEventData(EventSystem.current) {
                    position=RectTransformUtility.WorldToScreenPoint(null,rect.TransformPoint(rect.rect.center))
                };
                hits.Clear();
                EventSystem.current.RaycastAll(pointer,hits);
                bool receives=button.IsInteractable() && hits.Count>0 && hits[0].gameObject.GetComponentInParent<Button>()==button;
                if(receives!=allowInput)Fail("Unexpected input state for "+button.name);
            }
        }
        static void ValidateFullScreen(RectTransform screen)
        {
            var bounds=new Vector3[4];
            screen.GetWorldCorners(bounds);
            float scale=Mathf.Min(Screen.width/720f,Screen.height/1280f);
            var size=new Vector2(720,1280)*scale;
            var origin=(new Vector2(Screen.width,Screen.height)-size)*.5f;
            if(Vector2.Distance(bounds[0],origin)>.5f || Vector2.Distance(bounds[2],origin+size)>.5f)
                Fail(screen.name+" must fill the entire centered 720 × 1280 play area");
        }
        static void Fail(string message){Debug.LogError("UI CHECK FAIL: "+message);Application.Quit(24);throw new InvalidOperationException(message);}
    }
}
