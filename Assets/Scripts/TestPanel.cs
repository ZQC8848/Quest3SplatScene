using GaussianSplatting.Runtime;
using TMPro;
using UnityEngine;

public class TestPanel : MonoBehaviour
{
    public GameObject splatGameObject;
    private bool isClose = false;
    public TMP_Text RoomStateText;
    
    public GaussianSplatRenderer splatRenderer;
    private bool isTesting = false;
    public TMP_Text TestStateText;

    public void SwitchVirtualRoomState()
    {
        if (isClose)
        {
            splatGameObject.SetActive(true);
            isClose = false;
            RoomStateText.text = "Close Virtual Room";
        }
        else
        {
            splatGameObject.SetActive(false);
            isClose = true;
            RoomStateText.text = "Open Virtual Room";
        }
    }

    public void SwitchTestMode()
    {
        if (isTesting)
        {
            splatRenderer.m_OpacityScale = 1f;
            isTesting = false;
            TestStateText.text = "Enter Test Mode";
        }
        else
        {
            splatRenderer.m_OpacityScale = 0.3f;
            isTesting = true;
            TestStateText.text = "Exit Test Mode";
        }
    }
}
