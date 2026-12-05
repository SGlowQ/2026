using System.IO;
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace WishWinUI.Core;

/// <summary>一条历史记录。</summary>
public sealed class HistoryRecord
{
    public string Name { get; set; } = "";
    public int Rarity { get; set; }
    public bool IsUP { get; set; }
    public bool TriggeredCaptureLight { get; set; }
    public string Date { get; set; } = "";
    public string Time { get; set; } = "";

    [JsonIgnore] public string RarityText => Rarity switch { 0 => "五星", 1 => "四星", _ => "三星" };
    [JsonIgnore] public string RarityLabel => Rarity switch
    {
        0 => "五星" + (IsUP ? " UP!" : "") + (TriggeredCaptureLight ? "——捕获明光" : ""),
        1 => "四星" + (IsUP ? " UP!" : ""),
        _ => "三星",
    };
}

/// <summary>一期卡池的历史记录（21 天一期）。</summary>
public sealed class BannerState
{
    public List<HistoryRecord> History { get; set; } = [];

    /// <summary>这一期的五星 UP 名字（用于「卡池回忆录」）。</summary>
    public string? FiveStarUPName { get; set; }

    /// <summary>这一期的四星 UP 名字。</summary>
    public List<string> FourStarUPNames { get; set; } = [];
}

/// <summary>保底状态：永久累计，不随卡池更换清零。</summary>
public sealed class PityState
{
    public int TotalDraws { get; set; }
    public int FiveStarPity { get; set; }
    public int FourStarPity { get; set; }
    public bool IsGuaranteed5StarUP { get; set; }
    public bool IsGuaranteed4StarUP { get; set; }
    public bool IsCaptureLightGuaranteed { get; set; }
    public bool LastFiveStarWasNonUp { get; set; }
    public int CaptureLightCounter { get; set; } = 1;
}

/// <summary>一个名字被点到的统计。</summary>
public sealed class NamePickStat
{
    public int Count { get; set; }
    public DateTime Last { get; set; }
}

/// <summary>history.json 的顶层结构（新版）。</summary>
public sealed class HistoryFileData
{
    public Dictionary<int, BannerState>? Banners { get; set; }
    public PityState? Pity { get; set; }
}

/// <summary>旧版按周存储的结构，仅用于迁移读取。</summary>
public sealed class LegacyWeekArchive
{
    public int TotalDraws { get; set; }
    public int FiveStarPity { get; set; }
    public int FourStarPity { get; set; }
    public bool IsGuaranteed5StarUP { get; set; }
    public bool IsGuaranteed4StarUP { get; set; }
    public bool IsCaptureLightGuaranteed { get; set; }
    public bool LastFiveStarWasNonUp { get; set; }
    public int CaptureLightCounter { get; set; } = 1;
    public List<HistoryRecord> History { get; set; } = [];
}

/// <summary>
/// 按卡池分期存放的持久化数据。键是期数（1、2、3…），
/// 旧版按 ISO 年_周 存放，仅用于读取老数据。
/// </summary>
public sealed class HistoryStore
{
    private readonly string _path;
    private Dictionary<int, BannerState> _banners = [];
    private PityState _pity = new();

    /// <summary>由 App 启动时注入，用来计算当前是第几期。</summary>
    public static Func<int> CurrentBannerIndexProvider { get; set; } = () => 0;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    public HistoryStore(string path)
    {
        _path = path;
        Load();
    }

        /// <summary>当前期数。</summary>
    public int CurrentIndex => CurrentBannerIndexProvider();

    /// <summary>当前期。</summary>
    public BannerState Current => GetOrCreate(CurrentIndex);

    /// <summary>保底状态（永久累计）。</summary>
    public PityState Pity => _pity;

    /// <summary>所有已存在的期数（正序）。</summary>
    public IReadOnlyList<int> BannerIndexes =>
        _banners.Keys.OrderBy(k => k).ToList();

    /// <summary>读某一期（不存在返回 null）。</summary>
    public BannerState? Peek(int index) =>
        _banners.TryGetValue(index, out var state) ? state : null;

    /// <summary>内部期数从 0 开始，显示给用户时统一从「第 1 期」起算。</summary>
    public static string BannerLabel(int index) => $"第 {index} 期";

    /// <summary>
    /// 全部名字的点名统计：被点次数 + 最后一次被点的时间。
    /// 覆盖率、冷宫榜、公平调度都用它。
    /// </summary>
    public Dictionary<string, NamePickStat> NameStatistics()
    {
        var map = new Dictionary<string, NamePickStat>();

        foreach (var key in BannerIndexes)
        {
            var state = Peek(key);
            if (state == null) continue;

            foreach (var record in state.History)
            {
                var when = ParseWhen(record);
                if (map.TryGetValue(record.Name, out var current))
                {
                    current.Count++;
                    if (when > current.Last) current.Last = when;
                }
                else
                {
                    map[record.Name] = new NamePickStat { Count = 1, Last = when };
                }
            }
        }

        return map;
    }

    private static DateTime ParseWhen(HistoryRecord record) =>
        DateTime.TryParse($"{record.Date} {record.Time}", out var when)
            ? when
            : DateTime.MinValue;

    public BannerState GetOrCreate(int index)
    {
        if (!_banners.TryGetValue(index, out var state))
        {
            state = new BannerState();
            _banners[index] = state;
        }
        return state;
    }

    /// <summary>清空全部历史与保底状态。</summary>
    public void ClearAll()
    {
        _banners = [];
        _pity = new PityState();
        Save();
    }

    public void Load()
    {
        try
        {
            if (!File.Exists(_path)) return;
            var json = File.ReadAllText(_path);

            // 先按新格式读
            var data = JsonSerializer.Deserialize(json, JsonContext.Default.HistoryFileData);
            if (data != null)
            {
                _banners = data.Banners ?? [];
                _pity = data.Pity ?? new PityState();
                return;
            }
        }
        catch
        {
            // 新格式失败，尝试旧格式
        }

        try
        {
            // 旧格式：Dictionary<string, LegacyWeekArchive>（按周）
        var old = JsonSerializer.Deserialize(File.ReadAllText(_path),
        JsonContext.Default.DictionaryStringLegacyWeekArchive);
            if (old is { Count: > 0 })
            {
                MigrateLegacyWeeks(old);
            }
        }
        catch
        {
            _banners = [];
            _pity = new PityState();
        }
    }

    /// <summary>把旧版的按周数据迁移到第 1 期，保底取最后一周的值。</summary>
    private void MigrateLegacyWeeks(Dictionary<string, LegacyWeekArchive> old)
    {
        _banners = [];
        _pity = new PityState();

        var state = new BannerState();
        var ordered = old.OrderBy(kv => kv.Key, StringComparer.Ordinal).ToList();

        foreach (var (_, week) in ordered)
        {
            state.History.AddRange(week.History);

            // 保底取最后一周的状态（代表当前进度）
            _pity.TotalDraws = week.TotalDraws;
            _pity.FiveStarPity = week.FiveStarPity;
            _pity.FourStarPity = week.FourStarPity;
            _pity.IsGuaranteed5StarUP = week.IsGuaranteed5StarUP;
            _pity.IsGuaranteed4StarUP = week.IsGuaranteed4StarUP;
            _pity.IsCaptureLightGuaranteed = week.IsCaptureLightGuaranteed;
            _pity.LastFiveStarWasNonUp = week.LastFiveStarWasNonUp;
            _pity.CaptureLightCounter = week.CaptureLightCounter;
        }

        _banners[1] = state;
        Save();
    }

    public void Save()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
            var data = new HistoryFileData
            {
                Banners = _banners,
                Pity = _pity,
            };
            File.WriteAllText(_path,
                JsonSerializer.Serialize(data, JsonContext.Default.HistoryFileData));
        }
        catch
        {
            // 写盘失败不打断抽卡
        }
    }

    public static string TodayText(DateTime now) => now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
    public static string NowText(DateTime now) => now.ToString("HH:mm:ss", CultureInfo.InvariantCulture);
}
