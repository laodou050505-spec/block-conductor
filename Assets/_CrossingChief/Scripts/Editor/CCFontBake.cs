// 字体预烘（11-27 掉帧巡检）：四个 TMP 字体原来是“动态图集 + 打包时清空”，装到头显上图集是空的，
// 每个字第一次出现都要现场光栅化 + 上传图集（开局标题、提示、结算里一碰到新汉字就卡一下，编辑器里量到一次 200 ms）。
// 现在：把游戏代码里所有字符串用到的字（+ 全部可打印 ASCII + 数字符号）预先加进图集，并关掉“打包时清空”。
// 字体仍是动态的：万一漏了字，运行时照样能补上（只是那一下会卡），不会显示成方块。
// 打包前 CCBuild 会自动跑一遍；也可以手动：cs.py 'result.Log(CrossingChief.EditorTools.CCFontBake.Run());'
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using TMPro;
using UnityEditor;
using UnityEngine;

namespace CrossingChief.EditorTools
{
    public static class CCFontBake
    {
        static readonly string[] Fonts =
        {
            "Assets/_CrossingChief/Art/Fonts/CC_WenKai.asset", "Assets/_CrossingChief/Art/Fonts/CC_ZCOOL.asset",
            "Assets/_CrossingChief/Art/Fonts/CC_Bungee.asset", "Assets/_CrossingChief/Art/Fonts/CC_Grace.asset",
        };

        /// 运行时代码里所有字符串字面量用到的字 + 可打印 ASCII
        public static string Chars()
        {
            var set = new HashSet<char>();
            for (char c = (char)32; c < 127; c++) set.Add(c);
            foreach (var c in "★☆×·—–…“”‘’，。！？、：；（）《》「」·") set.Add(c);
            var lit = new Regex("\"((?:[^\"\\\\]|\\\\.)*)\"");
            foreach (var f in Directory.GetFiles("Assets/_CrossingChief/Scripts/Runtime", "*.cs", SearchOption.AllDirectories))
                foreach (var line in File.ReadAllLines(f))
                    foreach (Match m in lit.Matches(line))
                        foreach (var c in m.Groups[1].Value) if (c >= 32 && !char.IsSurrogate(c)) set.Add(c);
            return new string(set.OrderBy(c => c).ToArray());
        }

        public static string Run()
        {
            var chars = Chars(); var sb = new System.Text.StringBuilder($"预烘字符 {chars.Length} 个\n");
            foreach (var path in Fonts)
            {
                var fa = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(path);
                if (fa == null) { sb.AppendLine("找不到 " + path); continue; }
                int before = fa.characterTable.Count;
                fa.TryAddCharacters(chars, out string missing);
                var so = new SerializedObject(fa);
                var p = so.FindProperty("m_ClearDynamicDataOnBuild"); if (p != null) p.boolValue = false;
                so.ApplyModifiedPropertiesWithoutUndo();
                EditorUtility.SetDirty(fa);
                foreach (var t in fa.atlasTextures) if (t) EditorUtility.SetDirty(t);
                int cjkMissing = missing == null ? 0 : missing.Count(c => c > 0x2E80);
                sb.AppendLine($"{Path.GetFileNameWithoutExtension(path)}：字形 {before} → {fa.characterTable.Count}，图集 {fa.atlasTextures.Length} 张；字体里没有的字 {missing?.Length ?? 0} 个（其中中文 {cjkMissing}）");
            }
            AssetDatabase.SaveAssets();
            return sb.ToString();
        }
    }
}
