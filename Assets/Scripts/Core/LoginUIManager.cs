using UnityEngine;

public class LoginUIManager : MonoBehaviour
{
    public GameObject loginPanel;
    public GameObject registerPanel;

    public void ShowRegister()
    {
        loginPanel.SetActive(false);
        registerPanel.SetActive(true);
    }

    public void ShowLogin()
    {
        registerPanel.SetActive(false);
        loginPanel.SetActive(true);
    }
}