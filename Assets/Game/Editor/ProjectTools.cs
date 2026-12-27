using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace Neon.Editor
{
    public static class ProjectTools
    {
        [MenuItem("霓虹断层/初始化缺失的配置")]
        public static void Prepare()
        {
            var book=AssetDatabase.LoadAssetAtPath<CombatBook>(CombatBook.Path);
            if(!book)
            {
                if(File.Exists(CombatBook.Path))throw new InvalidOperationException("已有配置无法读取，请检查编译错误。");
                book=ScriptableObject.CreateInstance<CombatBook>();
                BookDefaults.Populate(book);
                AssetDatabase.CreateAsset(book,CombatBook.Path);
                AssetDatabase.SaveAssets();
            }
            if(book.skills.Count<1 || book.enemies.Count!=4 || book.deck.Count<2 ||
               book.deck.Any(id=>book.Find(id)==null) || book.skills.GroupBy(s=>s.id).Any(g=>g.Count()>1))
                throw new InvalidDataException("检查战斗数据库中技能 ID、敌人与牌组");
            Debug.Log($"NEON_CONFIG_OK {book.skills.Count} skills / {book.deck.Count} deck / {book.enemies.Count} enemies");
        }

        [MenuItem("霓虹断层/构建 Windows 版本")]
        public static void Build()
        {
            Prepare();
            var result=BuildPipeline.BuildPlayer(new BuildPlayerOptions {
                scenes = EditorBuildSettings.scenes.Where(s=>s.enabled).Select(s=>s.path).ToArray(),
                locationPathName = "Builds/NeonRelay/NeonRelay.exe",
                target=BuildTarget.StandaloneWindows64,options=BuildOptions.None
            });
            if(result.summary.result!=BuildResult.Succeeded)throw new Exception(result.summary.result.ToString());
            Debug.Log("NEON_BUILD_OK "+result.summary.totalSize);
        }
    }
}
