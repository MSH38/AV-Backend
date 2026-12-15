using System.Diagnostics.Tracing;

namespace AVSystem.Infrastructure.Obs;

/// <summary>Bounded numeric diagnostics only; never captures credentials or protocol payloads.</summary>
[EventSource(Name = "AVSystem.Obs")]
internal sealed class ObsDiagnostics : EventSource
{
    public static readonly ObsDiagnostics Log = new();
    internal long Requests, Events, Reconciliations, Sessions, Pending;
    private readonly PollingCounter[] counters;
    private ObsDiagnostics()
    {
        counters = [new("requests-total", this, () => Interlocked.Read(ref Requests)) { DisplayName = "Read requests total" },
            new("events-total", this, () => Interlocked.Read(ref Events)) { DisplayName = "Received events total" },
            new("reconciliations-total", this, () => Interlocked.Read(ref Reconciliations)) { DisplayName = "Inventory reconciliations total" },
            new("active-sessions", this, () => Interlocked.Read(ref Sessions)) { DisplayName = "Active sessions" },
            new("pending-requests", this, () => Interlocked.Read(ref Pending)) { DisplayName = "Pending read requests" }];
    }
    protected override void Dispose(bool disposing)
    {
        if (disposing) foreach (var counter in counters) counter.Dispose();
        base.Dispose(disposing);
    }
}
