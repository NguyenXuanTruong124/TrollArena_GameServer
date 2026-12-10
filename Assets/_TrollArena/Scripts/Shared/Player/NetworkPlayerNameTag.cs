using TMPro;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

namespace TrollArena.Shared.Player
{
    public class NetworkPlayerNameTag : NetworkBehaviour
    {
        [Header("UI")]
        [SerializeField] private TMP_Text nameText;
        [SerializeField] private Transform nameTagCanvas;

        private NetworkPlayerState playerState;
        private Camera mainCamera;

        private void Awake()
        {
            playerState = GetComponent<NetworkPlayerState>();
        }

        public override void OnNetworkSpawn()
        {
            if (playerState == null)
            {
                Debug.LogError("[NAMETAG] NetworkPlayerState missing.");
                return;
            }

            playerState.PlayerId.OnValueChanged += OnPlayerIdChanged;

            UpdateName(playerState.PlayerId.Value);
        }

        public override void OnNetworkDespawn()
        {
            if (playerState != null)
            {
                playerState.PlayerId.OnValueChanged -= OnPlayerIdChanged;
            }
        }

        private void OnPlayerIdChanged(
            FixedString64Bytes previous,
            FixedString64Bytes current)
        {
            UpdateName(current);
        }

        private void UpdateName(FixedString64Bytes playerId)
        {
            if (nameText == null)
                return;

            nameText.text = playerId.ToString();
        }

        private void LateUpdate()
        {
            if (!IsClient || nameTagCanvas == null)
                return;

            if (mainCamera == null)
                mainCamera = Camera.main;

            if (mainCamera != null)
            {
                nameTagCanvas.rotation = mainCamera.transform.rotation;
            }
        }
    }
}