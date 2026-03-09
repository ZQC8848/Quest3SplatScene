using UnityEditor;
using UnityEngine;

[CustomEditor(typeof(AlignedFinished))]
public class AlignedFinishedEditor : Editor
{
    public override void OnInspectorGUI()
    {
        DrawDefaultInspector();

        EditorGUILayout.Space(8);

        AlignedFinished script = (AlignedFinished)target;

        GUI.backgroundColor = new Color(1f, 0.6f, 0.2f);
        if (GUILayout.Button("✔  Apply Aligned Finished State", GUILayout.Height(36)))
        {
            if (script.splatScene != null)
            {
                Undo.RecordObject(script.splatScene, "Set SplatScene Inactive");
                script.splatScene.SetActive(false);
                EditorUtility.SetDirty(script.splatScene);
            }
            else
            {
                Debug.LogWarning("[AlignedFinished] splatScene is not assigned.");
            }

            if (script.Sphere != null)
            {
                Undo.RecordObject(script.Sphere, "Set Sphere Scale");
                script.Sphere.localScale = new Vector3(0.12f, 0.12f, 0.12f);
                EditorUtility.SetDirty(script.Sphere);
            }
            else
            {
                Debug.LogWarning("[AlignedFinished] Sphere is not assigned.");
            }
        }
        GUI.backgroundColor = Color.white;
    }
}

