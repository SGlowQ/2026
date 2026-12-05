using System;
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

    /// <summary>播报一句话。失败就静默跳过，绝不能因为语音把抽卡搞崩。</summary>
    public static async void Speak(string text)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(text)) return;

            _synth ??= new SpeechSynthesizer();

            using var stream = await _synth.SynthesizeTextToStreamAsync(text);
            _player ??= new MediaPlayer();
            _player.Source = MediaSource.CreateFromStream(stream, stream.ContentType);
            _player.Play();
        }
        catch
        {
            // 没有中文语音包、被系统策略禁用等等，都不影响抽卡
        }
    }

    /// <summary>抽卡结果对应的播报文本。</summary>
    public static string BuildDrawText(string name, int rarityIndex, bool isUp)
    {
        string rarity = rarityIndex switch
        {
            0 => "五星",
            1 => "四星",
            _ => "三星",
        };

        return isUp && rarityIndex <= 1 ? $"{rarity}，{name}，本期 U P" : $"{rarity}，{name}";
    }
}
