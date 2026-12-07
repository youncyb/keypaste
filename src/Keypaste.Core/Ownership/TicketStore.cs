namespace Keypaste.Core.Ownership;

/// <summary>What became of an attempt to redeem a ticket.</summary>
internal enum TicketOutcome
{
    /// <summary>The ticket was live, belonged to this session, and was handed over.</summary>
    Granted = 0,

    /// <summary>No ticket by that name is held.</summary>
    Unknown = 1,

    /// <summary>The ticket's window has passed.</summary>
    Expired = 2,

    /// <summary>The ticket was issued under a session that is no longer the live one.</summary>
    WrongSession = 3,
}

/// <summary>How long a ticket may be redeemed, and whether more than one redemption is allowed.</summary>
/// <remarks>
/// The numeric value is the window in minutes; zero means the ticket is spent on its first redemption.
/// A timed ticket is reusable for its whole window. Every ticket ends with the session that issued it,
/// so nothing here survives a lock.
/// </remarks>
public enum TicketValidity
{
    /// <summary>One redemption, then spent; it lasts until used or the vault locks.</summary>
    OneTime = 0,

    /// <summary>Five minutes, redeemable as often as needed inside the window.</summary>
    FiveMinutes = 5,

    /// <summary>Thirty minutes, redeemable as often as needed inside the window.</summary>
    ThirtyMinutes = 30,

    /// <summary>One hour, redeemable as often as needed inside the window.</summary>
    OneHour = 60,
}

/// <summary>How a ticket's window is read and how a stored number is brought back to one of the choices.</summary>
public static class TicketValidityRules
{
    /// <summary>The default: thirty minutes, reusable.</summary>
    public const TicketValidity Default = TicketValidity.ThirtyMinutes;

    /// <summary>Whether a ticket of this validity may be redeemed more than once.</summary>
    /// <param name="validity">The validity.</param>
    /// <returns><see langword="false"/> only for <see cref="TicketValidity.OneTime"/>.</returns>
    public static bool IsReusable(this TicketValidity validity) => validity != TicketValidity.OneTime;

    /// <summary>How long a ticket of this validity lives; one-time tickets have no time limit.</summary>
    /// <param name="validity">The validity.</param>
    /// <returns>The window, or <see cref="Timeout.InfiniteTimeSpan"/> for a one-time ticket.</returns>
    public static TimeSpan Lifetime(this TicketValidity validity) =>
        validity == TicketValidity.OneTime ? Timeout.InfiniteTimeSpan : TimeSpan.FromMinutes((int)validity);

    /// <summary>Brings a stored number of minutes back to one of the four choices, never rejecting it.</summary>
    /// <param name="minutes">The stored value; zero or less means one-time.</param>
    /// <returns>The closest choice at or above the stored value, or one hour above thirty.</returns>
    public static TicketValidity Clamp(int minutes) => minutes switch
    {
        <= 0 => TicketValidity.OneTime,
        <= 5 => TicketValidity.FiveMinutes,
        <= 30 => TicketValidity.ThirtyMinutes,
        _ => TicketValidity.OneHour,
    };
}

/// <summary>One released value an agent may collect by name inside its window, once or as often as the window allows.</summary>
/// <remarks>The value is held here rather than sent to the bridge, which is the whole point of a ticket.</remarks>
internal sealed record Ticket(
    string Id,
    string Session,
    string Entry,
    string? Item,
    string Field,
    string Value,
    string Client,
    bool Reusable,
    DateTimeOffset ExpiresAt)
{
    /// <summary>A description with the value left out.</summary>
    public override string ToString() =>
        $"Ticket {{ Id = {Id}, Entry = {Entry}, Field = {Field}, Value = <redacted> }}";
}

/// <summary>The tickets one owner has issued, held in memory for one session's lifetime.</summary>
/// <remarks>
/// <para><b>Nothing here touches the vault.</b> A ticket names a value the owner already released; the store keeps it until its
/// window closes, the session ends, or a one-time ticket is spent.</para>
/// <para><b>Expiry is checked under the same lock as use</b>, so two redeemers cannot race one window, and a ticket that expires
/// between the check and the removal is refused rather than handed out.</para>
/// </remarks>
internal sealed class TicketStore
{
    private readonly Dictionary<string, Ticket> _tickets = new(StringComparer.Ordinal);
    private readonly Lock _gate = new();

    /// <summary>How long a ticket lives unless the host names another window.</summary>
    internal static readonly TicketValidity DefaultValidity = TicketValidityRules.Default;

    /// <summary>Issues a ticket for one released value.</summary>
    internal Ticket Mint(
        string session,
        string entry,
        string? item,
        string field,
        string value,
        string client,
        DateTimeOffset now,
        TicketValidity validity)
    {
        ArgumentException.ThrowIfNullOrEmpty(session);
        ArgumentException.ThrowIfNullOrEmpty(field);
        ArgumentNullException.ThrowIfNull(value);

        var reusable = validity.IsReusable();
        var ticket = new Ticket(
            "kp_t_" + Base64Url(RandomNumberGenerator.GetBytes(32)),
            session,
            entry,
            item,
            field,
            value,
            client,
            reusable,
            reusable ? now + validity.Lifetime() : DateTimeOffset.MaxValue);

        lock (_gate)
        {
            Prune(now);
            _tickets[ticket.Id] = ticket;
        }

        return ticket;
    }

    /// <summary>Hands a ticket over, or says why it could not be handed over.</summary>
    internal (TicketOutcome Outcome, Ticket? Ticket) Redeem(string id, string session, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(id);

        lock (_gate)
        {
            if (!_tickets.TryGetValue(id, out var ticket))
            {
                return (TicketOutcome.Unknown, null);
            }

            if (!string.Equals(ticket.Session, session, StringComparison.Ordinal))
            {
                return (TicketOutcome.WrongSession, null);
            }

            if (ticket.ExpiresAt <= now)
            {
                _tickets.Remove(id);
                return (TicketOutcome.Expired, null);
            }

            // A one-time ticket is removed under the lock that proved it live, so a replay finds nothing.
            // A timed ticket stays until its window closes, which is what makes it reusable.
            if (!ticket.Reusable)
            {
                _tickets.Remove(id);
            }

            return (TicketOutcome.Granted, ticket);
        }
    }

    /// <summary>Drops every ticket, as the end of a session must.</summary>
    internal void Clear()
    {
        lock (_gate)
        {
            _tickets.Clear();
        }
    }

    /// <summary>Drops every ticket whose window has closed; called with the lock held.</summary>
    private void Prune(DateTimeOffset now)
    {
        foreach (var id in _tickets.Where(pair => pair.Value.ExpiresAt <= now).Select(pair => pair.Key).ToList())
        {
            _tickets.Remove(id);
        }
    }

    private static string Base64Url(byte[] bytes) =>
        Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
}
