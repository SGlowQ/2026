using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using WishWinUI.Core;
using WishWinUI.Services;

namespace WishWinUI.Views;

/// <summary>祈愿页：UP 展示、祈愿按钮、保底进度、最近中奖。</summary>
public sealed partial class WishPage : Page
{
    private bool _isRolling;

    /// <summary>上次渲染时的数据指纹，用来跳过无意义的重新渲染。</summary>
    private string? _lastSignature;

    public WishPage()
    {
        InitializeComponent();
        Loaded += (_, _) =>
        {
            AdaptLayout();

            // 切回来时如果名单和抽卡记录都没变，就不重画（结果卡片、最近中奖都是现成的）
            var banner = Engine.Banner;
            var pity = Engine.Pity;
            var pool = Engine.Pool;
            var signature = $"{pool.Count}|{pool.FiveStarUP?.Name}|{pity.TotalDraws}|{banner.History.Count}";
            if (signature == _lastSignature) return;

            _lastSignature = signature;
            RefreshAll();
        };
        SizeChanged += (_, _) =>
        {
            AdaptLayout();
            RefreshUP();
        };
    }

    /// <summary>
    /// 窄窗口下把「祈愿按钮 + 结果卡片」从左右并排改成上下排列，
    /// 并把按钮宽度收窄，避免内容被裁。
    /// </summary>
    private void AdaptLayout()
    {
        if (LotteryRow is null) return;

        double width = XamlRoot?.Size.Width ?? 1280;
        bool narrow = width < 1000;

        if (narrow)
        {
            // 上下排列：按钮在上，结果卡片在下并撑满
            LotteryButton.Width = double.NaN;          // 由列宽决定
            LotteryButton.HorizontalAlignment = HorizontalAlignment.Stretch;
            LotteryButton.MinWidth = 0;
            Grid.SetRow(LotteryButton, 0);
            Grid.SetColumn(LotteryButton, 0);
            Grid.SetColumnSpan(LotteryButton, 2);

            Grid.SetRow(ResultCard, 1);
            Grid.SetColumn(ResultCard, 0);
            Grid.SetColumnSpan(ResultCard, 2);
        }
        else
        {
            LotteryButton.Width = 200;
            LotteryButton.HorizontalAlignment = HorizontalAlignment.Left;
            LotteryButton.MinWidth = 140;
            Grid.SetRow(LotteryButton, 0);
            Grid.SetColumn(LotteryButton, 0);
            Grid.SetColumnSpan(LotteryButton, 1);

            Grid.SetRow(ResultCard, 0);
            Grid.SetColumn(ResultCard, 1);
            Grid.SetColumnSpan(ResultCard, 1);
        }
    }

    private MainWindow Host => (MainWindow)App.Instance.MainWindowInstance!;

    private GachaEngine Engine => Host.Engine;

    private void RefreshAll()
    {
        RefreshUP();
        RefreshStatus();
        RefreshWinners();

        // 记下指纹，切回来时数据没变就不用重画
        var banner = Engine.Banner;
        var pity = Engine.Pity;
        var pool = Engine.Pool;
        _lastSignature = $"{pool.Count}|{pool.FiveStarUP?.Name}|{pity.TotalDraws}|{banner.History.Count}";
    }

    // ===================== 数据渲染 =====================

    private void RefreshUP()
    {
        var pool = Engine.Pool;
        FillUpGrid(UpFiveRow, "五星 UP", 0, pool.FiveStarUP is { } f ? [f] : [], 18, 220);
        FillUpGrid(UpFourRow, "四星 UP", 1, pool.FourStarUPs.ToList(), 16, 190);
    }

    /// <summary>
    /// 往一个 Grid 里填「标签 + 若干名字」，按可用宽度自动换行。
    /// 第一列固定放标签，后面的名字格子按宽度算每行能放几个。
    /// </summary>
    private void FillUpGrid(Grid grid, string label, int rarity, List<Character> items, double fontSize, double maxNameWidth)
    {
        grid.Children.Clear();
        grid.ColumnDefinitions.Clear();
        grid.RowDefinitions.Clear();

        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });                      // 标签列
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) }); // 名字列
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        var labelBlock = new TextBlock
        {
            Text = label,
            FontFamily = UiFactory.Font("UiBlackFont"),
            FontWeight = Microsoft.UI.Text.FontWeights.Black,
            FontSize = 15,
            Foreground = Palette.RarityBrush(rarity),
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 10, 0),
        };
        Grid.SetRow(labelBlock, 0);
        Grid.SetColumn(labelBlock, 0);
        grid.Children.Add(labelBlock);

        // 名字区（标签右边那格）：里面再按宽度分行
        var namesHost = new StackPanel { Orientation = Orientation.Vertical, Spacing = 4 };

        if (items.Count == 0)
        {
            namesHost.Children.Add(new TextBlock
            {
                Text = "名单为空，去「名单」页添加名字",
                FontSize = 14,
                Foreground = Palette.SecondaryTextBrush,
                VerticalAlignment = VerticalAlignment.Center,
            });
        }
        else
        {
            // 两个名字之间的竖线占宽（含左右边距）
            const double separatorWidth = 22;
            // 图标 + chip 内间距
            const double chipPadding = 26;

            // 先测量所有名字的真实宽度，才能准确分行
            var widths = new List<double>(items.Count);
            double totalWidth = 0;
            foreach (var character in items)
            {
                var measureText = new TextBlock
                {
                    Text = character.Name,
                    FontFamily = UiFactory.Font("UiRegularFont"),
                    FontSize = fontSize,
                    TextWrapping = TextWrapping.NoWrap,
                    MaxWidth = maxNameWidth,
                    TextTrimming = TextTrimming.CharacterEllipsis,
                };
                measureText.Measure(new Windows.Foundation.Size(double.PositiveInfinity, double.PositiveInfinity));
                double w = Math.Min(measureText.DesiredSize.Width, maxNameWidth) + chipPadding;
                widths.Add(w);
                totalWidth += w;
            }

            double available = (grid.ActualWidth > 0 ? grid.ActualWidth : 700) - 80;

            int index = 0;
            while (index < items.Count)
            {
                var line = new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    VerticalAlignment = VerticalAlignment.Center,
                };

                // 逐步往这一行里加，直到放不下为止
                double used = 0;
                int start = index;
                while (index < items.Count)
                {
                    double need = widths[index] + (index > start ? separatorWidth : 0);
                    if (index > start && used + need > available) break;

                    if (index > start)
                    {
                        line.Children.Add(new TextBlock
                        {
                            Text = "|",
                            FontSize = fontSize + 1,
                            Foreground = Palette.TertiaryTextBrush,
                            VerticalAlignment = VerticalAlignment.Center,
                            Margin = new Thickness(6, 0, 6, 0),
                        });
                    }

                    line.Children.Add(UiFactory.CharacterChip(
                        items[index], fontSize: fontSize, maxNameWidth: maxNameWidth));

                    used += need;
                    index++;
                }

                namesHost.Children.Add(line);
            }
        }

        Grid.SetRow(namesHost, 0);
        Grid.SetColumn(namesHost, 1);
        grid.Children.Add(namesHost);
    }

    private void RefreshStatus()
    {
        var banner = Engine.Banner;
        var pity = Engine.Pity;
        LotterySubText.Text = $"（累计 {pity.TotalDraws} 次）";

        int fiveTarget = Math.Min(pity.FiveStarPity, 90);
        int fourTarget = Math.Min(pity.FourStarPity, 10);

        // 先归零，下一帧再设成目标值，让 ProgressBar 播放从 0 增长到目标的动画
        FiveStarProgress.Value = 0;
        FourStarProgress.Value = 0;

        DispatcherQueue.TryEnqueue(() =>
        {
            FiveStarProgress.Value = fiveTarget;
            FourStarProgress.Value = fourTarget;
        });

        FivePityText.Text = $"{pity.FiveStarPity} / 90";
        FourPityText.Text = $"{pity.FourStarPity} / 10";

        var summary = $"捕获明光计数 {pity.CaptureLightCounter}/3";
        if (pity.IsGuaranteed5StarUP) summary += " · 五星必中 UP";
        if (pity.IsGuaranteed4StarUP) summary += " · 四星必中 UP";
        if (pity.IsCaptureLightGuaranteed) summary += " · 捕获明光已激活";
        PitySummary.Text = summary;
    }

    /// <summary>最近中奖最多显示几条。</summary>
    private const int RecentWinnerCount = 10;

    private double _lastWinnersWidth;

    private void LastWinnersPanel_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        // 宽度变化超过阈值才重排，避免抖动
        if (Math.Abs(e.NewSize.Width - _lastWinnersWidth) < 20) return;
        _lastWinnersWidth = e.NewSize.Width;
        RefreshWinners();
    }

    private void RefreshWinners()
    {
        LastWinnersPanel.Children.Clear();
        LastWinnersPanel.ColumnDefinitions.Clear();
        LastWinnersPanel.RowDefinitions.Clear();

        var recent = Engine.Banner.History.Take(RecentWinnerCount).ToList();
        if (recent.Count == 0)
        {
            var empty = new TextBlock
            {
                Text = "还没有抽卡记录，点上面的「祈愿」开始吧。",
                FontFamily = UiFactory.Font("UiRegularFont"),
                FontSize = 13,
                Foreground = Palette.SecondaryTextBrush,
            };
            Grid.SetRow(empty, 0);
            Grid.SetColumn(empty, 0);
            LastWinnersPanel.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            LastWinnersPanel.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            LastWinnersPanel.Children.Add(empty);
            return;
        }

        // 按实际可用宽度算每行能放几个，放满自动换行
        double available = LastWinnersPanel.ActualWidth > 0 ? LastWinnersPanel.ActualWidth : 900;
        const double cellWidth = 150;
        int columns = Math.Max(1, (int)(available / cellWidth));

        for (int c = 0; c < columns; c++)
        {
            LastWinnersPanel.ColumnDefinitions.Add(
                new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        }

        int index = 0;
        foreach (var record in recent)
        {
            int row = index / columns;
            int col = index % columns;
            if (LastWinnersPanel.RowDefinitions.Count <= row)
            {
                LastWinnersPanel.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            }

            var chip = new Border
            {
                Background = (Brush)Application.Current.Resources["SubtleFillColorSecondaryBrush"],
                CornerRadius = new CornerRadius(6),
                Padding = new Thickness(10, 4, 10, 4),
                HorizontalAlignment = HorizontalAlignment.Stretch,
                Child = new TextBlock
                {
                    Text = $"{record.Name} {record.RarityLabel}",
                    FontFamily = UiFactory.Font("UiRegularFont"),
                    FontSize = 13,
                    TextWrapping = TextWrapping.NoWrap,
                    TextTrimming = TextTrimming.CharacterEllipsis,
                    Foreground = Palette.RarityDimBrush(record.Rarity),
                },
            };
            Grid.SetRow(chip, row);
            Grid.SetColumn(chip, col);
            // 名字可能被截断，悬停看全名
            ToolTipService.SetToolTip(chip, new ToolTip
            {
                Content = $"{record.Name} {record.RarityLabel}",
                Placement = Microsoft.UI.Xaml.Controls.Primitives.PlacementMode.Top,
            });
            LastWinnersPanel.Children.Add(chip);
            index++;
        }
    }

    // ===================== 祈愿交互 =====================

    /// <summary>单抽入口：点「祈愿」按钮抽一次。</summary>
    private void LotteryButton_Click(object sender, RoutedEventArgs e) => TriggerDraw(1);

    /// <summary>十连入口：点「十连」按钮抽十次。</summary>
    private void TenPullButton_Click(object sender, RoutedEventArgs e) => TriggerDraw(10);

    /// <summary>抽卡（按钮调用）。count：1 单抽，10 十连。</summary>
    public void TriggerDraw(int count) => TriggerDraw(count, autoContinue: false);

    /// <summary>
    /// 抽卡。count：1 单抽，10 十连。
    /// autoContinue：抽完是否自动关掉结果卡片（键盘快捷键用，省得每次都要点「继续」）。
    /// </summary>
    public void TriggerDraw(int count, bool autoContinue)
    {
        if (_isRolling) return;

        // 名单为空时不能抽，引导用户先去导入名字
        if (Engine.Pool.Count == 0)
        {
            Host.ShowToast("还没有名单，先去「名单」页添加名字吧", error: true);
            Host.NavigateTo("roster");
            return;
        }

        _isRolling = true;
        var results = new List<DrawResult>(count);
        for (int i = 0; i < count; i++) results.Add(Engine.DrawOne());
        RefreshStatus();

        if (count == 1)
        {
            _inTenPull = false;
            _tenPullResults = null;
            _lastContinueClick = DateTime.MinValue;
            ShowResultCard(results[0], isTenPull: false, index: 0, total: 1);

            if (autoContinue) ScheduleAutoContinue();
            return;
        }

        LotterySubText.Text = "十连中…";
        _inTenPull = true;
        _tenPullResults = results;
        _lastContinueClick = DateTime.MinValue;
        _autoContinueTenPull = autoContinue;
        if (autoContinue)
        {
            // 键盘抽卡：直接出最终结果，不逐张播放
            ShowTenPullSummary(results);
        }
        else
        {
            ShowTenPullSequence(results, 0);   // 鼠标点击：保持逐张播放
        }
    }

    /// <summary>这次十连是否自动跳过（键盘抽卡时开启）。</summary>
    private bool _autoContinueTenPull;

    /// <summary>延迟自动继续用的计时器。</summary>
    private Microsoft.UI.Dispatching.DispatcherQueueTimer? _autoContinueTimer;

    /// <summary>延迟一小会儿再自动点「继续」，让用户能看清结果。</summary>
   private void ScheduleAutoContinue(int delayMs = 1200)
{
    _autoContinueTimer ??= DispatcherQueue.CreateTimer();
    _autoContinueTimer.Stop();

    // 先取消旧订阅再重新订阅，避免重复调用时累加多个 Tick（会让十连一次跳好几张）
    _autoContinueTimer.Tick -= OnAutoContinueTick;
    _autoContinueTimer.Tick += OnAutoContinueTick;

    _autoContinueTimer.Interval = TimeSpan.FromMilliseconds(delayMs);
    _autoContinueTimer.IsRepeating = false;
    _autoContinueTimer.Start();
}

private void OnAutoContinueTick(object? sender, object e)
{
    _autoContinueTimer?.Stop();
    ContinueWithoutDoubleClickCheck();
}

    /// <summary>自动继续：跳过连点判定，直接执行当前卡片的「继续」动作。</summary>
    private void ContinueWithoutDoubleClickCheck()
    {
        var action = _resultOnContinue;
        _resultOnContinue = null;
        _lastContinueClick = DateTime.MinValue;
        action?.Invoke();
    }

    private void ShowTenPullSequence(List<DrawResult> results, int index)
    {
        // 十连只在最后一张播报：语音媒体播放器是单例，逐张播会互相打断，
        // 十条里实际只听得清最后一句，还容易把前面的字吞掉。
        ShowResultCard(results[index], isTenPull: true, index: index, total: results.Count,
            speak: index == results.Count - 1,
            onContinue: () =>
            {
                if (index < results.Count - 1)
                {
                    ShowTenPullSequence(results, index + 1);
                    return;
                }
                _isRolling = false;
                _inTenPull = false;
                _tenPullResults = null;
                ResultCard.Visibility = Visibility.Collapsed;
                RefreshAll();
                Host.ShowToast($"十连完成：{results.Count(r => r.RarityIndex == 0)} 个五星 · {results.Count(r => r.RarityIndex == 1)} 个四星");
            });

        // 键盘抽卡时，十连逐张自动跳过，不用手点
        if (_autoContinueTenPull)
        {
            ScheduleAutoContinue();
        }
    }

    /// <summary>
    /// 把抽卡结果画到祈愿按钮右边的小卡片里（不再全屏弹层）。
    /// </summary>
    private void ShowResultCard(DrawResult result, bool isTenPull, int index, int total, Action? onContinue = null, bool speak = true)
    {
        var character = result.Winner;

        var (rarityText, rarityColor) = result.RarityIndex switch
        {
            0 => ("五星", Palette.RarityBrush(0)),
            1 => ("四星", Palette.RarityBrush(1)),
            _ => ("三星", Palette.RarityBrush(2)),
        };

        ResultCard.BorderBrush = rarityColor;
        ResultCard.BorderThickness = new Thickness(2);

        // 捕获明光标记
        ResultCaptureBadge.Visibility = result.TriggeredCaptureLight ? Visibility.Visible : Visibility.Collapsed;

        // 内容：元素图标 + 名字 + 星级 + UP 标记
        ResultNamePanel.Children.Clear();
        ResultNamePanel.ColumnDefinitions.Clear();
        ResultNamePanel.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });   // 图标
        ResultNamePanel.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) }); // 名字
        ResultNamePanel.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });   // 星级

        var iconBlock = new TextBlock
        {
            Text = character.Element.Glyph.ToString(),
            FontFamily = (Microsoft.UI.Xaml.Media.FontFamily)Application.Current.Resources["SymbolFont"],
            FontSize = 20,
            Foreground = ColorHelper.Brush(character.Element.Color),
            VerticalAlignment = VerticalAlignment.Center,
        };
        Grid.SetColumn(iconBlock, 0);
        ResultNamePanel.Children.Add(iconBlock);

        var nameBlock = new TextBlock
        {
            Text = character.Name,
            FontFamily = (Microsoft.UI.Xaml.Media.FontFamily)Application.Current.Resources["UiBlackFont"],
            FontSize = 22,
            FontWeight = Microsoft.UI.Text.FontWeights.Black,
            Foreground = rarityColor,
            VerticalAlignment = VerticalAlignment.Center,
            // 名字太长时收尾省略，悬停看全名
            TextWrapping = TextWrapping.NoWrap,
            TextTrimming = TextTrimming.CharacterEllipsis,
            MaxLines = 1,
            MinWidth = 1,
        };
        ToolTipService.SetToolTip(nameBlock, character.Name);
        Grid.SetColumn(nameBlock, 1);
        ResultNamePanel.Children.Add(nameBlock);

        var rarityBlock = new TextBlock
        {
            Text = rarityText,
            FontFamily = (Microsoft.UI.Xaml.Media.FontFamily)Application.Current.Resources["UiRegularFont"],
            FontSize = 13,
            Foreground = Palette.SecondaryTextBrush,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(4, 0, 0, 0),
        };
        Grid.SetColumn(rarityBlock, 2);
        ResultNamePanel.Children.Add(rarityBlock);

        if (result.IsUP)
        {
            // 第四列：UP 徽章
            ResultNamePanel.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var upBadge = new Border
            {
                Background = character.Rarity == 0 ? ColorHelper.Brush("#FFD700") : ColorHelper.Brush("#9B6DE8"),
                CornerRadius = new CornerRadius(4),
                Padding = new Thickness(6, 1, 6, 1),
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(2, 0, 0, 0),
                Child = new TextBlock
                {
                    Text = "UP",
                    FontSize = 11,
                    FontWeight = Microsoft.UI.Text.FontWeights.Black,
                    Foreground = new SolidColorBrush(Microsoft.UI.Colors.Black),
                },
            };
            Grid.SetColumn(upBadge, 3);
            ResultNamePanel.Children.Add(upBadge);
        }

        // 继续按钮文案
        ResultContinueButton.Content = isTenPull ? $"继续（{index + 1}/{total}）" : "继续";
        _resultOnContinue = onContinue ?? (() =>
        {
            _isRolling = false;
            ResultCard.Visibility = Visibility.Collapsed;
            RefreshAll();
        });

        ResultCard.Visibility = Visibility.Visible;

        // 正常展示结果：显示名字，藏掉「已跳过」
        ResultNamePanel.Visibility = Visibility.Visible;
        ResultSkippedText.Visibility = Visibility.Collapsed;

        ResultCard.FadeIn();

        // 语音播报（可在「关于」页开关）
        if (speak && WishWinUI.App.Instance.Settings.VoiceEnabled)
        {
            Services.VoiceService.Speak(
                Services.VoiceService.BuildDrawText(character.Name, result.RarityIndex, result.IsUP));
        }
    }

    private Action? _resultOnContinue;

    /// <summary>上次点「继续」的时刻，用来识别 0.5 秒内的连点。</summary>
    private DateTime _lastContinueClick;

    /// <summary>是不是正在十连展示中（决定要不要启用连点跳过）。</summary>
    private bool _inTenPull;

    /// <summary>当前十连的全部结果，连点跳过时要一次性展示剩下所有。</summary>
    private List<DrawResult>? _tenPullResults;

    private void ResultContinueButton_Click(object sender, RoutedEventArgs e)
    {
        // 用户手动点了，取消掉待执行的自动继续，避免重复触发
        _autoContinueTimer?.Stop();

        var now = DateTime.Now;
        bool doubleClick = (now - _lastContinueClick).TotalMilliseconds < 500;
        _lastContinueClick = now;

        // 十连过程中 0.5 秒内连点两次：直接跳到最后一个结果
        if (_inTenPull && doubleClick && _tenPullResults is { Count: > 0 } all)
        {
            _inTenPull = false;
            _tenPullResults = null;
            _lastContinueClick = DateTime.MinValue;

            // 一口气把剩下的都放出来，最后落在一张汇总卡上
            ShowTenPullSummary(all);
            return;
        }

        var action = _resultOnContinue;
        _resultOnContinue = null;
        action?.Invoke();
    }

    /// <summary>连点跳过：直接把十连的剩余结果全部展开，不再逐张点。</summary>
    private void ShowTenPullSummary(List<DrawResult> results)
    {
        _isRolling = false;

        // 恢复副标题为累计次数（十连中会被改成「十连中…」）
        LotterySubText.Text = $"（累计 {Engine.Pity.TotalDraws} 次）";

        // 用最后一个结果确定卡片边框颜色，但卡片上不显示名字，只显示「已跳过」
        ShowResultCard(results[^1], isTenPull: false, index: results.Count - 1, total: results.Count, speak: false,
            onContinue: () =>
            {
                ResultCard.Visibility = Visibility.Collapsed;
                RefreshAll();
            });

        // 跳过时隐藏名字，改成「已跳过」
        ResultNamePanel.Visibility = Visibility.Collapsed;
        ResultSkippedText.Visibility = Visibility.Visible;

        ResultContinueButton.Content = "知道了";

        // 和十连正常走完时一样的横幅
        int five = results.Count(r => r.RarityIndex == 0);
        int four = results.Count(r => r.RarityIndex == 1);
        Host.ShowToast($"十连完成：{five} 个五星 · {four} 个四星");
    }

    // ===================== 顶部按钮 =====================

    private void WhoIsUp_Click(object sender, RoutedEventArgs e) => Host.NavigateTo("roster");

    private async void OpenHelp_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new ContentDialog
        {
            Title = "祈愿规则",
            XamlRoot = XamlRoot,
            CloseButtonText = "知道了",
            DefaultButton = ContentDialogButton.Close,
            Content = new ScrollViewer
            {
                MaxHeight = 440,
                Content = new TextBlock
                {
                    TextWrapping = TextWrapping.Wrap,
                    LineHeight = 24,
                    Text = "【一、星级与概率】\n"
                         + "五星基础概率 0.600%，综合概率（含保底）1.600%；\n"
                         + "四星基础概率 5.100%，综合概率（含保底）13.000%；\n"
                         + "三星基础概率 94.300%。\n\n"
                         + "【二、五星保底】\n"
                         + "前 73 抽固定 0.600%；第 74 抽起每抽 +6%，即 74 抽 6.600%、75 抽 12.600%……"
                         + "最多 90 次祈愿必定能通过保底获取 5 星。抽到五星后计数归零。\n\n"
                         + "【三、四星保底】\n"
                         + "连续 9 抽没有四星时，第 10 抽必定出四星或以上。"
                         + "通过保底获取 4 星的概率为 99.400%，获取 5 星的概率为 0.600%。"
                         + "出五星会同时把五星和四星保底计数一起归零。\n\n"
                         + "【四、角色池】\n"
                         + "名单按 五星 : 四星 : 三星 ≈ 1 : 1 : 1 三等分，"
                         + "五星至少 1 人、四星至少 3 人。名单至少需要 10 个名字。\n"
                         + "改名单会重新分配星级并重抽 UP，并自动进入下一期。\n\n"
                         + "【五、UP 与大小保底】\n"
                         + "每次洗牌随机抽 1 名五星 UP、最多 3 名四星 UP。\n"
                         + "当祈愿获取到 5 星或 4 星时，有 50.000% 的基础概率为本期 UP；"
                         + "如果本次获取的非本期 UP，下次获取该星级必定为本期 UP。\n"
                         + "当祈愿获取到 4 星 UP 时，每个本期 4 星 UP 角色的获取概率均等。\n\n"
                         + "【六、捕获明光】\n"
                         + "「捕获明光」只在小保底（非大保底）状态下生效，大保底不受影响。\n"
                         + "小保底出五星时：50% 直接是本期 UP；剩下 50% 本来会歪，"
                         + "但其中有 10% 的几率被捕获明光抢救成本期 UP。\n"
                         + "所以小保底阶段的 UP 综合概率 = 50% + 50% × 10% = 55.000%。\n"
                         + "若连续三次在第二次获取 5 星时才知道本期 UP，下次获取 5 星时必定触发明光。\n\n"
                         + "【七、卡池周期】\n"
                         + "卡池每 21 天自动更换一期；抽卡记录按期存放，保底进度永久累计、不会清零。"
                         + "「历史记录」页可以切换查看任意一期，也可以导出某一期或全部。\n\n"
                         + "【八、十连】\n"
                         + "点「祈愿」抽一次，点「十连」连抽十次。"
                         + "十连里的每一抽都各自独立判定，保底计数逐抽累加。",
                },
            },
        };
        await dialog.ShowAsync();
    }

    }
