using System;
using System.Collections.Generic;
using UnityEngine;
using WakuseiKojocho.Core;
using WakuseiKojocho.Core.Bgm;

namespace WakuseiKojocho.UnitySide
{
    /// <summary>
    /// 特殊イベントの専用 BGM (Issue #267。古代の信号塔の前兆・本体・信号を送った音。曲の一覧は Core の <see cref="BgmCatalog.Events"/>)。
    ///
    /// - 波形は Resources/Sounds の WAV (.bytes。ブラックホールの音と同じ道)。ogg でなく WAV にしたのは、ループ点 (本体は 4.0〜20.0 秒) を
    ///   サンプル単位で切って、継ぎ目に隙間を作らないため (入場 → ループは PlayScheduled でつなぐ)
    /// - 画面の演出の時刻 (position) を毎フレーム渡してもらう。時間が止まっている間 (ポップアップ・ショップ・脱出) は止め、進んだら同じ位置から再開する
    /// - 鳴っているあいだ、本編の BGM は下げる (<see cref="EventDuck"/>。優先の決まりはまだ無い。仮)
    /// - 「信号を送った音」は止めずに重ねて鳴らす (BGM の音量か効果音の音量かは <see cref="SendUsesSeVolume"/>。仮)
    /// </summary>
    public sealed partial class GameAudio
    {
        /// <summary>送った音を効果音の音量の道で鳴らすか (false = BGM の音量。モックは BGM に重ねる案。仮。決めるのはマックス)。</summary>
        public const bool SendUsesSeVolume = false;
        /// <summary>本編の BGM を下げるのにかける秒数 (下げる・戻す)。仮。</summary>
        public const float DuckDownSeconds = 0.6f, DuckUpSeconds = 1.5f;
        /// <summary>画面の時刻と音の位置がこれ以上ずれたら、画面に合わせて鳴らし直す (秒)。倍速のときは合わせない。</summary>
        public const float ResyncSeconds = 0.8f;

        private sealed class EvClip
        {
            public AudioClip Whole, Intro, Loop;
        }

        private readonly Dictionary<string, EvClip> _evClips = new Dictionary<string, EvClip>();
        private AudioSource _evSrc, _evLoopSrc, _evSendSrc;
        private string _evCue;
        private bool _evPlaying;
        private float _evFade, _evFadeTarget, _evFadeSeconds = 0.05f;
        private float _evStartPos, _evStartedAt;
        private float _evDuckCur = 1f;

        /// <summary>本編の BGM に掛ける倍率 (専用 BGM が鳴っているあいだ 0 に近づく)。</summary>
        public float EventDuck => _evDuckCur;

        /// <summary>確かめ用: 鳴らした専用 BGM の曲名 (新しい順に 8 つまで)。</summary>
        public readonly List<string> EventBgmLog = new List<string>();

        /// <summary>いま専用 BGM が (止まっている間も含めて) 割り当てられている曲。無ければ null。</summary>
        public string EventBgmCue => _evCue;

        private EvClip EvLoad(EventBgmTrack t)
        {
            if (_evClips.TryGetValue(t.Cue, out var c)) return c;
            c = null;
            var asset = Resources.Load<TextAsset>(CountdownSound.Folder + t.Cue);
            if (asset != null && WavPcm.TryDecode(asset.bytes, out var data, out int ch, out int rate) && ch == 1 && data.Length > 0)
            {
                c = new EvClip { Whole = EvMake(t.Cue, data, 0, data.Length, rate) };
                if (t.Loops)
                {
                    int a = Mathf.Clamp(Mathf.RoundToInt((float)t.LoopStart * rate), 1, data.Length - 1);
                    int b = Mathf.Clamp(Mathf.RoundToInt((float)t.LoopEnd * rate), a + 1, data.Length);
                    c.Intro = EvMake(t.Cue + "_intro", data, 0, a, rate);
                    c.Loop = EvMake(t.Cue + "_loop", data, a, b, rate);
                }
            }
            if (asset != null) Resources.UnloadAsset(asset);
            _evClips[t.Cue] = c;
            return c;
        }

        private static AudioClip EvMake(string name, float[] data, int from, int to, int rate)
        {
            var part = new float[to - from];
            Array.Copy(data, from, part, 0, part.Length);
            var clip = AudioClip.Create(name, part.Length, 1, rate, false);
            if (clip != null) clip.SetData(part, 0);
            return clip;
        }

        private AudioSource EvSource(ref AudioSource src, bool loop)
        {
            if (src != null) return src;
            src = gameObject.AddComponent<AudioSource>();
            src.playOnAwake = false;
            src.loop = loop;
            src.spatialBlend = 0f;
            src.volume = 0f;
            return src;
        }

        private void EvHalt()
        {
            if (_evSrc != null) _evSrc.Stop();
            if (_evLoopSrc != null) _evLoopSrc.Stop(); // 予約していたループの開始もここで取り消される
            _evPlaying = false;
        }

        /// <summary>曲の頭から position 秒の所から鳴らし始める。</summary>
        private void EvStart(EventBgmTrack t, float position)
        {
            var c = EvLoad(t);
            if (c == null || c.Whole == null) return;
            EvHalt();
            var main = EvSource(ref _evSrc, false);
            if (t.Loops && c.Intro != null && c.Loop != null)
            {
                var loop = EvSource(ref _evLoopSrc, true);
                float ls = (float)t.LoopStart, ll = (float)(t.LoopEnd - t.LoopStart);
                if (position < ls)
                {
                    main.clip = c.Intro;
                    main.time = Mathf.Clamp(position, 0f, c.Intro.length - 0.001f);
                    main.Play();
                    loop.clip = c.Loop;
                    loop.time = 0f;
                    loop.PlayScheduled(AudioSettings.dspTime + (ls - position)); // 入場の終わりにぴったり続ける
                }
                else
                {
                    loop.clip = c.Loop;
                    loop.time = Mathf.Clamp((position - ls) % ll, 0f, c.Loop.length - 0.001f);
                    loop.Play();
                }
            }
            else
            {
                main.clip = c.Whole;
                main.time = Mathf.Clamp(position, 0f, c.Whole.length - 0.001f);
                main.Play();
            }
            _evPlaying = true;
            _evStartPos = position;
            _evStartedAt = Time.unscaledTime;
        }

        /// <summary>鳴っている位置 (曲の頭からの秒。画面の時刻と比べるため)。</summary>
        private float EvPosition(EventBgmTrack t)
        {
            if (!_evPlaying) return _evStartPos;
            if (t.Loops && _evLoopSrc != null && _evLoopSrc.isPlaying) return (float)t.LoopStart + _evLoopSrc.time;
            if (_evSrc != null && _evSrc.isPlaying) return _evSrc.time;
            return _evStartPos + (Time.unscaledTime - _evStartedAt);
        }

        /// <summary>
        /// 専用 BGM を、画面の演出の時刻 position (曲の頭からの秒) に合わせて鳴らす (毎フレーム呼んでよい)。
        /// advancing = ゲームの時間が進んでいる。進んでいないあいだは止め、進んだらその位置から続ける。
        /// allowResync = false なら、ずれても鳴らし直さない (倍速のあいだ。画面だけ速く進むので)。
        /// 別の曲を渡したら、前の曲は止めて切り替える。
        /// </summary>
        public void EventBgm(string cue, float position, bool advancing, bool allowResync)
        {
            Setup();
            var t = BgmCatalog.FindEvent(cue);
            if (t == null || t.Overlay) return;
            if (_evCue != cue)
            {
                EvHalt();
                _evCue = cue;
                EventBgmLog.Insert(0, cue);
                if (EventBgmLog.Count > 8) EventBgmLog.RemoveAt(EventBgmLog.Count - 1);
            }
            _evFadeTarget = 1f;
            _evFadeSeconds = 0.05f;
            if (!advancing)
            {
                if (_evPlaying) { _evStartPos = EvPosition(t); EvHalt(); }
                return;
            }
            if (!_evPlaying) { EvStart(t, position); return; }
            if (allowResync && Mathf.Abs(EvPosition(t) - position) > ResyncSeconds) EvStart(t, position);
            else if (!t.Loops && _evSrc != null && !_evSrc.isPlaying) _evPlaying = false; // 前兆は 1 回だけ。鳴り終わったら次を待つ
        }

        /// <summary>専用 BGM をやめる。fadeSeconds 秒で小さくして止め、本編の BGM を戻す。</summary>
        public void EventBgmStop(float fadeSeconds)
        {
            _evFadeTarget = 0f;
            _evFadeSeconds = Mathf.Max(0.02f, fadeSeconds);
            if (fadeSeconds <= 0.001f) { EvHalt(); _evFade = 0f; _evCue = null; }
        }

        /// <summary>信号を送った音 (33・66・100% に届いたとき 1 回)。BGM を止めずに重ねて鳴らす。</summary>
        public void PlayEventOverlay(string cue)
        {
            Setup();
            StartBgm();
            var t = BgmCatalog.FindEvent(cue);
            if (t == null) return;
            EventBgmLog.Insert(0, cue);
            if (EventBgmLog.Count > 8) EventBgmLog.RemoveAt(EventBgmLog.Count - 1);
            float slider = SendUsesSeVolume ? SeVolume : BgmVolume;
            if (slider <= 0f || (SendUsesSeVolume && !SeEnabled)) return;
            var c = EvLoad(t);
            if (c == null || c.Whole == null) return;
            var src = EvSource(ref _evSendSrc, false);
            src.Stop();
            src.clip = c.Whole;
            src.volume = Gain(slider) * (SendUsesSeVolume ? 1f : MusicLevel) * t.Level;
            src.Play();
        }

        /// <summary>毎フレーム (Update から): 専用 BGM の音量と、本編の BGM を下げる量。</summary>
        private void UpdateEventBgm()
        {
            float dt = Time.unscaledDeltaTime;
            _evFade = Mathf.MoveTowards(_evFade, _evFadeTarget, dt / Mathf.Max(0.02f, _evFadeSeconds));
            var t = _evCue != null ? BgmCatalog.FindEvent(_evCue) : null;
            float vol = t == null ? 0f : Gain(BgmVolume) * MusicLevel * t.Level * _evFade;
            if (_evSrc != null) _evSrc.volume = vol;
            if (_evLoopSrc != null) _evLoopSrc.volume = vol;
            if (_evFadeTarget <= 0f && _evFade <= 0f && _evCue != null)
            {
                EvHalt();
                _evCue = null;
            }
            // 本編の BGM: 専用 BGM を鳴らす (鳴らすと決めている) あいだ下げる。止めたら 1.5 秒で戻す
            float duckTarget = _evCue != null && _evFadeTarget > 0f ? 0f : 1f;
            float speed = duckTarget < _evDuckCur ? 1f / DuckDownSeconds : 1f / DuckUpSeconds;
            _evDuckCur = Mathf.MoveTowards(_evDuckCur, duckTarget, dt * speed);
            if (_evSendSrc != null && _evSendSrc.isPlaying)
            {
                var st = BgmCatalog.FindEvent(BgmCatalog.TowerSend);
                float slider = SendUsesSeVolume ? SeVolume : BgmVolume;
                _evSendSrc.volume = Gain(slider) * (SendUsesSeVolume ? 1f : MusicLevel) * (st != null ? st.Level : 1f);
            }
        }
    }
}
