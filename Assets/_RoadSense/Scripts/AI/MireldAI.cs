using System;
using UnityEngine;

// Preserved for serialized references; training requires no AI.
public class MireldAI : MonoBehaviour
{
    public void AskAI(string prompt, Action<string> onComplete)
    {
        Debug.LogWarning("RoadSense AI disabled; no provider request was sent.", this);
        onComplete?.Invoke(string.Empty);
    }
}
