using System.Collections.Generic;
using UnityEngine;
using WakuseiKojocho.Core.Bgm;

namespace WakuseiKojocho.UnitySide
{
    /// <summary>闇市の曲の場面 (<see cref="GameAudio.BlackmarketBgm"/>)。</summary>
    public enum BmBgmState
    {
        /// <summary>闇市はいない (ふだんの曲)。</summary>
        None,
        /// <summary>前兆＋前ぶれ (曲 11。前兆の頭からの秒で位置を合わせる)。</summary>
        Approach,
        /// <summary>店の中 (曲 12。ループ)。</summary>
        Shop,
    }

    /// <summary>
    /// 闇市の BGM の切り替え (Issue #271 の決定 8・9・10。Tools/design-mock-blackmarket-fx/spec.md の「音（BGM）」の「切り替え」)。
    /// - 前兆の頭: ふだんの曲を 1.5 秒で消し、11 を 0.6 秒で出す
    /// - 「品物を見る」: 11 を 0.8 秒で消しながら 12 を 0.8 秒で出す
    /// - 「店を出る」「あとで」「消えた」: 1.5 秒で消し、ふだんの曲を 0.6 秒で戻す (ふだんの曲は止めず裏で進めておく)
    /// 曲 11・12 は設定の曲リストには出ない (BgmUse.Event)。酸素ラスト 1 分の急ぎ版 (1.25 倍) は掛けない。
    /// 位置は画面の演出の時刻 (前兆の頭からの秒) に合わせる。ポップアップで時間が止まっている間は鳴らさず止める (6.0 秒の一撃が閃光と同時に鳴るように)。
    /// </summary>
    public sealed partial class GameAudio
    {
        public const float BmOutSeconds = 1.5f, BmInSeconds = 0.6f, BmSwapSeconds = 0.8f;
        /// <summary>曲の位置が演出の時刻からこれ以上ずれたら、時刻に合わせ直す (秒)。倍速のときに細かく飛ばさない。</summary>
        private const float BmDriftSeconds = 1.0f;

        private readonly Dictionary<string, AudioClip> _eventClips = new Dictionary<string, AudioClip>();
        private AudioSource _bmApproach, _bmShop;
        private float _bmApproachVol, _bmShopVol, _bmApproachTarget, _bmShopTarget;
        private float _bmApproachRate = 1f / BmInSeconds, _bmShopRate = 1f / BmInSeconds;
        private float _bmDuck = 1f, _bmDuckTarget = 1f, _bmDuckRate = 1f / BmInSeconds;
        private BmBgmState _bmState;
        private float _bmTau, _bmLastTau = -1f;
        private int _bmStillFrames;
        private bool _bmApproachPlaying, _bmShopPlaying;

        /// <summary>曲 11・12 を先に作っておく (作るのに数秒かかる。惑星 1 以降は闇市が来うるので、遊び始めてから呼ぶ)。</summary>
        public void PrepareBlackmarketBgm()
        {
            Setup();
            Want(BgmCatalog.BlackmarketApproachId);
            Want(BgmCatalog.BlackmarketShopId);
        }

        /// <summary>11 が出来ていて、すぐ鳴らせるか。</summary>
        public bool BlackmarketBgmReady => _eventClips.ContainsKey(BgmCatalog.BlackmarketApproachId) && _eventClips.ContainsKey(BgmCatalog.BlackmarketShopId);

        /// <summary>
        /// 毎フレーム (闇市の演出から): いまの場面と、前兆の頭からの秒 (Approach のとき。Shop・None では使わない)。
        /// 曲が出来ていなければ、出来るまでふだんの曲を消さずに待つ (出来たら演出の時刻の位置から鳴らす)。
        /// </summary>
        public void BlackmarketBgm(BmBgmState state, float tau)
        {
            Setup();
            if (_scene != BgmScene.Game) state = BmBgmState.None; // タイトル・脱出の曲は邪魔しない
            _bmTau = tau;
            if (state == BmBgmState.Approach)
            {
                Want(BgmCatalog.BlackmarketApproachId, front: true);
                Want(BgmCatalog.BlackmarketShopId);
            }
            else if (state == BmBgmState.Shop) Want(BgmCatalog.BlackmarketShopId, front: true);
            _bmState = state;
        }

        private AudioSource BmSource(ref AudioSource src, bool loop)
        {
            if (src != null) return src;
            src = gameObject.AddComponent<AudioSource>();
            if (src != null)
            {
                src.playOnAwake = false;
                src.loop = loop;
                src.spatialBlend = 0f;
                src.volume = 0f;
            }
            return src;
        }

        private static float Toward(float cur, float target, float rate, float dt)
        {
            float step = rate * dt;
            return cur < target ? Mathf.Min(target, cur + step) : Mathf.Max(target, cur - step);
        }

        /// <summary>毎フレーム (Update から)。目標の音量へなめらかに動かし、曲の再生・停止・位置合わせをする。</summary>
        private void UpdateBlackmarketBgm(float dt)
        {
            bool haveApproach = _eventClips.TryGetValue(BgmCatalog.BlackmarketApproachId, out var c11) && c11 != null;
            bool haveShop = _eventClips.TryGetValue(BgmCatalog.BlackmarketShopId, out var c12) && c12 != null;
            float aT = 0, sT = 0, duck = 1;
            float aRate = 1f / BmOutSeconds, sRate = 1f / BmOutSeconds;
            switch (_bmState)
            {
                case BmBgmState.Approach:
                    // 11 が出来るまでは、ふだんの曲を消さずに待つ
                    if (haveApproach) { aT = 1; duck = 0; aRate = 1f / BmInSeconds; }
                    break;
                case BmBgmState.Shop:
                    if (haveShop) { sT = 1; duck = 0; sRate = 1f / BmSwapSeconds; aRate = 1f / BmSwapSeconds; }
                    break;
                default:
                    break;
            }
            // 消えるとき (None へ戻る) はふだんの曲を 0.6 秒で戻す。出るとき・入れ替えるときの速さは上で決めた
            float duckRate = duck < _bmDuck ? 1f / BmOutSeconds : 1f / BmInSeconds;
            _bmApproachTarget = aT; _bmShopTarget = sT; _bmApproachRate = aRate; _bmShopRate = sRate;
            _bmDuckTarget = duck; _bmDuckRate = duckRate;

            _bmApproachVol = Toward(_bmApproachVol, _bmApproachTarget, _bmApproachRate, dt);
            _bmShopVol = Toward(_bmShopVol, _bmShopTarget, _bmShopRate, dt);
            _bmDuck = Toward(_bmDuck, _bmDuckTarget, _bmDuckRate, dt);

            // 演出の時間が止まっている (ポップアップなど) あいだは 11 も止める
            if (_bmState == BmBgmState.Approach)
            {
                _bmStillFrames = Mathf.Approximately(_bmTau, _bmLastTau) ? _bmStillFrames + 1 : 0;
                _bmLastTau = _bmTau;
            }
            else { _bmStillFrames = 0; _bmLastTau = -1f; }
            bool hold = _bmStillFrames >= 3;

            float master = _held ? 0f : Gain(BgmVolume) * MusicLevel;
            DriveBmSource(ref _bmApproach, false, c11, BgmCatalog.BlackmarketApproachId, ref _bmApproachPlaying,
                _bmApproachVol, master, _bmState == BmBgmState.Approach, hold, _bmTau);
            DriveBmSource(ref _bmShop, true, c12, BgmCatalog.BlackmarketShopId, ref _bmShopPlaying,
                _bmShopVol, master, _bmState == BmBgmState.Shop, false, 0f);
        }

        private void DriveBmSource(ref AudioSource src, bool loop, AudioClip clip, string id, ref bool playing,
            float vol, float master, bool wanted, bool hold, float tau)
        {
            if (clip == null) return;
            if (vol <= 0.0005f && !wanted)
            {
                if (playing && src != null) { src.Stop(); }
                playing = false;
                if (src != null) src.volume = 0f;
                return;
            }
            var s = BmSource(ref src, loop);
            if (s == null) return;
            if (!playing && wanted)
            {
                s.clip = clip;
                s.loop = loop;
                s.time = loop ? 0f : Mathf.Clamp(tau, 0f, Mathf.Max(0f, clip.length - 0.05f));
                s.volume = 0f;
                s.Play();
                playing = true;
            }
            if (!playing) { s.volume = 0f; return; }
            if (!loop && wanted)
            {
                if (hold) { if (s.isPlaying) s.Pause(); s.time = Mathf.Clamp(tau, 0f, Mathf.Max(0f, clip.length - 0.05f)); }
                else
                {
                    if (!s.isPlaying && s.time < clip.length - 0.1f) s.UnPause();
                    if (Mathf.Abs(s.time - tau) > BmDriftSeconds) s.time = Mathf.Clamp(tau, 0f, Mathf.Max(0f, clip.length - 0.05f));
                }
            }
            s.volume = vol * master;
        }
    }
}
