using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using WakuseiKojocho.Core.Line;
using S = WakuseiKojocho.UnitySide.ConsoleSkin;

namespace WakuseiKojocho.UnitySide
{
    /// <summary>
    /// 速さの段位とフルライン (Issue #129。Tools/design-mock-speed-rank)。
    ///
    /// - ヘッダーに段位の札: 今の段位・着いたときの何倍か・次の段位までの進み
    /// - 段位が上がると演出 (小: 札が光る / 中: 上のお知らせと光の筋 / 大: 真ん中の大きな表示・揺れ・ファンファーレ)
    /// - 下の帯にフルラインの札: 全工程が材料待ちなしで 10 秒続くと、30 秒 全工程 +10%
    /// - 待ちなしで数えている間は、各工程の下に「待ちなし」。フルラインの間はチェーンの外枠が光る
    /// </summary>
    public sealed partial class LineGame
    {
        private Image _rankChip, _rankEdge, _rankFill;
        private RectTransform _rankBar;
        private TextMeshProUGUI _rankTop, _rankName;
        private Image _fullChip, _fullEdge;
        private TextMeshProUGUI _fullText;
        private Image _fullGlow;
        private float _rankFlashUntil;

        /// <summary>数え始めて何秒から「フルラインまで」を出すか (すぐに途切れるうちは出さない)。</summary>
        private const double FullShowAfter = 2.0;

        // ================= 作る =================

        private void BuildRankChip(Transform header)
        {
            _rankChip = S.Image(header, "RankChip", S.Cut(10), S.Cell);
            S.Place(_rankChip.rectTransform, 442, 8, 236, 56);
            _rankEdge = S.Image(_rankChip.transform, "Edge", S.CutRing(10, 2), S.Line);
            S.Stretch(_rankEdge.rectTransform);
            var t = _rankChip.transform;
            _rankTop = L(t, "Top", "", 14, S.Sub);
            S.Place(_rankTop.rectTransform, 10, 3, 216, 18);
            S.Fit(_rankTop, 10);
            _rankName = L(t, "Name", "", 24, S.Text);
            S.Place(_rankName.rectTransform, 10, 19, 216, 28);
            S.Fit(_rankName, 14);
            _rankBar = S.Rect(t, "Bar");
            S.Place(_rankBar, 10, 48, 216, 4);
            var back = S.Image(_rankBar, "Back", null, S.Hex(0x1A343B));
            S.Stretch(back.rectTransform);
            _rankFill = S.Image(_rankBar, "Fill", null, S.Teal);
            var frt = _rankFill.rectTransform;
            frt.anchorMin = Vector2.zero;
            frt.anchorMax = new Vector2(0, 1);
            frt.offsetMin = frt.offsetMax = Vector2.zero;
        }

        private void BuildFullChip(RectTransform hint)
        {
            _fullChip = S.Image(hint, "FullChip", S.Cut(6), S.Hex(0x0B1F27, 0.8f));
            var rt = _fullChip.rectTransform;
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(1, 0.5f);
            rt.anchoredPosition = new Vector2(-336, 0);
            rt.sizeDelta = new Vector2(212, 60);
            _fullEdge = S.Image(rt, "Edge", S.CutRing(6, 1), S.Line);
            S.Stretch(_fullEdge.rectTransform);
            _fullText = L(rt, "Text", "", 18, S.Sub, TextAlignmentOptions.Center);
            S.Stretch(_fullText.rectTransform, 8, 2, 8, 2);
            _fullText.textWrappingMode = TextWrappingModes.Normal;
            _fullText.lineSpacing = -12;
            S.Fit(_fullText, 11);
        }

        /// <summary>工程の枠の下の「待ちなし」(フルラインを数えている間とフルラインの間)。</summary>
        private void BuildCalmTag(BlockView v, float pillH)
        {
            v.Calm = L(v.Fill.transform, "Calm-" + v.Id, "待ちなし", v.Compact ? 15 : 18, S.Teal, TextAlignmentOptions.Center);
            var rt = v.Calm.rectTransform;
            rt.anchorMin = new Vector2(0, 0);
            rt.anchorMax = new Vector2(1, 0);
            rt.pivot = new Vector2(0.5f, 0);
            rt.offsetMin = new Vector2(8, pillH + 14);
            rt.offsetMax = new Vector2(-8, pillH + 14 + (v.Compact ? 22 : 26));
            var sh = v.Calm.gameObject.AddComponent<Shadow>();
            sh.effectColor = new Color(0, 0, 0, 0.9f);
            sh.effectDistance = new Vector2(2, -2);
            v.Calm.gameObject.SetActive(false);
        }

        // ================= 毎フレーム =================

        /// <summary>工場が動いたあと (LineSim.Tick のあと) に呼ぶ: プロトコルの時間の効き目と、段位・フルライン。</summary>
        private void UpdateRank(float dt, bool playing)
        {
            if (_s == null || !playing) { AnimateRank(); return; }
            int merges = LineProtocols.Tick(_s, dt);
            if (merges > 0)
            {
                Sound(Sfx.Boost);
                Say(merges > 1 ? $"自動マージ: {merges}回マージした" : "自動マージ: 同じ Lv の2台をマージした");
                Refresh();
            }
            var f = LineRank.Tick(_s, dt);
            if ((f & LineRankFlags.RankUp) != 0) PlayRankUp();
            if ((f & LineRankFlags.FullStart) != 0) PlayFullStart();
            if ((f & LineRankFlags.FullEnd) != 0) Say("フルラインが終わった。また全工程を待ちなしにすると、もう一度");
            AnimateRank();
        }

        private void AnimateRank()
        {
            float now = Time.unscaledTime;
            if (_rankEdge != null)
            {
                bool flash = now < _rankFlashUntil;
                float k = flash ? Mathf.PingPong(now * 6f, 1f) * MotionPrefs.FlashScale : 0f; // 設定「光の点滅」
                _rankEdge.color = flash ? Color.Lerp(S.Teal, Color.white, k) : S.Line;
            }
            if (_fullGlow != null && _fullGlow.gameObject.activeSelf)
            {
                float a = Reduced ? 0.7f : 0.45f + 0.35f * Mathf.PingPong(now * 1.4f, 1f);
                _fullGlow.color = new Color(S.Teal.r, S.Teal.g, S.Teal.b, a);
            }
        }

        // ================= 表示 =================

        private void RefreshRank()
        {
            if (_s == null) return;
            if (_rankChip != null)
            {
                var cur = LineRank.Current(_s);
                var next = LineRank.Next(_s);
                double ratio = LineRank.Ratio(_s);
                _rankTop.text = next != null ? $"速さの段位　<color=#5D7A7B>次 {next.Name} ×{next.Multiplier:0}</color>" : "速さの段位　<color=#FFD36B>最高</color>";
                _rankName.text = $"{cur.Name}  <color=#46D6C8>×{RatioText(ratio)}</color>";
                _rankFill.rectTransform.anchorMax = new Vector2((float)LineRank.Progress(_s), 1);
                _rankFill.color = cur.Fx >= 3 ? S.Gold : S.Teal;
            }
            if (_fullChip != null)
            {
                bool active = LineRank.FullActive(_s);
                bool counting = !active && _s.FullCalm >= FullShowAfter;
                int pct = (int)Math.Round(LineRank.BonusOf(_s) * 100);
                if (active)
                {
                    int left = (int)Math.Ceiling(_s.FullLeft);
                    _fullText.text = $"<color=#46D6C8>フルライン</color> 全工程 +{pct}%\n<size=85%>残り {left / 60}:{left % 60:00}</size>";
                    _fullText.color = S.Text;
                    _fullEdge.color = S.Teal;
                    _fullChip.color = S.Hex(0x0E3A3A, 0.9f);
                }
                else if (counting)
                {
                    _fullText.text = $"フルラインまで\n<color=#46D6C8>あと {Math.Ceiling(LineRank.CalmLeft(_s)):0} 秒</color>";
                    _fullText.color = S.Text;
                    _fullEdge.color = S.TealDeep;
                    _fullChip.color = S.Hex(0x0B1F27, 0.8f);
                }
                else
                {
                    _fullText.text = $"フルライン\n<size=80%>全工程 待ちなし {LineRank.CalmNeed(_s):0}秒で +{pct}%</size>";
                    _fullText.color = S.Dim;
                    _fullEdge.color = S.Line;
                    _fullChip.color = S.Hex(0x0B1F27, 0.8f);
                }
            }
            // 工程の「待ちなし」
            bool showCalm = LineRank.FullActive(_s) || _s.FullCalm >= FullShowAfter;
            foreach (var v in _blocks.Values)
            {
                if (v.Calm == null) continue;
                bool on = showCalm && LineRank.StageCalm(_s, v.Id) && _selStage == null;
                if (v.Calm.gameObject.activeSelf != on) v.Calm.gameObject.SetActive(on);
            }
            // フルラインの外枠
            bool glow = LineRank.FullActive(_s) && _chain != null;
            if (glow && _fullGlow == null)
            {
                _fullGlow = S.Image(_chain, "FullGlow", S.CutRing(14, 4), S.Teal);
                S.Stretch(_fullGlow.rectTransform, -6, -6, -6, -6);
                _fullGlow.raycastTarget = false;
            }
            if (_fullGlow != null)
            {
                if (_fullGlow.gameObject.activeSelf != glow) _fullGlow.gameObject.SetActive(glow);
                if (glow) _fullGlow.transform.SetAsLastSibling();
            }
        }

        private static string RatioText(double r) => r >= 100 ? r.ToString("0") : r >= 10 ? r.ToString("0.#") : r.ToString("0.0#");

        // ================= 演出 =================

        private void PlayRankUp()
        {
            var cur = LineRank.Current(_s);
            _rankFlashUntil = Time.unscaledTime + 1.6f;
            if (_rankChip != null)
            {
                var rt = _rankChip.rectTransform;
                AddFx(rt, 0.5f, u => rt.localScale = Vector3.one * (Reduced ? 1f : 1f + 0.12f * Mathf.Sin(u * Mathf.PI)), 0, true);
            }
            string wind = _s.TailwindLeft > 0 ? $"段位の追い風　{_s.TailwindLeft:0}秒 全工程 ×2" : null;
            if (cur.Fx >= 3)
            {
                CenterBanner("SPEED RANK UP", $"{cur.Name}", $"×{cur.Multiplier:0}　着陸したときの {cur.Multiplier:0} 倍の速さ", S.Gold, 3.2f, 92);
                if (!Reduced) _shakeUntil = Time.unscaledTime + 0.3f;
                Sound(Sfx.Fanfare);
                if (wind != null) ShowToast("段位の追い風", wind, null, S.Teal, 2.6f);
            }
            else if (cur.Fx >= 2)
            {
                ShowToast("SPEED RANK UP", $"{cur.Name} ×{cur.Multiplier:0} 到達", wind, S.Teal, 2.8f);
                LightSweep();
                Sound(Sfx.Boost);
            }
            else
            {
                Sound(Sfx.Click);
                if (wind != null) ShowToast($"{cur.Name} ×{cur.Multiplier:0}", wind, null, S.Teal, 2.2f);
            }
            Say($"速さの段位が {cur.Name} (着陸したときの ×{cur.Multiplier:0}) になった");
            RefreshRank();
        }

        private void PlayFullStart()
        {
            int pct = (int)Math.Round(LineRank.BonusOf(_s) * 100);
            CenterBanner(null, "フルライン", $"{_s.Layout.Stages.Count} 工程とも待ちなしで {LineRank.CalmNeed(_s):0} 秒　<color=#46D6C8>30 秒 全工程 +{pct}%</color>", S.Teal, 2.4f, 60);
            Sound(Sfx.Boost);
            Say($"フルライン！ 30秒のあいだ全工程 +{pct}%");
            RefreshRank();
        }

        /// <summary>真ん中の大きな表示 (段位の大きな上がり・フルラインの始まり)。押しても下は邪魔しない。</summary>
        private void CenterBanner(string eyebrow, string title, string sub, Color tone, float dur, float titleSize)
        {
            if (_fxLayer == null) return;
            var rt = FxRect("Banner", new Vector2(0, 60), new Vector2(900, eyebrow != null ? 220 : 170));
            var g = rt.gameObject.AddComponent<CanvasGroup>();
            g.blocksRaycasts = false;
            var p = S.Panel(rt, "Panel", new Color(4 / 255f, 14 / 255f, 20 / 255f, 0.88f), tone, 14);
            S.Stretch(p.rectTransform);
            float y = 16;
            if (eyebrow != null)
            {
                var e = L(rt, "Eyebrow", eyebrow, 20, S.Sub, TextAlignmentOptions.Center);
                e.characterSpacing = 30;
                S.Place(e.rectTransform, 20, y, 860, 28);
                y += 30;
            }
            var t = L(rt, "Title", title, titleSize, tone, TextAlignmentOptions.Center);
            S.Place(t.rectTransform, 20, y, 860, titleSize + 12);
            S.Fit(t, 30);
            var sh = t.gameObject.AddComponent<Shadow>();
            sh.effectColor = new Color(0, 0, 0, 0.85f);
            sh.effectDistance = new Vector2(3, -3);
            y += titleSize + 14;
            var s2 = L(rt, "Sub", sub, 26, S.Text, TextAlignmentOptions.Center);
            S.Place(s2.rectTransform, 20, y, 860, 36);
            S.Fit(s2, 14);
            AddFx(rt, dur, u =>
            {
                g.alpha = InHoldOut(u, 0.08f, 0.8f);
                float s = Reduced ? 1f : u < 0.08f ? Mathf.Lerp(0.7f, 1.05f, u / 0.08f) : u < 0.14f ? Mathf.Lerp(1.05f, 1f, (u - 0.08f) / 0.06f) : 1f;
                rt.localScale = Vector3.one * s;
            });
        }

        /// <summary>チェーンの上を左から右へ流れる光の筋 (段位の中くらいの上がり)。</summary>
        private void LightSweep()
        {
            if (Reduced || _chain == null || _fxLayer == null) return;
            var c = new Vector3[4];
            _chain.GetWorldCorners(c);
            Vector2 a = _fxLayer.InverseTransformPoint(c[0]);
            Vector2 b = _fxLayer.InverseTransformPoint(c[2]);
            Vector2 center = (a + b) * 0.5f - _fxLayer.rect.center;
            float w = Mathf.Abs(b.x - a.x), h = Mathf.Abs(b.y - a.y);
            var rt = FxRect("Sweep", center, new Vector2(140, h));
            rt.localRotation = Quaternion.Euler(0, 0, -12);
            var img = S.Image(rt, "G", S.Glow(), new Color(0.8f, 1f, 0.97f, 0.0f));
            S.Stretch(img.rectTransform);
            AddFx(rt, 0.9f, u =>
            {
                rt.anchoredPosition = center + new Vector2(Mathf.Lerp(-w * 0.55f, w * 0.55f, EaseOut(u)), 0);
                img.color = new Color(0.8f, 1f, 0.97f, 0.55f * Mathf.Sin(u * Mathf.PI));
            });
        }

        // ================= 確かめ用 =================

        private void ProbeRank(string[] p)
        {
            if (p.Length > 2 && p[1] == "set" && int.TryParse(p[2], out int n))
            {
                n = Mathf.Clamp(n, 1, LineRank.Ranks.Count - 1);
                double speed = LineRank.Speed(_s);
                if (speed <= 1e-12) return;
                _s.RankBase = speed / (LineRank.Ranks[n].Multiplier * 1.05);
                _s.RankBest = n;
                PlayRankUp();
            }
        }

        private void ProbeFull(string[] p)
        {
            string a = p.Length > 1 ? p[1] : "";
            if (a == "on")
            {
                _s.FullLeft = LineRank.BonusSeconds;
                _s.FullCalm = 0;
                _s.FullCount++;
                PlayFullStart();
            }
            else if (a == "calm" && p.Length > 2 && double.TryParse(p[2], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var sec))
            {
                _s.FullLeft = 0;
                _s.FullCalm = sec;
            }
            else if (a == "off") { _s.FullLeft = 0; _s.FullCalm = 0; }
        }

        private void AppendRankProbe(System.Text.StringBuilder sb)
        {
            var cur = LineRank.Current(_s);
            sb.Append(",\"rank\":{\"index\":").Append(_s.RankBest)
              .Append(",\"name\":\"").Append(cur.Name).Append('"')
              .Append(",\"ratio\":").Append(LineRank.Ratio(_s).ToString("0.###", System.Globalization.CultureInfo.InvariantCulture))
              .Append(",\"base\":").Append(_s.RankBase.ToString("0.#####", System.Globalization.CultureInfo.InvariantCulture))
              .Append("},\"full\":{\"active\":").Append(LineRank.FullActive(_s) ? "true" : "false")
              .Append(",\"calm\":").Append(_s.FullCalm.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture))
              .Append(",\"left\":").Append(_s.FullLeft.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture))
              .Append(",\"count\":").Append(_s.FullCount).Append('}');
        }
    }
}
