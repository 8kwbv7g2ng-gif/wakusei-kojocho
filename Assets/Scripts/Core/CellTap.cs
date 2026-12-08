namespace WakuseiKojocho.Core
{
    /// <summary>マスをタップしたときに起きること (UI の入力の振り分け)。</summary>
    public enum CellTapAction
    {
        /// <summary>何もしない (建設モードでない空きマス)。</summary>
        None,
        /// <summary>装飾品の装着モード: そのマスに付ける (採掘・手伝い・設置はしない)。</summary>
        Attach,
        /// <summary>建設モード: パレットで選んだ設備を置く。</summary>
        PlaceFacility,
        /// <summary>設備の無い鉱脈の手掘り。</summary>
        MineVein,
        /// <summary>設備の選択 (生産設備なら手伝いと整備も)。</summary>
        TouchFacility
    }

    /// <summary>
    /// マスのタップの振り分け (純粋ロジック。タップ・PC のカーソル + Enter・ドラッグにならなかったタップの共通)。
    /// 第9弾レビュー: 以前は「設備の無い鉱脈 = 手掘り」を建設モードより先に調べていたため、
    /// 建設モードで採掘機を選んで鉱脈をタップしても手掘りになり、採掘機をどこにも置けなかった
    /// (チュートリアルの「採掘機を置く」で全員が止まる)。
    /// </summary>
    public static class CellTap
    {
        public static CellTapAction Resolve(GameState s, int cell, bool attachMode, bool buildMode, FacilityKind palette)
        {
            if (attachMode) return CellTapAction.Attach;
            if (s.Facilities.ContainsKey(cell)) return CellTapAction.TouchFacility;
            if (s.Veins.ContainsKey(cell))
            {
                // 採掘機を選んだ建設モードなら置く。ほかの設備を選んでいるとき (鉱脈には置けない) と
                // 建設モードでないときは従来どおり手掘り (連打で指がずれても誤購入しない)
                return buildMode && palette == FacilityKind.Miner ? CellTapAction.PlaceFacility : CellTapAction.MineVein;
            }
            return buildMode ? CellTapAction.PlaceFacility : CellTapAction.None;
        }
    }
}
