using System;
using UnityEngine;
#if ROADSENSE_WEBXR
using WebXR;
#endif

namespace RoadSense.XRBridge
{
    /// <summary>
    /// Small wrapper around the WebXR Export package (com.de-panther.webxr).
    ///
    /// Why a separate assembly (RoadSense.WebXRBridge.asmdef)? The package's "WebXR" assembly is
    /// not auto-referenced, so normal game scripts (Assembly-CSharp) cannot use it directly.
    /// This assembly references it and exposes only what the game needs. The ROADSENSE_WEBXR
    /// define is set automatically (asmdef "Version Defines") only when the package is installed,
    /// so the project still compiles if the package is removed.
    /// </summary>
    public static class WebXRBridge
    {
        /// <summary>True while an immersive VR session (headset) is running.</summary>
        public static bool InImmersiveVR { get; private set; }
        /// <summary>True once the browser reports that immersive-vr is possible.</summary>
        public static bool VRSupported { get; private set; }
        /// <summary>Raised when entering (true) or leaving (false) immersive VR.</summary>
        public static event Action<bool> ImmersiveChanged;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Init()
        {
            InImmersiveVR = VRSupported = false;
#if ROADSENSE_WEBXR
            // Static events: safe to subscribe before WebXRManager exists.
            WebXRManager.OnXRChange -= OnXRChange;
            WebXRManager.OnXRChange += OnXRChange;
            WebXRManager.OnXRCapabilitiesUpdate -= OnCapabilities;
            WebXRManager.OnXRCapabilitiesUpdate += OnCapabilities;
#endif
        }

#if ROADSENSE_WEBXR
        static void OnXRChange(WebXRState state, int viewsCount, Rect leftRect, Rect rightRect)
        {
            bool vr = state == WebXRState.VR;
            if (vr == InImmersiveVR) return;
            InImmersiveVR = vr;
            Debug.Log("[WebXRBridge] Immersive VR " + (vr ? "STARTED" : "ENDED") + " (views: " + viewsCount + ")");
            ImmersiveChanged?.Invoke(vr);
        }

        static void OnCapabilities(WebXRDisplayCapabilities capabilities)
        {
            VRSupported = capabilities.canPresentVR;
            Debug.Log("[WebXRBridge] Browser can present VR: " + VRSupported);
        }
#endif
    }
}
