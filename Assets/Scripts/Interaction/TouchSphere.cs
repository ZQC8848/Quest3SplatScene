using System.Collections;
using UnityEngine;

public class TouchSphere : MonoBehaviour
{
    public Transform indexFinger;

    [Header("Target to Activate on Touch")]
    [Tooltip("触碰后激活的 GameObject")]
    public GameObject targetToActivate;

    [Header("Distance Settings")]
    [Tooltip("进入此距离时开始放大")]
    [SerializeField] private float hoverDistance = 0.1f;
    [Tooltip("进入此距离时触发触碰")]
    [SerializeField] private float touchDistance = 0.02f;

    [Header("Hover Scale")]
    [Tooltip("靠近时放大到的倍数")]
    [SerializeField] private float hoverScaleMultiplier = 1.3f;
    [Tooltip("靠近放大的插值速度")]
    [SerializeField] private float hoverScaleSpeed = 8f;

    [Header("Touch Shrink Animation")]
    [Tooltip("缩小消失的持续时间")]
    [SerializeField] private float shrinkDuration = 0.2f;

    private Vector3 _originalScale;
    private bool _touched = false;

    void Start()
    {
        _originalScale = transform.localScale;

        if (targetToActivate != null)
            targetToActivate.SetActive(false);
    }

    void Update()
    {
        if (_touched || indexFinger == null) return;

        float dist = Vector3.Distance(indexFinger.position, transform.position);

        if (dist <= touchDistance)
        {
            // 触碰到
            _touched = true;
            StartCoroutine(ShrinkAndDisappear());
        }
        else if (dist <= hoverDistance)
        {
            // 靠近时平滑放大
            Vector3 targetScale = _originalScale * hoverScaleMultiplier;
            transform.localScale = Vector3.Lerp(transform.localScale, targetScale, Time.deltaTime * hoverScaleSpeed);
        }
        else
        {
            // 恢复原始大小
            transform.localScale = Vector3.Lerp(transform.localScale, _originalScale, Time.deltaTime * hoverScaleSpeed);
        }
    }

    private IEnumerator ShrinkAndDisappear()
    {
        Vector3 startScale = transform.localScale;
        float elapsed = 0f;

        while (elapsed < shrinkDuration)
        {
            elapsed += Time.deltaTime;
            float t = elapsed / shrinkDuration;
            // EaseIn 曲线，缩小感更有冲击力
            transform.localScale = Vector3.Lerp(startScale, Vector3.zero, t * t);
            yield return null;
        }

        transform.localScale = Vector3.zero;

        // 激活目标物体
        if (targetToActivate != null)
            targetToActivate.SetActive(true);

        gameObject.SetActive(false);
    }
}
