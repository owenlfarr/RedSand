using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using UnityEngine;

namespace Networking
{
    // Apply before transport startup on hosts and clients, including direct scene tests.
    public static class NetworkLoadingSettings
    {
        public const int SceneTimeoutSeconds = 300;
        public const int TransportTimeoutMilliseconds = 120000;
        public const int TransitionTimeoutSeconds = 60;

        public static void Apply(NetworkManager manager)
        {
            if (manager == null || manager.NetworkConfig == null || manager.IsListening) return;
            manager.NetworkConfig.LoadSceneTimeOut = Mathf.Max(manager.NetworkConfig.LoadSceneTimeOut, SceneTimeoutSeconds);
            manager.NetworkConfig.SpawnTimeout = Mathf.Max(manager.NetworkConfig.SpawnTimeout, 30f);
            var transport = manager.GetComponent<UnityTransport>();
            if (transport != null)
                transport.DisconnectTimeoutMS = Mathf.Max(transport.DisconnectTimeoutMS, TransportTimeoutMilliseconds);
        }
    }
}
