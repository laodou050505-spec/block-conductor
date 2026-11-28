// 编辑器里点播放 = 玩游戏（11-26：用户在 Unity 里打不开游戏——截图 / 自测工具把编辑器留在了 CityPreview 这类预览场景，点播放什么也玩不了）。
//   · 当前打开的不是游戏场景（Game_Desktop / Game_XR）时，播放自动从 Game_Desktop（桌面试玩，鼠标操作）开始；停止播放后回到原来的场景
//   · 菜单 街口指挥家/重置存档：清空每关星数和三个教学的“已学会”
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace CrossingChief.EditorTools
{
    [InitializeOnLoad]
    public static class CCPlayStart
    {
        public const string Desktop = "Assets/_CrossingChief/Scenes/Game_Desktop.unity";

        static CCPlayStart() { EditorApplication.playModeStateChanged += OnPlayMode; }

        static void OnPlayMode(PlayModeStateChange s)
        {
            if (s == PlayModeStateChange.EnteredPlayMode && SessionState.GetBool(FinaleKey, false))
            {
                SessionState.SetBool(FinaleKey, false);
                EditorApplication.update += WaitAndStartFinale;
            }
            if (s != PlayModeStateChange.ExitingEditMode) return;
            string act = SceneManager.GetActiveScene().path;
            bool game = act.EndsWith("Game_Desktop.unity") || act.EndsWith("Game_XR.unity");
            EditorSceneManager.playModeStartScene = game ? null : AssetDatabase.LoadAssetAtPath<SceneAsset>(Desktop);
            if (!game) Debug.Log($"[街口指挥家] 当前场景（{(string.IsNullOrEmpty(act) ? "未保存的临时场景" : act)}）不是游戏场景，播放从桌面试玩 Game_Desktop 开始");
        }

        const string FinaleKey = "cc_play_finale";
        /// 菜单：直接看全部通关的结局（没在播放就先进播放，开始界面出来后自动开演；播放中按 F 也行）
        [MenuItem("街口指挥家/直接看结局 _F9")]
        public static void PlayFinale()
        {
            if (EditorApplication.isPlaying) { var f = Object.FindAnyObjectByType<CrossingChief.CCFlow>(); if (f) f.DebugFinale(); return; }
            SessionState.SetBool(FinaleKey, true);
            EditorApplication.EnterPlaymode();
        }

        static void WaitAndStartFinale()
        {
            if (!EditorApplication.isPlaying) { EditorApplication.update -= WaitAndStartFinale; return; }
            var f = Object.FindAnyObjectByType<CrossingChief.CCFlow>();
            if (f == null || f.mode != CrossingChief.CCFlow.Mode.Title || Time.timeSinceLevelLoad < 1f) return;
            EditorApplication.update -= WaitAndStartFinale;
            f.DebugFinale();
        }

        [MenuItem("街口指挥家/重置存档（星数 + 教学）")]
        public static void ResetSave() { Progress.ResetAll(); Debug.Log("[街口指挥家] 存档已清空：从第 1 关开始，三个手势教学会重新出现"); }
    }
}
