namespace WakuseiKojocho.Core
{
    /// <summary>
    /// セーブデータの版と移行の入口。
    ///
    /// 方針: 古い版のセーブを読み込んだときは、ゲームの仕様 (必要数の内訳・価格・レートなど) は
    /// 現行のものをそのまま適用する。惑星の途中のセーブも同じ (例: 惑星専用部品の導入前に惑星1以降の途中で
    /// 保存したセーブは、読み込んだ時点から現行の内訳で数える。出荷済みの数はそのまま引き継ぐ)。
    /// 保存形式そのものを変えて変換が要るときだけ、Migrate に版ごとの移行を足して CurrentVersion を上げる。
    ///
    /// 版の履歴:
    ///   1: バージョン欄はあったが方針は未定 (〜惑星専用部品の導入まで。読み込み時は 2 と同じに扱う)
    ///   2: 上の方針を正式化。保存形式は 1 と同じ
    ///   3: 装飾品 (所持・装着) とプレイ時間ブースト (ゲージ・対象マス・残り秒) を追加。
    ///      古いセーブには欄が無く既定値 (何も持っていない・ブーストなし) で読むので変換は要らない
    /// </summary>
    public static partial class SaveFormat
    {
        public const int CurrentVersion = 3;

        /// <summary>
        /// 読み込んだ直後の GameState を現行の版に合わせる。戻り値は移行後の版 (= CurrentVersion)。
        /// 今は形式の変換が要る版が無いので、何も書き換えない。
        /// 新しい版 (CurrentVersion より大きい) のセーブはそのまま読む (知らない項目は失われうる)。
        /// </summary>
        public static int Migrate(GameState s, int savedVersion)
        {
            // 例: if (savedVersion < 3) { /* 版3で変えた形式をここで直す */ }
            return CurrentVersion;
        }

        /// <summary>このアプリより新しい版で保存されたセーブか (警告表示用)。</summary>
        public static bool IsNewerThanCurrent(int savedVersion) => savedVersion > CurrentVersion;
    }
}
