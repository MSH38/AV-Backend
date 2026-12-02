using AVSystem.Core.AvOperator;

namespace AVSystem.Infrastructure.AvOperator;

// Deliberately not a fake backend. No credentials, network operations, writes or fixtures.
public sealed class UnavailableAvOperatorServices : IAvOperatorWorkspaceSource, IAvOperatorTransferService
{
    public bool IsAvailable => false;
    public Task<OperatorWorkspaceSnapshot> ReadAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult(OperatorWorkspaceSnapshot.Unavailable(
            "Service unavailable: company identity, authorized assignments, talk data and Cloud/LAN adapters are not connected. No operational data is loaded."));
    }
    public Task<TransferStartResult> StartAsync(TransferRequest request, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult(new TransferStartResult(false,
            "Transfer not started. Authenticated Cloud/LAN contracts and durable audit/reconciliation services are required."));
    }
}
