using UnityEngine;
using UnityEngine.Networking;
using System;
using System.Collections;
using System.Text;

public class MireldAI : MonoBehaviour
{
    private string url = "https://api.mireld.my/v1/chat/completions";
    private string apiKey = "sk-5tYJxk8Q4HtJ83DpTtk8rmed1JT48c4NWZ1v5DJ6HGk";

    public void AskAI(string prompt, Action<string> onComplete)
    {
        StartCoroutine(SendRequest(prompt, onComplete));
    }

    IEnumerator SendRequest(string prompt, Action<string> onComplete)
    {
        string safePrompt = prompt.Replace("\\", "\\\\").Replace("\"", "\\\"")
            .Replace("\r", "\\r").Replace("\n", "\\n").Replace("\t", "\\t");

        string json =
            "{"
            + "\"model\":\"gpt-6-astra\","
            + "\"messages\":["
            + "{"
            + "\"role\":\"user\","
            + "\"content\":\"" + safePrompt + "\""
            + "}"
            + "]"
            + "}";

        UnityWebRequest request =
            new UnityWebRequest(url, "POST");

        byte[] body = Encoding.UTF8.GetBytes(json);

        request.uploadHandler = new UploadHandlerRaw(body);
        request.downloadHandler = new DownloadHandlerBuffer();

        request.SetRequestHeader(
            "Authorization",
            "Bearer " + apiKey
        );

        request.SetRequestHeader(
            "Content-Type",
            "application/json"
        );

        yield return request.SendWebRequest();

        if (request.result == UnityWebRequest.Result.Success)
        {
            onComplete?.Invoke(request.downloadHandler.text);
        }
        else
        {
            Debug.LogError(
                "Mireld Error: " +
                request.responseCode +
                " " +
                request.downloadHandler.text
            );
        }
    }
}
