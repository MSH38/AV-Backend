namespace AVSystem.Core.AvOperator;

public static class OperatorRules
{
    public static bool IsAuthorized(OperatorContext? context, string eventId, string hallId, OperatorCapability capability)
    {
        if (context is null || string.IsNullOrWhiteSpace(context.OperatorId) ||
            string.IsNullOrWhiteSpace(context.SourceDeviceId) || string.IsNullOrWhiteSpace(eventId) ||
            string.IsNullOrWhiteSpace(hallId)) return false;

        return context.Grants.Any(g => g.OperatorId == context.OperatorId &&
            g.SourceDeviceId == context.SourceDeviceId && g.EventId == eventId && g.HallId == hallId &&
            g.Capabilities.Contains(capability));
    }

    public static bool CanInitiateTransfer(OperatorContext? context, TalkPresentation talk,
        string targetEventId, string targetHallId, string targetDeviceId) =>
        !string.IsNullOrWhiteSpace(talk.Identity.TalkId) && !string.IsNullOrWhiteSpace(targetDeviceId) &&
        targetEventId == talk.Identity.EventId && targetHallId == talk.HallId &&
        targetDeviceId == talk.TargetDeviceId &&
        IsAuthorized(context, talk.Identity.EventId, talk.HallId, OperatorCapability.ViewAssignedWork) &&
        IsAuthorized(context, talk.Identity.EventId, talk.HallId, OperatorCapability.InitiateTransfer);

    public static IReadOnlyList<TalkPresentation> Filter(
        IEnumerable<TalkPresentation> talks, OperatorContext? context, string? search = null,
        string? eventId = null, string? dayId = null, IReadOnlySet<string>? hallIds = null,
        PresentationFilter filter = PresentationFilter.All)
    {
        var query = search?.Trim();
        return talks.Where(t => IsAuthorized(context, t.Identity.EventId, t.HallId, OperatorCapability.ViewAssignedWork))
            .Where(t => eventId is null || t.Identity.EventId == eventId)
            .Where(t => dayId is null || t.DayId == dayId)
            .Where(t => hallIds is null || hallIds.Contains(t.HallId))
            .Where(t => string.IsNullOrEmpty(query) || t.SpeakerName.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                t.Title.Contains(query, StringComparison.OrdinalIgnoreCase))
            .Where(t => filter switch
            {
                PresentationFilter.Missing => t.Upload == UploadAvailability.Missing,
                PresentationFilter.UploadedNotVerified => t.Upload == UploadAvailability.Accepted && !t.HasVerifiedSelectedFile,
                PresentationFilter.VerifiedFiles => t.HasVerifiedSelectedFile,
                PresentationFilter.Failures => t.HasFailure,
                _ => true
            }).ToArray();
    }
}
