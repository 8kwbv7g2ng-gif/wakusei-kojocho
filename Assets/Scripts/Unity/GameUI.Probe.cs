using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using WakuseiKojocho.Core;
#if UNITY_WEBGL && !UNITY_EDITOR
using System.Runtime.InteropServices;
#endif

namespace WakuseiKojocho.UnitySide
{
    /// <summary>
    /// 画面の確かめ用の窓口 (UI 修正 第3弾。GameUI の続き)。URL に <c>touchprobe=1</c> を付けて開いたときだけ動く
    /// (普段は何もしない。URL は読むだけで、ゲームに URL は書かない)。CI のビルドだけの実行で Playwright が使う。
    ///
    /// - 毎フレーム: 最後にタップされたマス・タップの回数・ズームなどの軽い状態を window.__wkProbe に置く
    /// - 命令 "publish" のあと: 見えているマスごとの画面上の位置と、その真ん中で一番上に当たる部品 (自分か、上に重なった部品か)、
    ///   ボタンと文字の位置・大きさ・はみ出しも置く
    /// - 命令 (window.__wkProbeCmd。";" で区切って複数): newgame / closename / stage:精錬 などの段の名前 / zoom:min|default|max /
    ///   tutorial:off / rich / place:Smelter:x:y / stock:x:y:n / collapse:left|right|none / upgrade:open|close / publish
    ///   tree:select:&lt;id&gt; / tree:reveal:&lt;id&gt; / tree:fit / tab:tree|frontier (第4弾のツリー画面)
    /// 判定や進行には関わらない (命令は確かめるための状態を作るだけ)。
    /// </summary>
    public sealed partial class GameUI
    {
#if UNITY_WEBGL && !UNITY_EDITOR
        [DllImport("__Internal")] private static extern void WakuseiProbePublish(string json);
        [DllImport("__Internal")] private static extern string WakuseiProbeTakeCommand();
#endif
        private bool? _probeOn;
        private bool _probeFull;
        private int _probeSeq;
        private int _probeTapCount;
        private int _probeLastTap = -1;
        private int _probeLastTapFrame = -1;
        private Vector2 _probeLastPointer;
        private string _probeLastTapStage = "";
        private int _probeStageSwitches;
        private int _probePressCount;          // 押した回数 (タッチの始まり・マウスのボタンを押した瞬間)。どこを押しても数える
        private Vector2 _probeLastPress;
        private int _probeLastPressFrame = -1;
        private string _probeLastSwitch = "";
        private readonly List<RaycastResult> _probeHits = new List<RaycastResult>();
        private readonly Vector3[] _probeCorners = new Vector3[4];

        private bool ProbeOn
        {
            get
            {
                if (!_probeOn.HasValue)
                {
                    string url = Application.absoluteURL ?? "";
                    _probeOn = url.IndexOf("touchprobe=1", StringComparison.Ordinal) >= 0;
                }
                return _probeOn.Value;
            }
        }

        /// <summary>OnCellTapped の入口から: タップされたマスを覚える (確かめ用)。</summary>
        private void ProbeNoteTap(int cell)
        {
            if (!ProbeOn) return;
            _probeTapCount++;
            _probeLastTap = cell;
            _probeLastTapFrame = Time.frameCount;
            _probeLastTapStage = _stage.ToString();
#if ENABLE_LEGACY_INPUT_MANAGER
            // ゲームが受けた指・カーソルの位置 (Unity の画面 px)。確かめる側が押した位置と比べる
            _probeLastPointer = Input.touchCount > 0 ? Input.GetTouch(0).position : (Vector2)Input.mousePosition;
#endif
        }

        /// <summary>SwitchStage から: ステージが切り替わった回数と理由 (確かめ用)。</summary>
        private void ProbeNoteStage(Stage to, bool fromTab)
        {
            if (!ProbeOn) return;
            _probeStageSwitches++;
            _probeLastSwitch = to + (fromTab ? ":tab" : ":code") + "@" + Time.frameCount;
        }

        /// <summary>Update の最初に毎フレーム。</summary>
        private void UpdateProbe()
        {
            if (!ProbeOn) return;
            ProbeNotePress();
#if UNITY_WEBGL && !UNITY_EDITOR
            string cmd = WakuseiProbeTakeCommand();
            if (!string.IsNullOrEmpty(cmd))
            {
                foreach (var c in cmd.Split(';'))
                {
                    try { RunProbeCommand(c.Trim()); }
                    catch (Exception e) { Debug.LogWarning("probe: " + c + ": " + e.Message); }
                }
            }
            WakuseiProbePublish(ProbeJson(_probeFull));
            _probeFull = false;
#endif
        }

        /// <summary>
        /// 押した位置を覚える (起動直後のタップのずれの確かめ: iPhone の実機フィードバック)。
        /// マスだけでなく、タイトル画面でも縦画面のオーバーレイの上でも、Unity が受けた位置を確かめる側が押した位置と比べられるように。
        /// </summary>
        private void ProbeNotePress()
        {
#if ENABLE_LEGACY_INPUT_MANAGER
            for (int i = 0; i < Input.touchCount; i++)
            {
                var t = Input.GetTouch(i);
                if (t.phase != TouchPhase.Began) continue;
                _probePressCount++;
                _probeLastPress = t.position;
                _probeLastPressFrame = Time.frameCount;
                return;
            }
            if (Input.touchCount == 0 && Input.GetMouseButtonDown(0))
            {
                _probePressCount++;
                _probeLastPress = Input.mousePosition;
                _probeLastPressFrame = Time.frameCount;
            }
#endif
        }

        private void RunProbeCommand(string c)
        {
            if (c.Length == 0) return;
            var parts = c.Split(':');
            var s = State;
            switch (parts[0])
            {
                case "publish": _probeFull = true; break;
                case "newgame":
                    StartSlot(parts.Length > 1 ? int.Parse(parts[1], CultureInfo.InvariantCulture) : 1, newGame: true);
                    break;
                case "core2": // ?core=2 のタイトル (Issue #68・#75): core2:continue (「続きから」) / core2:new:N (スロットNで はじめから)
                    if (parts.Length > 1 && parts[1] == "continue") OnTitleContinuePressed();
                    else if (parts.Length > 2 && parts[1] == "new") StartSlot(int.Parse(parts[2], CultureInfo.InvariantCulture), newGame: true);
                    else if (parts.Length > 1 && parts[1] == "restart") OnTitleNewPressed(); // 「新しく発進」(確認のダイアログを出す)
                    else if (parts.Length > 1 && parts[1] == "restartyes") { if (_titleNewConfirm != null) _titleNewConfirm.Yes(); }
                    else if (parts.Length > 1 && parts[1] == "restartno") { if (_titleNewConfirm != null) _titleNewConfirm.Hide(); }
                    else if (parts.Length > 1 && parts[1] == "slots") OpenSlotPanel(resume: false); // スロットの一覧 (撮影用)
                    else if (parts.Length > 1 && parts[1] == "closeslots") CloseSlotPanel();
                    break;
                case "title":
                    if (parts.Length > 1 && parts[1] == "skip") SkipTitleIntro(); // 登場の演出を飛ばす
                    else if (parts.Length > 2 && parts[1] == "tree") ProbeTitleTree(parts[2]); // 開拓ツリーのボタンの見た目 (写真用)
                    else if (parts.Length > 1 && parts[1] == "treepress") OnTitleTreePressed(); // 開拓ツリーのボタンを押す (ボタンと同じ道)
                    break;
                case "tset": RunTitleSettingsProbe(parts); break; // タイトルの設定 (GameUI.TitleSettings.cs)
                case "opening": // オープニング: opening:play (もう一度見る) / at:秒 / resume / tap / skip / end (OpeningMovie.cs)
                    if (parts.Length > 1 && parts[1] == "play") PlayOpening(false);
                    else OpeningMovie.RunProbe(parts);
                    break;
                case "closename": if (IsNamePanelOpen()) CancelName(); break;
                case "tutorial":
                    if (s != null) s.TutorialStep = TutorialStep.Done;
                    break;
                case "rich":
                    if (s == null) break;
                    s.Credits = 1e7;
                    s.TotalPartsProduced = Math.Max(s.TotalPartsProduced, Belts.RequiredParts);
                    s.BeltTransport = true;
                    break;
                case "stage":
                    foreach (var st in StageOrder)
                        if (st.ToString() == parts[1]) SwitchStage(st, false);
                    break;
                case "zoom":
                {
                    int size = CurrentFieldSize();
                    var (min, max) = ZoomRange(size);
                    _zoom = parts[1] == "min" ? min : parts[1] == "max" ? max : DefaultZoom(_stage, size);
                    _pan = Vector2.zero;
                    _touchedStages.Add(_stage);
                    ApplyFieldTransform(size);
                    SaveStageView();
                    break;
                }
                case "place":
                {
                    if (s == null) break;
                    var kind = (FacilityKind)Enum.Parse(typeof(FacilityKind), parts[1]);
                    var stage = Board.StageFor(kind) ?? _stage;
                    int cell = Board.Cell(stage, int.Parse(parts[2], CultureInfo.InvariantCulture), int.Parse(parts[3], CultureInfo.InvariantCulture));
                    Placement.Place(s, cell, kind, out _);
                    _gridDirty = true;
                    break;
                }
                case "stock":
                {
                    if (s == null) break;
                    int cell = Board.Cell(_stage, int.Parse(parts[1], CultureInfo.InvariantCulture), int.Parse(parts[2], CultureInfo.InvariantCulture));
                    if (s.Facilities.TryGetValue(cell, out var f)) f.Stock = Math.Min(Collection.Cap(s, f), double.Parse(parts[3], CultureInfo.InvariantCulture));
                    break;
                }
                case "collapse":
                    SetColumnCollapsed(left: true, collapsed: parts[1] == "left" || parts[1] == "both");
                    SetColumnCollapsed(left: false, collapsed: parts[1] == "right" || parts[1] == "both");
                    break;
                case "upgrade":
                    if (parts[1] == "open") OpenUpgradePanelForProbe(); else if (_upgradePanel != null) _upgradePanel.SetActive(false);
                    break;
                case "tree":
                    if (parts[1] == "fit") FitTree();
                    else if (parts[1] == "select" && parts.Length > 2) SelectTreeNode(parts[2]);
                    else if (parts[1] == "reveal" && parts.Length > 2 && _treeNodeViews.TryGetValue(parts[2], out var tv)) RevealTreeNode(tv.Button);
                    break;
                case "tab":
                    SetUpgradeTab(parts[1] == "frontier");
                    break;
            }
        }

        private void OpenUpgradePanelForProbe()
        {
            if (_upgradeButton != null) _upgradeButton.onClick.Invoke();
        }

        private string ProbeJson(bool full)
        {
            var sb = new StringBuilder(full ? 16384 : 256);
            sb.Append("{\"seq\":").Append(++_probeSeq);
            sb.Append(",\"frame\":").Append(Time.frameCount);
            sb.Append(",\"screen\":[").Append(Screen.width).Append(',').Append(Screen.height).Append(']');
            sb.Append(",\"inGame\":").Append(State != null ? "true" : "false");
            // タイトルを出しているか・「続きから」で続けられるデータがあるか (?core=2 のタイトルの確かめ。Issue #68)
            sb.Append(",\"onTitle\":").Append(State == null && _titleRoot != null && _titleRoot.activeInHierarchy ? "true" : "false");
            sb.Append(",\"titleHasSave\":").Append(_titleHasSave ? "true" : "false");
            sb.Append(",\"titleRunOver\":").Append(_titleRunOver ? "true" : "false");
            sb.Append(",\"titleNewConfirm\":").Append(TitleNewConfirmOpen ? "true" : "false");
            if (_titleSettings != null) sb.Append(",\"tset\":").Append(_titleSettings.ProbeJson());
            sb.Append(",\"opening\":").Append(OpeningMovie.ProbeJson());
            sb.Append(",\"titleTree\":{\"shown\":").Append(_treeShown ? "true" : "false")
              .Append(",\"unlocked\":").Append(_treeUnlocked ? "true" : "false")
              .Append(",\"isNew\":").Append(_treeIsNew ? "true" : "false").Append('}');
            sb.Append(",\"titleSlots\":[");
            for (int i = 0; i < _slotSummaries.Length; i++)
                sb.Append(i > 0 ? "," : "").Append(_slotSummaries[i] != null && _slotSummaries[i].HasData ? "true" : "false");
            sb.Append(']');
            sb.Append(",\"taps\":").Append(_probeTapCount);
            sb.Append(",\"lastTap\":").Append(_probeLastTap);
            sb.Append(",\"lastTapFrame\":").Append(_probeLastTapFrame);
            sb.Append(",\"lastPointer\":[").Append(F(_probeLastPointer.x)).Append(',').Append(F(_probeLastPointer.y)).Append(']');
            sb.Append(",\"lastTapStage\":\"").Append(_probeLastTapStage).Append('"');
            sb.Append(",\"stageSwitches\":").Append(_probeStageSwitches);
            sb.Append(",\"lastSwitch\":\"").Append(_probeLastSwitch).Append('"');
            sb.Append(",\"dt\":").Append(F(Time.unscaledDeltaTime));
            sb.Append(",\"press\":[").Append(_probePressCount).Append(',').Append(F(_probeLastPress.x)).Append(',')
              .Append(F(_probeLastPress.y)).Append(',').Append(_probeLastPressFrame).Append(']');
            if (_portraitLocked) ProbePortraitJson(sb);
            // カラムの開閉 (L/R = たたんでいる)。タップでカラムが閉じて窓が動いたのを見分ける
            sb.Append(",\"cols\":");
            Str(sb, (_leftCollapsed ? "L" : "-") + (_rightCollapsed ? "R" : "-"));
            sb.Append(",\"stage\":\"").Append(_stage).Append('"');
            sb.Append(",\"zoom\":").Append(F(_zoom));
            sb.Append(",\"namePanel\":").Append(IsNamePanelOpen() ? "true" : "false");
            if (_nameInput != null) { sb.Append(",\"nameText\":"); Str(sb, _nameInput.text); }
            if (_canvas != null) sb.Append(",\"scale\":").Append(F(_canvas.scaleFactor));
            // アップグレードのツリー (第4弾): 開いているか・タブ・選んだノード・倍率・位置。鉱石の解放数とピッケルの段
            sb.Append(",\"tree\":{\"open\":").Append(_upgradePanel != null && _upgradePanel.activeSelf ? "true" : "false");
            sb.Append(",\"tab\":\"").Append(_frontierTabOpen ? "frontier" : "tree").Append('"');
            sb.Append(",\"sel\":"); Str(sb, _treeSelected ?? "");
            sb.Append(",\"zoom\":").Append(F(_treeZoom));
            if (_treeContent != null) sb.Append(",\"pos\":[").Append(F(_treeContent.anchoredPosition.x)).Append(',').Append(F(_treeContent.anchoredPosition.y)).Append(']');
            sb.Append('}');
            if (State != null) sb.Append(",\"ores\":").Append(State.OresUnlocked).Append(",\"pick\":").Append(State.TapPowerLevel);
            if (full && State != null)
            {
                var (min, max) = ZoomRange(CurrentFieldSize());
                sb.Append(",\"zoomRange\":[").Append(F(min)).Append(',').Append(F(max)).Append(']');
                if (_fieldFocus != null) { sb.Append(",\"focus\":"); RectJson(sb, _fieldFocus); }
                sb.Append(",\"cells\":[");
                bool first = true;
                foreach (var kv in _cells)
                {
                    if (kv.Value.Button == null) continue;
                    var rt = (RectTransform)kv.Value.Button.transform;
                    rt.GetWorldCorners(_probeCorners);
                    var c = (_probeCorners[0] + _probeCorners[2]) * 0.5f;
                    if (c.x < 0 || c.y < 0 || c.x > Screen.width || c.y > Screen.height) continue; // 画面の外
                    if (!first) sb.Append(',');
                    first = false;
                    sb.Append("{\"c\":").Append(kv.Key).Append(",\"r\":");
                    RectJson(sb, rt);
                    sb.Append(",\"hit\":");
                    Str(sb, HitName(c, kv.Value.Button.gameObject));
                    sb.Append(",\"a\":").Append(kv.Value.WindowGroup != null ? F(kv.Value.WindowGroup.alpha) : "1");
                    sb.Append('}');
                }
                sb.Append("],\"buttons\":[");
                first = true;
                foreach (var b in _gameRoot != null && _gameRoot.activeInHierarchy
                             ? _gameRoot.GetComponentsInChildren<Button>(false)
                             : Array.Empty<Button>())
                {
                    if (_gridRoot != null && b.transform.IsChildOf(_gridRoot)) continue; // マスは cells に
                    if (_treeContent != null && b.transform.IsChildOf(_treeContent)) continue; // ツリーのノードは nodes に
                    var rt = (RectTransform)b.transform;
                    rt.GetWorldCorners(_probeCorners);
                    var c = (_probeCorners[0] + _probeCorners[2]) * 0.5f;
                    if (!first) sb.Append(',');
                    first = false;
                    var label = b.GetComponentInChildren<TextMeshProUGUI>();
                    sb.Append("{\"n\":");
                    Str(sb, label != null && label.text.Length > 0 ? label.text : b.gameObject.name);
                    sb.Append(",\"r\":");
                    RectJson(sb, rt);
                    sb.Append(",\"hit\":");
                    Str(sb, HitName(c, b.gameObject));
                    sb.Append(",\"on\":").Append(b.interactable ? "true" : "false");
                    if (ClippedByScroll(rt, c)) sb.Append(",\"clip\":true"); // スクロールで隠れている (重なりではない)
                    sb.Append('}');
                }
                // ツリーのノード (開いているときだけ): 範囲・一番上に当たる部品・状態・窓 (RectMask2D) の中か
                sb.Append("],\"nodes\":[");
                first = true;
                if (_upgradePanel != null && _upgradePanel.activeSelf && !_frontierTabOpen)
                    foreach (var kv in _treeNodeViews)
                    {
                        var rt = (RectTransform)kv.Value.Button.transform;
                        rt.GetWorldCorners(_probeCorners);
                        var c = (_probeCorners[0] + _probeCorners[2]) * 0.5f;
                        if (!first) sb.Append(',');
                        first = false;
                        sb.Append("{\"id\":"); Str(sb, kv.Key);
                        sb.Append(",\"r\":"); RectJson(sb, rt);
                        sb.Append(",\"hit\":"); Str(sb, HitName(c, kv.Value.Button.gameObject));
                        sb.Append(",\"st\":"); Str(sb, UpgradeTree.StateOf(State, kv.Value.Node).ToString());
                        if (ClippedByScroll(rt, c)) sb.Append(",\"clip\":true");
                        sb.Append('}');
                    }
                sb.Append(']');
                if (_treeViewport != null) { sb.Append(",\"treeViewport\":"); RectJson(sb, _treeViewport); }
                // 資源リストに出ている行 (第4弾の絞り込み)
                sb.Append(",\"res\":[");
                first = true;
                foreach (var kv in _resourceRows)
                {
                    if (kv.Value == null || !kv.Value.activeSelf) continue;
                    if (!first) sb.Append(',');
                    first = false;
                    Str(sb, kv.Key.ToString());
                }
                sb.Append("],\"texts\":[");
                first = true;
                foreach (var t in _gameRoot != null && _gameRoot.activeInHierarchy
                             ? _gameRoot.GetComponentsInChildren<TextMeshProUGUI>(false)
                             : Array.Empty<TextMeshProUGUI>())
                {
                    if (string.IsNullOrEmpty(t.text) || t.color.a < 0.05f) continue;
                    if (_gridRoot != null && t.transform.IsChildOf(_gridRoot)) continue;
                    if (_fxLayer != null && t.transform.IsChildOf(_fxLayer)) continue;
                    var rt = t.rectTransform;
                    if (!first) sb.Append(',');
                    first = false;
                    sb.Append("{\"t\":");
                    Str(sb, t.text.Length > 40 ? t.text.Substring(0, 40) : t.text);
                    sb.Append(",\"r\":");
                    RectJson(sb, rt);
                    // 実際の文字の大きさ (自動縮小の後)。画面の px (= Canvas の倍率を掛けたもの)
                    sb.Append(",\"px\":").Append(F(t.fontSize * rt.lossyScale.y));
                    // 自動で縮める文字は、preferredWidth/Height が縮める前 (最大) の大きさで測られるので、
                    // 最小まで縮めてもまだ入らないときだけ、はみ出しと数える (それより大きい所で止まっていれば入っている)
                    bool canShrink = t.enableAutoSizing && t.fontSize > t.fontSizeMin + 0.01f;
                    bool over = t.isTextOverflowing
                                || (!canShrink && t.textWrappingMode == TextWrappingModes.NoWrap && t.preferredWidth > rt.rect.width + 2f)
                                || (!canShrink && t.preferredHeight > rt.rect.height + 2f);
                    sb.Append(",\"over\":").Append(over ? "true" : "false");
                    rt.GetWorldCorners(_probeCorners);
                    if (ClippedByScroll(rt, (_probeCorners[0] + _probeCorners[2]) * 0.5f)) sb.Append(",\"clip\":true");
                    sb.Append('}');
                }
                sb.Append(']');
            }
            sb.Append('}');
            return sb.ToString();
        }

        /// <summary>
        /// 縦画面の「横画面専用」オーバーレイ (出ている間だけ): パネル・アイコン・文字の画面上の範囲と、文字のはみ出し。
        /// 確かめる側は、どれも画面 (と見えている範囲) に収まり、文字がはみ出していないことを見る。
        /// </summary>
        private void ProbePortraitJson(StringBuilder sb)
        {
            sb.Append(",\"portrait\":{\"scale\":").Append(F(_portraitScaler != null ? _portraitScaler.scaleFactor : 0f));
            if (_portraitPanel != null) { sb.Append(",\"panel\":"); RectJson(sb, _portraitPanel); }
            if (_portraitIconArea != null) { sb.Append(",\"icon\":"); RectJson(sb, _portraitIconArea); }
            sb.Append(",\"texts\":[");
            bool first = true;
            foreach (var t in _portraitLock.GetComponentsInChildren<TextMeshProUGUI>(false))
            {
                if (string.IsNullOrEmpty(t.text)) continue;
                if (!first) sb.Append(',');
                first = false;
                var rt = t.rectTransform;
                sb.Append("{\"t\":"); Str(sb, t.text.Length > 40 ? t.text.Substring(0, 40) : t.text);
                sb.Append(",\"r\":"); RectJson(sb, rt);
                // 文字そのものの範囲 (枠ではなく、実際に描かれる文字の幅と高さ)
                var b = t.textBounds;
                var lo = rt.TransformPoint(b.min);
                var hi = rt.TransformPoint(b.max);
                sb.Append(",\"ink\":[").Append(F(lo.x)).Append(',').Append(F(lo.y)).Append(',').Append(F(hi.x)).Append(',').Append(F(hi.y)).Append(']');
                sb.Append(",\"px\":").Append(F(t.fontSize * rt.lossyScale.y));
                bool canShrink = t.enableAutoSizing && t.fontSize > t.fontSizeMin + 0.01f;
                bool over = t.isTextOverflowing
                            || (!canShrink && t.textWrappingMode == TextWrappingModes.NoWrap && t.preferredWidth > rt.rect.width + 2f)
                            || (!canShrink && t.preferredHeight > rt.rect.height + 2f);
                sb.Append(",\"over\":").Append(over ? "true" : "false");
                sb.Append('}');
            }
            sb.Append("]}");
        }

        /// <summary>その部品の真ん中が、親のスクロールの見える範囲 (RectMask2D) の外か (スクロールで隠れている)。</summary>
        private bool ClippedByScroll(RectTransform rt, Vector3 center)
        {
            var mask = rt.GetComponentInParent<RectMask2D>();
            if (mask == null || mask.transform == rt) return false;
            ((RectTransform)mask.transform).GetWorldCorners(_probeCorners);
            return center.x < _probeCorners[0].x || center.x > _probeCorners[2].x || center.y < _probeCorners[0].y || center.y > _probeCorners[2].y;
        }

        /// <summary>画面の点で一番上に当たる部品: self (自分かその子) / 部品の名前 (親の名前つき) / none。</summary>
        private string HitName(Vector2 screen, GameObject self)
        {
            var es = EventSystem.current;
            if (es == null) return "none";
            _probeHits.Clear();
            es.RaycastAll(new PointerEventData(es) { position = screen }, _probeHits);
            if (_probeHits.Count == 0) return "none";
            var top = _probeHits[0].gameObject;
            if (top == self || top.transform.IsChildOf(self.transform)) return "self";
            var p = top.transform.parent;
            return (p != null ? p.name + "/" : "") + top.name;
        }

        /// <summary>RectTransform の画面上の範囲 [左, 下, 右, 上] (Unity の画面 px。下が 0)。</summary>
        private void RectJson(StringBuilder sb, RectTransform rt)
        {
            rt.GetWorldCorners(_probeCorners);
            sb.Append('[').Append(F(_probeCorners[0].x)).Append(',').Append(F(_probeCorners[0].y)).Append(',')
              .Append(F(_probeCorners[2].x)).Append(',').Append(F(_probeCorners[2].y)).Append(']');
        }

        private static string F(float v) => v.ToString("0.##", CultureInfo.InvariantCulture);

        private static void Str(StringBuilder sb, string s)
        {
            sb.Append('"');
            foreach (char ch in s ?? "")
            {
                if (ch == '"' || ch == '\\') sb.Append('\\').Append(ch);
                else if (ch == '\n') sb.Append("\\n");
                else if (ch < 0x20) sb.Append(' ');
                else sb.Append(ch);
            }
            sb.Append('"');
        }
    }
}
