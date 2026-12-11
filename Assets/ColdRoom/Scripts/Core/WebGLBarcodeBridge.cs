using UnityEngine;

namespace ColdRoom.Core
{
    /// <summary>Receives scanner callbacks from the WebGL camera overlay.</summary>
    public sealed class WebGLBarcodeBridge : MonoBehaviour
    {
        public void OnBarcodeScanned(string raw)
        {
            BarcodeScanner.HandleScanned(raw);
        }

        public void OnBarcodeCancelled(string ignored)
        {
            BarcodeScanner.HandleCancelled();
        }

        public void OnBarcodeError(string message)
        {
            BarcodeScanner.HandleError(message);
        }
    }
}
