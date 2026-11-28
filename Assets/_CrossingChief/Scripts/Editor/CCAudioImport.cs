// 只导入声音（11-28）：把 ArtSource/Audio 的 wav 复制进工程、设导入参数、重新登记进 CityKit（和 CCCityImport 里声音那段一样，不重导整套城市素材）。
// 改了 Tools/cc_audio.py 之后：python3 Tools/cc_audio.py ArtSource/Audio --sfx-only → cs.py 'result.Log(CrossingChief.EditorTools.CCAudioImport.Run());'
using System.IO;
using CrossingChief;
using UnityEditor;
using UnityEngine;

namespace CrossingChief.EditorTools
{
    public static class CCAudioImport
    {
        const string Art = "Assets/_CrossingChief/Art";
        public static string Run()
        {
            var kit = AssetDatabase.LoadAssetAtPath<CityKit>(Art + "/CityKit.asset");
            if (kit == null) return "找不到 CityKit";
            CCArtImport.CopyDir("ArtSource/Audio", Art + "/Audio", "*.wav");
            AssetDatabase.Refresh();
            kit.sfx.Clear();
            int n = 0;
            foreach (var g in AssetDatabase.FindAssets("t:AudioClip", new[] { Art + "/Audio" }))
            {
                var p = AssetDatabase.GUIDToAssetPath(g); var ai = (AudioImporter)AssetImporter.GetAtPath(p);
                bool music = Path.GetFileName(p).StartsWith("music_");
                var st = ai.defaultSampleSettings;
                st.loadType = music ? AudioClipLoadType.Streaming : AudioClipLoadType.DecompressOnLoad;
                st.compressionFormat = AudioCompressionFormat.Vorbis; st.quality = music ? 0.6f : 0.8f;
                ai.defaultSampleSettings = st; ai.forceToMono = !music; ai.SaveAndReimport();
                var clip = AssetDatabase.LoadAssetAtPath<AudioClip>(p);
                if (clip.name == "music_day") kit.musicDay = clip; else if (clip.name == "music_night") kit.musicNight = clip; else { kit.sfx.Add(clip); n++; }
            }
            EditorUtility.SetDirty(kit); AssetDatabase.SaveAssets();
            return $"音效 {n} 个、音乐 {(kit.musicDay ? 1 : 0) + (kit.musicNight ? 1 : 0)} 首已登记";
        }
    }
}
