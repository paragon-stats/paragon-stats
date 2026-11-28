using ParagonStats.Core.Parsing;

namespace ParagonStats.Core.Stats;

/// <summary>
/// The per-session count of collected lines (#128). It keeps the count and
/// never the text: the report reads only the count, and a line held in memory
/// that nothing reads is exposure with no purpose (#335).
/// </summary>
public sealed class MessageLog
{
    public long TotalCaptured { get; private set; }

    public void Add(string payload)
    {
        ArgumentNullException.ThrowIfNull(payload);

        // Defense in depth: the reader and the parser both refuse
        // communication lines, so nothing should arrive here - but the count
        // must never include one, so it refuses too rather than trusting the
        // gates upstream.
        if (CollectionPolicy.RefusesPayload(payload))
        {
            return;
        }

        AddAdmitted();
    }

    /// <summary>Counts a line whose payload the policy already admitted, for a caller that no longer holds it.</summary>
    internal void AddAdmitted() => TotalCaptured++;
}
