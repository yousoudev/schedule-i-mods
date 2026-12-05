using System;
using System.Collections;
using System.IO;
using System.Linq;
using Il2CppFishNet;
using Il2CppScheduleOne.Economy;
using Il2CppScheduleOne.Persistence;
using Il2CppScheduleOne.Persistence.Datas;
using Il2CppScheduleOne.PlayerScripts;
using Il2CppScheduleOne.UI;
using Il2CppScheduleOne.UI.Items;
using Il2CppScheduleOne.UI.Phone;
using Il2CppTMPro;
using MelonLoader;
using S1DealerTracker;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

[assembly: MelonInfo(typeof(TrackerQA.GameProbe), "S1DealerTracker QA", "1.0.1", "S1DealerTracker")]
[assembly: MelonGame("TVGS", "Schedule I")]
namespace TrackerQA;

// Built separately and excluded from the release ZIP.
public sealed class GameProbe : MelonMod
{
    string path;
    int stage, failures;
    static RectTransform Root => HUD.Instance.canvasRect.Find("S1DealerTracker")?.TryCast<RectTransform>();
    static WaitForSecondsRealtime Wait(float seconds) => new(seconds);

    public override void OnInitializeMelon()
    {
        const string prefix = "--dealer-tracker-qa=";
        var arg = Environment.GetCommandLineArgs().FirstOrDefault(x => x.StartsWith(prefix, StringComparison.Ordinal));
        if (arg == null) return;
        var folder = Path.GetFullPath(arg.Substring(prefix.Length));
        if (Directory.Exists(folder) && File.Exists(folder + ".disposable")) path = folder;
    }
    void Load()
    {
        var date = Il2CppSystem.DateTime.Now;
        var stamp = new DateTimeData(date);
        var meta = new MetaData(stamp, stamp, Application.version, Application.version, false);
        LoadManager.Instance.StartGame(new SaveInfo(path, 0, "Tracker QA", date, date, 0, Application.version, meta), false, false);
    }
    public override void OnUpdate()
    {
        if (path == null) return;
        if (Time.realtimeSinceStartup > 200) { LoggerInstance.Error("QA timeout"); path = null; Application.Quit(2); return; }
        if (!LoadManager.InstanceExists) return;
        if (stage == 0 && Time.realtimeSinceStartup > 8) { stage++; Load(); }
        if (stage != 1 || !LoadManager.Instance.IsGameLoaded || !Player.Local || !Player.Local.PlayerLoaded ||
            !Player.Local._hasCompletedIntro || !HUD.InstanceExists || !Root || !Root.gameObject.activeInHierarchy) return;
        stage++;
        MelonCoroutines.Start(RunChecked(Suite()));
    }
    IEnumerator RunChecked(IEnumerator suite)
    {
        while (true)
        {
            bool more;
            try { more = suite.MoveNext(); }
            catch (Exception e) { LoggerInstance.Error(e); failures++; break; }
            if (!more) break;
            yield return suite.Current;
        }
        LoggerInstance.Msg($"QA finished with {failures} failure(s).");
        path = null;
        Application.Quit(failures == 0 ? 0 : 2);
    }
    void Check(bool ok, string description)
    {
        if (!ok) failures++;
        LoggerInstance.Msg((ok ? "PASS " : "FAIL ") + description);
    }
    static string Counts(string dealer)
    {
        var row = Root.Find(dealer);
        return !row || !row.gameObject.activeInHierarchy ? null :
            string.Join(",", row.GetComponentsInChildren<TextMeshProUGUI>(false).Select(t => t.text));
    }
    static Dealer FindDealer(string id) => Object.FindObjectsOfType<Dealer>(true).First(d => d.ID == id);
    static bool Before(string first, string second) =>
        Root.Find(first).Cast<RectTransform>().anchoredPosition.y > Root.Find(second).Cast<RectTransform>().anchoredPosition.y;

    static bool BadgeCoversCount(TextMeshProUGUI label)
    {
        var cell = label.transform.parent.Cast<RectTransform>();
        var plate = cell.Find("Count background").GetComponent<Image>();
        var box = plate.rectTransform;
        if (box.GetSiblingIndex() >= label.transform.GetSiblingIndex() || plate.raycastTarget ||
            plate.color.a < .8f || plate.color.grayscale > .15f || label.isTextOverflowing ||
            label.textInfo.characterCount != label.text.Length) return false;
        for (int i = 0; i < label.textInfo.characterCount; i++)
        {
            var c = label.textInfo.characterInfo[i];
            var lo = box.InverseTransformPoint(label.transform.TransformPoint(c.bottomLeft));
            var hi = box.InverseTransformPoint(label.transform.TransformPoint(c.topRight));
            if (!c.isVisible || !box.rect.Contains((Vector2)lo) || !box.rect.Contains((Vector2)hi)) return false;
        }
        return true;
    }
    IEnumerator Suite()
    {
        yield return Wait(1);
        var root = Root;
        Check(Counts("brad_crosby") == "", "empty dealer remains visible");
        Check(!FindDealer("wei_long").IsRecruited && Counts("wei_long") == null, "unrecruited dealer absent");
        Check(Counts("benji_coleman") == "33x", "three baggies, two jars and an overflow brick render one 33x label");
        Check(Counts("jane_lucero") == "10x,15x,15x,20x", "four separate product IDs including a quantity tie");
        Check(Counts("molly_presley") == "1x" && Counts("leo_rivers") == "99x,124x,1000x", "one to four digits on different product icons");
        Check(Before("brad_crosby","molly_presley") && Before("benji_coleman","jane_lucero"), "dealer order");
        var benji = FindDealer("benji_coleman");
        var cell = root.Find("benji_coleman/ogkush");
        var template = ItemUIManager.Instance.DefaultItemUIPrefab.QuantityLabel;
        var label = cell.GetComponentInChildren<TextMeshProUGUI>();
        Check(label.color == template.color && label.font == template.font && label.fontSharedMaterial == template.fontSharedMaterial,
            "inventory font, color and material match");
        Check(root.Find("benji_coleman/Portrait").GetComponent<Image>().sprite == benji.MugshotSprite &&
            cell.Find("Icon").GetComponent<Image>().sprite == benji.Inventory.ItemSlots[0].ItemInstance.Definition.Icon, "native portrait and loose product sprite");
        var conn = InstanceFinder.ClientManager.Connection;
        Check(!OverflowReplication.HasBaseline(benji), "unconfirmed client inventory is unknown");
        Check(OverflowReplication.SendBaseline(benji, conn), "host can send occupied and empty overflow slots via the native target RPC");
        yield return Wait(.6f);
        Check(OverflowReplication.HasBaseline(benji), "FishNet target reader received all ten distinct indices including empty slots");
        var oldW = Screen.width; var oldH = Screen.height; var mode = Screen.fullScreenMode;
        foreach (var size in new[] {(1920,1080),(2560,1440),(3840,2160),(3440,1440)})
        {
            Screen.SetResolution(size.Item1, size.Item2, FullScreenMode.Windowed);
            yield return Wait(1.3f);
            var canvas = HUD.Instance.canvasRect;
            var corners = new Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppStructArray<Vector3>(4);
            root.GetWorldCorners(corners);
            var lo = canvas.InverseTransformPoint(corners[0]);
            var hi = canvas.InverseTransformPoint(corners[2]);
            var area = canvas.rect;
            Check(Screen.width == size.Item1 && Screen.height == size.Item2 && lo.x >= area.xMin-.1f &&
                hi.x <= area.xMax+.1f && lo.y >= area.yMin-.1f && hi.y <= area.yMax+.1f,
                $"tracker inside {Screen.width}x{Screen.height} canvas (requested {size.Item1}x{size.Item2})");
            Check(Math.Abs(hi.x - area.xMax) < .1f && root.rect.width <= 200 && root.rect.height <= 210,
                "compact default footprint flush with the right edge");
            Check(root.GetComponentsInChildren<TextMeshProUGUI>(false).All(BadgeCoversCount),
                "every visible digit and suffix fits its dark background");
            if (size.Item1 == 1920) ScreenCapture.CaptureScreenshot(Path.Combine(Path.GetDirectoryName(path), "tracker-1.0.1-1080p.png"));
        }
        Screen.SetResolution(oldW, oldH, mode);
        Settings.HideEmpty.Value = true;
        yield return Wait(.3f);
        Check(Counts("brad_crosby") == null, "hiding empty dealers");
        Settings.HideEmpty.Value = false;
        Settings.Scale.Value = 2.5f;
        var scaler = HUD.Instance.canvas.GetComponentInParent<UnityEngine.UI.CanvasScaler>();
        var reference = scaler.referenceResolution;
        scaler.referenceResolution = reference * .65f;
        yield return Wait(.5f);
        var jrow = root.Find("jane_lucero");
        var topCell = jrow.Find("ogkush").Cast<RectTransform>();
        var lastCell = jrow.Find("granddaddypurple").Cast<RectTransform>();
        var face = jrow.Find("Portrait").Cast<RectTransform>();
        Check(Counts("jane_lucero") == "10x,15x,15x,20x" && lastCell.anchoredPosition.y < topCell.anchoredPosition.y &&
            Math.Abs(lastCell.anchoredPosition.y - face.anchoredPosition.y) <= 3, "overflow wraps with largest product beside portrait");
        scaler.referenceResolution = reference;
        Settings.Scale.Value = 1f;
        yield return Wait(.4f);
        var position = root.anchoredPosition;
        Settings.OffsetX.Value = 30;
        Settings.OffsetY.Value = 45;
        Settings.Opacity.Value = .22f;
        yield return Wait(.4f);
        Check(Math.Abs(root.anchoredPosition.x - position.x + 30) < .1f &&
            Math.Abs(root.anchoredPosition.y - position.y + 45) < .1f &&
            Math.Abs(root.GetComponent<Image>().color.a - .22f) < .01f, "offsets and opacity");
        Settings.OffsetX.Value = Settings.OffsetY.Value = 0;
        Settings.Opacity.Value = .38f;
        var molly = FindDealer("molly_presley");
        molly.Inventory.ItemSlots[0].ClearStoredInstance(false);
        var jane = FindDealer("jane_lucero");
        jane.Inventory.ItemSlots[0].SetQuantity(18, false);
        yield return Wait(.6f);
        Check(Counts("molly_presley") == "" && Before("molly_presley","benji_coleman"), "last unit removed");
        Check(Counts("jane_lucero") == "15x,15x,18x,20x", "products resort after native stack event: " + Counts("jane_lucero"));
        Check(root.GetComponentsInChildren<TextMeshProUGUI>(false).All(BadgeCoversCount), "badges follow pooled labels after resorting");
        benji.overflowSlots[0].SetQuantity(4, false);
        yield return Wait(.6f);
        Check(Counts("benji_coleman") == "93x" && Before("jane_lucero","benji_coleman"), "dealers resort live: " + Counts("benji_coleman"));
        FindDealer("wei_long").SetIsRecruited(null);
        yield return Wait(1.3f);
        Check(Counts("wei_long") == "", "newly recruited dealer appears");
        Phone.Instance.SetIsOpen(true);
        yield return Wait(.4f);
        Check(!root.gameObject.activeInHierarchy, "hidden on phone");
        Phone.Instance.SetIsOpen(false);
        var inventory = GameplayMenuInterface.Instance.CharacterInterface;
        inventory.Open();
        yield return Wait(.4f);
        Check(!root.gameObject.activeInHierarchy, "hidden in character inventory");
        inventory.Close();
        Settings.Enabled.Value = false;
        yield return Wait(.4f);
        Check(!root.gameObject.activeSelf, "disabled tracker");
        Settings.Enabled.Value = true;
        LoadManager.Instance.ExitToMenu(null, null, false);
        yield return Wait(5);
        Check(!root, "panel destroyed leaving save");
        Load();
        double deadline = Time.realtimeSinceStartupAsDouble + 75;
        while ((!HUD.InstanceExists || !Root || !Root.gameObject.activeInHierarchy) && Time.realtimeSinceStartupAsDouble < deadline)
            yield return Wait(.3f);
        Check(HUD.InstanceExists && Root && Counts("benji_coleman") == "33x", "save reload restores initial inventory");
        int panels = 0;
        if (HUD.InstanceExists)
            for (int i=0; i<HUD.Instance.canvasRect.childCount; i++) if (HUD.Instance.canvasRect.GetChild(i).name=="S1DealerTracker") panels++;
        Check(panels == 1, "one tracker after reload");
    }
}
