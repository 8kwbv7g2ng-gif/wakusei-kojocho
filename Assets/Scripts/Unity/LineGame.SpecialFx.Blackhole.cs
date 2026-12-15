using TMPro;
using UnityEngine;
using UnityEngine.UI;
using WakuseiKojocho.Core.Line;
using S = WakuseiKojocho.UnitySide.ConsoleSkin;

namespace WakuseiKojocho.UnitySide
{
    /// <summary>
    /// ブラックホールの専用演出の数値 (Issue #272。仕様 Tools/design-mock-blackhole-fx/spec.md。数値はモックの仮置きのまま)。
    /// 秒は場面の始まりから。px は 1920×1080 の基準の大きさ。
    /// </summary>
    internal static class BlackholeFxDefs
    {
        // ---- 核の置き場所 (仮: 左から 1264px・上から 720px = 右から 656px・下から 360px。右のステータスにも工程の列にも重ならない) ----
        public const float CoreFromRight = 656f, CoreFromBottom = 360f;
        /// <summary>核の半径 (1.0 倍のとき)。</summary>
        public const float CoreRadius = 72f;

        // ---- ① 前ぶれ (5 秒。秒数は Core の前ぶれの窓に合わせる) ----
        public const float OpenSeconds = 0.9f;        // 核が開く
        public const float GrowOpen = 0.3f, GrowNotice = 0.7f; // 開いたとき → 前ぶれの終わり
        public const float RingEvery = 1.3f;          // 輪が 1 本増える間隔
        public const int RingMax = 4;
        public const int StreaksFrom = 6, StreaksTo = 18;
        public const int OrbitFrom = 10, OrbitTo = 22;
        public const float BracketFrom = 1.2f, TetherFrom = 1.6f, TetherFadeIn = 1f, TetherNotice = 0.2f;
        public const float SagPerGrow = 1.5f;         // 工場が核の方向へ沈む (px。核の大きさに比例)
        public const float ToneFrom = 0.05f, ToneTo = 0.11f; // 暗い覆い (黒の濃さ)
        public const float EntranceWaveSeconds = 1.1f, EntranceWaveFrom = 40f, EntranceWaveTo = 760f;
        public const float EntranceBracketSeconds = 1.1f, EntranceScanSeconds = 0.8f;

        // ---- ② 札 (「設備を守る」待ち) ----
        public const float GrowPlate = 1.0f, PlateGrowSeconds = 0.6f;
        public const int StreaksPlate = 18, OrbitPlate = 26;
        public const float SagPlate = 2f, TonePlate = 0.11f, TetherPlate = 0.3f;

        // ---- ④ 逃げ切った ----
        public const float OkShrinkSeconds = 0.6f, OkRingFadeSeconds = 1.3f, OkRingSpread = 2.2f, OkOutSeconds = 1f;
        public const float OkWaveSeconds = 0.9f, OkWaveTo = 820f;
        public const float OkFlashFrom = 0.35f, OkFlashTo = 1.0f, OkFlash = 0.12f;
        public const float OkSagBackSeconds = 0.5f, OkToneSeconds = 0.8f;
        public const float OkEnd = 1.3f;

        // ---- ⑤ 吸い込まれた ----
        public const float NgFlash = 0.16f, NgFlashSeconds = 0.5f;
        public const float NgShake = 6f, NgShakeSeconds = 0.55f;
        public const float NgPulse = 1.22f, NgPulseSeconds = 0.3f;
        public const float NgWhiteSeconds = 0.12f;
        public const int Shards = 14, OrbitFail = 24; // 粒は合計 50 個まで (軌道 36 + 破片 14。失敗のときは軌道を 24 に絞る)
        public const float ShardStart = 0.05f, ShardStagger = 0.035f, ShardTravel = 0.8f, ShardTurns = 3.8f;
        public const float FloatFrom = 0.45f, FloatSeconds = 1.4f, FloatRise = 46f;
        public const float NgShrinkFrom = 0.9f, NgShrinkSeconds = 1f;
        public const float NgFadeFrom = 1.4f, NgFadeSeconds = 0.7f;
        public const float NgSag = 3f, NgTone = 0.14f, NgToneFrom = 1.5f, NgToneSeconds = 0.8f;
        public const float NgEnd = 2.6f;

        // ---- 動きを減らす (動かない絵だけ) ----
        public const float ReducedCore = 0.8f, ReducedTone = 0.10f;
        public const int ReducedRings = 3;

        // ---- 絵の数 ----
        public const int StreakMax = 28, OrbitMax = 36, DiskSpeckles = 260;
        public const float DiskSpinDegPerSec = 40f, DiskSquash = 0.62f;
    }

    /// <summary>
    /// ブラックホールの専用演出 (Issue #272。モック Tools/design-mock-blackhole-fx)。#194 の共通の入場に重ねる。
    ///
    /// - 「引力」を、核 (黒い丸＋金の縁＋金→オレンジ→ティールの粒の円盤。#253 と同じ絵)・点線の輪・外から核へ向かう筋・渦を巻く粒で描く
    /// - ① 前ぶれ: 核が開いて育ち、輪と筋が増える。吸われる工程の列に赤い角、そこから核へ破線。工場が核の方向へ少し沈む
    /// - ③ ミニゲーム (#253) のあいだは枠が画面ほぼいっぱいに出るので、核は描かない
    /// - ④ 逃げ切った: 核が縮んで消え、輪が外へ広がって消える ／ ⑤ 吸い込まれた: 吸われた台が破片になって核へ吸われる
    /// - 演出はどれも raycastTarget = false (タップは下に通る)。ゆれ・沈み込みは工場 (_chain) だけに掛ける
    /// - 「動きを減らす」: 動かない絵 (核・輪 3 本・赤い角・破線・暗い覆い) だけ。光の点滅・画面のゆれの強さに従う
    /// </summary>
    public sealed partial class LineGame
    {
        private enum BhScene { None, Notice, Plate, Ok, Ng }

        private struct BhParams
        {
            public float Grow, Pull, Rings, Spread, Alpha, Sag, Tone, Bracket, Tether;
            public int Streaks, Orbit;
            public bool Out;
        }

        private struct BhStreak { public float Angle, Phase, Period, Length, Width; }
        private struct BhSpeck { public float Angle, Phase, Speed, Size; public bool Square; }
        private struct BhShard { public float Delay, Size, Aspect, Jitter; }

        private sealed class BhBracket
        {
            public readonly Image[] Bars = new Image[8];
            public void Set(Vector2 center, Vector2 size, float len, float thick, Color color)
            {
                int k = 0;
                for (int sx = -1; sx <= 1; sx += 2)
                for (int sy = -1; sy <= 1; sy += 2)
                {
                    var corner = center + new Vector2(sx * size.x * 0.5f, sy * size.y * 0.5f);
                    Place(Bars[k++], corner + new Vector2(-sx * len * 0.5f, -sy * thick * 0.5f), new Vector2(len, thick), color);
                    Place(Bars[k++], corner + new Vector2(-sx * thick * 0.5f, -sy * len * 0.5f), new Vector2(thick, len), color);
                }
            }
            private static void Place(Image img, Vector2 at, Vector2 size, Color c)
            {
                img.rectTransform.anchoredPosition = at;
                img.rectTransform.sizeDelta = size;
                img.color = c;
            }
            public void Show(bool on) { foreach (var b in Bars) if (b.gameObject.activeSelf != on) b.gameObject.SetActive(on); }
        }

        private RectTransform _bhFxRoot, _bhDisk, _bhDiskSpin, _bhLostRt;
        private Image _bhTone, _bhCore, _bhRim, _bhFxHalo, _bhWhite;
        private RawImage _bhTether;
        private TextMeshProUGUI _bhLost;
        private readonly Image[] _bhRings = new Image[BlackholeFxDefs.RingMax];
        private readonly Image[] _bhStreakImgs = new Image[BlackholeFxDefs.StreakMax];
        private readonly Image[] _bhOrbitImgs = new Image[BlackholeFxDefs.OrbitMax];
        private readonly Image[] _bhShardImgs = new Image[BlackholeFxDefs.Shards];
        private readonly Image[] _bhTrailImgs = new Image[BlackholeFxDefs.Shards];
        private readonly BhStreak[] _bhStreaks = new BhStreak[BlackholeFxDefs.StreakMax];
        private readonly BhSpeck[] _bhSpecks = new BhSpeck[BlackholeFxDefs.OrbitMax];
        private readonly BhShard[] _bhShards = new BhShard[BlackholeFxDefs.Shards];
        private BhBracket _bhTargetBk, _bhSlotBk;

        private BhScene _bhScene;
        private float _bhT0, _bhNoticeAt = -1f, _bhClock, _bhAccO, _bhAccS, _bhAccR, _bhAccD;
        /// <summary>工場 (層 1) に掛ける沈み込みとゆれ (LineGame.Fx.cs の AnimateFx が足す)。</summary>
        private Vector2 _bhChainOffset;

        // 吸われる台 (前ぶれでは目印の工程の一番低い台。ミニゲームのあとは吸われた台)。台が消える前の位置を覚えておく
        private string _bhVictimStage;
        private int _bhVictimTier;
        private Vector2 _bhVictimCenter, _bhVictimSize;
        private bool _bhVictimKnown;

        // ミニゲーム (#253) とのつなぎ
        private string _bhLostStage;
        private int _bhLostTier;
        private bool _bhPendingOk, _bhPending;

        // ================= 作る =================

        private void BuildBlackholeFx()
        {
            _bhFxRoot = S.Rect(_spFxRoot, "Blackhole");
            S.Stretch(_bhFxRoot);
            var rng = new System.Random(272); // 毎回同じ並び (モックと同じ考え方)
            float R(float a, float b) => a + (float)rng.NextDouble() * (b - a);

            _bhTone = S.Image(_bhFxRoot, "Tone", null, new Color(0, 0, 0, 0), false);
            S.Stretch(_bhTone.rectTransform);
            _bhTone.raycastTarget = false;

            for (int i = 0; i < _bhStreakImgs.Length; i++)
            {
                _bhStreaks[i] = new BhStreak { Angle = R(0, Mathf.PI * 2), Phase = R(0, 1), Period = R(1.1f, 1.9f), Length = R(120, 260), Width = R(2, 3.5f) };
                _bhStreakImgs[i] = BhImage("Streak", S.FadeLine(), new Vector2(0, 0.5f));
            }

            var tether = S.Rect(_bhFxRoot, "Tether");
            tether.anchorMin = tether.anchorMax = new Vector2(0.5f, 0.5f);
            tether.pivot = new Vector2(0, 0.5f);
            _bhTether = tether.gameObject.AddComponent<RawImage>();
            _bhTether.texture = S.DashLine().texture;
            _bhTether.raycastTarget = false;

            for (int k = 0; k < _bhRings.Length; k++)
            {
                // 輪ごとに 1.0 倍の大きさの半分で作り (太さ 1 → 2 倍に広げて 2px。絵の重さを 1/4 に)、縁の太さをそろえる。
                // 点線の長さはモックの 26+10k / 16+4k に近い本数
                float m = 2f + 1.35f * k;
                int size = Mathf.RoundToInt(BlackholeFxDefs.CoreRadius * m);
                int dashes = Mathf.RoundToInt(Mathf.PI * size * 2f / (42f + 14f * k));
                _bhRings[k] = BhImage("Ring", S.Circle(size, 1f, dashes), new Vector2(0.5f, 0.5f));
            }

            for (int i = 0; i < _bhOrbitImgs.Length; i++)
            {
                _bhSpecks[i] = new BhSpeck { Angle = R(0, Mathf.PI * 2), Phase = R(0, 1), Speed = R(0.8f, 1.25f), Size = R(5, 11), Square = rng.NextDouble() < 0.5 };
                _bhOrbitImgs[i] = BhImage("Speck", null, new Vector2(0.5f, 0.5f));
            }

            // 核: 粒の円盤 (楕円に見えるよう親を縦につぶし、子を回す) → 黒い丸 → 金の縁 → 白い細い輪
            _bhDisk = S.Rect(_bhFxRoot, "Disk");
            _bhDisk.anchorMin = _bhDisk.anchorMax = _bhDisk.pivot = new Vector2(0.5f, 0.5f);
            _bhDisk.localScale = new Vector3(1, BlackholeFxDefs.DiskSquash, 1);
            var spin = BhImage("Spin", DiskSprite(), new Vector2(0.5f, 0.5f));
            spin.rectTransform.SetParent(_bhDisk, false);
            _bhDiskSpin = spin.rectTransform;
            _bhCore = BhImage("Core", S.Disc(), new Vector2(0.5f, 0.5f));
            _bhRim = BhImage("Rim", S.Circle(160, 3f), new Vector2(0.5f, 0.5f));
            _bhFxHalo = BhImage("Halo", S.Circle(176, 2f), new Vector2(0.5f, 0.5f));

            _bhTargetBk = BhBracketNew("TargetBracket");
            _bhSlotBk = BhBracketNew("SlotBracket");

            for (int i = 0; i < _bhShardImgs.Length; i++)
            {
                _bhShards[i] = new BhShard { Delay = i * BlackholeFxDefs.ShardStagger, Size = R(16, 28), Aspect = R(0.6f, 1.2f), Jitter = R(-0.35f, 0.35f) };
                _bhTrailImgs[i] = BhImage("Trail", S.FadeLine(), new Vector2(0, 0.5f));
                _bhShardImgs[i] = BhImage("Shard", null, new Vector2(0.5f, 0.5f));
            }
            _bhWhite = BhImage("White", S.Cut(10), new Vector2(0.5f, 0.5f));
            _bhWhite.type = Image.Type.Sliced;

            _bhLostRt = S.Rect(_bhFxRoot, "Lost");
            _bhLostRt.anchorMin = _bhLostRt.anchorMax = _bhLostRt.pivot = new Vector2(0.5f, 0.5f);
            _bhLostRt.sizeDelta = new Vector2(360, 60);
            _bhLost = L(_bhLostRt, "T", "", 36, S.SlowRed, TextAlignmentOptions.Center);
            S.Stretch(_bhLost.rectTransform);
            _bhLost.raycastTarget = false;
            var sh = _bhLost.gameObject.AddComponent<Shadow>();
            sh.effectColor = new Color(0, 0, 0, 0.85f);
            sh.effectDistance = new Vector2(2, -2);

            _bhFxRoot.gameObject.SetActive(false);
        }

        private Image BhImage(string name, Sprite sprite, Vector2 pivot)
        {
            var img = S.Image(_bhFxRoot, name, sprite, Color.clear, false);
            var rt = img.rectTransform;
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot = pivot;
            img.raycastTarget = false;
            img.gameObject.SetActive(false);
            return img;
        }

        private BhBracket BhBracketNew(string name)
        {
            var b = new BhBracket();
            for (int i = 0; i < b.Bars.Length; i++) b.Bars[i] = BhImage(name, null, new Vector2(0.5f, 0.5f));
            return b;
        }

        /// <summary>核のまわりの粒の円盤 (#253 と同じ: 内側 金 → オレンジ → 外側 ティール の細い粒の帯)。色は ConsoleSkin のもの。</summary>
        private static Sprite DiskSprite()
        {
            const int size = 512;
            var px = new Color32[size * size];
            var rng = new System.Random(253);
            float outer = 1.25f + 2.6f; // 核の半径の何倍まで
            float unit = size / 2f / outer;
            for (int i = 0; i < BlackholeFxDefs.DiskSpeckles; i++)
            {
                float f = Mathf.Pow((float)rng.NextDouble(), 1.5f);
                float a = (float)rng.NextDouble() * Mathf.PI * 2f;
                float s = 2f + (float)rng.NextDouble() * 2f;
                Color c = f < 0.25f ? S.Gold : f < 0.6f ? S.Orange : S.Teal;
                c.a = 0.85f - 0.55f * f;
                float r = unit * (1.25f + 2.6f * f);
                int cx = Mathf.RoundToInt(size / 2f + Mathf.Cos(a) * r), cy = Mathf.RoundToInt(size / 2f + Mathf.Sin(a) * r);
                int h = Mathf.Max(1, Mathf.RoundToInt(s / 2f));
                for (int y = cy - h; y < cy + h; y++)
                for (int x = cx - h; x < cx + h; x++)
                    if (x >= 0 && y >= 0 && x < size && y < size) px[y * size + x] = c;
            }
            return S.Make(px, size, size, Vector4.zero, FilterMode.Bilinear);
        }

        // ================= ミニゲーム (#253) とのつなぎ口 =================

        /// <summary>
        /// 札の「設備を守る」を押して、ミニゲームを始めたとき (StartSpecialGame から)。核は消える (ミニゲームの枠が画面ほぼいっぱいに出るため)。
        /// #253「全員を守れ」を入れるときは、ここから発生の演出 (約 3.8 秒) を始める。
        /// </summary>
        private void BlackholeHoldStarted()
        {
            BhSound(BlackholeSound.Occur); // 前ぶれの音は切り替わる。押した瞬間に発生の音 (3.8 秒)
            _bhLostStage = null;
            _bhLostTier = 0;
            _bhPending = false;
        }

        /// <summary>発生の演出 (約 3.8 秒) を画面のタップで飛ばしたとき、発生の音を 0.06 秒で消す (#253 を入れるときに、飛ばす処理から呼ぶ)。</summary>
        private void BlackholeOccurSkipped()
        {
            if (_audio != null) _audio.StopBlackhole(BlackholeSound.SkipFadeSeconds);
        }

        /// <summary>ブラックホールの音を鳴らす (効果音の音量に従う。「動きを減らす」「光の点滅」では変えない)。</summary>
        private void BhSound(string cue)
        {
            if (_audio != null) _audio.PlayBlackhole(cue);
        }

        /// <summary>#253 のミニゲームで台が吸われたとき、その台の工程と Lv を知らせる (いまのミニゲームは知らせない。そのときは前ぶれの目印の一番低い台)。</summary>
        private void BlackholeHoldLost(string stage, int tier)
        {
            _bhLostStage = stage;
            _bhLostTier = tier;
        }

        /// <summary>
        /// ミニゲームが終わったとき (FinishSpecialGame の blackhole から。Core の結果を出す前に呼ぶ)。うしなう台の位置を覚え、
        /// 工場へ戻ったら (<see cref="BlackholeHoldClosed"/>) 結果の演出を始める。Core に渡す吸われた台を返す。
        /// </summary>
        private (string stage, int tier) BlackholeHoldFinished(bool ok)
        {
            _bhPending = true;
            _bhPendingOk = ok;
            if (!ok && LineSpecial.BlackholeVictim(_s, _bhLostStage, _bhLostTier, out var st, out int unit)) CaptureVictim(st, unit);
            return (_bhLostStage, _bhLostTier);
        }

        /// <summary>ミニゲームの画面を閉じて工場へ戻ったとき (OnSpecialGameA から)。</summary>
        private void BlackholeHoldClosed()
        {
            if (!_bhPending) return;
            _bhPending = false;
            StartBlackholeResult(_bhPendingOk);
        }

        // ================= 場面 =================

        /// <summary>来たとき (SpecialEntranceFx の case "blackhole")。共通の入場の角と走査線、核から広がる白い輪。動きを減らすときは呼ばれない。</summary>
        private void BlackholeEntranceFx()
        {
            _bhNoticeAt = Time.unscaledTime;
            var half = FxHalf;
            Color red = S.SlowRed;

            // 画面の四隅の角ブラケット (1.1 秒)
            var frame = S.Rect(_spFxRoot, "BhEntranceBracket");
            S.Stretch(frame);
            var bk = new BhBracket();
            for (int i = 0; i < bk.Bars.Length; i++)
            {
                bk.Bars[i] = S.Image(frame, "Bar", null, Color.clear, false);
                bk.Bars[i].raycastTarget = false;
                var rt = bk.Bars[i].rectTransform;
                rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
            }
            AddFx(frame, BlackholeFxDefs.EntranceBracketSeconds, u =>
            {
                float a = 0.9f * (u < 0.2f ? u / 0.2f : 1 - (u - 0.2f) / 0.8f);
                bk.Set(Vector2.zero, half * 2f - new Vector2(36, 36), 120 + 60 * (1 - u), 4, Alpha(red, a));
            });

            // 上から下へ走る走査線 (0.8 秒)
            var scan = S.Rect(_spFxRoot, "BhEntranceScan");
            scan.anchorMin = scan.anchorMax = scan.pivot = new Vector2(0.5f, 0.5f);
            scan.sizeDelta = new Vector2(half.x * 2f, 62);
            var glow = S.Image(scan, "Glow", S.VerticalGradient(Alpha(red, 0f), Alpha(red, 1f)), Color.white, false);
            S.Stretch(glow.rectTransform, 0, 0, 0, 2);
            glow.raycastTarget = false;
            var line = S.Image(scan, "Line", null, red, false);
            line.rectTransform.anchorMin = new Vector2(0, 0);
            line.rectTransform.anchorMax = new Vector2(1, 0);
            line.rectTransform.pivot = new Vector2(0.5f, 0);
            line.rectTransform.sizeDelta = new Vector2(0, 2);
            line.raycastTarget = false;
            AddFx(scan, BlackholeFxDefs.EntranceScanSeconds, u =>
            {
                scan.anchoredPosition = new Vector2(0, half.y - u * half.y * 2f + 30f);
                glow.color = new Color(1, 1, 1, 0.35f * (1 - u));
                line.color = Alpha(red, 0.6f * (1 - u));
            });

            // 核から広がる白い輪 (1.1 秒)
            BhWave(S.Text, BlackholeFxDefs.EntranceWaveSeconds, BlackholeFxDefs.EntranceWaveFrom, BlackholeFxDefs.EntranceWaveTo, 0f);
        }

        /// <summary>核から外へ広がって消える輪 (半径 r0 → r1)。</summary>
        private void BhWave(Color color, float dur, float r0, float r1, float delay)
        {
            var rt = S.Rect(_spFxRoot, "BhWave");
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = CorePos();
            var img = rt.gameObject.AddComponent<Image>();
            img.sprite = S.Circle(384, 1f); // 半分の大きさで作って広げる (絵を軽く)
            img.raycastTarget = false;
            AddFx(rt, dur, u =>
            {
                float r = Mathf.Lerp(r0, r1, u);
                rt.sizeDelta = new Vector2(r * 2f, r * 2f);
                img.color = Alpha(color, 0.6f * (1 - u) * (1 - u));
            }, delay);
        }

        /// <summary>画面ぜんたいの薄い閃光 (設定「光の点滅」の強さで。0 なら出さない)。</summary>
        private void BhFlash(Color color, float peak, float dur, float delay)
        {
            float flash = MotionPrefs.FlashScale;
            if (MotionPrefs.Reduced || flash <= 0f) return;
            var rt = S.Rect(_spFxRoot, "BhFlash");
            S.Stretch(rt);
            var img = rt.gameObject.AddComponent<Image>();
            img.raycastTarget = false;
            AddFx(rt, dur, u => img.color = Alpha(color, peak * flash * (1 - u) * (1 - u)), delay);
        }

        /// <summary>逃げ切った／吸い込まれたの演出を始める。</summary>
        private void StartBlackholeResult(bool ok)
        {
            if (_audio != null) _audio.StopBlackhole(0f); // 前ぶれ・発生の音が残っていたら消す
            BhSound(ok ? BlackholeSound.Ok : BlackholeSound.Ng);
            BhStart(ok ? BhScene.Ok : BhScene.Ng);
            if (MotionPrefs.Reduced) return;
            if (ok)
            {
                BhWave(S.Teal, BlackholeFxDefs.OkWaveSeconds, BlackholeFxDefs.CoreRadius, BlackholeFxDefs.CoreRadius + BlackholeFxDefs.OkWaveTo, 0f);
                BhFlash(S.Teal, BlackholeFxDefs.OkFlash, BlackholeFxDefs.OkFlashTo - BlackholeFxDefs.OkFlashFrom, BlackholeFxDefs.OkFlashFrom);
            }
            else BhFlash(S.SlowRed, BlackholeFxDefs.NgFlash, BlackholeFxDefs.NgFlashSeconds, 0f);
        }

        private void BhStart(BhScene scene)
        {
            _bhScene = scene;
            if (scene == BhScene.Plate && _audio != null) _audio.StopBlackhole(0f); // 札が出たら前ぶれの音は消す
            _bhT0 = Time.unscaledTime;
            _bhAccO = _bhAccS = _bhAccR = _bhAccD = 0;
        }

        /// <summary>吸われる台の位置を覚える (台が消える前に。画面が作り直されると位置が変わるため)。</summary>
        private void CaptureVictim(string stage, int unit)
        {
            _bhVictimKnown = false;
            _bhVictimStage = stage;
            _bhVictimTier = LineUnit.Tier(unit);
            if (stage == null || !_blocks.TryGetValue(stage, out var v)) return;
            var units = LineShop.UnitsOf(_s, stage);
            int idx = units.LastIndexOf(unit);
            if (idx < 0 || idx >= v.Tiles.Count) return;
            _bhVictimKnown = TileRect(v.Tiles[idx].Rect, out _bhVictimCenter, out _bhVictimSize);
        }

        /// <summary>前ぶれの窓が閉じて守れなかったとき (NoticeSpecialChange から。Core は目印の工程の一番低い台をうしなわせている)。</summary>
        private void BlackholeWindowClosed()
        {
            if (_s.SpecialScore > 0) StartBlackholeResult(false); // 前のフレームで覚えた台 (UpdateBlackholeFx) を使う
            else StartBlackholeResult(true);
        }

        private Vector2 CorePos()
        {
            var half = FxHalf;
            return new Vector2(half.x - BlackholeFxDefs.CoreFromRight, -half.y + BlackholeFxDefs.CoreFromBottom);
        }

        private static float Ease(float u) { u = Mathf.Clamp01(u); return u * u * (3 - 2 * u); }

        /// <summary>場面と時刻から、核の大きさ・輪・筋・粒などを決める (モックの params と同じ)。</summary>
        private BhParams BhParamsOf(BhScene scene, float t, float elapsed, float noticeLen)
        {
            var p = new BhParams { Pull = 0.3f, Spread = 1, Alpha = 1 };
            switch (scene)
            {
                case BhScene.Notice:
                {
                    float u = Mathf.Clamp01(elapsed / noticeLen);
                    p.Grow = (BlackholeFxDefs.GrowOpen + (BlackholeFxDefs.GrowNotice - BlackholeFxDefs.GrowOpen) * u) * Ease(t / BlackholeFxDefs.OpenSeconds);
                    p.Pull = 0.25f + 0.25f * u;
                    p.Rings = elapsed / BlackholeFxDefs.RingEvery;
                    p.Streaks = Mathf.RoundToInt(Mathf.Lerp(BlackholeFxDefs.StreaksFrom, BlackholeFxDefs.StreaksTo, u));
                    p.Orbit = Mathf.RoundToInt(Mathf.Lerp(BlackholeFxDefs.OrbitFrom, BlackholeFxDefs.OrbitTo, u));
                    p.Sag = BlackholeFxDefs.SagPerGrow * p.Grow;
                    p.Tone = Mathf.Lerp(BlackholeFxDefs.ToneFrom, BlackholeFxDefs.ToneTo, u);
                    p.Bracket = elapsed > BlackholeFxDefs.BracketFrom ? 0.55f + 0.35f * Mathf.Sin((elapsed - BlackholeFxDefs.BracketFrom) * 5f) : 0;
                    p.Tether = elapsed > BlackholeFxDefs.TetherFrom ? BlackholeFxDefs.TetherNotice * Mathf.Clamp01((elapsed - BlackholeFxDefs.TetherFrom) / BlackholeFxDefs.TetherFadeIn) : 0;
                    break;
                }
                case BhScene.Plate:
                    p.Grow = BlackholeFxDefs.GrowNotice + (BlackholeFxDefs.GrowPlate - BlackholeFxDefs.GrowNotice) * Ease(t / BlackholeFxDefs.PlateGrowSeconds);
                    p.Pull = 0.5f;
                    p.Rings = BlackholeFxDefs.RingMax;
                    p.Streaks = BlackholeFxDefs.StreaksPlate;
                    p.Orbit = BlackholeFxDefs.OrbitPlate;
                    p.Sag = BlackholeFxDefs.SagPlate;
                    p.Tone = BlackholeFxDefs.TonePlate;
                    p.Bracket = 0.55f + 0.35f * Mathf.Sin(t * 5f);
                    p.Tether = BlackholeFxDefs.TetherPlate;
                    break;
                case BhScene.Ok:
                    p.Grow = BlackholeFxDefs.GrowPlate * (1 - Ease(t / BlackholeFxDefs.OkShrinkSeconds));
                    p.Pull = 0.4f;
                    p.Rings = BlackholeFxDefs.RingMax;
                    p.Streaks = t < BlackholeFxDefs.OkOutSeconds ? Mathf.RoundToInt(20 * (1 - t / BlackholeFxDefs.OkOutSeconds)) : 0;
                    p.Orbit = t < BlackholeFxDefs.OkOutSeconds ? Mathf.RoundToInt(22 * (1 - t / BlackholeFxDefs.OkOutSeconds)) : 0;
                    p.Out = true;
                    p.Spread = 1 + t * BlackholeFxDefs.OkRingSpread;
                    p.Alpha = Mathf.Clamp01(1 - t / BlackholeFxDefs.OkRingFadeSeconds);
                    p.Sag = BlackholeFxDefs.NgSag * (1 - Ease(t / BlackholeFxDefs.OkSagBackSeconds));
                    p.Tone = BlackholeFxDefs.ToneTo * Mathf.Clamp01(1 - t / BlackholeFxDefs.OkToneSeconds);
                    p.Bracket = 0.6f * Mathf.Clamp01(1 - t / 0.4f);
                    p.Tether = BlackholeFxDefs.TetherPlate * Mathf.Clamp01(1 - t / 0.4f);
                    break;
                case BhScene.Ng:
                {
                    float pulse = t < BlackholeFxDefs.NgPulseSeconds ? 1 + (BlackholeFxDefs.NgPulse - 1) * Mathf.Sin(t / BlackholeFxDefs.NgPulseSeconds * Mathf.PI) : 1;
                    float shrinkU = (t - BlackholeFxDefs.NgShrinkFrom) / BlackholeFxDefs.NgShrinkSeconds;
                    p.Grow = (t < BlackholeFxDefs.NgShrinkFrom ? BlackholeFxDefs.GrowPlate : 1 - Ease(shrinkU)) * pulse;
                    p.Pull = 0.8f;
                    p.Rings = BlackholeFxDefs.RingMax;
                    p.Streaks = t < BlackholeFxDefs.NgShrinkFrom ? 24 : 0;
                    p.Orbit = t < 1.2f ? BlackholeFxDefs.OrbitFail : 0;
                    p.Spread = t < BlackholeFxDefs.NgShrinkFrom ? 1 : 1 - 0.9f * Ease((t - BlackholeFxDefs.NgShrinkFrom) / 1.1f);
                    p.Alpha = t < BlackholeFxDefs.NgFadeFrom ? 1 : Mathf.Clamp01(1 - (t - BlackholeFxDefs.NgFadeFrom) / BlackholeFxDefs.NgFadeSeconds);
                    p.Sag = t < BlackholeFxDefs.NgShrinkFrom ? BlackholeFxDefs.NgSag : BlackholeFxDefs.NgSag * (1 - Ease((t - BlackholeFxDefs.NgShrinkFrom) / 0.5f));
                    p.Tone = t < BlackholeFxDefs.NgToneFrom ? BlackholeFxDefs.NgTone : BlackholeFxDefs.NgTone * Mathf.Clamp01(1 - (t - BlackholeFxDefs.NgToneFrom) / BlackholeFxDefs.NgToneSeconds);
                    p.Bracket = 0.8f * Mathf.Clamp01(1 - (t - 1.6f) / 0.6f);
                    p.Tether = t < BlackholeFxDefs.NgShrinkFrom ? 0.55f : 0.55f * Mathf.Clamp01(1 - (t - BlackholeFxDefs.NgShrinkFrom) / 0.4f);
                    break;
                }
            }
            return p;
        }

        // ================= 毎フレーム =================

        /// <summary>
        /// 毎フレーム (UpdateSpecial から)。canShow = 画面 (ミニゲーム・店・ポップアップなど) を開いていない・脱出中でない。
        /// 前ぶれ・札は Core の段階から決め、結果 (逃げ切った／吸い込まれた) は始めてから決まった秒数だけ出す。
        /// </summary>
        private void UpdateBlackholeFx(bool canShow)
        {
            if (_bhFxRoot == null) return;
            float now = Time.unscaledTime;
            bool reduced = MotionPrefs.Reduced;
            var def = LineSpecial.Current(_s);
            bool waiting = def != null && def.Id == "blackhole" && _s.SpecialPhase == LineSpecialPhase.Notice;
            float noticeLen = def != null && def.Notice > 0 ? (float)def.Notice : 5f;
            float elapsed = waiting ? Mathf.Max(0, noticeLen - (float)_s.SpecialLeft) : 0;

            // 場面を決める。結果の演出は最後まで出す。前ぶれの窓はいま Core が 0 秒で「守れなかった」にするので、
            // ② 札 (押すまで待つ) は窓を待つ形に変えたときだけ出る (PR でマックスに確認中)
            if (_bhScene == BhScene.Ok && now - _bhT0 >= BlackholeFxDefs.OkEnd) _bhScene = BhScene.None;
            if (_bhScene == BhScene.Ng && now - _bhT0 >= BlackholeFxDefs.NgEnd) _bhScene = BhScene.None;
            if (_bhScene != BhScene.Ok && _bhScene != BhScene.Ng)
            {
                var want = waiting ? (elapsed >= noticeLen ? BhScene.Plate : BhScene.Notice) : BhScene.None;
                if (want != _bhScene) BhStart(want);
                if (want == BhScene.None) _bhNoticeAt = -1f;
            }

            bool show = canShow && _bhScene != BhScene.None;
            if (_bhFxRoot.gameObject.activeSelf != show) _bhFxRoot.gameObject.SetActive(show);
            if (!show) { _bhChainOffset = Vector2.zero; return; }

            // 前ぶれのあいだ、吸われる台 (目印の工程の一番低い台) の位置を覚えておく (窓が閉じて台が消えたあとに使う)
            if (_bhScene == BhScene.Notice || _bhScene == BhScene.Plate)
            {
                if (LineSpecial.BlackholeVictim(_s, null, 0, out var st, out int unit)) CaptureVictim(st, unit);
                else _bhVictimKnown = false;
            }

            float t = now - _bhT0;
            // 核が開く 0.9 秒は、来たときの演出 (ポップアップを閉じたとき) から数える。読み直しなどで入場が無ければ開いたまま
            float tOpen = _bhScene == BhScene.Notice ? (_bhNoticeAt >= 0 ? now - _bhNoticeAt : BlackholeFxDefs.OpenSeconds) : t;
            var p = BhParamsOf(_bhScene, tOpen, elapsed, noticeLen);

            float dt = reduced ? 0f : Mathf.Min(Time.unscaledDeltaTime, 0.1f);
            float spd = 0.35f + 0.9f * p.Pull;
            _bhClock += dt;
            _bhAccO += dt * 0.22f * spd;
            _bhAccS += dt * (0.6f + 0.8f * p.Pull) * (p.Out ? 1.6f : 1f);
            _bhAccR += dt * (0.25f + 0.5f * p.Pull);
            _bhAccD += dt * (0.5f + 0.8f * p.Pull);

            // 工場 (層 1) の沈み込みとゆれ (設定「画面のゆれ」の強さ。動きを減らすときは 0)
            var core0 = CorePos();
            Vector2 dir = core0.sqrMagnitude > 1f ? core0.normalized : Vector2.zero; // 画面の真ん中 → 核
            float shake = MotionPrefs.ShakeScale;
            Vector2 off = reduced ? Vector2.zero : dir * p.Sag * shake;
            if (!reduced && _bhScene == BhScene.Ng && t < BlackholeFxDefs.NgShakeSeconds)
            {
                float a = BlackholeFxDefs.NgShake * (1 - t / BlackholeFxDefs.NgShakeSeconds) * shake;
                off += new Vector2(Mathf.Sin(t * 90f) * a, Mathf.Cos(t * 73f) * a);
            }
            _bhChainOffset = off;
            var core = core0 + off; // 核も工場といっしょに少しずれる (モックと同じ)

            // 暗い覆い (黒の濃さ)
            float tone = reduced ? (_bhScene == BhScene.Ok ? 0f : BlackholeFxDefs.ReducedTone) : p.Tone;
            _bhTone.color = new Color(0, 0, 0, tone);

            float R = BlackholeFxDefs.CoreRadius * p.Grow;
            if (reduced)
            {
                // 動かない絵だけ: 核 0.8 倍・輪 3 本・赤い角・破線
                float ra = _bhScene == BhScene.Ok ? Mathf.Clamp01(1 - t / BlackholeFxDefs.OkShrinkSeconds) : 1f;
                bool coreOn = _bhScene != BhScene.Ng || p.Grow > 0.02f;
                float rr = BlackholeFxDefs.CoreRadius * BlackholeFxDefs.ReducedCore;
                DrawCore(core, rr, coreOn ? ra : 0f);
                DrawRings(core, rr, coreOn ? BlackholeFxDefs.ReducedRings : 0, ra, 1f);
                DrawStreaks(core, R, 0, 0, false);
                DrawOrbit(core, R, 0, 0, false);
                bool marks = _bhScene != BhScene.Ok;
                DrawTargetBracket(marks ? 0.8f : 0f, Vector2.zero);
                DrawTether(core0, marks ? 0.3f : 0f, Vector2.zero);
            }
            else
            {
                bool on = R > 1f;
                DrawStreaks(core, R, on ? p.Streaks : 0, p.Out ? p.Alpha * 0.9f : p.Alpha, p.Out);
                DrawTether(core0, on ? p.Tether : 0f, off);
                DrawRings(core, R, on ? p.Rings : 0, p.Alpha, p.Spread);
                DrawOrbit(core, R, on ? p.Orbit : 0, p.Alpha, p.Out);
                DrawCore(core, R, on ? p.Alpha : 0f);
                float bk = Mathf.Min(0.9f, p.Bracket);
                DrawTargetBracket(_bhScene == BhScene.Ng ? Mathf.Clamp01(1 - (t - 1.6f) / 0.6f) * bk : bk, off);
            }
            DrawLoss(core, t, reduced, off);
        }

        private void DrawCore(Vector2 at, float r, float a)
        {
            bool on = a > 0.001f && r > 0.5f;
            SetOn(_bhDiskSpin.gameObject, on);
            SetOn(_bhCore.gameObject, on);
            SetOn(_bhRim.gameObject, on);
            SetOn(_bhFxHalo.gameObject, on);
            if (!on) return;
            float outer = 1.25f + 2.6f;
            _bhDisk.anchoredPosition = at;
            _bhDiskSpin.sizeDelta = new Vector2(r * outer * 2f, r * outer * 2f);
            _bhDiskSpin.localRotation = Quaternion.Euler(0, 0, _bhClock * BlackholeFxDefs.DiskSpinDegPerSec);
            _bhDiskSpin.GetComponent<Image>().color = new Color(1, 1, 1, a);
            Put(_bhCore, at, r * 2f, new Color(0, 0, 0, 0.96f * a));
            Put(_bhRim, at, r * 1.06f * 2f, Alpha(S.Gold, 0.9f * a));
            Put(_bhFxHalo, at, r * 1.2f * 2f, Alpha(S.Text, 0.45f * a));
        }

        private void DrawRings(Vector2 at, float r, float count, float a, float spread)
        {
            for (int k = 0; k < _bhRings.Length; k++)
            {
                var img = _bhRings[k];
                float vis = Mathf.Clamp01(count - k);
                SetOn(img.gameObject, vis > 0 && r > 0.5f);
                if (vis <= 0 || r <= 0.5f) continue;
                float m = 2f + 1.35f * k;
                float rad = r * m * spread * (1 + 0.03f * Mathf.Sin(_bhClock * 1.7f + k * 1.3f));
                Put(img, at, rad * 2f, Alpha(S.Teal, (0.62f - 0.12f * k) * a * vis));
                // 点線が流れる (向きは 1 本ずつ逆) ＋ ゆっくり傾く
                float flow = _bhAccR * (k % 2 == 1 ? -1 : 1) * (40 + 14 * k) / Mathf.Max(1f, rad);
                img.rectTransform.localRotation = Quaternion.Euler(0, 0, (flow + 0.11f * Mathf.Sin(_bhClock * 0.8f + k)) * Mathf.Rad2Deg);
            }
        }

        private void DrawStreaks(Vector2 at, float r, int n, float a, bool outward)
        {
            for (int i = 0; i < _bhStreakImgs.Length; i++)
            {
                var img = _bhStreakImgs[i];
                bool on = i < n;
                SetOn(img.gameObject, on);
                if (!on) continue;
                var s = _bhStreaks[i];
                float f = Frac(s.Phase + _bhAccS / s.Period);
                float u = outward ? f : 1 - f;
                float dist = r * 1.3f + Mathf.Pow(u, 1.5f) * 1450f;
                float len = s.Length * (0.4f + 0.6f * (1 - u));
                var d = new Vector2(Mathf.Cos(s.Angle), Mathf.Sin(s.Angle));
                float al = (outward ? (1 - f) * 0.7f : (0.15f + 0.5f * f) * (f > 0.92f ? (1 - f) / 0.08f : 1f)) * a;
                var rt = img.rectTransform;
                rt.anchoredPosition = at + d * dist; // 頭 (核に近いほう) から外へ尾を引く
                rt.sizeDelta = new Vector2(len, s.Width);
                rt.localRotation = Quaternion.Euler(0, 0, s.Angle * Mathf.Rad2Deg);
                img.color = Alpha(S.Teal, al);
            }
        }

        private void DrawOrbit(Vector2 at, float r, int n, float a, bool outward)
        {
            const float tilt = 0.32f;
            float cs = Mathf.Cos(tilt), sn = Mathf.Sin(tilt);
            for (int i = 0; i < _bhOrbitImgs.Length; i++)
            {
                var img = _bhOrbitImgs[i];
                bool on = i < n;
                SetOn(img.gameObject, on);
                if (!on) continue;
                var p = _bhSpecks[i];
                float f = Frac(p.Phase + _bhAccO * p.Speed);
                float u = outward ? 1 - f : f;
                float rr = r * (4.4f - 3.3f * u);
                float ang = p.Angle + u * (outward ? -1 : 1) * 7f;
                float px = Mathf.Cos(ang) * rr, py = Mathf.Sin(ang) * rr * 0.46f;
                var q = at + new Vector2(px * cs - py * sn, px * sn + py * cs);
                float al = a * Mathf.Sin(Mathf.PI * Mathf.Clamp01(f)) * (outward ? 1f : Mathf.Min(1f, (1 - u) * 4f + 0.15f));
                float size = p.Size * (outward ? 1f : 0.45f + 0.55f * (1 - u));
                var rt = img.rectTransform;
                rt.anchoredPosition = q;
                rt.sizeDelta = new Vector2(size, size);
                rt.localRotation = Quaternion.Euler(0, 0, p.Square ? 0 : 45);
                img.color = i % 3 == 0 ? Alpha(S.Text, al * 0.8f) : Alpha(S.Teal, al * 0.7f);
            }
        }

        /// <summary>吸われる工程の列の四隅の赤い角 (ゆっくり脈打つ)。</summary>
        private void DrawTargetBracket(float a, Vector2 off)
        {
            string stage = _bhVictimStage ?? LineSpecial.BlackholeTarget(_s);
            bool on = a > 0.001f && stage != null && _blocks.TryGetValue(stage, out var v) && TileRect(v.Root, out _, out _);
            _bhTargetBk.Show(on);
            if (!on) return;
            TileRect(_blocks[stage].Root, out var c, out var size);
            _bhTargetBk.Set(c + off, size + new Vector2(12, 12), 44, 4, Alpha(S.SlowRed, a));
        }

        /// <summary>吸われる台から核の縁へ伸びる、流れる破線。</summary>
        private void DrawTether(Vector2 core, float a, Vector2 off)
        {
            bool on = a > 0.001f && _bhVictimKnown && _bhScene != BhScene.Ok;
            SetOn(_bhTether.gameObject, on);
            if (!on) return;
            var from = _bhVictimCenter + new Vector2(_bhVictimSize.x * 0.5f, 0) + off;
            var to = core + off - new Vector2(BlackholeFxDefs.CoreRadius * 1.25f, 0);
            var d = to - from;
            float len = d.magnitude;
            var rt = _bhTether.rectTransform;
            rt.anchoredPosition = from;
            rt.sizeDelta = new Vector2(len, 3);
            rt.localRotation = Quaternion.Euler(0, 0, Mathf.Atan2(d.y, d.x) * Mathf.Rad2Deg);
            _bhTether.uvRect = new Rect(-_bhAccD * 180f / 32f, 0, len / 32f, 1);
            _bhTether.color = Alpha(S.Teal, a);
        }

        /// <summary>⑤ 吸い込まれた: 台の白い光・破片・空き枠の赤い角・「Lv{n} －1 台」。</summary>
        private void DrawLoss(Vector2 core, float t, bool reduced, Vector2 off)
        {
            bool ng = _bhScene == BhScene.Ng && _bhVictimKnown;
            // 空き枠 (台が消えたあとの点線の枠)。無ければ台があった位置
            Vector2 slotC = _bhVictimCenter, slotS = _bhVictimSize;
            if (ng && _bhVictimStage != null && _blocks.TryGetValue(_bhVictimStage, out var v) && v.Empty != null)
                TileRect((RectTransform)v.Empty.transform, out slotC, out slotS);
            slotC += off;

            float fade = Mathf.Clamp01((BlackholeFxDefs.NgEnd - t) / 0.6f); // 終わりの 0.6 秒で消す
            _bhSlotBk.Show(ng);
            if (ng)
            {
                float a = reduced ? 0.8f : Mathf.Clamp01(t / 0.15f) * (0.6f + 0.3f * Mathf.Sin(t * 5f));
                _bhSlotBk.Set(slotC, slotS + new Vector2(12, 12), 28, 4, Alpha(S.SlowRed, a * fade));
            }

            bool white = ng && !reduced && t < BlackholeFxDefs.NgWhiteSeconds;
            SetOn(_bhWhite.gameObject, white);
            if (white)
            {
                var rt = _bhWhite.rectTransform;
                rt.anchoredPosition = _bhVictimCenter + off;
                rt.sizeDelta = _bhVictimSize;
                _bhWhite.color = Alpha(S.Text, 0.7f * (1 - t / BlackholeFxDefs.NgWhiteSeconds));
            }

            // 破片: 台の色の灰と白の四角が、尾を引きながら渦を巻いて核へ吸われる
            var from = _bhVictimCenter + off;
            float L0 = (from - core).magnitude;
            float f0 = Mathf.Atan2(from.y - core.y, from.x - core.x);
            Color grey = S.Level(Mathf.Max(1, _bhVictimTier)).Frame;
            for (int i = 0; i < _bhShardImgs.Length; i++)
            {
                var s = _bhShards[i];
                float u = Mathf.Clamp01((t - BlackholeFxDefs.ShardStart - s.Delay) / BlackholeFxDefs.ShardTravel);
                bool on = ng && !reduced && u > 0 && u < 1;
                SetOn(_bhShardImgs[i].gameObject, on);
                SetOn(_bhTrailImgs[i].gameObject, on);
                if (!on) continue;
                Vector2 At(float w)
                {
                    float e = Mathf.Pow(w, 1.3f), r = L0 * (1 - e), a = f0 + s.Jitter - e * BlackholeFxDefs.ShardTurns;
                    return core + new Vector2(Mathf.Cos(a) * r, Mathf.Sin(a) * r * 0.9f);
                }
                var p = At(u);
                var q = At(Mathf.Max(0, u - 0.08f));
                Color col = i % 3 == 0 ? S.Text : grey;
                var tr = _bhTrailImgs[i].rectTransform;
                var d = q - p;
                tr.anchoredPosition = p;
                tr.sizeDelta = new Vector2(d.magnitude, 3);
                tr.localRotation = Quaternion.Euler(0, 0, Mathf.Atan2(d.y, d.x) * Mathf.Rad2Deg);
                _bhTrailImgs[i].color = Alpha(col, 0.7f * (1 - u));
                var sr = _bhShardImgs[i].rectTransform;
                float sz = s.Size * (1 - 0.7f * u);
                sr.anchoredPosition = p;
                sr.sizeDelta = new Vector2(sz, sz * s.Aspect);
                sr.localRotation = Quaternion.Euler(0, 0, (Mathf.Atan2(p.y - core.y, p.x - core.x) * 2 + u * 4) * Mathf.Rad2Deg);
                _bhShardImgs[i].color = Alpha(col, (1 - u * u * u) * 0.95f);
            }

            // 「Lv{n} －1 台」が空き枠から上がって消える (動きを減らすときは動かずに出ているだけ)
            bool lostOn = ng && t > BlackholeFxDefs.FloatFrom;
            SetOn(_bhLostRt.gameObject, lostOn);
            if (lostOn)
            {
                float fu = reduced ? 0f : Mathf.Clamp01((t - BlackholeFxDefs.FloatFrom) / BlackholeFxDefs.FloatSeconds);
                _bhLost.text = $"Lv{_bhVictimTier} －1 台";
                _bhLostRt.anchoredPosition = slotC + new Vector2(0, fu * BlackholeFxDefs.FloatRise);
                _bhLost.alpha = reduced ? fade : fu < 0.7f ? 1f : Mathf.Clamp01((1 - fu) / 0.3f);
            }
        }

        private static void Put(Image img, Vector2 at, float diameter, Color c)
        {
            img.rectTransform.anchoredPosition = at;
            img.rectTransform.sizeDelta = new Vector2(diameter, diameter);
            img.color = c;
        }

        private static void SetOn(GameObject go, bool on) { if (go.activeSelf != on) go.SetActive(on); }

        private static float Frac(float x) => x - Mathf.Floor(x);
    }
}
