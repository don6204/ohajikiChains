using System;
using System.Collections;
using System.IO;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
namespace Ohajiki
{
    // Real player integration check, attached only with --gacha-smoke-test.
    public sealed class GachaSmoke : MonoBehaviour
    {
        PrototypeApp app;string directory;bool recording;int frame;float nextFrame;
        HubConfig calendarConfig;GachaBanner[] originalBanners,calendarBanners;
        public void Run(PrototypeApp owner){app=owner;StartCoroutine(Guard(Flow()));}
        void UseOpenCalendarFixture()
        {
            // This presentation smoke checks animation and purchase flow independently of authored release dates.
            calendarConfig=app.Session.Config;originalBanners=calendarConfig.banners;
            calendarBanners=originalBanners.Select(b=>{
                var copy=JsonUtility.FromJson<GachaBanner>(JsonUtility.ToJson(b));
                copy.availableFrom=copy.availableUntil=null;return copy;
            }).ToArray();
            calendarConfig.banners=calendarBanners;
        }
        void RestoreCalendarFixture()
        {
            if(calendarConfig!=null&&ReferenceEquals(calendarConfig.banners,calendarBanners))calendarConfig.banners=originalBanners;
            calendarConfig=null;originalBanners=calendarBanners=null;
        }
        void OnDisable(){recording=false;RestoreCalendarFixture();}
        IEnumerator Guard(IEnumerator flow)
        {
            while(true)
            {
                object next;
                try{if(!flow.MoveNext())yield break;next=flow.Current;}
                catch(Exception e){RestoreCalendarFixture();Debug.LogError("GACHA SMOKE FAIL: "+e);Application.Quit(25);yield break;}
                yield return next;
            }
        }
        void Require(bool value,string label){if(!value)throw new InvalidOperationException(label);}
        void Click(string title)
        {
            var button=app.Hub.GetComponentsInChildren<UnityEngine.UI.Button>().LastOrDefault(b=>b.IsInteractable() &&
                (b.name=="Button_"+title || b.GetComponentsInChildren<TMP_Text>().Any(t=>t.text==title)));
            Require(button!=null,"Button missing: "+title);button.onClick.Invoke();
        }
        IEnumerator Capture(string name)
        {
            yield return new WaitForEndOfFrame();UiSmokeChecks.Validate(app.Hub.gameObject);
            ScreenCapture.CaptureScreenshot(Path.Combine(directory,name+".png"));yield return null;
        }
        void Update()
        {
            if(recording && Time.unscaledTime>=nextFrame)
            {nextFrame=Time.unscaledTime+.05f;ScreenCapture.CaptureScreenshot(Path.Combine(directory,"Frames",(frame++).ToString("D3")+".png"));}
        }
        void OpenBanner(int index){app.Hub.Navigate(HubPage.Gacha);Click(app.Session.Config.banners[index].title);}
        int Copies()=>Enumerable.Range(0,app.Session.Config.catalog.Length).Sum(app.Session.Copies);
        void VerifyHiddenResult(GachaSequence movie)
        {
            var catalog=app.Session.Config.catalog;
            Require(movie.Stage.MovieCamera.isActiveAndEnabled && movie.GetComponent<UnityEngine.UI.Image>().color.a==1f,
                "summon film covers the banner");
            var world=movie.Stage.MovieCamera.transform.parent;
            int rarity=catalog[movie.Receipt.SpiritIds[movie.RevealIndex]].rarity;
            var capsule=world.Find("Patterned summon capsule");
            Require(capsule.gameObject.activeInHierarchy && capsule.GetComponent<Renderer>().sharedMaterial.GetFloat("_CapsulePattern")==1,
                "same patterned capsule for every draw");
            var orb=world.Find("Spirit orb");
            if(movie.Phase==SummonPhase.Drop || movie.Phase==SummonPhase.Release) VerifyOrb(orb,rarity);
            else Require(!orb.gameObject.activeInHierarchy,"rarity remains hidden before tap");
            var materials=world.GetComponentsInChildren<Renderer>().Where(r=>r.enabled).SelectMany(r=>r.sharedMaterials);
            var textures=catalog.Where(s=>s.portrait!=null).Select(s=>(Texture)s.portrait.texture).ToHashSet();
            Require(!materials.Any(m=>m!=null && textures.Contains(m.mainTexture)),"no character texture in the 3D summon film");
            var images=movie.GetComponentsInChildren<UnityEngine.UI.Image>().Where(i=>i.enabled && i.sprite!=null);
            Require(!images.Any(i=>textures.Contains(i.sprite.texture)),"no character artwork in the summon overlay");
            var labels=movie.GetComponentsInChildren<TMP_Text>().Where(t=>t.enabled);
            Require(!labels.Any(t=>catalog.Any(s=>!string.IsNullOrEmpty(s.displayName) && t.text.Contains(s.displayName))),
                "no character name before reveal");
        }
        void VerifyOrb(Transform orb,int rarity)
        {
            var renderer=orb.GetComponent<Renderer>();
            Require(renderer.enabled && orb.gameObject.activeInHierarchy,"visible summon orb");
            var material=renderer.sharedMaterial;
            Color tint=material.GetColor("_BaseColor");
            bool correct=rarity switch
            {
                1=>tint.g<tint.r*.60f && tint.b<tint.g*.85f,
                2 or 3=>Mathf.Max(tint.r,tint.g,tint.b)-Mathf.Min(tint.r,tint.g,tint.b)<.2f &&
                         tint.r>.45f && tint.r<.9f,
                4=>tint.g>=tint.r*.60f && tint.r>tint.g && tint.b<tint.g*.5f,
                5=>Mathf.Min(tint.r,tint.g,tint.b)>.9f && material.GetFloat("_Glow")>.2f,
                _=>false
            };
            Require(correct,$"summon orb color for ★{rarity}, got {tint}");
            var halo=orb.Find("White orb halo");
            bool emitting=halo && halo.gameObject.activeInHierarchy && halo.GetComponent<Renderer>().enabled;
            Require(emitting==(rarity==5),$"white halo visibility for ★{rarity}");
        }
        void VerifyReward(Transform panel,GachaReceipt receipt,int index)
        {
            var catalog=app.Session.Config.catalog;
            var spirit=catalog[receipt.SpiritIds[index]];
            string name=spirit.displayName+(receipt.Quantities[index]>1?" ×"+receipt.Quantities[index]:"");
            Require(panel!=null && panel.gameObject.activeInHierarchy &&
                panel.GetComponentsInChildren<TMP_Text>().Any(t=>t.isActiveAndEnabled && t.text==name),
                "result displays the committed spirit at index "+index);
            var visibleArt=panel.GetComponentsInChildren<UnityEngine.UI.Image>()
                .Where(i=>i.enabled && i.sprite!=null && catalog.Any(s=>s.portrait==i.sprite)).Select(i=>i.sprite).ToArray();
            Require(spirit.portrait==null?visibleArt.Length==0:visibleArt.Length==1 && visibleArt[0]==spirit.portrait,
                "result artwork matches the committed spirit at index "+index);
        }
        void VerifySummary(GachaReceipt receipt)
        {
            var hub=app.Hub;
            Require(hub.Page==HubPage.GachaResult && !hub.HasModal && hub.GachaMovie==null,"ten results opened in the hub");
            var grid=hub.GetComponentsInChildren<RectTransform>().Single(t=>t.name=="Ten summon results");
            Require(grid.childCount==10,"ten visible result cards");
            for(int i=0;i<receipt.SpiritIds.Count;i++)
            {
                var card=grid.Find("Result "+i);
                var spirit=app.Session.Config.catalog[receipt.SpiritIds[i]];
                var texts=card.GetComponentsInChildren<TMP_Text>().Select(t=>t.text).ToArray();
                Require(texts.Contains(new string('★',spirit.rarity)) && !texts.Any(t=>t.Contains(spirit.displayName)),
                    "result shows rarity without a name at index "+i);
                Require(receipt.Quantities[i]==1 || texts.Contains("×"+receipt.Quantities[i]),"result quantity at index "+i);
                var face=card.GetComponentInChildren<UnityEngine.UI.RectMask2D>();
                Require(spirit.portrait ? face && face.GetComponentInChildren<UnityEngine.UI.Image>().sprite==spirit.portrait : !face,
                    "result uses the drawn spirit's face crop at index "+i);
                Require(card.GetComponent<SpiritProfileHold>()!=null,"each result can open details");
            }
            UiSmokeChecks.Validate(hub.gameObject);
        }
        IEnumerator Flow()
        {
            directory=Path.GetFullPath(Path.Combine(Application.dataPath,"..","SmokeGacha"));Directory.CreateDirectory(directory);Directory.CreateDirectory(Path.Combine(directory,"Frames"));
            yield return new WaitForSeconds(.8f);
            // Initialize the hidden player's swap chain before collecting visual evidence.
            Screen.SetResolution(480,800,FullScreenMode.Windowed);yield return new WaitForSeconds(.3f);
            Screen.SetResolution(540,960,FullScreenMode.Windowed);yield return new WaitForSeconds(.3f);
            var session=app.Session;var hub=app.Hub;
            UseOpenCalendarFixture();
            OpenBanner(0);hub.RequestGacha(10);Require(hub.GachaMovie==null && session.Gems==0,"insufficient gems no movie");
            Require(hub.HasModal,"insufficient gems show a dialog");
            yield return Capture("00-insufficient");
            Click("宝石購入へ");
            Require(hub.Page==HubPage.Shop,"opens gem purchases");
            Require(session.Shop.Confirm(session.Shop.Prepare("gems_180",out _),out _),"fund through simulated purchase");
            OpenBanner(0);
            int first=hub.FeaturedSpiritId;yield return new WaitForSeconds(5.3f);
            Require(hub.FeaturedSpiritId!=first,"five second featured rotation");yield return Capture("01-banner");
            int gems=session.Gems,copies=Copies();
            Click("GachaSingle");Require(hub.HasModal && hub.GachaMovie==null,"single draw opens confirmation");
            yield return Capture("02-confirm");Click("いいえ");
            Require(session.Gems==gems && Copies()==copies && !session.FirstSingleUsed(0),"cancel preserves currency and discount");
            yield return new WaitForEndOfFrame();
            Require(!hub.HasModal && hub.Page==HubPage.Banner && hub.transform.Find("HomeScreen/Footer").gameObject.activeInHierarchy,
                "cancel restores the banner and footer");
            UiSmokeChecks.Validate(hub.gameObject);
            Click("GachaSingle");
            var confirmation=hub.GetComponentsInChildren<UnityEngine.UI.Button>().Last(b=>b.IsInteractable() && b.name=="Button_はい");
            confirmation.onClick.Invoke();confirmation.onClick.Invoke();recording=true;
            var movie=hub.GachaMovie;Require(movie!=null && session.Gems==gems-1 && Copies()==copies+1,"single committed once");
            VerifyHiddenResult(movie);
            yield return new WaitForEndOfFrame();
            UiSmokeChecks.Validate(hub.gameObject);
            Vector3 cameraBefore=movie.Stage.MovieCamera.transform.position;
            yield return new WaitForSeconds(1.3f);yield return Capture("03-3d-approach");
            Require(movie.Stage.Target.IsCreated() && movie.Stage.MovieCamera.transform.position!=cameraBefore,"3D camera renders and moves");
            float deadline=Time.realtimeSinceStartup+12;
            while(movie.Phase!=SummonPhase.AwaitTap && Time.realtimeSinceStartup<deadline)yield return null;
            yield return new WaitForSeconds(.5f);
            Require(movie.Phase==SummonPhase.AwaitTap,"waits for tap");
            VerifyHiddenResult(movie);
            yield return Capture("03b-tap");
            float waitingCameraY=movie.Stage.MovieCamera.transform.position.y;
            Click("タップ！");
            Require(movie.Phase==SummonPhase.Drop,"drop phase");yield return new WaitForSeconds(.7f);yield return Capture("04-3d-drop");
            Require(movie.Stage.MovieCamera.transform.position.y<waitingCameraY,"camera follows the dispensed orb down");
            VerifyHiddenResult(movie);
            while(movie.Phase!=SummonPhase.Release && Time.realtimeSinceStartup<deadline)yield return null;
            Require(movie.Phase==SummonPhase.Release,"release phase");yield return new WaitForSeconds(.25f);yield return Capture("05-release");
            VerifyHiddenResult(movie);
            while(movie.Phase!=SummonPhase.Reveal && Time.realtimeSinceStartup<deadline)yield return null;
            Require(movie.Phase==SummonPhase.Reveal,"single reveal");yield return new WaitForSeconds(.7f);yield return Capture("06-reveal");
            VerifyReward(movie.transform.Find("Summon reveal"),movie.Receipt,0);
            movie.Skip();movie.Skip();Require(session.Gems==gems-1 && Copies()==copies+1,"skip cannot grant twice");
            recording=false;movie.Next();yield return null;yield return null;
            Require(hub.Page==HubPage.Gacha && !hub.HasModal,"single returns gacha home");
            Require(FindObjectsByType<GachaStage3D>(FindObjectsSortMode.None).Length==0,"3D stage teardown");
            yield return Capture("06a-gacha-return");
            Require(hub.transform.Find("HomeScreen/Footer").gameObject.activeInHierarchy,"navigation returns after a summon result");
            OpenBanner(1);Require(session.GachaCost(1,1)==1 && session.GachaCost(0,1)==5,"first discount is per banner");
            gems=session.Gems;copies=Copies();Click("GachaTen");
            Require(hub.HasModal && hub.GachaMovie==null && session.Gems==gems && Copies()==copies,"ten draw waits for confirmation");
            yield return Capture("06a-ten-confirm");Click("はい");movie=hub.GachaMovie;
            Require(session.Gems==gems-49 && Copies()==copies+10 && movie.Receipt.Bonus==1,"ten paid and bonus committed once");
            var tenReceipt=movie.Receipt;
            int summonTaps=0;
            for(int index=0;index<10;index++)
            {
                if(index==1)
                {
                    Require(movie.Phase==SummonPhase.Drop,"next spirit drops immediately after its predecessor's reveal");
                    yield return Capture("06b-next-summon");
                }
                deadline=Time.realtimeSinceStartup+10;
                SummonPhase? checkedPhase=null;
                while(movie.Phase!=SummonPhase.Reveal && Time.realtimeSinceStartup<deadline)
                {
                    if(checkedPhase!=movie.Phase){VerifyHiddenResult(movie);checkedPhase=movie.Phase;}
                    if(movie.Phase==SummonPhase.AwaitTap)
                    {
                        Require(index==0 && summonTaps==0,"tap is requested only for the first spirit");
                        Click("タップ！");
                        summonTaps++;
                    }
                    yield return null;
                }
                Require(movie.Phase==SummonPhase.Reveal && movie.RevealIndex==index,"ten individual reveal "+index);
                yield return new WaitForSeconds(.5f);
                VerifyReward(movie.transform.Find("Summon reveal"),movie.Receipt,index);
                movie.Next();
            }
            Require(summonTaps==1,"one summon tap for the entire ten-draw sequence");
            yield return Capture("07-ten-results");
            VerifySummary(tenReceipt);
            var card=hub.GetComponentsInChildren<SpiritProfileHold>().Last();
            var pointer=new PointerEventData(EventSystem.current){button=PointerEventData.InputButton.Left,eligibleForClick=true};
            ExecuteEvents.Execute(card.gameObject,pointer,ExecuteEvents.pointerDownHandler);
            ExecuteEvents.Execute(card.gameObject,pointer,ExecuteEvents.pointerUpHandler);
            Require(hub.Page==HubPage.GachaResult,"short tap stays on summary");
            ExecuteEvents.Execute(card.gameObject,pointer,ExecuteEvents.pointerDownHandler);
            yield return new WaitForSecondsRealtime(app.Master.battle.longPressSeconds+.2f);
            Require(hub.Page==HubPage.SpiritProfile && !pointer.eligibleForClick &&
                hub.GetComponentsInChildren<TMP_Text>().Any(t=>t.text==session.Config.catalog[tenReceipt.SpiritIds.Last()].displayName),
                "holding the last result opens its profile");
            Click("ProfileTap");
            yield return null;
            VerifySummary(tenReceipt);
            Require(session.Gems==gems-49 && Copies()==copies+10,"next never rerolls");Click("ホーム");yield return null;
            Require(hub.Page==HubPage.Home,"footer returns home directly from ten results");
            OpenBanner(2);gems=session.Gems;copies=Copies();hub.RequestGacha(10);Click("はい");movie=hub.GachaMovie;
            VerifyHiddenResult(movie);
            tenReceipt=movie.Receipt;
            movie.Skip();movie.Skip();yield return null;
            VerifySummary(tenReceipt);
            Require(session.Gems==gems-49 && Copies()==copies+10,"ten skip unchanged receipt");yield return Capture("08-ten-skip");Click("つぎへ");yield return null;
            Require(hub.Page==HubPage.Gacha && !hub.HasModal,"ten skip returns to gacha menu");
            UiSmokeChecks.Validate(hub.gameObject);
            Click("ホーム");Require(hub.Page==HubPage.Home,"footer can navigate home after ten-summon summary");
            OpenBanner(0);gems=session.Gems;hub.RequestGacha(1);Click("はい");movie=hub.GachaMovie;
            VerifyHiddenResult(movie);
            movie.Skip();Require(movie.Phase==SummonPhase.Reveal,"single skip reaches stage four");yield return new WaitForSeconds(.5f);
            VerifyReward(movie.transform.Find("Summon reveal"),movie.Receipt,0);
            movie.Next();yield return null;
            OpenBanner(0);gems=session.Gems;hub.RequestGacha(1);Click("はい");
            app.EnterBattle();yield return null;yield return null;yield return null;
            Require(session.Gems==gems-5,"interruption retains one committed draw");
            Require(FindObjectsByType<GachaStage3D>(FindObjectsSortMode.None).Length==0,"interrupt destroys stage");
            app.ReturnHome();yield return null;yield return null;
            // Guarantee one comparable film screenshot per tier using only the cloned smoke banner.
            var testBanner=calendarBanners[0];
            testBanner.rarityWeights=Array.Empty<int>();
            for(int rarity=1;rarity<=5;rarity++)
            {
                int spirit=Array.FindIndex(session.Config.catalog,s=>s.rarity==rarity);
                Require(spirit>=0,"missing test spirit for ★"+rarity);
                testBanner.pool=new[]{new GachaEntry{spiritIndex=spirit,weight=1,quantity=1}};
                OpenBanner(0);Click("GachaSingle");Click("はい");movie=hub.GachaMovie;
                Require(movie.Receipt.SpiritIds[0]==spirit,"fixed-tier test draw");
                yield return new WaitForSeconds(1.3f);
                VerifyHiddenResult(movie);
                yield return Capture("orb-star-"+rarity);
                movie.Skip();yield return new WaitForSeconds(.6f);movie.Next();yield return null;
            }
            yield return null;
            Require(FindObjectsByType<AudioSource>(FindObjectsSortMode.None).Length==0,"silent summon");
            Require(FindObjectsByType<Camera>(FindObjectsSortMode.None).Count(c=>c.targetTexture!=null)==0,"no render camera leak");
            RestoreCalendarFixture();
            Debug.Log("GACHA SMOKE PASS: single and ten-draw confirmations, full-screen film and individual reveals, all five orb rarities, one summon tap per ten draws, ten-result face grid without names, hold to inspect and return, shared header and navigation, both skip modes, correct balance and rewards, interruption cleanup, no audio sources.");
            Application.Quit(0);
        }
    }
}
