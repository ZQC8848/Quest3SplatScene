using UnityEngine;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine.InputSystem;

public class MeshToPointCloudExporter : MonoBehaviour
{
    [Header("Box 设置（会过滤贴地/贴墙面）")]
    [Tooltip("要导出的 Box 物体列表，若为空则跳过 Box 采样")]
    public List<GameObject> targetBoxes = new List<GameObject>();

    [Header("房间表面设置（墙面 / 地板 / 天花板，全面采样）")]
    [Tooltip("墙面、地板、天花板物体列表，全部面均会采样生成点云")]
    public List<GameObject> roomSurfaces = new List<GameObject>();

    [Header("遮挡检测设置")]
    [Tooltip("射线检测最大距离（米），用于判断房间表面点是否被 Box 遮挡")]
    public float occlusionRayMaxDistance = 10f;

    [Tooltip("射线起点沿法线方向偏移量，避免与自身面相交")]
    public float rayOriginOffset = 0.001f;

    [Header("采样设置")]
    [Tooltip("每平方米采样点数量")]
    public float pointsPerSquareMeter = 500f;

    [Header("Box 过滤设置")]
    [Tooltip("法线向下阈值，超过此值认为是底面（贴地板）跳过，建议 0.7")]
    [Range(0f, 1f)]
    public float downwardThreshold = 0.7f;

    [Tooltip("面中心距墙面小于此距离（米）时认为贴墙，跳过")]
    public float wallProximityDistance = 0.05f;

    [Tooltip("法线与墙法线点积绝对值超过此阈值认为平行，建议 0.9")]
    [Range(0f, 1f)]
    public float wallParallelThreshold = 0.9f;

    [Header("导出设置")]
    [Tooltip("导出路径，留空则保存到 StreamingAssets 文件夹")]
    public string exportPath = "";
    public string fileName = "PointCloud.ply";

    [Header("可视化设置")]
    [Tooltip("在场景中可视化采样的点云（仅编辑器模式）")]
    public bool enableVisualization = false;
    
    [Tooltip("可视化点的颜色")]
    public Color visualizeColor = Color.cyan;

    [Tooltip("可视化点的大小（米）")]
    public float visualizePointSize = 0.02f;

    // 缓存上次采样的点云数据，供可视化使用
    private List<Vector3> _cachedPoints = new List<Vector3>();
    private List<Vector3> _cachedNormals = new List<Vector3>();

    // 可视化生成的 GameObject 容器
    private GameObject _visualizationRoot;

    // 按 P 键导出
    private void Update()
    {
        // if (Keyboard.current != null && Keyboard.current.pKey.wasPressedThisFrame)
        // {
        //     ExportPointCloud();
        // }
    }

    /// <summary>
    /// 收集场景中所有 BoxCollider（Box）和 MeshCollider（墙/地板/天花板）并导出点云 PLY。
    /// 可挂载到 MRUK 的 SceneLoadedEvent 上，也可由 ProcessManager 手动调用。
    /// </summary>
    public void CollectRoomDataAndExport()
    {
        targetBoxes.Clear();
        roomSurfaces.Clear();

        // 第一步：在场景中找到挂载了 MRUKRoom 的物体
        var mrukRoom = FindFirstObjectByType<Meta.XR.MRUtilityKit.MRUKRoom>();
        if (mrukRoom == null)
        {
            Debug.LogError("[MeshToPointCloudExporter] 未找到 MRUKRoom，请确保场景已完成扫描加载。");
            return;
        }

        // 第二步：在 MRUKRoom 的所有孙物体中收集 BoxCollider 和 MeshCollider
        // GetComponentsInChildren 会包含自身及所有层级子物体
        foreach (var col in mrukRoom.GetComponentsInChildren<BoxCollider>(includeInactive: true))
        {
            targetBoxes.Add(col.gameObject);
        }

        foreach (var col in mrukRoom.GetComponentsInChildren<MeshCollider>(includeInactive: true))
        {
            roomSurfaces.Add(col.gameObject);
        }

        // 清除旧的缓存，确保下次采样使用最新数据
        ClearCache();
        ClearVisualization();

        Debug.Log($"[MeshToPointCloudExporter] 场景加载完成（MRUKRoom: {mrukRoom.name}），收集到 {targetBoxes.Count} 个 Box，{roomSurfaces.Count} 个房间表面。");

        
        if (enableVisualization)
        {
            VisualizePointCloud();
        }
        
        ExportPointCloud();
        
    }

    /// <summary>
    /// 可视化所有点云的点（在场景中生成小球表示每个点）
    /// 若尚未采样，则先执行一次采样（不导出文件）
    /// </summary>
    public void VisualizePointCloud()
    {
        // 先清除旧的可视化
        ClearVisualization();

        // 若没有缓存数据，先采样一次
        if (_cachedPoints.Count == 0)
            SampleAll();

        if (_cachedPoints.Count == 0)
        {
            Debug.LogWarning("[MeshToPointCloudExporter] 没有可用的点云数据，请先配置物体列表。");
            return;
        }

        // 创建容器节点
        _visualizationRoot = new GameObject("PointCloud_Visualization");
        _visualizationRoot.transform.SetParent(transform);

        // 用一个共享 Mesh 的 MeshFilter + MeshRenderer 渲染所有点（性能优于生成大量小球）
        Mesh pointMesh = BuildPointMesh(_cachedPoints);

        var go = new GameObject("PointCloud_Mesh");
        go.transform.SetParent(_visualizationRoot.transform);

        var mf = go.AddComponent<MeshFilter>();
        mf.mesh = pointMesh;

        var mr = go.AddComponent<MeshRenderer>();
        // 使用粒子/Unlit 材质，确保点可见
        mr.material = CreatePointMaterial();

        Debug.Log($"[MeshToPointCloudExporter] 可视化完成，共显示 {_cachedPoints.Count} 个点。");
    }

    /// <summary>
    /// 清除场景中的可视化点云
    /// </summary>
    public void ClearVisualization()
    {
        if (_visualizationRoot != null)
        {
            DestroyImmediate(_visualizationRoot);
            _visualizationRoot = null;
        }
    }

    /// <summary>
    /// 清除缓存的点云数据（下次可视化/导出时重新采样）
    /// </summary>
    public void ClearCache()
    {
        _cachedPoints.Clear();
        _cachedNormals.Clear();
    }

    // ──────────────────────────────────────────────
    //  Gizmos 预览（Scene 视图中显示点，不需要运行）
    // ──────────────────────────────────────────────
    private void OnDrawGizmosSelected()
    {
        if (_cachedPoints == null || _cachedPoints.Count == 0) return;

        Gizmos.color = visualizeColor;
        foreach (var p in _cachedPoints)
            Gizmos.DrawSphere(p, visualizePointSize * 0.5f);
    }

    // ──────────────────────────────────────────────
    //  将点云构建为 Mesh（每个点 = 一个极小的四边形朝向摄像机）
    //  Unity Mesh 最大顶点数 65535，超出时分批
    // ──────────────────────────────────────────────
    private Mesh BuildPointMesh(List<Vector3> pts)
    {
        var mesh = new Mesh();
        mesh.name = "PointCloudMesh";

        // 超过 65535 个顶点时启用 32 位索引
        if (pts.Count > 21845)
            mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;

        var verts = new Vector3[pts.Count];
        var colors = new Color[pts.Count];
        var indices = new int[pts.Count];

        for (int i = 0; i < pts.Count; i++)
        {
            verts[i] = pts[i];
            colors[i] = visualizeColor;
            indices[i] = i;
        }

        mesh.vertices = verts;
        mesh.colors = colors;
        mesh.SetIndices(indices, MeshTopology.Points, 0);
        mesh.RecalculateBounds();

        return mesh;
    }

    // ──────────────────────────────────────────────
    //  创建用于渲染点的材质
    // ──────────────────────────────────────────────
    private Material CreatePointMaterial()
    {
        // 优先使用 Unlit/Color，若不存在则用默认材质
        Shader shader = Shader.Find("Unlit/Color");
        if (shader == null)
            shader = Shader.Find("Standard");

        var mat = new Material(shader);
        mat.color = visualizeColor;
        return mat;
    }

    // ──────────────────────────────────────────────
    //  仅采样，不导出（供可视化使用）
    // ──────────────────────────────────────────────
    private void SampleAll()
    {
        _cachedPoints.Clear();
        _cachedNormals.Clear();

        List<Collider> boxColliders = new List<Collider>();
        foreach (var box in targetBoxes)
        {
            if (box == null) continue;
            var col = box.GetComponent<Collider>();
            if (col != null) boxColliders.Add(col);
        }

        foreach (var surface in roomSurfaces)
        {
            if (surface == null) continue;
            SampleAllFaces(surface, boxColliders, _cachedPoints, _cachedNormals);
        }

        if (targetBoxes.Count > 0)
        {
            List<WallPlane> wallPlanes = CollectWallPlanes();
            foreach (var box in targetBoxes)
            {
                if (box == null) continue;
                SampleBoxFaces(box, wallPlanes, _cachedPoints, _cachedNormals);
            }
        }
    }

    /// <summary>
    /// 导出点云为 PLY 文件（可在 Inspector 右键菜单或代码中调用）
    /// </summary>
    [ContextMenu("导出点云 PLY")]
    public void ExportPointCloud()
    {
        List<Vector3> points = new List<Vector3>();
        List<Vector3> normals = new List<Vector3>();

        // ── 1. 采样房间表面（墙/地板/天花板），跳过被 Box 遮挡的点 ──
        // 收集所有 Box 的 Collider，用于遮挡射线检测
        List<Collider> boxColliders = new List<Collider>();
        foreach (var box in targetBoxes)
        {
            if (box == null) continue;
            var col = box.GetComponent<Collider>();
            if (col != null) boxColliders.Add(col);
        }

        foreach (var surface in roomSurfaces)
        {
            if (surface == null) continue;
            SampleAllFaces(surface, boxColliders, points, normals);
        }

        // ── 2. 采样 Box，过滤贴地和贴墙的面 ──
        if (targetBoxes.Count > 0)
        {
            // 从 roomSurfaces 收集墙面平面信息（用于 Box 贴墙检测）
            List<WallPlane> wallPlanes = CollectWallPlanes();

            foreach (var box in targetBoxes)
            {
                if (box == null) continue;
                SampleBoxFaces(box, wallPlanes, points, normals);
            }
        }

        if (points.Count == 0)
        {
            Debug.LogWarning("[MeshToPointCloudExporter] 没有采样到任何点，请检查 Inspector 中的物体列表。");
            return;
        }

        // ── 3. 确定导出路径 ──
        string path = string.IsNullOrEmpty(exportPath)
            ? Application.streamingAssetsPath
            : exportPath;

        // 确保目录存在
        if (!Directory.Exists(path))
            Directory.CreateDirectory(path);

        string fullPath = Path.Combine(path, fileName);

        WritePly(fullPath, points, normals);

        // 同步到缓存，方便导出后直接调用 VisualizePointCloud()
        _cachedPoints = points;
        _cachedNormals = normals;

        Debug.Log($"[MeshToPointCloudExporter] 导出完成！共 {points.Count} 个点，路径：{fullPath}");
    }

    // ──────────────────────────────────────────────
    //  全面采样（房间表面：墙/地板/天花板）
    //  对每个采样点沿法线反方向发射射线，若击中 Box 则跳过（被遮挡）
    // ──────────────────────────────────────────────
    private void SampleAllFaces(GameObject obj, List<Collider> boxColliders,
        List<Vector3> outPoints, List<Vector3> outNormals)
    {
        MeshFilter mf = obj.GetComponent<MeshFilter>();
        if (mf == null || mf.sharedMesh == null) return;

        Mesh mesh = mf.sharedMesh;
        Transform t = obj.transform;

        Vector3[] vertices = mesh.vertices;
        Vector3[] meshNormals = mesh.normals;
        int[] triangles = mesh.triangles;

        for (int i = 0; i < triangles.Length; i += 3)
        {
            int i0 = triangles[i], i1 = triangles[i + 1], i2 = triangles[i + 2];

            Vector3 v0 = t.TransformPoint(vertices[i0]);
            Vector3 v1 = t.TransformPoint(vertices[i1]);
            Vector3 v2 = t.TransformPoint(vertices[i2]);

            Vector3 worldNormal = (
                t.TransformDirection(meshNormals[i0]) +
                t.TransformDirection(meshNormals[i1]) +
                t.TransformDirection(meshNormals[i2])
            ).normalized;

            float area = Vector3.Cross(v1 - v0, v2 - v0).magnitude * 0.5f;
            int sampleCount = Mathf.Max(1, Mathf.RoundToInt(area * pointsPerSquareMeter));

            for (int s = 0; s < sampleCount; s++)
            {
                Vector3 p = RandomPointInTriangle(v0, v1, v2);

                // 射线从采样点沿法线方向偏移一点，朝法线反方向（即朝房间内部）射出
                // 若打中任意 Box Collider，则该点被遮挡，跳过
                if (IsOccludedByBox(p, worldNormal, boxColliders))
                    continue;

                outPoints.Add(p);
                outNormals.Add(worldNormal);
            }
        }
    }

    // ──────────────────────────────────────────────
    //  遮挡检测：从表面点沿法线反方向射线，判断是否被 Box 遮挡
    // ──────────────────────────────────────────────
    private bool IsOccludedByBox(Vector3 point, Vector3 surfaceNormal, List<Collider> boxColliders)
    {
        if (boxColliders.Count == 0) return false;

        // 射线起点：沿法线方向略微偏移，避免与自身碰撞
        Vector3 rayOrigin = point + surfaceNormal * rayOriginOffset;
        // 射线方向：朝法线反方向（朝房间内部）
        Vector3 rayDir = -surfaceNormal;

        if (Physics.Raycast(rayOrigin, rayDir, out RaycastHit hit, occlusionRayMaxDistance))
        {
            // 判断击中的是否为 Box Collider
            foreach (var col in boxColliders)
            {
                if (hit.collider == col)
                    return true;
            }
        }
        return false;
    }

    // ──────────────────────────────────────────────
    //  Box 采样（过滤贴地 + 贴墙的面）
    // ──────────────────────────────────────────────
    private void SampleBoxFaces(GameObject box, List<WallPlane> wallPlanes,
        List<Vector3> outPoints, List<Vector3> outNormals)
    {
        MeshFilter mf = box.GetComponent<MeshFilter>();
        if (mf == null || mf.sharedMesh == null) return;

        Mesh mesh = mf.sharedMesh;
        Transform t = box.transform;

        Vector3[] vertices = mesh.vertices;
        Vector3[] meshNormals = mesh.normals;
        int[] triangles = mesh.triangles;

        for (int i = 0; i < triangles.Length; i += 3)
        {
            int i0 = triangles[i], i1 = triangles[i + 1], i2 = triangles[i + 2];

            Vector3 v0 = t.TransformPoint(vertices[i0]);
            Vector3 v1 = t.TransformPoint(vertices[i1]);
            Vector3 v2 = t.TransformPoint(vertices[i2]);

            Vector3 worldNormal = (
                t.TransformDirection(meshNormals[i0]) +
                t.TransformDirection(meshNormals[i1]) +
                t.TransformDirection(meshNormals[i2])
            ).normalized;

            // 过滤1：朝下的面（贴地板）
            if (Vector3.Dot(worldNormal, Vector3.down) > downwardThreshold)
                continue;

            // 过滤2：紧贴墙壁的面
            Vector3 faceCenter = (v0 + v1 + v2) / 3f;
            if (IsFaceAgainstWall(faceCenter, worldNormal, wallPlanes))
                continue;

            float area = Vector3.Cross(v1 - v0, v2 - v0).magnitude * 0.5f;
            int sampleCount = Mathf.Max(1, Mathf.RoundToInt(area * pointsPerSquareMeter));

            for (int s = 0; s < sampleCount; s++)
            {
                outPoints.Add(RandomPointInTriangle(v0, v1, v2));
                outNormals.Add(worldNormal);
            }
        }
    }

    // ──────────────────────────────────────────────
    //  判断某个面是否紧贴墙壁
    // ──────────────────────────────────────────────
    private bool IsFaceAgainstWall(Vector3 faceCenter, Vector3 faceNormal, List<WallPlane> wallPlanes)
    {
        foreach (var wall in wallPlanes)
        {
            float dot = Mathf.Abs(Vector3.Dot(faceNormal, wall.Normal));
            if (dot < wallParallelThreshold) continue;

            float dist = Mathf.Abs(Vector3.Dot(faceCenter - wall.Point, wall.Normal));
            if (dist < wallProximityDistance)
                return true;
        }
        return false;
    }

    // ──────────────────────────────────────────────
    //  从 roomSurfaces 收集墙壁平面数据（供 Box 过滤使用）
    // ──────────────────────────────────────────────
    private struct WallPlane
    {
        public Vector3 Normal;
        public Vector3 Point;
    }

    private List<WallPlane> CollectWallPlanes()
    {
        var planes = new List<WallPlane>();
        foreach (var surface in roomSurfaces)
        {
            if (surface == null) continue;

            MeshFilter mf = surface.GetComponent<MeshFilter>();
            if (mf != null && mf.sharedMesh != null)
            {
                Vector3[] meshNormals = mf.sharedMesh.normals;
                if (meshNormals.Length > 0)
                {
                    Vector3 n = surface.transform.TransformDirection(meshNormals[0]).normalized;
                    planes.Add(new WallPlane { Normal = n, Point = surface.transform.position });
                    continue;
                }
            }

            // 没有 Mesh 法线，退回用 Transform.forward
            planes.Add(new WallPlane
            {
                Normal = surface.transform.forward,
                Point = surface.transform.position
            });
        }
        return planes;
    }

    // ──────────────────────────────────────────────
    //  在三角形内随机取点（重心坐标法）
    // ──────────────────────────────────────────────
    private Vector3 RandomPointInTriangle(Vector3 a, Vector3 b, Vector3 c)
    {
        float r1 = Mathf.Sqrt(Random.value);
        float r2 = Random.value;
        float u = 1f - r1;
        float v = r1 * (1f - r2);
        float w = r1 * r2;
        return u * a + v * b + w * c;
    }

    // ──────────────────────────────────────────────
    //  写出 ASCII PLY 文件
    // ──────────────────────────────────────────────
    private void WritePly(string fullPath, List<Vector3> points, List<Vector3> normals)
    {
        var sb = new StringBuilder();

        sb.AppendLine("ply");
        sb.AppendLine("format ascii 1.0");
        sb.AppendLine($"element vertex {points.Count}");
        sb.AppendLine("property float x");
        sb.AppendLine("property float y");
        sb.AppendLine("property float z");
        sb.AppendLine("property float nx");
        sb.AppendLine("property float ny");
        sb.AppendLine("property float nz");
        sb.AppendLine("end_header");

        for (int i = 0; i < points.Count; i++)
        {
            Vector3 p = points[i];
            Vector3 n = normals[i];
            sb.AppendLine($"{p.x:F6} {p.y:F6} {p.z:F6} {n.x:F6} {n.y:F6} {n.z:F6}");
        }

        File.WriteAllText(fullPath, sb.ToString(), Encoding.ASCII);
    }
}
