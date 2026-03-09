#!/usr/bin/env python3
"""
计算将 source PLY（虚拟场景/Gaussian Splat）对齐到 target PLY（真实扫描房间）所需的变换矩阵。

流程:
  1. 全局配准  — FPFH 特征 + RANSAC（不需要初始猜测）
  2. ICP 精细化 — point-to-plane，快速精确收敛
  3. 将 4×4 变换矩阵分解为 translate / rotation(四元数 xyzw) / scale
  4. 输出为 JSON 文件，可直接在 Unity 中应用到 Transform

两个 PLY 文件的初始状态说明:
  - source.ply (Generated.ply)  : WorldLabs AI 生成的 Gaussian Splat（虚拟场景），
    坐标系由 AI 管线决定，原点和朝向与真实世界无关。
  - target.ply (OriginalRoom.ply): 由 MRUK 扫描真实房间导出的点云，
    坐标系与 Unity 世界空间对齐，轴向和原点与 Unity 场景一致。
  目标: 求变换矩阵 T，使 source 在 Unity 中与 target（真实房间）重合。

用法:
  python align_ply.py source.ply target.ply               # 输出 transform.json（同目录）
  python align_ply.py source.ply target.ply -o out.json   # 输出到指定路径

依赖:
  pip install open3d plyfile scipy numpy
"""

import argparse
import json
import sys
from pathlib import Path

import numpy as np
import open3d as o3d
from plyfile import PlyData
from scipy.spatial.transform import Rotation


# ---------------------------------------------------------------------------
# Registration helpers
# ---------------------------------------------------------------------------

def _load_o3d(path: str) -> o3d.geometry.PointCloud:
    pcd = o3d.io.read_point_cloud(path)
    if len(pcd.points) == 0:
        raise ValueError(f"No points loaded from '{path}'. "
                         "Make sure it is a valid PLY file with x/y/z properties.")
    return pcd


def _preprocess(pcd: o3d.geometry.PointCloud, voxel_size: float):
    """Downsample → estimate normals → compute FPFH features."""
    down = pcd.voxel_down_sample(voxel_size)
    down.estimate_normals(
        o3d.geometry.KDTreeSearchParamHybrid(radius=voxel_size * 2, max_nn=30)
    )
    fpfh = o3d.pipelines.registration.compute_fpfh_feature(
        down,
        o3d.geometry.KDTreeSearchParamHybrid(radius=voxel_size * 5, max_nn=100),
    )
    return down, fpfh


def _global_registration(
    src_down, tgt_down, src_fpfh, tgt_fpfh, voxel_size, ransac_runs: int = 1
) -> o3d.pipelines.registration.RegistrationResult:
    dist = voxel_size * 1.5
    best = None
    for i in range(ransac_runs):
        result = o3d.pipelines.registration.registration_ransac_based_on_feature_matching(
            src_down, tgt_down, src_fpfh, tgt_fpfh,
            mutual_filter=True,
            max_correspondence_distance=dist,
            estimation_method=o3d.pipelines.registration.TransformationEstimationPointToPoint(False),
            ransac_n=3,
            checkers=[
                o3d.pipelines.registration.CorrespondenceCheckerBasedOnEdgeLength(0.9),
                o3d.pipelines.registration.CorrespondenceCheckerBasedOnDistance(dist),
            ],
            criteria=o3d.pipelines.registration.RANSACConvergenceCriteria(
                max_iteration=100000, confidence=0.999
            ),
        )
        if best is None or result.fitness > best.fitness:
            best = result
        if ransac_runs > 1:
            print(f"      RANSAC run {i+1}/{ransac_runs}: fitness={result.fitness:.4f}"
                  f"{'  ← best so far' if result is best else ''}")
    return best


def _icp_refine(
    src: o3d.geometry.PointCloud,
    tgt: o3d.geometry.PointCloud,
    init: np.ndarray,
    voxel_size: float,
    icp_multiplier: float = 0.4,
) -> o3d.pipelines.registration.RegistrationResult:
    # Always re-estimate normals — GS PLY files store nx,ny,nz=0 which makes
    # has_normals() return True but the values are invalid for point-to-plane ICP.
    src.estimate_normals(
        o3d.geometry.KDTreeSearchParamHybrid(radius=voxel_size * 2, max_nn=30)
    )
    tgt.estimate_normals(
        o3d.geometry.KDTreeSearchParamHybrid(radius=voxel_size * 2, max_nn=30)
    )
    return o3d.pipelines.registration.registration_icp(
        src, tgt,
        max_correspondence_distance=voxel_size * icp_multiplier,
        init=init,
        estimation_method=o3d.pipelines.registration.TransformationEstimationPointToPlane(),
        criteria=o3d.pipelines.registration.ICPConvergenceCriteria(max_iteration=200),
    )


# ---------------------------------------------------------------------------
# Transform decomposition → JSON
# ---------------------------------------------------------------------------

def _decompose_transform(T: np.ndarray) -> dict:
    """
    将 4×4 变换矩阵分解为 Unity 可用的 translate / rotation / scale。

    Unity 坐标系说明（左手系，Y-up）：
      本函数仅做数学分解，坐标轴映射（Open3D 右手 Z-up → Unity 左手 Y-up）
      需在 Unity 侧完成，或由调用方在调用前对点云做坐标系转换。

    返回 dict:
      translate : [x, y, z]           — 世界空间平移
      rotation  : [x, y, z, w]        — 单位四元数（xyzw，与 Unity Quaternion 一致）
      scale     : [sx, sy, sz]         — 每轴缩放（通常接近 1 若仅做刚性配准）
    """
    # 提取每列的缩放因子
    R_cols = T[:3, :3]
    sx = np.linalg.norm(R_cols[:, 0])
    sy = np.linalg.norm(R_cols[:, 1])
    sz = np.linalg.norm(R_cols[:, 2])

    # 去掉缩放得到纯旋转矩阵
    R_pure = R_cols / np.array([sx, sy, sz])

    # 四元数（xyzw 顺序，与 Unity Quaternion 一致）
    rot = Rotation.from_matrix(R_pure)
    quat_xyzw = rot.as_quat()  # [x, y, z, w]

    translate = T[:3, 3].tolist()

    return {
        "translate": [float(v) for v in translate],
        "rotation":  [float(v) for v in quat_xyzw],   # x, y, z, w
        "scale":     [float(sx), float(sy), float(sz)],
    }


# ---------------------------------------------------------------------------
# Auto voxel-size estimation
# ---------------------------------------------------------------------------

def _auto_voxel_size(pcd: o3d.geometry.PointCloud) -> float:
    """Estimate a reasonable voxel size as ~1% of the bounding box diagonal."""
    aabb = pcd.get_axis_aligned_bounding_box()
    diag = np.linalg.norm(aabb.get_max_bound() - aabb.get_min_bound())
    return max(diag * 0.01, 1e-4)


# ---------------------------------------------------------------------------
# Main alignment routine
# ---------------------------------------------------------------------------

def _preview(src: o3d.geometry.PointCloud, tgt: o3d.geometry.PointCloud, T: np.ndarray, point_size: float = 2.0) -> None:
    """Show source (yellow, transformed) and target (cyan) together in a viewer."""
    src_vis = o3d.geometry.PointCloud(src)
    src_vis.transform(T)
    src_vis.paint_uniform_color([1.0, 0.85, 0.0])  # yellow = source
    tgt_vis = o3d.geometry.PointCloud(tgt)
    tgt_vis.paint_uniform_color([0.0, 0.75, 1.0])  # cyan   = target

    print("\n      Preview: yellow = source (transformed), cyan = target")
    print("      Close the window to continue.")

    vis = o3d.visualization.Visualizer()
    vis.create_window(
        window_name="Alignment preview — yellow: source | cyan: target",
        width=1280, height=720,
    )
    vis.add_geometry(src_vis)
    vis.add_geometry(tgt_vis)

    opt = vis.get_render_option()
    opt.point_size = point_size
    opt.background_color = np.array([0.15, 0.15, 0.15])
    opt.light_on = False  # GS PLYs have zero normals which cause Phong shading to render black

    vis.run()
    vis.destroy_window()


def view_two(source_path: str, target_path: str, point_size: float = 2.0) -> None:
    """Load two PLY files as-is and show them together (no alignment)."""
    print(f"Loading: {source_path}")
    src = _load_o3d(source_path)
    print(f"  {len(src.points):,} points")
    print(f"Loading: {target_path}")
    tgt = _load_o3d(target_path)
    print(f"  {len(tgt.points):,} points")

    identity = np.eye(4)
    _preview(src, tgt, identity, point_size)


def align_ply(
    source_path: str,
    target_path: str,
    output_path: str,
    voxel_size: float | None,
    preview: bool = False,
    point_size: float = 2.0,
    icp_multiplier: float = 0.4,
    ransac_runs: int = 1,
) -> None:
    print(f"[1/5] 加载 source: {source_path}")
    src_pcd = _load_o3d(source_path)
    print(f"      {len(src_pcd.points):,} 个点")

    print(f"[2/5] 加载 target: {target_path}")
    tgt_pcd = _load_o3d(target_path)
    print(f"      {len(tgt_pcd.points):,} 个点")

    if voxel_size is None:
        voxel_size = _auto_voxel_size(src_pcd)
        print(f"\n      自动体素大小: {voxel_size:.4f}")

    print(f"\n[3/5] 预处理（体素大小 = {voxel_size}）…")
    src_down, src_fpfh = _preprocess(src_pcd, voxel_size)
    tgt_down, tgt_fpfh = _preprocess(tgt_pcd, voxel_size)
    print(f"      Source → {len(src_down.points):,} pts  |  "
          f"Target → {len(tgt_down.points):,} pts")

    print("\n[4/5] 全局配准（RANSAC + FPFH）…")
    result_global = _global_registration(src_down, tgt_down, src_fpfh, tgt_fpfh, voxel_size, ransac_runs)
    print(f"      Fitness:     {result_global.fitness:.4f}")
    print(f"      Inlier RMSE: {result_global.inlier_rmse:.6f}")

    if result_global.fitness < 0.1:
        print("  WARNING: fitness 过低 — 全局配准可能失败，请尝试更小的 --voxel-size 或检查两个点云是否有重叠区域。")

    print("      用 point-to-plane ICP 精细化…")
    result_icp = _icp_refine(src_pcd, tgt_pcd, result_global.transformation, voxel_size, icp_multiplier)
    print(f"      Fitness:     {result_icp.fitness:.4f}")
    print(f"      Inlier RMSE: {result_icp.inlier_rmse:.6f}")

    T = result_icp.transformation
    print(f"\n      最终变换矩阵:\n{T}")

    if preview:
        _preview(src_pcd, tgt_pcd, T, point_size)

    # 分解变换矩阵
    transform_dict = _decompose_transform(T)
    transform_dict["source"] = source_path
    transform_dict["target"] = target_path
    transform_dict["fitness"] = float(result_icp.fitness)
    transform_dict["inlier_rmse"] = float(result_icp.inlier_rmse)
    transform_dict["matrix4x4"] = T.tolist()  # 同时保存原始 4×4 矩阵，方便调试

    # 确保输出路径是 .json
    if not output_path.lower().endswith(".json"):
        output_path = str(Path(output_path).with_suffix(".json"))

    print(f"\n[5/5] 写出变换矩阵 JSON: {output_path}")
    with open(output_path, "w", encoding="utf-8") as f:
        json.dump(transform_dict, f, indent=2, ensure_ascii=False)

    print("      translate:", transform_dict["translate"])
    print("      rotation (xyzw):", transform_dict["rotation"])
    print("      scale:", transform_dict["scale"])
    print("完成。")


# ---------------------------------------------------------------------------
# CLI
# ---------------------------------------------------------------------------

def main() -> None:
    parser = argparse.ArgumentParser(
        description="计算将 source Gaussian Splat PLY 对齐到 target PLY 的变换矩阵，输出为 JSON。",
        formatter_class=argparse.RawDescriptionHelpFormatter,
        epilog=__doc__,
    )
    parser.add_argument("source", help="Source PLY — 虚拟场景（Generated.ply）")
    parser.add_argument("target", help="Target PLY — 真实扫描房间（OriginalRoom.ply），不会被修改")
    parser.add_argument(
        "--output", "-o", default=None, metavar="PATH",
        help="输出 JSON 文件路径（默认：与 source 同目录，文件名为 transform.json）",
    )
    parser.add_argument(
        "--voxel-size", type=float, default=None, metavar="N",
        help="下采样/特征提取的体素大小，省略时自动从包围盒估算。",
    )
    parser.add_argument(
        "--preview", "-p", action="store_true",
        help="配准完成后打开 3D 预览窗口（黄色 = source 变换后，青色 = target）",
    )
    parser.add_argument(
        "--point-size", type=float, default=2.0, metavar="N",
        help="预览窗口中的点大小（默认: 2.0）",
    )
    parser.add_argument(
        "--icp-distance", type=float, default=0.4, metavar="N",
        help="ICP 对应距离 = voxel_size × N（默认: 0.4）。若对齐后仍有偏移可适当增大。",
    )
    parser.add_argument(
        "--ransac-runs", type=int, default=1, metavar="N",
        help="RANSAC 重复次数，取最优结果（默认: 1）。若旋转误差持续存在可设 3-5。",
    )
    parser.add_argument(
        "--view-only", "-v", action="store_true",
        help="仅预览两个点云的原始位置（不执行配准）",
    )
    args = parser.parse_args()

    if args.view_only:
        view_two(args.source, args.target, args.point_size)
        return

    # 默认输出：与 source 同目录的 transform.json
    if args.output:
        output = args.output
        if not output.lower().endswith(".json"):
            output = str(Path(output).with_suffix(".json"))
    else:
        output = str(Path(args.source).parent / "transform.json")

    align_ply(args.source, args.target, output, args.voxel_size, args.preview, args.point_size, args.icp_distance, args.ransac_runs)


if __name__ == "__main__":
    main()
