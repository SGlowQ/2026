using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using WishWinUI.Core;
using WishWinUI.Views;

namespace WishWinUI;

/// <summary>
/// 主窗口：左侧导航（倒计时 / 祈愿 / 历史记录 / 名单 / 关于），界面风格对齐 Windows 设置。
/// </summary>
public sealed partial class MainWindow : Window
{

    public MainWindow()
    {
        InitializeComponent();

        ExtendsContentIntoTitleBar = true;
        SetTitleBar(AppTitleBar);
        // 任务栏 / 标题栏图标：优先用 exe 里自带的图标资源（单文件发布也能用），
        // 取不到时再退回同目录的 Assets\AppIcon.ico
        var iconPath = Path.Combine(AppContext.BaseDirectory, "Assets", "AppIcon.ico");
        if (File.Exists(iconPath))
        {
            AppWindow.SetIcon(iconPath);
        }
        else
        {
            try
            {
                var exe = Environment.ProcessPath;
                if (!string.IsNullOrEmpty(exe)) AppWindow.SetIcon(exe);
            }
            catch
            {
                AppWindow.SetIcon("Assets/AppIcon.ico");
            }
        }
        // 节日皮肤：标题上加个小装饰（窗口标题和界面里的标题栏都要改）
        var festival = Services.FestivalSkin.Today(DateTime.Now);
        string windowTitle = string.IsNullOrEmpty(festival.Emoji)
            ? "祈愿与倒计时"
            : $"{festival.Emoji} 祈愿与倒计时";
        Title = windowTitle;
        AppTitleBar.Title = windowTitle;

        // 恢复上次的窗口尺寸和位置
        RestoreWindowPlacement();

        // 关闭时保存窗口位置
        AppWindow.Closing += (_, _) => SaveWindowPlacement();

        // 默认进倒计时页
        Navigate(typeof(CountdownPage));

        // 统一字体：标题栏等控件的字体写死在模板里，资源覆盖不到，加载后补一次。
        // 顺便在这里应用上次保存的主题——构造时 Content 还没准备好，必须等 Loaded。
        RootLayout.Loaded += (_, _) =>
        {
            Services.FontHelper.ApplyAll(RootLayout);
            ApplyTheme(HostApp.Settings.ThemeMode);
        };

        SetupShortcuts();
        Nav.SelectedItem = Nav.MenuItems[0];
    }

    /// <summary>
    /// 注册全局快捷键：
    /// 数字 1 单抽、数字 0 十连；Ctrl+1~6 切换页面。
    ///
    /// 用 KeyboardAccelerator 而不是给控件挂 KeyDown：
    /// KeyDown 只有在焦点落在那个控件上时才会触发，焦点进了输入框（名单页的文本框）
    /// 或下拉框后就收不到，快捷键时灵时不灵。加速器由框架统一处理，不受焦点影响。
    /// </summary>
    private void SetupShortcuts()
    {
        // 不显示「Ctrl+1」这类快捷键提示气泡（默认会弹在界面右下角）。
        // Hidden = 该加速器不显示提示，见 KeyboardAcceleratorPlacementMode 枚举。
        RootLayout.KeyboardAcceleratorPlacementMode =
            Microsoft.UI.Xaml.Input.KeyboardAcceleratorPlacementMode.Hidden;

        // 左侧导航顺序，对应 Ctrl+1~6
        string[] pageTags = ["countdown", "wish", "history", "stats", "roster", "about"];

        for (int i = 0; i < pageTags.Length; i++)
        {
            var tag = pageTags[i];
            var acc = new KeyboardAccelerator
            {
                Key = (Windows.System.VirtualKey)((int)Windows.System.VirtualKey.Number1 + i),
                Modifiers = Windows.System.VirtualKeyModifiers.Control,
            };
            acc.Invoked += (_, e) =>
            {
                e.Handled = true;
                NavigateByTag(tag);
            };
            RootLayout.KeyboardAccelerators.Add(acc);
        }

        // 抽卡：数字 1 单抽，数字 0 十连（不带修饰键）
        //
        // 注意不能再用 KeyboardAccelerator：它只响应带修饰键（Ctrl/Alt/Shift/Win）的组合，
        // 裸数字键不会触发。所以这两个走 KeyDown，并在 RootLayout 的 KeyDown 里统一处理。
        RootLayout.KeyDown += RootLayout_KeyDown;
        RootLayout.IsTabStop = true;
    }

    /// <summary>处理裸数字键抽卡（1 单抽、0 十连）。</summary>
    private void RootLayout_KeyDown(object sender, KeyRoutedEventArgs e)
    {
        // 带修饰键的一律交给 KeyboardAccelerator 处理，避免抢了 Ctrl+1~6 切页
        if (IsModifierDown(Windows.System.VirtualKey.Control) ||
            IsModifierDown(Windows.System.VirtualKey.Menu) ||
            IsModifierDown(Windows.System.VirtualKey.Shift) ||
            IsModifierDown(Windows.System.VirtualKey.LeftWindows) ||
            IsModifierDown(Windows.System.VirtualKey.RightWindows))
        {
            return;
        }

        // 焦点在输入框里时不抢数字（否则用户没法打字）
        var focused = Microsoft.UI.Xaml.Input.FocusManager.GetFocusedElement(RootLayout.XamlRoot);
        if (focused is TextBox or PasswordBox or RichEditBox or NumberBox)
        {
            return;
        }

        if (e.Key == Windows.System.VirtualKey.Number1)
        {
            e.Handled = true;
            TriggerDrawShortcut(1);
        }
        else if (e.Key == Windows.System.VirtualKey.Number0)
        {
            e.Handled = true;
            TriggerDrawShortcut(10);
        }
    }

    /// <summary>判断某个键当前是否按下。</summary>
    private static bool IsModifierDown(Windows.System.VirtualKey key) =>
        Microsoft.UI.Input.InputKeyboardSource
            .GetKeyStateForCurrentThread(key)
            .HasFlag(Windows.UI.Core.CoreVirtualKeyStates.Down);

    /// <summary>快捷键抽卡：先切到祈愿页，再触发抽卡（自动跳过结果卡片）。</summary>
    private void TriggerDrawShortcut(int count)
    {
        NavigateByTag("wish");
        if (_pageCache.TryGetValue(typeof(WishPage), out var page) && page is WishPage wish)
        {
            wish.TriggerDraw(count, autoContinue: true);
        }
    }

    public App HostApp => (App)Application.Current;

    public GachaEngine Engine => HostApp.Engine;

    /// <summary>切到指定页面（供其他页面调用）。</summary>
    public void NavigateTo(string tag)
    {
        foreach (var item in Nav.MenuItems.OfType<NavigationViewItem>())
        {
            if ((item.Tag as string) == tag)
            {
                Nav.SelectedItem = item;
                return;
            }
        }
    }

    private void Nav_SelectionChanged(NavigationView sender, NavigationViewSelectionChangedEventArgs args)
    {
        if (args.SelectedItem is not NavigationViewItem item) return;
        switch (item.Tag as string)
        {
            case "countdown": Navigate(typeof(CountdownPage)); break;
            case "wish": Navigate(typeof(WishPage)); break;
            case "history": Navigate(typeof(HistoryPage)); break;
            case "stats": Navigate(typeof(StatsPage)); break;
            case "roster": Navigate(typeof(RosterPage)); break;
            case "about": Navigate(typeof(AboutPage)); break;
        }
    }

    /// <summary>
    /// 页面实例缓存：每个页面只创建一次，切换选项卡时复用同一个对象。
    /// 这样倒计时页的定时器、网络时间、一言都不会因为切页而重置。
    /// </summary>
    private readonly Dictionary<Type, Page> _pageCache = new();

    private void Navigate(Type pageType)
    {
        if (!_pageCache.TryGetValue(pageType, out var page))
        {
            page = (Page)Activator.CreateInstance(pageType)!;
            _pageCache[pageType] = page;

            // 只在页面第一次创建时统一字体。
            // 每次切页都遍历整棵可视化树的话，名单页几千个名字会明显卡顿，
            // 而字体的设置是持久的，重复遍历没有任何意义。
            var target = page;
            DispatcherQueue.TryEnqueue(
                Microsoft.UI.Dispatching.DispatcherQueuePriority.Low,
                () => Services.FontHelper.ApplyAll(target));
        }
        ContentFrame.Content = page;
    }

    /// <summary>
    /// 清空数据后调用：丢掉所有页面实例，当前页按新数据重建。
    /// 页面是缓存的，不清掉的话统计、历史、祈愿页还显示旧内容。
    /// </summary>
    public void ResetAllPages()
    {
        _pageCache.Clear();

        // 排到下一个消息循环再重建：此刻可能还在某个按钮的点击处理里
        DispatcherQueue.TryEnqueue(() =>
        {
            if (Nav.SelectedItem is NavigationViewItem item && item.Tag is string tag)
            {
                NavigateByTag(tag);
            }
        });
    }

    /// <summary>
    /// 让倒计时页按当前联网设置重新拉一言、重算时间来源（关于页切换开关时调用）。
    /// </summary>
    public async void ReloadCountdownContent()
    {
        if (_pageCache.TryGetValue(typeof(CountdownPage), out var page)
            && page is CountdownPage countdown)
        {
            await countdown.ReloadQuoteAsync();
        }
    }

    /// <summary>只刷新时间来源显示（切换「网络时间」开关时调用）。</summary>
    public void RefreshTimeSource()
    {
        if (_pageCache.TryGetValue(typeof(CountdownPage), out var page)
            && page is CountdownPage countdown)
        {
            countdown.RefreshTimeSource();
        }
    }

    /// <summary>恢复上次关闭时的窗口尺寸与位置；没有记录就用默认值。</summary>
    private void RestoreWindowPlacement()
    {
        var s = App.Instance?.Settings;

        try
        {
            int w = s?.WindowWidth is > 400 ? (int)s.WindowWidth : 1280;
            int h = s?.WindowHeight is > 300 ? (int)s.WindowHeight : 860;

            // 先按保存的尺寸摆放；位置也有效时才恢复位置
            var pos = new Windows.Graphics.PointInt32(
                s?.WindowLeft is { } left ? (int)left : 100,
                s?.WindowTop is { } top ? (int)top : 60);

            bool hasPos = s?.WindowLeft != null && s?.WindowTop != null;

            if (hasPos && IsPositionOnScreen(pos.X, pos.Y, w, h))
            {
                AppWindow.MoveAndResize(new Windows.Graphics.RectInt32(pos.X, pos.Y, w, h));
            }
            else
            {
                AppWindow.Resize(new Windows.Graphics.SizeInt32(w, h));
            }

            if (s?.WindowMaximized == true)
            {
                (AppWindow.Presenter as OverlappedPresenter)?.Maximize();
            }
        }
        catch
        {
            // 恢复失败就用默认尺寸
            try { AppWindow.Resize(new Windows.Graphics.SizeInt32(1280, 860)); } catch { }
        }
    }

    /// <summary>位置是否还落在某个显示器上（防止拔掉副屏后窗口跑到屏幕外）。</summary>
    private static bool IsPositionOnScreen(int x, int y, int width, int height)
    {
        try
        {
            var display = Microsoft.UI.Windowing.DisplayArea.GetFromPoint(
                new Windows.Graphics.PointInt32(x + width / 2, y + height / 2),
                Microsoft.UI.Windowing.DisplayAreaFallback.Nearest);
            return display != null;
        }
        catch
        {
            return true;   // 判断不了就当有效
        }
    }

    /// <summary>关闭前保存窗口位置。</summary>
    private void SaveWindowPlacement()
    {
        try
        {
            var s = App.Instance?.Settings;
            if (s == null) return;

            var presenter = AppWindow.Presenter as OverlappedPresenter;
            bool maximized = presenter?.State == OverlappedPresenterState.Maximized;
            s.WindowMaximized = maximized;

            // 最大化时记录的是最大化后的尺寸，意义不大；只记录还原后的位置
            if (!maximized)
            {
                var pos = AppWindow.Position;
                var size = AppWindow.Size;
                s.WindowLeft = pos.X;
                s.WindowTop = pos.Y;
                s.WindowWidth = size.Width;
                s.WindowHeight = size.Height;
            }

            s.Save();
        }
        catch
        {
            // 保存失败不影响退出
        }
    }

    /// <summary>上次应用主题时的深/浅状态，用来判断这次是否真的变了。</summary>
    private bool? _lastLightState;

    /// <summary>应用主题：0 跟随系统 / 1 深色 / 2 浅色。</summary>
    public void ApplyTheme(int mode)
    {
        try
        {
            // 用 RootLayout 而不是 Window.Content：
            // 主题要作用在根 Grid 上才会传给里面所有页面
            RootLayout.RequestedTheme = mode switch
            {
                1 => ElementTheme.Dark,
                2 => ElementTheme.Light,
                _ => ElementTheme.Default,
            };

            bool light = RootLayout.ActualTheme == ElementTheme.Light;

            bool changed = _lastLightState != light;
            _lastLightState = light;
            Palette.IsLightTheme = light;

            // 只有深/浅真的变了才处理。
            // 两种颜色来源都需要重建页面才能刷新：
            //   1. XAML 里的 {ThemeResource}：ThemeDictionaries 挂在 Application.Resources 上，
            //      跟随的是系统主题，元素级 RequestedTheme 变了它不会重新解析；
            //   2. C# 里 new 出来的颜色（星级名、角色池卡片）本身就是固定值。
            // 所以统一清掉页面缓存，让页面按新主题重新生成。
            if (changed)
            {
                _pageCache.Clear();

                // 排到下一个消息循环再重建：此刻可能正处在「关于」页下拉框的
                // SelectionChanged 里，直接重建页面会打断事件处理。
                DispatcherQueue.TryEnqueue(() =>
                {
                    if (Nav.SelectedItem is NavigationViewItem item && item.Tag is string tag)
                    {
                        NavigateByTag(tag);
                    }
                });
            }
        }
        catch
        {
            // 主题切换失败不影响使用
        }
    }

    /// <summary>按标签名导航（对应 NavigationViewItem 的 Tag）。</summary>
    private void NavigateByTag(string tag)
    {
        Type pageType = tag switch
        {
            "countdown" => typeof(CountdownPage),
            "wish" => typeof(WishPage),
            "history" => typeof(HistoryPage),
            "stats" => typeof(StatsPage),
            "roster" => typeof(RosterPage),
            "about" => typeof(AboutPage),
            _ => typeof(CountdownPage),
        };
        Navigate(pageType);

        // 同步左侧导航的选中状态
        foreach (var item in Nav.MenuItems.OfType<NavigationViewItem>())
        {
            if (item.Tag as string == tag)
            {
                Nav.SelectedItem = item;
                break;
            }
        }
    }

    internal void ShowToast(string message, bool error = false)
    {
        ToastBar.Message = message;
        ToastBar.Severity = error ? InfoBarSeverity.Error : InfoBarSeverity.Success;
        ToastBar.IsOpen = true;
        var timer = DispatcherQueue.CreateTimer();
        timer.Interval = TimeSpan.FromSeconds(error ? 3.4 : 2.2);
        timer.IsRepeating = false;
        timer.Tick += (_, _) => ToastBar.IsOpen = false;
        timer.Start();
    }

}
