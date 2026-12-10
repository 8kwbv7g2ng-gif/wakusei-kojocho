using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using WakuseiKojocho.Core;
using WakuseiKojocho.Core.Line;
#if UNITY_WEBGL && !UNITY_EDITOR
using System.Runtime.InteropServices;
#endif

namespace WakuseiKojocho.UnitySide
{
    /// <summary>
    /// 新核 (惑星ごとの工場) の画面。URL に ?core=2 のときだけ GameBootstrap が付ける (LineEntry)。
    /// 画面の組み立ては工程チェーン画面 (LineGame.Chain.cs、Issue #52 のモック) にある。ここは起動・保存・操作・
    /// スキルツリー (仮。Issue #53 で作り直す)・完成の表示・確かめ用のプローブ。
    ///
    /// - 設備は空き枠をタップで買い、同じ工程・同じ Lv の2台をタップしてマージする (確認のパネルで「マージ」)
    /// - 船が完成したら完成の表示
    /// - 保存は旧核と別のファイル (persistentDataPath/core2_slot1.json)。15秒ごと・操作のたび・裏に回ったとき。
    ///   閉じている間は進まない (縦切りに留守中の進行は入れない)
    /// - 確かめ用 (URL に touchprobe=1): 旧核のプローブと同じ窓口 (window.__wkProbe / __wkProbeCmd) で状態と画面の部品を出す
    /// </summary>
    public sealed partial class LineGame : MonoBehaviour
    {
        public const string SaveName = "core2_slot1";
        private const float AutoSaveSeconds = 15f;
        private const float RefreshSeconds = 0.2f;

        private static readonly Color BgColor = new Color(0.02f, 0.05f, 0.09f);
        private static readonly Color CardColor = new Color(0.031f, 0.086f, 0.141f);
        private static readonly Color DimColor = new Color(0f, 0f, 0f, 0.72f);

        private LineState _s;
        private bool _demo;
        private TMP_FontAsset _font;
        private GameAudio _audio;
        private float _saveTimer = AutoSaveSeconds;
        private float _refreshTimer;
        private float _resetArmedUntil = -1f;
        private bool _completeShown;
        private string _message = "";
        private float _messageUntil;

        private Transform _root;
        private GameObject _treePanel, _completePanel;
        private TextMeshProUGUI _treeCreditsText, _completeText;
        private readonly Dictionary<string, TreeRow> _treeRows = new Dictionary<string, TreeRow>();

        private sealed class TreeRow
        {
            public TextMeshProUGUI Title, Effect;
            public Button Buy;
            public TextMeshProUGUI BuyLabel;
        }

        /// <summary>GameBootstrap から: 縦切りの画面を付ける。</summary>
        public static LineGame Attach(GameObject host) => host.AddComponent<LineGame>();

        // ================= 起動・保存 =================

        private void Start()
        {
            _demo = LineEntry.Demo;
            _s = _demo ? LineDemo.MidGame(LineEntry.DemoPlanet) : Load();
            _font = GameUI.LoadRuntimeFont();
            // スマホのページのずれを戻す見張り (旧核の画面と同じもの。ホーム画面から開いたときの置き直しも含む)
            GameUI.InitViewportWatch(false);
            _audio = GameAudio.Attach(gameObject);
            BuildChainScreen();
            Refresh();
            if (!_demo) Save();
        }

        private static SafeJsonFile SaveFile() => new SafeJsonFile(Application.persistentDataPath, SaveName);

        private static LineState Load()
        {
            try
            {
                SaveFile().Read(ParseSave, out LineState s);
                if (s != null) return s;
            }
            catch (Exception e)
            {
                Debug.LogWarning("新核のセーブを読めなかった。最初から始める: " + e.Message);
            }
            return LineState.NewGame();
        }

        private static LineState ParseSave(string json)
        {
            var d = JsonUtility.FromJson<LineSaveData>(json);
            if (d == null) throw new FormatException("空のセーブ");
            if (d.version > LineSave.CurrentVersion)
                Debug.LogWarning($"新核のセーブの版 {d.version} はこのアプリ ({LineSave.CurrentVersion}) より新しい。分かる項目だけ読み込む");
            return LineSave.FromData(d);
        }

        private bool Save()
        {
            if (_demo || _s == null) return true;
            try
            {
                SaveFile().Write(JsonUtility.ToJson(LineSave.ToData(_s)));
                return true;
            }
            catch (Exception e)
            {
                Debug.LogWarning("新核のセーブを書けなかった: " + e.Message);
                return false;
            }
        }

        private void OnApplicationPause(bool paused) { if (paused) Save(); }
        private void OnApplicationFocus(bool focused) { if (!focused) Save(); }

        // ================= 毎フレーム =================

        private void Update()
        {
            UpdateProbe();
            if (_s == null) return;
            // 裏に回っていた間 (ブラウザが止めたフレーム) は進めない。縦切りに留守中の進行は無い
            float dt = Mathf.Min(Time.deltaTime, 0.5f);
            LineSim.Tick(_s, dt);

            _saveTimer -= Time.unscaledDeltaTime;
            if (_saveTimer <= 0) { _saveTimer = AutoSaveSeconds; Save(); }

            _refreshTimer -= Time.unscaledDeltaTime;
            if (_refreshTimer <= 0) { _refreshTimer = RefreshSeconds; Refresh(); }
            AnimateChain();
        }

        // ================= 操作 =================

        private void OnBuy(string id)
        {
            ClearSelectionQuiet();
            if (LineShop.TryBuy(_s, id))
            {
                Sound(Sfx.Purchase);
                Say($"{StageName(id)}に設備を1台置いた");
                Save();
            }
            else
            {
                Sound(Sfx.Fail);
                Say(!LineShop.HasFreeSlot(_s, id)
                    ? $"{StageName(id)}は満杯 ({LineShop.SlotCap(_s)}台まで)。同じ Lv の2台をマージすると枠が空く"
                    : $"お金が足りない (あと {NumFormat.Jp(LineShop.Price(_s, id) - _s.Credits)} Cr)");
            }
            Refresh();
        }

        private void OnMerge(string id)
        {
            int tier = LineShop.TryMerge(_s, id);
            if (tier > 0)
            {
                Sound(Sfx.Boost);
                Say($"{StageName(id)}: 2台をマージして段位{tier}にした (速さ x{LineTree.MergeMultiplier(_s):0.##})");
                Save();
            }
            else
            {
                Sound(Sfx.Fail);
                Say($"{StageName(id)}にはマージできる組が無い (同じ段位が2台要る)");
            }
            Refresh();
        }

        private string StageName(string id) => _s.Layout.Get(id)?.Name ?? id;

        private void OnTreeBuy(string id)
        {
            var n = LineTree.Find(_s.Layout, id);
            if (LineTree.TryBuy(_s, id))
            {
                Sound(Sfx.Purchase);
                Say($"スキル「{n.Name}」を {LineTree.Level(_s, id)}段にした");
                Save();
            }
            else
            {
                Sound(Sfx.Fail);
                var st = LineTree.StateOf(_s, n);
                Say(st == LineTreeNodeState.Locked ? LineTree.MissingRequirementsText(_s, n)
                    : st == LineTreeNodeState.Maxed ? "これ以上は上げられない"
                    : $"お金が足りない (あと {NumFormat.Jp(LineTree.NextCost(_s, n) - _s.Credits)} Cr)");
            }
            Refresh();
        }

        private void OnReset()
        {
            if (Time.unscaledTime > _resetArmedUntil)
            {
                _resetArmedUntil = Time.unscaledTime + 3f;
                Say("もう一度押すと、最初からやり直す (お金・設備・スキルが消える)");
                Refresh();
                return;
            }
            _resetArmedUntil = -1f;
            _s = LineState.NewGame(_s.Planet);
            ClearSelectionQuiet();
            _completeShown = false;
            if (_completePanel != null) _completePanel.SetActive(false);
            Save();
            Say("最初からやり直した");
            Refresh();
        }

        private void Say(string text)
        {
            _message = text;
            _messageUntil = Time.unscaledTime + 6f;
        }

        private void Sound(Sfx id) { if (_audio != null) _audio.Play(id); }

        // ================= 表示の更新 =================

        private void Refresh()
        {
            if (_s == null || _root == null) return;
            RefreshChain();
            if (_treePanel.activeSelf) RefreshTree();
            if (_s.ShipComplete && !_completeShown)
            {
                _completeShown = true;
                _completePanel.SetActive(true);
                _completeText.text = $"船が完成した！\n\n遊んだ時間 {Math.Floor(_s.PlaySeconds / 60):0}分{Math.Floor(_s.PlaySeconds % 60):00}秒  ・  マージ {_s.Merges}回\n" +
                                     "(縦切りはここまで。続けて遊ぶこともできる)";
                Sound(Sfx.Fanfare);
            }
        }

        private void RefreshTree()
        {
            _treeCreditsText.text = $"所持 {NumFormat.Jp(_s.Credits)} Cr";
            foreach (var n in LineTree.Nodes(_s))
            {
                var row = _treeRows[n.Id];
                int lv = LineTree.Level(_s, n.Id);
                var st = LineTree.StateOf(_s, n);
                row.Title.text = n.MaxLevel > 1 ? $"{n.Name}  {lv}/{n.MaxLevel}" : $"{n.Name}{(lv > 0 ? "  取得済み" : "")}";
                row.Effect.text = st == LineTreeNodeState.Maxed ? "最大まで上げた"
                    : st == LineTreeNodeState.Locked ? n.EffectText(lv) + "\n" + LineTree.MissingRequirementsText(_s, n)
                    : n.EffectText(lv);
                row.BuyLabel.text = st == LineTreeNodeState.Maxed ? "最大" : $"{NumFormat.Jp(LineTree.NextCost(_s, n))} Cr";
                UiSkin.SetTone(row.Buy, LineTree.CanBuy(_s, n.Id) ? UiSkin.Tone.Teal : UiSkin.Tone.Disabled);
            }
        }

        // ================= 画面を作る =================

        private void BuildTreePanel()
        {
            _treePanel = Panel(_root, "TreeDim", DimColor).gameObject;
            Fill((RectTransform)_treePanel.transform, 0, 0, 1, 1);
            var panel = Panel(_treePanel.transform, "TreePanel", CardColor);
            Anchor(panel.rectTransform, 0.05f, 0.06f, 0.95f, 0.94f, Vector2.zero, Vector2.zero);
            UiSkin.StylePanel(panel.gameObject, CardColor, 0.97f);
            var head = Text(panel.transform, "スキルツリー (この惑星の間だけ効く。クレジットで買う)", 30, TextAlignmentOptions.Left);
            Anchor(head.rectTransform, 0, 1, 0.7f, 1, new Vector2(24, -64), new Vector2(0, -14));
            head.color = UiSkin.TealLight;
            head.enableAutoSizing = true; head.fontSizeMin = 18; head.fontSizeMax = 30;
            _treeCreditsText = Text(panel.transform, "", 26, TextAlignmentOptions.Right);
            Anchor(_treeCreditsText.rectTransform, 0.55f, 1, 1, 1, new Vector2(0, -64), new Vector2(-220, -14));
            _treeCreditsText.color = UiSkin.OrangeLight;
            var close = MakeButton(panel.transform, "閉じる", () => _treePanel.SetActive(false), 24);
            Anchor((RectTransform)close.transform, 1, 1, 1, 1, new Vector2(-200, -68), new Vector2(-20, -12));

            // 2列 x 5段に並べる (左: 工程の増速、右: 物流と出荷・工房)
            var area = new GameObject("TreeRows", typeof(RectTransform)).GetComponent<RectTransform>();
            area.SetParent(panel.transform, false);
            Anchor(area, 0, 0, 1, 1, new Vector2(20, 16), new Vector2(-20, -80));
            var left = new List<LineTreeNode>();
            var right = new List<LineTreeNode>();
            foreach (var n in LineTree.Nodes(_s)) (n.Group == LineTreeGroup.Speed ? left : right).Add(n);
            int rows = Math.Max(left.Count, right.Count);
            for (int col = 0; col < 2; col++)
            {
                var list = col == 0 ? left : right;
                for (int i = 0; i < list.Count; i++)
                {
                    float x0 = col * 0.5f, x1 = x0 + 0.5f;
                    float y1 = 1f - (float)i / rows, y0 = 1f - (float)(i + 1) / rows;
                    BuildTreeRow(area, list[i], x0, y0, x1, y1);
                }
            }
            _treePanel.SetActive(false);
        }

        private void BuildTreeRow(RectTransform parent, LineTreeNode n, float x0, float y0, float x1, float y1)
        {
            var bg = Panel(parent, "Node-" + n.Id, new Color(1f, 1f, 1f, 0.04f));
            Anchor(bg.rectTransform, x0, y0, x1, y1, new Vector2(6, 4), new Vector2(-6, -4));
            UiSkin.Round(bg, 10);
            var row = new TreeRow();
            row.Title = Text(bg.transform, n.Name, 26, TextAlignmentOptions.TopLeft);
            Anchor(row.Title.rectTransform, 0, 0.5f, 0.72f, 1, new Vector2(16, 0), new Vector2(0, -6));
            row.Title.color = n.Group == LineTreeGroup.Speed ? UiSkin.TealLight : n.Group == LineTreeGroup.Logistics ? UiSkin.Green : UiSkin.OrangeLight;
            row.Title.enableAutoSizing = true; row.Title.fontSizeMin = 16; row.Title.fontSizeMax = 26;
            row.Effect = Text(bg.transform, "", 20, TextAlignmentOptions.TopLeft);
            Anchor(row.Effect.rectTransform, 0, 0, 0.72f, 0.55f, new Vector2(16, 4), Vector2.zero);
            row.Effect.color = UiSkin.SubText;
            row.Effect.textWrappingMode = TextWrappingModes.Normal;
            row.Effect.enableAutoSizing = true; row.Effect.fontSizeMin = 12; row.Effect.fontSizeMax = 20;
            string id = n.Id;
            row.Buy = MakeButton(bg.transform, "", () => OnTreeBuy(id), 22);
            Anchor((RectTransform)row.Buy.transform, 0.74f, 0.5f, 1, 0.5f, new Vector2(0, -28), new Vector2(-12, 28));
            row.BuyLabel = row.Buy.GetComponentInChildren<TextMeshProUGUI>();
            _treeRows[n.Id] = row;
        }

        private void BuildCompletePanel()
        {
            _completePanel = Panel(_root, "CompleteDim", DimColor).gameObject;
            Fill((RectTransform)_completePanel.transform, 0, 0, 1, 1);
            var panel = Panel(_completePanel.transform, "CompletePanel", CardColor);
            Anchor(panel.rectTransform, 0.25f, 0.25f, 0.75f, 0.75f, Vector2.zero, Vector2.zero);
            UiSkin.StylePanel(panel.gameObject, CardColor, 0.97f);
            _completeText = Text(panel.transform, "", 30, TextAlignmentOptions.Center);
            Anchor(_completeText.rectTransform, 0, 0.3f, 1, 1, new Vector2(24, 0), new Vector2(-24, -24));
            _completeText.textWrappingMode = TextWrappingModes.Normal;
            _completeText.enableAutoSizing = true; _completeText.fontSizeMin = 16; _completeText.fontSizeMax = 30;
            var keep = MakeButton(panel.transform, "続けて遊ぶ", () => _completePanel.SetActive(false), 24);
            Anchor((RectTransform)keep.transform, 0.08f, 0.08f, 0.46f, 0.08f, Vector2.zero, new Vector2(0, 64));
            UiSkin.SetTone(keep, UiSkin.Tone.Teal);
            var again = MakeButton(panel.transform, "最初から", () => { _resetArmedUntil = Time.unscaledTime + 3f; OnReset(); }, 24);
            Anchor((RectTransform)again.transform, 0.54f, 0.08f, 0.92f, 0.08f, Vector2.zero, new Vector2(0, 64));
            _completePanel.SetActive(false);
        }

        // ================= 部品 =================

        private Image Panel(Transform parent, string name, Color color)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var img = go.AddComponent<Image>();
            img.color = color;
            return img;
        }

        private TextMeshProUGUI Text(Transform parent, string text, float size, TextAlignmentOptions align)
        {
            var go = new GameObject("Text", typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var tmp = go.AddComponent<TextMeshProUGUI>();
            if (_font != null) tmp.font = _font;
            tmp.text = text;
            tmp.fontSize = size;
            tmp.color = UiSkin.Text;
            tmp.alignment = align;
            tmp.richText = true;
            tmp.textWrappingMode = TextWrappingModes.NoWrap;
            tmp.overflowMode = TextOverflowModes.Ellipsis;
            tmp.raycastTarget = false;
            return tmp;
        }

        private Button MakeButton(Transform parent, string label, UnityEngine.Events.UnityAction onClick, float fontSize)
        {
            var go = new GameObject("Button", typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var img = go.AddComponent<Image>();
            var btn = go.AddComponent<Button>();
            btn.targetGraphic = img;
            btn.navigation = new Navigation { mode = Navigation.Mode.None };
            var tmp = Text(go.transform, label, fontSize, TextAlignmentOptions.Center);
            Fill(tmp.rectTransform, 0, 0, 1, 1);
            tmp.rectTransform.offsetMin = new Vector2(6, 2);
            tmp.rectTransform.offsetMax = new Vector2(-6, -2);
            tmp.enableAutoSizing = true;
            tmp.fontSizeMin = Mathf.Max(12, fontSize - 8);
            tmp.fontSizeMax = fontSize;
            UiSkin.StyleButton(btn);
            btn.onClick.AddListener(onClick);
            return btn;
        }

        private static void Fill(RectTransform rt, float x0, float y0, float x1, float y1)
            => Anchor(rt, x0, y0, x1, y1, Vector2.zero, Vector2.zero);

        private static void Anchor(RectTransform rt, float x0, float y0, float x1, float y1, Vector2 offMin, Vector2 offMax)
        {
            rt.anchorMin = new Vector2(x0, y0);
            rt.anchorMax = new Vector2(x1, y1);
            rt.offsetMin = offMin;
            rt.offsetMax = offMax;
        }

        private static void EnsureEventSystem()
        {
            if (EventSystem.current != null) return;
            var go = new GameObject("EventSystem");
            go.AddComponent<EventSystem>();
#if ENABLE_LEGACY_INPUT_MANAGER
            go.AddComponent<StandaloneInputModule>();
#endif
        }

        // ================= 確かめ用 (URL に touchprobe=1 のときだけ) =================

#if UNITY_WEBGL && !UNITY_EDITOR
        [DllImport("__Internal")] private static extern void WakuseiProbePublish(string json);
        [DllImport("__Internal")] private static extern string WakuseiProbeTakeCommand();
#endif
        private bool? _probeOn;
        private bool _probeFull;
        private int _probeSeq;
        private readonly Vector3[] _corners = new Vector3[4];
        private readonly List<RaycastResult> _hits = new List<RaycastResult>();

        private bool ProbeOn => _probeOn ??= LineEntry.HasParam(Application.absoluteURL, "touchprobe", "1");

        private void UpdateProbe()
        {
            if (!ProbeOn) return;
#if UNITY_WEBGL && !UNITY_EDITOR
            string cmd = WakuseiProbeTakeCommand();
            if (!string.IsNullOrEmpty(cmd))
                foreach (var c in cmd.Split(';'))
                {
                    try { RunProbeCommand(c.Trim()); }
                    catch (Exception e) { Debug.LogWarning("probe: " + c + ": " + e.Message); }
                }
            WakuseiProbePublish(ProbeJson(_probeFull));
            _probeFull = false;
#endif
        }

        internal void RunProbeCommand(string c)
        {
            if (c.Length == 0 || _s == null) return;
            var p = c.Split(':');
            switch (p[0])
            {
                case "publish": _probeFull = true; break;
                case "tree": _treePanel.SetActive(p.Length > 1 && p[1] == "open"); if (_treePanel.activeSelf) RefreshTree(); break;
                case "rich": _s.Credits = Math.Max(_s.Credits, 1e5); break;
                case "complete": _s.Shipped = Math.Max(_s.Shipped, _s.Layout.ShipRequirement); break;
                case "closecomplete": _completePanel.SetActive(false); break;
                case "buy": if (p.Length > 1) LineShop.TryBuy(_s, p[1]); break;
                case "merge": if (p.Length > 1) LineShop.TryMerge(_s, p[1]); break;
                case "clearsel": ClearSelectionQuiet(); break;
            }
            Refresh();
        }

        /// <summary>
        /// 旧核のプローブと同じ形: 軽い状態 (毎フレーム) と、publish のあとは画面の部品 (ボタン・文字の位置・はみ出し)。
        /// "cells" は旧核の窓口に合わせた印 (空。これがあると確かめる側が「重い中身」として取っておく)。
        /// </summary>
        internal string ProbeJson(bool full)
        {
            var sb = new StringBuilder(256);
            sb.Append("{\"seq\":").Append(++_probeSeq).Append(",\"frame\":").Append(Time.frameCount);
            sb.Append(",\"core2\":true,\"demo\":").Append(_demo ? "true" : "false");
            sb.Append(",\"credits\":").Append(F(_s != null ? _s.Credits : 0));
            sb.Append(",\"shipped\":").Append(F(_s != null ? _s.Shipped : 0));
            sb.Append(",\"merges\":").Append(_s != null ? _s.Merges : 0);
            sb.Append(",\"bottleneck\":\"").Append(_s != null ? LineAnalysis.Bottleneck(_s) : "").Append('"');
            sb.Append(",\"tree\":").Append(_treePanel != null && _treePanel.activeSelf ? "true" : "false");
            sb.Append(",\"complete\":").Append(_completePanel != null && _completePanel.activeSelf ? "true" : "false");
            sb.Append(",\"merging\":").Append(_preview != null ? "true" : "false");
            sb.Append(",\"selected\":").Append(_sel.Count);
            sb.Append(",\"units\":{");
            bool first = true;
            if (_s != null)
                foreach (var def in _s.Layout.Stages)
                {
                    if (!first) sb.Append(',');
                    first = false;
                    sb.Append('"').Append(def.Id).Append("\":[").Append(string.Join(",", LineShop.Tiers(_s, def.Id))).Append(']');
                }
            sb.Append('}');
            if (full && _root != null)
            {
                sb.Append(",\"screen\":[").Append(Screen.width).Append(',').Append(Screen.height).Append("],\"cells\":[]");
                sb.Append(",\"buttons\":[");
                first = true;
                foreach (var b in _root.GetComponentsInChildren<Button>(false))
                {
                    var rt = (RectTransform)b.transform;
                    rt.GetWorldCorners(_corners);
                    var c = (_corners[0] + _corners[2]) * 0.5f;
                    if (!first) sb.Append(',');
                    first = false;
                    var label = b.GetComponentInChildren<TextMeshProUGUI>();
                    sb.Append("{\"n\":"); Str(sb, label != null && label.text.Length > 0 ? label.text : b.gameObject.name);
                    sb.Append(",\"id\":"); Str(sb, b.gameObject.name);
                    sb.Append(",\"stage\":"); Str(sb, StageOf(b.transform));
                    sb.Append(",\"r\":"); RectJson(sb, rt);
                    sb.Append(",\"hit\":"); Str(sb, HitName(c, b.gameObject));
                    sb.Append('}');
                }
                sb.Append("],\"texts\":[");
                first = true;
                foreach (var t in _root.GetComponentsInChildren<TextMeshProUGUI>(false))
                {
                    if (string.IsNullOrEmpty(t.text) || t.color.a < 0.05f) continue;
                    var rt = t.rectTransform;
                    if (!first) sb.Append(',');
                    first = false;
                    sb.Append("{\"t\":"); Str(sb, t.text.Length > 40 ? t.text.Substring(0, 40) : t.text);
                    sb.Append(",\"r\":"); RectJson(sb, rt);
                    sb.Append(",\"px\":").Append(F(t.fontSize * rt.lossyScale.y));
                    bool canShrink = t.enableAutoSizing && t.fontSize > t.fontSizeMin + 0.01f;
                    bool over = t.isTextOverflowing
                                || (!canShrink && t.textWrappingMode == TextWrappingModes.NoWrap && t.preferredWidth > rt.rect.width + 2f)
                                || (!canShrink && t.preferredHeight > rt.rect.height + 2f);
                    sb.Append(",\"over\":").Append(over ? "true" : "false");
                    sb.Append('}');
                }
                sb.Append(']');
            }
            sb.Append('}');
            return sb.ToString();
        }

        private static string StageOf(Transform t)
        {
            for (var x = t; x != null; x = x.parent)
                if (x.name.StartsWith("Stage-", StringComparison.Ordinal)) return x.name.Substring(6);
            return "";
        }

        private string HitName(Vector2 screen, GameObject self)
        {
            var es = EventSystem.current;
            if (es == null) return "none";
            _hits.Clear();
            es.RaycastAll(new PointerEventData(es) { position = screen }, _hits);
            if (_hits.Count == 0) return "none";
            var top = _hits[0].gameObject;
            if (top == self || top.transform.IsChildOf(self.transform)) return "self";
            return (top.transform.parent != null ? top.transform.parent.name + "/" : "") + top.name;
        }

        private void RectJson(StringBuilder sb, RectTransform rt)
        {
            rt.GetWorldCorners(_corners);
            sb.Append('[').Append(F(_corners[0].x)).Append(',').Append(F(_corners[0].y)).Append(',')
              .Append(F(_corners[2].x)).Append(',').Append(F(_corners[2].y)).Append(']');
        }

        private static string F(double v) => v.ToString("0.##", CultureInfo.InvariantCulture);

        private static void Str(StringBuilder sb, string s)
        {
            sb.Append('"');
            foreach (char ch in s)
            {
                if (ch == '"' || ch == '\\') sb.Append('\\').Append(ch);
                else if (ch < 0x20) sb.Append(' ');
                else sb.Append(ch);
            }
            sb.Append('"');
        }
    }
}
