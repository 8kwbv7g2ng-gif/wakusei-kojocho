using UnityEngine;
using WakuseiKojocho.Core;
using WakuseiKojocho.Core.Bgm;

namespace WakuseiKojocho.UnitySide
{
    /// <summary>
    /// イベント専用の BGM (惑星の歌。Issue #358)。設定の曲 (本編の BGM) とは別の再生口で鳴らし、鳴っている間だけ本編の BGM を下げる。
    /// 波形は Resources/Sounds の WAV (.bytes) を AudioClip.Create で作る (ogg を直接読まないのは、WebGL でもループ位置を正確に扱うため)。
    /// 本編の曲は「来た 1 小節 (0〜3.2 秒、1 回だけ)」と「ループ (3.2〜16.0 秒)」の 2 つの clip に分け、
    /// ループ側を PlayScheduled で頭の終わりにつなぐ (Update でのループ巻き戻しは 1 フレームぶんの隙間が出るため)。
    /// </summary>
    public sealed partial class GameAudio
    {
        private AudioSource _evOmen, _evIntro, _evLoop;
        private AudioClip _evOmenClip, _evIntroClip, _evLoopClip;
        private float _evFadeLeft, _evFadeTotal; // 0 なら消している最中ではない
        private float _evDuckCur = 1f;
        private bool _evMainOn;                  // 本編の曲 (来た〜) に入った
        private bool _evOn;                      // 惑星の歌の曲を鳴らしている (前兆から終わりまで)

        /// <summary>確かめ用: 鳴らした歌の曲の記録 (新しい順に 8 つまで。音量 0 でも記録する)。</summary>
        public readonly System.Collections.Generic.List<string> EventBgmLog = new System.Collections.Generic.List<string>();

        /// <summary>惑星の歌の曲を鳴らしているか (前兆から消えるまで)。</summary>
        public bool PlanetSongPlaying => _evOn;

        private void EvLog(string s)
        {
            EventBgmLog.Insert(0, s);
            if (EventBgmLog.Count > 8) EventBgmLog.RemoveAt(EventBgmLog.Count - 1);
        }

        private AudioClip EvClip(string name, double fromSec, double toSec, string clipName)
        {
            var asset = Resources.Load<TextAsset>(CountdownSound.Folder + name);
            if (asset == null) return null;
            AudioClip clip = null;
            if (WavPcm.TryDecode(asset.bytes, out var data, out int ch, out int rate) && data.Length > 0)
            {
                int total = data.Length / ch;
                int to = toSec < 0 ? total : Mathf.Min(Mathf.RoundToInt((float)(toSec * rate)), total);
                int from = Mathf.Clamp(Mathf.RoundToInt((float)(fromSec * rate)), 0, to);
                var part = new float[(to - from) * ch];
                System.Array.Copy(data, from * ch, part, 0, part.Length);
                if (part.Length > 0)
                {
                    clip = AudioClip.Create(clipName, part.Length / ch, ch, rate, false);
                    if (clip != null) clip.SetData(part, 0);
                }
            }
            Resources.UnloadAsset(asset);
            return clip;
        }

        private AudioSource EvSource(ref AudioSource src)
        {
            if (src != null) return src;
            src = gameObject.AddComponent<AudioSource>();
            src.playOnAwake = false;
            src.spatialBlend = 0f;
            return src;
        }

        /// <summary>曲の波形を先に作っておく (前兆のはじまりで呼ぶ。来たときに止まらないように)。</summary>
        public void PreparePlanetSong()
        {
            Setup();
            if (_evOmenClip == null) _evOmenClip = EvClip(PlanetSongBgm.Omen, 0, -1, "ps_omen");
            if (_evIntroClip == null || _evLoopClip == null)
            {
                _evIntroClip = EvClip(PlanetSongBgm.Main, 0, PlanetSongBgm.LoopStart, "ps_intro");
                _evLoopClip = EvClip(PlanetSongBgm.Main, PlanetSongBgm.LoopStart, -1, "ps_loop");
            }
        }

        private void EvStopAll()
        {
            if (_evOmen != null) _evOmen.Stop();
            if (_evIntro != null) _evIntro.Stop();
            if (_evLoop != null) _evLoop.Stop();
        }

        /// <summary>前兆の曲を from 秒目から鳴らす (読み直しで前兆の途中から再開するときは from が 0 でない)。</summary>
        public void PlayPlanetSongOmen(float from)
        {
            PreparePlanetSong();
            EvLog("omen");
            EvStopAll();
            _evFadeLeft = 0f;
            _evOn = true;
            _evMainOn = false;
            if (_evOmenClip == null) return;
            var src = EvSource(ref _evOmen);
            src.clip = _evOmenClip;
            src.loop = false;
            src.timeSamples = Mathf.Clamp(Mathf.RoundToInt(from * _evOmenClip.frequency), 0, Mathf.Max(0, _evOmenClip.samples - 1));
            src.volume = EvVolume(PlanetSongBgm.OmenLevel);
            src.Play();
        }

        /// <summary>
        /// 本編の曲を、来てから elapsed 秒目から鳴らす (0 なら頭から。前兆の曲の余韻は止めずに重ねる)。
        /// 3.2 秒より先ならループだけを鳴らす (読み直しで効いている途中から入るとき)。
        /// </summary>
        public void PlayPlanetSongMain(float elapsed)
        {
            PreparePlanetSong();
            EvLog("main");
            if (_evIntro != null) _evIntro.Stop();
            if (_evLoop != null) _evLoop.Stop();
            _evFadeLeft = 0f;
            _evOn = true;
            _evMainOn = true;
            if (_evIntroClip == null || _evLoopClip == null) return;
            float vol = EvVolume(PlanetSongBgm.MainLevel);
            var loop = EvSource(ref _evLoop);
            loop.clip = _evLoopClip;
            loop.loop = true;
            loop.volume = vol;
            if (elapsed < (float)PlanetSongBgm.LoopStart)
            {
                var intro = EvSource(ref _evIntro);
                intro.clip = _evIntroClip;
                intro.loop = false;
                intro.volume = vol;
                intro.timeSamples = Mathf.Clamp(Mathf.RoundToInt(Mathf.Max(0f, elapsed) * _evIntroClip.frequency), 0, Mathf.Max(0, _evIntroClip.samples - 1));
                double start = AudioSettings.dspTime + 0.05; // 2 つを同じ時刻で始め、ループは頭の終わりにつなぐ
                double introLen = (double)(_evIntroClip.samples - intro.timeSamples) / _evIntroClip.frequency;
                intro.PlayScheduled(start);
                loop.PlayScheduled(start + introLen);
            }
            else
            {
                float pos = (float)PlanetSongBgm.MainPosition(elapsed) - (float)PlanetSongBgm.LoopStart;
                loop.timeSamples = Mathf.Clamp(Mathf.RoundToInt(pos * _evLoopClip.frequency), 0, Mathf.Max(0, _evLoopClip.samples - 1));
                loop.Play();
            }
        }

        /// <summary>歌の曲を fadeSeconds かけて消す (終わり ③ は 1.5 秒、前兆をやめたときは 0.3 秒)。0 以下ならすぐ止める。</summary>
        public void StopPlanetSong(float fadeSeconds)
        {
            if (!_evOn) return;
            EvLog(fadeSeconds > 0.5f ? "end" : "cut");
            if (fadeSeconds <= 0f) { EvFinish(); return; }
            _evFadeLeft = _evFadeTotal = fadeSeconds;
        }

        private void EvFinish()
        {
            EvStopAll();
            _evOn = false;
            _evFadeLeft = 0f;
            // 波形は使い終わったら捨てる (2.8MB + 1.3MB の WAV から作った clip。何度も鳴らさない)
            if (_evOmenClip != null) { Destroy(_evOmenClip); _evOmenClip = null; }
            if (_evIntroClip != null) { Destroy(_evIntroClip); _evIntroClip = null; }
            if (_evLoopClip != null) { Destroy(_evLoopClip); _evLoopClip = null; }
        }

        private float EvVolume(double level) => Gain(BgmVolume) * MusicLevel * (float)level * (_held ? 0f : 1f);

        /// <summary>毎フレーム (Update から): 音量の追いかけ・消える動き・前兆の曲が終わったあとの片づけ・本編の BGM を下げる量。</summary>
        private void UpdateEventBgm()
        {
            float duckTarget = _evOn ? (float)PlanetSongBgm.MainBgmDuck : 1f;
            _evDuckCur += (duckTarget - _evDuckCur) * Mathf.Min(1f, Time.unscaledDeltaTime * (_evOn ? 3f : 1.5f)); // 下げるのは約 0.3 秒、戻すのはゆっくり
            if (!_evOn) return;
            float k = 1f;
            if (_evFadeLeft > 0f)
            {
                _evFadeLeft -= Time.unscaledDeltaTime;
                if (_evFadeLeft <= 0f) { EvFinish(); return; }
                k = _evFadeLeft / _evFadeTotal;
            }
            if (_evOmen != null && _evOmen.isPlaying) _evOmen.volume = EvVolume(PlanetSongBgm.OmenLevel) * k;
            float v = EvVolume(PlanetSongBgm.MainLevel) * k;
            if (_evIntro != null) _evIntro.volume = v;
            if (_evLoop != null) _evLoop.volume = v;
            // 本編に移らないまま前兆の曲が鳴り終わったら (7.2 秒) 片づける
            if (!_evMainOn && _evFadeLeft <= 0f && (_evOmen == null || !_evOmen.isPlaying)) EvFinish();
        }
    }
}
