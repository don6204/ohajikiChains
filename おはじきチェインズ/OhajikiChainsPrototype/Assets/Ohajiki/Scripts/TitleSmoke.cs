using System;
using System.Collections;
using System.IO;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;

namespace Ohajiki
{
    // Explicit validation mode. Never attached during normal startup.
    public sealed class TitleSmoke : MonoBehaviour
    {
        PrototypeApp app;
        string output;
        public void Run(PrototypeApp owner){app=owner;StartCoroutine(Guard(Flow()));}
        IEnumerator Guard(IEnumerator flow)
        {
            while(true)
            {
                object next;
                try {if(!flow.MoveNext())yield break;next=flow.Current;}
                catch(Exception e){Debug.LogError("TITLE SMOKE FAIL: "+e);Application.Quit(25);yield break;}
                yield return next;
            }
        }
        static void Require(bool condition,string message){if(!condition)throw new InvalidOperationException(message);}
        UnityEngine.UI.Button Button(string name)=>app.Title.GetComponentsInChildren<UnityEngine.UI.Button>().Single(b=>b.name=="Button_"+name);
        UnityEngine.UI.Button HubButton(string name)=>app.Hub.GetComponentsInChildren<UnityEngine.UI.Button>().Single(b=>b.name=="Button_"+name);
        void Click(UnityEngine.UI.Button button)
        {
            ExecuteEvents.Execute(button.gameObject,new PointerEventData(EventSystem.current){button=PointerEventData.InputButton.Left},ExecuteEvents.pointerClickHandler);
        }
        void Capture(string name)
        {
            var root=app.Title!=null?app.Title.gameObject:app.Hub.gameObject;
            UiSmokeChecks.Validate(root);
            Require(FindObjectsByType<EventSystem>(FindObjectsSortMode.None).Length==1,"one active EventSystem");
            Require(!root.GetComponentsInChildren<TMP_Text>().Any(t=>t.isTextOverflowing),"no clipped title/modal text");
            ScreenCapture.CaptureScreenshot(Path.Combine(output,name+".png"));
        }

        void CheckInsertionBar(TMP_InputField field,int precedingCharacter)
        {
            field.ForceLabelUpdate();
            Canvas.ForceUpdateCanvases();
            var caret=field.GetComponentInChildren<TMP_SelectionCaret>();
            Require(caret!=null && !caret.canvasRenderer.cull,"active, unclipped profile caret");
            var mesh=caret.canvasRenderer.GetMesh();
            Require(mesh!=null && mesh.vertexCount==4,"caret renders a single vertical quad");
            var bounds=mesh.bounds;
            var color=mesh.colors32[0];
            Require(bounds.size.x>=1f && bounds.size.y>bounds.size.x*2 && color.a>180 &&
                (color.r+color.g+color.b)/3<165,"legible insertion bar");
            var label=field.textComponent;
            var viewport=field.textViewport;
            Vector3 InViewport(Transform source,Vector3 point)=>viewport.InverseTransformPoint(source.TransformPoint(point));
            var character=label.textInfo.characterInfo[Mathf.Max(0,precedingCharacter)];
            var glyph=label.textInfo.meshInfo[character.materialReferenceIndex].vertices;
            var glyphBottom=InViewport(label.rectTransform,glyph[character.vertexIndex]);
            var glyphTop=InViewport(label.rectTransform,glyph[character.vertexIndex+2]);
            var caretBottom=InViewport(caret.rectTransform,bounds.min);
            var caretTop=InViewport(caret.rectTransform,bounds.max);
            float expectedX=InViewport(label.rectTransform,new Vector3(precedingCharacter<0?character.origin:character.xAdvance,0)).x;
            Require(Mathf.Abs(caretBottom.x-expectedX)<1f,
                $"caret X in viewport {caretBottom.x:F1}, expected {expectedX:F1} beside '{character.character}'");
            float bottom=Mathf.Max(glyphBottom.y,caretBottom.y,viewport.rect.yMin);
            float top=Mathf.Min(glyphTop.y,caretTop.y,viewport.rect.yMax);
            float minHeight=Mathf.Min(glyphTop.y-glyphBottom.y,caretTop.y-caretBottom.y);
            Require(character.isVisible && minHeight>0 && top-bottom>=minHeight*.60f,
                $"caret misses visible glyph '{character.character}' in viewport: caret Y [{caretBottom.y:F1}, {caretTop.y:F1}], glyph Y [{glyphBottom.y:F1}, {glyphTop.y:F1}], viewport Y [{viewport.rect.yMin:F1}, {viewport.rect.yMax:F1}]");
        }

        IEnumerator CheckJapaneseInput(string screenshot)
        {
            var field=app.Hub.GetComponentInChildren<TMP_InputField>();
            var module=EventSystem.current.currentInputModule;
            var original=module.inputOverride;
            var ime=module.gameObject.AddComponent<SmokeCompositionInput>();
            module.inputOverride=ime;
            try
            {
                field.Select();field.ActivateInputField();
                yield return null;yield return null;
                Require(field.isFocused,"profile text field has keyboard focus");
                field.text="<b>海</b>";field.ForceLabelUpdate();
                Canvas.ForceUpdateCanvases();
                Require(field.textComponent.GetParsedText().TrimEnd('\u200B')==field.text,"typed markup stays literal");
                field.text="海空";field.ForceLabelUpdate();
                Canvas.ForceUpdateCanvases();
                field.stringPosition=0;
                CheckInsertionBar(field,-1);
                field.stringPosition=2;
                CheckInsertionBar(field,1);
                field.ProcessEvent(Event.KeyboardEvent("left"));
                Require(field.stringPosition==1,"left arrow moves inside Japanese text");
                CheckInsertionBar(field,0);
                ime.Preedit="ああ";
                field.ForceLabelUpdate();
                yield return new WaitForEndOfFrame();
                Require(field.text=="海空" && field.textComponent.GetParsedText().TrimEnd('\u200B')=="海ああ空",
                    $"IME preedit renders in place: reading={EventSystem.current.currentInputModule.input.compositionString} text={field.text} glyphs={field.textComponent.GetParsedText()} focused={field.isFocused}");
                CheckInsertionBar(field,2);
                ScreenCapture.CaptureScreenshot(Path.Combine(output,screenshot+".png"));
                yield return null;
                ime.Preedit="";
                field.ForceLabelUpdate();
                field.ProcessEvent(new Event {type=EventType.KeyDown,character='愛'});
                Require(field.text=="海愛空","IME commit inserts once at the selected position");
            }
            finally
            {
                module.inputOverride=original;
                Destroy(ime);
            }
        }
        IEnumerator Flow()
        {
            output=Path.GetFullPath(Path.Combine(Application.dataPath,"..","SmokeTitle"));Directory.CreateDirectory(output);
            yield return new WaitForSeconds(.8f);
            var session=app.Session;int energy=session.Energy;
            Require(app.Title!=null && app.Hub==null && app.Battle==null,"starts at title only");
            Require(app.Title.GetComponentsInChildren<TMP_Text>().Any(label => label.text == "Ver. " + Application.version),
                "title displays the built player version");
            Require(TitleView.SocialUrl=="https://x.com/don_kng68","specified X destination");
            Capture("01-title");yield return null;
            Screen.SetResolution(480,800,FullScreenMode.Windowed);yield return new WaitForSeconds(.4f);
            Capture("02-title-480x800");yield return null;
            Screen.SetResolution(720,900,FullScreenMode.Windowed);yield return new WaitForSeconds(.4f);
            Capture("03-title-720x900");yield return null;
            for(int i=0;i<2;i++)
            {
                Click(Button("バックアップ連携"));yield return null;
                Require(app.Title.HasBackupPanel && !Button("TAP TO START").IsInteractable(),"backup blocks start");
                Require(!Button("Apple ID 連携").IsInteractable() && !Button("Google 連携").IsInteractable(),"link providers disabled");
                Click(Button("Apple ID 連携"));Click(Button("Google 連携"));Click(Button("TAP TO START"));
                app.Title.BeginStart();
                Require(app.Title.HasBackupPanel && !app.Title.IsStarting && app.Hub==null,"modal cannot accidentally start");
                Capture("04-backup-"+i);yield return null;
                Click(Button("閉じる"));yield return null;
                Require(!app.Title.HasBackupPanel && Button("TAP TO START").IsInteractable(),"close restores title");
            }
            Screen.SetResolution(540,960,FullScreenMode.Windowed);yield return new WaitForSeconds(.4f);
            Click(Button("バックアップ連携"));yield return null;Capture("05-backup");yield return null;
            Click(Button("閉じる"));yield return null;
            var start=Button("TAP TO START");Click(start);Click(start);
            Require(app.Title.IsStarting && app.Hub==null,"start transition precedes home");
            UiSmokeChecks.Validate(app.Title.gameObject);
            yield return new WaitForSeconds(.65f);
            Require(app.Title==null && app.Hub!=null && app.Hub.Page==HubPage.Home,"tap reaches home");
            Require(FindObjectsByType<TitleView>(FindObjectsSortMode.None).Length==0,"title disposed");
            app.StartGame();
            Require(FindObjectsByType<HubView>(FindObjectsSortMode.None).Length==1,"duplicate tap cannot create extra hub");
            Require(app.Session==session && session.Energy==energy,"title does not reset session or spend energy");
            Require(app.Hub.HasModal && !session.HasPlayerName,"name is required on first entry");
            Capture("06a-name-open");yield return null;
            // TMP reads composition and controls the native IME through uGUI's BaseInput.
            var nativeInput=EventSystem.current.currentInputModule.input;
            Require(nativeInput.imeCompositionMode==IMECompositionMode.On,"native IME enabled for name entry");
            if(Environment.GetCommandLineArgs().Contains("--verify-windows-ime"))
            {
                var field=app.Hub.GetComponentInChildren<TMP_InputField>();
                Debug.Log("WINDOWS IME READY");
                string probe=Environment.GetEnvironmentVariable("OHAJIKI_IME_TEST_TRACE");
                void Trace(string entry){if(!string.IsNullOrEmpty(probe))File.AppendAllText(probe,entry+Environment.NewLine);}
                Trace("ready");
                string committed=field.text;
                string previous="";
                bool sawReading=false;
                float deadline=Time.realtimeSinceStartup+90f;
                while(field.text!="日本" && Time.realtimeSinceStartup<deadline)
                {
                    string composition=nativeInput.compositionString??"";
                    if(committed!=field.text){committed=field.text;Trace("text="+committed);}
                    if(composition!=previous)
                    {
                        Debug.Log("WINDOWS IME PREEDIT: "+composition);
                        Trace("reading="+composition);
                        previous=composition;
                        if(composition=="にほん")sawReading=true;
                    }
                    yield return null;
                }
                Trace("final="+field.text);
                Require(sawReading && field.text=="日本","Windows IME reading and converted text");
                Debug.Log("WINDOWS IME CONVERSION PASS");
                field.text="";
            }
            Click(HubButton("冒険をはじめる"));yield return null;
            Require(app.Hub.HasModal && !session.HasPlayerName,"empty name is rejected");
            app.EnterBattle();Require(app.Battle==null,"cannot battle before entering name");
            Capture("06a-name-required");yield return null;
            var nameInput=CheckJapaneseInput("06b-name-ime");
            while(nameInput.MoveNext())yield return nameInput.Current;
            var profileName=app.Hub.GetComponentInChildren<TMP_InputField>();
            const string fullName="一二三四五六七八九十甲乙";
            profileName.text=fullName;
            Require(!app.Hub.GetComponentsInChildren<TMP_Text>().Any(t=>t.text=="12文字以上は入力出来ません。"),"12 characters fit");
            profileName.stringPosition=fullName.Length;
            profileName.ProcessEvent(new Event {type=EventType.KeyDown,character='丙'});
            yield return null;
            Require(profileName.text==fullName && app.Hub.GetComponentsInChildren<TMP_Text>().Any(t=>t.text=="12文字以上は入力出来ません。"),"13th character opens warning and preserves name");
            Capture("06c-name-limit");yield return null;
            Click(HubButton("冒険をはじめる"));yield return null;
            Require(app.Hub.HasModal && !session.HasPlayerName,"13-character name cannot be saved");
            Click(HubButton("OK"));yield return null;
            Require(profileName.text==fullName && profileName.IsInteractable(),"OK restores the editable 12-character name");
            Require(session.SetPlayerName("一二三四五六七八九十甲𠮷"),"12-character name with supplementary kanji");
            profileName.text="テスト冒険者";
            Click(HubButton("冒険をはじめる"));yield return null;
            Require(session.PlayerName=="テスト冒険者" && !app.Hub.HasModal,"name confirmation opens home");
            Capture("06-home");yield return null;
            app.EnterBattle();yield return new WaitForSeconds(.6f);
            Require(app.Battle!=null && !app.Battle.View.Feedback.DamageCounterVisible,"battle opens with hidden damage UI");
            app.ReturnHome();yield return new WaitForSeconds(.3f);
            Require(app.Title==null && app.Hub.Page==HubPage.Home,"battle returns to home");
            app.Hub.Navigate(HubPage.Settings);yield return null;
            Capture("07-settings");yield return null;
            Click(HubButton("プロフィール"));yield return null;
            Require(session.PlayerId==null && session.PlayerTitle==null,"undefined account ID/title remain null");
            Capture("08-profile");yield return null;
            Click(HubButton("Favorite_1"));yield return null;
            Click(HubButton("FavoriteSpirit_1"));yield return null;
            Require(session.Favorite(1)==1,"favorite selected from inventory");
            Click(HubButton("名前変更"));yield return null;
            var rename=app.Hub.GetComponentInChildren<TMP_InputField>();
            rename.text="改名テスト";Click(HubButton("保存"));yield return null;
            Require(session.PlayerName=="テスト冒険者","rename waits for confirmation");
            Require(app.Hub.GetComponentsInChildren<TMP_Text>().Any(t=>t.text=="名前を変更しますか？"),"rename confirmation is visible");
            Capture("08b-rename-confirm");yield return new WaitForEndOfFrame();yield return null;
            Click(HubButton("戻る"));yield return null;
            Require(app.Hub.GetComponentInChildren<TMP_InputField>().text=="改名テスト","cancel restores draft");
            Click(HubButton("保存"));yield return null;Click(HubButton("決定"));yield return null;
            Require(session.PlayerName=="改名テスト","confirmed name is saved");
            Click(HubButton("ひとこと変更"));yield return null;
            var greetingInput=CheckJapaneseInput("08a-greeting-ime");
            while(greetingInput.MoveNext())yield return greetingInput.Current;
            app.Hub.GetComponentInChildren<TMP_InputField>().text="チェインをつなごう！";
            Click(HubButton("保存"));yield return null;
            Require(session.Greeting=="チェインをつなごう！","greeting saved");
            Capture("09-profile-edited");yield return null;
            Click(HubButton("戻る"));yield return null;
            Click(HubButton("オプション"));yield return null;
            var sliders=app.Hub.GetComponentsInChildren<UnityEngine.UI.Slider>();
            Require(sliders.Length==3,"three volume channels");
            sliders.Single(s=>s.name=="Volume_BGM").value=37;
            Require(session.Volume(0)==37,"slider changes sound preference");
            yield return null;
            Require(app.GetComponents<AudioSource>().Length==0,"home has no temporary audio sources");
            Canvas.ForceUpdateCanvases();
            foreach(var slider in sliders)
            {
                float trackWidth=((RectTransform)slider.fillRect.parent).rect.width;
                Require(Mathf.Abs(slider.fillRect.rect.width-trackWidth*slider.normalizedValue)<.1f,"volume fill stays within its track and reflects the value");
            }
            Capture("10-options");yield return null;
            Click(HubButton("戻る"));yield return null;
            app.Hub.Navigate(HubPage.Home);yield return null;
            Click(HubButton("FavoriteNext"));yield return null;
            var featured=app.Hub.GetComponentsInChildren<UnityEngine.UI.Image>(true).Single(i=>i.name=="FeaturedPortrait" && i.gameObject.activeInHierarchy);
            Require(app.Hub.GetComponentsInChildren<TMP_Text>().Single(t=>t.name=="FeaturedName").text==session.Config.catalog[1].displayName &&
                featured.sprite==session.Config.catalog[1].portrait,"home cycles to the favorite's name and registered portrait");
            Capture("11-favorite-home");yield return null;
            app.Hub.Navigate(HubPage.Settings);yield return null;
            Click(HubButton("タイトルへ"));yield return null;
            Require(app.Title!=null && app.Hub==null && app.Session==session,"return to title preserves session");
            yield return new WaitForEndOfFrame();
            UiSmokeChecks.Validate(app.Title.gameObject);
            app.StartGame();yield return null;
            Require(!app.Hub.HasModal && session.Volume(0)==37,"name/options survive title round trip");
            yield return new WaitForEndOfFrame();
            UiSmokeChecks.Validate(app.Hub.gameObject);
            Require(app.Hub.transform.Find("HomeScreen/Footer").gameObject.activeInHierarchy,"home navigation returns after title");
            app.Hub.Navigate(HubPage.Settings);yield return null;
            Click(HubButton("アカウント初期化"));yield return null;
            Click(HubButton("戻る"));yield return null;
            Require(app.Session==session && session.PlayerName=="改名テスト","reset cancellation preserves progress");
            Click(HubButton("アカウント初期化"));yield return null;
            Click(HubButton("決定"));yield return null;
            Require(app.Title!=null && app.Hub==null && app.Session!=session,"confirmed reset returns to title");
            Require(!app.Session.HasPlayerName && app.Session.Volume(0)==100 && app.Session.Favorite(1)==-1,"reset clears profile and options");
            Capture("12-reset-title");yield return null;
            Debug.Log("TITLE SMOKE PASS: initial title/version, 3 sizes, backup open/close/disabled providers, modal input, double tap, fade to home, one EventSystem, session preserved, battle return, audio settings. X URL inspected; external browser not launched by test.");
            Debug.Log("PROFILE SMOKE PASS: mandatory name, blank rejection, simulated Japanese IME preedit and commit with a visible mid-text caret in name and greeting, name gate, owned favorites, home carousel, null ID/title, options sliders, title round trip, reset cancellation/confirmation.");
            Application.Quit(0);
        }
    }

    sealed class SmokeCompositionInput : BaseInput
    {
        public string Preedit="";
        public override string compositionString=>Preedit;
    }
}
