using System;

namespace WakuseiKojocho.Core.Line
{
    /// <summary>
    /// 設備の種類 (= 工程)。全惑星共通の4つ (Issue #278・docs/shared-decisions.md「パズル配置式」)。
    /// 旧核と共用の <see cref="FacilityKind"/> (Belt も含む) は触れないので、新核は別の型で持つ。
    /// 出荷は盤面外の常設なので種類に含めない (組立の出力がそのまま売れる)。名前は「精錬」のまま (2026-12-16 訂正)。
    /// </summary>
    public enum LineKind { Mine, Smelt, Process, Assemble }

    public static class LineKinds
    {
        /// <summary>工程の順 (採掘 → 精錬 → 加工 → 組立)。画面の列の順でもある。</summary>
        public static readonly LineKind[] All = { LineKind.Mine, LineKind.Smelt, LineKind.Process, LineKind.Assemble };

        /// <summary>工程の名前 (画面・開拓ツリーの表示)。</summary>
        public static string StageName(LineKind k) => k switch
        {
            LineKind.Mine => "採掘",
            LineKind.Smelt => "精錬",
            LineKind.Process => "加工",
            LineKind.Assemble => "組立",
            _ => "",
        };

        /// <summary>設備の名前 (カード・図鑑)。</summary>
        public static string MachineName(LineKind k) => k switch
        {
            LineKind.Mine => "採掘機",
            LineKind.Smelt => "精錬炉",
            LineKind.Process => "加工機",
            LineKind.Assemble => "組立機",
            _ => "設備",
        };

        /// <summary>開拓ツリーのノード Id に使う短い名前 (ln_mine / la_vet_smelt など。既存の Id のまま)。</summary>
        public static string Key(LineKind k) => k switch
        {
            LineKind.Mine => "mine",
            LineKind.Smelt => "smelt",
            LineKind.Process => "process",
            LineKind.Assemble => "assemble",
            _ => null,
        };

        /// <summary>この種類の工程の増速スキル (LineTree.SpeedMine など)。全惑星共通。</summary>
        public static string SpeedNode(LineKind k) => "speed_" + Key(k);

        /// <summary>旧核と共用の <see cref="FacilityKind"/> への対応 (アイコン・図鑑・施設ブーストなど、既存の表示がまだ FacilityKind で引くため)。</summary>
        public static FacilityKind ToFacilityKind(LineKind k) => k switch
        {
            LineKind.Mine => FacilityKind.Miner,
            LineKind.Smelt => FacilityKind.Smelter,
            LineKind.Process => FacilityKind.Processor,
            _ => FacilityKind.Assembler,
        };

        public static LineKind FromFacilityKind(FacilityKind k) => k switch
        {
            FacilityKind.Miner => LineKind.Mine,
            FacilityKind.Smelter => LineKind.Smelt,
            FacilityKind.Processor => LineKind.Process,
            _ => LineKind.Assemble,
        };
    }
}
