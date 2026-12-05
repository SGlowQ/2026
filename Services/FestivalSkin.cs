using System;
using System.Collections.Generic;
using System.Globalization;

namespace WishWinUI.Services;

/// <summary>
/// 节日皮肤：判断今天是什么节日，给窗口标题加个装饰。
/// 覆盖阳历节日、农历传统节日、清明节气、按星期推算的节日。
/// 只做「标题加表情」这种轻量改动，不动配色，避免和深/浅色主题打架。
/// </summary>
public static class FestivalSkin
{
    /// <summary>一个节日：名字 + 表情 + 问候语。</summary>
    private sealed record Festival(string Name, string Emoji, string Greeting);

    /// <summary>阳历固定日：月日 → 节日。</summary>
    private static readonly Dictionary<(int Month, int Day), Festival> Solar = new()
    {
        [(1, 1)] = new("元旦", "🎊", "元旦快乐"),
        [(2, 14)] = new("情人节", "💗", "情人节快乐"),
        [(3, 8)] = new("妇女节", "🌸", "妇女节快乐"),
        [(3, 12)] = new("植树节", "🌳", "植树节"),
        [(4, 1)] = new("愚人节", "🃏", "愚人节快乐"),
        [(5, 1)] = new("劳动节", "🛠", "劳动节快乐"),
        [(5, 4)] = new("青年节", "🎓", "青年节快乐"),
        [(5, 12)] = new("护士节", "💉", "护士节快乐"),
        [(5, 20)] = new("网络情人节", "💐", "网络情人节"),
        [(5, 21)] = new("网络情人节", "💐", "网络情人节"),
        [(6, 1)] = new("儿童节", "🎈", "儿童节快乐"),
        [(7, 1)] = new("建党节", "🚩", "建党节"),
        [(8, 1)] = new("建军节", "🎖", "建军节"),
        [(9, 10)] = new("教师节", "📚", "教师节快乐"),
        [(10, 1)] = new("国庆节", "🇨🇳", "国庆节快乐"),
        [(11, 11)] = new("双十一", "🛒", "双十一"),
        [(12, 12)] = new("双十二", "🛒", "双十二"),
        [(12, 24)] = new("平安夜", "🎄", "平安夜快乐"),
        [(12, 25)] = new("圣诞节", "🎄", "圣诞快乐"),
    };

    /// <summary>农历节日：农历月日 → 节日（闰月不算）。</summary>
    private static readonly Dictionary<(int Month, int Day), Festival> Lunar = new()
    {
        [(1, 1)] = new("春节", "🧧", "春节快乐"),
        [(1, 15)] = new("元宵节", "🏮", "元宵节快乐"),
        [(2, 2)] = new("龙抬头", "🐉", "龙抬头"),
        [(3, 3)] = new("上巳节", "🌊", "上巳节"),
        [(5, 5)] = new("端午节", "🐲", "端午安康"),
        [(6, 6)] = new("晒衣节", "👕", "晒衣节"),
        [(7, 7)] = new("七夕", "💫", "七夕快乐"),
        [(7, 15)] = new("中元节", "🕯", "中元节"),
        [(8, 15)] = new("中秋节", "🌕", "中秋快乐"),
        [(9, 9)] = new("重阳节", "🍁", "重阳节快乐"),
        [(10, 1)] = new("寒衣节", "🕯", "寒衣节"),
        [(12, 8)] = new("腊八节", "🥣", "腊八节快乐"),
        [(12, 23)] = new("小年", "🧹", "小年快乐"),
        [(12, 24)] = new("小年", "🧹", "小年快乐"),
    };

    /// <summary>今天是什么节日。没有节日时返回空字符串。</summary>
    public static (string Emoji, string Greeting) Today(DateTime now)
    {
        var festival = Find(now);
        return festival is null ? ("", "") : (festival.Emoji, festival.Greeting);
    }

    private static Festival? Find(DateTime now)
    {
        // 1. 农历传统节日优先（小年和平安夜可能撞到同一天，以传统节日为准）
        var lunar = FindLunar(now);
        if (lunar != null) return lunar;

        // 2. 清明（节气，按公式算出来的是 4 月某天）
        if (now.Month == 4 && now.Day == QingmingDay(now.Year))
        {
            return new Festival("清明", "🌱", "清明");
        }

        // 3. 按星期推算的节日
        var weekday = FindWeekdayFestival(now);
        if (weekday != null) return weekday;

        // 4. 阳历固定日
        return Solar.TryGetValue((now.Month, now.Day), out var solar) ? solar : null;
    }

    // ---------------- 农历 ----------------

    private static Festival? FindLunar(DateTime now)
    {
        try
        {
            var (month, day, isLeap) = LunarDate(now);

            // 闰月不过节（民间习惯）
            if (isLeap) return null;

            // 除夕：春节前一天
            var tomorrow = LunarDate(now.AddDays(1));
            if (!tomorrow.IsLeap && tomorrow.Month == 1 && tomorrow.Day == 1)
            {
                return new Festival("除夕", "🏮", "除夕快乐");
            }

            return Lunar.TryGetValue((month, day), out var festival) ? festival : null;
        }
        catch
        {
            return null;
        }
    }

    /// <summary>把公历日期换算成农历月/日，并把闰月标记出来。</summary>
    private static (int Month, int Day, bool IsLeap) LunarDate(DateTime date)
    {
        var calendar = new ChineseLunisolarCalendar();

        int rawMonth = calendar.GetMonth(date);
        int lunarYear = calendar.GetYear(date);
        int leapMonth = calendar.GetLeapMonth(lunarYear);   // 0 表示当年没有闰月
        int day = calendar.GetDayOfMonth(date);

        if (leapMonth == 0)
        {
            return (rawMonth, day, false);
        }

        if (rawMonth == leapMonth)
        {
            return (leapMonth - 1, day, true);      // 闰月本身
        }

        if (rawMonth > leapMonth)
        {
            return (rawMonth - 1, day, false);      // 闰月之后要减 1 才是真实月份
        }

        return (rawMonth, day, false);
    }

    // ---------------- 清明 ----------------

    /// <summary>
    /// 清明日期：21 世纪用 Y*0.2422 + 4.81 取整再减去 (Y-1)/4。
    /// 与日历一致（如 2026 年是 4 月 5 日）。
    /// </summary>
    private static int QingmingDay(int year)
    {
        int y = year % 100;
        int c = year / 100;

        // 20 世纪 C=5.59，21 世纪 C=4.81，22 世纪 C=4.15
        double cValue = c switch
        {
            19 => 5.59,
            20 => 4.81,
            21 => 4.15,
            _ => 4.81,
        };

        int day = (int)(y * 0.2422 + cValue) - y / 4;
        return Math.Clamp(day, 3, 8);
    }

    // ---------------- 按星期推算 ----------------

    private static Festival? FindWeekdayFestival(DateTime now)
    {
        // 母亲节：5 月第 2 个星期日
        if (now.Month == 5 && now.DayOfWeek == DayOfWeek.Sunday && NthWeekday(now) == 2)
        {
            return new Festival("母亲节", "💐", "母亲节快乐");
        }

        // 父亲节：6 月第 3 个星期日
        if (now.Month == 6 && now.DayOfWeek == DayOfWeek.Sunday && NthWeekday(now) == 3)
        {
            return new Festival("父亲节", "👔", "父亲节快乐");
        }

        // 感恩节：11 月第 4 个星期四
        if (now.Month == 11 && now.DayOfWeek == DayOfWeek.Thursday && NthWeekday(now) == 4)
        {
            return new Festival("感恩节", "🦃", "感恩节快乐");
        }

        return null;
    }

    /// <summary>这个月的第几个同样的星期几（1 起算）。</summary>
    private static int NthWeekday(DateTime now) => (now.Day - 1) / 7 + 1;
}
