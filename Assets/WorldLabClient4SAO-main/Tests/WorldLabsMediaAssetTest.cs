// TEST SCRIPT - Remove before production

using System.Collections.Generic;
using System.IO;
using System.Net.Http;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using UnityEditor;
using UnityEngine;

namespace GaussianSplatting.Editor
{
    /// <summary>
    /// Isolated test for the WorldLabs media asset upload workflow.
    /// Makes raw HTTP calls and logs every response so required_headers
    /// and field names can be inspected directly.
    /// </summary>
    public static class WorldLabsMediaAssetTest
    {
        const string kApiToken  = "R9uWPlLN3UnTjD4N6hQvKdAPvFbZ6xG8";
        const string kImagePath = "Assets/WorldLabClient/ImageFiles/TestImage.jpg";
        const string kBaseUrl   = "https://api.worldlabs.ai/marble/v1";

        static readonly HttpClient s_Http = new HttpClient();

        [MenuItem("Tools/WorldLabs/Test: Media Asset Upload and Get")]
        public static async void TestUploadAndGet()
        {
            string absPath = ResolveToAbsolutePath(kImagePath);
            if (!File.Exists(absPath))
            {
                Debug.LogError($"[MediaAssetTest] Image not found: {absPath}");
                return;
            }

            string ext      = Path.GetExtension(absPath).TrimStart('.').ToLower();
            string mimeExt  = ext == "jpg" ? "jpeg" : ext;
            string mimeType = $"image/{mimeExt}";
            string fileName = Path.GetFileName(absPath);

            // ── Step 1: prepare_upload ────────────────────────────────────────
            Debug.Log("[MediaAssetTest] Step 1: prepare_upload...");
            string prepareBody = $"{{\"file_name\":\"{fileName}\",\"kind\":\"image\",\"extension\":\"{mimeExt}\"}}";
            string prepareJson = await PostJsonRaw($"{kBaseUrl}/media-assets:prepare_upload", prepareBody);
            Debug.Log($"[MediaAssetTest] prepare_upload raw response:\n{prepareJson}");

            string mediaAssetId = ExtractString(prepareJson, "media_asset_id");
            string uploadUrl    = ExtractString(prepareJson, "upload_url");
            Debug.Log($"[MediaAssetTest] media_asset_id = {mediaAssetId}");
            Debug.Log($"[MediaAssetTest] upload_url     = {uploadUrl}");

            if (string.IsNullOrEmpty(mediaAssetId) || string.IsNullOrEmpty(uploadUrl))
            {
                Debug.LogError("[MediaAssetTest] Could not extract media_asset_id or upload_url — check raw response above");
                return;
            }

            // Extract required_headers from the upload_info block
            var requiredHeaders = ExtractRequiredHeaders(prepareJson);
            if (requiredHeaders.Count == 0)
                Debug.Log("[MediaAssetTest] required_headers: (none)");
            else
            {
                Debug.Log("[MediaAssetTest] required_headers:");
                foreach (var kv in requiredHeaders)
                    Debug.Log($"  {kv.Key}: {kv.Value}");
            }

            // ── Step 2: PUT image bytes ───────────────────────────────────────
            Debug.Log("[MediaAssetTest] Step 2: uploading image...");
            byte[] imageBytes = await File.ReadAllBytesAsync(absPath);

            using var putReq = new HttpRequestMessage(HttpMethod.Put, uploadUrl);
            putReq.Content = new ByteArrayContent(imageBytes);
            putReq.Content.Headers.ContentType =
                new System.Net.Http.Headers.MediaTypeHeaderValue(mimeType);

            // Apply every required_header except Content-Type (already set above)
            foreach (var kv in requiredHeaders)
            {
                if (!string.Equals(kv.Key, "content-type", System.StringComparison.OrdinalIgnoreCase))
                    putReq.Headers.TryAddWithoutValidation(kv.Key, kv.Value);
            }

            var putRes = await s_Http.SendAsync(putReq);
            string putBody = await putRes.Content.ReadAsStringAsync();
            Debug.Log($"[MediaAssetTest] PUT status: {(int)putRes.StatusCode} {putRes.StatusCode}");
            if (!putRes.IsSuccessStatusCode)
            {
                Debug.LogError($"[MediaAssetTest] PUT failed. Body:\n{putBody}");
                return;
            }
            Debug.Log("[MediaAssetTest] Image uploaded successfully");

            // ── Step 3: GET media asset to verify ────────────────────────────
            Debug.Log("[MediaAssetTest] Step 3: verifying via GET...");
            string getJson = await GetRaw($"{kBaseUrl}/media-assets/{mediaAssetId}");
            Debug.Log($"[MediaAssetTest] GET media-asset raw response:\n{getJson}");

            Debug.Log($"[MediaAssetTest] Done. media_asset_id={mediaAssetId} is ready to use in world generation.");
        }

        // ── HTTP helpers ──────────────────────────────────────────────────────

        static async Task<string> PostJsonRaw(string url, string json)
        {
            using var req = new HttpRequestMessage(HttpMethod.Post, url);
            req.Headers.Add("WLT-Api-Key", kApiToken);
            req.Content = new StringContent(json, Encoding.UTF8, "application/json");
            var res = await s_Http.SendAsync(req);
            string body = await res.Content.ReadAsStringAsync();
            if (!res.IsSuccessStatusCode)
                throw new System.Exception($"POST {url} failed {(int)res.StatusCode}: {body}");
            return body;
        }

        static async Task<string> GetRaw(string url)
        {
            using var req = new HttpRequestMessage(HttpMethod.Get, url);
            req.Headers.Add("WLT-Api-Key", kApiToken);
            var res = await s_Http.SendAsync(req);
            string body = await res.Content.ReadAsStringAsync();
            if (!res.IsSuccessStatusCode)
                throw new System.Exception($"GET {url} failed {(int)res.StatusCode}: {body}");
            return body;
        }

        // ── JSON helpers ──────────────────────────────────────────────────────

        // Extracts the first value for a given key from a flat JSON object.
        // e.g. ExtractString("{\"media_asset_id\":\"abc\"}", "media_asset_id") → "abc"
        static string ExtractString(string json, string key)
        {
            var m = Regex.Match(json, $"\"{Regex.Escape(key)}\"\\s*:\\s*\"([^\"]+)\"");
            return m.Success ? m.Groups[1].Value : null;
        }

        // Extracts the required_headers JSON object and returns it as a dict.
        // Handles: "required_headers": {"Key": "Value", ...}
        static Dictionary<string, string> ExtractRequiredHeaders(string json)
        {
            var result = new Dictionary<string, string>();

            // Locate the required_headers block
            var blockMatch = Regex.Match(json, "\"required_headers\"\\s*:\\s*(\\{[^}]*\\}|null)");
            if (!blockMatch.Success || blockMatch.Groups[1].Value == "null")
                return result;

            string block = blockMatch.Groups[1].Value;
            foreach (Match m in Regex.Matches(block, "\"([^\"]+)\"\\s*:\\s*\"([^\"]*)\""))
                result[m.Groups[1].Value] = m.Groups[2].Value;

            return result;
        }

        static string ResolveToAbsolutePath(string path)
        {
            if (Path.IsPathRooted(path)) return path;
            string projectRoot = Application.dataPath.Substring(0, Application.dataPath.Length - "Assets".Length);
            return Path.GetFullPath(Path.Combine(projectRoot, path));
        }
    }
}
