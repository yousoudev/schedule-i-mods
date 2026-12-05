// Optional development-only Melon. Launch with --kkchat-test-save=<absolute disposable fixture>.
using System;
using System.IO;
using Il2CppFishNet;
using Il2CppScheduleOne;
using Il2CppScheduleOne.Persistence;
using Il2CppScheduleOne.Persistence.Datas;
using Il2CppScheduleOne.PlayerScripts;
using Il2CppScheduleOne.UI;
using MelonLoader;
using UnityEngine;

[assembly: MelonInfo(typeof(KKChat.Tests.GameProbe), "KKChat runtime probe", "1.1.0", "KKChat")]
[assembly: MelonGame("TVGS", "Schedule I")]

namespace KKChat.Tests;
public sealed class GameProbe : MelonMod
{
    string fixture, reloadFixture;
    bool started, suiteStarted; int stage; int originalWidth, originalHeight; FullScreenMode originalMode;
    readonly (int W,int H)[] sizes = { (1280,720), (1920,1080), (2560,1440), (3840,2160), (3440,1440) };
    float next;
    public override void OnInitializeMelon()
    {
        fixture = MarkedPath("--kkchat-test-save=");
        reloadFixture = MarkedPath("--kkchat-reload-save=");
    }
    static string MarkedPath(string prefix)
    {
        foreach (string arg in Environment.GetCommandLineArgs())
            if (arg.StartsWith(prefix, StringComparison.Ordinal))
            {
                var path = Path.GetFullPath(arg.Substring(prefix.Length));
                if (Directory.Exists(path) && File.Exists(path + ".kkchat-disposable")) return path;
            }
        return null;
    }
    internal static void LoadFixture(string path)
    {
        var date = Il2CppSystem.DateTime.Now;
        var stamp = new DateTimeData(date);
        var meta = new MetaData(stamp, stamp, Application.version, Application.version, false);
        var info = new SaveInfo(path, 0, "KKChat QA", date, date, 0, Application.version, meta);
        LoadManager.Instance.StartGame(info, false, false);
    }
    public override void OnUpdate()
    {
        if (fixture == null || Time.realtimeSinceStartup < next || !LoadManager.InstanceExists) return;
        next = Time.realtimeSinceStartup + 5;
        if (!started)
        {
            if (Time.realtimeSinceStartup < 8) return;
            started = true;
            LoggerInstance.Msg("Loading disposable main-world fixture.");
            LoadFixture(fixture);
            return;
        }
        var lm = LoadManager.Instance;
        var p = Player.Local;
        if (!lm.IsGameLoaded || !p || !p.PlayerLoaded) return;
        var cn = InstanceFinder.ClientManager.Connection;
        var owner = p.Owner;
        var hud = HUD.Instance;
        var root = hud.canvasRect.Find("KKChat")?.TryCast<RectTransform>();
        var net = Mod.Net;
        LoggerInstance.Msg($"state={SceneState.ActiveState?.name} focused={Application.isFocused} clientConn={cn.IsValid}/{cn.IsActive}/{cn.Authenticated} owner={owner.IsValid}/{owner.IsActive}/{owner.Authenticated} localNameSet={!string.IsNullOrWhiteSpace(p.PlayerName)} localIdentity={net.LocalPerson != null} netReady={net.Ready} rows={net.View.Rows.Count} panel={!!root} open={Mod.Capturing} typing={GameInput.IsTyping}");
        if (Array.IndexOf(Environment.GetCommandLineArgs(), "--kkchat-suite") >= 0)
        {
            if (!suiteStarted && Mod.Net.Ready && Mod.Net.LocalPerson != null && root && p._hasCompletedIntro)
            {
                suiteStarted = true;
                MelonCoroutines.Start(RunChecked(new RuntimeSuite(LoggerInstance).Run(reloadFixture)));
            }
            return;
        }
        if (stage == 0)
        {
            originalWidth = Screen.width; originalHeight = Screen.height; originalMode = Screen.fullScreenMode;
        }
        else if (stage <= sizes.Length)
        {
            LoggerInstance.Msg($"Layout {Screen.width}x{Screen.height} canvas={hud.canvasRect.rect.size} panel={root?.sizeDelta} offset={root?.anchoredPosition} active={root?.gameObject.activeInHierarchy}");
        }
        if (stage < sizes.Length)
        {
            var (w,h) = sizes[stage++];
            Screen.SetResolution(w,h,FullScreenMode.Windowed);
            if (net.Ready) LoggerInstance.Msg("Host submit accepted=" + net.Submit("Layout test " + w + " × " + h + " <size=80>literal</size>"));
        }
        else if (stage == sizes.Length)
        {
            stage++;
            Screen.SetResolution(originalWidth,originalHeight,originalMode);
            if (net.Host != null && net.Ready)
            {
                var supplier = UnityEngine.Object.FindObjectOfType<Il2CppScheduleOne.Economy.Supplier>();
                if (supplier)
                {
                    float before = supplier.Debt;
                    supplier.ChangeDebt(450);
                    float financed = supplier.Debt;
                    supplier.ChangeDebt(-Math.Min(400, financed));
                    LoggerInstance.Msg($"Supplier native debt {before} / {financed} / {supplier.Debt}.");
                }
            }
        }
        else if (stage == sizes.Length + 1)
        {
            stage++;
            foreach (var row in net.View.Rows) LoggerInstance.Msg($"Retained #{row.Message.Sequence}: {row.Message.Text}");
        }
        else next = Time.realtimeSinceStartup + 20;
    }
    System.Collections.IEnumerator RunChecked(System.Collections.IEnumerator suite)
    {
        for (;;)
        {
            bool more;
            try { more = suite.MoveNext(); }
            catch (Exception e)
            {
                LoggerInstance.Error("Runtime suite aborted: " + e);
                Application.Quit(2);
                yield break;
            }
            if (!more) yield break;
            yield return suite.Current;
        }
    }
}
