using Unity.Netcode;
using UnityEngine;

namespace TrollArena.Shared.Combat
{
    public enum CombatSoundType
    {
        MagnetActivate,
        ThunderStrike,
        TrapPlace,
        BananaPlace,
        GlovePunch,
        BananaSlip,
        PlayerFall,
        SpeedUpPickup
    }

    public class NetworkCombatAudio : NetworkBehaviour
    {
        public override void OnNetworkSpawn()
        {
            base.OnNetworkSpawn();
            Debug.Log(
        $"[AUDIO SPAWN] IsServer={IsServer} | " +
        $"IsClient={IsClient} | " +
        $"NetworkObjectId={NetworkObjectId}"
    );
        }
        public void ServerPlaySound(
            CombatSoundType sound,
            Vector3 position)
        {
            Debug.Log(
        $"[AUDIO SEND] Sound={sound} | " +
        $"IsServer={IsServer} | " +
        $"IsSpawned={IsSpawned}"
    );
            if (!IsServer || !IsSpawned) return;

            PlaySoundRpc(sound, position);
        }

        [Rpc(SendTo.ClientsAndHost, InvokePermission = RpcInvokePermission.Server)]
        private void PlaySoundRpc(
            CombatSoundType sound,
            Vector3 position)
        {
            switch (sound)
            {
                case CombatSoundType.MagnetActivate:
                    CombatAudioEvents.RaiseMagnetActivate(position);
                    break;

                case CombatSoundType.ThunderStrike:
                    CombatAudioEvents.RaiseThunderStrike(position);
                    break;

                case CombatSoundType.TrapPlace:
                    CombatAudioEvents.RaiseTrapPlace(position);
                    break;

                case CombatSoundType.BananaPlace:
                    CombatAudioEvents.RaiseBananaPlace(position);
                    break;

                case CombatSoundType.GlovePunch:
                    CombatAudioEvents.RaiseGlovePunch(position);
                    break;

                case CombatSoundType.BananaSlip:
                    CombatAudioEvents.RaiseBananaSlip(position);
                    break;

                case CombatSoundType.PlayerFall:
                    CombatAudioEvents.RaisePlayerFall(position);
                    break;
                case CombatSoundType.SpeedUpPickup:
                    Debug.Log("[SPEED AUDIO] Client received RPC");
                    CombatAudioEvents.RaiseSpeedUpPickup(position);
                    break;
            }
        }
    }
}