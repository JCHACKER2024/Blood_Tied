using System;
using Unity.Netcode;
using UnityEngine;

public class InterrogationNetworkSync : NetworkBehaviour
{
    public static InterrogationNetworkSync Instance { get; private set; }

    public static bool IsOnline =>
        GameSession.Mode != GameMode.Solo && Instance != null && Instance.IsSpawned;

    public bool PartnerFinished { get; private set; }
    public int PartnerAxelScore { get; private set; }
    public int PartnerMikeScore { get; private set; }
    public bool PartnerGuiltyByStrikes { get; private set; }

    public event Action PartnerDone;
    public event Action PartnerLeft;

    public override void OnNetworkSpawn()
    {
        base.OnNetworkSpawn();
        Instance = this;
        PartnerFinished = false;
        PartnerAxelScore = 0;
        PartnerMikeScore = 0;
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

    public static void NotifyFinished(int axelScore, int mikeScore, bool guiltyByStrikes)
    {
        if (!IsOnline) return;
        Instance.FinishedRpc(axelScore, mikeScore, guiltyByStrikes);
    }

    [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
    private void FinishedRpc(int axelScore, int mikeScore, bool guiltyByStrikes, RpcParams rpcParams = default)
    {
        FinishedClientsRpc(axelScore, mikeScore, guiltyByStrikes, rpcParams.Receive.SenderClientId);
    }

    [Rpc(SendTo.ClientsAndHost)]
    private void FinishedClientsRpc(int axelScore, int mikeScore, bool guiltyByStrikes, ulong senderId)
    {
        if (NetworkManager.Singleton != null && senderId == NetworkManager.Singleton.LocalClientId) return;

        PartnerAxelScore = axelScore;
        PartnerMikeScore = mikeScore;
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
        Instance.ShowEndingRpc();
    }

    [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
    private void ShowEndingRpc()
    {
        ShowEndingClientsRpc();
    }

    [Rpc(SendTo.ClientsAndHost)]
    private void ShowEndingClientsRpc()
    {
        InterrogationManager manager = FindAnyObjectByType<InterrogationManager>();
        if (manager != null)
            manager.TriggerEndingFromNetwork();
    }
}