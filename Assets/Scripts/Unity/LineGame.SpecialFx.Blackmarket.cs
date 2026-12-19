using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using WakuseiKojocho.Core.Bgm;
using WakuseiKojocho.Core.Line;
using S = WakuseiKojocho.UnitySide.ConsoleSkin;

namespace WakuseiKojocho.UnitySide
{
    /// <summary>
    /// 闇市の専用演出 (Issue #271。仕様と見本は Tools/design-mock-blackmarket-fx/)。
    /// 前兆 6 秒 → 前ぶれ 24 秒で商人が近づき (縁の暗がり・規制線・吊り電球のちらつき・フードの商人)、店を出たあと、
    /// 買った品が置いた工程に飛んで据え付けられる。効いている間は、置いた工程に角の印と、残り時間の札が付く。
    ///
    /// - 画面はいつも触れる (raycastTarget = false)。数字は <see cref="BlackmarketFxDefs"/>
    /// - 時刻は BlackmarketBeat (曲 11 と同じ。前兆の頭からの秒 tau)。前兆は Core の LineSpecial.OmenOf、前ぶれは SpecialLeft から出す
    /// - 動きを減らす: 近づき・ちらつき・流れる筋・火の粉は出さず、縁・規制線 (止まったまま)・札・工程の角だけ残す。光の点滅 0% は閃光を出さない
    /// - 工程の枠は右の帯 (縦に並ぶ)。仕様の「5 つの柱」と違うので、置き場所は帯の RectTransform から取る
    /// </summary>
    public sealed partial class LineGame
    {
        private RectTransform _bmRoot;
        private readonly List<Image> _bmPool = new List<Image>();
        private readonly List<RawImage> _bmTapes = new List<RawImage>();
        private int _bmUsed, _bmTapeUsed;
        private float _bmPresence, _bmTauKeep = -1f, _bmNoticeAge;
        private bool _bmPrepared, _bmShopWas, _bmOmenSaid;
        private int _bmCountAtOpen, _bmShownCount, _bmShownLevel = -1;
        private float _bmTealMix, _bmPunchAt = -10f;
        private float _bmFlipAt = -1f;
        private int _bmFlipFrom, _bmFlipTo;
        private int _bmSparksLive;

        private struct BmThrow { public string Id; public float T0; public bool Hit; }
        private readonly List<BmThrow> _bmThrows = new List<BmThrow>();

        private void BuildBlackmarketFx()
        {
            _bmRoot = S.Rect(_spFxRoot, "BlackmarketFx");
            S.Stretch(_bmRoot);
            _bmRoot.SetSiblingIndex(1); // 色の覆い (Tone) の上、ほかの演出の下
        }

        // ================= 絵を置く道具 (使い回す) =================

        private Image BmPut(Sprite sprite, Color color, Vector2 center, Vector2 size, float rot = 0f, bool flipX = false, bool flipY = false)
        {
            if (_bmUsed >= _bmPool.Count)
            {
                var img = S.Image(_bmRoot, "Bm" + _bmPool.Count, null, Color.white, false);
                img.rectTransform.anchorMin = img.rectTransform.anchorMax = img.rectTransform.pivot = new Vector2(0.5f, 0.5f);
                _bmPool.Add(img);
            }
            var i = _bmPool[_bmUsed++];
            if (!i.gameObject.activeSelf) i.gameObject.SetActive(true);
            i.sprite = sprite;
            i.color = color;
            var rt = i.rectTransform;
            rt.anchoredPosition = center;
            rt.sizeDelta = size;
            rt.localRotation = Quaternion.Euler(0, 0, rot);
            rt.localScale = new Vector3(flipX ? -1 : 1, flipY ? -1 : 1, 1);
            return i;
        }

        private void BmBox(Vector2 center, Vector2 size, Color color, float rot = 0f) => BmPut(null, color, center, size, rot);

        /// <summary>規制線 (斜めのしま)。scroll は流れた量 (px)。動きを減らすときは 0 のまま。</summary>
        private void BmTape(Vector2 center, Vector2 size, float scroll, float alpha)
        {
            if (_bmTapeUsed >= _bmTapes.Count)
            {
                var rt = S.Rect(_bmRoot, "BmTape" + _bmTapes.Count);
                rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
                var raw = rt.gameObject.AddComponent<RawImage>();
                raw.texture = BlackmarketArt.HazardTexture();
                raw.raycastTarget = false;
                _bmTapes.Add(raw);
            }
            var r = _bmTapes[_bmTapeUsed++];
            if (!r.gameObject.activeSelf) r.gameObject.SetActive(true);
            r.color = new Color(1, 1, 1, alpha);
            r.rectTransform.anchoredPosition = center;
            r.rectTransform.sizeDelta = size;
            r.uvRect = new Rect(scroll / 24f, 0f, size.x / 24f, size.y / 24f);
        }

        /// <summary>四隅の角 (arm の長さ・thick の太さ)。</summary>
        private void BmCorners(Vector2 center, Vector2 size, float arm, float thick, Color color)
        {
            for (int sx = -1; sx <= 1; sx += 2)
                for (int sy = -1; sy <= 1; sy += 2)
                {
                    var corner = center + new Vector2(sx * size.x * 0.5f, sy * size.y * 0.5f);
                    BmBox(corner + new Vector2(-sx * arm * 0.5f, -sy * thick * 0.5f), new Vector2(arm, thick), color);
                    BmBox(corner + new Vector2(-sx * thick * 0.5f, -sy * arm * 0.5f), new Vector2(thick, arm), color);
                }
        }

        private void BmEnd()
        {
            for (int i = _bmUsed; i < _bmPool.Count; i++) if (_bmPool[i].gameObject.activeSelf) _bmPool[i].gameObject.SetActive(false);
            for (int i = _bmTapeUsed; i < _bmTapes.Count; i++) if (_bmTapes[i].gameObject.activeSelf) _bmTapes[i].gameObject.SetActive(false);
            _bmUsed = _bmTapeUsed = 0;
        }

        private static Color BmCol(Color32 c, float a) => new Color(c.r / 255f, c.g / 255f, c.b / 255f, a);

        /// <summary>置いた工程の枠 (演出の層の中の中心と大きさ)。無ければ false。</summary>
        private bool BmHostRect(out Vector2 center, out Vector2 size)
        {
            center = size = Vector2.zero;
            return _s != null && !string.IsNullOrEmpty(_s.BlackStage) && _blocks.TryGetValue(_s.BlackStage, out var v) && TileRect(v.Root, out center, out size);
        }

        // ================= 毎フレーム =================

        /// <summary>前兆・前ぶれ・据え付け・効いている間の演出 (UpdateSpecial から)。allowed = 脱出中などでない。</summary>
        private void UpdateBlackmarketFx(bool allowed, bool playing)
        {
            if (_bmRoot == null || _s == null) return;
            float now = Time.unscaledTime;
            bool reduced = MotionPrefs.Reduced;
            float flash = reduced ? 0f : MotionPrefs.FlashScale;
            var half = FxHalf;

            // 時刻 tau (前兆の頭からの秒)。前兆でも前ぶれでもなければ -1
            float tau = -1f;
            var omen = LineSpecial.OmenOf(_s);
            if (allowed && omen.HasValue && omen.Value.def.Id == "blackmarket") tau = (float)(BlackmarketBeat.Omen - omen.Value.left);
            else if (allowed && _s.SpecialPhase == LineSpecialPhase.Notice && _s.SpecialId == "blackmarket") tau = (float)(BlackmarketBeat.Omen + (BlackmarketBeat.Notice - _s.SpecialLeft));
            if (tau >= 0 && !_bmOmenSaid) { _bmOmenSaid = true; if (tau < BlackmarketBeat.Omen) Say("照明が乱れている……"); }
            if (tau < 0) _bmOmenSaid = false;

            // 曲 11・12 は遊び始めてから先に作る (作るのに数秒かかる)
            if (playing && !_bmPrepared && _s.Planet >= 1 && _audio != null) { _bmPrepared = true; _audio.PrepareBlackmarketBgm(); }
            bool shopNow = allowed && _spShopPanel != null && _spShopPanel.activeSelf && !_spHeldOpen && LineSpecial.IsOpen(_s) && _s.SpecialId == "blackmarket";
            if (shopNow && !_bmShopWas) _bmCountAtOpen = _s.Black.Count; // 店を開いた時点の数 (据え付けで飛ばすのは、これより後に買った分)
            _bmShopWas = shopNow;
            if (_audio != null) _audio.BlackmarketBgm(tau >= 0 ? BmBgmState.Approach : shopNow ? BmBgmState.Shop : BmBgmState.None, Mathf.Max(0f, tau));

            // 近づく・遠ざかる (0.6 秒で去る)。近づきは tau そのもの
            float dt = Mathf.Min(Time.unscaledDeltaTime, 0.1f);
            if (tau >= 0) { _bmPresence = Mathf.Min(1f, _bmPresence + dt / BlackmarketFxDefs.EdgeInSeconds); _bmTauKeep = tau; }
            else _bmPresence = Mathf.Max(0f, _bmPresence - dt / BlackmarketFxDefs.AwaySeconds);
            if (_bmPresence <= 0f && tau < 0) _bmTauKeep = -1f;
            _bmNoticeAge = tau >= BlackmarketBeat.Omen ? tau - (float)BlackmarketBeat.Omen : 0f;

            if (_bmTauKeep >= 0f && _bmPresence > 0f) DrawBmApproach(_bmTauKeep, tau < 0 ? 1f - _bmPresence : 0f, reduced, flash, half, now);

            DrawBmHost(now, reduced, flash);
            UpdateBmThrows(now, reduced, flash);
            BmEnd();
            UpdateBmTags();
        }

        // ---------------- 近づく商人 ----------------

        private void DrawBmApproach(float tau, float away, bool reduced, float flash, Vector2 half, float now)
        {
            float pa = (float)BlackmarketBeat.Approach(tau);
            float pe = reduced ? Mathf.Max(pa, 0.5f) : pa;
            float vis = _bmPresence;
            float pulse = reduced ? 0f : (float)BlackmarketBeat.Pulse(tau);
            var ink = BmCol(BlackmarketFxDefs.Ink, 1f);

            // 色の覆い (前兆は薄く、前ぶれで濃く。ドクンで少し立つ)
            float toneA = tau < BlackmarketBeat.Omen
                ? Mathf.Lerp(BlackmarketFxDefs.ToneOmenFrom, BlackmarketFxDefs.ToneOmenTo, tau / (float)BlackmarketBeat.Omen)
                : Mathf.Lerp(BlackmarketFxDefs.ToneFrom, BlackmarketFxDefs.ToneTo, pe);
            BmBox(Vector2.zero, half * 2f, Alpha(ink, (toneA + BlackmarketFxDefs.PulseTone * pulse) * vis));

            // 縁の暗がり (左右と下)。近いほど広く濃い
            float ew = Mathf.Lerp(BlackmarketFxDefs.EdgeW0, BlackmarketFxDefs.EdgeW1, pe) * (1f + 0.12f * pulse);
            float eb = Mathf.Lerp(BlackmarketFxDefs.EdgeBottom0, BlackmarketFxDefs.EdgeBottom1, pe);
            float ea = Mathf.Lerp(BlackmarketFxDefs.EdgeA0, BlackmarketFxDefs.EdgeA1, pe) * vis;
            BmPut(BlackmarketArt.GradH(), Alpha(ink, ea * 2f), new Vector2(-half.x + ew * 0.5f, 0), new Vector2(ew, half.y * 2f), 0, true);
            BmPut(BlackmarketArt.GradH(), Alpha(ink, ea * 2f), new Vector2(half.x - ew * 0.5f, 0), new Vector2(ew, half.y * 2f));
            BmPut(BlackmarketArt.GradV(), Alpha(ink, ea * 2f), new Vector2(0, -half.y + eb * 0.5f), new Vector2(half.x * 2f, eb));

            // 上下の規制線 (近いほど太い)
            float tw = Mathf.Lerp(BlackmarketFxDefs.TapeW0, BlackmarketFxDefs.TapeW1, pe);
            float scroll = reduced ? 0f : now * 18f;
            BmTape(new Vector2(0, half.y - tw * 0.5f), new Vector2(half.x * 2f, tw), scroll, vis * 0.9f);
            BmTape(new Vector2(0, -half.y + tw * 0.5f), new Vector2(half.x * 2f, tw), -scroll, vis * 0.9f);

            // 吊り電球のちらつき (前兆の 6 秒。光の点滅 0% / 動きを減らすでは出さない)
            if (!reduced && flash > 0f && tau < BlackmarketBeat.Omen)
                foreach (double f in BlackmarketBeat.Flicker)
                    if (tau >= f && tau < f + BlackmarketFxDefs.FlickerSeconds)
                        BmBox(Vector2.zero, half * 2f, Alpha(ink, BlackmarketFxDefs.FlickerDark * flash * vis));

            // フードの商人 (近づくほど大きく濃い。0〜1.5 秒は見えない・1.5 秒から目・2.5 秒から体・3.5 秒から木箱)
            float k = (BlackmarketFxDefs.ScaleFrom + BlackmarketFxDefs.ScaleRange * pe) * (1f - 0.55f * away) * 2f * (1f + 0.04f * pulse);
            float da = (BlackmarketFxDefs.DealerAlphaFrom + BlackmarketFxDefs.DealerAlphaRange * pe) * vis;
            float h = BlackmarketFxDefs.DealerH * k, w = BlackmarketFxDefs.DealerW * k;
            var c = new Vector2(0, -half.y + h * 0.5f + 12f);
            bool bodyOn = reduced || tau >= 2.5f, eyesOn = reduced || tau >= 1.5f;
            if (tau >= 3.5f || reduced)
            {
                float ck = k * 0.8f;
                var crate = BlackmarketArt.Crate();
                var cs = new Vector2(BlackmarketFxDefs.CrateW * ck, BlackmarketFxDefs.CrateH * ck);
                BmPut(crate, new Color(1, 1, 1, da), new Vector2(-w * 0.62f, -half.y + cs.y * 0.5f + 8f), cs);
                BmPut(crate, new Color(1, 1, 1, da), new Vector2(w * 0.62f, -half.y + cs.y * 0.5f + 8f), cs, 0, true);
            }
            if (bodyOn)
            {
                int open = tau >= BlackmarketBeat.Omen + BlackmarketBeat.Notice * BlackmarketFxDefs.CoatOpen ? 2
                    : tau >= BlackmarketBeat.Omen + BlackmarketBeat.Notice * BlackmarketFxDefs.CoatHalf ? 1 : 0;
                BmPut(BlackmarketArt.Dealer(open), new Color(1, 1, 1, da), c, new Vector2(w, h));
            }
            if (eyesOn)
            {
                float blink = reduced ? 1f : 0.55f + 0.45f * Mathf.Abs(Mathf.Sin(now * 1.7f));
                var red = BmCol(BlackmarketFxDefs.Red, Mathf.Clamp01(da * 1.6f) * blink);
                float ey = c.y + h * 0.5f - 22f * k;
                BmBox(new Vector2(-6f * k, ey), new Vector2(4f * k, 2f * k), red);
                BmBox(new Vector2(6f * k, ey), new Vector2(4f * k, 2f * k), red);
            }

            // 札 (前ぶれの帯) の四隅の赤い角
            if (tau >= BlackmarketBeat.Omen && _bmNoticeAge >= BlackmarketFxDefs.SignCornerAt && _spBanner != null && _spBanner.gameObject.activeSelf && TileRect(_spBanner, out var bc, out var bs))
                BmCorners(bc, bs + new Vector2(16, 16), BlackmarketFxDefs.SignArm, BlackmarketFxDefs.SignThick, BmCol(BlackmarketFxDefs.RedSoft, vis));
        }

        // ---------------- 置いた工程の印・止まる・ブースト ----------------

        private void DrawBmHost(float now, bool reduced, float flash)
        {
            if (_s.Black.Count == 0 || !BmHostRect(out var c, out var size)) return;
            int level = _bmShownLevel >= 0 ? _bmShownLevel : LineSpecial.ReversalLevel(_s);
            float target = level >= 1 ? 1f : 0f;
            _bmTealMix = Mathf.MoveTowards(_bmTealMix, target, Time.unscaledDeltaTime / 0.45f);
            var col = Color.Lerp(BmCol(BlackmarketFxDefs.Red, 1f), BmCol(BlackmarketFxDefs.Teal, 1f), _bmTealMix);
            float pulse = reduced ? 0.85f : 0.68f + 0.32f * Mathf.Sin(now * 2.6f);
            float punch = Mathf.Clamp01(1f - (now - _bmPunchAt) / 0.35f);
            var sz = size * (1f + 0.04f * punch);
            BmCorners(c, sz, BlackmarketFxDefs.HostArm, BlackmarketFxDefs.HostThick, Alpha(col, pulse));
            BmCorners(c, sz + Vector2.one * BlackmarketFxDefs.HostOuterGap * 2f, BlackmarketFxDefs.HostOuterArm, BlackmarketFxDefs.HostOuterThick, Alpha(col, pulse * 0.5f));
            if (!reduced)
            {
                // 5 秒に 1 回、上から下へ細い線が走る
                float ph = now % BlackmarketFxDefs.ScanEvery;
                if (ph < BlackmarketFxDefs.ScanSeconds)
                    BmBox(new Vector2(c.x, c.y + size.y * 0.5f - size.y * (ph / BlackmarketFxDefs.ScanSeconds)), new Vector2(size.x, 2f), Alpha(col, 0.5f));
                // 周りを回る小さな粒 (赤は四角、青緑は菱形。7 または 10 個)
                int n = level <= 0 ? BlackmarketFxDefs.HostSparksRed : level == 1 ? BlackmarketFxDefs.HostSparksTeal1 : BlackmarketFxDefs.HostSparksTeal2;
                float per = 2f * (size.x + size.y);
                for (int i = 0; i < n; i++)
                {
                    float d = ((now * 0.05f + i / (float)n) % 1f) * per;
                    BmBox(PerimeterPoint(c, size, d), Vector2.one * 6f, Alpha(col, 0.8f), _bmTealMix > 0.5f ? 45f : 0f);
                }
            }

            // 止まる (⑧): 暗くして赤い規制線を上下に。ブースト (⑨): 青緑の筋
            if (LineSpecial.BlackStopLeft(_s) > 0)
            {
                BmBox(c, size, BmCol(BlackmarketFxDefs.Ink, BlackmarketFxDefs.StopDim));
                float sc = reduced ? 0f : now * BlackmarketFxDefs.StopFlowPxPerSec;
                BmTape(new Vector2(c.x, c.y + size.y * 0.5f - BlackmarketFxDefs.StopTape * 0.5f), new Vector2(size.x, BlackmarketFxDefs.StopTape), sc, 0.95f);
                BmTape(new Vector2(c.x, c.y - size.y * 0.5f + BlackmarketFxDefs.StopTape * 0.5f), new Vector2(size.x, BlackmarketFxDefs.StopTape), -sc, 0.95f);
            }
            else if (!reduced && LineSpecial.BlackBoostLeft(_s) > 0)
            {
                for (int i = 0; i < 5; i++)
                {
                    float u = (now * 1.4f + i * 0.21f) % 1f;
                    BmBox(new Vector2(c.x - size.x * 0.5f + size.x * u, c.y + size.y * (0.35f - 0.18f * i)), new Vector2(size.x * 0.25f, 3f), BmCol(BlackmarketFxDefs.Teal, 0.55f * Mathf.Sin(u * Mathf.PI)));
                }
            }
        }

        private static Vector2 PerimeterPoint(Vector2 c, Vector2 size, float d)
        {
            float w = size.x, h = size.y;
            Vector2 tl = c + new Vector2(-w * 0.5f, h * 0.5f);
            if (d < w) return tl + new Vector2(d, 0);
            d -= w;
            if (d < h) return tl + new Vector2(w, -d);
            d -= h;
            if (d < w) return tl + new Vector2(w - d, -h);
            d -= w;
            return tl + new Vector2(0, -h + d);
        }

        // ---------------- 店を出たあとの据え付け ----------------

        /// <summary>店を出る (OnSpecialShopClose から): 買った品を 0.12 秒ずつずらして置いた工程へ飛ばす。</summary>
        private void BmStartInstall()
        {
            if (_s == null || _s.Black.Count <= _bmCountAtOpen) return;
            float now = Time.unscaledTime;
            int bought = _s.Black.Count - _bmCountAtOpen;
            _bmFlipFrom = LineSpecial.ReversalLevel(_s.Black, _bmCountAtOpen);
            _bmFlipTo = LineSpecial.ReversalLevel(_s);
            _bmShownCount = _bmCountAtOpen;
            _bmShownLevel = _bmFlipFrom;
            _bmFlipAt = -1f;
            for (int i = 0; i < bought; i++)
                _bmThrows.Add(new BmThrow { Id = _s.Black[_bmCountAtOpen + i], T0 = now + i * BlackmarketFxDefs.ThrowGap });
            Sound(Sfx.BmLeave);
        }

        private void UpdateBmThrows(float now, bool reduced, float flash)
        {
            if (_bmThrows.Count == 0 && _bmFlipAt < 0f) { _bmShownLevel = -1; return; }
            bool hasHost = BmHostRect(out var target, out var tsize);
            for (int i = _bmThrows.Count - 1; i >= 0; i--)
            {
                var t = _bmThrows[i];
                float e = now - t.T0;
                if (e < BlackmarketFxDefs.FlyFrom) continue;
                if (e < BlackmarketFxDefs.HitAt && hasHost && !reduced)
                {
                    float u = (e - BlackmarketFxDefs.FlyFrom) / (BlackmarketFxDefs.HitAt - BlackmarketFxDefs.FlyFrom);
                    u *= u; // 手前はゆっくり、当たる直前に速く (ease-in)
                    BmPut(BlackmarketArt.Item(t.Id), Color.white, Vector2.Lerp(Vector2.zero, target, u), Vector2.one * (BlackmarketFxDefs.ItemSize * Mathf.Lerp(3.2f, 1.8f, u)), u * 360f);
                    continue;
                }
                if (e < BlackmarketFxDefs.HitAt && !reduced) continue;
                _bmThrows.RemoveAt(i);
                _bmShownCount++;
                _bmPunchAt = now;
                if (hasHost) BmHitFx(target, tsize, flash, reduced);
                if (_bmThrows.Count == 0 && _bmFlipTo > _bmFlipFrom) _bmFlipAt = now + BlackmarketFxDefs.FlipAfterHit;
                else if (_bmThrows.Count == 0) _bmFlipAt = now + 0.05f;
            }
            if (_bmThrows.Count == 0 && _bmFlipAt >= 0f && now >= _bmFlipAt)
            {
                _bmFlipAt = -1f;
                _bmShownLevel = -1;
                if (_bmFlipTo > _bmFlipFrom)
                {
                    Sound(Sfx.BmReverse);
                    if (hasHost) BmFlipFx(target, tsize, flash, reduced, _bmFlipTo);
                }
            }
        }

        private void BmHitFx(Vector2 c, Vector2 size, float flash, bool reduced)
        {
            if (reduced) return;
            if (flash > 0f)
            {
                var f = FxRect("BmHitFlash", c, size);
                var fi = S.Image(f, "F", null, Color.white, false);
                S.Stretch(fi.rectTransform);
                float a = BlackmarketFxDefs.HitFlash * flash;
                AddFx(f, BlackmarketFxDefs.HitFlashSeconds, u => fi.color = BmCol(BlackmarketFxDefs.Red, a * (1 - u)));
            }
            BmRing(c, BmCol(BlackmarketFxDefs.Red, 1f), 30f, 200f, BlackmarketFxDefs.HitRingSeconds, 0f);
            BmShards(c, 8, BmCol(BlackmarketFxDefs.Red, 1f), BlackmarketFxDefs.HitShardSeconds);
        }

        private void BmFlipFx(Vector2 c, Vector2 size, float flash, bool reduced, int level)
        {
            if (reduced) return;
            if (flash > 0f)
            {
                var f = FxRect("BmFlipFlash", c, size);
                var fi = S.Image(f, "F", null, Color.white, false);
                S.Stretch(fi.rectTransform);
                float a = BlackmarketFxDefs.TealFlash * flash;
                AddFx(f, 0.5f, u => fi.color = BmCol(BlackmarketFxDefs.Teal, a * (1 - u)));
            }
            int rings = level >= 2 ? 3 : 2;
            for (int i = 0; i < rings; i++) BmRing(c, BmCol(BlackmarketFxDefs.Teal, 1f), 40f, 240f + 60f * i, 0.8f, i * 0.12f);
            BmShards(c, level >= 2 ? 16 : 10, BmCol(BlackmarketFxDefs.Teal, 1f), 0.8f);
        }

        /// <summary>広がる菱形の輪 (r0 → r1)。</summary>
        private void BmRing(Vector2 c, Color color, float r0, float r1, float dur, float delay)
        {
            var rt = FxRect("BmRing", c, Vector2.one * r0);
            var img = S.Image(rt, "R", S.CutRing(10, 3), color);
            S.Stretch(img.rectTransform);
            rt.localRotation = Quaternion.Euler(0, 0, 45f);
            AddFx(rt, dur, u =>
            {
                float r = Mathf.Lerp(r0, r1, EaseOut(u));
                rt.sizeDelta = Vector2.one * r;
                img.color = Alpha(color, 0.9f * (1 - u));
            }, delay);
        }

        /// <summary>飛び散る火の粉。粒の上限 (28) は、この火の粉だけ数える。</summary>
        private void BmShards(Vector2 c, int n, Color color, float dur)
        {
            for (int i = 0; i < n; i++)
            {
                if (_bmSparksLive >= BlackmarketFxDefs.SparkCount) return;
                _bmSparksLive++;
                float a = (i + Random.value * 0.6f) / n * Mathf.PI * 2f;
                float dist = Random.Range(60f, 150f);
                var rt = FxRect("BmShard", c, Vector2.one * 8f);
                var img = S.Image(rt, "S", null, color, false);
                S.Stretch(img.rectTransform);
                var dir = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
                AddFx(rt, dur, u =>
                {
                    rt.anchoredPosition = c + dir * dist * EaseOut(u);
                    img.color = Alpha(color, 1f - u);
                    if (u >= 1f) _bmSparksLive = Mathf.Max(0, _bmSparksLive - 1);
                });
            }
        }

        // ---------------- 工程の枠の札 ----------------

        private void BuildBlackTag(BlockView v)
        {
            var tag = S.Image(v.Fill.transform, "BmTag-" + v.Id, S.Cut(6), S.SlowFill);
            var rt = tag.rectTransform;
            S.Place(rt, BlackmarketFxDefs.TagX, BlackmarketFxDefs.TagY, BlackmarketFxDefs.TagW, BlackmarketFxDefs.TagH);
            tag.raycastTarget = false;
            v.BmEdge = S.Image(rt, "BmTagEdge", S.CutRing(6, 2), S.SlowRed);
            S.Stretch(v.BmEdge.rectTransform);
            v.BmEdge.raycastTarget = false;
            v.BmText = L(rt, "BmTagLabel", "", 24, S.SlowRed, TextAlignmentOptions.Center);
            S.Stretch(v.BmText.rectTransform, 4, 0, 4, 0);
            S.Fit(v.BmText, 12);
            v.BmText.raycastTarget = false;
            v.BmTag = tag.gameObject;
            v.BmTag.SetActive(false);
        }

        /// <summary>置いた工程に「▲ 困りもの ×N」「◆ 逆手 I/II」「▲止まる 0:10」「◆×3 0:08」を出す。障害の札が出ているときは障害を先にする。</summary>
        private void UpdateBmTags()
        {
            string host = _s.Black.Count > 0 ? _s.BlackStage : null;
            foreach (var kv in _blocks)
            {
                var v = kv.Value;
                if (v.BmTag == null) continue;
                bool on = host != null && kv.Key == host && !(v.FaultTag != null && v.FaultTag.activeSelf);
                if (v.BmTag.activeSelf != on) v.BmTag.SetActive(on);
                if (!on) continue;
                int level = _bmShownLevel >= 0 ? _bmShownLevel : LineSpecial.ReversalLevel(_s);
                int count = _bmThrows.Count > 0 || _bmFlipAt >= 0f ? _bmShownCount : _s.Black.Count;
                double stop = LineSpecial.BlackStopLeft(_s), boost = LineSpecial.BlackBoostLeft(_s);
                bool teal = level >= 1;
                string text;
                if (stop > 0) { text = $"▲止まる {ShopClock(stop)}"; teal = false; }
                else if (boost > 0) { text = $"◆×{(level >= 2 ? 4 : 3)} {ShopClock(boost)}"; teal = true; }
                else if (level >= 2) text = "◆ 逆手 II";
                else if (level == 1) text = "◆ 逆手 I";
                else text = $"▲ 困りもの ×{count}";
                if (v.BmText.text != text) v.BmText.text = text;
                var col = teal ? S.Teal : S.SlowRed;
                v.BmText.color = col;
                v.BmEdge.color = col;
            }
        }

        // ================= 来たとき (SpecialEntranceFx の case "blackmarket") =================

        /// <summary>角の赤いブラケット (1.1 秒)・上から下への走査線 (0.8 秒)・横に走る砂嵐の筋。動きを減らすときは呼ばれない。</summary>
        private void BlackmarketEntranceFx()
        {
            var half = FxHalf;
            var red = BmCol(BlackmarketFxDefs.Red, 1f);
            var frame = S.Rect(_spFxRoot, "BmEntranceBracket");
            S.Stretch(frame);
            var bk = new BhBracket();
            for (int i = 0; i < bk.Bars.Length; i++)
            {
                bk.Bars[i] = S.Image(frame, "Bar", null, Color.clear, false);
                bk.Bars[i].raycastTarget = false;
                var rt = bk.Bars[i].rectTransform;
                rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
            }
            AddFx(frame, BlackmarketFxDefs.EntranceBracketSeconds, u =>
            {
                float a = 0.9f * (u < 0.2f ? u / 0.2f : 1 - (u - 0.2f) / 0.8f);
                bk.Set(Vector2.zero, half * 2f - new Vector2(36, 36), 120 + 60 * (1 - u), 4, Alpha(red, a));
            });

            var scan = S.Rect(_spFxRoot, "BmEntranceScan");
            scan.anchorMin = scan.anchorMax = scan.pivot = new Vector2(0.5f, 0.5f);
            scan.sizeDelta = new Vector2(half.x * 2f, 62);
            var glow = S.Image(scan, "Glow", S.VerticalGradient(Alpha(red, 0f), Alpha(red, 1f)), Color.white, false);
            S.Stretch(glow.rectTransform, 0, 0, 0, 2);
            glow.raycastTarget = false;
            AddFx(scan, BlackmarketFxDefs.EntranceScanSeconds, u =>
            {
                scan.anchoredPosition = new Vector2(0, half.y - u * half.y * 2f + 30f);
                glow.color = new Color(1, 1, 1, 0.35f * (1 - u));
            });

            // 砂嵐の筋 (細い横線が左右へ走る)
            for (int i = 0; i < 10; i++)
            {
                float y = Random.Range(-half.y, half.y);
                float dir = Random.value < 0.5f ? -1f : 1f;
                FxStreak(new Vector2(-dir * (half.x + 100f), y), new Vector2(dir * (half.x + 100f), y), Random.Range(160f, 420f), 3f,
                    i % 3 == 0 ? BmCol(BlackmarketFxDefs.Red, 0.7f) : new Color(0.7f, 0.75f, 0.75f, 0.35f), Random.Range(0.35f, 0.7f));
            }
        }
    }
}
