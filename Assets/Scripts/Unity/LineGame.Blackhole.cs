using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using WakuseiKojocho.Core.Line;
using S = WakuseiKojocho.UnitySide.ConsoleSkin;

namespace WakuseiKojocho.UnitySide
{
    /// <summary>
    /// 特殊イベント「ブラックホール」のミニゲーム「全員を守れ」(Issue #253。モック Tools/design-mock-blackhole-hold が見た目・動き・時間割・音の正解。
    /// 数値はすべて仮)。決まりと計算は Core の <see cref="LineBlackholeHold"/>。ここは表示と入力と音だけ。
    ///
    /// - 入った時点で自動で発生の演出 (約 3.8 秒・タップでとばせる) → 20 秒のゲーム → 結果 (既存の <c>FinishSpecialGame</c>。ボタンは「工場へ戻る」だけ)
    /// - 演出のあいだは噴射できない。酸素と工場は、ミニゲームの画面を開いている間ずっと止まる (LineGame.Special.cs の SpecialOpen)
    /// - 設備をタップすると、中心から 76px 以内でいちばん近い 1 台を外へ弾く (噴射。ため置き 5 つ・毎秒 3 つ)
    /// - 降着円盤・星・ひび・衝撃波・尾は <see cref="VectorGraphic"/> (1 枚のメッシュ) で描く。いまのキャンバスは Screen Space Overlay で
    ///   Particle System / LineRenderer が描けないため。粒の数は <see cref="BhDiskCount"/> ・<see cref="BhStarCount"/> で減らせる (仮)
    /// - 画面の拡大と揺れはアリーナの RectTransform の scale と位置で作る
    /// - 負けたときの題名の色は、実装は赤 (S.SlowRed。FinishSpecialGame のまま)・モックは灰色で、未決
    /// - 変更前は「針バー」(6 秒・長押しで逆噴射)
    /// </summary>
    public sealed partial class LineGame
    {
        private const float BhW = 1760, BhH = 970, BhAW = 1704, BhAH = 560, BhCx = 852, BhCy = 280, BhSc = 500, BhIntro = 3.8f;
        private const int BhDiskCount = 320, BhStarCount = 230; // (モックは粒 560・星 230。重ければ減らす)
        private const float BhRH = (float)LineBlackholeHold.LoseR * BhSc;

        private sealed class BhTile
        {
            public RectTransform Root;
            public Image Edge, Fill, Icon, LvBg;
            public TextMeshProUGUI Lv;
            public readonly List<Vector2> Trail = new List<Vector2>();
        }

        private LineBlackholeHold _bh;
        private bool _bhLayoutOn, _bhIntroOn, _bhJumped;
        private float _bhIT, _bhVT, _bhShakeUntil;
        private int _bhLandNext;
        private bool _bhCueOmen, _bhCueImpact, _bhCueBanner, _bhCueReady;
        private float _bhDangerAt = -9f;

        private RectTransform _spGameBox;
        private GameObject _spGameOx;
        private RectTransform _bhRoot, _bhArena;
        private VectorGraphic _bhDyn;
        private Image _bhSpot, _bhVeil, _bhBarTop, _bhBarBot, _bhHaloBase;
        private readonly Image[] _bhHalo = new Image[4];
        private readonly BhTile[] _bhTiles = new BhTile[LineBlackholeHold.MaxUnits];
        private readonly Image[] _bhSegs = new Image[5];
        private RectTransform _bhMeterFill, _bhBarFill;
        private Image _bhMeterFillImg;
        private TextMeshProUGUI _bhTimeT, _bhPullT, _bhLvNote, _bhCap, _bhBan1, _bhBan2, _bhSkip, _bhWarnT, _bhNearT, _bhResTitle, _bhResBody;
        private GameObject _bhHud, _bhWarn, _bhNear, _bhBanRoot, _bhRes;
        private RectTransform _bhNearBg, _bhBanBox, _bhBan2Box;
        private Image _bhNearEdge;
        private CanvasGroup _bhBanGroup;

        // 粒 (降着円盤・星)
        private readonly float[] _bhDa = new float[BhDiskCount], _bhDr = new float[BhDiskCount], _bhDf = new float[BhDiskCount], _bhDs = new float[BhDiskCount];
        private readonly float[] _bhSa = new float[BhStarCount], _bhSd = new float[BhStarCount], _bhSs = new float[BhStarCount], _bhSt = new float[BhStarCount], _bhSv = new float[BhStarCount];
        private bool _bhParts;

        private static Color BhC(int r, int g, int b, float a) => new Color(r / 255f, g / 255f, b / 255f, a);
        private static float BhCl(float x) => Mathf.Clamp01(x);
        private static float BhEob(float x) { const float c1 = 1.70158f, c3 = c1 + 1f; x -= 1f; return 1f + c3 * x * x * x + c1 * x * x; }

        private static Color BhDiskColor(float f, float al)
        {
            if (f < 0.18f) return BhC(255, 240, 200, al);
            if (f < 0.5f) { float u = (f - 0.18f) / 0.32f; return BhC(255, Mathf.RoundToInt(240 - 100 * u), Mathf.RoundToInt(200 - 140 * u), al); }
            float u2 = Mathf.Min(1f, (f - 0.5f) / 0.5f);
            return BhC(Mathf.RoundToInt(255 - 185 * u2), Mathf.RoundToInt(140 + 74 * u2), Mathf.RoundToInt(60 + 140 * u2), al);
        }

        // ================= 作る =================

        /// <summary>ミニゲームの箱 (BuildSpecialGamePanel) の中に、ブラックホール用の層を作る。ふだんは隠れていて、入ったときだけ箱が大きくなる。</summary>
        private void BuildBlackholeLayer(RectTransform box)
        {
            _bhRoot = S.Rect(box, "Blackhole");
            S.Stretch(_bhRoot, 3, 3, 3, 3);
            var sky = S.Image(_bhRoot, "Sky", null, S.Hex(0x04101A), false);
            S.Stretch(sky.rectTransform);
            sky.raycastTarget = false;
            // 星雲 (やわらかい丸を重ねる) と、動かない星
            Nebula(_bhRoot, 260, 760, 520, BhC(20, 110, 120, 0.30f));
            Nebula(_bhRoot, 1500, 200, 560, BhC(40, 50, 130, 0.34f));
            Nebula(_bhRoot, 1250, 820, 420, BhC(70, 40, 120, 0.22f));
            Nebula(_bhRoot, 520, 180, 380, BhC(30, 150, 150, 0.16f));
            Nebula(_bhRoot, 900, 500, 640, BhC(10, 60, 80, 0.22f));
            var stars = new GameObject("Stars", typeof(RectTransform)).AddComponent<VectorGraphic>();
            stars.transform.SetParent(_bhRoot, false);
            S.Place(stars.rectTransform, 0, 0, BhW, BhH);
            stars.raycastTarget = false;
            stars.Begin();
            var rng = new System.Random(11);
            for (int i = 0; i < 520; i++)
            {
                float sz = rng.NextDouble() < 0.06 ? 2f : 1f;
                stars.Rect((float)rng.NextDouble() * BhW, (float)rng.NextDouble() * BhH, sz, sz, BhC(220, 240, 240, 0.25f + (float)rng.NextDouble() * 0.6f));
            }
            for (int k = 0; k < 14; k++)
            {
                float kx = (float)rng.NextDouble() * BhW, ky = (float)rng.NextDouble() * BhH;
                stars.Rect(kx, ky, 3, 3, BhC(255, 236, 190, 0.9f));
                stars.Rect(kx - 4, ky + 1, 11, 1, BhC(255, 236, 190, 0.25f));
                stars.Rect(kx + 1, ky - 4, 1, 11, BhC(255, 236, 190, 0.25f));
            }
            stars.End();

            // 見出し
            var tag = S.Image(_bhRoot, "Tag", S.Cut(4), S.Hex(0x0A1C24));
            S.Place(tag.rectTransform, 28, 22, 360, 36);
            var tagL = L(tag.transform, "Label", "イベント ブラックホール", 24, S.Sub, TextAlignmentOptions.Center);
            S.Stretch(tagL.rectTransform, 6, 0, 6, 0);
            var title = L(_bhRoot, "Title", "全員を守れ　1 台でも吸われたらアウト", 48, S.Text);
            S.Place(title.rectTransform, 28, 62, 1300, 64);
            _bhLvNote = L(_bhRoot, "LvNote", "", 24, S.Teal, TextAlignmentOptions.Right);
            S.Place(_bhLvNote.rectTransform, 1000, 36, 732, 36);

            BuildBhArena();

            _bhTimeT = L(_bhRoot, "Left", "", 48, S.Text);
            S.Place(_bhTimeT.rectTransform, 28, 762, 700, 60);
            _bhPullT = L(_bhRoot, "Pull", "", 36, S.Gold, TextAlignmentOptions.Right);
            S.Place(_bhPullT.rectTransform, 1000, 770, 732, 48);
            var track = S.Image(_bhRoot, "Track", S.Cut(4), S.Hex(0x0A1C24));
            S.Place(track.rectTransform, 28, 826, BhAW, 14);
            var fill = S.Image(track.transform, "Fill", null, S.Gold, false);
            _bhBarFill = fill.rectTransform;
            _bhBarFill.anchorMin = new Vector2(0, 0);
            _bhBarFill.anchorMax = new Vector2(0, 1);
            _bhBarFill.pivot = new Vector2(0, 0.5f);
            _bhBarFill.offsetMin = _bhBarFill.offsetMax = Vector2.zero;
            var help = S.Panel(_bhRoot, "Help", BhC(2, 8, 12, 0.92f), S.Hex(0x2E5E66), 12);
            S.Place(help.rectTransform, 28, 856, 1000, 96);
            var h1 = L(help.transform, "H1", "設備をタップ → その 1 台を外へ弾く", 36, S.Text);
            S.Place(h1.rectTransform, 24, 8, 950, 44);
            var h2 = L(help.transform, "H2", "噴射 1 つぶん。いちばん中心に近い設備から。右下の数字は Lv。", 24, S.Text);
            S.Place(h2.rectTransform, 24, 58, 950, 32);
            S.Fit(h2, 18);
            _bhRoot.gameObject.SetActive(false);
        }

        private void Nebula(Transform parent, float cx, float cy, float r, Color c)
        {
            for (int i = 0; i < 5; i++)
            {
                float rr = r * (1f - i * 0.18f);
                var d = S.Image(parent, "Neb", S.Disc(), new Color(c.r, c.g, c.b, c.a * 0.28f), false);
                S.Place(d.rectTransform, cx - rr, cy - rr, rr * 2, rr * 2);
            }
        }

        private void BuildBhArena()
        {
            var bg = S.Image(_bhRoot, "Arena", null, BhC(1, 5, 8, 0.30f), false);
            _bhArena = bg.rectTransform;
            S.Place(_bhArena, 28, 190, BhAW, BhAH);
            bg.raycastTarget = true;
            bg.gameObject.AddComponent<RectMask2D>();
            bg.gameObject.AddComponent<BhArenaRelay>().Down = OnBlackholeTap;
            var edge = S.Image(_bhArena, "Edge", S.CutRing(4, 2), S.Line);
            S.Stretch(edge.rectTransform);

            // ブラックホールのやわらかい光 (丸を重ねる)
            for (int i = 0; i < _bhHalo.Length; i++)
            {
                _bhHalo[i] = S.Image(_bhArena, "Halo" + i, S.Disc(), BhC(255, 160, 80, 0.1f), false);
                _bhHalo[i].raycastTarget = false;
            }
            _bhSpot = S.Image(_bhArena, "Spot", S.Disc(), BhC(255, 235, 190, 0f), false);
            _bhSpot.raycastTarget = false;

            _bhDyn = new GameObject("Dyn", typeof(RectTransform)).AddComponent<VectorGraphic>();
            _bhDyn.transform.SetParent(_bhArena, false);
            S.Place(_bhDyn.rectTransform, 0, 0, BhAW, BhAH);
            _bhDyn.raycastTarget = false;

            for (int i = 0; i < _bhTiles.Length; i++) _bhTiles[i] = BuildBhTile(i);

            // 噴射のたまりと、のこり (左上)
            var hud = S.Image(_bhArena, "Hud", S.Cut(4), BhC(2, 8, 12, 0.82f));
            S.Place(hud.rectTransform, 16, 16, 340, 206);
            _bhHud = hud.gameObject;
            var lb1 = L(hud.transform, "L1", "噴射のたまり", 36, S.Text);
            S.Place(lb1.rectTransform, 18, 10, 304, 44);
            for (int i = 0; i < 5; i++)
            {
                _bhSegs[i] = S.Image(hud.transform, "Seg" + i, null, S.Teal, false);
                S.Place(_bhSegs[i].rectTransform, 18 + i * 60, 62, 54, 28);
            }
            var lb2 = L(hud.transform, "L2", "のこり", 36, S.Text);
            S.Place(lb2.rectTransform, 18, 106, 304, 44);
            var mt = S.Image(hud.transform, "Meter", null, S.Hex(0x0A1C24), false);
            S.Place(mt.rectTransform, 18, 160, 304, 28);
            _bhMeterFillImg = S.Image(mt.transform, "Fill", null, S.TealDeep, false);
            _bhMeterFill = _bhMeterFillImg.rectTransform;
            _bhMeterFill.anchorMin = new Vector2(0, 0);
            _bhMeterFill.anchorMax = new Vector2(0, 1);
            _bhMeterFill.pivot = new Vector2(0, 0.5f);
            _bhMeterFill.offsetMin = _bhMeterFill.offsetMax = Vector2.zero;

            // 大きな引力の知らせ (右上)
            var warn = S.Panel(_bhArena, "Warn", BhC(2, 8, 12, 0.86f), S.Gold, 8);
            S.Place(warn.rectTransform, BhAW - 16 - 560, 16, 560, 72);
            _bhWarn = warn.gameObject;
            _bhWarnT = L(warn.transform, "T", "", 48, S.Gold, TextAlignmentOptions.Center);
            S.Stretch(_bhWarnT.rectTransform, 8, 0, 8, 0);
            S.Fit(_bhWarnT, 36);
            _bhWarn.SetActive(false);

            // いちばん危ない設備 (左下)
            var near = S.Image(_bhArena, "Near", S.Cut(4), BhC(2, 8, 12, 0.88f));
            _bhNearBg = near.rectTransform;
            S.Place(_bhNearBg, 16, BhAH - 76, 900, 60);
            _bhNear = near.gameObject;
            _bhNearEdge = S.Image(near.transform, "Edge", S.CutRing(4, 3), S.Hex(0x2E5E66));
            S.Stretch(_bhNearEdge.rectTransform);
            _bhNearT = L(near.transform, "T", "", 36, S.Text, TextAlignmentOptions.Left);
            S.Place(_bhNearT.rectTransform, 20, 8, 860, 44);

            // 演出の文字・バナー・黒い帯・暗がり
            _bhCap = L(_bhArena, "Cap", "", 48, Color.white, TextAlignmentOptions.Center, false);
            S.Place(_bhCap.rectTransform, 0, 36, BhAW, 150);
            var sh = _bhCap.gameObject.AddComponent<Shadow>();
            sh.effectColor = new Color(0, 0, 0, 0.9f);
            sh.effectDistance = new Vector2(3, -3);
            var ban = S.Rect(_bhArena, "Banner");
            S.Place(ban, 0, 84, BhAW, 230);
            _bhBanRoot = ban.gameObject;
            _bhBanGroup = ban.gameObject.AddComponent<CanvasGroup>();
            _bhBanGroup.blocksRaycasts = false;
            var b1 = S.Panel(ban, "B1", BhC(2, 8, 12, 0.78f), S.Gold, 24);
            _bhBanBox = b1.rectTransform;
            S.Place(_bhBanBox, (BhAW - 1180) / 2f, 0, 1180, 130);
            _bhBan1 = L(b1.transform, "T", "ブラックホール発生！", 96, S.Gold, TextAlignmentOptions.Center, false);
            S.Stretch(_bhBan1.rectTransform, 10, 0, 10, 0);
            var b2 = S.Image(ban, "B2", null, BhC(2, 8, 12, 0.78f), false);
            _bhBan2Box = b2.rectTransform;
            S.Place(_bhBan2Box, (BhAW - 1000) / 2f, 148, 1000, 56);
            _bhBan2 = L(b2.transform, "T", "設備が引き寄せられている。全員を守りきれ", 36, Color.white, TextAlignmentOptions.Center, false);
            S.Stretch(_bhBan2.rectTransform, 8, 0, 8, 0);
            _bhBanRoot.SetActive(false);

            _bhVeil = S.Image(_bhArena, "Veil", null, new Color(0.01f, 0.03f, 0.05f, 0f), false);
            S.Stretch(_bhVeil.rectTransform);
            _bhBarTop = S.Image(_bhArena, "BarTop", null, Color.black, false);
            _bhBarBot = S.Image(_bhArena, "BarBot", null, Color.black, false);
            var skip = S.Image(_bhArena, "SkipBg", null, BhC(2, 8, 12, 0.78f), false);
            S.Place(skip.rectTransform, BhAW - 16 - 250, BhAH - 14 - 44, 250, 44);
            _bhSkip = L(skip.transform, "T", "タップでとばす", 24, S.Sub, TextAlignmentOptions.Center);
            S.Stretch(_bhSkip.rectTransform, 4, 0, 4, 0);

            // 結果 (勝ち・アウト)。ボタン「工場へ戻る」は箱の _spGameA を上に重ねる
            var res = S.Image(_bhArena, "Result", null, BhC(6, 20, 26, 0.94f), false);
            S.Stretch(res.rectTransform);
            res.raycastTarget = true;
            _bhRes = res.gameObject;
            _bhResTitle = L(res.transform, "Title", "", 96, S.Gold, TextAlignmentOptions.Center, false);
            S.Place(_bhResTitle.rectTransform, 0, 90, BhAW, 120);
            _bhResBody = L(res.transform, "Body", "", 36, S.Text, TextAlignmentOptions.Center);
            _bhResBody.textWrappingMode = TextWrappingModes.Normal;
            S.Place(_bhResBody.rectTransform, 160, 230, BhAW - 320, 120);
            _bhRes.SetActive(false);
        }

        private BhTile BuildBhTile(int i)
        {
            var t = new BhTile();
            t.Root = S.Rect(_bhArena, "Unit" + i);
            t.Root.anchorMin = t.Root.anchorMax = t.Root.pivot = new Vector2(0, 1);
            t.Root.sizeDelta = new Vector2(84, 84);
            t.Edge = S.Image(t.Root, "Edge", null, S.TealDeep, false);
            S.Stretch(t.Edge.rectTransform);
            t.Fill = S.Image(t.Root, "Fill", null, BhC(6, 20, 26, 0.95f), false);
            S.Stretch(t.Fill.rectTransform, 2, 2, 2, 2);
            t.Icon = S.Image(t.Root, "Icon", null, Color.white, false);
            S.Place(t.Icon.rectTransform, 4, 4, 76, 76);
            t.Icon.preserveAspect = true;
            t.LvBg = S.Image(t.Root, "LvBg", null, S.Hex(0x0F2A33), false);
            S.Place(t.LvBg.rectTransform, 50, 56, 44, 26);
            t.Lv = L(t.LvBg.transform, "Lv", "", 24, S.Gold, TextAlignmentOptions.Center, false);
            S.Stretch(t.Lv.rectTransform);
            t.Root.gameObject.SetActive(false);
            return t;
        }

        // ================= はじまり・おわり =================

        private void SpecialBlackholeLayout(bool on)
        {
            if (_spGameBox == null || _bhRoot == null) return;
            _bhLayoutOn = on;
            if (on) Center(_spGameBox, BhW, BhH); else Center(_spGameBox, SpGameW, SpGameH);
            _bhRoot.gameObject.SetActive(on);
            // ふだんのミニゲームの題名・説明・得点・時間・遊ぶ場所は隠す
            if (_spGameTitle != null) _spGameTitle.gameObject.SetActive(!on);
            if (_spGameDesc != null) _spGameDesc.gameObject.SetActive(!on);
            if (_spGameScore != null) _spGameScore.gameObject.SetActive(!on);
            if (_spGameTime != null) _spGameTime.gameObject.SetActive(!on);
            if (_spPlay != null) _spPlay.gameObject.SetActive(!on);
            if (_spGameOx != null) _spGameOx.SetActive(!on);
            if (!on)
            {
                S.Place((RectTransform)_spGameA.transform, SpGameW - 400, SpGameH - 108, 360, 76);
                _spGameBox.localScale = Vector3.one;
            }
        }

        private void StartBlackholeGame()
        {
            SpecialBlackholeLayout(true);
            int seed = unchecked(_s.SpecialCount * 7919 + _s.Planet * 131 + (int)_s.Shipped);
            _bh = new LineBlackholeHold(_s, seed);
            _bhIntroOn = true;
            _bhJumped = false;
            _bhIT = 0f;
            _bhVT = 0f;
            _bhLandNext = 0;
            _bhCueOmen = _bhCueImpact = _bhCueBanner = _bhCueReady = false;
            _bhDangerAt = -9f;
            _bhShakeUntil = 0f;
            _spDur = BhIntro + (float)LineBlackholeHold.Duration;
            string rope = LineSpecial.BlackholePullOf(_s) < 0.999 ? $"　重力の綱で引力 ×{LineSpecial.BlackholePullOf(_s):0.00}" : "";
            _bhLvNote.text = $"設備 {_bh.Units.Count} 台{(_bh.Hidden > 0 ? $" (Lv の上位 {_bh.Units.Count} 台を出す)" : "")}{rope}";
            _bhRes.SetActive(false);
            _spGameA.gameObject.SetActive(false);
            _bhBanRoot.SetActive(false);
            _bhWarn.SetActive(false);
            _bhCap.text = "";
            InitBhParticles();
            for (int i = 0; i < _bhTiles.Length; i++)
            {
                var tile = _bhTiles[i];
                tile.Trail.Clear();
                bool has = i < _bh.Units.Count;
                tile.Root.gameObject.SetActive(has);
                if (!has) continue;
                var u = _bh.Units[i];
                tile.Icon.sprite = IconLibrary.Facility(u.Kind);
                tile.Lv.text = u.Tier.ToString();
            }
            if (_audio != null) _audio.PrepareBgmWarp();
            DrawBlackhole(0f);
        }

        private void InitBhParticles()
        {
            var rng = new System.Random(5);
            for (int i = 0; i < BhDiskCount; i++)
            {
                float f = Mathf.Pow((float)rng.NextDouble(), 1.5f);
                _bhDf[i] = f;
                _bhDr[i] = BhRH * (1.14f + f * 2.5f);
                _bhDa[i] = (float)rng.NextDouble() * Mathf.PI * 2f;
                _bhDs[i] = 0.7f + (float)rng.NextDouble() * 1.7f;
            }
            for (int j = 0; j < BhStarCount; j++)
            {
                _bhSa[j] = (float)rng.NextDouble() * Mathf.PI * 2f;
                _bhSd[j] = 150f + (float)rng.NextDouble() * 900f;
                _bhSs[j] = 0.5f + (float)rng.NextDouble() * 1.6f;
                _bhSt[j] = (float)rng.NextDouble() * 6.28f;
                _bhSv[j] = 0.6f + (float)rng.NextDouble() * 1.4f;
            }
            _bhParts = true;
        }

        // ================= 毎フレーム =================

        private void UpdateBlackhole(float dt)
        {
            if (_bh == null) return;
            _bhVT += dt;
            if (_bhIntroOn)
            {
                float prev = _bhIT;
                _bhIT += dt;
                if (!_bhJumped) BhIntroCues(prev, _bhIT);
                if (_bhIT >= BhIntro) { _bhIntroOn = false; _bhIT = BhIntro; _bhArena.localScale = Vector3.one; }
            }
            else if (!_spDone)
            {
                var ev = _bh.Step(dt);
                if ((ev & BlackholeEvent.Warn) != 0) Alarm(Sfx.BhWarn);
                if ((ev & BlackholeEvent.Surge) != 0) Sound(Sfx.BhSurge);
                if ((ev & BlackholeEvent.Pip) != 0) Sound(Sfx.Countdown);
                if ((ev & BlackholeEvent.Danger) != 0 && Time.unscaledTime - _bhDangerAt > 0.4f) { _bhDangerAt = Time.unscaledTime; Sound(Sfx.BhDanger); }
                if (_bh.Done) { FinishSpecialGame(_bh.Won); return; }
            }
            // BGM のゆがみ (演出 0〜1.3 秒は音量だけ下げる / 衝撃から一気にゆがむ / ゲーム中は危ない設備の近さで)
            if (_audio != null && !_spDone)
            {
                if (_bhIntroOn)
                {
                    if (_bhIT < 1.3f) _audio.SetBgmWarp(0f, 1f - 0.4f * BhCl(_bhIT / 1.3f));
                    else _audio.SetBgmWarp(Mathf.Max(0.25f, 0.8f - (_bhIT - 1.3f) * 0.5f), 0.7f);
                }
                else _audio.SetBgmWarp(Mathf.Clamp01(0.18f + (float)_bh.Nearness * 0.62f + (LineBlackholeHold.IsSurge(_bh.T) ? 0.2f : 0f)), 0.85f);
            }
            DrawBlackhole(dt);
        }

        private void BhIntroCues(float prev, float now)
        {
            if (!_bhCueOmen && now >= 0f) { _bhCueOmen = true; Sound(Sfx.BhOmen); }
            if (!_bhCueImpact && now >= 1.3f) { _bhCueImpact = true; Sound(Sfx.BhImpact); }
            if (!_bhCueBanner && now >= 1.9f) { _bhCueBanner = true; Sound(Sfx.BhBanner); }
            while (_bhLandNext < _bh.Units.Count && now >= 2.7f + _bhLandNext * 0.07f)
            {
                if (_audio != null) _audio.PlayBhLand(_bhLandNext);
                _bhLandNext++;
            }
            if (!_bhCueReady && now >= 3.2f) { _bhCueReady = true; Sound(Sfx.BhReady); }
        }

        private void OnBlackholeTap(PointerEventData ev)
        {
            if (_bh == null || _spDone || _spGame != "blackhole") return;
            if (_bhIntroOn)
            {
                // 演出をとばす: 鳴っている演出の音を止め、「踏ん張れ」の音だけ鳴らす
                _bhJumped = true;
                _bhIT = BhIntro;
                _bhCueReady = true;
                if (_audio != null) _audio.StopSfx();
                Sound(Sfx.BhReady);
                return;
            }
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(_bhArena, ev.position, ev.pressEventCamera, out var lp)) return;
            double x = lp.x - BhCx, y = -lp.y - BhCy;
            int idx = _bh.Nearest(x, y, BhSc);
            if (idx < 0) return;
            if (_bh.Thrust(idx)) Sound(Sfx.BhJet);
            else Sound(Sfx.Fail);
        }

        // ================= 描く =================

        private Vector2 BhPos(BlackholeUnit u) => new Vector2(BhCx + Mathf.Cos((float)u.Ang) * (float)u.R * BhSc, BhCy + Mathf.Sin((float)u.Ang) * (float)u.R * BhSc);

        private void DrawBlackhole(float dt)
        {
            if (_bh == null || !_bhParts) return;
            bool intro = _bhIntroOn;
            float T = intro ? _bhIT : 99f;
            bool reduced = MotionPrefs.Reduced;
            float flashK = MotionPrefs.FlashScale;
            float shakeK = MotionPrefs.ShakeScale;
            bool sg = !intro && LineBlackholeHold.IsSurge(_bh.T);
            float hz = intro ? (T < 1.3f ? 0f : BhEob(BhCl((T - 1.3f) / 0.9f))) : 1f;
            float da = intro ? BhCl((T - 1.5f) / 1.1f) : 1f;
            float RHx = BhRH * Mathf.Max(0.001f, hz);
            var c0 = new Vector2(BhCx, BhCy);
            var g = _bhDyn;
            g.Begin();

            // ---- 星 (中心へゆっくり落ちる) ----
            for (int i = 0; i < BhStarCount; i++)
            {
                float v = _bhSv[i];
                _bhSd[i] -= (5f + 2600f / (_bhSd[i] + 90f)) * v * dt * (intro ? Mathf.Max(1f, 9f - T * 3.2f) : (sg ? 2.2f : 1f));
                if (intro && T < 2.6f) _bhSa[i] += dt * 0.7f * BhCl(T / 1.2f);
                if (_bhSd[i] < RHx * 1.2f + 4f) { _bhSd[i] = 700f + UnityEngine.Random.value * 300f; _bhSa[i] = UnityEngine.Random.value * 6.283f; }
                float ca = Mathf.Cos(_bhSa[i]), sa = Mathf.Sin(_bhSa[i]);
                float sx = BhCx + ca * _bhSd[i], sy = BhCy + sa * _bhSd[i] * 0.7f;
                if (sx < 0 || sx > BhAW || sy < 0 || sy > BhAH) continue;
                float al = Mathf.Max(0.1f, 0.35f + 0.4f * Mathf.Sin(_bhVT * 1.5f + _bhSt[i]));
                if (_bhSd[i] < 320f)
                {
                    float ln = (320f - _bhSd[i]) * 0.09f;
                    g.Line(new Vector2(sx, sy), new Vector2(sx + ca * ln, sy + sa * ln * 0.7f), _bhSs[i], BhC(200, 235, 235, al * 0.8f));
                }
                else g.Rect(sx, sy, _bhSs[i], _bhSs[i], BhC(220, 240, 240, al));
            }
            // ---- 外側のかべ ----
            g.DashedRing(c0, (float)LineBlackholeHold.Cap * BhSc, 2f, BhC(70, 214, 200, 0.35f), 72);

            if (intro)
            {
                // 予兆: ティールの輪が中心へ縮む
                if (T < 1.4f)
                    for (int q = 0; q < 3; q++)
                    {
                        float ph = (T * 1.3f + q / 3f) % 1f;
                        g.Ring(c0, (1f - ph) * 440f + 10f, 3f, BhC(70, 214, 200, ph * 0.55f * BhCl((1.4f - T) / 0.4f)), 48);
                    }
                // 空間の裂け目: 中心からひびが 9 本走る
                if (T > 0.6f && T < 2.4f)
                {
                    float len = 330f * BhCl((T - 0.6f) / 0.7f), ca2 = BhCl((2.4f - T) / 0.9f);
                    for (int k = 0; k < 9; k++)
                    {
                        float ak = k * 0.698f + 0.3f + Mathf.Sin(k * 2.7f) * 0.12f;
                        Vector2 prev = c0;
                        for (int j = 1; j <= 14; j++)
                        {
                            float rj = (float)j / 14f * len * (0.7f + 0.3f * Mathf.Sin(k * 5.1f));
                            float of = (Mathf.Sin(k * 7.3f + j * 2.1f) + Mathf.Sin(k * 3.1f + j * 5.7f)) * 11f * ((float)j / 14f);
                            var p = c0 + new Vector2(Mathf.Cos(ak) * rj - Mathf.Sin(ak) * of, Mathf.Sin(ak) * rj + Mathf.Cos(ak) * of);
                            g.Line(prev, p, k % 3 != 0 ? 2f : 4f, BhC(225, 252, 246, ca2 * 0.9f));
                            prev = p;
                        }
                    }
                }
            }
            // 中心の光の点 (0.3〜1.5 秒に育つ)
            bool spot = intro && T > 0.3f && T < 1.5f;
            _bhSpot.gameObject.SetActive(spot);
            if (spot)
            {
                float pr0 = 6f + (T - 0.3f) * 26f;
                S.Place(_bhSpot.rectTransform, BhCx - pr0 * 3f, BhCy - pr0 * 3f, pr0 * 6f, pr0 * 6f);
                _bhSpot.color = BhC(255, 235, 190, 0.7f);
            }
            // やわらかい光 (4 枚の丸を重ねる)
            for (int i = 0; i < _bhHalo.Length; i++)
            {
                float rr = RHx * (1.6f + i * 0.9f);
                S.Place(_bhHalo[i].rectTransform, BhCx - rr, BhCy - rr, rr * 2f, rr * 2f);
                _bhHalo[i].color = BhC(255, 150 - i * 15, 70, (sg ? 0.20f : 0.12f) * (1f - i * 0.2f));
                _bhHalo[i].gameObject.SetActive(RHx > 2f);
            }
            // 降着円盤 (流れる粒)
            float spd = sg ? 2.4f : 1.2f;
            for (int d = 0; d < BhDiskCount; d++)
            {
                float w = 1.5f * Mathf.Pow(BhRH / _bhDr[d], 1.5f) * spd;
                _bhDa[d] += w * dt;
                float tail = Mathf.Min(0.55f, w * 0.07f);
                float pr = _bhDr[d] * hz * (1f + (1f - da) * 2.4f);
                var p1 = c0 + new Vector2(Mathf.Cos(_bhDa[d]), Mathf.Sin(_bhDa[d])) * pr;
                var p0 = c0 + new Vector2(Mathf.Cos(_bhDa[d] - tail), Mathf.Sin(_bhDa[d] - tail)) * pr;
                g.Line(p0, p1, _bhDs[d], BhDiskColor(_bhDf[d], (sg ? 0.95f : 0.7f) * (1f - _bhDf[d] * 0.55f) * da));
            }
            // 渦の腕
            for (int k = 0; k < 3; k++)
            {
                Vector2 prev = Vector2.zero;
                bool first = true;
                for (float a = 0; a < 5.2f; a += 0.24f)
                {
                    float rr = RHx * 1.2f + a * RHx * 0.5f, th = -a * 1.1f + _bhVT * (sg ? 1.3f : 0.6f) + k * 2.094f;
                    var p = c0 + new Vector2(Mathf.Cos(th), Mathf.Sin(th)) * rr;
                    if (!first) g.Line(prev, p, 14f, sg ? BhC(255, 211, 107, 0.22f) : BhC(255, 160, 90, 0.14f));
                    prev = p;
                    first = false;
                }
            }
            // 重力レンズの輪
            g.Ring(c0, RHx * 1.55f, 2f, BhC(255, 236, 190, 0.14f + 0.1f * Mathf.Sin(_bhVT * 2f)), 48);
            // 事象の地平 (黒) と光子の輪
            g.Disc(c0, RHx, Color.black, 40);
            g.Ring(c0, RHx * 1.03f, sg ? 4f : 3f, sg ? BhC(255, 240, 205, 1f) : BhC(255, 240, 205, 0.88f), 48);
            g.DashedRing(c0, RHx * 0.9f, 2f, BhC(155, 182, 180, 0.75f), 28);

            // 衝撃波 (1.3 秒から 2 本) と、衝撃の金色の閃光
            if (intro && T >= 1.3f && T < 3.0f)
            {
                float[,] wv = { { 0f, 14f, 1f }, { 0.28f, 8f, 0.7f } };
                for (int i = 0; i < 2; i++)
                {
                    float tt = T - 1.3f - wv[i, 0];
                    if (tt <= 0) continue;
                    float sw = tt * 900f, sa2 = BhCl(1f - tt / 1.5f) * wv[i, 2];
                    g.Ring(c0, sw, wv[i, 1], BhC(255, 236, 190, sa2), 72);
                    g.Ring(c0, sw, wv[i, 1] * 0.45f, BhC(70, 214, 200, sa2 * 0.8f), 72);
                }
                if (T < 1.7f && !reduced && flashK > 0f) g.Rect(0, 0, BhAW, BhAH, BhC(255, 236, 190, 0.6f * BhCl(1f - (T - 1.3f) / 0.4f) * flashK));
            }

            // ---- 設備 ----
            float near0 = 0f;
            int n = _bh.Units.Count;
            var order = new List<int>(n);
            for (int i = 0; i < n; i++) order.Add(i);
            order.Sort((a, b) => _bh.Units[b].R.CompareTo(_bh.Units[a].R));
            for (int oi = 0; oi < order.Count; oi++)
            {
                int i = order[oi];
                var u = _bh.Units[i];
                var tile = _bhTiles[i];
                var p = BhPos(u);
                float ua = intro ? BhCl((T - 2.2f - i * 0.07f) / 0.5f) : 1f;
                tile.Root.gameObject.SetActive(ua > 0f);
                tile.Root.SetSiblingIndex(3 + _bhHalo.Length + oi); // 手前ほど後ろに描く (遠い設備から)
                if (ua <= 0f) continue;
                if (intro)
                {
                    float lt = T - (2.7f + i * 0.07f);
                    if (lt > 0f && lt < 0.4f) g.Ring(p, 40f + lt * 180f, 5f, BhC(70, 214, 200, 1f - lt / 0.4f), 32);
                }
                float ue = BhEob(ua);
                bool danger = u.R < LineBlackholeHold.DangerR && !u.Lost;
                near0 = Mathf.Clamp01((0.46f - (float)u.R) / 0.33f);
                // 引かれる筋
                var tailP = p - (p - c0) * (0.16f + 0.16f * near0);
                g.Line(p, tailP, 2f + 2f * near0, BhC(255, 200, 130, 0.06f + 0.42f * near0));
                // 尾
                tile.Trail.Add(p);
                if (tile.Trail.Count > 14) tile.Trail.RemoveAt(0);
                for (int q = 1; q < tile.Trail.Count; q++)
                    g.Line(tile.Trail[q - 1], tile.Trail[q], 2f + q * 0.4f, BhC(70, 214, 200, (float)q / tile.Trail.Count * 0.4f));
                // 噴射の光
                if (u.Flash > 0)
                {
                    float f = (float)u.Flash;
                    g.Ring(p, 48f + (1f - f) * 50f, 5f, BhC(70, 214, 200, f), 32);
                    var dir = (p - c0).normalized;
                    var perp = new Vector2(-dir.y, dir.x);
                    for (int j = -1; j <= 1; j++)
                        g.Line(p + dir * 50f * 0 - dir * 50f + perp * (j * 14f), p - dir * (50f + 44f * f) + perp * (j * 14f), 5f, BhC(70, 214, 200, f));
                }
                // 設備の絵
                tile.Root.anchoredPosition = new Vector2(p.x - 42f, -(p.y - 42f));
                float sc = ua < 1f ? 0.4f + 0.6f * ue : 1f;
                tile.Root.localScale = new Vector3(sc, sc, 1f);
                var edgeCol = danger ? S.Gold : S.TealDeep;
                tile.Edge.color = edgeCol;
                float alpha = (u.Lost ? 0.45f : 1f) * BhCl(ua * 1.6f);
                tile.Edge.color = new Color(edgeCol.r, edgeCol.g, edgeCol.b, alpha);
                tile.Fill.color = new Color(6 / 255f, 20 / 255f, 26 / 255f, 0.95f * alpha);
                tile.Icon.color = new Color(1, 1, 1, alpha);
                tile.LvBg.color = new Color(S.Hex(0x0F2A33).r, S.Hex(0x0F2A33).g, S.Hex(0x0F2A33).b, alpha);
                tile.Lv.color = new Color(S.Gold.r, S.Gold.g, S.Gold.b, alpha);
                tile.Fill.rectTransform.offsetMin = new Vector2(danger ? 4 : 2, danger ? 4 : 2);
                tile.Fill.rectTransform.offsetMax = new Vector2(danger ? -4 : -2, danger ? -4 : -2);
            }
            g.End();

            // ---- 画面の演出 (黒い帯・暗がり・拡大・ゆれ) ----
            float arenaScale = 1f;
            Vector2 jitter = Vector2.zero;
            if (intro && !reduced)
            {
                if (T >= 1.3f && T < 1.8f)
                {
                    arenaScale = 1f + 0.035f * BhCl(1f - (T - 1.3f) / 0.5f);
                    jitter = new Vector2((UnityEngine.Random.value - 0.5f) * 14f, (UnityEngine.Random.value - 0.5f) * 10f) * shakeK;
                }
                else if (T >= 1.8f && T < 2.4f) jitter = new Vector2((UnityEngine.Random.value - 0.5f) * 8f, (UnityEngine.Random.value - 0.5f) * 6f) * shakeK;
            }
            if (Time.unscaledTime < _bhShakeUntil && !reduced)
                jitter += new Vector2((UnityEngine.Random.value - 0.5f) * 18f, (UnityEngine.Random.value - 0.5f) * 12f) * shakeK;
            _bhArena.localScale = new Vector3(arenaScale, arenaScale, 1f);
            _bhArena.anchoredPosition = new Vector2(28f, -190f) + new Vector2(BhCx, -BhCy) * (1f - arenaScale) + jitter;

            float lb = intro ? 64f * BhCl(T / 0.4f) * (1f - BhCl((T - 3.3f) / 0.5f)) : 0f;
            _bhBarTop.gameObject.SetActive(lb > 0.5f);
            _bhBarBot.gameObject.SetActive(lb > 0.5f);
            S.Place(_bhBarTop.rectTransform, 0, 0, BhAW, lb);
            S.Place(_bhBarBot.rectTransform, 0, BhAH - lb, BhAW, lb);
            float veil = intro ? 0.4f * BhCl(T / 0.5f) * BhCl((BhIntro - T) / 0.4f) : 0f;
            _bhVeil.color = new Color(0.01f, 0.03f, 0.05f, veil);
            _bhVeil.gameObject.SetActive(veil > 0.01f);
            _bhSkip.transform.parent.gameObject.SetActive(intro);

            // 文字 (ゴゴゴ・ドン・踏ん張れ)
            string ct = "";
            float cs2 = 0f;
            Color cc = Color.white;
            if (intro)
            {
                if (T >= 0.15f && T < 1.3f) { ct = "ゴゴゴゴ……"; cs2 = 48f; cc = new Color(0.91f, 0.95f, 0.945f, 0.4f + 0.5f * BhCl(T / 1.0f)); }
                else if (T >= 1.3f && T < 1.9f) { ct = "ドン！"; cs2 = 120f; cc = S.Gold; }
                else if (T >= 3.2f) { ct = "踏ん張れ！"; cs2 = 120f; cc = Color.white; }
            }
            _bhCap.gameObject.SetActive(ct.Length > 0);
            if (ct.Length > 0)
            {
                _bhCap.text = ct;
                _bhCap.fontSize = S.PixelSize(cs2);
                _bhCap.color = cc;
                float pop = T >= 1.3f && T < 1.9f ? 1.5f - 0.5f * BhEob(BhCl((T - 1.3f) / 0.25f)) : (T >= 3.2f ? 1.3f - 0.3f * BhEob(BhCl((T - 3.2f) / 0.25f)) : 1f);
                float jx = T < 1.3f && !reduced ? (UnityEngine.Random.value - 0.5f) * 6f : 0f;
                _bhCap.rectTransform.anchoredPosition = new Vector2(jx, -36f);
                _bhCap.rectTransform.pivot = new Vector2(0.5f, 1f);
                _bhCap.rectTransform.localScale = new Vector3(pop, pop, 1f);
            }
            // バナー「ブラックホール発生！」
            bool ban = intro && T >= 1.9f && T < 3.2f;
            _bhBanRoot.SetActive(ban);
            if (ban)
            {
                float bp = BhCl((T - 1.9f) / 0.28f);
                _bhBanGroup.alpha = BhCl((T - 1.9f) / 0.1f) * BhCl((3.2f - T) / 0.25f);
                float s2 = 2.3f - 1.3f * BhEob(bp);
                _bhBanBox.pivot = new Vector2(0.5f, 0.5f);
                _bhBanBox.anchoredPosition = new Vector2(BhAW / 2f, -65f);
                _bhBanBox.localScale = new Vector3(s2, s2, 1f);
                float b2a = BhCl((T - 2.25f) / 0.3f);
                _bhBan2.color = new Color(1, 1, 1, b2a);
                _bhBan2Box.anchoredPosition = new Vector2((BhAW - 1000f) / 2f, -(148f + (1f - b2a) * 24f));
            }

            // ---- ゲーム中の表示 ----
            bool play = !intro && !_spDone;
            _bhHud.SetActive(!intro);
            for (int i = 0; i < _bhSegs.Length; i++) _bhSegs[i].color = _bh.Energy >= i + 1 ? S.Teal : S.Hex(0x0A1C24);
            float left = Mathf.Max(0f, (float)(LineBlackholeHold.Duration - _bh.T));
            float frac = Mathf.Clamp01((float)(_bh.T / LineBlackholeHold.Duration));
            _bhMeterFill.sizeDelta = new Vector2(304f * (1f - frac), 0f);
            _bhMeterFillImg.color = sg ? S.Gold : S.TealDeep;
            _bhTimeT.text = $"あと {left:0.0} 秒";
            _bhPullT.text = $"いまの引力 ×{(sg ? LineBlackholeHold.SurgeK : 1.0):0.0}";
            _bhPullT.color = sg ? S.Gold : S.Text;
            _bhBarFill.sizeDelta = new Vector2(BhAW * frac, 0f);
            bool warn = play && (LineBlackholeHold.IsWarn(_bh.T) || sg);
            _bhWarn.SetActive(warn);
            if (warn) _bhWarnT.text = sg ? "大きな引力！" : "大きな引力が来る！";

            // いちばん危ない設備
            var m = _bh.Closest();
            bool showNear = !intro && m != null;
            _bhNear.SetActive(showNear);
            if (showNear)
            {
                float dd = Mathf.Max(0f, (float)m.R - (float)LineBlackholeHold.LoseR);
                _bhNearT.text = $"いちばん危ない：{StageName(m.Stage)} Lv{m.Tier}　あと {Mathf.RoundToInt(dd * BhSc)}";
                _bhNearT.color = dd < 0.1f ? S.Gold : S.Text;
                _bhNearEdge.color = dd < 0.1f ? S.Gold : S.Hex(0x2E5E66);
                _bhNearT.ForceMeshUpdate();
                _bhNearBg.sizeDelta = new Vector2(Mathf.Min(900f, _bhNearT.preferredWidth + 40f), 60f);
            }
        }

        // ================= 結果 =================

        /// <summary>FinishSpecialGame から: 勝ち／アウトの見た目と音、BGM。ボタンは既存の「工場へ戻る」だけ。</summary>
        private void ShowBlackholeResult(bool ok, string title, Color titleColor)
        {
            _bhIntroOn = false;
            _bhArena.localScale = Vector3.one;
            _bhArena.anchoredPosition = new Vector2(28f, -190f);
            _bhBanRoot.SetActive(false);
            _bhCap.gameObject.SetActive(false);
            _bhBarTop.gameObject.SetActive(false);
            _bhBarBot.gameObject.SetActive(false);
            _bhVeil.gameObject.SetActive(false);
            _bhWarn.SetActive(false);
            _bhRes.SetActive(true);
            _bhRes.transform.SetAsLastSibling();
            _bhResTitle.text = title;
            _bhResTitle.color = titleColor;
            string body = _spGameDesc.text ?? "";
            if (!ok && _bh?.LostUnit != null)
                body = $"{StageName(_bh.LostUnit.Stage)} Lv{_bh.LostUnit.Tier} が吸い込まれた（{_bh.T:0.0} 秒）\n" + body;
            _bhResBody.text = body;
            // 「工場へ戻る」(箱のボタン) を結果の下に出す。大 72
            S.Place((RectTransform)_spGameA.transform, 28 + (BhAW - 340) / 2f, 190 + 410, 340, 72);
            _spGameA.transform.SetAsLastSibling();
            if (ok)
            {
                Sound(Sfx.Fanfare);
                if (_audio != null) { _audio.SetBgmWarp(0f, 1f); _audio.BgmWarpEnd(); } // 約 1 秒かけてゆがみ 0 へ
            }
            else
            {
                Sound(Sfx.BhOut);
                _bhShakeUntil = Time.unscaledTime + 0.4f;
                if (_audio != null) _audio.BgmTapeStop(); // テープが止まるように無音へ。「工場へ戻る」まで無音
            }
            DrawBlackhole(0f);
        }

        /// <summary>「工場へ戻る」・どの経路でミニゲームが終わっても、BGM を元に戻して箱を元の大きさに戻す。</summary>
        private void EndBlackholeGame()
        {
            if (_audio != null) _audio.BgmWarpEnd();
            _bh = null;
            _bhIntroOn = false;
            if (_bhLayoutOn) SpecialBlackholeLayout(false);
        }

        /// <summary>毎フレーム: ブラックホールのミニゲームが終わっているのにゆがみが残っていたら戻す (強制終了・読み直しなどの保険)。</summary>
        private void GuardBlackholeAudio()
        {
            if (_audio == null) return;
            bool inGame = _spGame == "blackhole" && _spGamePanel != null && _spGamePanel.activeSelf;
            bool coming = _s != null && _s.SpecialId == "blackhole" && _s.SpecialPhase != LineSpecialPhase.None; // 前ぶれ・ミニゲーム中は作っておく
            if (!inGame && !coming && (_audio.WarpActive || _bh != null)) EndBlackholeGame();
            else if (!inGame && !coming) _audio.BgmWarpEnd();
        }
    }

    /// <summary>ブラックホールの遊ぶ場所のタップ (押した位置を渡す)。</summary>
    internal sealed class BhArenaRelay : MonoBehaviour, IPointerDownHandler
    {
        public Action<PointerEventData> Down;

        public void OnPointerDown(PointerEventData eventData)
        {
            if (eventData.button != PointerEventData.InputButton.Left) return;
            Down?.Invoke(eventData);
        }
    }
}
