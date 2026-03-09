using UnityEngine;

/// <summary>
/// 单手 Pinch → 移动 TargetSplatScene
/// 双手 Pinch → 缩放 + 水平旋转 TargetSplatScene
/// </summary>
public class ReScaleAndMoveSplatScene : MonoBehaviour
{
    [Header("Target")]
    public Transform targetSplatScene;

    [Header("Hand References")]
    [SerializeField] private OVRHand leftHand;
    [SerializeField] private OVRHand rightHand;

    [Header("Hand Anchor References (Position Source)")]
    [Tooltip("OVRCameraRig/TrackingSpace/LeftHandAnchor")]
    [SerializeField] private Transform leftHandAnchor;
    [Tooltip("OVRCameraRig/TrackingSpace/RightHandAnchor")]
    [SerializeField] private Transform rightHandAnchor;

    [Header("Interaction Settings")]
    [Tooltip("Pinch strength threshold to detect a pinch gesture")]
    [SerializeField] private float pinchThreshold = 0.7f;
    [Tooltip("单手拖拽速度乘数")]
    [SerializeField] private float moveSpeed = 1f;
    [Tooltip("移动速度随 Scale 自适应的系数：0 = 不自适应，1 = 完全线性自适应")]
    [SerializeField, Range(0f, 2f)] private float moveScaleAdaptation = 1f;
    [Tooltip("缩放灵敏度（1 = 线性比例）")]
    [SerializeField] private float scaleSpeed = 1f;
    [Tooltip("最小缩放比例")]
    [SerializeField] private float minScale = 0.05f;
    [Tooltip("最大缩放比例")]
    [SerializeField] private float maxScale = 10f;

    [Header("Debug")]
    [SerializeField] private bool enableDebugLogs;

    // Single-hand state
    private OVRHand _activeSingleHand;
    private Vector3 _lastSingleHandPos;

    // Two-hand state
    private bool _wasTwoHandPinching;
    private Vector3 _lastLeftPos;
    private Vector3 _lastRightPos;
    private float _lastTwoHandDistance;

    // ─────────────────────────────────────────────
    void Start()
    {
        if (leftHand == null || rightHand == null || leftHandAnchor == null || rightHandAnchor == null)
            TryAutoFindReferences();

        if (targetSplatScene == null)
            Debug.LogWarning("[ReScaleMove] targetSplatScene 未赋值！");
    }

    private void TryAutoFindReferences()
    {
#pragma warning disable CS0618
        OVRCameraRig rig = FindObjectOfType<OVRCameraRig>();
#pragma warning restore CS0618
        if (rig == null) { Debug.LogError("[ReScaleMove] 找不到 OVRCameraRig！"); return; }
        if (leftHandAnchor  == null) leftHandAnchor  = rig.leftHandAnchor;
        if (rightHandAnchor == null) rightHandAnchor = rig.rightHandAnchor;

        if (leftHand == null || rightHand == null)
        {
#pragma warning disable CS0618
            OVRHand[] hands = FindObjectsOfType<OVRHand>();
#pragma warning restore CS0618
            foreach (var h in hands)
            {
                string n = h.gameObject.name.ToLower();
                if (leftHand  == null && n.Contains("left"))  leftHand  = h;
                if (rightHand == null && n.Contains("right")) rightHand = h;
            }
        }
        DebugLog("自动找到引用。");
    }

    // ─────────────────────────────────────────────
    void Update()
    {
        if (targetSplatScene == null) return;
        if (leftHand == null || rightHand == null || leftHandAnchor == null || rightHandAnchor == null) return;

        bool leftPinching  = IsPinching(leftHand);
        bool rightPinching = IsPinching(rightHand);

        if (leftPinching && rightPinching)
        {
            HandleTwoHandInteraction();
            _activeSingleHand = null;
        }
        else if (leftPinching || rightPinching)
        {
            if (_wasTwoHandPinching)
            {
                _wasTwoHandPinching = false;
                _activeSingleHand   = null;
            }
            HandleSingleHandMove(leftPinching ? leftHand : rightHand);
        }
        else
        {
            _activeSingleHand   = null;
            _wasTwoHandPinching = false;
        }
    }

    // ─────────────────────────────────────────────
    //  单手移动
    // ─────────────────────────────────────────────
    private void HandleSingleHandMove(OVRHand hand)
    {
        Vector3 currentPos = GetPinchPosition(hand);

        if (_activeSingleHand != hand)
        {
            _activeSingleHand  = hand;
            _lastSingleHandPos = currentPos;
            DebugLog($"单手 Pinch 移动开始 ({hand.gameObject.name})");
            return; // 跳过首帧，防止跳变
        }

        float avgScale = (targetSplatScene.localScale.x + targetSplatScene.localScale.y + targetSplatScene.localScale.z) / 3f;
        float adaptedSpeed = moveSpeed * Mathf.Lerp(1f, avgScale, moveScaleAdaptation);
        Vector3 delta = (currentPos - _lastSingleHandPos) * adaptedSpeed;
        targetSplatScene.position += delta;

        if (delta.sqrMagnitude > 0.000001f)
            DebugLog($"移动 Δ: {delta:F4} → 新位置: {targetSplatScene.position}");

        _lastSingleHandPos = currentPos;
    }

    // ─────────────────────────────────────────────
    //  双手缩放 + 旋转
    // ─────────────────────────────────────────────
    private void HandleTwoHandInteraction()
    {
        Vector3 leftPos  = GetPinchPosition(leftHand);
        Vector3 rightPos = GetPinchPosition(rightHand);

        float   currentDist = Vector3.Distance(leftPos, rightPos);
        Vector3 localUp     = targetSplatScene.up;
        Vector3 currentDir  = Vector3.ProjectOnPlane(rightPos - leftPos, localUp);

        if (!_wasTwoHandPinching)
        {
            _lastTwoHandDistance = currentDist;
            _lastLeftPos         = leftPos;
            _lastRightPos        = rightPos;
            _wasTwoHandPinching  = true;
            DebugLog($"双手 Pinch 开始，距离: {currentDist:F3}m");
            return; // 跳过首帧
        }

        // ── 缩放（距离比例） ──
        if (_lastTwoHandDistance > 0.001f)
        {
            float scaleDelta = Mathf.Pow(currentDist / _lastTwoHandDistance, scaleSpeed);
            Vector3 s = targetSplatScene.localScale * scaleDelta;
            targetSplatScene.localScale = new Vector3(
                Mathf.Clamp(s.x, minScale, maxScale),
                Mathf.Clamp(s.y, minScale, maxScale),
                Mathf.Clamp(s.z, minScale, maxScale));
        }

        // ── 旋转（两手方向向量变化，绕 target 自身局部 Y 轴自转） ──
        Vector3 lastDir = Vector3.ProjectOnPlane(_lastRightPos - _lastLeftPos, localUp);
        if (lastDir.sqrMagnitude > 0.0001f && currentDir.sqrMagnitude > 0.0001f)
        {
            float rotAngle = Vector3.SignedAngle(lastDir, currentDir, localUp);
            // 绕自身局部 Y 轴原地自转，Space.World 保证轴方向是局部 up 在世界空间的实际方向
            targetSplatScene.Rotate(localUp, rotAngle, Space.Self);
        }

        DebugLog($"双手 - 距离:{currentDist:F3}m 缩放:{targetSplatScene.localScale} 旋转Δ:{Vector3.SignedAngle(lastDir, currentDir, localUp):F2}°");

        _lastTwoHandDistance = currentDist;
        _lastLeftPos         = leftPos;
        _lastRightPos        = rightPos;
    }

    // ─────────────────────────────────────────────
    //  Helpers
    // ─────────────────────────────────────────────
    private bool IsPinching(OVRHand hand)
    {
        if (hand == null || !hand.IsTracked) return false;
        return hand.GetFingerPinchStrength(OVRHand.HandFinger.Index) >= pinchThreshold;
    }

    private Vector3 GetPinchPosition(OVRHand hand)
    {
        if (hand != null && hand.IsTracked)
        {
            OVRSkeleton skeleton = hand.GetComponent<OVRSkeleton>();
            if (skeleton != null && skeleton.Bones != null && skeleton.Bones.Count > 0)
            {
                Transform thumbTip = null, indexTip = null;
                foreach (var bone in skeleton.Bones)
                {
                    if (bone.Id == OVRSkeleton.BoneId.Hand_ThumbTip) thumbTip = bone.Transform;
                    if (bone.Id == OVRSkeleton.BoneId.Hand_IndexTip) indexTip = bone.Transform;
                }
                if (thumbTip != null && indexTip != null)
                    return (thumbTip.position + indexTip.position) * 0.5f;
            }
        }
        return (hand == leftHand) ? leftHandAnchor.position : rightHandAnchor.position;
    }

    private void DebugLog(string msg)
    {
        if (enableDebugLogs) Debug.Log($"[ReScaleMove] {msg}");
    }
}
