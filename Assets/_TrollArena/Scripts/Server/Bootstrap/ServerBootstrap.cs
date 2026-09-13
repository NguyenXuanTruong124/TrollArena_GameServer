using Unity.Netcode;
using UnityEngine;

namespace TrollArena.Server.Bootstrap
{
    public class ServerBootstrap : MonoBehaviour
    {
        private void Start()
        {
#if UNITY_SERVER
            StartDedicatedServer();
#endif
        }

        private void StartDedicatedServer()
        {
            if (NetworkManager.Singleton == null)
            {
                Debug.LogError(
                    "[SERVER] NetworkManager.Singleton was not found."
                );

                return;
            }

            bool started = NetworkManager.Singleton.StartServer();

            if (!started)
            {
                Debug.LogError(
                    "[SERVER] Failed to start dedicated server."
                );

                return;
            }

            Debug.Log(
                "[SERVER] Dedicated server started successfully."
            );
        }
    }
}