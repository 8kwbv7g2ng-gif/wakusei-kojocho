using System;
using TMPro;
using UnityEngine;
using UnityEngine.TextCore.LowLevel;

namespace WakuseiKojocho.UnitySide
{
    /// <summary>
    /// 日本語フォントの実行時フォールバック。
    ///
    /// インスペクターで fontAsset が割り当てられていればそれを使い、ここでは何もしない (手作業のシーンはこれまでどおり)。
    /// 割り当てが無いとき (CI が組み立てたシーンなど) は Resources/Fonts/DotGothic16-Regular.ttf を読み込み、
    /// TMP の動的フォントアセットをその場で作って fontAsset に入れる。
    ///
    /// 文字の範囲: 動的 (Dynamic) アセットなので、画面に出た文字をその都度フォントから取り出してアトラスに足す。
    /// JIS X 0208 の文字はフォント (DotGothic16。SIL OFL 1.1、ライセンス文は同じフォルダの DotGothic16-OFL.txt) が持っているので、7000 字を起動時に焼かずに全部出せる。
    /// UI の記号 (Glyph の ！ ≫ ↑ ★ と ◆ ← → ＋、アップグレード行の — U+2014、カラムの開閉の ▽ △) だけは起動時に先に入れ、
    /// フォントに無い字があれば警告を出す (豆腐になる字を開発中に気づけるように)。
    ///
    /// フォントのファイルが無いときは警告だけ出して TMP の既定フォントのまま進む (落ちない・ビルドも止めない)。
    /// 可変フォント (Variable) は TMP の動的生成で扱えないので、静的な Regular を置くこと。
    /// </summary>
    public sealed partial class GameUI
    {
        /// <summary>Resources からの読み込みパス (拡張子なし)。Assets/Resources/Fonts/DotGothic16-Regular.ttf を置く (フェーズ1で M PLUS Rounded 1c から変更)。</summary>
        public const string FallbackFontPath = "Fonts/DotGothic16-Regular";

        /// <summary>UI が使う記号。起動時にアトラスへ先に入れておく。</summary>
        public const string UiSymbols = "！≫↑★◆←→＋—▽△";

        // 動的アセットの作り方。サンプリング 64pt・余白 6 (約 1 割) で、2048 角のアトラス 1 枚に 700 字ほど入る。
        // あふれたら 2 枚目以降のアトラスを足す (multi atlas)。
        private const int FallbackSamplingSize = 64;
        private const int FallbackPadding = 6;
        private const int FallbackAtlasSize = 2048;

        // シーンを作り直しても同じアセットを使い回す (アトラスを何度も作らない)
        private static TMP_FontAsset s_runtimeFont;
        private static bool s_runtimeFontTried;

        /// <summary>fontAsset が空なら実行時フォントで埋める。Awake から呼ぶ。失敗しても例外を外に出さない。</summary>
        private void EnsureFontAsset()
        {
            if (fontAsset != null) return;
            fontAsset = LoadRuntimeFont();
        }

        internal static TMP_FontAsset LoadRuntimeFont()
        {
            if (s_runtimeFontTried) return s_runtimeFont;
            s_runtimeFontTried = true;
            try
            {
                var font = Resources.Load<Font>(FallbackFontPath);
                if (font == null)
                {
                    Debug.LogWarning("[GameUI] 日本語フォントが見つからない (Resources/" + FallbackFontPath +
                                     ".ttf)。TMP の既定フォントのまま続ける (日本語は豆腐になる)");
                    return null;
                }

                var asset = TMP_FontAsset.CreateFontAsset(font, FallbackSamplingSize, FallbackPadding,
                    GlyphRenderMode.SDFAA, FallbackAtlasSize, FallbackAtlasSize, AtlasPopulationMode.Dynamic, true);
                if (asset == null)
                {
                    Debug.LogWarning("[GameUI] 日本語フォントからフォントアセットを作れなかった。TMP の既定フォントのまま続ける");
                    return null;
                }
                asset.name = "DotGothic16-Regular (runtime)";

                if (!asset.TryAddCharacters(UiSymbols, out string missing) && !string.IsNullOrEmpty(missing))
                    Debug.LogWarning("[GameUI] 日本語フォントに無い記号がある (豆腐になる): " + missing);

                RegisterGlobalFallback(asset);
                s_runtimeFont = asset;
                return asset;
            }
            catch (Exception e)
            {
                // フォントが原因で起動を止めない
                Debug.LogWarning("[GameUI] 日本語フォントの準備に失敗した。TMP の既定フォントのまま続ける: " + e.Message);
                return null;
            }
        }

        /// <summary>
        /// TMP 全体のフォールバックにも足す (fontAsset を経由しない TMP の文字も日本語が出るように)。
        /// TMP Settings が無いビルドでは何もしない。
        /// </summary>
        private static void RegisterGlobalFallback(TMP_FontAsset asset)
        {
            try
            {
                if (TMP_Settings.instance == null) return;
                var list = TMP_Settings.fallbackFontAssets;
                if (list != null && !list.Contains(asset)) list.Add(asset);
            }
            catch (Exception e)
            {
                Debug.LogWarning("[GameUI] TMP のフォールバック一覧に足せなかった: " + e.Message);
            }
        }
    }
}
