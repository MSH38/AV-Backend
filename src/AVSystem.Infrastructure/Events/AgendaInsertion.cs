using AVSystem.Core.Events;

namespace AVSystem.Infrastructure.Events;

public enum AgendaTiming { AvailableSlot, ShiftFollowing, Manual }
public enum AgendaPositionKind { Beginning, AfterTalk, End }
public sealed record AgendaPosition(AgendaPositionKind Kind, string? TalkId = null);
public sealed record AgendaInsertion(AgendaPosition Position, AgendaTiming Timing, bool Confirmed = false);

public static class AgendaInsertionPlanner
{
    public static AgendaSlot[] InSession(IEnumerable<AgendaSlot> slots, string sessionId) =>
        slots.Where(t => t.SessionId == sessionId).OrderBy(t => t.Start).ThenBy(t => t.TalkId, StringComparer.Ordinal).ToArray();

    private static int Index(AgendaSlot[] talks, AgendaPosition position) => position.Kind switch
    {
        AgendaPositionKind.Beginning => 0,
        AgendaPositionKind.End => talks.Length,
        AgendaPositionKind.AfterTalk when Array.FindIndex(talks, t => t.TalkId == position.TalkId) is var index && index >= 0 => index + 1,
        _ => throw new InvalidOperationException("Select an insertion position in this session.")
    };

    public static TimeOnly? Suggest(CatalogSession session, AgendaSlot[] talks, AgendaPosition position)
    {
        var index = Index(talks, position);
        return index == 0 ? session.Start : talks[index - 1].End;
    }

    public static IReadOnlyList<AgendaSlot> Plan(CatalogEvent catalog, IEnumerable<AgendaSlot> slots,
        AgendaSlot proposed, AgendaInsertion insertion, Func<AgendaSlot, bool> mayShift)
    {
        var session = catalog.Sessions.Single(s => s.Id == proposed.SessionId);
        var talks = InSession(slots, session.Id);
        if (insertion.Timing == AgendaTiming.Manual) return [proposed];
        var index = Index(talks, insertion.Position);
        var start = Suggest(session, talks, insertion.Position)
            ?? throw new InvalidOperationException("Session start is not configured. Set the time manually.");
        if (proposed.Start != start)
            throw new InvalidOperationException("The start time no longer matches the selected insertion position.");
        if (proposed.End <= start) throw new InvalidOperationException("Enter a positive duration.");
        if (insertion.Timing == AgendaTiming.AvailableSlot)
        {
            if (index < talks.Length && proposed.End > talks[index].Start)
                throw new InvalidOperationException("The talk does not fit in this gap. Choose another position, duration, or scheduling mode.");
            return [proposed];
        }

        var changes = new List<AgendaSlot> { proposed };
        var cursor = proposed.End;
        foreach (var talk in talks.Skip(index))
        {
            if (cursor <= talk.Start) break; // The next gap absorbs the remaining displacement.
            if (session.End is null)
                throw new InvalidOperationException("Talks cannot be shifted without a configured session end.");
            if (talk.TalkId == catalog.Talks.FirstOrDefault()?.Id || !mayShift(talk))
                throw new InvalidOperationException($"Cannot shift {talk.Title}: it is protected or outside the authorized scope.");
            var end = AddDuration(cursor, talk.End - talk.Start);
            if (end > session.End) throw new InvalidOperationException("The shifted talks would exceed the session end.");
            changes.Add(talk with { Start = cursor, End = end });
            cursor = end;
        }
        return changes;
    }

    public static TimeOnly AddDuration(TimeOnly start, TimeSpan duration)
    {
        var end = start.Add(duration, out var days);
        if (days != 0 || end <= start) throw new InvalidOperationException("The talk must end later on the same day.");
        return end;
    }
}
