using UnityEngine;
using UnityEngine.UI;
using WakuseiKojocho.Core; // BlackholeSound (Core 直下)
using WakuseiKojocho.Core.Line;
using S = WakuseiKojocho.UnitySide.ConsoleSkin;

namespace WakuseiKojocho.UnitySide
{
    /// <summary>
    /// 特殊イベントの演出 (Issue #194)。来たときの一瞬の演出 (<see cref="SpecialEntranceFx"/>) と、効いている間の画面の様子
    /// (<see cref="UpdateSpecialFx"/>)。札・帯・お知らせ (LineGame.Special.cs) の裏の、工程の上・札の下の層に出す。
    ///
    /// - 画面はいつも触れる: 演出はどれも raycastTarget = false。工場も酸素もこの演出では止めない (止めるのはイベントの仕様だけ)
    /// - 設定「動きを減らす」: 動く演出 (流れる筋・ゆれ・光の点滅) は出さない。効いている間の色の覆いだけ弱く残す (凍結・停電・重力異常)
    /// - 設定「光の点滅」「画面のゆれ」の強さに従う (MotionPrefs.FlashScale / ShakeScale)
    /// - 見た目は仮: Claude Design のモック (design-mock-meteor など) は札・帯が中心で、画面全体の演出は描かれていない。
    ///   色と動きの案をコードで作った。Design の絵が来たら差し替える
    /// </summary>
    public sealed partial class LineGame
    {
        private RectTransform _spFxRoot;
        private Image _spFxTone;
        private float _spFxNextAt, _spFxQuakeUntil;
        private string _spFxAmbientId;

        private void BuildSpecialFx()
        {
            _spFxRoot = S.Rect(_fxLayer, "SpecialFx");
            S.Stretch(_spFxRoot);
            _spFxRoot.SetAsFirstSibling();
            _spFxTone = S.Image(_spFxRoot, "Tone", null, new Color(0, 0, 0, 0), false);
            S.Stretch(_spFxTone.rectTransform);
            _spFxTone.raycastTarget = false;
            BuildBlackmarketFx(); // 闇市の専用演出 (LineGame.SpecialFx.Blackmarket.cs。Issue #271)
            BuildPlanetSongFx(); // 惑星の歌の専用演出 (LineGame.SpecialFx.PlanetSong.cs。Issue #358)
            BuildConvoyFx(); // 商船団の専用演出 (LineGame.SpecialFx.Convoy.cs。Issue #266)
            BuildBlackholeFx(); // ブラックホールの専用演出 (LineGame.SpecialFx.Blackhole.cs。Issue #272)
            BuildGravityFx(); // 重力異常の専用演出 (LineGame.SpecialFx.Gravity*.cs。Issue #236)
            BuildEclipseFx(); // 日食の専用演出と前兆 (LineGame.SpecialFx.Eclipse.cs。Issue #234)
            BuildCommonOmenFx(); // 共通の前兆の絵 (LineGame.SpecialFx.Omen.cs。Issue #384 の3)
        }

        private static Color Alpha(Color c, float a) => new Color(c.r, c.g, c.b, a);

        /// <summary>筋を1本流す (斜め)。from から to へ、長さ len・太さ w の光の線が dur 秒で飛ぶ。</summary>
        private void FxStreak(Vector2 from, Vector2 to, float len, float w, Color color, float dur)
        {
            if (_spFxRoot == null) return;
            var rt = S.Rect(_spFxRoot, "Streak");
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = new Vector2(len, w);
            var dir = to - from;
            rt.localRotation = Quaternion.Euler(0, 0, Mathf.Atan2(dir.y, dir.x) * Mathf.Rad2Deg);
            var img = rt.gameObject.AddComponent<Image>();
            img.sprite = S.Glow();
            img.raycastTarget = false;
            img.color = color;
            AddFx(rt, dur, u =>
            {
                rt.anchoredPosition = Vector2.Lerp(from, to, u);
                img.color = Alpha(color, color.a * InHoldOut(u, 0.15f, 0.7f));
            });
        }

        private Vector2 FxHalf => _spFxRoot != null ? _spFxRoot.rect.size * 0.5f : new Vector2(960, 540);

        /// <summary>来たとき: 色の閃光と、イベントごとの1回きりの演出 (NoticeSpecialChange から)。</summary>
        private void SpecialEntranceFx(LineSpecialDef def)
        {
            if (def == null || _spFxRoot == null) return;
            bool reduced = MotionPrefs.Reduced;
            float flash = MotionPrefs.FlashScale;
            Color tone = def.Plus ? S.Teal : S.SlowRed;
            var half = FxHalf;
            // 色の閃光 (悪いものは赤、よいものはティール。縁を濃く中央を薄くして、盤とひとことが読めるように。変更前: 全面ひと色 0.22。Issue #235・#384)
            if (!reduced && flash > 0f) CommonFlashFx(def.Id == "warp" ? Color.white : tone, flash);
            if (def.Id == "blackhole") BhSound(BlackholeSound.Notice); // 前ぶれのはじまり (音は動きを減らす設定と関係なく鳴る。Issue #272)
            // 共通の角ブラケットと走査線 (全イベント共通。動きを減らすときは角だけ静止で出す。LineGame.SpecialFx.Common.cs。Issue #384)
            if (!SkipsCommonEntranceFrame(def.Id)) CommonEntranceFrameFx(def, reduced);
            if (reduced) return;
            switch (def.Id)
            {
                case "meteor":
                    for (int i = 0; i < 12; i++)
                        FxStreak(new Vector2(Random.Range(-half.x, half.x * 1.2f), half.y + 80), new Vector2(Random.Range(-half.x * 1.2f, half.x), -half.y - 80),
                            220, 5, new Color(1f, 0.85f, 0.55f, 0.85f), Random.Range(0.8f, 1.4f));
                    break;
                case "comet":
                    FxStreak(new Vector2(-half.x - 300, half.y * 0.7f), new Vector2(half.x + 300, -half.y * 0.4f), 560, 18, new Color(0.7f, 0.95f, 1f, 0.8f), 2.2f);
                    break;
                case "aurora":
                    for (int i = 0; i < 3; i++)
                    {
                        var c = i == 0 ? S.Teal : i == 1 ? new Color(0.45f, 1f, 0.6f) : new Color(0.7f, 0.5f, 1f);
                        var rt = S.Rect(_spFxRoot, "Ribbon");
                        rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
                        rt.sizeDelta = new Vector2(half.x * 2.2f, 120 + i * 40);
                        var img = rt.gameObject.AddComponent<Image>();
                        img.sprite = S.Glow();
                        img.raycastTarget = false;
                        float y0 = half.y - 120 - i * 70;
                        AddFx(rt, 3.6f, u =>
                        {
                            rt.anchoredPosition = new Vector2(Mathf.Sin(u * 5f + i) * 120f, y0);
                            img.color = Alpha(c, 0.35f * InHoldOut(u, 0.2f, 0.6f));
                        }, i * 0.25f);
                    }
                    break;
                case "gravity":
                    GravityEntranceFx(); // 共通の角・走査線と ∨ の筋 (LineGame.SpecialFx.Gravity.Active.cs。閃光は上で出した。Issue #236)
                    break;
                case "warp":
                    for (int i = 0; i < 18; i++)
                    {
                        float a = i / 18f * Mathf.PI * 2f;
                        var d = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
                        FxStreak(d * 60f, d * (half.magnitude + 200f), 260, 4, new Color(1f, 1f, 1f, 0.8f), 0.9f);
                    }
                    break;
                case "quake":
                    _spFxQuakeUntil = Time.unscaledTime + 1.6f; // 揺れ (設定「画面のゆれ」の強さで)
                    break;
                case "blackhole":
                    BlackholeEntranceFx(); // 共通の角・走査線と、核から広がる輪 (核そのものは UpdateBlackholeFx。Issue #272)
                    break;
                case "blackmarket":
                    BlackmarketEntranceFx(); // 角・走査線・砂嵐の筋 (近づく商人は UpdateBlackmarketFx。Issue #271)
                    break;
                case "song":
                    PlanetSongEntranceFx(); // 共通のティールの角・走査線 (金の波・音符・粒は UpdatePlanetSongFx。Issue #358)
                    break;
                case "gamble":
                    GambleEntranceFx(); // 共通の角・走査線と、カードを配る扇 (卓の線とチップは UpdateGambleFx。Issue #259)
                    break;
                case "raid":
                    for (int i = 0; i < 6; i++)
                        FxStreak(new Vector2(half.x + 100, Random.Range(-half.y, half.y)), new Vector2(-half.x - 100, Random.Range(-half.y, half.y)), 180, 6, new Color(1f, 0.4f, 0.35f, 0.8f), Random.Range(0.7f, 1.1f));
                    break;
            }
        }

        /// <summary>
        /// 毎フレーム (UpdateSpecial から): 効いている間の画面の様子。active = そのイベントが効いている (または前ぶれ) 間で、
        /// 画面を開いていない・脱出中でないとき。
        /// </summary>
        private void UpdateSpecialFx(LineSpecialDef def, bool active)
        {
            if (_spFxRoot == null) return;
            float now = Time.unscaledTime;
            bool reduced = MotionPrefs.Reduced;
            float flash = MotionPrefs.FlashScale;

            // 地震の揺れ: 画面のゆれの強さで、LineGame.Fx.cs の揺らし (_shakeUntil) を押し続ける
            if (now < _spFxQuakeUntil && !reduced) _shakeUntil = Mathf.Max(_shakeUntil, now + 0.12f);

            // 色の覆い (凍結・停電・重力異常は効いている間ずっと。動かないので「動きを減らす」でも弱く残す)
            Color target = new Color(0, 0, 0, 0);
            string id = active && def != null ? def.Id : null;
            switch (id)
            {
                case "freeze": target = new Color(0.55f, 0.82f, 1f, reduced ? 0.10f : 0.16f); break;
                case "blackout":
                    float dim = 0.46f;
                    if (!reduced && flash > 0f) dim -= 0.10f * flash * Mathf.Clamp01(Mathf.Sin(now * 23f) * Mathf.Sin(now * 7.3f) + 0.3f); // ちらつき
                    target = new Color(0.01f, 0.02f, 0.05f, dim);
                    break;
                // 重力異常の覆い・砂ぼこりは専用の演出 (LineGame.SpecialFx.Gravity*.cs。Issue #236) が描く (変更前: ここで覆い 0.10±0.04 と縦線)
            }
            _spFxTone.color = Color.Lerp(_spFxTone.color, target, Mathf.Clamp01(Time.unscaledDeltaTime * 6f));

            UpdateGambleFx(id == "gamble", reduced); // 賭博師の卓の線とチップ (動きを減らすときは線だけ。LineGame.SpecialFx.Gamble.cs)

            if (id == null || reduced || now < _spFxNextAt) return;
            if (_spFxRoot.childCount > 40) return; // 出しすぎない
            var half = FxHalf;
            switch (id)
            {
                case "meteor":
                    _spFxNextAt = now + 0.45f;
                    FxStreak(new Vector2(Random.Range(-half.x, half.x * 1.2f), half.y + 80), new Vector2(Random.Range(-half.x * 1.2f, half.x), -half.y - 80),
                        200, 4, new Color(1f, 0.85f, 0.55f, 0.7f), Random.Range(0.9f, 1.5f));
                    break;
                case "comet":
                    _spFxNextAt = now + 0.18f; // 速さの線 (全工程が速い)
                    float y = Random.Range(-half.y, half.y);
                    FxStreak(new Vector2(-half.x - 200, y), new Vector2(half.x + 200, y), 260, 3, new Color(0.7f, 0.95f, 1f, 0.45f), 0.55f);
                    break;
                case "freeze":
                    _spFxNextAt = now + 0.5f; // 氷のきらめき
                    var p = new Vector2(Random.Range(-half.x, half.x), Random.Range(-half.y, half.y));
                    FxStreak(p, p + new Vector2(0, -30), 28, 28, new Color(0.85f, 0.95f, 1f, 0.7f), 0.9f);
                    break;
            }
        }
    }
}
