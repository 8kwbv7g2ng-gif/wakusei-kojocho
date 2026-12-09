using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using UnityEditor;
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
    /// 2. Player Settings (入力 = Both・会社名/製品名・WebGL の既定テンプレート・Gzip 圧縮)
    /// 3. シーンを作る (Main Camera + "Game" に GameBootstrap / GameUI。インスペクターの割り当ては無し)
    /// 4. build/WebGL へビルド。失敗したら終了コード 1 で Unity を閉じる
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
            EnsureAlwaysIncludedShaders();
            ApplyPlayerSettings();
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
            return true;
        }
    }
}
