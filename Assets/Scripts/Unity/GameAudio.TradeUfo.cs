using System;
using UnityEngine;
using WakuseiKojocho.Core;
using WakuseiKojocho.Core.Bgm;

namespace WakuseiKojocho.UnitySide
{
    /// <summary>
    /// 交易UFOの専用曲 (Issue #268。Design の Tools/bgm-proto/make_bgm_tradeufo.js)。BgmCatalog の 11 (前兆) と 12 (来た・いる間)。
    ///
    /// - 波形は Design の wav (Resources/Sounds/*.bytes) を WavPcm で読む (ブラックホールの音と同じ作り。WebGL でも読み込みを待たない)。
    ///   ふだんの曲 (BgmSynth) とは別の再生口で鳴らし、鳴らしている間はふだんの曲を <see cref="_ufoDuck"/> で下げる
    /// - 前兆 (11) → 来た (12) の切り替えは、前兆の余韻 (1.2 秒) を残して重ねる。去ったら 1.0 秒で消してふだんの曲へ戻す
    /// - ループ点つき: 12 は頭の 2.5 秒 (来た) のあと、2.5〜12.5 秒をくり返す。Unity にはループ点が無いので、
    ///   「頭 + ループ 2 周分」を 1 本の AudioClip にして、1 周目の終わりに来たら timeSamples を 1 周分戻す
    ///   (同じ音が 2 周目にも入っているので、戻すのが 1 フレーム遅れても音は途切れない)
    /// - 優先: 脱出・タイトルの曲 &gt; ブラックホールのゆがみ &gt; 交易UFOの曲 &gt; ふだんの曲 (ほかのイベントの曲はまだ無いので、増えたらここに足す)
    /// - 音量は BGM の音量に従う (効果音ではない)
    /// </summary>
    public sealed partial class GameAudio
    {
        /// <summary>前兆の曲が鳴り始めてふだんの曲が下がりきるまで、UFO の曲が上がりきるまでの秒数。</summary>
        public const float UfoBgmInSeconds = 0.4f;
        /// <summary>去ったときに UFO の曲が消えて、ふだんの曲が戻るまでの秒数 (Design の指定 1.0 秒)。</summary>
        public const float UfoBgmOutSeconds = 1.0f;
        /// <summary>来たとき、前兆がまだこれより前なら (倍速で早く着いたとき)、前兆を 0.3 秒で消してから来たの曲を鳴らす。</summary>
        private const float UfoOmenKeepTailFrom = 5.5f;

        private enum UfoBgmState { Off, Omen, Main }

        private UfoBgmState _ufoBgm;
        private AudioSource _ufoOmenSrc, _ufoMainSrc;
        private AudioClip _ufoOmenClip, _ufoMainClip;
        private bool _ufoClipsTried;
        private int _ufoLoopEnd, _ufoLoopLen;
        /// <summary>ふだんの曲に掛ける倍率 (UFO の曲が鳴っている間は 0 へ、去ったら 1 へ)。</summary>
        private float _ufoDuck = 1f;
        private float _ufoFade, _ufoOmenCut = 1f;
        private float _ufoOutSeconds = UfoBgmOutSeconds;

        /// <summary>確かめ用: 今の UFO の曲 (なし / omen / main)。</summary>
        public string UfoBgmNow => _ufoBgm == UfoBgmState.Off ? "off" : _ufoBgm == UfoBgmState.Omen ? "omen" : "main";
        /// <summary>確かめ用: ふだんの曲の倍率 (1 = 下げていない)。</summary>
        public float UfoDuck => _ufoDuck;

        private void EnsureUfoClips()
        {
            if (_ufoClipsTried) return;
            _ufoClipsTried = true;
            _ufoOmenClip = LoadEventClip(BgmCatalog.FindEvent(BgmCatalog.TradeUfoOmenId), 1);
            var main = BgmCatalog.FindEvent(BgmCatalog.TradeUfoMainId);
            _ufoMainClip = LoadEventClip(main, 2);
            if (_ufoMainClip != null && main != null)
            {
                int rate = _ufoMainClip.frequency;
                _ufoLoopEnd = (int)Math.Round(main.LoopEnd * rate);
                _ufoLoopLen = _ufoLoopEnd - (int)Math.Round(main.LoopStart * rate);
            }
            _ufoOmenSrc = NewUfoSource();
            _ufoMainSrc = NewUfoSource();
        }

        private AudioSource NewUfoSource()
        {
            var a = gameObject.AddComponent<AudioSource>();
            a.playOnAwake = false;
            a.loop = false;
            a.spatialBlend = 0f;
            a.volume = 0f;
            return a;
        }

        /// <summary>
        /// Resources/Sounds の wav (.bytes) を AudioClip にする。loops が 2 以上でループ点のある曲は、「頭 + ループの部分を loops 回」をつなげる
        /// (最後のループの終わりまで入れるので、ループの終わり = ファイルの終わりのとき、ファイルの終わりより先は loops 周目)。
        /// </summary>
        private static AudioClip LoadEventClip(BgmEventTrack t, int loops)
        {
            if (t == null) return null;
            var asset = Resources.Load<TextAsset>(CountdownSound.Folder + t.Resource);
            if (asset == null) return null;
            bool ok = WavPcm.TryDecode(asset.bytes, out var data, out int ch, out int rate);
            Resources.UnloadAsset(asset);
            if (!ok || data.Length == 0) return null;
            float[] pcm = data;
            if (t.Loops && loops > 1)
            {
                int from = (int)Math.Round(t.LoopStart * rate) * ch;
                int end = Math.Min(data.Length, (int)Math.Round(t.LoopEnd * rate) * ch);
                int body = end - from;
                if (body > 0)
                {
                    pcm = new float[end + body * (loops - 1)];
                    Array.Copy(data, 0, pcm, 0, end);
                    for (int k = 0; k < loops - 1; k++) Array.Copy(data, from, pcm, end + body * k, body);
                }
            }
            var clip = AudioClip.Create("bgm_" + t.Id, pcm.Length / ch, ch, rate, false);
            if (clip != null) clip.SetData(pcm, 0);
            return clip;
        }

        /// <summary>前兆の曲 (11) を鳴らし始める。ふだんの曲は 0.4 秒で下げる。波形は初めてのとき読むので、前兆の始まり (画面が静かなとき) に呼ぶ。</summary>
        public void StartUfoOmenBgm()
        {
            Setup();
            StartBgm();
            EnsureUfoClips();
            if (_ufoOmenClip == null || _ufoOmenSrc == null) return;
            _ufoBgm = UfoBgmState.Omen;
            _ufoOmenCut = 1f;
            _ufoOutSeconds = UfoBgmOutSeconds;
            _ufoMainSrc.Stop();
            _ufoOmenSrc.clip = _ufoOmenClip;
            _ufoOmenSrc.timeSamples = 0;
            _ufoOmenSrc.Play();
        }

        /// <summary>来たの曲 (12) を頭から鳴らす。前兆の余韻 (1.2 秒) が残っていれば重ねる。前兆なしで来たとき (倍速・確かめ) も鳴る。</summary>
        public void StartUfoMainBgm(bool skipIntro = false)
        {
            Setup();
            StartBgm();
            EnsureUfoClips();
            if (_ufoMainClip == null || _ufoMainSrc == null) return;
            if (_ufoOmenSrc != null && _ufoOmenSrc.isPlaying && _ufoOmenSrc.time < UfoOmenKeepTailFrom) _ufoOmenCut = 0.0001f; // 前兆がまだ途中 → 0.3 秒で消す (UpdateUfoBgm)
            _ufoBgm = UfoBgmState.Main;
            _ufoOutSeconds = UfoBgmOutSeconds;
            _ufoMainSrc.clip = _ufoMainClip;
            _ufoMainSrc.timeSamples = skipIntro ? Mathf.Max(0, _ufoLoopEnd - _ufoLoopLen) : 0; // 読み込み・確かめで「もういる」ときは、来たの頭を飛ばしてループから
            _ufoMainSrc.Play();
        }

        /// <summary>UFO の曲を消してふだんの曲へ戻す (去った・前兆だけで終わった・やり直した)。seconds 秒で消す (0 ならすぐ)。</summary>
        public void StopUfoBgm(float seconds = UfoBgmOutSeconds)
        {
            if (_ufoBgm == UfoBgmState.Off) return;
            _ufoBgm = UfoBgmState.Off;
            _ufoOutSeconds = Mathf.Max(0f, seconds);
            if (_ufoOutSeconds <= 0f) { StopUfoSources(); _ufoFade = 0f; _ufoDuck = 1f; }
        }

        private void StopUfoSources()
        {
            if (_ufoOmenSrc != null) _ufoOmenSrc.Stop();
            if (_ufoMainSrc != null) _ufoMainSrc.Stop();
        }

        /// <summary>毎フレーム (Update から): 音量・ふだんの曲の下げ上げ・ループ点・優先。</summary>
        private void UpdateUfoBgm()
        {
            if (_ufoBgm == UfoBgmState.Off && _ufoFade <= 0f && _ufoDuck >= 1f) return;
            float dt = Time.unscaledDeltaTime;
            // 優先: 脱出・タイトルの場面になったら、UFO の曲はすぐ止める
            if (_ufoBgm != UfoBgmState.Off && _scene != BgmScene.Game) StopUfoBgm(0f);
            bool on = _ufoBgm != UfoBgmState.Off;
            // ブラックホールのゆがみ中は、UFO の曲を出さない (ゆがみは曲そのものを加工するため、重ねない)
            bool yield = _warpActive || _held;
            _ufoFade = Mathf.MoveTowards(_ufoFade, on && !yield ? 1f : 0f, dt / (on ? (yield ? 0.2f : UfoBgmInSeconds) : Mathf.Max(0.0001f, _ufoOutSeconds)));
            _ufoDuck = Mathf.MoveTowards(_ufoDuck, on ? 0f : 1f, dt / (on ? UfoBgmInSeconds * 1.5f : Mathf.Max(0.0001f, _ufoOutSeconds)));
            if (_ufoOmenCut < 1f) _ufoOmenCut = Mathf.MoveTowards(_ufoOmenCut, 0f, dt / 0.3f);
            float vol = Gain(BgmVolume) * MusicLevel * _ufoFade;
            if (_ufoOmenSrc != null) _ufoOmenSrc.volume = vol * _ufoOmenCut;
            if (_ufoMainSrc != null)
            {
                _ufoMainSrc.volume = vol;
                // ループ点: 1 周目の終わり (ループの終わり) に来たら 1 周分戻す
                if (_ufoMainSrc.isPlaying && _ufoLoopLen > 0 && _ufoMainSrc.timeSamples >= _ufoLoopEnd) _ufoMainSrc.timeSamples -= _ufoLoopLen;
            }
            if (!on && _ufoFade <= 0f) StopUfoSources();
        }
    }
}
