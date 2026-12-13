using System;
using Unity.Netcode;
using UnityEngine;

public class InterrogationNetworkSync : NetworkBehaviour
{
    public static InterrogationNetworkSync Instance { get; private set; }

    public static bool IsOnline =>
        GameSession.Mode != GameMode.Solo && Instance != null && Instance.IsSpawned;

    public bool PartnerFinished { get; private set; }
    public int PartnerAxelDelta { get; private set; }
    public int PartnerMikeDelta { get; private set; }
    public bool PartnerGuiltyByStrikes { get; private set; }

    public event Action PartnerDone;
    public event Action PartnerLeft;

    public override void OnNetworkSpawn()
    {
        base.OnNetworkSpawn();
        Instance = this;
        PartnerFinished = false;
        PartnerAxelDelta = 0;
        PartnerMikeDelta = 0;
        PartnerGuiltyByStrikes = false;

        if (NetworkManager.Singleton != null)
            NetworkManager.Singleton.OnClientDisconnectCallback += OnClientDisconnected;
    }

    public override void OnNetworkDespawn()
    {
        if (NetworkManager.Singleton != null)
            NetworkManager.Singleton.OnClientDisconnectCallback -= OnClientDisconnected;

        if (Instance == this) Instance = null;
        base.OnNetworkDespawn();
    }

    public static void NotifyFinished(int axelDelta, int mikeDelta, bool guiltyByStrikes)
    {
        if (!IsOnline) return;
        Instance.FinishedServerRpc(axelDelta, mikeDelta, guiltyByStrikes);
    }

    [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
    private void FinishedServerRpc(int axelDelta, int mikeDelta, bool guiltyByStrikes, RpcParams rpcParams = default)
    {
        FinishedClientRpc(axelDelta, mikeDelta, guiltyByStrikes, rpcParams.Receive.SenderClientId);
    }

    [ClientRpc]
    private void FinishedClientRpc(int axelDelta, int mikeDelta, bool guiltyByStrikes, ulong senderId)
    {
        if (senderId == NetworkManager.Singleton.LocalClientId) return;

        PartnerAxelDelta = axelDelta;
        PartnerMikeDelta = mikeDelta;
        PartnerGuiltyByStrikes = guiltyByStrikes;
        PartnerFinished = true;

        PartnerDone?.Invoke();
    }

    private void OnClientDisconnected(ulong clientId)
    {
        PartnerLeft?.Invoke();
    }

    public static void NotifyShowEnding()
    {
        if (!IsOnline) return;
        Instance.ShowEndingServerRpc();
    }

    [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
    private void ShowEndingServerRpc()
    {
        ShowEndingClientRpc();
    }

    [ClientRpc]
    private void ShowEndingClientRpc()
    {
        InterrogationManager manager = FindAnyObjectByType<InterrogationManager>();
        if (manager != null)
            manager.TriggerEndingFromNetwork();
    }
}