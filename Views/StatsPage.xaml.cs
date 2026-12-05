using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using WishWinUI.Core;
using WishWinUI.Services;

namespace WishWinUI.Views;

/// <summary>抽卡统计页：基于全部历史记录计算出货率、保底、UP、捕获明光、分布等。</summary>
public sealed partial class StatsPage : Page
{
    /// <summary>
    /// 上次统计时的数据指纹（总抽数 + 期数）。
    /// 切回统计页时如果数据没变，就直接复用上次的结果，不重算也不重绘，
    /// 避免每次切页都卡一下。
    /// </summary>
    private string? _lastSignature;

    public StatsPage()
    {
        InitializeComponent();
        Loaded += (_, _) =>
        {
            var store = App.Instance.Store;

            int total = 0;
            foreach (var key in store.BannerIndexes)
            {
                total += store.Peek(key)?.History.Count ?? 0;
            }

            var signature = $"{store.BannerIndexes.Count}|{total}";
            if (signature == _lastSignature) return;   // 数据没变，跳过重算

            _lastSignature = signature;
            Refresh();
        };
    }

    private void Refresh()
    {
        var store = App.Instance.Store;

        // 汇总所有期的历史
        var all = new List<(int BannerIndex, HistoryRecord Record)>();
        var banners = store.BannerIndexes;
        foreach (var key in banners)
        {
            var banner = store.Peek(key);
            if (banner == null) continue;
            foreach (var record in banner.History)
            {
                all.Add((key, record));
            }
        }

        if (all.Count == 0)
        {
            ClearAll();
            return;
        }

        int total = all.Count;
        int fiveCount = all.Count(x => x.Record.Rarity == 0);
        int fourCount = all.Count(x => x.Record.Rarity == 1);
        int threeCount = all.Count(x => x.Record.Rarity == 2);

        // 按时间正序排列（历史里是最新在前）。
        // 注意：同一秒内可能有多条记录（连点十连、狂按数字键），
        // 只按 Date+Time 排序会把这些记录保持「新→旧」的原始顺序，
        // 等于把这一秒里的抽卡顺序整个翻过来，抽数间隔就全乱了。
        // 这里带上原始下标，同一秒内按「下标越大越早」翻回真实先后。
        var ordered = all
            .Select((x, i) => (x.BannerIndex, x.Record, Index: i))
            .OrderBy(x => x.Record.Date)
            .ThenBy(x => x.Record.Time)
            .ThenByDescending(x => x.Index)
            .Select(x => (x.BannerIndex, x.Record))
            .ToList();

        // ---------------- 总览 ----------------
        var days = all
            .Select(x => x.Record.Date)
            .Where(d => !string.IsNullOrWhiteSpace(d))
            .Distinct()
            .Count();

        CaptionText.Text = $"统计全部历史记录，共 {banners.Count} 期 {total} 抽";
        TotalDraws.Text = total.ToString();
        TotalBanners.Text = banners.Count.ToString();
        AvgPerBanner.Text = Math.Round(total / (double)banners.Count).ToString();
        DrawDays.Text = days.ToString();

        // ---------------- 点名公平 ----------------
        RefreshFairness(store);

        // ---------------- 抽卡数据 ----------------
        StatsInsights.Refresh(FiveTimelineList, DistList, HeatMapGrid, BannerList, store, ordered);

        // ---------------- 五星抽数间隔 ----------------
        var fiveGaps = new List<int>();
        int pity = 0;
        foreach (var (_, record) in ordered)
        {
            pity++;
            if (record.Rarity == 0)
            {
                fiveGaps.Add(pity);
                pity = 0;
            }
        }
        int unfinishedPity = pity;   // 当前进度（还没出五星）

        AvgFivePity.Text = fiveGaps.Count > 0 ? $"{fiveGaps.Average():0.0}" : "—";
        BestFivePity.Text = fiveGaps.Count > 0 ? fiveGaps.Min().ToString() : "—";
        WorstFivePity.Text = fiveGaps.Count > 0 ? fiveGaps.Max().ToString() : "—";

        // ---------------- 四星抽数间隔 ----------------
        var fourGaps = new List<int>();
        int fourPity = 0;
        foreach (var (_, record) in ordered)
        {
            fourPity++;
            if (record.Rarity <= 1)
            {
                fourGaps.Add(fourPity);
                fourPity = 0;
            }
        }
        AvgFourPity.Text = fourGaps.Count > 0 ? $"{fourGaps.Average():0.0}" : "—";

        FiveStarCount.Text = fiveCount.ToString();
        FourStarCount.Text = fourCount.ToString();

        // ---------------- 保底进度 ----------------
        var pityState = store.Pity;
        BufferFive.Text = $"{pityState.FiveStarPity} / 90";
        BufferFour.Text = $"{pityState.FourStarPity} / 10";

        // ---------------- 抽得最多的一期 ----------------
        var busiest = banners
            .Select(k => (Key: k, Count: store.Peek(k)?.History.Count ?? 0))
            .OrderByDescending(x => x.Count)
            .FirstOrDefault();
            BusiestBanner.Text = busiest.Count > 0
                ? HistoryStore.BannerLabel(busiest.Key)
                : "—";

        // ---------------- UP 与捕获明光 ----------------
        var fiveRecords = all.Where(x => x.Record.Rarity == 0).ToList();
        int fiveUp = fiveRecords.Count(x => x.Record.IsUP);
        int fiveNonUp = fiveRecords.Count - fiveUp;

        UpRate.Text = fiveRecords.Count > 0
            ? $"{fiveUp * 100.0 / fiveRecords.Count:0.0}%"
            : "—";
        UpCount.Text = fiveRecords.Count > 0
            ? $"{fiveUp} / {fiveNonUp}"
            : "—";

        var fourRecords = all.Where(x => x.Record.Rarity == 1).ToList();
        int fourUp = fourRecords.Count(x => x.Record.IsUP);
        FourUpRate.Text = fourRecords.Count > 0
            ? $"{fourUp * 100.0 / fourRecords.Count:0.0}%"
            : "—";

        int captureCount = all.Count(x => x.Record.TriggeredCaptureLight);
        CaptureLightCount.Text = captureCount.ToString();
        CaptureLightRate.Text = fiveRecords.Count > 0
            ? $"{captureCount * 100.0 / fiveRecords.Count:0.0}%"
            : "—";

        // 吃满 90 抽硬保底出货的次数
        int pityTrigger = fiveGaps.Count(g => g >= 90);
        PityTriggerCount.Text = $"{pityTrigger} 次";
    }

    /// <summary>
    /// 点名公平：覆盖率 + 次数极差 + 最久没被点到的 Top 8。
    /// 只统计当前名单里的人，抽卡记录里已移除的名字不算。
    /// </summary>
    private void RefreshFairness(HistoryStore store)
    {
        var names = App.Instance.Settings.ActiveNames
            .Select(n => (n ?? "").Trim())
            .Where(n => n.Length > 0)
            .Distinct()
            .ToList();

        var stats = store.NameStatistics();

        int totalNames = names.Count;
        int picked = names.Count(n => stats.ContainsKey(n));
        int unpicked = totalNames - picked;

        PickedCount.Text = picked.ToString();
        UnpickedCount.Text = unpicked.ToString();

        double coverage = totalNames == 0 ? 0 : picked * 100.0 / totalNames;
        CoveragePercent.Text = totalNames == 0 ? "—" : $"{coverage:0.0}%";
        CoverageBar.Value = coverage;



    }
    /// <summary>把当前统计拼成一段文字，复制到剪贴板（可直接发群里）。</summary>
    private void ExportReport_Click(object sender, RoutedEventArgs e)
    {
        var store = App.Instance.Store;

        int total = 0;
        foreach (var key in store.BannerIndexes)
        {
            total += store.Peek(key)?.History.Count ?? 0;
        }

        if (total == 0)
        {
            App.Instance.MainWindowInstance?.ShowToast("还没有抽卡记录，先抽几次吧", error: true);
            return;
        }

        var sb = new System.Text.StringBuilder();
        sb.AppendLine("【祈愿与倒计时 · 抽卡战报】");
        sb.AppendLine(CaptionText.Text);
        sb.AppendLine();
        sb.AppendLine($"总抽数：{TotalDraws.Text}    覆盖期数：{TotalBanners.Text}");
        sb.AppendLine($"已被点到：{PickedCount.Text}    还没点到：{UnpickedCount.Text}    覆盖率：{CoveragePercent.Text}");
        sb.AppendLine();
        sb.AppendLine("【出货】");
        sb.AppendLine($"平均出五星：{AvgFivePity.Text} 抽    最快：{BestFivePity.Text}    最慢：{WorstFivePity.Text}");
        sb.AppendLine($"平均出四星：{AvgFourPity.Text} 抽    五星 {FiveStarCount.Text} 个    四星 {FourStarCount.Text} 个");
        sb.AppendLine($"五星 UP 命中率：{UpRate.Text}    捕获明光：{CaptureLightCount.Text} 次");


        var package = new Windows.ApplicationModel.DataTransfer.DataPackage();
        package.SetText(sb.ToString());
        Windows.ApplicationModel.DataTransfer.Clipboard.SetContent(package);

        App.Instance.MainWindowInstance?.ShowToast("战报已复制到剪贴板");
    }
    /// <summary>没有记录时把界面清空。</summary>
    private void ClearAll()
    {
        CaptionText.Text = "还没有任何抽卡记录，先去「祈愿」页抽几次吧";
        TotalDraws.Text = "0";
        TotalBanners.Text = "0";
        AvgPerBanner.Text = "0";
        DrawDays.Text = "0";

        StatsInsights.Clear(FiveTimelineList, DistList, HeatMapGrid, BannerList);
        PickedCount.Text = "0";
        UnpickedCount.Text = "0";
        CoveragePercent.Text = "—";
        CoverageBar.Value = 0;

        AvgFivePity.Text = "—";
        BestFivePity.Text = "—";
        WorstFivePity.Text = "—";
        AvgFourPity.Text = "—";
        FiveStarCount.Text = "0";
        FourStarCount.Text = "0";
        BufferFive.Text = "—";
        BufferFour.Text = "—";
        BusiestBanner.Text = "—";

        UpRate.Text = "—";
        UpCount.Text = "—";
        FourUpRate.Text = "—";
        CaptureLightCount.Text = "0";
        CaptureLightRate.Text = "—";
        PityTriggerCount.Text = "—";
    }
}
