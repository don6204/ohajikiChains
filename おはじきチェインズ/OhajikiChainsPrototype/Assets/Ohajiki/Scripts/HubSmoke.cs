using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using UnityEngine.Video;

namespace Ohajiki
{
    // Explicit command-line validation only. Normal play never attaches this component.
    public sealed class HubSmoke : MonoBehaviour
    {
        PrototypeApp app;
        string directory;
        public void Run(PrototypeApp target) { app=target;StartCoroutine(Guard(Flow())); }
        IEnumerator Guard(IEnumerator flow)
        {
            var stack = new Stack<IEnumerator>();
            stack.Push(flow);
            while(stack.Count > 0)
            {
                object current;
                try
                {
                    var active = stack.Peek();
                    if (!active.MoveNext()) { stack.Pop(); continue; }
                    current = active.Current;
                    if (current is IEnumerator nested) { stack.Push(nested); continue; }
                }
                catch(Exception e)
                {
                    Debug.LogError("HUB SMOKE FAIL: "+e);
                    while(stack.Count > 0) (stack.Pop() as IDisposable)?.Dispose();
                    Application.Quit(10); yield break;
                }
                yield return current;
            }
        }
        void Require(bool condition,string description)
        { if(!condition)throw new InvalidOperationException(description); }
        void Click(string title,bool descendant=false)
        {
            var button=app.Hub.GetComponentsInChildren<Button>().LastOrDefault(b=>b.IsInteractable() &&
                (descendant?b.GetComponentsInChildren<TMP_Text>().Any(t=>t.text==title):b.name=="Button_"+title));
            Require(button!=null,"Button missing: "+title);button.onClick.Invoke();
        }
        IEnumerator PointerClick(string title,Vector2? normalizedPoint=null) =>
            PointerClickControl("Button_" + title, normalizedPoint);

        IEnumerator PointerClickControl(string title,Vector2? normalizedPoint=null)
        {
            // GraphicRaycaster only considers graphics that have been registered and rendered.
            yield return null;
            yield return new WaitForEndOfFrame();
            Canvas.ForceUpdateCanvases();
            var button = app.GetComponentsInChildren<Button>().Single(b => b.IsInteractable() && b.name == title);
            var rect = (RectTransform)button.transform;
            var point = normalizedPoint.HasValue ? Rect.NormalizedToPoint(rect.rect,normalizedPoint.Value) : rect.rect.center;
            var pointer = new PointerEventData(EventSystem.current) {
                position = RectTransformUtility.WorldToScreenPoint(null, rect.TransformPoint(point)),
                button = PointerEventData.InputButton.Left
            };
            var hits = new List<RaycastResult>();
            EventSystem.current.RaycastAll(pointer, hits);
            string first = hits.Count == 0 ? "none" : hits[0].gameObject.name + " depth=" + hits[0].depth;
            Require(hits.Count > 0 && hits[0].gameObject.GetComponentInParent<Button>() == button,
                $"pointer hits {title} at {pointer.position}; expected depth={button.GetComponent<Graphic>().depth}, first hit={first}");
            pointer.pointerCurrentRaycast = hits[0];
            pointer.pointerPressRaycast = hits[0];
            var target = hits[0].gameObject;
            ExecuteEvents.ExecuteHierarchy(target, pointer, ExecuteEvents.pointerEnterHandler);
            var pressed = ExecuteEvents.ExecuteHierarchy(target, pointer, ExecuteEvents.pointerDownHandler);
            Require(pressed == button.gameObject, "button receives pointer press: " + title);
            ExecuteEvents.Execute(pressed, pointer, ExecuteEvents.pointerUpHandler);
            ExecuteEvents.Execute(pressed, pointer, ExecuteEvents.pointerClickHandler);
        }
        IEnumerator InspectByHolding(Transform card,int id,bool checkScroll=false)
        {
            var hub=app.Hub;
            var origin=hub.Page;
            var pointer=new PointerEventData(EventSystem.current){button=PointerEventData.InputButton.Left,eligibleForClick=true};
            if(checkScroll)
            {
                ExecuteEvents.Execute(card.gameObject,pointer,ExecuteEvents.pointerDownHandler);
                pointer.position+=Vector2.up*(EventSystem.current.pixelDragThreshold+1);
                yield return new WaitForSecondsRealtime(app.Master.battle.longPressSeconds+.15f);
                Require(hub.Page==origin,"scroll gesture does not open a profile");
                ExecuteEvents.Execute(card.gameObject,pointer,ExecuteEvents.pointerUpHandler);
            }
            ExecuteEvents.Execute(card.gameObject,pointer,ExecuteEvents.pointerDownHandler);
            yield return new WaitForSecondsRealtime(app.Master.battle.longPressSeconds+.15f);
            Require(hub.Page==HubPage.SpiritProfile && !pointer.eligibleForClick,"hold opens profile and consumes selection");
            var name=hub.transform.Find("HomeScreen/PageContent/SpiritName").GetComponentInChildren<TMP_Text>();
            Require(name.text==app.Session.Config.catalog[id].displayName,"held spirit is shown");
            yield return PointerClick("ProfileTap");
            Require(hub.Page==origin,"returns to the character picker");
        }

        IEnumerator Capture(string name)
        {
            // Capture settled button colors after closing a dialog or switching pages.
            yield return new WaitForSecondsRealtime(.16f);
            yield return new WaitForEndOfFrame();
            if(app.Battle==null)VerifySpiritShell();
            UiSmokeChecks.Validate(app.Battle!=null?app.Battle.View.gameObject:app.Hub.gameObject);
            ScreenCapture.CaptureScreenshot(Path.Combine(directory,name+".png"));
            yield return null;yield return new WaitForEndOfFrame();
        }
        void VerifySpiritShell()
        {
            var hub=app.Hub;
            if(hub.HasFullScreenModal)return;
            bool landing=hub.Page==HubPage.Spirits;
            if(!landing && hub.Page!=HubPage.Deck && hub.Page!=HubPage.UpgradeList &&
                hub.Page!=HubPage.UpgradeDetail && hub.Page!=HubPage.Materials && hub.Page!=HubPage.Evolution)return;
            var screen=hub.transform.Find("HomeScreen");
            Require(screen.Find("Footer").gameObject.activeSelf==(landing || hub.Page==HubPage.Deck),"navigation follows the spirit page layout");
            var grove=screen.Find("PageContent").GetComponentsInChildren<Image>().Single(i=>i.name=="GreatTreePlaza");
            Require(grove.sprite==Resources.Load<Sprite>("UI/SpiritGrove") && grove.sprite!=null && !grove.raycastTarget,
                "great tree plaza is visible behind the interactive spirit controls");
        }
        IEnumerator VerifyEnhancementPresentation(int spiritId,int material,int amount,bool skip)
        {
            var hub=app.Hub;
            var session=app.Session;
            int before=session.Level(spiritId);
            int after=before+amount*session.MaterialLevelGain;
            int remainingItems=session.MaterialCount(material)-amount;
            long remainingMedals=session.Progress.Coins-session.UpgradeCost(spiritId,amount);
            void VerifyPayment() => Require(session.Level(spiritId)==after &&
                session.MaterialCount(material)==remainingItems && session.Progress.Coins==remainingMedals,
                "enhancement updates the spirit and spends the confirmed materials and medals exactly once");

            yield return PointerClick("強化");
            var confirm=hub.GetComponentsInChildren<Button>().Single(b=>b.IsInteractable() && b.name=="Button_決定").onClick;
            yield return PointerClick("決定");
            confirm.Invoke(); // Duplicate delivery of the same acceptance must be harmless.
            VerifyPayment();
            var movie=hub.transform.Find("HomeScreen/EnhancementMovie");
            Require(movie!=null && movie.gameObject.activeInHierarchy && hub.HasFullScreenModal,"successful upgrade opens the movie");
            Transform Result() => movie.GetComponentsInChildren<RectTransform>().FirstOrDefault(r=>r.name=="EnhancementResult");
            Require(Result()==null,"results wait until the movie finishes");
            if(skip)
            {
                yield return PointerClick("スキップ");
            }
            else
            {
                var player=movie.GetComponentInChildren<VideoPlayer>();
                Require(player!=null,"enhancement uses a movie player");
                float playbackDeadline=Time.realtimeSinceStartup+12;
                while(player && (!player.isPlaying || player.frame<1 || player.time<1.2) &&
                      Time.realtimeSinceStartup<playbackDeadline)yield return null;
                Require(player && player.isPlaying && player.frame>0 && player.texture!=null,
                    "the enhancement movie decodes and displays moving frames");
                yield return Capture("06-enhancement-movie");
            }
            float resultDeadline=Time.realtimeSinceStartup+10;
            while(Result()==null && Time.realtimeSinceStartup<resultDeadline)yield return null;
            var result=Result();
            Require(result!=null,"enhancement results appear after "+(skip?"skipping":"natural playback"));
            var readouts=result.GetComponentsInChildren<TMP_Text>().Select(t=>t.text.Replace(" ","")).ToArray();
            Require(readouts.Contains("Lv"+before) && readouts.Contains("Lv"+after),"enhancement shows both actual levels");
            if(!skip)yield return Capture("06-enhancement-result");
            yield return PointerClick("つぎへ");
            Require(!hub.HasModal && hub.Page==HubPage.UpgradeList,"continue returns to the enhancement roster");
            VerifyPayment();
        }
        void VerifyLandingDeck()
        {
            var preview=app.Hub.transform.Find("HomeScreen/PageContent/SpiritDeckPreview");
            var deck=app.Session.DeckCopy();
            Require(preview!=null && preview.gameObject.activeInHierarchy,"spirit landing shows the current deck");
            var slots=preview.Cast<Transform>().Where(t=>t.name.StartsWith("Spirit_")).Select(t=>t.name);
            Require(slots.SequenceEqual(deck.Select(id=>"Spirit_"+id)),"preview matches the active deck order");
            VerifyCardPortraits(preview,deck,true);
        }
        void VerifyCardPortraits(Transform cards,IEnumerable<int> ids,bool faces)
        {
            foreach(int id in ids)
            {
                var spirit=app.Session.Config.catalog[id];
                var card=cards.Find("Spirit_"+id);
                Require(card!=null && card.GetComponentsInChildren<TMP_Text>().Any(t=>t.text==spirit.displayName),
                    "card has its master name: "+spirit.masterId);
                var window=card.Find("FaceWindow") as RectTransform;
                var full=card.Find("Portrait");
                if(spirit.portrait==null)
                {
                    Require(full==null && window==null,"unregistered card has no artwork: "+spirit.masterId);
                    continue;
                }
                Require(faces ? window!=null && full==null : window==null && full!=null,
                    "portrait layout matches the screen: "+spirit.masterId);
                var art=faces?window.Find("Portrait"):full;
                var image=art==null?null:art.GetComponent<Image>();
                Require(image!=null && image.isActiveAndEnabled && image.sprite==spirit.portrait &&
                    image.preserveAspect && !image.raycastTarget && image.rectTransform.rect.width>0 &&
                    image.rectTransform.rect.height>0,"card displays its registered master portrait: "+spirit.masterId);
                if(!faces)continue;
                var mask=window.GetComponent<RectMask2D>();
                var aperture=window.rect;
                Require(mask!=null && mask.isActiveAndEnabled && aperture.width>0 && Mathf.Abs(aperture.width-aperture.height)<.1f,
                    "deck has a square face window: "+spirit.masterId);
                var rt=image.rectTransform;
                Vector2 min=window.InverseTransformPoint(rt.TransformPoint(rt.rect.min));
                Vector2 max=window.InverseTransformPoint(rt.TransformPoint(rt.rect.max));
                Vector2 size=max-min;
                float aspect=spirit.portrait.rect.width/spirit.portrait.rect.height;
                Require(Mathf.Abs(size.x/size.y-aspect)<.005f && size.x>aperture.width && size.y>aperture.height &&
                    min.x<=aperture.xMin+.5f && min.y<=aperture.yMin+.5f &&
                    max.x>=aperture.xMax-.5f && max.y>=aperture.yMax-.5f,
                    "a magnified, undistorted region of the source fills the face window: "+spirit.masterId);
            }
        }
        static Rect ScreenBounds(RectTransform transform)
        {
            var corners = new Vector3[4];
            transform.GetWorldCorners(corners);
            var min = RectTransformUtility.WorldToScreenPoint(null, corners[0]);
            var max = RectTransformUtility.WorldToScreenPoint(null, corners[2]);
            return Rect.MinMaxRect(min.x, min.y, max.x, max.y);
        }

        IEnumerator VerifyUpgradeLayout(ScrollRect grid, int[] spirits)
        {
            Canvas.ForceUpdateCanvases();
            var page = app.Hub.transform.Find("HomeScreen/PageContent");
            var items = ScreenBounds((RectTransform)page.Find("EnhancementItems"));
            var roster = ScreenBounds((RectTransform)page.Find("OwnedSpirits"));
            var action = ScreenBounds((RectTransform)page.Find("Button_強化"));
            Require(items.yMin >= roster.yMax && roster.Overlaps(action),
                "enhancement items are above the roster and the enhance button overlaps its panel");

            var bar = grid.verticalScrollbar;
            Require(bar != null && bar.IsInteractable() && bar.handleRect != null && bar.handleRect.gameObject.activeInHierarchy,
                "upgrade inventory has an interactive scrollbar");
            Require(grid.content.rect.height > grid.viewport.rect.height, "upgrade fixture has a scrollable last row");
            bar.value = 0;
            yield return null;
            Canvas.ForceUpdateCanvases();
            Require(grid.verticalNormalizedPosition < .01f, "scrollbar reaches the end of the inventory");
            var viewport = ScreenBounds(grid.viewport);
            int lastRow = (spirits.Length - 1) / 4 * 4;
            foreach (int id in spirits.Skip(lastRow))
            {
                var card = ScreenBounds((RectTransform)grid.content.Find("Spirit_" + id));
                Require(card.yMin >= viewport.yMin - 1 && card.yMax <= viewport.yMax + 1 && !action.Overlaps(card),
                    "last inventory row is fully visible above the enhance button");
            }
            yield return Capture("06-upgrade-list-end");
            bar.value = 1;
            yield return null;
        }

        void VerifyConfirmationOrder()
        {
            var buttons = app.Hub.GetComponentsInChildren<Button>().Where(b => b.IsInteractable());
            var back = buttons.Single(b => b.name == "Button_戻る");
            var accept = buttons.Single(b => b.name == "Button_決定");
            Require(ScreenBounds((RectTransform)back.transform).xMax <= ScreenBounds((RectTransform)accept.transform).xMin,
                "confirmation shows Back on the left and Accept on the right");
        }

        IEnumerator VerifyBattleHandInput()
        {
            var battle = app.Battle;
            var cards = battle.View.GetComponentsInChildren<HandCardPress>()
                .OrderBy(card => card.transform.position.x).ToArray();
            Require(cards.Length == SpiritDeck.HandSize, "four hand buttons are visible");
            int initialSlot = battle.SelectedSlot;
            Canvas.ForceUpdateCanvases();
            var hits = new List<RaycastResult>();
            for (int step = 1; step <= cards.Length; step++)
            {
                int slot = (initialSlot + step) % cards.Length;
                var card = cards[slot];
                var rect = (RectTransform)card.transform;
                var pointer = new PointerEventData(EventSystem.current)
                {
                    button = PointerEventData.InputButton.Left,
                    position = RectTransformUtility.WorldToScreenPoint(null, rect.TransformPoint(rect.rect.center))
                };
                hits.Clear();
                EventSystem.current.RaycastAll(pointer, hits);
                Require(hits.Count > 0 && hits[0].gameObject.GetComponentInParent<HandCardPress>() == card,
                    "hand button receives the pointer at slot " + slot);
                var target = hits[0].gameObject;
                ExecuteEvents.ExecuteHierarchy(target, pointer, ExecuteEvents.pointerDownHandler);
                Require(!battle.View.DetailsVisible, "touch down alone does not open skill details");
                ExecuteEvents.ExecuteHierarchy(target, pointer, ExecuteEvents.pointerUpHandler);
                ExecuteEvents.ExecuteHierarchy(target, pointer, ExecuteEvents.pointerClickHandler);
                Require(battle.SelectedSlot == slot && card.GetComponentsInChildren<TMP_Text>()
                    .Any(label => label.text.Contains(battle.PlayerCard.displayName)), "tap selects the named spirit");
                Require(cards.Count(entry => entry.transform.Find("Selected spirit").gameObject.activeSelf) == 1
                    && card.transform.Find("Selected spirit").gameObject.activeSelf, "only the selected card is marked");

                if (slot != initialSlot) continue;
                ExecuteEvents.ExecuteHierarchy(target, pointer, ExecuteEvents.pointerDownHandler);
                float holdSeconds = app.Master != null ? app.Master.battle.longPressSeconds : 1f;
                float deadline = Time.realtimeSinceStartup + Mathf.Max(5, holdSeconds * 3);
                while (!battle.View.DetailsVisible && Time.realtimeSinceStartup < deadline) yield return null;
                Require(battle.View.DetailsVisible, "holding the hand button opens skill details");
                var panel = (RectTransform)battle.View.transform.Find("Screen/SkillDetails");
                Require(panel.sizeDelta == new Vector2(620,520), "battle profile retains its compact bounds");
                var profile = panel.Find("SpiritProfile");
                Require(profile.Find("SpiritName").GetComponentInChildren<TMP_Text>().text == battle.PlayerCard.displayName &&
                    profile.Find("NormalSkill/NormalName").GetComponentInChildren<TMP_Text>().text == battle.PlayerCard.skillName &&
                    profile.Find("CatalogNumber").GetComponentInChildren<TMP_Text>().text == $"図鑑番号　{battle.PlayerCard.catalogNumber:D4}" &&
                    profile.Find("ElementBadge/ElementMark").GetComponent<Image>().sprite &&
                    profile.Find("ActionSkill/Condition") && profile.Find("ActionSkill/ActionDescription") &&
                    profile.GetComponentsInChildren<TMP_Text>().Count(label => label.text.StartsWith("Lv") && label.text.Contains("威力")) == 5,
                    "held spirit and both skill sections appear in the compact profile");
                yield return Capture("07a-hand-spirit-profile");
                ExecuteEvents.ExecuteHierarchy(target, pointer, ExecuteEvents.pointerUpHandler);
                Require(!battle.View.DetailsVisible && battle.SelectedSlot == slot, "release dismisses details");
            }
            Debug.Log("HAND INPUT PASS: four buttons select their spirits, one active selection, hold reveals skill details and release dismisses them.");
        }
        void ValidateFooter()
        {
            var hub=app.Hub;
            string[] names={"スピリター","ショップ","ホーム","ガチャ","設定"};
            float previous=float.MinValue;
            foreach(string name in names)
            {
                var button=hub.GetComponentsInChildren<Button>().Single(b=>b.name=="Button_"+name);
                float x=button.transform.position.x;
                Require(x>previous,"footer follows planner's navigation order");previous=x;
                Require(button.GetComponentsInChildren<Image>().Any(i=>i.sprite!=null && i.name.EndsWith("Icon")),"navigation artwork is imported: "+name);
            }
        }
        IEnumerator VerifyRankExperience()
        {
            var header = app.GetComponentInChildren<PlayerStatusHeader>();
            var ring = header.GetComponentsInChildren<Image>().Single(image => image.name == "RankExpRing");
            var remaining = header.GetComponentsInChildren<TMP_Text>(true).Single(label => label.name == "RankExpRemaining");
            var progress = app.Session.Progress;
            var tuning = app.Master.battle;
            var saved = app.Session.CaptureSave();
            try
            {
                int needed = progress.Needed(tuning);
                int gain = needed / 2;
                progress.Award(gain, 0, tuning);
                yield return Capture("01-rank-exp");
                Require(!remaining.isActiveAndEnabled, "rank experience is hidden until tapped");
                yield return PointerClick("HeaderRank");
                Require(remaining.isActiveAndEnabled, "tapping rank reveals remaining experience");
                Require(Mathf.Approximately(ring.fillAmount, (float)gain / needed) &&
                    remaining.text == $"次のランクまで あと{needed - gain:N0} EXP", "header updates within the same rank");
                yield return Capture("01-rank-exp-tap");
                yield return PointerClick("HeaderRank");
                Require(!remaining.isActiveAndEnabled, "second tap hides rank experience");
                progress.Award(needed - gain + 1, 0, tuning);
                yield return new WaitForEndOfFrame();
                yield return PointerClick("HeaderRank");
                Require(progress.Rank == saved.rank + 1 && remaining.text == $"次のランクまで あと{progress.Needed(tuning) - 1:N0} EXP" &&
                    Mathf.Approximately(ring.fillAmount, 1f / progress.Needed(tuning)), "rank-up carries surplus into the next gauge");
                progress.Restore(tuning.maxRank, saved.totalExperience, 0, saved.coins);
                yield return new WaitForEndOfFrame();
                Require(ring.fillAmount == 1f && remaining.text == "最高ランクに到達しました", "capped rank fills the rim");
                yield return new WaitForSecondsRealtime(3.2f);
                Require(!remaining.isActiveAndEnabled, "remaining experience hides automatically");
            }
            finally { progress.Restore(saved.rank,saved.totalExperience,saved.rankExperience,saved.coins); }
        }

        IEnumerator VerifyHeaderInput()
        {
            var hub=app.Hub;
            var origin=hub.Page;
            yield return PointerClick("HeaderProfile");
            Require(hub.HasModal && hub.transform.Find("HomeScreen/Profile")!=null,"player name opens the profile");
            yield return PointerClick("戻る");
            Require(!hub.HasModal && hub.Page==origin,"closing the profile returns to the same page");
            yield return PointerClick("EnergyRefill");
            if(app.Session.Energy>=app.Session.MaximumEnergy)
                { Require(hub.HasModal && hub.LastMessage=="エネルギーは満タンです。","energy bar reports a full gauge");Click("戻る"); }
            else
            {
                Require(hub.HasModal && hub.transform.Find("HomeScreen/Confirmation")!=null,"energy bar opens refill confirmation");
                yield return PointerClick("戻る");
            }
            Debug.Log("PLAYER HEADER INPUT PASS: profile and energy actions on "+origin);
        }
        void VerifyHomeActions()
        {
            var hub = app.Hub;
            foreach (string name in new[] { "お知らせバナー", "お知らせ", "プレゼントBOX" })
            {
                Click(name);
                string title = name == "お知らせバナー" ? "お知らせ" : name;
                Require(hub.HasModal && hub.GetComponentsInChildren<TMP_Text>().Any(label => label.text == title),
                    "home button opens " + title);
                Click("戻る");
                Require(!hub.HasModal && hub.Page == HubPage.Home, "return from " + title);
            }
            var buttons = hub.GetComponentsInChildren<Button>();
            Button Action(string name) => buttons.Single(button => button.name == "Button_" + name);
            var mission = Action("ミッション");
            var battle = Action("スピリットバトル　→");
            var multi = Action("対戦");
            Require(mission.transform.position.x < battle.transform.position.x && battle.transform.position.x < multi.transform.position.x,
                "home action order from left to right");
            foreach (var button in new[] { mission, battle, multi })
                Require(button.GetComponentsInChildren<Image>().Any(image => image.sprite != null),
                    "home action artwork: " + button.name);
        }
        IEnumerator VerifyHomeFavorites()
        {
            var hub = app.Hub;
            var session = app.Session;
            var ids = session.FindSpirits(-1, 0, 0).Where(id => id != session.Favorite(0)).Take(2).ToArray();
            Require(ids.Length == 2, "two owned spirits for the favorite carousel");
            int second = session.Favorite(1), third = session.Favorite(2);
            Require(session.SetFavorite(1, -1) && session.SetFavorite(2, -1), "start with one favorite");
            hub.Refresh();
            void VerifyFavorite(int slot, int id)
            {
                var label = hub.GetComponentsInChildren<TMP_Text>().Single(text => text.name == "FeaturedName");
                var spirit = session.Config.catalog[id];
                Require(label.text == spirit.displayName, "show the current favorite name");
                var showcase = hub.GetComponentsInChildren<RectTransform>().Single(rect => rect.name == "HomeShowcase");
                var portrait = showcase.GetComponentsInChildren<Image>(true).Single(image => image.name == "FeaturedPortrait");
                if (spirit.portrait != null)
                    Require(portrait.isActiveAndEnabled && portrait.sprite == spirit.portrait &&
                        portrait.transform.parent == showcase && portrait.rectTransform.rect.height > 0 &&
                        Mathf.Abs(portrait.rectTransform.rect.width / portrait.rectTransform.rect.height -
                            spirit.portrait.rect.width / spirit.portrait.rect.height) < .005f,
                        "home shows the entire favorite portrait at its original aspect ratio");
                else Require(!portrait.isActiveAndEnabled, "unregistered favorite shows its name only");
                var dots = showcase.GetComponentsInChildren<Image>().Where(image => image.isActiveAndEnabled &&
                    image.name.StartsWith("FavoriteDot", StringComparison.Ordinal)).OrderBy(image => image.transform.position.x).ToArray();
                var occupied = Enumerable.Range(0, 3).Where(i => session.Favorite(i) >= 0).ToArray();
                Require(dots.Length == occupied.Length, "one visible dot per configured favorite");
                for (int i = 0; i < dots.Length; i++)
                {
                    Require(dots[i].name == "FavoriteDot" + occupied[i], "favorite dots follow occupied slot order");
                    bool gold = dots[i].color.r > .9f && dots[i].color.g > .5f && dots[i].color.b < .45f;
                    Require(gold == (occupied[i] == slot), "only the selected favorite dot is gold");
                }
                float DotX(Image dot) => showcase.InverseTransformPoint(dot.rectTransform.TransformPoint(dot.rectTransform.rect.center)).x;
                Require(Mathf.Abs((DotX(dots[0]) + DotX(dots[dots.Length - 1])) * .5f - showcase.rect.center.x) < .1f,
                    "favorite dot group stays centered");
            }
            VerifyFavorite(0, session.Favorite(0));
            yield return PointerClick("FavoritePrevious");
            Require(hub.HasModal && hub.GetComponentsInChildren<TMP_Text>().Any(t => t.text == "お気に入り 3 を選ぶ"),
                "previous arrow opens the last favorite slot");
            yield return PointerClick("戻る");
            Require(!hub.HasModal && session.Favorite(2) == -1, "cancel keeps the last slot empty");
            VerifyFavorite(0, session.Favorite(0));
            yield return PointerClick("FavoriteNext");
            Require(hub.HasModal && hub.GetComponentsInChildren<TMP_Text>().Any(t => t.text == "お気に入り 2 を選ぶ"),
                "next arrow opens the second favorite slot");
            yield return InspectByHolding(hub.GetComponentsInChildren<Button>().Single(b=>b.name=="Button_FavoriteSpirit_"+ids[0]).transform,ids[0]);
            Require(session.Favorite(1)==-1 && hub.HasModal,"reading details preserves the empty favorite slot");
            yield return PointerClick("FavoriteSpirit_" + ids[0]);
            Require(!hub.HasModal && hub.Page == HubPage.Home && session.Favorite(1) == ids[0], "pick a second favorite and return to home");
            VerifyFavorite(1, ids[0]);
            yield return PointerClick("FavoritePrevious");
            Require(session.SetFavorite(2, ids[1]), "fill third slot for cycling");
            // Exercise both artwork states even when the entire imported catalog has blank texture cells.
            var original = session.Config.catalog[ids[0]];
            var fixture = Instantiate(original);
            try
            {
                fixture.portrait = Resources.Load<Sprite>("UI/HomeScreen/Home");
                Require(fixture.portrait != null, "sample artwork for favorite portrait binding");
                session.Config.catalog[ids[0]] = fixture;
                yield return PointerClick("FavoriteNext"); VerifyFavorite(1, ids[0]);
                fixture.portrait = null;
                hub.Refresh();
                VerifyFavorite(1, ids[0]);
            }
            finally
            {
                session.Config.catalog[ids[0]] = original;
                Destroy(fixture);
            }
            yield return PointerClick("FavoriteNext"); VerifyFavorite(2, ids[1]);
            yield return PointerClick("FavoritePrevious"); VerifyFavorite(1, ids[0]);
            yield return PointerClick("FavoritePrevious");
            Require(session.SetFavorite(1, -1), "clear middle favorite");
            hub.Refresh();
            yield return PointerClick("FavoriteNext"); VerifyFavorite(2, ids[1]);
            yield return PointerClick("FavoriteNext");
            session.SetFavorite(1, second);
            session.SetFavorite(2, third);
            hub.Refresh();
            Debug.Log("HOME SHOWCASE PASS: pointer input on both arrows, empty-slot selection, cancellation, registered and blank portraits, page indicators and skipping empty slots.");
        }
        IEnumerator VerifyQuestCards()
        {
            var hub = app.Hub;
            var quests = app.Session.Config.quests.quests;
            foreach (QuestCategory category in Enum.GetValues(typeof(QuestCategory)))
            {
                string key = "QuestCategory_" + category;
                var button = hub.GetComponentsInChildren<Button>().Single(b => b.name == "Button_" + key);
                bool open = quests.Any(quest => quest.category == category && app.Session.QuestAvailable(quest.id, out _));
                Require(button.IsInteractable() == open, "category availability: " + category);
                if (!open) continue;
                yield return PointerClick(key);
                Require(hub.Page == HubPage.QuestList && hub.SelectedCategory == category, "category card opens " + category);
                if(category==QuestCategory.Main)
                {
                    yield return Capture("06d-main-quest-list");
                    var first=quests.Where(q=>q.category==category && app.Session.QuestAvailable(q.id,out _))
                        .OrderBy(q=>q.order).ThenBy(q=>q.difficulty).First();
                    yield return PointerClick("Quest_"+first.id);
                    Require(hub.Page==HubPage.QuestDetail && hub.SelectedQuestId==first.id,"main quest card opens the selected stage");
                    yield return Capture("06e-main-quest-detail");
                    yield return PointerClick("戻る");
                    Require(hub.Page==HubPage.QuestList && hub.SelectedCategory==category,"stage details return to the main quest list");
                }
                yield return PointerClick("種類選択へ");
                Require(hub.Page == HubPage.Quests, "list returns to category selection");
            }
            var available = quests.Where(q => app.Session.QuestAvailable(q.id, out _)).ToArray();
            bool Preferred(QuestDefinition q) => q.category == QuestCategory.Event || q.category == QuestCategory.Showdown;
            IEnumerator VerifyBanner()
            {
                var illustrated = available.Where(q => q.banner != null).ToArray();
                var expected = illustrated.FirstOrDefault(Preferred) ?? illustrated.FirstOrDefault();
                if (expected == null)
                {
                    Require(!hub.GetComponentsInChildren<Button>().Any(b => b.name == "Button_QuestFeatured" && b.IsInteractable()),
                        "blank featured space has no clickable destination");
                    yield break;
                }
                yield return PointerClick("QuestFeatured");
                Require(hub.Page == HubPage.QuestDetail && hub.SelectedQuestId == expected.id, "open featured quest, preferring event artwork");
                hub.Navigate(HubPage.Quests);
            }
            yield return VerifyBanner();
            if (available.All(q => q.banner == null))
            {
                var fallback = available.FirstOrDefault(q => !Preferred(q));
                var preferred = available.FirstOrDefault(Preferred);
                var art = Resources.Load<Sprite>("UI/HomeScreen/Home");
                Require(art != null, "sample quest banner artwork");
                try
                {
                    if (fallback != null) { fallback.banner = art; hub.Refresh(); yield return VerifyBanner(); }
                    if (preferred != null) { preferred.banner = art; hub.Refresh(); yield return VerifyBanner(); }
                }
                finally
                {
                    if (fallback != null) fallback.banner = null;
                    if (preferred != null) preferred.banner = null;
                    hub.Navigate(HubPage.Quests);
                }
            }
            Debug.Log("QUEST MENU PASS: all six category cards follow availability and open their matching lists via pointer input.");
        }
        IEnumerator Flow()
        {
            directory=Path.Combine(Application.dataPath,"..","SmokeHome");Directory.CreateDirectory(directory);
            yield return new WaitForSeconds(.7f);
            var session=app.Session;var hub=app.Hub;
            Require(hub.Page==HubPage.Home,"home startup");
            ValidateFooter();
            VerifyHomeActions();
            Screen.SetResolution(480,800,FullScreenMode.Windowed);yield return new WaitForSeconds(.3f);yield return Capture("01-home-480x800");
            Screen.SetResolution(720,900,FullScreenMode.Windowed);yield return new WaitForSeconds(.3f);yield return Capture("01-home-720x900");
            Screen.SetResolution(540,960,FullScreenMode.Windowed);yield return new WaitForSeconds(.3f);
            yield return Capture("01-home");
            yield return PointerClick("対戦");
            Require(hub.Page==HubPage.Versus && !hub.HasModal,"versus opens from the home button");
            yield return Capture("01-versus");
            foreach(var mode in new[]{"リーグ対戦","戦友と対戦","プレイヤーIDで対戦","ランダム対戦"})
            {
                yield return PointerClick(mode);
                Require(hub.HasModal && hub.GetComponentsInChildren<TMP_Text>().Any(t=>t.text==mode),"opens "+mode);
                if(mode=="プレイヤーIDで対戦")
                {
                    var field=hub.GetComponentInChildren<TMP_InputField>();
                    var invite=hub.GetComponentsInChildren<Button>().Single(b=>b.name=="Button_対戦を申し込む");
                    Require(!invite.interactable && field.characterLimit==10,"duel requires a 10-digit ID");
                    field.text="0123456789";
                    yield return PointerClick("対戦を申し込む");
                    Require(hub.GetComponentsInChildren<TMP_Text>().Any(t=>t.text=="オンライン対戦の申し込みは準備中です。"),"offline duel status");
                }
                yield return PointerClick("戻る");
                Require(hub.Page==HubPage.Versus && !hub.HasModal,"returns to versus from "+mode);
            }
            yield return PointerClick("戻る");
            Require(hub.Page==HubPage.Home,"versus returns to home");
            yield return VerifyRankExperience();
            yield return PointerClick("ミッション");
            Require(app.Hub.Page==HubPage.Missions && !app.Hub.HasModal,"mission page from home");
            var premiumTab=app.Hub.GetComponentsInChildren<Button>().Single(b=>b.name=="Button_プレミアム");
            Require(!premiumTab.IsInteractable() && premiumTab.transform.Find("PassLock")!=null,"unowned premium mission tab is locked");
            premiumTab.onClick.Invoke();
            Require(app.Hub.GetComponentsInChildren<Button>().Single(b=>b.name=="Button_通常").GetComponent<SpiritMenuPlate>().face==SpiritMenuPlate.Face.Amber,"locked mission tab keeps selection");
            foreach(string tab in new[]{"デイリー","イベント","通常"})
            {
                yield return PointerClick(tab);
                var controls=app.Hub.GetComponentsInChildren<Button>();
                Require(controls.Single(b=>b.name=="Button_"+tab).GetComponent<SpiritMenuPlate>().face==SpiritMenuPlate.Face.Amber,"selected mission tab "+tab);
                var missions=app.Session.VisibleMissions(tab=="通常"?1:tab=="イベント"?2:0);
                Require(controls.Single(b=>b.name=="Button_まとめて受け取る").interactable==missions.Any(m=>m.CanClaim),"bulk claim matches available rewards");
                Require(controls.Count(b=>missions.Any(m=>b.name=="Button_"+m.Definition.id))==missions.Count,"published mission rows");
            }
            yield return Capture("01-missions");
            Click("戻る"); Require(app.Hub.Page==HubPage.Home,"return home from missions");
            yield return VerifyHeaderInput();
            yield return PointerClick("設定");Require(hub.Page==HubPage.Settings,"settings opens");
            Click("データ引継ぎ");
            Require(hub.HasModal && hub.GetComponentsInChildren<Button>().Any(b=>b.name=="Button_Apple ID 連携" && !b.IsInteractable()),"settings opens the title backup card");
            Click("閉じる");
            yield return Capture("01a-settings");
            yield return VerifyHeaderInput();
            yield return PointerClick("戦友");
            yield return Capture("01a-friends");
            yield return PointerClick("戦友申請");
            yield return PointerClick("戻る");
            yield return PointerClick("プレイヤー検索");
            var idField=hub.GetComponentInChildren<TMP_InputField>();
            var search=hub.GetComponentsInChildren<Button>().Single(b=>b.name=="Button_検索");
            Require(!search.interactable && idField.characterLimit==10 && idField.onValidateInput("",0,'A')=='\0',"search requires a numeric player ID");
            idField.text="0123456789";
            Require(search.interactable && idField.text=="0123456789","ten-digit ID preserves leading zero");
            yield return Capture("01a-player-search");
            yield return PointerClick("検索");
            Require(hub.GetComponentsInChildren<TMP_Text>().Any(t=>t.text=="プレイヤーの通信検索は準備中です。"),"offline search status");
            yield return PointerClick("戻る");
            yield return PointerClick("戻る");
            Require(!hub.HasModal && hub.Page==HubPage.Settings,"friends returns to settings");
            yield return PointerClick("ホーム");Require(hub.Page==HubPage.Home,"settings returns home");
            yield return PointerClick("ショップ");Require(hub.Page==HubPage.Shop,"shop opens");
            yield return Capture("01b-shop");
            yield return PointerClick("ホーム");Require(hub.Page==HubPage.Home,"shop returns home");
            yield return VerifyHomeFavorites();
            Click("ガチャ");yield return null;
            var scroll=hub.GetComponentInChildren<ScrollRect>();Canvas.ForceUpdateCanvases();
            Require(scroll.content.rect.height>scroll.viewport.rect.height,"banners overflow for scrolling");
            scroll.verticalNormalizedPosition=0;yield return Capture("02-gacha-scroll");
            scroll.verticalNormalizedPosition=1;
            Click(session.Config.banners[0].title,true);yield return null;
            Click("排出率・排出内容");Require(hub.HasModal,"rate modal");
            Require(!hub.GetComponentsInChildren<Button>().First(b=>b.name=="Button_ホーム").IsInteractable(),"modal blocks background navigation");
            yield return Capture("03-rates");Click("閉じる");
            long coins=session.Progress.Coins;
            for(int i=0;i<2;i++)Require(session.Shop.Confirm(session.Shop.Prepare("gems_180",out _),out _),"test gem purchase");
            int gems=session.Gems,spent=0;
            hub.RequestGacha(1);Click("はい");yield return null;
            var movie=hub.GachaMovie;Require(movie!=null,"movie starts");
            int firstId=movie.Receipt.SpiritIds[0];spent+=movie.Receipt.Cost;
            movie.Skip();yield return new WaitForSeconds(.6f);yield return Capture("04-gacha-result");movie.Next();yield return null;
            int newId=-1;
            if(firstId>=session.Config.startingOwnedCount)newId=firstId;
            for(int i=0;i<60 && newId<0;i++)
            {
                Require(session.TryDraw(0,1,out var receipt,out _),"draw for deck fixture");int id=receipt.SpiritIds[0];spent+=receipt.Cost;
                if(id>=session.Config.startingOwnedCount)newId=id;
                yield return null;
            }
            Require(newId>=0,"gacha unlock with fixed test seed");
            Require(session.Progress.Coins==coins && session.Gems==gems-spent,"gacha currency costs");
            Click("スピリター");yield return Capture("05-spirits-landing");
            VerifyLandingDeck();
            int firstSpirit=session.DeckCopy()[0];
            hub.transform.Find("HomeScreen/PageContent/SpiritDeckPreview/Spirit_"+firstSpirit).GetComponent<Button>().onClick.Invoke();
            Require(hub.Page==HubPage.SpiritProfile,"deck portrait opens spirit details");
            yield return Capture("05a-spirit-profile");
            foreach(var tab in hub.transform.Find("HomeScreen/Footer").GetComponentsInChildren<Button>())
                Require(!tab.IsInteractable() && tab.targetGraphic.canvasRenderer.GetColor()==Color.white,"footer keeps its normal tint while profile is open");
            Require(!hub.GetComponentsInChildren<Button>().Any(b=>b.name=="Button_戻る"),"profile has no visible back button");
            yield return PointerClick("ProfileTap",new Vector2(.16f,.96f));
            Require(hub.Page==HubPage.Spirits && !hub.HasModal,"one header tap returns to the deck");
            int initialDeck = session.ActiveDeck;
            yield return PointerClick("＞");
            Require(session.ActiveDeck == (initialDeck+1)%session.Config.deckSlots,"next deck on spirit menu");
            yield return null;
            VerifyLandingDeck();
            yield return PointerClick("＜");
            Require(session.ActiveDeck == initialDeck,"previous deck on spirit menu");
            yield return null;
            VerifyLandingDeck();
            yield return PointerClick("図鑑");Require(hub.HasModal,"open catalog from spirit menu");
            int[] CatalogIds()=>hub.GetComponentsInChildren<Button>().Where(b=>b.name.StartsWith("Button_CatalogSpirit_",StringComparison.Ordinal))
                .Select(b=>int.Parse(b.name.Substring("Button_CatalogSpirit_".Length))).ToArray();
            var allCatalog=Enumerable.Range(0,session.Config.catalog.Length).OrderBy(i=>session.Config.catalog[i].catalogNumber).ToArray();
            Require(CatalogIds().SequenceEqual(allCatalog),"catalog is ordered by master spirit number");
            var grayscaleShader=Resources.Load<Shader>("UI/CatalogGrayscale");
            Require(grayscaleShader && grayscaleShader.isSupported,"built player contains the catalog grayscale shader");
            foreach(var card in hub.GetComponentsInChildren<Button>().Where(b=>b.name.StartsWith("Button_CatalogSpirit_",StringComparison.Ordinal)))
            {
                int cardId=int.Parse(card.name.Substring("Button_CatalogSpirit_".Length));
                var art=card.transform.Find("Portrait");
                if(art)Require((art.GetComponent<Image>().material.shader==grayscaleShader)==(session.Copies(cardId)==0),
                    "only unowned catalog portraits are grayscale");
            }
            var catalogInput=hub.GetComponentInChildren<TMP_InputField>();
            string query=session.Config.catalog[allCatalog[0]].displayName.Substring(0,1);
            catalogInput.text=query;
            Require(CatalogIds().SequenceEqual(allCatalog.Where(i=>session.Config.catalog[i].displayName.Contains(query))),"catalog partial name search");
            Click("フィルター");Click("火");Click("★1");Click("決定");
            Require(CatalogIds().SequenceEqual(allCatalog.Where(i=>session.Config.catalog[i].displayName.Contains(query) &&
                session.Config.catalog[i].element==Element.Fire && session.Config.catalog[i].rarity==1)),"catalog combines search, element and rarity");
            Click("フィルター");Click("条件をリセット");Click("決定");
            hub.GetComponentInChildren<TMP_InputField>().text="";
            var catalogScroll=hub.GetComponentInChildren<ScrollRect>();
            Canvas.ForceUpdateCanvases();
            catalogScroll.verticalNormalizedPosition=0;
            yield return PointerClick("CatalogSpirit_"+(session.Config.catalog.Length-1));
            Require(hub.Page==HubPage.SpiritProfile,"catalog opens the selected profile");
            yield return PointerClick("ProfileTap",new Vector2(.5f,.05f));
            Require(hub.Page==HubPage.Spirits && hub.HasModal && hub.GetComponentInChildren<ScrollRect>().verticalNormalizedPosition<.01f,
                "one footer tap restores the catalog and its scroll position");
            Click("戻る");Require(!hub.HasModal && hub.Page==HubPage.Spirits,"catalog returns to spirit menu");
            yield return PointerClick("デッキ編成　→");
            yield return Capture("05-deck");
            Require(!hub.GetComponentsInChildren<ScrollRect>().Any(), "deck opens with only the current lineup");
            int deckIndex=session.ActiveDeck;
            yield return PointerClick("＞");
            Require(session.ActiveDeck==(deckIndex+1)%session.Config.deckSlots,"next deck in the editor");
            yield return PointerClick("＜");
            Require(session.ActiveDeck==deckIndex,"previous deck in the editor");
            Transform CurrentDeck()=>hub.GetComponentsInChildren<RectTransform>().Single(r=>r.name=="CurrentDeck");
            var initialLineup=session.DeckCopy();
            int oldId=initialLineup[0];
            yield return PointerClickControl("Spirit_"+oldId);
            yield return null;
            var ownedIds=session.FindSpirits(-1,0,0);
            ScrollRect Picker()=>hub.GetComponentsInChildren<ScrollRect>().Single();
            Require(Picker().content.Find("Spirit_"+newId)!=null,"tapping a deck slot opens the owned spirit picker");
            VerifyCardPortraits(Picker().content,ownedIds.Where(id=>id!=oldId),true);
            yield return Capture("05-deck-picker");
            Click("フィルター");Require(hub.HasModal,"filter selection screen");
            Click("火");Click("★1");yield return Capture("05a-filter");
            Click("決定");Require(!hub.HasModal && hub.Page==HubPage.Deck,"filter applies to deck editor");
            var filterButton=hub.GetComponentsInChildren<Button>().First(b=>b.name=="Button_フィルター");
            Require(filterButton.GetComponentInChildren<TMP_Text>().text.Contains("火 / ★1"),"selected filter summary");
            Click("フィルター");Click("水");Click("戻る");
            Require(filterButton.GetComponentInChildren<TMP_Text>().text.Contains("火 / ★1"),"cancel preserves filters");
            Click("ソート");Click("レア順");
            Require(hub.GetComponentsInChildren<Button>().First(b=>b.name=="Button_ソート").GetComponentInChildren<TMP_Text>().text.Contains("レア順"),"sort selection");
            Click("フィルター");Click("条件をリセット");Click("決定");
            Click("ソート");Click("名前順");
            yield return PointerClickControl("Spirit_"+newId);
            var preview=hub.GetComponentsInChildren<RectTransform>().Single(r=>r.name=="DeckPreview");
            var previewNames=preview.Cast<Transform>().Where(t=>t.name.StartsWith("Spirit_",StringComparison.Ordinal)).Select(t=>t.name).ToArray();
            Require(previewNames.SequenceEqual(new[]{"Spirit_"+oldId,"Spirit_"+newId}),
                $"expected Spirit_{oldId} → Spirit_{newId}; confirmation shows {string.Join(", ",previewNames)}");
            VerifyConfirmationOrder();
            yield return Capture("05b-deck-confirm");
            yield return PointerClick("戻る");
            Require(!hub.HasModal && hub.Page==HubPage.Deck && session.DeckCopy().SequenceEqual(initialLineup),"closing preview does not save");
            yield return PointerClickControl("Spirit_"+newId);
            yield return PointerClick("決定");
            var expectedDeck=initialLineup.ToArray();expectedDeck[0]=newId;
            Require(session.DeckCopy().SequenceEqual(expectedDeck) && !hub.GetComponentsInChildren<ScrollRect>().Any(),
                "confirmed candidate replaces the chosen slot and returns to the lineup");
            yield return InspectByHolding(CurrentDeck().Find("Spirit_"+newId),newId);
            yield return PointerClickControl("Spirit_"+newId);
            yield return PointerClickControl("Spirit_"+expectedDeck[1]);
            yield return PointerClick("決定");
            expectedDeck[0]=expectedDeck[1];expectedDeck[1]=newId;
            Require(session.DeckCopy().SequenceEqual(expectedDeck),"selecting an already equipped spirit swaps only the chosen slots");
            VerifyCardPortraits(CurrentDeck(),expectedDeck,true);
            Click("戻る");
            Click("スピリター強化　→");yield return null;
            var growthGrid=hub.GetComponentsInChildren<ScrollRect>().Single();
            VerifyCardPortraits(growthGrid.content,ownedIds,false);
            yield return VerifyUpgradeLayout(growthGrid,ownedIds);
            var registered=ownedIds.Where(id=>session.Config.catalog[id].portrait!=null).ToArray();
            if(registered.Length>0)
            {
                int featured=registered[0];
                var card=(RectTransform)growthGrid.content.Find("Spirit_"+featured);
                float distance=growthGrid.content.rect.height-growthGrid.viewport.rect.height;
                if(distance>0)
                    growthGrid.verticalNormalizedPosition=Mathf.Clamp01((card.anchoredPosition.y+
                        card.rect.height*.5f-growthGrid.viewport.rect.height*.5f)/distance);
                card.GetComponent<Button>().onClick.Invoke();
                var selectedCard=hub.GetComponentsInChildren<ScrollRect>().Single().content.Find("Spirit_"+featured);
                Require(selectedCard.Find("Selected")!=null,"registered portrait selected on upgrade screen");
                yield return Capture("06c-registered-spirit");
            }
            var itemSlot=hub.transform.Find("HomeScreen/PageContent/EnhancementItems/Button_強化アイテムを選択");
            Require(itemSlot!=null && itemSlot.GetComponentsInChildren<Image>(true).All(i=>i.sprite==null) &&
                itemSlot.GetComponentsInChildren<RawImage>(true).All(i=>i.texture==null),"enhancement item card has no artwork");
            Debug.Log($"SPIRIT PORTRAITS PASS: {registered.Length}/{ownedIds.Length} owned spirits have registered artwork. The spirit landing, deck editor and confirmation show face crops. Enhancement shows full sprites.");
            int featuredSpirit=registered.Length>0?registered[0]:newId;
            var growthSpirit=hub.GetComponentsInChildren<Button>().Single(b=>b.name=="Spirit_"+featuredSpirit);
            growthSpirit.onClick.Invoke();
            int level=session.Level(featuredSpirit);
            int material=(int)session.Config.catalog[featuredSpirit].element;
            int stock=session.MaterialCount(material);
            Click("強化アイテムを選択");
            var artwork=hub.GetComponentsInChildren<RectTransform>().Single(r=>r.name=="MaterialArtwork");
            Require(artwork.childCount==0 && artwork.GetComponent<Graphic>()==null,"blank enhancement item artwork");
            Click("＋");yield return Capture("06a-material-picker");Click("戻る");
            Click("強化アイテムを選択");Click("＋");Click("決定");
            Require(session.Level(featuredSpirit)==level && session.MaterialCount(material)==stock,"selecting a material spends nothing");
            yield return InspectByHolding(hub.GetComponentsInChildren<ScrollRect>().Single().content.Find("Spirit_"+oldId),oldId,true);
            yield return Capture("06-upgrade");
            yield return PointerClick("強化");VerifyConfirmationOrder();
            yield return Capture("06-upgrade-confirm");
            yield return PointerClick("戻る");
            Require(!hub.HasModal && hub.Page==HubPage.UpgradeList && session.Level(featuredSpirit)==level &&
                session.MaterialCount(material)==stock && session.Progress.Coins==coins,"cancelling spends nothing and leaves the movie closed");
            yield return VerifyEnhancementPresentation(featuredSpirit,material,2,false);
            hub.GetComponentsInChildren<Button>().Single(b=>b.name=="Spirit_"+newId).onClick.Invoke();
            yield return VerifyEnhancementPresentation(newId,(int)session.Config.catalog[newId].element,1,true);
            long medalsAfterUpgrade=session.Progress.Coins;
            Click("戻る");Click("スピリター進化");
            Require(hub.Page==HubPage.Evolution && !hub.GetComponentsInChildren<Button>().Single(b=>b.name=="Button_進化").IsInteractable(),"unregistered evolution is disabled");
            yield return InspectByHolding(hub.GetComponentsInChildren<ScrollRect>().Single().content.Find("Spirit_"+newId),newId);
            yield return Capture("06b-evolution");Click("戻る");
            Click("ホーム");yield return PointerClick("スピリットバトル　→");Require(hub.Page==HubPage.Quests,"quest menu");
            yield return VerifyQuestCards();
            foreach (var size in new[] { new Vector2Int(480, 800), new Vector2Int(720, 900), new Vector2Int(540, 960) })
            {
                Screen.SetResolution(size.x, size.y, FullScreenMode.Windowed);
                yield return new WaitForSeconds(.3f);
                yield return Capture("06-quest-menu-" + size.x + "x" + size.y);
            }
            app.EnterBattle();yield return null;yield return null;
            Require(app.Battle!=null && app.Battle.State.Player.MaxHp==session.DeckHp,"battle deck and level transfer");
            Require(ReferenceEquals(app.Battle.Progress,session.Progress),"shared reward authority");
            Require(FindObjectsByType<EventSystem>(FindObjectsSortMode.None).Length==1,"one battle EventSystem");
            var scenery=app.Battle.View.GetComponentsInChildren<Image>().SingleOrDefault(image=>image.name=="BattleScenery");
            Require(scenery!=null && scenery.isActiveAndEnabled && scenery.sprite!=null && !scenery.raycastTarget,
                "battle scenery displays artwork and allows pointer input through");
            yield return VerifyBattleHandInput();
            yield return Capture("07-battle");
            // Terminal-state fixture: reduce enemy HP, then resolve an ordinary shot to exercise rewards.
            app.Battle.State.Enemy.Receive(app.Battle.State.Enemy.MaxHp-1);
            Require(app.Battle.Shoot(new Vector2(100,450)),"battle launch");
            float deadline=Time.realtimeSinceStartup+40;
            while(app.Battle.Phase!=BattlePhase.Finished && Time.realtimeSinceStartup<deadline)yield return null;
            Require(app.Battle.Phase==BattlePhase.Finished,"battle completion");
            Require(!app.Battle.View.Feedback.DamageCounterVisible,"result hides damage bank");
            Require(session.Progress.Coins>medalsAfterUpgrade && session.Progress.TotalExperience>0,"reward applied");
            var result=app.Battle.View.transform.Find("Screen/Overlay/StageResult");
            var next=result.Find("Button_つぎへ").GetComponent<Button>();
            Require(!next.gameObject.activeSelf,"result animation starts before next appears");
            float resultDeadline=Time.realtimeSinceStartup+8;
            while(!next.gameObject.activeInHierarchy && Time.realtimeSinceStartup<resultDeadline)yield return null;
            Require(next.gameObject.activeInHierarchy,"next appears when the rewards finish");
            yield return Capture("08-result");
            next.onClick.Invoke();yield return null;
            Require(FindObjectsByType<EventSystem>(FindObjectsSortMode.None).Length==1,"one home EventSystem");
            Require(hub.Page==HubPage.Home && session.DeckCopy().Contains(newId),"return keeps inventory");
            ValidateFooter();
            yield return Capture("09-home-return");
            // Repeated creation/teardown and energy exhaustion must not leave a second canvas or input module.
            int remaining=session.Energy;
            for(int i=0;i<remaining && session.Config.battleEnergyCost>0;i++)
            { app.EnterBattle();yield return null;app.ReturnHome();yield return null; }
            if(session.Config.battleEnergyCost>0)
            { app.EnterBattle();Require(app.Battle==null,"energy exhaustion blocks battle"); }
            Debug.Log("HUB SMOKE PASS: home, banner scroll, rates, paid-cost summon and skip, deck confirmation/cancel, upgrade confirmation/cancel, battle loadout, terminal-state rewards, return, repeated teardown, energy exhaustion.");
            if(Array.IndexOf(Environment.GetCommandLineArgs(),"--stay-open")<0)Application.Quit(0);
        }
    }
}
