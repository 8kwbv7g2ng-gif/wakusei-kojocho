using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using WakuseiKojocho.UnitySide;

namespace WakuseiKojocho.EditorTools
{
    /// <summary>
    /// CI (GitHub Actions の game-ci/unity-builder) から呼ぶ WebGL ビルド。
    /// buildMethod: WakuseiKojocho.EditorTools.BuildWebGL.Build
    ///
    /// リポジトリにはシーンを置いていないので、ここで空のシーンを作って GameBootstrap と GameUI を載せ、
    /// そのシーンだけをビルドする (EditorBuildSettings のシーン一覧には頼らない)。
    /// 作ったシーンは Assets/CIBuild/ に保存する。.gitignore で除外しているのでコミットされない。
    ///
    /// やること:
    /// 1. TMP Essential Resources (TMP Settings と SDF シェーダー) が無ければ取り込む
    /// 2. Player Settings (入力 = Both・会社名/製品名・WebGL の既定テンプレート・Gzip 圧縮・サイズを削る設定)
    /// 3. Resources のテクスチャの取り込み設定 (アイコンの最大サイズなど。.meta をコミットしていないのでここで決める)
    /// 4. シーンを作る (Main Camera + "Game" に GameBootstrap / GameUI。インスペクターの割り当ては無し)
    /// 5. build/WebGL へビルドし、出力のファイルの大きさをログに出す。失敗したら終了コード 1 で Unity を閉じる
    ///
    /// PC で手元実行もできる (メニュー: 惑星工場長 > Build WebGL (CI と同じ))。
    /// ただし Player Settings とグラフィックス設定を書き換えるので、手作業の設定と違う値になっていれば上書きされる。
    /// </summary>
    public static class BuildWebGL
    {
        /// <summary>出力先 (プロジェクト直下からの相対)。workflow (build-webgl.yml) と揃える。</summary>
        public const string OutputPath = "build/WebGL";

        public const string SceneFolder = "Assets/CIBuild";
        public const string ScenePath = SceneFolder + "/CIMain.unity";

        public const string ProductName = "惑星工場長";

        // TMP の実行時フォントアセット (GameUI.Font.cs) が使うシェーダー。ビルドに必ず入れる
        private static readonly string[] TmpShaders =
        {
            "TextMeshPro/Mobile/Distance Field",
            "TextMeshPro/Distance Field",
        };

        private const string TmpSettingsPath = "Assets/TextMesh Pro/Resources/TMP Settings.asset";

        [MenuItem("惑星工場長/Build WebGL (CI と同じ)")]
        private static void BuildFromMenu()
        {
            if (!Run()) Debug.LogError("[BuildWebGL] ビルド失敗");
        }

        /// <summary>CI の入口。失敗したら終了コード 1、成功したら 0 で Unity を閉じる。</summary>
        public static void Build()
        {
            bool ok;
            try
            {
                ok = Run();
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                ok = false;
            }

            if (!ok)
            {
                Debug.LogError("[BuildWebGL] ビルド失敗。終了コード 1 で閉じる");
                EditorApplication.Exit(1);
                return;
            }
            Debug.Log("[BuildWebGL] ビルド成功");
            EditorApplication.Exit(0);
        }

        private static bool Run()
        {
            if (!EnsureTmpEssentials()) return false;
            RemoveUnusedTmpResources();
            EnsureAlwaysIncludedShaders();
            ApplyPlayerSettings();
            ApplySizeSettings();
            ApplyTextureImportSettings();
            if (!CreateScene()) return false;
            return BuildPlayer();
        }

        // ---------------- TMP ----------------

        /// <summary>
        /// TMP Essential Resources を取り込む (CI のまっさらなプロジェクトには無い)。
        /// Unity 6 では TMP は com.unity.ugui に入っていて、取り込み用の unitypackage もそこにある。
        /// AssetDatabase.ImportPackage はバッチモードでは非同期で、取り込み完了前に存在確認へ
        /// 進んでしまい CI で失敗した (2026-12-09) ため、unitypackage を自前で展開する。
        /// </summary>
        private static bool EnsureTmpEssentials()
        {
            if (File.Exists(TmpSettingsPath))
            {
                Debug.Log("[BuildWebGL] TMP Essential Resources は取り込み済み");
                return true;
            }

            string package = FindTmpEssentialsPackage();
            if (package == null)
            {
                Debug.LogError("[BuildWebGL] TMP Essential Resources.unitypackage が com.unity.ugui の中に見つからない");
                return false;
            }

            Debug.Log("[BuildWebGL] TMP Essential Resources を取り込む: " + package);
            try
            {
                ExtractUnityPackage(package);
            }
            catch (Exception ex)
            {
                Debug.LogError("[BuildWebGL] TMP Essential Resources の展開に失敗: " + ex);
                return false;
            }
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);

            if (!File.Exists(TmpSettingsPath))
            {
                Debug.LogError("[BuildWebGL] TMP Essential Resources を取り込んだが " + TmpSettingsPath + " ができていない");
                return false;
            }
            return true;
        }

        /// <summary>
        /// TMP Essential Resources のうち、ゲームで使わないのに Resources に入っていてビルドに入る物を消す
        /// (絵文字のスプライト: 絵 0.34 MB。&lt;sprite&gt; タグは使っていない)。既定フォント (LiberationSans SDF) は
        /// 日本語フォントの準備に失敗したときの受け皿なので残す。CI では毎回取り込み直すので、毎回消す。
        /// </summary>
        private static void RemoveUnusedTmpResources()
        {
            foreach (var path in new[] { "Assets/TextMesh Pro/Resources/Sprite Assets/EmojiOne.asset" })
            {
                if (AssetDatabase.LoadAssetAtPath<UnityEngine.Object>(path) == null) continue;
                bool ok = AssetDatabase.DeleteAsset(path);
                Debug.Log("[BuildWebGL] 使わない TMP の資源を外した: " + path + (ok ? "" : " (消せなかった)"));
            }
        }

        private static string FindTmpEssentialsPackage()
        {
            var info = UnityEditor.PackageManager.PackageInfo.FindForAssetPath("Packages/com.unity.ugui");
            if (info == null || string.IsNullOrEmpty(info.resolvedPath) || !Directory.Exists(info.resolvedPath)) return null;
            return Directory.GetFiles(info.resolvedPath, "TMP Essential Resources.unitypackage", SearchOption.AllDirectories)
                .FirstOrDefault();
        }

        /// <summary>
        /// .unitypackage (gzip された tar) を自前で展開する。
        /// 中身は GUID フォルダごとに asset / asset.meta / pathname (旧形式は pathname.txt) が入っていて、
        /// pathname の1行目が展開先パス。フォルダのエントリは asset を持たない。
        /// </summary>
        private static void ExtractUnityPackage(string packagePath)
        {
            byte[] tar;
            using (var fs = File.OpenRead(packagePath))
            using (var gz = new GZipStream(fs, CompressionMode.Decompress))
            using (var ms = new MemoryStream())
            {
                gz.CopyTo(ms);
                tar = ms.ToArray();
            }

            var entries = new Dictionary<string, TmpPackageEntry>();
            int offset = 0;
            while (offset + 512 <= tar.Length)
            {
                if (IsZeroBlock(tar, offset)) break;

                string name = ReadTarString(tar, offset, 100);
                string prefix = ReadTarString(tar, offset + 345, 155);
                if (!string.IsNullOrEmpty(prefix)) name = prefix + "/" + name;

                if ((tar[offset + 124] & 0x80) != 0)
                    throw new InvalidDataException("tar のサイズが base-256 形式で未対応: " + name);
                string sizeText = ReadTarString(tar, offset + 124, 12).Trim();
                long size = string.IsNullOrEmpty(sizeText) ? 0 : Convert.ToInt64(sizeText, 8);

                int dataStart = offset + 512;
                var data = new byte[(int)size];
                Buffer.BlockCopy(tar, dataStart, data, 0, (int)size);
                offset = dataStart + (int)((size + 511) / 512 * 512);

                string[] parts = name.Split('/');
                if (parts.Length != 2) continue;
                TmpPackageEntry entry;
                if (!entries.TryGetValue(parts[0], out entry))
                {
                    entry = new TmpPackageEntry();
                    entries[parts[0]] = entry;
                }
                switch (parts[1])
                {
                    case "pathname":
                    case "pathname.txt":
                        entry.Pathname = Encoding.UTF8.GetString(data).Split('\n')[0].Trim();
                        break;
                    case "asset":
                        entry.Asset = data;
                        break;
                    case "asset.meta":
                        entry.Meta = data;
                        break;
                }
            }

            string projectRoot = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            int written = 0;
            foreach (var entry in entries.Values)
            {
                if (string.IsNullOrEmpty(entry.Pathname)) continue;
                string dest = Path.GetFullPath(Path.Combine(projectRoot,
                    entry.Pathname.Replace('/', Path.DirectorySeparatorChar)));
                if (!dest.StartsWith(projectRoot)) continue; // プロジェクト外への書き出し防止
                if (entry.Asset != null)
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(dest));
                    File.WriteAllBytes(dest, entry.Asset);
                    written++;
                }
                else
                {
                    Directory.CreateDirectory(dest);
                }
                if (entry.Meta != null) File.WriteAllBytes(dest + ".meta", entry.Meta);
            }
            Debug.Log("[BuildWebGL] TMP Essential Resources を展開した (" + written + " ファイル)");
        }

        private sealed class TmpPackageEntry
        {
            public string Pathname;
            public byte[] Asset;
            public byte[] Meta;
        }

        private static bool IsZeroBlock(byte[] buf, int offset)
        {
            for (int i = 0; i < 512; i++) if (buf[offset + i] != 0) return false;
            return true;
        }

        private static string ReadTarString(byte[] buf, int offset, int maxLength)
        {
            int len = 0;
            while (len < maxLength && buf[offset + len] != 0) len++;
            return Encoding.UTF8.GetString(buf, offset, len);
        }

        /// <summary>
        /// 実行時に作るフォントアセットは Shader.Find でシェーダーを探す。シーンから参照されないシェーダーは
        /// ビルドで落とされるので、グラフィックス設定の Always Included Shaders に足しておく。
        /// </summary>
        private static void EnsureAlwaysIncludedShaders()
        {
            var settings = new SerializedObject(GraphicsSettings.GetGraphicsSettings());
            var list = settings.FindProperty("m_AlwaysIncludedShaders");
            if (list == null)
            {
                Debug.LogWarning("[BuildWebGL] グラフィックス設定に m_AlwaysIncludedShaders が無い。TMP シェーダーの追加を飛ばす");
                return;
            }

            foreach (var name in TmpShaders)
            {
                var shader = Shader.Find(name);
                if (shader == null)
                {
                    Debug.LogWarning("[BuildWebGL] シェーダーが見つからない: " + name);
                    continue;
                }
                bool found = false;
                for (int i = 0; i < list.arraySize; i++)
                    if (list.GetArrayElementAtIndex(i).objectReferenceValue == shader) { found = true; break; }
                if (found) continue;
                list.InsertArrayElementAtIndex(list.arraySize);
                list.GetArrayElementAtIndex(list.arraySize - 1).objectReferenceValue = shader;
                Debug.Log("[BuildWebGL] Always Included Shaders に追加: " + name);
            }
            settings.ApplyModifiedPropertiesWithoutUndo();
            AssetDatabase.SaveAssets();
        }

        // ---------------- Player Settings ----------------

        private static void ApplyPlayerSettings()
        {
            PlayerSettings.companyName = ProductName;
            PlayerSettings.productName = ProductName;

            // 手作業のビルドと同じ: 既定テンプレート + Gzip (展開は workflow 側で行い、GitHub Pages では素のファイルを配る)
            PlayerSettings.WebGL.template = "APPLICATION:Default";
            PlayerSettings.WebGL.compressionFormat = WebGLCompressionFormat.Gzip;
            PlayerSettings.WebGL.decompressionFallback = false;

            SetActiveInputHandlingBoth();
            AssetDatabase.SaveAssets();
        }

        /// <summary>
        /// Active Input Handling = Both (0 = Input Manager, 1 = Input System, 2 = Both)。
        /// GameUI は旧 Input Manager (ENABLE_LEGACY_INPUT_MANAGER) で EventSystem の入力とキー操作を扱う。
        /// 公開 API が無いので Player Settings をシリアライズ経由で書き換える。
        /// </summary>
        private static void SetActiveInputHandlingBoth()
        {
            var playerSettings = AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/ProjectSettings.asset")
                .FirstOrDefault(o => o is PlayerSettings);
            if (playerSettings == null)
            {
                Debug.LogWarning("[BuildWebGL] ProjectSettings.asset を読めない。Active Input Handling を変えずに続ける");
                return;
            }
            var so = new SerializedObject(playerSettings);
            var prop = so.FindProperty("activeInputHandler");
            if (prop == null)
            {
                Debug.LogWarning("[BuildWebGL] activeInputHandler が見つからない。Active Input Handling を変えずに続ける");
                return;
            }
            if (prop.intValue != 2)
            {
                Debug.Log("[BuildWebGL] Active Input Handling: " + prop.intValue + " -> 2 (Both)");
                prop.intValue = 2;
                so.ApplyModifiedPropertiesWithoutUndo();
            }
        }

        // ---------------- ダウンロード量を減らす設定 (2026-12-10 起動の高速化) ----------------
        //
        // 変更前の CI ビルド (ProjectSettings をコミットしていないので Unity の既定値のまま) は
        // WebGL.wasm 27.2 MB / WebGL.data 13.0 MB (展開後)。スマホは起動のたびにほぼ 40 MB を落として wasm をコンパイルしていた。
        // ここで値を明示して、既定値が版で変わってもビルドの中身が変わらないようにする。

        private static void ApplySizeSettings()
        {
            var target = NamedBuildTarget.WebGL;

            // 例外: throw 文で投げた例外だけを捕まえる (スタックトレースを wasm に持たない)。
            // ゲームの try/catch はファイル・JSON (JsonUtility は ArgumentException を throw する)・フォント作成の失敗を捕まえるだけで、
            // null 参照や配列の範囲外 (暗黙の例外) を catch で受けて続ける箇所は無い (2026-12-10 に全 catch を確認)
            PlayerSettings.WebGL.exceptionSupport = WebGLExceptionSupport.ExplicitlyThrownExceptionsOnly;

            // 使っていないエンジンのモジュールと、マネージドコードの使っていない部分を削る (守る物は Assets/link.xml)
            PlayerSettings.stripEngineCode = true;
            PlayerSettings.SetManagedStrippingLevel(target, ManagedStrippingLevel.High);

            // IL2CPP: Master (最適化を最大に) + コード生成をサイズ優先 (ジェネリックの共有を増やす)
            PlayerSettings.SetScriptingBackend(target, ScriptingImplementation.IL2CPP);
            PlayerSettings.SetIl2CppCompilerConfiguration(target, Il2CppCompilerConfiguration.Master);
            PlayerSettings.SetIl2CppCodeGeneration(target, Il2CppCodeGeneration.OptimizeSize);
            SetWasmCodeOptimizationForSize();

            // デバッグシンボルは wasm に入れず、別ファイル (Build/*.symbols.json) に出す。wasm の大きさは変わらない。
            // 実機のエラーの「wasm-function[番号]」を関数名に引くため (Issue #68)。開発ビルドにはしない (BuildPlayer の options も None)
            PlayerSettings.WebGL.debugSymbolMode = WebGLDebugSymbolMode.External;
            EditorUserBuildSettings.development = false;

            // 2回目以降の起動: .data をブラウザ (IndexedDB) に取っておき、変わっていなければ落とし直さない
            PlayerSettings.WebGL.dataCaching = true;

            // 起動時の Unity のスプラッシュ (ロゴの絵 2.7 MB が .data に入り、表示の数秒も待たされる) を出さない。
            // Unity 6 は Personal でも外せる。ライセンスで外せない場合は Unity がこの値を無視してロゴを出す (ビルドは通る)
            PlayerSettings.SplashScreen.show = false;
            PlayerSettings.SplashScreen.showUnityLogo = false;

            Debug.Log("[BuildWebGL] サイズの設定: 例外=" + PlayerSettings.WebGL.exceptionSupport +
                      " / StripEngineCode=" + PlayerSettings.stripEngineCode +
                      " / ManagedStripping=" + PlayerSettings.GetManagedStrippingLevel(target) +
                      " / IL2CPP=" + PlayerSettings.GetIl2CppCompilerConfiguration(target) +
                      " / CodeGeneration=" + PlayerSettings.GetIl2CppCodeGeneration(target) +
                      " / DebugSymbols=" + PlayerSettings.WebGL.debugSymbolMode +
                      " / DataCaching=" + PlayerSettings.WebGL.dataCaching +
                      " / Splash=" + PlayerSettings.SplashScreen.show);
            AssetDatabase.SaveAssets();
        }

        /// <summary>
        /// WebGL の「Code Optimization」をディスクサイズ優先 (LTO 付き) にする。Unity 6 は
        /// UnityEditor.WebGL.UserBuildSettings.codeOptimization (WebGL モジュールのアセンブリにある) で、
        /// それより前は EditorUserBuildSettings のプラットフォーム設定 "CodeOptimization" = "size"。
        /// WebGL モジュールの無いエディターでもこのスクリプトがコンパイルできるよう、型はリフレクションで探す。
        /// </summary>
        private static void SetWasmCodeOptimizationForSize()
        {
            string applied = null;
            var type = AppDomain.CurrentDomain.GetAssemblies()
                .Select(a => a.GetType("UnityEditor.WebGL.UserBuildSettings", false))
                .FirstOrDefault(t => t != null);
            var prop = type?.GetProperty("codeOptimization", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static);
            if (prop != null && prop.PropertyType.IsEnum)
            {
                foreach (var name in new[] { "DiskSizeLTO", "DiskSize" })
                {
                    if (!Enum.IsDefined(prop.PropertyType, name)) continue;
                    prop.SetValue(null, Enum.Parse(prop.PropertyType, name));
                    applied = "UserBuildSettings.codeOptimization=" + prop.GetValue(null);
                    break;
                }
            }
            // 古い版の書き方も合わせて入れておく (Unity 6 では使われない)
            EditorUserBuildSettings.SetPlatformSettings(BuildPipeline.GetBuildTargetName(BuildTarget.WebGL), "CodeOptimization", "size");
            Debug.Log("[BuildWebGL] Code Optimization: " + (applied ?? "UserBuildSettings が無いので EditorUserBuildSettings の CodeOptimization=size だけ"));
        }

        // ---------------- テクスチャ ----------------

        /// <summary>Resources の下のテクスチャの取り込み設定 (フォルダ → 最大サイズ・ミップマップ・ドット絵か)。</summary>
        private static readonly (string folder, int maxSize, bool mipmaps, bool pixelArt)[] TextureRules =
        {
            // アイコン (元は 512x512): 画面で一番大きく出るのは、いちばん寄せたマス (見える窓に4マス) の中のアイコンで
            // スマホでも 150px 前後。256 あれば見た目は変わらない。小さく出す所 (パレット・資源の行) が粗くならないようミップマップは残す
            ("Assets/Resources/Icons", 256, true, false),
            // 背景 (元は 2048x1024): 画面いっぱいに出すので解像度は下げない。UI として等倍前後でしか出さないのでミップマップは不要
            ("Assets/Resources/Backgrounds", 2048, false, false),
            // タイトルのロゴ (ドット絵 1818x276): 圧縮するとドットの縁がにじむので圧縮しない。拡大縮小でぼけないよう Point
            ("Assets/Resources/Title", 2048, false, true),
            // 設定・実績・ドアのドット絵 (144x144): ロゴと同じく圧縮しない・Point
            ("Assets/Resources/UiIcons", 256, false, true),
            // キャラクター (仮 128x128。サイズとドット絵にするかは未決定 → docs/character-art.md): ほかのドット絵と同じ扱い
            ("Assets/Resources/Characters", 256, false, true),
        };

        private static void ApplyTextureImportSettings()
        {
            int changed = 0, total = 0;
            foreach (var (folder, maxSize, mipmaps, pixelArt) in TextureRules)
            {
                if (!AssetDatabase.IsValidFolder(folder)) continue;
                foreach (var guid in AssetDatabase.FindAssets("t:Texture2D", new[] { folder }))
                {
                    var path = AssetDatabase.GUIDToAssetPath(guid);
                    if (!(AssetImporter.GetAtPath(path) is TextureImporter importer)) continue;
                    total++;
                    var compression = pixelArt ? TextureImporterCompression.Uncompressed : TextureImporterCompression.Compressed;
                    var filter = pixelArt ? FilterMode.Point : FilterMode.Bilinear;
                    if (importer.maxTextureSize == maxSize && importer.mipmapEnabled == mipmaps
                        && importer.textureCompression == compression && importer.filterMode == filter
                        && (!pixelArt || importer.npotScale == TextureImporterNPOTScale.None)) continue;
                    importer.maxTextureSize = maxSize;
                    importer.mipmapEnabled = mipmaps;
                    importer.textureCompression = compression;
                    importer.filterMode = filter;
                    if (pixelArt) importer.npotScale = TextureImporterNPOTScale.None; // 2 の累乗に引き伸ばさない (ドットがずれる)
                    importer.SaveAndReimport();
                    changed++;
                }
            }
            Debug.Log("[BuildWebGL] テクスチャの取り込み設定: " + total + " 枚中 " + changed + " 枚を設定し直した");
        }

        // ---------------- シーン ----------------

        private static bool CreateScene()
        {
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            // 画面はすべて Screen Space - Overlay の UI だが、カメラが無いと UI の下が消されず前の絵が残るので 1 台置く。
            // AudioListener もここに付ける (GameAudio は無いときだけ自分で足す)
            var cameraGo = new GameObject("Main Camera");
            cameraGo.tag = "MainCamera";
            var camera = cameraGo.AddComponent<Camera>();
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = Color.black;
            cameraGo.AddComponent<AudioListener>();

            // 本体。GameAudio は GameUI.SetupAudio が足すのでここでは付けない。
            // インスペクターの割り当ては無し (bootstrap は GameUI が自分で探し、フォントは実行時に作る)
            var game = new GameObject("Game");
            game.AddComponent<GameBootstrap>();
            game.AddComponent<GameUI>();

            if (!AssetDatabase.IsValidFolder(SceneFolder))
                AssetDatabase.CreateFolder("Assets", Path.GetFileName(SceneFolder));
            if (!EditorSceneManager.SaveScene(scene, ScenePath))
            {
                Debug.LogError("[BuildWebGL] シーンを保存できない: " + ScenePath);
                return false;
            }
            Debug.Log("[BuildWebGL] シーンを作った: " + ScenePath);
            return true;
        }

        // ---------------- ビルド ----------------

        private static bool BuildPlayer()
        {
            var options = new BuildPlayerOptions
            {
                scenes = new[] { ScenePath },
                locationPathName = OutputPath,
                target = BuildTarget.WebGL,
                targetGroup = BuildTargetGroup.WebGL,
                options = BuildOptions.None,
            };

            Debug.Log("[BuildWebGL] ビルド開始: " + OutputPath);
            BuildReport report = BuildPipeline.BuildPlayer(options);
            var summary = report.summary;
            Debug.Log("[BuildWebGL] 結果: " + summary.result + " / エラー " + summary.totalErrors +
                      " / 警告 " + summary.totalWarnings + " / " + (summary.totalSize / 1024 / 1024) + " MB / " +
                      summary.totalTime);

            if (summary.result != BuildResult.Succeeded) return false;
            if (!File.Exists(Path.Combine(OutputPath, "index.html")))
            {
                Debug.LogError("[BuildWebGL] ビルドは成功扱いだが " + OutputPath + "/index.html が無い");
                return false;
            }
            LogLargestAssets(report);
            return true;
        }

        /// <summary>
        /// .data に入った物の大きい順 (どこを削れば効くかの内訳)。BuildReport の packedAssets から集計する。
        /// </summary>
        private static void LogLargestAssets(BuildReport report)
        {
            try
            {
                var sizes = new Dictionary<string, ulong>();
                foreach (var packed in report.packedAssets)
                    foreach (var info in packed.contents)
                    {
                        string key = string.IsNullOrEmpty(info.sourceAssetPath) ? "(" + info.type + ")" : info.sourceAssetPath;
                        sizes.TryGetValue(key, out var cur);
                        sizes[key] = cur + info.packedSize;
                    }
                var sb = new StringBuilder("[BuildWebGL] .data の内訳 (大きい順 20 件):\n");
                foreach (var kv in sizes.OrderByDescending(kv => kv.Value).Take(20))
                    sb.Append("  ").Append((kv.Value / 1024.0).ToString("0.0")).Append(" KB  ").Append(kv.Key).Append('\n');
                ulong all = 0;
                foreach (var v in sizes.Values) all += v;
                sb.Append("  合計 ").Append((all / 1024.0 / 1024.0).ToString("0.00")).Append(" MB");
                Debug.Log(sb.ToString());
            }
            catch (Exception e)
            {
                Debug.LogWarning("[BuildWebGL] .data の内訳を出せなかった: " + e.Message);
            }
        }
    }
}
