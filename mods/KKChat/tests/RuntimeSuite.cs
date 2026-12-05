using System;
using System.Collections;
using System.Linq;
using Il2CppScheduleOne;
using Il2CppScheduleOne.Economy;
using Il2CppScheduleOne.Money;
using Il2CppScheduleOne.PlayerScripts;
using Il2CppScheduleOne.Skating;
using Il2CppScheduleOne.Product;
using Il2CppScheduleOne.UI;
using Il2CppScheduleOne.UI.Phone;
using Il2CppScheduleOne.UI.Shop;
using Il2CppTMPro;
using MelonLoader;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

namespace KKChat.Tests;

// Used only with a marked disposable save. All economic inputs below are test fixtures.
internal sealed class RuntimeSuite
{
    readonly MelonLogger.Instance log;
    int failed, passed;
    internal RuntimeSuite(MelonLogger.Instance log) => this.log = log;
    void Check(bool ok, string description)
    {
        if (ok) passed++; else failed++;
        log.Msg((ok ? "PASS " : "FAIL ") + description);
    }
    static void Keys(params Key[] keys)
    {
        var keyboard = Keyboard.current;
        // Use the native device's state size. IL2CPP interop's KeyboardState fixed buffer
        // can truncate higher key bits when marshalled as a managed generic struct.
        var buffer = StateEvent.From(keyboard, out var evt, Unity.Collections.Allocator.Temp, true);
        try
        {
            foreach (var key in keys) InputControlExtensions.WriteValueIntoEvent<float>(keyboard[key], 1f, evt);
            InputSystem.QueueEvent(evt);
        }
        finally { buffer.Dispose(); }
    }
    static bool Has(string text) => Mod.Net.View.Rows.Any(row => row.Message.Text.Contains(text, StringComparison.Ordinal));
    static int Count => Mod.Net.View.Rows.Count;

    bool CenteredCaret(TMP_InputField field)
    {
        field.ForceLabelUpdate();
        Canvas.ForceUpdateCanvases();
        field.m_CaretVisible = true;
        field.AssignPositioningIfNeeded();
        field.UpdateGeometry();
        var vertices = field.mesh.vertices;
        if (!field.caretRectTrans || vertices.Length < 4) return false;
        var box = field.GetComponent<RectTransform>();
        float min = float.MaxValue, max = float.MinValue;
        for (int i = 0; i < 4; i++)
        {
            float y = box.InverseTransformPoint(field.caretRectTrans.TransformPoint(vertices[i])).y;
            min = Math.Min(y, min); max = Math.Max(y, max);
        }
        log.Msg($"Caret draft length={field.text.Length} bottom={min:F1} top={max:F1} box center={box.rect.center.y:F1}");
        return max > min + 5 && Math.Abs((min + max) / 2 - box.rect.center.y) <= 1.5f;
    }

    internal IEnumerator Run(string reloadFixture)
    {
        var net = Mod.Net;
        var hud = HUD.Instance;
        var panel = hud.canvasRect.Find("KKChat").Cast<RectTransform>();
        var field = panel.GetComponentInChildren<TMP_InputField>(true);
        if (Keyboard.current == null) InputSystem.AddDevice("Keyboard", "KKChat test keyboard").MakeCurrent();
        if (Mouse.current == null) InputSystem.AddDevice("Mouse", "KKChat test mouse").MakeCurrent();
        var pause = PauseMenu.Instance;
        if (pause.IsPaused) pause.Resume();
        yield return new WaitForSecondsRealtime(.6f);
        int initial = Count;
        Check(net.Submit("Host smoke") && Count == initial + 1, "local authoritative echo exactly once");
        Check(!net.Submit("  ") && Count == initial + 1, "empty host input rejected");
        bool beforeLook = PlayerCamera.Instance.CanLook, beforeMove = PlayerMovement.Instance.CanMove;
        Keys(Key.Enter); yield return null; yield return null; Keys();
        yield return new WaitForSecondsRealtime(.3f);
        Check(Mod.Capturing && field.isFocused, "queued Enter opens native focused TMP input");
        Keys(Key.W, Key.Space); yield return new WaitForSecondsRealtime(.15f);
        Check(Math.Abs(PlayerMovement.Instance.verticalAxis) < .01f && !PlayerMovement.Instance.IsJumping &&
            !PlayerCamera.Instance.CanLook, "typing movement and jump keys produces no gameplay input");
        Keys(); yield return new WaitForSecondsRealtime(.12f);
        if (Mod.Capturing)
        {
            Check(CenteredCaret(field), "empty caret centered in input");
            field.text = "World test <b>literal</b> 🌿";
            field.MoveTextEnd(false);
            yield return new WaitForSecondsRealtime(.1f);
            Check(CenteredCaret(field), "typed caret centered in input");
            Keys(Key.Enter); yield return null; yield return null; Keys();
            yield return new WaitForSecondsRealtime(.3f);
            Check(!Mod.Capturing && Has("World test") && Count == initial+2, "submit closes input and appends one message");
            Check(PlayerCamera.Instance.CanLook == beforeLook && PlayerMovement.Instance.CanMove == beforeMove, "previous controls restored");
            Keys(Key.Enter); yield return null; yield return null; Keys();
            yield return new WaitForSecondsRealtime(.3f);
            field.text = "Cancelled draft";
            Keys(Key.Escape); yield return new WaitForSecondsRealtime(.08f);
            log.Msg($"Escape down={Keyboard.current.escapeKey.isPressed} active state={SceneState.ActiveState?.name}");
            Keys();
            yield return new WaitForSecondsRealtime(.3f);
            log.Msg($"Escape result capture={Mod.Capturing} pause={pause.IsPaused} state={SceneState.ActiveState?.name} draftSent={Has("Cancelled draft")}");
            Check(!Mod.Capturing && !Has("Cancelled draft") && !pause.IsPaused, "Escape cancels exclusive of pause");
        }
        float normal = panel.anchoredPosition.y;
        GameplayMenu.Instance.Open();
        yield return new WaitForSecondsRealtime(.7f);
        net.Submit("Message received with inventory open");
        yield return new WaitForSecondsRealtime(.2f);
        log.Msg($"Inventory discard={hud.discardSlot.Rect.gameObject.activeInHierarchy} normal={normal} raised={panel.anchoredPosition.y} nativeState={SceneState.ActiveState?.name}");
        Check(panel.anchoredPosition.y > normal && hud.discardSlot.Rect.gameObject.activeInHierarchy, "visible native discard raises received messages");
        GameplayMenu.Instance.Close(); yield return new WaitForSecondsRealtime(.7f);
        Check(Math.Abs(panel.anchoredPosition.y-normal)<1, "closing inventory restores HUD anchor");
        var scaler = hud.canvas.GetComponentInParent<UnityEngine.UI.CanvasScaler>();
        if (scaler)
        {
            var original = scaler.referenceResolution;
            float originalWidth = panel.rect.width;
            scaler.referenceResolution = original * .8f;
            yield return new WaitForSecondsRealtime(.3f);
            Check(Math.Abs(panel.rect.width - originalWidth) > 1 &&
                Math.Abs(panel.rect.width - hud.canvasRect.rect.width * Settings.Width) < 1 &&
                Math.Abs(panel.anchoredPosition.x + 12) < 1, "HUD scaler change preserves chat width fraction and right margin");
            scaler.referenceResolution = original;
            yield return new WaitForSecondsRealtime(.3f);
        }
        else Check(false, "HUD CanvasScaler available");
        var nativeText = TextInputScreen.Instance;
        nativeText.Open("QA input", "Existing draft", null, 50);
        yield return new WaitForSecondsRealtime(.3f);
        bool editing = nativeText.IsOpen && nativeText.InputField.gameObject.activeInHierarchy;
        Keys(Key.Enter); yield return null; yield return null; Keys();
        yield return new WaitForSecondsRealtime(.2f);
        Check(editing && !Mod.Capturing, "native text entry retains Enter");
        if (nativeText.IsOpen) nativeText.Close(false);
        HintDisplay.Instance.ShowHint("Test prompt", 30f, "Test prompt");
        yield return new WaitForSecondsRealtime(1.0f);
        Keys(Key.Enter); yield return null; yield return null; Keys();
        yield return new WaitForSecondsRealtime(.3f);
        Check(!Mod.Capturing, "native hint retains Enter");
        HintDisplay.Instance.Hide();
        var caller = ScriptableObject.CreateInstance<Il2CppScheduleOne.ScriptableObjects.CallerID>();
        caller.Name = "QA";
        CallNotification.Instance.SetIsOpen(true, caller);
        yield return new WaitForSecondsRealtime(.3f);
        bool ringing = CallNotification.Instance.IsOpen;
        Keys(Key.Enter); yield return null; yield return null; Keys();
        yield return new WaitForSecondsRealtime(.2f);
        Check(ringing && !Mod.Capturing, "incoming call notification retains Enter");
        CallNotification.Instance.SetIsOpen(false, caller);
        pause.Pause(); yield return new WaitForSecondsRealtime(.4f);
        Keys(Key.Enter); yield return null; yield return null; Keys();
        yield return new WaitForSecondsRealtime(.2f);
        Check(!Mod.Capturing, "pause modal retains keyboard");
        pause.Resume(); yield return new WaitForSecondsRealtime(.4f);

        var supplier = UnityEngine.Object.FindObjectOfType<Supplier>();
        int old = Count;
        float debt = supplier.Debt;
        supplier.ChangeDebt(240);
        float owed = supplier.Debt;
        supplier.ChangeDebt(-Math.Min(60, owed));
        yield return new WaitForSecondsRealtime(.3f);
        Check(owed > debt && supplier.Debt < owed && Count == old+2 && Has("Remaining debt"), "two supplier changes produce one order and one repayment");
        var payment = panel.Find("History").GetComponentsInChildren<TextMeshProUGUI>(false)
            .First(t => t.text.Contains("Remaining debt"));
        payment.ForceMeshUpdate();
        var rendered = payment.GetParsedText();
        var chars = payment.textInfo.characterInfo;
        var tag = chars[rendered.IndexOf("[S]",StringComparison.Ordinal)].color;
        var cash = chars[rendered.IndexOf('$')].color;
        var npc = chars[rendered.IndexOf(supplier.FullName,StringComparison.Ordinal)].color;
        Check(tag.r == 0xA9 && tag.g == 0xAD && cash.g == 0xD9 && cash.r == 0x81 && npc.r == 0xFF && npc.g == 0xAB,
            "TMP renders gray system prefix, green amount and orange supplier name");
        var money = MoneyManager.Instance;
        log.Msg("Native group net worth=" + money.GetNetWorth());
        var shop = ShopInterface.AllShops[0];
        old = Count;
        money.CreateOnlineTransaction("Fixture deposit", 1000, 1, "");
        yield return new WaitForSecondsRealtime(.2f);
        Check(Count == old, "internal transaction omitted");
        money.CreateOnlineTransaction("Delivery from " + shop.ShopName, -200, 1, "");
        yield return new WaitForSecondsRealtime(.2f);
        Check(Count == old+1 && Has("order of $200"), "delivery ledger commit announces once");
        money.CreateOnlineTransaction("Purchase from " + shop.ShopName, -210, 1, "");
        yield return new WaitForSecondsRealtime(.2f);
        Check(Count == old+2 && Has("purchase of $210"), "purchase ledger commit announces once");
        money.CreateOnlineTransaction("Purchase from " + shop.ShopName, -5, 1, "");
        yield return new WaitForSecondsRealtime(.2f);
        Check(Count == old+2, "routine purchase omitted");
        var product = ProductManager.Instance.AllProducts[0];
        var item = product.GetDefaultInstance(1);
        var items = new Il2CppSystem.Collections.Generic.List<Il2CppScheduleOne.ItemFramework.ItemInstance>();
        items.Add(item);
        var products = new ProductList();
        products.entries.Add(new ProductList.Entry { ProductID = product.ID, Quantity = 1 });
        var customer = UnityEngine.Object.FindObjectOfType<Customer>();
        old = Count;
        customer.ProcessHandoverServerSide(items,true,350,products,.9f,null);
        yield return new WaitForSecondsRealtime(.5f);
        Check(Count == old+1 && Has("deal worth $350"), "server handover produces one paid receipt announcement");
        old = Count;
        customer.ProcessHandoverServerSide(items,true,5,products,.9f,null);
        yield return new WaitForSecondsRealtime(.3f);
        Check(Count == old, "small server handover omitted");
        // Use the real cart with an affordable stock item and an explicitly empty fixture wallet.
        var stores = ShopInterface.AllShops;
        ShopListing listing = null;
        ShopInterface counter = null;
        for (int i=0; i<stores.Count && listing == null; i++)
        {
            var store = stores[i];
            if (!store || !store.Cart) continue;
            for (int j=0; j<store.Listings.Count; j++)
            {
                var candidate = store.Listings[j];
                if (candidate.IsInStock && candidate.Price >= 250 && candidate.Price <= 1200)
                { counter = store; listing = candidate; break; }
            }
        }
        if (counter && listing != null)
        {
            counter.PaymentType = ShopInterface.EPaymentType.Cash;
            counter.SetIsOpen(true);
            yield return new WaitForSecondsRealtime(.25f);
            money.ChangeCashBalance(-money.cashBalance,false,false);
            counter.Cart.AddItem(listing,1);
            old = Count;
            counter.Cart.Buy(); yield return new WaitForSecondsRealtime(.2f);
            Check(Count == old && counter.Cart.cartDictionary.Count>0, "unaffordable cart produces no announcement");
            money.ChangeCashBalance(listing.Price,false,false);
            counter.Cart.Buy(); yield return new WaitForSecondsRealtime(.3f);
            Check(Count == old+1 && counter.Cart.cartDictionary.Count==0, "actual funded cash checkout announces once");
            if (counter.IsOpen) counter.Close();
        }
        else Check(false, "cash checkout fixture has a stocked listing");
        yield return new WaitForSecondsRealtime(6.4f);
        Check(!panel.gameObject.activeSelf, "all messages expired and panel hidden");

        for (int i=0; i<251; i++) net.Host.Activity(null,$"Line {i} " + new string('w',85));
        yield return new WaitForSecondsRealtime(.3f);
        Check(Count == 250 && panel.Find("History").childCount <= Settings.Lines+1, "full FIFO history uses a viewport-sized row pool");
        Keys(Key.Enter); yield return null; yield return null; Keys();
        yield return new WaitForSecondsRealtime(.3f);
        var track = panel.Find("Scroll track");
        Check(Mod.Capturing && track.gameObject.activeInHierarchy, "retained history exposes scrollbar");
        var thumb = track.Find("Scroll thumb").Cast<RectTransform>();
        InputSystem.QueueStateEvent(Mouse.current,new MouseState { scroll = new Vector2(0,120) });
        yield return new WaitForSecondsRealtime(.3f);
        float thumbY = thumb.anchoredPosition.y;
        Check(thumbY>0, "native mouse wheel scrolls retained history");
        var visible = panel.Find("History").GetComponentsInChildren<TextMeshProUGUI>(false);
        string anchor = visible[0].text;
        net.Host.Activity(null,"A new live event");
        yield return new WaitForSecondsRealtime(.3f);
        Check(anchor == panel.Find("History").GetComponentsInChildren<TextMeshProUGUI>(false)[0].text, "incoming live event preserves the reading position during eviction");
        Keys(Key.Escape); yield return new WaitForSecondsRealtime(.08f); Keys();
        yield return new WaitForSecondsRealtime(.3f);
        Keys(Key.Enter); yield return null; yield return null; Keys();
        yield return new WaitForSecondsRealtime(.15f);
        var mark = net.View.Sequence;
        field.text = "   ";
        Keys(Key.Enter); yield return null; yield return null; Keys();
        yield return new WaitForSecondsRealtime(.15f);
        Check(!Mod.Capturing && net.View.Sequence == mark, "blank Enter closes chat without publishing");

        for (int i = 0; i < Settings.Burst; i++) net.Submit("Rate test");
        Keys(Key.Enter); yield return null; yield return null; Keys();
        yield return new WaitForSecondsRealtime(.15f);
        field.text = "Held draft";
        mark = net.View.Sequence;
        Keys(Key.Enter); yield return null; yield return null; Keys();
        yield return new WaitForSecondsRealtime(.15f);
        var notice = panel.Find("Input/Send status").GetComponent<TextMeshProUGUI>();
        Check(Mod.Capturing && field.text == "Held draft" && notice.gameObject.activeInHierarchy &&
            notice.text.StartsWith("Slow down") && net.View.Sequence == mark, "rate limit retains draft and displays private cooldown");
        yield return new WaitForSecondsRealtime(Settings.Window + .2f);
        Check(!notice.gameObject.activeSelf, "cooldown clears while typing");
        Keys(Key.Enter); yield return null; yield return null; Keys();
        yield return new WaitForSecondsRealtime(.2f);
        Check(!Mod.Capturing && net.View.Sequence == mark + 1 && Has("Held draft"), "draft sends once after cooldown");

        var movement = PlayerMovement.Instance;
        var direction = Vector3.ProjectOnPlane(Player.Local.transform.forward, Vector3.up).normalized;
        movement.SetResidualVelocity(direction, 4f / Mathf.Max(Time.deltaTime, .001f), 1f);
        yield return new WaitForSecondsRealtime(.1f);
        Keys(Key.Enter); yield return null; yield return null; Keys();
        var coastingFrom = movement.Controller.transform.position;
        yield return new WaitForSecondsRealtime(.15f);
        float carried = Vector3.Dot(movement.Controller.transform.position - coastingFrom, direction);
        log.Msg($"On-foot residual motion distance={carried:F3} m");
        Check(Mod.Capturing && carried > .03f,
            "on-foot residual motion continues while typing");
        Keys(Key.Enter); yield return null; yield return null; Keys();
        yield return new WaitForSecondsRealtime(1f);
        var inv = PlayerInventory.Instance;
        var defs = Registry.Instance.GetAllItems();
        for (int i = 0; i < defs.Count; i++)
        {
            var def = defs[i];
            if (!def || !def.Equippable || !def.Equippable.TryCast<Skateboard_Equippable>()) continue;
            var slot = inv.hotbarSlots[0];
            slot.SetStoredItem(def.GetDefaultInstance(1), false);
            inv.Equip(slot);
            break;
        }
        yield return new WaitForSecondsRealtime(.35f);
        var eq = inv.Equippable?.TryCast<Skateboard_Equippable>();
        if (eq) eq.Mount();
        yield return new WaitForSecondsRealtime(.35f);
        var board = Player.Local.ActiveSkateboard;
        Check(board && eq && eq.IsRiding, "native skateboard mounted in disposable save");
        if (board)
        {
            var forward = Vector3.ProjectOnPlane(board.transform.forward, Vector3.up).normalized;
            board.SetVelocity(forward * 5f);
            Vector3 start = board.Rb.position;
            Keys(Key.Enter); yield return null; yield return null; Keys(Key.S, Key.A, Key.Space);
            yield return new WaitForSecondsRealtime(.15f);
            float speed = Vector3.Dot(board.Rb.velocity, forward);
            log.Msg($"Riding chat active={Mod.Capturing} mounted={eq.IsRiding} forward speed={speed:F2} state={SceneState.ActiveState?.name}");
            Check(Mod.Capturing && eq.IsRiding && Player.Local.ActiveSkateboard == board && speed > 1 &&
                Vector3.Dot(board.Rb.position - start, forward) > .05f, "opening chat preserves mounted forward motion");
            Check(!board.braking && Math.Abs(board.horizontalInput) < .01f && board.jumpHeldTime <= .01f,
                "typing brake, steer and jump keys leaves board input neutral");
            Keys(); yield return new WaitForSecondsRealtime(.1f);
            Keys(Key.Escape); yield return new WaitForSecondsRealtime(.08f); Keys();
            yield return new WaitForSecondsRealtime(.2f);
            Check(!Mod.Capturing && eq.IsRiding && Player.Local.ActiveSkateboard == board, "closing chat returns to riding the same board");
        }
        var originalSession = net.View.Session;
        Il2CppScheduleOne.Persistence.LoadManager.Instance.ExitToMenu(null,null,false);
        yield return new WaitForSecondsRealtime(4f);
        Check(net.Host == null && net.View.Rows.Count == 0, "exiting the world clears session history");
        if (reloadFixture != null)
        {
            GameProbe.LoadFixture(reloadFixture);
            double deadline = Time.realtimeSinceStartupAsDouble + 90;
            while ((!net.Ready || net.LocalPerson == null || !HUD.InstanceExists ||
                !HUD.Instance.canvasRect.Find("KKChat")) && Time.realtimeSinceStartupAsDouble < deadline)
                yield return new WaitForSecondsRealtime(.25f);
            Check(net.Ready && net.View.Session != originalSession && Count <= 1 && !Has("A new live event"),
                "different save starts a new session without prior chat");
            int panels = 0;
            if (HUD.InstanceExists)
            {
                var canvas = HUD.Instance.canvasRect;
                for (int i = 0; i < canvas.childCount; i++)
                    if (canvas.GetChild(i).name == "KKChat") panels++;
            }
            int before = Count;
            Check(panels == 1 && net.Submit("Reload echo") && Count == before + 1,
                "reloaded world contains one chat panel and one authoritative echo");
        }
        log.Msg($"Runtime suite complete: {passed} passed, {failed} failed.");
        Application.Quit(failed == 0 ? 0 : 1);
    }
}
