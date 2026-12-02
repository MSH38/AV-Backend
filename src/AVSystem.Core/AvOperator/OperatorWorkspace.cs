using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace AVSystem.Core.AvOperator;

// Presentation-independent application read model: no WPF, EF or networking dependency.
public class OperatorWorkspace(IAvOperatorWorkspaceSource source) : INotifyPropertyChanged
{
    private OperatorWorkspaceSnapshot snapshot = OperatorWorkspaceSnapshot.Unavailable("Assignments and authenticated data have not been loaded.");
    private string search = "";
    private string? eventId, dayId;
    private IReadOnlySet<string>? halls;
    private PresentationFilter filter;
    private bool loading;

    public event PropertyChangedEventHandler? PropertyChanged;
    public bool IsAvailable => snapshot.IsAvailable && snapshot.Context is not null;
    public bool IsLoading => loading;
    public string StatusMessage => snapshot.Message;
    public IReadOnlyList<TalkPresentation> AssignedTalks => IsAvailable ? OperatorRules.Filter(snapshot.Talks, snapshot.Context) : [];
    public IReadOnlyList<TalkPresentation> VisibleTalks => IsAvailable ?
        OperatorRules.Filter(snapshot.Talks, snapshot.Context, search, eventId, dayId, halls, filter) : [];
    public IReadOnlyList<TransferHistoryEntry> History => IsAvailable ? snapshot.History.Where(h =>
        OperatorRules.IsAuthorized(snapshot.Context, h.Talk.EventId, h.HallId, OperatorCapability.ViewHistory)).ToArray() : [];
    public string Search { get => search; set { search = value ?? ""; Changed(); Changed(nameof(VisibleTalks)); } }
    public string? EventId { get => eventId; set { eventId = value; dayId = null; halls = null; Changed(); Changed(nameof(DayId)); Changed(nameof(VisibleTalks)); } }
    public string? DayId { get => dayId; set { dayId = value; Changed(); Changed(nameof(VisibleTalks)); } }
    public PresentationFilter Filter { get => filter; set { filter = value; Changed(); Changed(nameof(VisibleTalks)); } }
    public void SelectHalls(IEnumerable<string>? selected)
    {
        halls = selected is null ? null : new HashSet<string>(selected, StringComparer.Ordinal);
        Changed(nameof(VisibleTalks));
    }

    public async Task RefreshAsync(CancellationToken cancellationToken = default)
    {
        if (loading) return;
        loading = true; Changed(nameof(IsLoading));
        // Fail closed immediately: do not leave previous assignments visible while reauthorizing.
        snapshot = OperatorWorkspaceSnapshot.Unavailable("Loading authenticated assignments...");
        NotifySnapshot();
        try
        {
            var received = await source.ReadAsync(cancellationToken);
            snapshot = received.IsAvailable && received.Context is not null ? received with
            {
                Talks = received.Talks.ToArray(), History = received.History.ToArray()
            } : OperatorWorkspaceSnapshot.Unavailable(received.Message);
        }
        catch (OperationCanceledException) { snapshot = OperatorWorkspaceSnapshot.Unavailable("Loading cancelled; availability is unknown."); }
        catch (Exception) { snapshot = OperatorWorkspaceSnapshot.Unavailable("AV Operator data is unavailable. No readiness or transfer success can be inferred."); }
        finally { loading = false; NotifySnapshot(); Changed(nameof(IsLoading)); }
    }

    private void NotifySnapshot()
    {
        Changed(nameof(IsAvailable)); Changed(nameof(StatusMessage)); Changed(nameof(AssignedTalks));
        Changed(nameof(VisibleTalks)); Changed(nameof(History));
    }
    protected void Changed([CallerMemberName] string? name = null) => PropertyChanged?.Invoke(this, new(name));
}
