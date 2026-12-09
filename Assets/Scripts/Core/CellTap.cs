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
        /// <summary>
        /// 設備の無い鉱脈を選ぶ (フェーズ2: 掘るのはピッケルのボタン。タップしただけでは掘らない)。
        /// </summary>
        SelectVein,
        /// <summary>設備の選択 (生産設備なら手伝いと整備も)。</summary>
        TouchFacility,
        /// <summary>
        /// 採掘機の置かれた鉱脈: 設備の選択 (情報表示・手伝い・整備) に加えて、その鉱脈をピッケルの対象にする
        /// (フェーズ1 の「自動化したマスも掘れる」をフェーズ2でも残す。自動採取とは別に、振った分が上乗せされる)。
        /// </summary>
        TouchMinedVein,
        /// <summary>採掘場の中央に固定の出荷ポート (フェーズ2。港の強化の案内を出す。設置はしない)。</summary>
        TouchPort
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
            if (cell == Board.PortCell) return CellTapAction.TouchPort;
            if (s.Facilities.TryGetValue(cell, out var fac))
            {
                // 採掘機の載った鉱脈は「設備の選択 + ピッケルの対象」。掘るのはボタンなので情報表示・手伝い・整備とは競合しない
                return fac.Kind == FacilityKind.Miner && s.Veins.ContainsKey(cell)
                    ? CellTapAction.TouchMinedVein
                    : CellTapAction.TouchFacility;
            }
            if (s.Veins.ContainsKey(cell))
            {
                // 採掘機を選んだ建設モードなら置く。それ以外は鉱脈を選ぶ (掘るのはピッケルのボタン)
                return buildMode && palette == FacilityKind.Miner ? CellTapAction.PlaceFacility : CellTapAction.SelectVein;
            }
            return buildMode ? CellTapAction.PlaceFacility : CellTapAction.None;
        }
    }
}
