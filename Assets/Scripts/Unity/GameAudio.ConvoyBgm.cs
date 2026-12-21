using UnityEngine;
using WakuseiKojocho.Core;
using WakuseiKojocho.Core.Bgm;
using WakuseiKojocho.Core.Line;

namespace WakuseiKojocho.UnitySide
{
    /// <summary>
    /// 商船団の専用 BGM 3 曲 (Issue #266)。惑星の歌 (GameAudio.EventBgm.cs) と同じ作り: 設定の曲とは別の再生口で鳴らし、鳴っている間だけ本編の BGM を下げる。
    /// 本編の曲は「来た 2.0 秒 (1 回だけ)」と「ループ (2.0〜18.0 秒)」の 2 つの clip に分け、ループ側を PlayScheduled で頭の終わりにつなぐ。
    /// 時間が止まっている間 (店・メニューを開いている・倍速) は Pause し、経過とのずれが大きければ頭から取り直す (TickConvoy)。
    /// ほかの曲との優先: 商船団が来たら惑星の歌の曲は 0.5 秒で消す (画面の効果は残る。仮。仕様の決めてほしいこと 5)。
    /// </summary>
    public sealed partial class GameAudio
    {
        private AudioSource _cvOmen, _cvIntro, _cvLoop, _cvDeal;
        private AudioClip _cvOmenClip, _cvIntroClip, _cvLoopClip, _cvDealClip;
        private float _cvFadeLeft, _cvFadeTotal;   // 0 なら全体を消している最中ではない
        private float _cvMainFadeLeft, _cvMainFadeTotal; // 本編だけを小さくしている最中
        private float _cvDuckCur = 1f;
        private float _cvMainPos;                   // 本編を鳴らし始めてからの秒 (止まっている間は進まない)
        private bool _cvOn, _cvMainOn, _cvPaused;

        public bool ConvoyPlaying => _cvOn;

        /// <summary>曲の波形を先に作っておく (前兆のはじまりで呼ぶ。来たときに止まらないように)。</summary>
        public void PrepareConvoy()
        {
            Setup();
            if (_cvOmenClip == null) _cvOmenClip = EvClip(ConvoyBgm.Omen, 0, -1, "cv_omen");
            if (_cvIntroClip == null || _cvLoopClip == null)
            {
                _cvIntroClip = EvClip(ConvoyBgm.Main, 0, ConvoyBgm.LoopStart, "cv_intro");
                _cvLoopClip = EvClip(ConvoyBgm.Main, ConvoyBgm.LoopStart, -1, "cv_loop");
            }
            if (_cvDealClip == null) _cvDealClip = EvClip(ConvoyBgm.Deal, 0, -1, "cv_deal");
        }

        private void CvStopAll()
        {
            if (_cvOmen != null) _cvOmen.Stop();
            if (_cvIntro != null) _cvIntro.Stop();
            if (_cvLoop != null) _cvLoop.Stop();
            if (_cvDeal != null) _cvDeal.Stop();
        }

        /// <summary>前兆の曲を from 秒目から鳴らす (読み直しは前兆の途中から)。</summary>
        public void PlayConvoyOmen(float from)
        {
            PrepareConvoy();
            if (_evOn) StopPlanetSong(0.5f);
            CvStopAll();
            _cvFadeLeft = _cvMainFadeLeft = 0f;
            _cvOn = true;
            _cvMainOn = false;
            _cvPaused = false;
            if (_cvOmenClip == null) return;
            var src = EvSource(ref _cvOmen);
            src.clip = _cvOmenClip;
            src.loop = false;
            src.timeSamples = Mathf.Clamp(Mathf.RoundToInt(from * _cvOmenClip.frequency), 0, Mathf.Max(0, _cvOmenClip.samples - 1));
            src.volume = EvVolume(ConvoyBgm.OmenLevel);
            src.Play();
        }

        /// <summary>本編の曲を、来てから elapsed 秒目から鳴らす (前兆の曲の余韻は止めずに重ねる)。2.0 秒より先ならループだけ。</summary>
        public void PlayConvoyMain(float elapsed)
        {
            PrepareConvoy();
            if (_evOn) StopPlanetSong(0.5f);
            if (_cvIntro != null) _cvIntro.Stop();
            if (_cvLoop != null) _cvLoop.Stop();
            _cvFadeLeft = _cvMainFadeLeft = 0f;
            _cvOn = true;
            _cvMainOn = true;
            _cvPaused = false;
            _cvMainPos = Mathf.Max(0f, elapsed);
            if (_cvIntroClip == null || _cvLoopClip == null) return;
            float vol = EvVolume(ConvoyBgm.MainLevel);
            var loop = EvSource(ref _cvLoop);
            loop.clip = _cvLoopClip;
            loop.loop = true;
            loop.volume = vol;
            if (elapsed < (float)ConvoyBgm.LoopStart)
            {
                var intro = EvSource(ref _cvIntro);
                intro.clip = _cvIntroClip;
                intro.loop = false;
                intro.volume = vol;
                intro.timeSamples = Mathf.Clamp(Mathf.RoundToInt(Mathf.Max(0f, elapsed) * _cvIntroClip.frequency), 0, Mathf.Max(0, _cvIntroClip.samples - 1));
                double start = AudioSettings.dspTime + 0.05;
                double introLen = (double)(_cvIntroClip.samples - intro.timeSamples) / _cvIntroClip.frequency;
                intro.PlayScheduled(start);
                loop.PlayScheduled(start + introLen);
            }
            else
            {
                float pos = (float)ConvoyShow.MainPosition(elapsed) - (float)ConvoyBgm.LoopStart;
                loop.timeSamples = Mathf.Clamp(Mathf.RoundToInt(pos * _cvLoopClip.frequency), 0, Mathf.Max(0, _cvLoopClip.samples - 1));
                loop.Play();
            }
        }

        /// <summary>取引成立の曲を 1 回鳴らし、同時に本編を 3 秒で小さくする。</summary>
        public void PlayConvoyDeal()
        {
            PrepareConvoy();
            _cvOn = true;
            FadeConvoyMain((float)ConvoyBgm.DealMainFadeSeconds);
            if (_cvDealClip == null) return;
            var src = EvSource(ref _cvDeal);
            src.clip = _cvDealClip;
            src.loop = false;
            src.timeSamples = 0;
            src.volume = EvVolume(ConvoyBgm.DealLevel);
            src.Play();
        }

        /// <summary>本編だけを sec 秒で小さくして止める (出発。取引成立の曲は残る)。</summary>
        public void FadeConvoyMain(float sec)
        {
            if (!_cvOn) return;
            if (sec <= 0f) { if (_cvIntro != null) _cvIntro.Stop(); if (_cvLoop != null) _cvLoop.Stop(); _cvMainOn = false; return; }
            _cvMainFadeLeft = _cvMainFadeTotal = sec;
        }

        /// <summary>曲ぜんぶを fade 秒で消す (前兆をやめた・脱出)。0 以下ならすぐ。</summary>
        public void StopConvoy(float fade)
        {
            if (!_cvOn) return;
            if (fade <= 0f) { CvFinish(); return; }
            _cvFadeLeft = _cvFadeTotal = fade;
        }

        /// <summary>
        /// 毎フレーム (画面から): run = false なら一時停止 (店・メニュー・倍速で時間が止まっている)。
        /// wantElapsed が 0 以上なら本編の「来てから」の経過で、鳴っている位置とのずれが 0.4 秒を超えたら取り直す。
        /// </summary>
        public void TickConvoy(float wantElapsed, bool run)
        {
            if (!_cvOn) return;
            if (run == _cvPaused)
            {
                _cvPaused = !run;
                foreach (var s in new[] { _cvOmen, _cvIntro, _cvLoop })
                {
                    if (s == null) continue;
                    if (_cvPaused) s.Pause(); else s.UnPause();
                }
            }
            if (run && _cvMainOn && wantElapsed >= 0f && _cvMainFadeLeft <= 0f && _cvFadeLeft <= 0f && Mathf.Abs(_cvMainPos - wantElapsed) > 0.4f)
                PlayConvoyMain(wantElapsed);
        }

        private void CvFinish()
        {
            CvStopAll();
            _cvOn = _cvMainOn = _cvPaused = false;
            _cvFadeLeft = _cvMainFadeLeft = 0f;
            if (_cvOmenClip != null) { Destroy(_cvOmenClip); _cvOmenClip = null; }
            if (_cvIntroClip != null) { Destroy(_cvIntroClip); _cvIntroClip = null; }
            if (_cvLoopClip != null) { Destroy(_cvLoopClip); _cvLoopClip = null; }
            if (_cvDealClip != null) { Destroy(_cvDealClip); _cvDealClip = null; }
        }

        /// <summary>毎フレーム (Update から): 音量の追いかけ・消える動き・本編の BGM を下げる量。</summary>
        private void UpdateConvoyBgm()
        {
            float duckTarget = _cvOn ? (float)ConvoyBgm.MainBgmDuck : 1f;
            _cvDuckCur += (duckTarget - _cvDuckCur) * Mathf.Min(1f, Time.unscaledDeltaTime * (_cvOn ? 3f : 1.5f));
            if (!_cvOn) return;
            float dt = Time.unscaledDeltaTime;
            if (_cvMainOn && !_cvPaused) _cvMainPos += dt;
            float k = 1f;
            if (_cvFadeLeft > 0f)
            {
                _cvFadeLeft -= dt;
                if (_cvFadeLeft <= 0f) { CvFinish(); return; }
                k = _cvFadeLeft / _cvFadeTotal;
            }
            float mk = 1f;
            if (_cvMainFadeLeft > 0f)
            {
                _cvMainFadeLeft -= dt;
                if (_cvMainFadeLeft <= 0f) { if (_cvIntro != null) _cvIntro.Stop(); if (_cvLoop != null) _cvLoop.Stop(); _cvMainOn = false; _cvMainFadeLeft = 0f; mk = 0f; }
                else mk = _cvMainFadeLeft / _cvMainFadeTotal;
            }
            if (_cvOmen != null && _cvOmen.isPlaying) _cvOmen.volume = EvVolume(ConvoyBgm.OmenLevel) * k;
            float v = EvVolume(ConvoyBgm.MainLevel) * k * mk;
            if (_cvIntro != null) _cvIntro.volume = v;
            if (_cvLoop != null) _cvLoop.volume = v;
            if (_cvDeal != null && _cvDeal.isPlaying) _cvDeal.volume = EvVolume(ConvoyBgm.DealLevel) * k;
            // どれも鳴っていなければ片づける (前兆の曲が鳴り終わったあと本編に移らなかったとき・出発の曲が終わったあと)
            if (!_cvPaused && !_cvMainOn && _cvFadeLeft <= 0f
                && (_cvOmen == null || !_cvOmen.isPlaying) && (_cvDeal == null || !_cvDeal.isPlaying)
                && (_cvIntro == null || !_cvIntro.isPlaying) && (_cvLoop == null || !_cvLoop.isPlaying)) CvFinish();
        }
    }
}
