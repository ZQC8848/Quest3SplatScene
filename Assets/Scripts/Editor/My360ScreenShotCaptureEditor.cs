using UnityEditor;
using UnityEngine;

[CustomEditor(typeof(My360ScreenShotCapture))]
public class My360ScreenShotCaptureEditor : Editor
{
    public override void OnInspectorGUI()
    {
        // Draw all default serialized fields
        DrawDefaultInspector();

        EditorGUILayout.Space(8);

        My360ScreenShotCapture capture = (My360ScreenShotCapture)target;

        GUI.backgroundColor = new Color(0.4f, 0.8f, 0.4f);
        if (GUILayout.Button("📷  Capture 360 Panorama", GUILayout.Height(36)))
        {
            capture.CaptureAndSave();
        }
        GUI.backgroundColor = Color.white;
    }
}

