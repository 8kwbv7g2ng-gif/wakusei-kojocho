using System;
using UnityEngine;
using WakuseiKojocho.Core;
using WakuseiKojocho.Core.Line;

namespace WakuseiKojocho.UnitySide
{
    /// <summary>
    /// ?core=2 のタイトルの設定 (モック Tools/design-mock-settings-title)。ゲームの中と同じ SettingsPanel を「タイトル版」で開く。
    /// データのグループは「保存中のラン」(見るだけ)・記録・すべてのデータを消す・ゲームを終わる (PC 版だけ)・バージョン。
    /// あわせて「新しく発進」(前の「はじめから」) の確認 (モック Tools/design-mock-title): いまのランを終わりにして惑星0 から。
    /// 開拓ツリー・実績・記録は残し、残ったクレジットの分だけ開拓ポイントになる (LineRun.Abandon。Issue #169)。
    /// </summary>
    public sealed partial class GameUI
    {
        private SettingsPanel _titleSettings;
        private ConfirmDialog _titleNewConfirm;
        private LineState _titleRunPeek;
        /// <summary>保存中のデータが「いまのランをやめる」で終えたもの (タイトルは「発進」を出す)。</summary>
        private bool _titleRunOver;

        private bool TitleSettingsOpen => _titleSettings != null && _titleSettings.IsOpen;
        private bool TitleNewConfirmOpen => _titleNewConfirm != null && _titleNewConfirm.IsOpen;

        private void OpenTitleSettings()
        {
            if (_titleRoot == null) return;
            _titleRunPeek = LineGame.PeekSlot(TitleDataSlot);
            if (_titleSettings == null)
            {
                _titleSettings = SettingsPanel.Create(_titleRoot.transform, fontAsset, _audio, new SettingsHost
                {
                    Title = true,
                    Run = () => _titleRunPeek,
                    WipeAll = WipeAllFromTitle,
                    QuitGame = Application.Quit,
                    PlayOpening = () => PlayOpening(false),
                    Closed = () =>
                    {
                        if (_audio != null) _audio.FlushVolumes();
                        RefreshTitle();
                    },
                });
            }
            _titleSettings.Open();
        }

        private static bool s_openingChecked;

        /// <summary>
        /// 起動して最初にタイトルを出したとき: ?core=2 でオープニングをまだ見ていなければ流す (1 回だけ)。
        /// 確かめ用 (touchprobe=1) は、URL に opening=1 があるときだけ (ほかの確かめの邪魔をしない)。
        /// </summary>
        private void MaybeAutoOpening()
        {
            if (s_openingChecked) return;
            s_openingChecked = true;
            if (!LineEntry.Requested || LineEntry.Demo || OpeningMovie.Seen) return;
            if (ProbeOn && !LineEntry.HasParam(Application.absoluteURL, "opening", "1")) return;
            PlayOpening(true);
        }

        /// <summary>オープニングを流す (タイトルの上。終わったらタイトルの登場の演出を最初から)。</summary>
        private void PlayOpening(bool auto)
        {
            if (OpeningMovie.Playing) return;
            OpeningMovie.Play(fontAsset, _audio, auto, () =>
            {
                if (_titleRoot != null && _titleRoot.activeInHierarchy && !TitleSettingsOpen) StartTitleIntro();
            });
        }

        /// <summary>タイトルの「すべてのデータを消す」: 新しい工場のセーブ (全スロット)・案内・設定を消す。</summary>
        private void WipeAllFromTitle()
        {
            for (int i = 1; i <= LineGame.SlotCount; i++) LineGame.DeleteSave(i);
            MotionPrefs.ResetAll();
            _titleRunPeek = null;
            RefreshTitle();
        }

        /// <summary>「新しく発進」: 確認を出す (いまのランの惑星を見せる)。</summary>
        private void AskTitleNewRun()
        {
            if (_titleRoot == null) return;
            if (_titleNewConfirm == null) _titleNewConfirm = ConfirmDialog.Build(_titleRoot.transform, fontAsset);
            var s = LineGame.PeekSlot(TitleDataSlot);
            string run = s == null ? "" : $"（{LineLayouts.PlanetName(s.Planet)}・{Math.Max(0, s.Planet) + 1} つ目の惑星）";
            _titleNewConfirm.Show("新しく発進しますか？", $"いま途中のラン{run}は消えます。", "もとには戻せません。" + (s == null ? "" : LineRun.CreditNote(s)), null,
                "消して新しく発進", true, () => StartSlot(TitleDataSlot, newGame: true));
        }

        /// <summary>保存中のデータが終えたランか (RefreshTitle から。見るだけ)。</summary>
        private bool PeekTitleRunOver()
        {
            if (!LineEntry.Requested || !LineGame.HasSave(TitleDataSlot)) return false;
            var s = LineGame.PeekSlot(TitleDataSlot);
            return s != null && s.RunOver;
        }

        private void CloseTitleSettings()
        {
            if (_titleNewConfirm != null) _titleNewConfirm.Hide();
            if (_titleSettings != null && _titleSettings.IsOpen) _titleSettings.Close();
        }

        /// <summary>tset:… の確かめ用 (タイトルの設定)。tset:open / tset:cat:data / tset:close / そのほかは SettingsPanel.RunProbe へ。</summary>
        private void RunTitleSettingsProbe(string[] p)
        {
            if (p.Length > 1 && p[1] == "open") { OpenTitleSettings(); return; }
            if (_titleSettings == null) OpenTitleSettings();
            _titleSettings?.RunProbe(p);
        }
    }
}
