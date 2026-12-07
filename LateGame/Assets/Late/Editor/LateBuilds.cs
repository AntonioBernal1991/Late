using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace Late.EditorTools
{
    /// <summary>
    /// Builds del juego desde el menú Late › Builds o desde la línea de comandos:
    ///   Unity -batchmode -quit -projectPath LateGame -executeMethod Late.EditorTools.LateBuilds.BuildAndroid
    /// Se guardan en LateGame/Builds/ (fuera de git).
    ///
    /// La URL del servidor que lleva la build es la de Resources/LateOnlineSettings (Server Url). Con la
    /// variable de entorno LATE_SERVER_URL se usa otra solo para esa build, sin cambiar el asset:
    ///   LATE_SERVER_URL=https://mi-servidor.example Unity -batchmode ... BuildAndroid
    /// </summary>
    public static class LateBuilds
    {
        private const string OutputRoot = "Builds";
        private const string SettingsPath = "Assets/Late/Resources/LateOnlineSettings.asset";
        public const string ServerUrlVariable = "LATE_SERVER_URL";

        [MenuItem("Late/Builds/Android (desarrollo: permite HTTP para probar con el servidor local)")]
        public static void BuildAndroidDevelopment()
        {
            // Android bloquea HTTP sin cifrar. Para probar contra el Docker del PC (http://IP:5080) se permite
            // solo en esta build de desarrollo; la build final sigue exigiendo HTTPS.
            InsecureHttpOption previous = PlayerSettings.insecureHttpOption;
            PlayerSettings.insecureHttpOption = InsecureHttpOption.DevelopmentOnly;
            bool ok;
            try
            {
                ok = Build(BuildTarget.Android, Path.Combine(OutputRoot, "Android", "Late-dev.apk"),
                    BuildOptions.Development);
            }
            finally
            {
                PlayerSettings.insecureHttpOption = previous;
            }
            ExitIfFailed(ok);
        }

        [MenuItem("Late/Builds/Android")]
        public static void BuildAndroid() =>
            ExitIfFailed(Build(BuildTarget.Android, Path.Combine(OutputRoot, "Android", "Late.apk"), BuildOptions.None));

        [MenuItem("Late/Builds/Windows")]
        public static void BuildWindows() =>
            ExitIfFailed(Build(BuildTarget.StandaloneWindows64, Path.Combine(OutputRoot, "Windows", "Late.exe"), BuildOptions.None));

        /// <summary>Desde la línea de comandos, una build fallida termina con código 1 (después de dejar todo como estaba).</summary>
        private static void ExitIfFailed(bool ok)
        {
            if (!ok && Application.isBatchMode) EditorApplication.Exit(1);
        }

        private static bool Build(BuildTarget target, string path, BuildOptions options)
        {
            string url = System.Environment.GetEnvironmentVariable(ServerUrlVariable);
            if (string.IsNullOrWhiteSpace(url)) return BuildPlayer(target, path, options);

            // Otra URL solo para esta build: se cambia el asset y se deja como estaba al terminar.
            var settings = new SerializedObject(AssetDatabase.LoadAssetAtPath<ScriptableObject>(SettingsPath));
            SerializedProperty serverUrl = settings.FindProperty("serverUrl");
            string previous = serverUrl.stringValue;
            serverUrl.stringValue = url.Trim().TrimEnd('/');
            settings.ApplyModifiedPropertiesWithoutUndo();
            AssetDatabase.SaveAssets();
            Debug.Log($"[Builds] Servidor de esta build: {serverUrl.stringValue}");
            try
            {
                return BuildPlayer(target, path, options);
            }
            finally
            {
                settings.Update();
                serverUrl.stringValue = previous;
                settings.ApplyModifiedPropertiesWithoutUndo();
                AssetDatabase.SaveAssets();
            }
        }

        /// <summary>Genera la build y escribe el resumen en el log. Devuelve si ha salido bien.</summary>
        private static bool BuildPlayer(BuildTarget target, string path, BuildOptions options)
        {
            string[] scenes = EditorBuildSettings.scenes.Where(s => s.enabled).Select(s => s.path).ToArray();
            Directory.CreateDirectory(Path.GetDirectoryName(path));

            BuildReport report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes = scenes,
                locationPathName = path,
                target = target,
                options = options,
            });

            BuildSummary summary = report.summary;
            string message = $"[Builds] {target}: {summary.result}, {summary.totalSize / (1024f * 1024f):0.0} MB, " +
                             $"{summary.totalTime.TotalSeconds:0} s, {summary.totalErrors} errores → {Path.GetFullPath(path)}";

            if (summary.result == BuildResult.Succeeded)
            {
                Debug.Log(message);
                if (!Application.isBatchMode) EditorUtility.RevealInFinder(path);
                return true;
            }
            Debug.LogError(message);
            return false;
        }
    }
}
