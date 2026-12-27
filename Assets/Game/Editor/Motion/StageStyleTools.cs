using System;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace Neon.MotionLab.Editor
{
    public static class StageStyleTools
    {
        [MenuItem("霓虹断层/创建缺失的战斗表现库",false,34)]
        public static void EnsureDefaults()
        {
            const string path=StageStyleLibrary.AssetPath;
            var existing=AssetDatabase.LoadAssetAtPath<StageStyleLibrary>(path);
            if(existing)
            {
                Debug.Log("战斗表现库已存在，保留原有场景及动效绑定。",existing);
                return;
            }
            if(File.Exists(path)||File.Exists(path+".meta")||AssetDatabase.LoadMainAssetAtPath(path))
                throw new IOException("表现库目标路径已被占用，保留现有文件。"+path);
            const string folder="Assets/Game/Motion";
            if(!AssetDatabase.IsValidFolder(folder+"/Resources"))AssetDatabase.CreateFolder(folder,"Resources");
            if(!AssetDatabase.IsValidFolder(folder+"/Resources/Neon"))AssetDatabase.CreateFolder(folder+"/Resources","Neon");
            var library=ScriptableObject.CreateInstance<StageStyleLibrary>();
            string error=library.Error(new MotionPlayer(null,true));
            if(error!=null)
            {
                UnityEngine.Object.DestroyImmediate(library);
                throw new InvalidOperationException(error);
            }
            AssetDatabase.CreateAsset(library,path);
            AssetDatabase.SaveAssetIfDirty(library);
            Debug.Log("已创建六场景战斗表现库。",library);
        }
    }

    [CustomEditor(typeof(StageStyleLibrary))]
    sealed class StageStyleInspector : UnityEditor.Editor
    {
        public override void OnInspectorGUI()
        {
            var lib=(StageStyleLibrary)target;
            EditorGUILayout.LabelField("战斗表现库",EditorStyles.boldLabel);
            var issue=lib.Error();
            EditorGUILayout.HelpBox(issue??"六个独立场景，可调整战斗盘、角色、命中反馈、镜头、点数飞行与动效绑定。",
                issue==null?MessageType.Info:MessageType.Warning);
            if(GUILayout.Button("打开战斗表现编辑器",GUILayout.Height(28)))StageStyleWindow.Edit(lib);
        }
    }
}
