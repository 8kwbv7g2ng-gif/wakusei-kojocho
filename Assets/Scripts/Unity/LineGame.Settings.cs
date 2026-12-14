using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using WakuseiKojocho.Core;
using WakuseiKojocho.Core.Line;
using S = WakuseiKojocho.UnitySide.ConsoleSkin;

namespace WakuseiKojocho.UnitySide
{
    /// <summary>
    /// 設定 (見直し版。画面は SettingsPanel.cs、タイトルと共用) をゲームの中につなぐ。
    /// ここでするのは: いまのランを渡す・ランをやめる・タイトルへ戻る・すべてのデータを消す・設定の変更を画面に効かせる (文字の大きさ・数値の表記・ヒント)。
    /// 危ない操作の確認 (代償つきの着陸プロトコル・闇市・怪しい品) もここの ConfirmDialog を使う。
    /// </summary>
    public sealed partial class LineGame
    {
        private SettingsPanel _settings;
        private ConfirmDialog _danger;
        private float _textScaleAt;

        private bool SettingsOpen => _settings != null && _settings.IsOpen;

        private void BuildSettingsPanel()
        {
            _settings = SettingsPanel.Create(_root, _font, _audio, new SettingsHost
            {
                Title = false,
                Run = () => _s,
                SecondsSinceSave = () => _demo ? -1 : _savedAt < 0 ? -1 : Time.unscaledTime - _savedAt,
                Changed = () => { if (_s != null) Refresh(); },
                QuitRun = QuitRun,
                ToTitle = () => ReturnToTitle(true),
                WipeAll = WipeAll,
                PlayOpening = () => OpeningMovie.Play(_font, _audio, false, null), // 設定を開いたまま (酸素は止まったまま) その上で流す
            });
            _danger = ConfirmDialog.Build(_root, _font);
            MotionPrefs.Changed += OnSettingsChanged;
            MotionPrefs.ApplyFrameRate();
            OnSettingsChanged();
        }

        private void OnDestroy() => MotionPrefs.Changed -= OnSettingsChanged;

        /// <summary>設定を変えた: 文字の大きさ・数値の表記・ヒントをすぐ効かせる。</summary>
        private void OnSettingsChanged()
        {
            if (this == null || _root == null) return;
            TextScaler.Apply(_root);
            if (_s != null) Refresh();
        }

        /// <summary>毎フレーム: 「文字の大きさ: 大きい」のときは、あとから作った画面 (ショップ・ミニゲームなど) にも 1 秒ごとに効かせる。</summary>
        private void UpdateSettings()
        {
            if (MotionPrefs.Text != TextSize.Large || Time.unscaledTime < _textScaleAt) return;
            _textScaleAt = Time.unscaledTime + 1f;
            TextScaler.Apply(_root);
        }

        private void OpenSettings()
        {
            Sound(Sfx.Click);
            _settings.Open();
        }

        private void CloseSettings() { if (_settings != null && _settings.IsOpen) _settings.Close(); }

        /// <summary>
        /// 危ない操作の確認 (設定「危ない操作の確認」が「出す」のときだけ。出さないならすぐ action)。
        /// </summary>
        private void ConfirmDanger(string title, string info, string warn, string yes, Action action)
        {
            if (!MotionPrefs.ConfirmDanger || _danger == null) { action(); return; }
            Sound(Sfx.Click);
            _danger.Show(title, info, warn, null, yes, true, action);
        }

        private bool DangerConfirmOpen => _danger != null && _danger.IsOpen;

        /// <summary>いまのランをやめる: 終わった印を付けて保存し、タイトルへ (次に入るとき惑星0 の新しいランになる。残ったクレジットの分だけ開拓ポイントを足す)。</summary>
        private void QuitRun()
        {
            if (_demo || _s == null) { Say("見本ではランをやめられない"); return; }
            _s.RunOver = true;
            ReturnToTitle(true);
        }

        /// <summary>すべてのデータを消す: 新しい工場のセーブ (全スロット)・案内の進み具合・設定を消してタイトルへ。</summary>
        private void WipeAll()
        {
            if (!_demo) for (int i = 1; i <= SlotCount; i++) DeleteSave(i);
            MotionPrefs.ResetAll();
            ReturnToTitle(false);
        }

        /// <summary>
        /// タイトルへ戻る: (save なら保存して) 新しい工場の画面を片付け、タイトル画面 (旧核と共用) に切り替える。
        /// </summary>
        private void ReturnToTitle(bool save)
        {
            if (_audio != null) _audio.StopPreview();
            if (save) Save();
            if (_settings != null) _settings.gameObject.SetActive(false);
            var boot = GetComponent<GameBootstrap>();
            if (boot == null)
            {
#if UNITY_2023_1_OR_NEWER
                boot = FindFirstObjectByType<GameBootstrap>();
#else
                boot = FindObjectOfType<GameBootstrap>();
#endif
            }
            if (boot == null) { Say("タイトル画面が見つからなかった"); return; }
            MotionPrefs.Changed -= OnSettingsChanged;
            if (_canvasRoot != null) Destroy(_canvasRoot.gameObject);
            else if (_root != null) Destroy(_root.gameObject);
            _s = null;
            enabled = false;
            boot.ResumeFromLineGame();
            Destroy(this);
        }

        /// <summary>settings:… の確かめ用 (SettingsPanel.RunProbe)。danger:yes|cancel は危ない操作の確認。</summary>
        private void RunSettingsProbe(string[] p)
        {
            if (_settings == null) return;
            if (p.Length > 1 && p[1] == "totitle") { ReturnToTitle(true); return; }
            _settings.RunProbe(p);
        }

        private void RunDangerProbe(string[] p)
        {
            string a = p.Length > 1 ? p[1] : "";
            if (_danger == null) return;
            if (a == "yes") _danger.Yes(); else _danger.Hide();
        }

        // ---- ドット絵のアイコン (16×16 前後。X が塗り) ----

        internal static readonly string[] IconGear =
        {
            "......XXXX......",
            "......XXXX......",
            "..XX.XXXXXX.XX..",
            "..XXXXXXXXXXXX..",
            "...XXXX..XXXX...",
            "..XXX......XXX..",
            "XXXXX......XXXXX",
            "XXXX........XXXX",
            "XXXX........XXXX",
            "XXXXX......XXXXX",
            "..XXX......XXX..",
            "...XXXX..XXXX...",
            "..XXXXXXXXXXXX..",
            "..XX.XXXXXX.XX..",
            "......XXXX......",
            "......XXXX......",
        };

        internal static readonly string[] IconMonitor =
        {
            "................",
            "XXXXXXXXXXXXXXXX",
            "X..............X",
            "X..............X",
            "X..............X",
            "X..............X",
            "X..............X",
            "X..............X",
            "X..............X",
            "X..............X",
            "XXXXXXXXXXXXXXXX",
            ".......XX.......",
            ".......XX.......",
            "....XXXXXXXX....",
            "................",
            "................",
        };

        internal static readonly string[] IconSpeaker =
        {
            "................",
            ".......X........",
            "......XX.....X..",
            ".....XXX..X...X.",
            "XXXXXXXX...X..X.",
            "XXXXXXXX...X...X",
            "XXXXXXXX...X...X",
            "XXXXXXXX...X...X",
            "XXXXXXXX...X..X.",
            ".....XXX..X...X.",
            "......XX.....X..",
            ".......X........",
            "................",
            "................",
            "................",
            "................",
        };

        internal static readonly string[] IconPlay =
        {
            "..XX..........",
            "..XXXX........",
            "..XXXXXX......",
            "..XXXXXXXX....",
            "..XXXXXXXXXX..",
            "..XXXXXXXXXXXX",
            "..XXXXXXXXXXXX",
            "..XXXXXXXXXX..",
            "..XXXXXXXX....",
            "..XXXXXX......",
            "..XXXX........",
            "..XX..........",
        };

        internal static readonly string[] IconStop =
        {
            "............",
            ".XXXXXXXXXX.",
            ".XXXXXXXXXX.",
            ".XXXXXXXXXX.",
            ".XXXXXXXXXX.",
            ".XXXXXXXXXX.",
            ".XXXXXXXXXX.",
            ".XXXXXXXXXX.",
            ".XXXXXXXXXX.",
            ".XXXXXXXXXX.",
            ".XXXXXXXXXX.",
            "............",
        };

        internal static readonly string[] IconExit =
        {
            "XXXXXXXX....",
            "X......X....",
            "X......X....",
            "X......X..X.",
            "X.....XXXXXX",
            "X......X..X.",
            "X......X....",
            "X......X....",
            "XXXXXXXX....",
        };

        private static readonly Dictionary<string, Sprite> s_masks = new Dictionary<string, Sprite>();

        /// <summary>X の並び → 白のドット絵 (色は Image の color で付ける。ぼかさない)。</summary>
        internal static Sprite MaskSprite(string key, string[] rows)
        {
            if (s_masks.TryGetValue(key, out var s)) return s;
            int h = rows.Length, w = 0;
            foreach (var r in rows) w = Math.Max(w, r.Length);
            var px = new Color32[w * h];
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                string row = rows[h - 1 - y]; // 画像は下から
                bool on = x < row.Length && row[x] == 'X';
                px[y * w + x] = new Color32(255, 255, 255, (byte)(on ? 255 : 0));
            }
            s = S.Make(px, w, h, Vector4.zero, FilterMode.Point);
            s_masks[key] = s;
            return s;
        }
    }

    /// <summary>押した瞬間に Target を下へ 2px (カテゴリボタン・チップ・試聴ボタン)。</summary>
    public sealed class PressSink : MonoBehaviour, IPointerDownHandler, IPointerUpHandler, IPointerExitHandler
    {
        public RectTransform Target;
        private bool _down;
        private Vector2 _base;

        public void OnPointerDown(PointerEventData e)
        {
            if (Target == null || _down) return;
            _down = true;
            _base = Target.anchoredPosition;
            Target.anchoredPosition = _base + new Vector2(0, -2);
        }

        public void OnPointerUp(PointerEventData e) => Release();
        public void OnPointerExit(PointerEventData e) => Release();

        private void Release()
        {
            if (!_down || Target == null) return;
            _down = false;
            Target.anchoredPosition = _base;
        }
    }

    /// <summary>指を離したとき (効果音の音量スライダーの確認の音)。</summary>
    public sealed class PointerUpRelay : MonoBehaviour, IPointerDownHandler, IPointerUpHandler
    {
        public Action OnUp;
        public void OnPointerDown(PointerEventData e) { }
        public void OnPointerUp(PointerEventData e) => OnUp?.Invoke();
    }
}
