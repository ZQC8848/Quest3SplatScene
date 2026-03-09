// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;
using System.IO;
using System.Net.Http;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;

namespace GaussianSplatting.Editor.WorldLabs
{
    /// <summary>
    /// Handles uploading a local image and starting world generation via the WorldLabs API.
    /// After getting the operation_id, pass it to WorldLabsPoller.PollUntilReady().
    /// </summary>
    public static class WorldLabsClient
    {
        const string kBaseUrl = "https://api.worldlabs.ai/marble/v1";

        static readonly HttpClient s_Http = new HttpClient();

        // ── Response types ────────────────────────────────────────────────────
        // Note: Unity JsonUtility cannot deserialize Dictionary, so required_headers
        // is extracted from the raw JSON string separately via ExtractRequiredHeaders().

        [Serializable] class PrepareUploadResponse { public MediaAssetInfo media_asset; public UploadInfo upload_info; }
        [Serializable] class MediaAssetInfo        { public string media_asset_id; }   // field is media_asset_id, not id
        [Serializable] class UploadInfo            { public string upload_url; }
        [Serializable] class GenerateResponse      { public string operation_id; }

        // ── Public API ────────────────────────────────────────────────────────

        /// <summary>
        /// Uploads a local image to WorldLabs and starts world generation.
        /// <paramref name="imagePath"/> may be a Unity-relative path (e.g. "Assets/WorldLabClient/Images/photo.jpg")
        /// or an absolute path.
        /// Returns the full operation URL ready to pass into WorldLabsPoller.PollUntilReady().
        /// </summary>
        public static async Task<string> GenerateWorldFromImage(
            string imagePath,
            string apiToken,
            string displayName = "",
            string textPrompt = null,
            bool isPano = false,
            bool disableRecaption = false,
            CancellationToken ct = default)
        {
            string absImagePath = ResolveToAbsolutePath(imagePath);

            if (!File.Exists(absImagePath))
                throw new FileNotFoundException($"Image not found: {absImagePath}");

            string ext      = Path.GetExtension(absImagePath).TrimStart('.').ToLower();
            string fileName = Path.GetFileName(absImagePath);
            // Normalise jpg → jpeg so the extension in the prepare body matches the MIME type
            string mimeExt  = ext == "jpg" ? "jpeg" : ext;

            // Step 1: Prepare upload → get media_asset_id, upload_url, and required_headers
            Debug.Log($"[WorldLabs] Preparing upload for: {fileName}");
            string prepareBody = $@"{{
                ""file_name"": ""{fileName}"",
                ""kind"": ""image"",
                ""extension"": ""{mimeExt}""
            }}";

            string prepareJson = await PostJsonAsync($"{kBaseUrl}/media-assets:prepare_upload", apiToken, prepareBody, ct);
            var prepare = JsonUtility.FromJson<PrepareUploadResponse>(prepareJson);

            string mediaAssetId = prepare.media_asset.media_asset_id;
            string uploadUrl    = prepare.upload_info.upload_url;
            var requiredHeaders = ExtractRequiredHeaders(prepareJson);
            Debug.Log($"[WorldLabs] media_asset_id: {mediaAssetId}");

            // Step 2: PUT image bytes with the required_headers from the response
            Debug.Log($"[WorldLabs] Uploading image...");
            byte[] imageBytes = await File.ReadAllBytesAsync(absImagePath, ct);
            await PutImageAsync(uploadUrl, imageBytes, ExtToMimeType(ext), requiredHeaders, ct);
            Debug.Log($"[WorldLabs] Image uploaded");

            // Step 3: POST to worlds:generate with the media_asset_id
            Debug.Log($"[WorldLabs] Requesting world generation...");
            string textPromptJson = string.IsNullOrEmpty(textPrompt) ? "null" : $"\"{textPrompt}\"";
            string generateBody = $@"{{
                ""display_name"": ""{displayName}"",
                ""world_prompt"": {{
                    ""type"": ""image"",
                    ""image_prompt"": {{
                        ""source"": ""media_asset"",
                        ""media_asset_id"": ""{mediaAssetId}""
                    }},
                    ""text_prompt"": {textPromptJson},
                    ""is_pano"": {isPano.ToString().ToLower()},
                    ""disable_recaption"": {disableRecaption.ToString().ToLower()}
                }}
            }}";

            string generateJson = await PostJsonAsync($"{kBaseUrl}/worlds:generate", apiToken, generateBody, ct);
            var generate = JsonUtility.FromJson<GenerateResponse>(generateJson);

            if (string.IsNullOrEmpty(generate.operation_id))
                throw new Exception("[WorldLabs] No operation_id returned from worlds:generate");

            string operationUrl = $"{kBaseUrl}/operations/{generate.operation_id}";
            Debug.Log($"[WorldLabs] Generation started. Poll URL: {operationUrl}");
            return operationUrl;
        }

        // ── Helpers ───────────────────────────────────────────────────────────

        // Extracts the required_headers dict from the raw prepare_upload JSON response.
        // Unity JsonUtility cannot deserialize Dictionary, so we parse it with Regex.
        static Dictionary<string, string> ExtractRequiredHeaders(string json)
        {
            var result = new Dictionary<string, string>();
            var blockMatch = Regex.Match(json, "\"required_headers\"\\s*:\\s*(\\{[^}]*\\}|null)");
            if (!blockMatch.Success || blockMatch.Groups[1].Value == "null")
                return result;
            foreach (Match m in Regex.Matches(blockMatch.Groups[1].Value, "\"([^\"]+)\"\\s*:\\s*\"([^\"]*)\""))
                result[m.Groups[1].Value] = m.Groups[2].Value;
            return result;
        }

        // Maps a file extension to the correct MIME type for the Content-Type header.
        // GCS signed URLs are signed with a specific content type so the value must match exactly.
        static string ExtToMimeType(string ext) => ext switch
        {
            "jpg"  => "image/jpeg",
            "jpeg" => "image/jpeg",
            "png"  => "image/png",
            "webp" => "image/webp",
            "gif"  => "image/gif",
            _      => $"image/{ext}"
        };

        // Converts a Unity-relative path (e.g. "Assets/foo/bar.jpg") to absolute.
        // Absolute paths are returned unchanged.
        static string ResolveToAbsolutePath(string path)
        {
            if (Path.IsPathRooted(path))
                return path;

            // Application.dataPath ends with "/Assets"
            string projectRoot = Application.dataPath.Substring(0, Application.dataPath.Length - "Assets".Length);
            return Path.GetFullPath(Path.Combine(projectRoot, path));
        }

        static async Task<string> PostJsonAsync(string url, string apiToken, string json, CancellationToken ct)
        {
            using var req = new HttpRequestMessage(HttpMethod.Post, url);
            req.Headers.Add("WLT-Api-Key", apiToken);
            req.Content = new StringContent(json, Encoding.UTF8, "application/json");
            var res = await s_Http.SendAsync(req, ct);
            res.EnsureSuccessStatusCode();
            return await res.Content.ReadAsStringAsync();
        }

        static async Task PutImageAsync(string uploadUrl, byte[] data, string contentType,
            Dictionary<string, string> requiredHeaders, CancellationToken ct)
        {
            using var req = new HttpRequestMessage(HttpMethod.Put, uploadUrl);
            req.Content = new ByteArrayContent(data);
            req.Content.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue(contentType);

            // Apply every required_header except Content-Type (already set on the content)
            foreach (var kv in requiredHeaders)
            {
                if (!string.Equals(kv.Key, "content-type", StringComparison.OrdinalIgnoreCase))
                    req.Headers.TryAddWithoutValidation(kv.Key, kv.Value);
            }

            var res = await s_Http.SendAsync(req, ct);
            res.EnsureSuccessStatusCode();
        }
    }
}
