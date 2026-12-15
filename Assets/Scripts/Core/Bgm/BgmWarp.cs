using System;

namespace WakuseiKojocho.Core.Bgm
{
    /// <summary>
    /// BGM の「ゆがみ版」を作る (Issue #253。ブラックホールのミニゲームで、曲が吸い込まれるようにゆがむ)。
    /// 出来上がった曲の波形 (左右交互) を、高い音を落として (ローパス) 少しつぶす (tanh) だけの後処理。
    /// WebGL では AudioMixer や AudioLowPassFilter に頼れないので、先に別の波形として作っておき、
    /// 元の曲と同じ位置で同時に鳴らして音量を入れ替える。数値はすべて仮 (モック Tools/design-mock-blackhole-hold)。
    /// </summary>
    public sealed class BgmWarpRender
    {
        /// <summary>ゆがみ版の高い音の落とし方 (Hz。モックは 16 kHz → 約 640 Hz まで)。</summary>
        public const double CutoffHz = 640;
        /// <summary>つぶし (tanh の前に掛ける倍率)。</summary>
        public const double Drive = 2.5;
        /// <summary>つぶしたあとの大きさ。</summary>
        public const double Level = 0.85;
        private const int Chunk = 1 << 15;

        private readonly float[] _data;
        private readonly int _rate;
        private int _pos;
        private double _a1l, _a2l, _a1r, _a2r;

        /// <summary>波形 (左右交互)。作り終えるまでは途中の状態。</summary>
        public float[] Result => _data;
        public bool Done => _pos >= _data.Length;
        /// <summary>進み具合 0..1。</summary>
        public double Progress => _data.Length == 0 ? 1 : (double)_pos / _data.Length;

        /// <summary>data をその場で書き換える (呼び出し側が元の曲の写しを渡す)。</summary>
        public BgmWarpRender(float[] stereoInterleaved, int rate)
        {
            _data = stereoInterleaved ?? new float[0];
            _rate = Math.Max(8000, rate);
        }

        /// <summary>おおよそ budgetMs ミリ秒ぶん進める。終わったら true。</summary>
        public bool StepFor(double budgetMs)
        {
            var sw = System.Diagnostics.Stopwatch.StartNew();
            while (_pos < _data.Length)
            {
                Process(Math.Min(_data.Length, _pos + Chunk));
                if (sw.Elapsed.TotalMilliseconds >= budgetMs) break;
            }
            return Done;
        }

        /// <summary>一度に全部 (テスト用)。</summary>
        public float[] RunAll()
        {
            while (!StepFor(1000)) { }
            return _data;
        }

        private void Process(int end)
        {
            double k = 1.0 - Math.Exp(-2.0 * Math.PI * CutoffHz / _rate);
            for (int i = _pos; i < end; i++)
            {
                bool left = (i & 1) == 0;
                double x = _data[i];
                // 1 極を 2 回 (12 dB/oct)。左右は別々の状態
                if (left) { _a1l += k * (x - _a1l); _a2l += k * (_a1l - _a2l); x = _a2l; }
                else { _a1r += k * (x - _a1r); _a2r += k * (_a1r - _a2r); x = _a2r; }
                _data[i] = (float)(Math.Tanh(x * Drive) * Level);
            }
            _pos = end;
        }
    }
}
