// SPDX-License-Identifier: MIT

using System;
using System.IO;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Threading;
using System.Threading.Tasks;
using UnityEditor;
using UnityEngine;

namespace GaussianSplatting.Editor.WorldLabs
{
    public static class WorldLabsPoller
    {
        static readonly HttpClient s_Http = new HttpClient();

        // SPZ files are saved here so GaussianSplatService can pick them up
        const string kSpzFolder = "Assets/WorldLabClient/SPZFiles";

        // ── Response types ────────────────────────────────────────────────────

        [Serializable] class OperationResponse  { public bool done; public string error; public OperationResult response; }
        [Serializable] class OperationResult    { public WorldAssets assets; }
        [Serializable] class WorldAssets        { public SplatAssets splats; }
        [Serializable] class SplatAssets        { public SpzUrls spz_urls; }
        [Serializable] class SpzUrls            { public string full_res; }

        // ── Public API ────────────────────────────────────────────────────────

        /// <summary>
        /// Polls the WorldLabs operation URL every <paramref name="intervalSeconds"/> seconds
        /// until the world generation is complete. Returns the full_res SPZ download URL.
        /// </summary>
        public static async Task<string> PollUntilReady(
            string operationUrl,
            string apiToken,
            int intervalSeconds = 5,
            CancellationToken ct = default)
        {
            Debug.Log($"[WorldLabs] Polling: {operationUrl}");

            while (!ct.IsCancellationRequested)
            {
                string json = await GetAsync(operationUrl, apiToken, ct);
                var op = JsonUtility.FromJson<OperationResponse>(json);

                if (!string.IsNullOrEmpty(op.error))
                    throw new Exception($"[WorldLabs] Operation failed: {op.error}");

                if (op.done)
                {
                    string spzUrl = op.response?.assets?.splats?.spz_urls?.full_res;
                    if (string.IsNullOrEmpty(spzUrl))
                        throw new Exception("[WorldLabs] Operation complete but spz_url is missing");

                    Debug.Log($"[WorldLabs] World ready. SPZ URL: {spzUrl}");
                    return spzUrl;
                }

                Debug.Log($"[WorldLabs] Not ready yet, retrying in {intervalSeconds}s...");
                await Task.Delay(intervalSeconds * 1000, ct);
            }

            ct.ThrowIfCancellationRequested();
            return null;
        }

        /// <summary>
        /// Downloads the SPZ file from <paramref name="spzUrl"/> into Assets/WorldLabClient/SPZFiles/
        /// and returns its Unity-relative path (e.g. "Assets/WorldLabClient/SPZFiles/abc123.spz").
        /// Pass the returned path directly to GaussianSplatService.CreateAsset().
        /// </summary>
        public static async Task<string> DownloadSpz(
            string spzUrl,
            string apiToken,
            CancellationToken ct = default)
        {
            // Resolve the SPZ folder to an absolute path and create it if needed
            string projectRoot = Application.dataPath.Substring(0, Application.dataPath.Length - "Assets".Length);
            string absSpzFolder = Path.GetFullPath(Path.Combine(projectRoot, kSpzFolder));
            Directory.CreateDirectory(absSpzFolder);

            string fileName = $"{Guid.NewGuid():N}.spz";
            string absSpzPath = Path.Combine(absSpzFolder, fileName);

            Debug.Log($"[WorldLabs] Downloading SPZ to: {absSpzPath}");
            byte[] data = await GetBytesAsync(spzUrl, apiToken, ct);
            await File.WriteAllBytesAsync(absSpzPath, data, ct);
            Debug.Log($"[WorldLabs] SPZ saved: {fileName}");

            // Register the new file with Unity before the caller tries to use it
            AssetDatabase.Refresh(ImportAssetOptions.ForceUncompressedImport);

            return $"{kSpzFolder}/{fileName}";
        }

        // ── HTTP helpers ──────────────────────────────────────────────────────

        static async Task<string> GetAsync(string url, string apiToken, CancellationToken ct)
        {
            using var req = new HttpRequestMessage(HttpMethod.Get, url);
            req.Headers.Add("WLT-Api-Key", apiToken);
            var res = await s_Http.SendAsync(req, ct);
            res.EnsureSuccessStatusCode();
            return await res.Content.ReadAsStringAsync();
        }

        static async Task<byte[]> GetBytesAsync(string url, string apiToken, CancellationToken ct)
        {
            using var req = new HttpRequestMessage(HttpMethod.Get, url);
            req.Headers.Add("WLT-Api-Key", apiToken);
            var res = await s_Http.SendAsync(req, ct);
            res.EnsureSuccessStatusCode();
            return await res.Content.ReadAsByteArrayAsync();
        }
    }
}
