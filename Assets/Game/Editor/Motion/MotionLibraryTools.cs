using System.IO;
using UnityEditor;
using UnityEngine;

namespace Neon.MotionLab.Editor
{
    public static class MotionLibraryTools
    {
        [MenuItem("霓虹断层/补齐界面动效", false, 33)]
        public static void AddInterface()
        {
            EnsureDefaults();
            var library=AssetDatabase.LoadAssetAtPath<MotionLibrary>(MotionLibrary.AssetPath);
            if(!library||library.clips==null)throw new IOException("缺失动效库");
            int count=0;
            Undo.RecordObject(library,"补齐界面动效");
            foreach(var clip in MotionDefaults.Interface())
            {
                if(library.clips.Exists(c=>c!=null&&c.id==clip.id))continue;
                if(clip.Error()!=null)throw new IOException(clip.Error());
                library.clips.Add(clip);count++;
            }
            if(count>0)
            {
                EditorUtility.SetDirty(library);
                AssetDatabase.SaveAssetIfDirty(library);
            }
            Debug.Log("NEON_UI_MOTIONS added="+count+" total="+library.clips.Count);
        }

        /// <summary>Batch entry. Existing assets and unimported files are never replaced.</summary>
        [MenuItem("霓虹断层/创建缺失的动效库", false, 32)]
        public static void EnsureDefaults()
        {
            const string path=MotionLibrary.AssetPath;
            if (AssetDatabase.LoadAssetAtPath<MotionLibrary>(path))
            {
                Debug.Log("动效库已存在，已保留所有配置。");
                return;
            }
            if (File.Exists(path) || File.Exists(path+".meta") || AssetDatabase.LoadMainAssetAtPath(path))
                throw new IOException("动效库路径已被占用，请检查原有文件。"+path);
            const string folder="Assets/Game/Motion";
            if (!AssetDatabase.IsValidFolder(folder+"/Resources")) AssetDatabase.CreateFolder(folder,"Resources");
            if (!AssetDatabase.IsValidFolder(folder+"/Resources/Neon")) AssetDatabase.CreateFolder(folder+"/Resources","Neon");
            var library=ScriptableObject.CreateInstance<MotionLibrary>();
            library.clips=MotionDefaults.Catalog();
            string issue=library.Error();
            if (!string.IsNullOrEmpty(issue))
            {
                Object.DestroyImmediate(library);
                throw new System.InvalidOperationException(issue);
            }
            AssetDatabase.CreateAsset(library,path);
            AssetDatabase.SaveAssetIfDirty(library);
            Debug.Log("动效库创建完成，共 "+library.clips.Count+" 项。",library);
        }
    }
}
