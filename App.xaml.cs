using Microsoft.UI.Xaml;

namespace WishWinUI;

/// <summary>WinUI 3 入口：加载设置、历史与角色池，然后打开主窗口。</summary>
public partial class App : Application
{
    private Window? _window;

    /// <summary>全局设置（代替网页的 localStorage）。</summary>
    public Core.AppSettings Settings { get; private set; } = new();
    /// <summary>抽卡历史与每周保底状态。</summary>
    public Core.HistoryStore Store { get; private set; } = null!;

    /// <summary>抽卡引擎。</summary>
    public Core.GachaEngine Engine { get; private set; } = null!;

    /// <summary>
    /// 重新读取存储（更改数据目录后调用）。
    /// HistoryStore 在构造时就固定了路径，所以直接换新实例。
    /// </summary>
    public void ReloadStorage()
    {
        Store = new Core.HistoryStore(Settings.HistoryPath);

        // 把「当前是第几期卡池」接到设置上：第一次抽卡时记录起点，之后每 21 天自动 +1
        Core.HistoryStore.CurrentBannerIndexProvider = () => Settings.CurrentBannerIndex;

        Engine = new Core.GachaEngine(Store);
        RestoreOrRebuildPool();
    }

    /// <summary>
    /// 启动时恢复角色池：期数没变就沿用上次的星级划分和 UP，
    /// 满 21 天进入新一期才重新洗牌。
    /// </summary>
    private void RestoreOrRebuildPool()
    {
        int index = Settings.CurrentBannerIndex;

        if (Settings.Banner is { Characters.Count: > 0 } saved && saved.Index == index)
        {
            Engine.AttachPool(Core.CharacterPool.FromSnapshot(saved));
            RememberBannerUPs(Engine.Pool);
            return;
        }

        RebuildPool(startNewBanner: false);
    }

    /// <summary>
    /// 按当前名单重新洗牌并重抽 UP，同时把新一期快照写回设置。
    /// 名单和当前这一期完全一样时什么都不做（星级划分和 UP 都保持不变）；
    /// 名单不一样时自动进入下一期，旧记录留在旧期里。
    /// 返回值：true 表示角色池真的变了。
    /// </summary>
    public bool RebuildPool(IReadOnlyList<string>? names = null, bool startNewBanner = true)
    {
        var list = names ?? (Settings.ActiveNames.Count > 0 ? Settings.ActiveNames : DefaultNames);

        // 名单没变、期数也没变 → 原样保留，绝不重新随机
        if (startNewBanner
            && Settings.Banner is { Characters.Count: > 0 } current
            && current.Index == Settings.CurrentBannerIndex
            && SameNames(current, list))
        {
            Engine.AttachPool(Core.CharacterPool.FromSnapshot(current));
            return false;
        }

        var pool = Core.CharacterPool.Build(list);

        // 还没有名单时不建快照。
        // 否则启动时会凭空占掉第 1 期，之后真正导入名单就变成第 2 期了。
        if (list.Count == 0 && Settings.Banner is null)
        {
            Engine.AttachPool(pool);
            return false;
        }

        // 名单和上一期不一样 → 不能覆盖当前期，自动切到下一期。
        // 注意这里不能用 Characters.Count > 0 做条件：清空名单后快照是空的，
        // 之后再填新名字也属于「名单变了」，必须换期。
        if (startNewBanner
            && Settings.Banner is { } old
            && !SameNames(old, list))
        {
            Settings.BannerManualOffset++;
        }

        Settings.Banner = pool.ToSnapshot(Settings.CurrentBannerIndex);
        Settings.Save();

        Engine.AttachPool(pool);
        RememberBannerUPs(pool);
        return true;
    }

    /// <summary>把这一期的 UP 名字记进对应期的存档，供「卡池回忆录」显示。</summary>
    private void RememberBannerUPs(Core.CharacterPool pool)
    {
        var banner = Store.GetOrCreate(Settings.CurrentBannerIndex);
        banner.FiveStarUPName = pool.FiveStarUP?.Name;
        banner.FourStarUPNames = pool.FourStarUPs.Select(c => c.Name).ToList();
        Store.Save();
    }
    /// <summary>快照里的名字和新名单是不是同一批（忽略顺序）。</summary>
    private static bool SameNames(Core.BannerSnapshot snapshot, IReadOnlyList<string> names)
    {
        var oldSet = snapshot.Characters.Select(c => c.Name).ToHashSet();
        var newSet = names.Select(n => (n ?? "").Trim())
                          .Where(n => n.Length > 0)
                          .ToHashSet();
        return oldSet.SetEquals(newSet);
    }

    /// <summary>从磁盘重新读取全部数据（导入备份后调用）。</summary>
    public void ReloadFromDisk()
    {
        Settings = Core.AppSettings.Load();
        ReloadStorage();
        Services.NetworkTime.Enabled = Settings.TimeSyncEnabled;
        MainWindowInstance?.ApplyTheme(Settings.ThemeMode);
    }

    /// <summary>
    /// 恢复出厂状态：删掉 settings.json 与 history.json，
    /// 内存里的设置、历史、角色池、页面全部重建。
    /// </summary>
    public void ResetEverything()
    {
        try
        {
            if (File.Exists(Settings.SettingsPath)) File.Delete(Settings.SettingsPath);
            if (File.Exists(Settings.HistoryPath)) File.Delete(Settings.HistoryPath);
        }
        catch
        {
            // 文件被占用时也要继续把内存状态重置掉
        }

        Settings = new Core.AppSettings();
        Settings.Save();

        Services.NetworkTime.Enabled = Settings.TimeSyncEnabled;
        MainWindowInstance?.ApplyTheme(Settings.ThemeMode);

        ReloadStorage();
        MainWindowInstance?.ResetAllPages();
    }


    /// <summary>
    /// 默认名单：保持为空。
    /// 首次启动时由用户在「名单」页导入或粘贴自己班级的名字，
    /// 不预置任何示例数据，避免把别人的姓名带进安装包。
    /// </summary>
    public List<string> DefaultNames { get; } = [];

    public MainWindow? MainWindowInstance { get; private set; }

    /// <summary>当前 App 实例（WinUI 里 Application.Current 的强类型入口）。</summary>
    public static App Instance => (App)Current;

    public App()
    {
        InitializeComponent();
        UnhandledException += (_, e) =>
        {
            try
            {
                Directory.CreateDirectory(Core.AppSettings.SettingsDirectory);
                File.AppendAllText(Path.Combine(Core.AppSettings.SettingsDirectory, "crash.log"),
                    DateTime.Now.ToString("s") + " " + e.Exception + Environment.NewLine);
            }
            catch { }
            e.Handled = true;
        };
    }

    [System.Runtime.InteropServices.DllImport("shell32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
    private static extern int SetCurrentProcessExplicitAppUserModelID(string appId);

    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
        // 防多开：已经有实例在跑就把它叫到前台，然后自己退出
        if (!SingleInstance.TryAcquire())
        {
            SingleInstance.ActivateExistingWindow();
            Exit();
            return;
        }

        // 让任务栏把本程序当成独立应用（否则图标可能显示成通用 exe 图标或合并到别的应用）
        try
        {
            SetCurrentProcessExplicitAppUserModelID("WishLamp.Countdown.Wish2026");
        }
        catch
        {
            // 设置失败不影响使用
        }
        Settings = Core.AppSettings.Load();
        Services.NetworkTime.Enabled = Settings.TimeSyncEnabled;

        // 后台预热一言连接，避免第一次打开倒计时页等太久
        if (Settings.QuoteEnabled)
        {
            Services.OnlineContent.WarmUp();
        }

        ReloadStorage();

        _window = new MainWindow();
        MainWindowInstance = (MainWindow)_window;
        _window.Activate();

    }
}
