using UnityEngine;
using Meta.XR.MRUtilityKit;

public class LoadAndSaveSpatialInfo : MonoBehaviour
{
    private MRUK mruk;
    private MRUKRoom currentRoom;
    
    public Transform VirtualRoom;

    private Vector3 relativePosition;
    private Quaternion relativeRotation;
    private Vector3 savedRoomCenter;
    private Vector3 savedScale;

    // PlayerPrefs 存储键名定义
    private const string POSITION_X_KEY = "VirtualRoom_RelativePos_X";
    private const string POSITION_Y_KEY = "VirtualRoom_RelativePos_Y";
    private const string POSITION_Z_KEY = "VirtualRoom_RelativePos_Z";
    private const string ROTATION_X_KEY = "VirtualRoom_RelativeRot_X";
    private const string ROTATION_Y_KEY = "VirtualRoom_RelativeRot_Y";
    private const string ROTATION_Z_KEY = "VirtualRoom_RelativeRot_Z";
    private const string ROTATION_W_KEY = "VirtualRoom_RelativeRot_W";
    private const string ROOM_CENTER_X_KEY = "VirtualRoom_RoomCenter_X";
    private const string ROOM_CENTER_Y_KEY = "VirtualRoom_RoomCenter_Y";
    private const string ROOM_CENTER_Z_KEY = "VirtualRoom_RoomCenter_Z";
    private const string SCALE_X_KEY = "VirtualRoom_Scale_X";
    private const string SCALE_Y_KEY = "VirtualRoom_Scale_Y";
    private const string SCALE_Z_KEY = "VirtualRoom_Scale_Z";
    private const string HAS_SAVED_DATA_KEY = "VirtualRoom_HasSavedData";

    private void Start()
    {
        // 获取 MRUK 单例实例
        mruk = MRUK.Instance;
        
        if (mruk == null)
        {
            Debug.LogError("MRUK 实例未找到，请确保场景中已添加 MRUK 组件。");
            return;
        }

        // 使用 MRUK 官方推荐 API 注册场景加载回调
        mruk.RegisterSceneLoadedCallback(OnSceneLoaded);
    }

    private void OnSceneLoaded()
    {
        // 使用协程等待房间数据完全加载
        StartCoroutine(WaitForRoomAndInitialize());
    }

    /// <summary>
    /// 等待房间数据完全加载后再初始化空间信息
    /// </summary>
    private System.Collections.IEnumerator WaitForRoomAndInitialize()
    {
        Debug.Log("开始等待房间数据加载...");
        
        // 轮询直到成功获取当前房间
        int attemptCount = 0;
        const int maxAttempts = 50; // 最多尝试 50 次（约 5 秒）
        
        while (currentRoom == null && attemptCount < maxAttempts)
        {
            currentRoom = mruk.GetCurrentRoom();
            
            if (currentRoom != null)
            {
                Debug.Log($"成功获取房间（第 {attemptCount + 1} 次尝试）");
                break;
            }
            
            attemptCount++;
            yield return new WaitForSeconds(0.1f);
        }
        
        // 检查是否成功获取房间
        if (currentRoom == null)
        {
            Debug.LogError("未找到当前房间！请确保已完成场景扫描并上传了房间数据。");
            yield break;
        }

        // 检查 VirtualRoom 是否已赋值
        if (VirtualRoom == null)
        {
            Debug.LogError("VirtualRoom 未赋值，请在 Inspector 中指定 VirtualRoom Transform。");
            yield break;
        }

        // 再等待一帧确保所有组件已完全初始化
        yield return new WaitForEndOfFrame();

        // 现在可以安全地执行后续逻辑
        InitializeSpatialInfo();
    }

    /// <summary>
    /// 初始化空间信息（加载或保存）
    /// </summary>
    private void InitializeSpatialInfo()
    {
        // 计算房间中心位置
        Vector3 roomCenter = currentRoom.transform.position;
        
        Debug.Log($"房间中心位置: {roomCenter}");

        // 检查是否有已保存数据
        if (HasSavedData())
        {
            LoadSpatialInfo();
            Debug.Log("已加载保存的空间信息");
        }
    }


    /// <summary>
    /// 保存 VirtualRoom 相对于 MRUK 房间中心的位置和旋转
    /// </summary>
    public void SaveSpatialInfo()
    {
        // 记录调用位置的堆栈信息（用于调试）
        Debug.Log($"[SaveSpatialInfo] 调用入口 - 当前堆栈: {System.Environment.StackTrace}");
        
        // 检查 MRUK 实例
        if (mruk == null)
        {
            Debug.LogWarning("MRUK 实例未初始化，无法保存空间信息，请等待场景加载完成。");
            return;
        }
        
        // 检查当前房间
        if (currentRoom == null)
        {
            Debug.LogWarning("currentRoom 未初始化，尝试重新获取...");
            currentRoom = mruk.GetCurrentRoom();
            
            if (currentRoom == null)
            {
                Debug.LogError("currentRoom 仍未找到，请确保已完成场景扫描并上传了房间数据。");
                return;
            }
        }
        
        // 检查 VirtualRoom
        if (VirtualRoom == null)
        {
            Debug.LogError("VirtualRoom 未赋值，请在 Inspector 中指定 VirtualRoom Transform。");
            return;
        }


        // 获取房间中心和旋转
        Vector3 roomCenter = currentRoom.transform.position;
        Quaternion roomRotation = currentRoom.transform.rotation;
        
        // 计算相对位置和旋转
        relativePosition = VirtualRoom.position - roomCenter;
        relativeRotation = Quaternion.Inverse(roomRotation) * VirtualRoom.rotation;

        // 保存房间中心位置和缩放（用于检测房间变化）
        savedRoomCenter = roomCenter;
        savedScale = VirtualRoom.localScale;

        // 持久化到 PlayerPrefs
        PlayerPrefs.SetFloat(POSITION_X_KEY, relativePosition.x);
        PlayerPrefs.SetFloat(POSITION_Y_KEY, relativePosition.y);
        PlayerPrefs.SetFloat(POSITION_Z_KEY, relativePosition.z);
        
        PlayerPrefs.SetFloat(ROTATION_X_KEY, relativeRotation.x);
        PlayerPrefs.SetFloat(ROTATION_Y_KEY, relativeRotation.y);
        PlayerPrefs.SetFloat(ROTATION_Z_KEY, relativeRotation.z);
        PlayerPrefs.SetFloat(ROTATION_W_KEY, relativeRotation.w);
        
        PlayerPrefs.SetFloat(ROOM_CENTER_X_KEY, roomCenter.x);
        PlayerPrefs.SetFloat(ROOM_CENTER_Y_KEY, roomCenter.y);
        PlayerPrefs.SetFloat(ROOM_CENTER_Z_KEY, roomCenter.z);
        
        PlayerPrefs.SetFloat(SCALE_X_KEY, savedScale.x);
        PlayerPrefs.SetFloat(SCALE_Y_KEY, savedScale.y);
        PlayerPrefs.SetFloat(SCALE_Z_KEY, savedScale.z);
        
        PlayerPrefs.SetInt(HAS_SAVED_DATA_KEY, 1);
        PlayerPrefs.Save();

        Debug.Log($"[SaveSpatialInfo] 已保存空间信息 - 相对位置: {relativePosition}, 相对旋转: {relativeRotation.eulerAngles}, 缩放: {savedScale}, 房间中心: {roomCenter}");
    }

    /// <summary>
    /// 加载已保存的位置和旋转，并应用到 VirtualRoom
    /// </summary>
    public void LoadSpatialInfo()
    {
        // 检查 MRUK 实例
        if (mruk == null)
        {
            Debug.LogWarning("MRUK 实例未初始化，无法加载空间信息，请等待场景加载完成。");
            return;
        }
        
        // 检查当前房间
        if (currentRoom == null)
        {
            Debug.LogWarning("currentRoom 未初始化，尝试重新获取...");
            currentRoom = mruk.GetCurrentRoom();
            
            if (currentRoom == null)
            {
                Debug.LogError("currentRoom 仍未找到，请确保已完成场景扫描并上传了房间数据。");
                return;
            }
        }
        
        // 检查 VirtualRoom
        if (VirtualRoom == null)
        {
            Debug.LogError("VirtualRoom 未赋值，请在 Inspector 中指定 VirtualRoom Transform。");
            return;
        }

        if (!HasSavedData())
        {
            Debug.LogWarning("没有已保存的空间信息。");
            return;
        }

        // 从 PlayerPrefs 读取相对位置和旋转
        relativePosition = new Vector3(
            PlayerPrefs.GetFloat(POSITION_X_KEY),
            PlayerPrefs.GetFloat(POSITION_Y_KEY),
            PlayerPrefs.GetFloat(POSITION_Z_KEY)
        );

        relativeRotation = new Quaternion(
            PlayerPrefs.GetFloat(ROTATION_X_KEY),
            PlayerPrefs.GetFloat(ROTATION_Y_KEY),
            PlayerPrefs.GetFloat(ROTATION_Z_KEY),
            PlayerPrefs.GetFloat(ROTATION_W_KEY)
        );

        savedRoomCenter = new Vector3(
            PlayerPrefs.GetFloat(ROOM_CENTER_X_KEY),
            PlayerPrefs.GetFloat(ROOM_CENTER_Y_KEY),
            PlayerPrefs.GetFloat(ROOM_CENTER_Z_KEY)
        );

        savedScale = new Vector3(
            PlayerPrefs.GetFloat(SCALE_X_KEY, 1f),
            PlayerPrefs.GetFloat(SCALE_Y_KEY, 1f),
            PlayerPrefs.GetFloat(SCALE_Z_KEY, 1f)
        );

        // 获取当前房间中心和旋转
        Vector3 currentRoomCenter = currentRoom.transform.position;
        Quaternion currentRoomRotation = currentRoom.transform.rotation;

        // 根据当前 MRUK 房间中心和保存的相对位置，恢复 VirtualRoom 的世界坐标
        VirtualRoom.position = currentRoomCenter + relativePosition;
        VirtualRoom.rotation = currentRoomRotation * relativeRotation;
        VirtualRoom.localScale = savedScale;

        Debug.Log($"已加载空间信息 - 恢复位置: {VirtualRoom.position}, 恢复旋转: {VirtualRoom.rotation.eulerAngles}, 缩放: {savedScale}");
        Debug.Log($"保存时的房间中心: {savedRoomCenter}, 当前房间中心: {currentRoomCenter}");
    }

    /// <summary>
    /// 检查是否有已保存数据
    /// </summary>
    private bool HasSavedData()
    {
        return PlayerPrefs.GetInt(HAS_SAVED_DATA_KEY, 0) == 1;
    }

    /// <summary>
    /// 清除所有已保存的空间信息
    /// </summary>
    public void ClearSpatialInfo()
    {
        PlayerPrefs.DeleteKey(POSITION_X_KEY);
        PlayerPrefs.DeleteKey(POSITION_Y_KEY);
        PlayerPrefs.DeleteKey(POSITION_Z_KEY);
        PlayerPrefs.DeleteKey(ROTATION_X_KEY);
        PlayerPrefs.DeleteKey(ROTATION_Y_KEY);
        PlayerPrefs.DeleteKey(ROTATION_Z_KEY);
        PlayerPrefs.DeleteKey(ROTATION_W_KEY);
        PlayerPrefs.DeleteKey(ROOM_CENTER_X_KEY);
        PlayerPrefs.DeleteKey(ROOM_CENTER_Y_KEY);
        PlayerPrefs.DeleteKey(ROOM_CENTER_Z_KEY);
        PlayerPrefs.DeleteKey(SCALE_X_KEY);
        PlayerPrefs.DeleteKey(SCALE_Y_KEY);
        PlayerPrefs.DeleteKey(SCALE_Z_KEY);
        PlayerPrefs.DeleteKey(HAS_SAVED_DATA_KEY);
        PlayerPrefs.Save();

        Debug.Log("已清除所有保存的空间信息");
    }

    private void OnDestroy()
    {
        // 取消注册回调，防止内存泄漏
        if (mruk != null)
        {
            mruk.SceneLoadedEvent.RemoveListener(OnSceneLoaded);
        }
    }
}
