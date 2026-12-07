using System;
using System.Threading.Tasks;
using Windows.Media.Core;
using Windows.Media.Playback;
using Windows.Media.SpeechSynthesis;

namespace WishWinUI.Services;

/// <summary>
/// 抽卡结果的语音播报（系统自带 TTS，不联网）。
/// 只播报名字和星级，简短一点，别把十连变成念课文。
/// </summary>
public static class VoiceService
{
    private static SpeechSynthesizer? _synth;
    private static MediaPlayer? _player;

    /// <summary>当前这次合成的音频流。必须一直持有引用，播放中不能被回收。</summary>
    private static SpeechSynthesisStream? _stream;

    /// <summary>播报一句话。失败就静默跳过，绝不能因为语音把抽卡搞崩。</summary>
    public static async void Speak(string text)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(text)) return;

            _synth ??= new SpeechSynthesizer();
            // AutoPlay 默认是 true：设完 Source 就立刻开播，根本等不到 MediaOpened，
            // 所以必须关掉，由我们等设备就绪后手动 Play()。
            _player ??= new MediaPlayer { AutoPlay = false };

            // 1) 开头垫 150ms 静音：耳机 / 蓝牙耳机的音频端点唤醒有延迟，
            //    不垫的话第一句的头一个字会被直接吞掉（「三星」变成「星」）。
            // 2) [[UP]] 换成英文发音，避免中文 TTS 把 U、P 逐字母念成「优 批」。
            var ssml =
                "<speak version='1.0' xmlns='http://www.w3.org/2001/10/synthesis' xml:lang='zh-CN'>" +
                "<break time='150ms'/>" +
                Escape(text).Replace("[[UP]]", "<lang xml:lang='en-US'>up</lang>") +
                "</speak>";

            var stream = await _synth.SynthesizeSsmlToStreamAsync(ssml);
            _stream = stream;

            // 等解码器与音频端点都就绪再开播，避免开头几百毫秒被丢弃。
            var opened = new TaskCompletionSource();
            void OnOpened(MediaPlayer sender, object args) => opened.TrySetResult();

            _player.MediaOpened += OnOpened;
            _player.Source = MediaSource.CreateFromStream(stream, stream.ContentType);

            // 兜底：设备异常时 MediaOpened 可能永远不来，1 秒后照样播，别把抽卡卡住。
            await Task.WhenAny(opened.Task, Task.Delay(1000));
            _player.MediaOpened -= OnOpened;

            _player.Play();
        }
        catch
        {
            // 没有中文语音包、被系统策略禁用等等，都不影响抽卡
        }
    }

    /// <summary>SSML 里 <c>&amp; &lt; &gt;</c> 必须转义，否则整段合成失败。</summary>
    private static string Escape(string text) =>
        text.Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;");

    /// <summary>抽卡结果对应的播报文本。</summary>
    public static string BuildDrawText(string name, int rarityIndex, bool isUp)
    {
        string rarity = rarityIndex switch
        {
            0 => "五星",
            1 => "四星",
            _ => "三星",
        };

        // [[UP]] 是给 Speak 做替换的占位符，会被念成英文 up。
        return isUp && rarityIndex <= 1 ? $"{rarity}，{name}，本期[[UP]]" : $"{rarity}，{name}";
    }
}
