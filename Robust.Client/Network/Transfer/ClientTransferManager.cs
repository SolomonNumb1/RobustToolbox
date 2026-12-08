using System;
using System.IO;
using System.Threading.Tasks;
using Robust.Shared;
using Robust.Shared.Asynchronous;
using Robust.Shared.Configuration;
using Robust.Shared.Log;
using Robust.Shared.Network;
using Robust.Shared.Network.Messages.Transfer;
using Robust.Shared.Network.Transfer;

namespace Robust.Client.Network.Transfer;

internal sealed class ClientTransferManager : BaseTransferManager, ITransferManager
{
    private readonly IClientNetManager _netManager;
    private readonly IConfigurationManager _cfg;
    private readonly ITaskManager _taskManager;
    private BaseTransferImpl? _transferImpl;
    private volatile bool _clientInitDone;
    private bool _clientHandshakeDispatched;

    public event Action? ClientHandshakeComplete;

    internal ClientTransferManager(
        IClientNetManager netManager,
        ILogManager logManager,
        ITaskManager taskManager,
        IConfigurationManager cfg)
        : base(logManager, NetMessageAccept.Client, taskManager)
    {
        _netManager = netManager;
        _taskManager = taskManager;
        _cfg = cfg;
    }

    public Stream StartTransfer(INetChannel channel, TransferStartInfo startInfo)
    {
        if (_transferImpl == null)
            throw new InvalidOperationException("Not connected yet!");

        if (channel != _netManager.ServerChannel)
            throw new InvalidOperationException("Invalid channel!");

        return _transferImpl.StartTransfer(startInfo);
    }

    public void Initialize()
    {
        _netManager.RegisterNetMessage<MsgTransferInit>(RxTransferInit, NetMessageAccept.Client | NetMessageAccept.Handshake);
        _netManager.RegisterNetMessage<MsgTransferAckInit>();
        _netManager.RegisterNetMessage<MsgTransferData>(RxTransferData, NetMessageAccept.Client | NetMessageAccept.Handshake);
        _netManager.Disconnect += OnNetDisconnect;
    }

    public bool IsClientHandshakePending => _transferImpl is ClientTransferImplWebSocket && !_clientHandshakeDispatched;

    public bool PollClientHandshakeComplete()
    {
        if (!_clientInitDone || _clientHandshakeDispatched)
            return false;

        TryDispatchClientHandshakeComplete();
        return true;
    }

    private void OnNetDisconnect(object? sender, NetDisconnectedArgs e)
    {
        _clientInitDone = false;
        _clientHandshakeDispatched = false;
        _transferImpl?.Dispose();
        _transferImpl = null;
    }

    private async void RxTransferInit(MsgTransferInit message)
    {
        BaseTransferImpl impl;
        if (message.HttpInfo is { } httpInfo)
        {
            impl = new ClientTransferImplWebSocket(
                httpInfo,
                Sawmill,
                this,
                message.MsgChannel,
                _cfg.GetCVar(CVars.TransferArtificialDelay));
        }
        else
        {
            impl = new TransferImplLidgren(Sawmill, message.MsgChannel, this, _netManager);
        }

        _clientInitDone = false;
        _clientHandshakeDispatched = false;
        _transferImpl = impl;

        try
        {
            var initTask = _transferImpl.ClientInit(default);
            if (initTask.IsCompleted)
            {
                await initTask;
                _clientInitDone = true;
                TryDispatchClientHandshakeComplete();
                return;
            }

            await initTask.ConfigureAwait(false);
            _clientInitDone = true;
            _taskManager.RunOnMainThread(TryDispatchClientHandshakeComplete);
        }
        catch (Exception e)
        {
            Sawmill.Error($"Error initializing transfer channel: {e}");
            message.MsgChannel.Disconnect("Transfer initialization failed");
        }
    }

    private void TryDispatchClientHandshakeComplete()
    {
        if (!_clientInitDone || _clientHandshakeDispatched)
            return;

        _clientHandshakeDispatched = true;
        ClientHandshakeComplete?.Invoke();
    }

    private void RxTransferData(MsgTransferData message)
    {
        if (_transferImpl is not TransferImplLidgren lidgren)
        {
            message.MsgChannel.Disconnect("Not lidgren");
            return;
        }

        lidgren.ReceiveData(message);
    }

    public Task ServerHandshake(INetChannel channel)
    {
        throw new NotSupportedException();
    }
}
