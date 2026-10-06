using Unity.Netcode;
using UnityEngine;

namespace TrollArena.Shared.Player
{
    public class NetworkPlayerStamina : NetworkBehaviour
    {
        private double maxStamina = 100f;
        private double staminaDrainRate = 20f;
        private double staminaRecoveryRate = 15f;
        private double exhaustionThreshold = 10f;

        public bool CanSprint => currentStamina.Value > 0 && availableStamina.Value > 0 && !isExhausted.Value;
        public bool HasStamina => currentStamina.Value > 0;

        [SerializeField] public NetworkVariable<double> currentStamina =
            new(
                100f,
                NetworkVariableReadPermission.Everyone,
                NetworkVariableWritePermission.Server
            );
        [SerializeField] public NetworkVariable<double> availableStamina =
            new(
                100f,
                NetworkVariableReadPermission.Everyone,
                NetworkVariableWritePermission.Server
            );
        [SerializeField] public NetworkVariable<bool> isExhausted =
            new(
                false,
                NetworkVariableReadPermission.Everyone,
                NetworkVariableWritePermission.Server
            );
        public override void OnNetworkSpawn()
        {
            base.OnNetworkSpawn();
            if (IsServer)
            {
                currentStamina.Value = maxStamina;
                availableStamina.Value = maxStamina;
                isExhausted.Value = false;
            }
        }

        public override void OnNetworkDespawn()
        {
            base.OnNetworkDespawn();
        }

        public void ServerUpdateCarryWeight(int totalWeight)
        {
            if (!IsServer) return;
            if(totalWeight >= 100)
            {
                availableStamina.Value = 0;
                currentStamina.Value = 0;
                isExhausted.Value = true;
                return;
            }
            double weightFactor = 1.0 - (totalWeight / maxStamina);
            weightFactor = Mathf.Clamp((float)weightFactor, 0.0f, 1.0f);
            availableStamina.Value = maxStamina * weightFactor;
            if(currentStamina.Value > availableStamina.Value)
            {
                currentStamina.Value = availableStamina.Value;
            }
        }

        public void ServerConsume(double deltaTime)
        {
            if(!IsServer) return;
            if(deltaTime <= 0) return;
            if (currentStamina.Value <= 0) return;
            if(isExhausted.Value) return;
            currentStamina.Value -= staminaDrainRate * deltaTime;
            if (currentStamina.Value <= 0)
            {
                currentStamina.Value = 0;
                isExhausted.Value = true;
            }
        }

        public void ServerRecover(double deltaTime)
        {
            if(!IsServer) return;
            if (deltaTime <= 0) return;
            if (currentStamina.Value >= availableStamina.Value) return;
            currentStamina.Value += staminaRecoveryRate * deltaTime;
            if (currentStamina.Value > availableStamina.Value)
            {
                currentStamina.Value = availableStamina.Value;
            }
            if (currentStamina.Value >= Mathf.Min((float) availableStamina.Value, (float)exhaustionThreshold))
            {
                isExhausted.Value = false;
            }
        }

    }
}
