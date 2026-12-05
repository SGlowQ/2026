using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using WishWinUI.Core;

namespace WishWinUI.Views;

/// <summary>
/// 统计页的「抽卡数据」区：五星出货记录、抽数分布、欧非鉴定、抽卡玄学。
/// 拆成独立文件，StatsPage 主体保持精简。
/// </summary>
internal static class StatsInsights
{
    /// <summary>一次出五星的记录。</summary>
    private readonly record struct FiveEvent(int Gap, HistoryRecord Record);

    /// <summary>把四条统计全部刷新一遍。</summary>
    public static void Refresh(
        StackPanel timelineList,
        StackPanel distList,
        Grid heatMap,
        StackPanel bannerList,
        HistoryStore store,
        IReadOnlyList<(int BannerIndex, HistoryRecord Record)> ordered)
    {
        var fiveEvents = CollectFiveEvents(ordered);

        FillTimeline(timelineList, fiveEvents);
        FillDistribution(distList, fiveEvents);
        FillHeatMap(heatMap, ordered);
        FillBanners(bannerList, store);
    }

    /// <summary>统计页被清空时一并清掉。</summary>
    public static void Clear(
        StackPanel timelineList,
        StackPanel distList,
        Grid heatMap,
        StackPanel bannerList)
    {
        timelineList.Children.Clear();
        distList.Children.Clear();
        heatMap.Children.Clear();
        bannerList.Children.Clear();
    }

    private static List<FiveEvent> CollectFiveEvents(
        IReadOnlyList<(int BannerIndex, HistoryRecord Record)> ordered)
    {
        var list = new List<FiveEvent>();
        int pity = 0;
        foreach (var (_, record) in ordered)
        {
            pity++;
            if (record.Rarity == 0)
            {
                list.Add(new FiveEvent(pity, record));
                pity = 0;
            }
        }
        return list;
    }

    // ---------------- 五星出货记录 ----------------

    private static void FillTimeline(StackPanel list, List<FiveEvent> events)
    {
        list.Children.Clear();

        if (events.Count == 0)
        {
            list.Children.Add(Hint("还没有出过五星"));
            return;
        }

        foreach (var item in events.TakeLast(10).Reverse())
        {
            var row = new Grid { Height = 26 };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var gap = new TextBlock
            {
                Text = $"第 {item.Gap} 抽",
                FontSize = 13,
                Width = 76,
                VerticalAlignment = VerticalAlignment.Center,
                Foreground = Palette.RarityBrush(0),
            };
            Grid.SetColumn(gap, 0);
            row.Children.Add(gap);

            var tag = new TextBlock
            {
                Text = BuildTag(item.Record),
                FontSize = 12,
                VerticalAlignment = VerticalAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Left,
                Foreground = Palette.SecondaryTextBrush,
            };
            Grid.SetColumn(tag, 1);
            row.Children.Add(tag);

            var when = new TextBlock
            {
                Text = $"{item.Record.Date} {item.Record.Time}",
                FontSize = 12,
                VerticalAlignment = VerticalAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Right,
                Foreground = Palette.SecondaryTextBrush,
            };
            Grid.SetColumn(when, 2);
            row.Children.Add(when);

            list.Children.Add(row);
        }
    }

    private static string BuildTag(HistoryRecord record)
    {
        if (record.TriggeredCaptureLight) return "捕获明光";
        return record.IsUP ? "本期 UP" : "非 UP";
    }

    // ---------------- 抽数分布 ----------------

    private static void FillDistribution(StackPanel list, List<FiveEvent> events)
    {
        list.Children.Clear();

        if (events.Count == 0)
        {
            list.Children.Add(Hint("还没有出过五星"));
            return;
        }

        var buckets = new (string Label, int From, int To, int Count)[9];
        for (int i = 0; i < 8; i++)
        {
            int from = 1 + i * 10;
            int to = from + 9;
            buckets[i] = ($"{from}–{to}", from, to, 0);
        }
        buckets[8] = ("81–90", 81, 90, 0);

        foreach (var e in events)
        {
            for (int i = 0; i < buckets.Length; i++)
            {
                if (e.Gap >= buckets[i].From && e.Gap <= buckets[i].To)
                {
                    buckets[i].Count++;
                    break;
                }
            }
        }

        int max = Math.Max(1, buckets.Max(b => b.Count));

        foreach (var b in buckets)
        {
            if (b.Count == 0) continue;

            var row = new Grid { ColumnSpacing = 10 };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(64) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(56) });

            var label = new TextBlock
            {
                Text = b.Label,
                FontSize = 12,
                VerticalAlignment = VerticalAlignment.Center,
                Foreground = Palette.SecondaryTextBrush,
            };
            Grid.SetColumn(label, 0);
            row.Children.Add(label);

            var bar = new ProgressBar
            {
                Maximum = max,
                Value = b.Count,
                Height = 6,
                VerticalAlignment = VerticalAlignment.Center,
            };
            Grid.SetColumn(bar, 1);
            row.Children.Add(bar);

            var count = new TextBlock
            {
                Text = $"{b.Count} 次",
                FontSize = 12,
                VerticalAlignment = VerticalAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Right,
                Foreground = Palette.SecondaryTextBrush,
            };
            Grid.SetColumn(count, 2);
            row.Children.Add(count);

            list.Children.Add(row);
        }
    }

    // ---------------- 抽卡活跃度热力图 ----------------

    private static void FillHeatMap(Grid grid, IReadOnlyList<(int BannerIndex, HistoryRecord Record)> ordered)
    {
        grid.Children.Clear();
        grid.ColumnDefinitions.Clear();
        grid.RowDefinitions.Clear();

        // 按天汇总
        var perDay = new Dictionary<DateTime, int>();
        foreach (var (_, record) in ordered)
        {
            if (!DateTime.TryParse(record.Date, out var day)) continue;
            day = day.Date;
            perDay[day] = perDay.TryGetValue(day, out var n) ? n + 1 : 1;
        }

        const int Weeks = 12;
        var today = DateTime.Today;
        int offsetToMonday = ((int)today.DayOfWeek + 6) % 7;   // 周一 = 0
        var thisMonday = today.AddDays(-offsetToMonday);

        int max = perDay.Count > 0 ? perDay.Values.Max() : 1;
        if (max <= 0) max = 1;

        for (int c = 0; c < Weeks; c++)
        {
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        }
        for (int r = 0; r < 7; r++)
        {
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        }

        for (int c = 0; c < Weeks; c++)
        {
            var monday = thisMonday.AddDays(-7 * (Weeks - 1 - c));

            for (int r = 0; r < 7; r++)
            {
                var day = monday.AddDays(r);
                perDay.TryGetValue(day, out int count);

                var cell = new Border
                {
                    Width = 14,
                    Height = 14,
                    Margin = new Thickness(2),
                    CornerRadius = new CornerRadius(3),
                    Background = HeatBrush(count, max),
                };

                ToolTipService.SetToolTip(cell, $"{day:MM-dd} · {count} 抽");

                Grid.SetColumn(cell, c);
                Grid.SetRow(cell, r);
                grid.Children.Add(cell);
            }
        }
    }

    /// <summary>抽得越多颜色越亮，0 次用极淡的底色。</summary>
    private static Brush HeatBrush(int count, int max)
    {
        if (count <= 0)
        {
            return new SolidColorBrush(Windows.UI.Color.FromArgb(255, 0x2A, 0x2F, 0x3A));
        }

        double ratio = (double)count / max;
        byte alpha = (byte)(90 + ratio * 165);
        return new SolidColorBrush(Windows.UI.Color.FromArgb(alpha, 0x5F, 0xB8, 0xFF));
    }

    // ---------------- 卡池回忆录 ----------------

    private static void FillBanners(StackPanel list, HistoryStore store)
    {
        list.Children.Clear();

        var indexes = store.BannerIndexes
            .OrderByDescending(i => i)
            .ToList();

        if (indexes.Count == 0)
        {
            list.Children.Add(Hint("还没有任何一期卡池记录"));
            return;
        }

        foreach (var index in indexes)
        {
            var banner = store.Peek(index);
            if (banner == null) continue;

            int draws = banner.History.Count;
            int fives = banner.History.Count(r => r.Rarity == 0);

            var block = new StackPanel { Spacing = 2 };

            // 第一行：期数 + 抽数
            var head = new Grid();
            head.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var title = new TextBlock
            {
                Text = HistoryStore.BannerLabel(index),
                FontSize = 13,
                VerticalAlignment = VerticalAlignment.Center,
                Foreground = Palette.BodyTextBrush,
            };
            Grid.SetColumn(title, 0);
            head.Children.Add(title);

            var stat = new TextBlock
            {
                Text = $"{draws} 抽 · {fives} 五星",
                FontSize = 12,
                VerticalAlignment = VerticalAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Right,
                Foreground = Palette.SecondaryTextBrush,
            };
            Grid.SetColumn(stat, 1);
            head.Children.Add(stat);

            block.Children.Add(head);

            // 五星 UP
            if (!string.IsNullOrWhiteSpace(banner.FiveStarUPName))
            {
                block.Children.Add(new TextBlock
                {
                    Text = $"五星 UP　{banner.FiveStarUPName}",
                    FontSize = 12,
                    Foreground = Palette.RarityBrush(0),
                });
            }

            // 四星 UP
            if (banner.FourStarUPNames.Count > 0)
            {
                block.Children.Add(new TextBlock
                {
                    Text = $"四星 UP　{string.Join("、", banner.FourStarUPNames)}",
                    FontSize = 12,
                    TextWrapping = TextWrapping.Wrap,
                    Foreground = Palette.RarityBrush(1),
                });
            }

            if (string.IsNullOrWhiteSpace(banner.FiveStarUPName) && banner.FourStarUPNames.Count == 0)
            {
                block.Children.Add(new TextBlock
                {
                    Text = "（这一期没有记录 UP 名字）",
                    FontSize = 12,
                    Foreground = Palette.SecondaryTextBrush,
                });
            }

            list.Children.Add(block);
        }
    }
    private static TextBlock Hint(string text) => new()
    {
        Text = text,
        FontSize = 12,
        Foreground = Palette.SecondaryTextBrush,
        TextWrapping = TextWrapping.Wrap,
    };
}
