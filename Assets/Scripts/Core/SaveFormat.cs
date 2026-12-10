using System;

namespace WakuseiKojocho.Core
{
    /// <summary>
    /// セーブデータの版と移行の入口。
    ///
    /// 方針 (版6〜): 船の必要数は「惑星を始めた時点」の計算式で確定してセーブに残し、その惑星の間ずっと使う
    /// (GameState.PlanetShipBase / PlanetExclusiveShare)。バランス調整で必要数の式を変えても、途中の惑星には
    /// さかのぼって効かせず、次の惑星から新しい式になる。開拓ツリーの割引 (船体設計の最適化) は購入なので従来どおりすぐ効く。
    /// 必要数以外の仕様 (価格・レートなど) は、古い版のセーブでも現行のものをそのまま適用する。
    /// 保存形式そのものを変えて変換が要るときだけ、Migrate に版ごとの移行を足して CurrentVersion を上げる。
    ///
    /// 版の履歴:
    ///   1: バージョン欄はあったが方針は未定 (〜惑星専用部品の導入まで。読み込み時は 2 と同じに扱う)
    ///   2: 上の方針を正式化。保存形式は 1 と同じ
    ///   3: 装飾品 (所持・装着) とプレイ時間ブースト (ゲージ・対象マス・残り秒) を追加。
    ///      古いセーブには欄が無く既定値 (何も持っていない・ブーストなし) で読むので変換は要らない
    ///   4: 装飾品の確定ドロップ用に、抽選に数える手動タップの累計・見つけたことがあるか・最初の案内を出したかを追加。
    ///      版3以前は「装飾品を持っていれば見つけたことがある (案内も済み)」とし、タップ累計は鉱脈タップの累計から始める
    ///      (持っていなくて 300 回を超えていれば、次のタップで確定ドロップする)
    ///   5: 中間目標 (この惑星で達成したもの) と一度だけの案内 (表示済み) を追加。
    ///      版4以前で惑星1以降にいるセーブは脱出済みなので「初めての脱出」の案内は出さない。
    ///      途中の惑星の目標は、読み込んだ後の最初の判定で届いているものがまとめて達成になる (報酬も出る)
    ///   6: 船の必要数の確定値 (基準と専用部品の割合) を追加。版5以前は読み込み時に「現行の式で求めた値」を確定値にする
    ///      (今プレイ中の惑星の必要数は、読み込んだ日の値で固定される。出荷済みの数はそのまま)
    ///   7: このデータの通算 (脱出した回数・製品の出荷の通算・ごほうびゲージの発動回数) を追加。実績と生涯統計 (Profile) が使う。
    ///      版6以前は分かる範囲で埋める: 脱出した回数 = 惑星番号 (惑星を進めるのは脱出だけ)、出荷の通算 = この惑星の出荷数
    ///      (前の惑星の分は残っていない)、発動回数 = 0 (発動中なら 1)
    ///   8: プレイヤーが付けた惑星の名前 (惑星ごと) を追加 (フェーズ1)。版7以前には欄が無く、全部既定の名前
    ///      (プロメテウス／グレイシア／ヴォルカン／テンペスト…) で読むので変換は要らない
    ///   9: 盤面の作り直し (フェーズ2): ステージ別の設備・鉱石の解放制の採掘フィールド・中央に固定のポート。
    ///      セル番号がステージ付きになった。版8以前は MigrateBoardFromLegacy で配置ごと移す
    ///      (採掘機は同じ鉱石の新しい鉱脈へ、ほかの設備は各ステージへ。移せない分とベルトは全額返金、2基目以降のポートはポート強化に)。
    ///      チュートリアルの「ベルトで繋ぐ」は「鉱石を解放する」に置き換える
    ///  10: 収取場所とベルト輸送 (第3弾): 設備ごとの収取場所の在庫 (FacilityEntry.stock) とベルト輸送の解放 (beltTransport) を追加。
    ///      ベルトの配置は設備と同じ欄 (kind = Belt) に入る。版9以前は収取場所が空・ベルト無しで読む。
    ///      ただし組立機を解放済み (部品 500 個以上) のセーブはベルト輸送を解放済みにする
    ///      (途中の惑星で、それまで自動で流れていたラインが受け取り待ちで止まるので、すぐにベルトを置けるように)
    ///  11: アップグレードのツリー化 (第4弾): 第4弾で足したノード (採掘機の増速・ボーナス・収取場所の拡張) の段 (planetTree) を追加。
    ///      以前からあるアップグレードは、ノードになってもこれまでの欄 (ピッケル・マルチタップ・鉱石の解放・ポート・ベルト・★) に
    ///      段を持つので、版10以前のセーブはそのまま「対応するノードを購入済み」として読める (旧 → 新の対応は UpgradeTree)。
    ///      前提のノードを買っていないのに以前買っていた段 (例: ピッケル無しのマルチタップ) は、購入済みのまま効果も残し、
    ///      その先のノードも買える (UpgradeTree.PrerequisitesMet)。版10以前は planetTree が空 = 新しいノードは未購入で読む。
    ///      念のため、段が負のもの (手で書き換えたセーブなど) は 0 にする。上限を超えた段は減らさない (効果を減らさないため)
    ///  12: 依頼とチャレンジ (第5弾): 依頼ボードの依頼 (quests)・見送りのクールタイム・依頼の乱数の種・依頼の達成数・
    ///      収取場所の受け取り回数・ベルトで運んだか・チャレンジの達成と受取を追加。
    ///      版11以前は依頼が空 (チュートリアルを終えていれば次の判定で新しく作る) で、チャレンジは
    ///      Challenges.MigrateFromLegacy でいまの累計値から判定できるものを達成済み (未受取) にする
    /// </summary>
    public static partial class SaveFormat
    {
        public const int CurrentVersion = 12;

        /// <summary>
        /// 読み込んだ直後の GameState を現行の版に合わせる。戻り値は移行後の版 (= CurrentVersion)。
        /// 版4より前: 確定ドロップの状態を、持っている装飾品とタップ累計から作る。
        /// 版6より前 (と、確定値の欠けたセーブ): 船の必要数を現行の式で確定する。
        /// 版7より前: このデータの通算 (脱出した回数・製品の出荷の通算・ゲージの発動回数) を分かる範囲で埋める。
        /// 版9より前: 盤面をステージ別・解放制に作り直す (MigrateBoardFromLegacy)。
        /// 版10より前: 組立機を解放済みならベルト輸送を解放済みにする。
        /// 版11より前: 以前のアップグレードの負の段を 0 にする (段はそのまま対応するノードの購入済みとして読める)。
        /// 版12より前: チャレンジをいまの累計値から達成済み (未受取) にする。
        /// 新しい版 (CurrentVersion より大きい) のセーブはそのまま読む (知らない項目は失われうる)。
        /// </summary>
        public static int Migrate(GameState s, int savedVersion)
        {
            if (savedVersion < 4)
            {
                bool owns = s.CellOrnaments.Count > 0;
                foreach (var kv in s.OrnamentInventory) if (kv.Value > 0) owns = true;
                s.HasFoundOrnament = owns;
                s.OrnamentHintShown = owns; // すでに持っている人には最初の案内を出さない
                s.OrnamentTaps = Math.Max(s.OrnamentTaps, s.TotalTaps);
            }
            if (savedVersion < 5 && s.PlanetIndex >= 1) s.SeenHints.Add(OneTimeHints.FirstEscape);
            if (savedVersion < 6 || s.PlanetShipBase <= 0 || s.PlanetExclusiveShare <= 0) PlanetSetup.LockShipRequirement(s);
            if (savedVersion < 7)
            {
                s.EscapeCount = Math.Max(s.EscapeCount, s.PlanetIndex);
                s.ShippedProductsAllTime = Math.Max(s.ShippedProductsAllTime, s.TotalShippedProducts);
                if (s.BoostCell >= 0) s.BoostActivations = Math.Max(s.BoostActivations, 1);
            }
            if (savedVersion < 9)
            {
                MigrateBoardFromLegacy(s);
                if (s.TutorialStep == TutorialStep.ConnectLine) s.TutorialStep = TutorialStep.UnlockOre;
                // 旧「グリッドを6×6に拡張」は「鉱石の解放」に置き換わった。達成済みなら引き継ぐ (報酬は二重に出さない)
                if (s.MilestonesDone.Remove("grid_6")) s.MilestonesDone.Add(Milestones.OresUnlock);
            }
            if (savedVersion < 10 && s.TotalPartsProduced >= Belts.RequiredParts) s.BeltTransport = true;
            if (savedVersion < 11) UpgradeTree.NormalizeLegacyLevels(s);
            if (savedVersion < 12) Challenges.MigrateFromLegacy(s);
            return CurrentVersion;
        }

        /// <summary>このアプリより新しい版で保存されたセーブか (警告表示用)。</summary>
        public static bool IsNewerThanCurrent(int savedVersion) => savedVersion > CurrentVersion;
    }
}
