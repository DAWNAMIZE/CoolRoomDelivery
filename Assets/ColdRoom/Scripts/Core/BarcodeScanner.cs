using System;
using UnityEngine;
#if UNITY_WEBGL && !UNITY_EDITOR
using System.Runtime.InteropServices;
#endif

namespace ColdRoom.Core
{
    /// <summary>
    /// Bridges the WebGL camera scanner to the app. The scanner lives in a small DOM
    /// overlay and reports back through a persistent GameObject via SendMessage.
    /// </summary>
    public static class BarcodeScanner
    {
        public const string BridgeName = "BarcodeScannerBridge";
        public const string UnavailableReason = "Camera scanning is available in WebGL builds only.";

        private static Action<string> _onScanned;
        private static Action _onCancelled;
        private static Action<string> _onError;
        private static bool _active;

        public static bool IsSupported => Application.platform == RuntimePlatform.WebGLPlayer;

        /// <summary>The exact barcode payload shown on the rider screen.</summary>
        public static string PayloadFor(string orderId, string publicCode)
        {
            return "CR|" + (orderId ?? string.Empty) + "|" + (publicCode ?? string.Empty);
        }

        public static bool Start(Action<string> onScanned, Action onCancelled = null, Action<string> onError = null)
        {
            if (!IsSupported)
            {
                onError?.Invoke(UnavailableReason);
                return false;
            }

            if (_active)
            {
                onError?.Invoke("A scan is already in progress.");
                return false;
            }

            _onScanned = onScanned;
            _onCancelled = onCancelled;
            _onError = onError;
            _active = true;

            try
            {
#if UNITY_WEBGL && !UNITY_EDITOR
                EnsureBridge();
                ColdRoom_StartBarcodeScanner(
                    BridgeName,
                    nameof(WebGLBarcodeBridge.OnBarcodeScanned),
                    nameof(WebGLBarcodeBridge.OnBarcodeCancelled),
                    nameof(WebGLBarcodeBridge.OnBarcodeError));
                return true;
#else
                ClearCallbacks();
                onError?.Invoke(UnavailableReason);
                return false;
#endif
            }
            catch (Exception exception)
            {
                Debug.LogWarning($"[ColdRoom] Barcode scanner could not start: {exception.Message}");
                ClearCallbacks();
                onError?.Invoke("The camera scanner could not be opened.");
                return false;
            }
        }

        /// <summary>Closes the scanner without invoking any callbacks.</summary>
        public static void Stop()
        {
            try
            {
#if UNITY_WEBGL && !UNITY_EDITOR
                ColdRoom_StopBarcodeScanner();
#endif
            }
            catch (Exception exception)
            {
                Debug.LogWarning($"[ColdRoom] Barcode scanner could not be stopped: {exception.Message}");
            }
            finally
            {
                ClearCallbacks();
            }
        }

        internal static void HandleScanned(string raw)
        {
            Action<string> callback = _onScanned;
            ClearCallbacks();
            callback?.Invoke(raw ?? string.Empty);
        }

        internal static void HandleCancelled()
        {
            Action callback = _onCancelled;
            ClearCallbacks();
            callback?.Invoke();
        }

        internal static void HandleError(string message)
        {
            Action<string> callback = _onError;
            ClearCallbacks();
            callback?.Invoke(string.IsNullOrWhiteSpace(message)
                ? "The camera scanner failed."
                : message);
        }

        private static void ClearCallbacks()
        {
            _active = false;
            _onScanned = null;
            _onCancelled = null;
            _onError = null;
        }

#if UNITY_WEBGL && !UNITY_EDITOR
        private static void EnsureBridge()
        {
            if (GameObject.Find(BridgeName) != null)
            {
                return;
            }

            var bridge = new GameObject(BridgeName);
            UnityEngine.Object.DontDestroyOnLoad(bridge);
            bridge.AddComponent<WebGLBarcodeBridge>();
        }

        [DllImport("__Internal")]
        private static extern void ColdRoom_StartBarcodeScanner(
            string bridgeName,
            string scannedMethod,
            string cancelledMethod,
            string errorMethod);

        [DllImport("__Internal")]
        private static extern void ColdRoom_StopBarcodeScanner();
#endif
    }
}
