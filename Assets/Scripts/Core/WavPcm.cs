using System;

namespace WakuseiKojocho.Core
{
    /// <summary>
    /// WAV (RIFF・16bit PCM) を読んで -1〜1 の波形にする。Design から届いた効果音 (Tools/countdown) を
    /// Resources に .bytes で置き、Unity 側で AudioClip.Create して鳴らすため (WebGL でも読み込みを待たずに鳴る)。
    /// </summary>
    public static class WavPcm
    {
        /// <summary>読めたら true。samples はチャンネルを交互に並べたもの (Unity の AudioClip.SetData と同じ)。</summary>
        public static bool TryDecode(byte[] data, out float[] samples, out int channels, out int rate)
        {
            samples = null;
            channels = 0;
            rate = 0;
            if (data == null || data.Length < 12 || Tag(data, 0) != "RIFF" || Tag(data, 8) != "WAVE") return false;
            int bits = 0;
            bool fmt = false;
            int pos = 12;
            while (pos + 8 <= data.Length)
            {
                string id = Tag(data, pos);
                int size = BitConverter.ToInt32(data, pos + 4);
                int body = pos + 8;
                if (size < 0 || body + size > data.Length) size = data.Length - body; // 長さが壊れていても読めるところまで
                if (id == "fmt " && size >= 16)
                {
                    int format = BitConverter.ToUInt16(data, body);
                    channels = BitConverter.ToUInt16(data, body + 2);
                    rate = BitConverter.ToInt32(data, body + 4);
                    bits = BitConverter.ToUInt16(data, body + 14);
                    if (format != 1 || bits != 16 || channels < 1 || rate <= 0) return false; // 16bit PCM だけ
                    fmt = true;
                }
                else if (id == "data" && fmt)
                {
                    int n = size / 2;
                    n -= n % channels;
                    samples = new float[n];
                    for (int i = 0; i < n; i++) samples[i] = BitConverter.ToInt16(data, body + i * 2) / 32768f;
                    return true;
                }
                pos = body + size + (size & 1); // チャンクは偶数バイトにそろえてある
            }
            return false;
        }

        private static string Tag(byte[] d, int at)
            => at + 4 <= d.Length ? new string(new[] { (char)d[at], (char)d[at + 1], (char)d[at + 2], (char)d[at + 3] }) : "";
    }

    /// <summary>
    /// ショップのあとのカウントダウンの音 (Design のカウントダウン音、Tools/countdown)。
    /// 3・2 は低いピッ (countdown_3)、1 は高いピッ (countdown_1)、数え終わりは発進の音 (countdown_go)。
    /// </summary>
    public static class CountdownSound
    {
        /// <summary>Resources の置き場所 (Assets/Resources/Sounds/*.bytes)。</summary>
        public const string Folder = "Sounds/";

        /// <summary>数え終わりに出す文字。</summary>
        public const string GoLabel = "発進";

        /// <summary>「発進」を見せておく秒数 (工場はもう動いている)。</summary>
        public const float GoSeconds = 0.6f;

        /// <summary>残り n 秒の表示に合わせる音の名前 (n = 0 は発進)。</summary>
        public static string Cue(int n) => n <= 0 ? "countdown_go" : n == 1 ? "countdown_1" : "countdown_3";

        /// <summary>鳴らす音の名前の全部 (先に読んでおく)。</summary>
        public static readonly string[] All = { "countdown_3", "countdown_1", "countdown_go" };
    }

    /// <summary>
    /// ブラックホールの専用演出の音 (Issue #272。Design の Tools/design-mock-blackhole-fx/sfx → Resources/Sounds)。
    /// 前ぶれ (5 秒)・発生 (3.8 秒。#253 の発生の演出と同じ長さ)・逃げ切った・吸い込まれた。音量はモックの値 (仮) で、効果音の設定に掛ける。
    /// </summary>
    public static class BlackholeSound
    {
        public const string Notice = "blackhole_notice", Occur = "blackhole_occur", Ok = "blackhole_ok", Ng = "blackhole_ng";

        /// <summary>鳴らす音の名前の全部。</summary>
        public static readonly string[] All = { Notice, Occur, Ok, Ng };

        /// <summary>発生の演出を飛ばしたとき、発生の音を消すまでの秒数 (ゲームの音とかさならないように)。</summary>
        public const float SkipFadeSeconds = 0.06f;

        /// <summary>音ごとの大きさ (0〜1。効果音の音量に掛ける。モックの仮の値)。</summary>
        public static float Level(string cue) => cue == Notice ? 0.6f : cue == Occur ? 0.85f : cue == Ok ? 0.8f : cue == Ng ? 0.85f : 0f;
    }
}
