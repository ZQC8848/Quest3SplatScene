using System;
using System.IO;
using UnityEngine;

public class My360ScreenShotCapture : MonoBehaviour
{
    [Header("Capture Settings")]
    [Tooltip("The camera to use for rendering. Leave empty to use Camera.main.")]
    [SerializeField] private Camera renderCamera;

    [Tooltip("Width in pixels of the output panorama image (height = width / 2).")]
    [SerializeField] private int captureWidth = 4096;

    [Tooltip("Encode as JPEG (true) or PNG (false).")]
    [SerializeField] private bool encodeAsJPEG = true;

    [Tooltip("Align the panorama to the camera's current yaw direction.")]
    [SerializeField] private bool faceCameraDirection = true;

    [Header("File Settings")]
    [Tooltip("Prefix for the saved file name.")]
    [SerializeField] private string fileNamePrefix = "Panorama_";


    public void CaptureAndSave()
    {
        Debug.Log("[My360ScreenShotCapture] Starting 360 capture...");

        // Use async capture to avoid stalling the main thread
        I360Render.CaptureAsync(OnCaptureComplete, captureWidth, encodeAsJPEG, renderCamera, faceCameraDirection);
    }

    private void OnCaptureComplete(byte[] imageBytes)
    {
        if (imageBytes == null || imageBytes.Length == 0)
        {
            Debug.LogError("[My360ScreenShotCapture] Capture failed – received null or empty data.");
            return;
        }

        string extension = encodeAsJPEG ? ".jpg" : ".png";
        string timestamp  = DateTime.Now.ToString("yyyyMMdd_HHmmss");
        string fileName   = fileNamePrefix + timestamp + extension;

        // StreamingAssets must exist at runtime; create it if it doesn't
        string folder = Application.streamingAssetsPath;
        if (!Directory.Exists(folder))
        {
            Directory.CreateDirectory(folder);
        }

        string fullPath = Path.Combine(folder, fileName);

        try
        {
            File.WriteAllBytes(fullPath, imageBytes);
            Debug.Log($"[My360ScreenShotCapture] 360 panorama saved to: {fullPath}");
        }
        catch (Exception e)
        {
            Debug.LogError($"[My360ScreenShotCapture] Failed to save panorama: {e.Message}");
        }
    }
}
