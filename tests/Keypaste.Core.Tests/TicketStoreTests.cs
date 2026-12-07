using Keypaste.Core.Ownership;
using Xunit;

namespace Keypaste.Core.Tests;

/// <summary>A ticket names one released value, for one session, inside its window, once or as often as the window allows.</summary>
[Trait("Level", "Unit")]
public sealed class TicketStoreTests
{
    private static readonly DateTimeOffset _now = new(2026, 12, 7, 9, 0, 0, TimeSpan.Zero);

    [Fact]
    public void A_one_time_ticket_is_spent_once()
    {
        var store = new TicketStore();
        var ticket = store.Mint("session-one", "Personal/github", "item-id", "password", "secret", "agent", _now, TicketValidity.OneTime);

        var (first, spent) = store.Redeem(ticket.Id, "session-one", _now);

        Assert.Equal(TicketOutcome.Granted, first);
        Assert.Equal("secret", spent?.Value);
        Assert.Equal("Personal/github", spent?.Entry);
        Assert.Equal("password", spent?.Field);

        var (second, again) = store.Redeem(ticket.Id, "session-one", _now);

        Assert.Equal(TicketOutcome.Unknown, second);
        Assert.Null(again);
    }

    [Fact]
    public void A_one_time_ticket_has_no_time_limit_before_it_is_used()
    {
        var store = new TicketStore();
        var ticket = store.Mint("session-one", "Personal/github", null, "password", "secret", "agent", _now, TicketValidity.OneTime);

        var (outcome, spent) = store.Redeem(ticket.Id, "session-one", _now.AddDays(30));

        Assert.Equal(TicketOutcome.Granted, outcome);
        Assert.Equal("secret", spent?.Value);
    }

    [Fact]
    public void A_timed_ticket_can_be_redeemed_more_than_once_inside_its_window()
    {
        var store = new TicketStore();
        var ticket = store.Mint("session-one", "Personal/github", null, "password", "secret", "agent", _now, TicketValidity.FiveMinutes);

        var (first, _) = store.Redeem(ticket.Id, "session-one", _now.AddMinutes(1));
        var (second, again) = store.Redeem(ticket.Id, "session-one", _now.AddMinutes(4));

        Assert.Equal(TicketOutcome.Granted, first);
        Assert.Equal(TicketOutcome.Granted, second);
        Assert.Equal("secret", again?.Value);
    }

    [Fact]
    public void An_expired_ticket_is_refused()
    {
        var store = new TicketStore();
        var ticket = store.Mint("session-one", "Personal/github", null, "password", "secret", "agent", _now, TicketValidity.FiveMinutes);

        var (outcome, spent) = store.Redeem(ticket.Id, "session-one", _now.AddMinutes(6));

        Assert.Equal(TicketOutcome.Expired, outcome);
        Assert.Null(spent);
    }

    [Fact]
    public void A_ticket_is_bound_to_the_session_that_issued_it()
    {
        var store = new TicketStore();
        var ticket = store.Mint("session-one", "Personal/github", null, "password", "secret", "agent", _now, TicketValidity.ThirtyMinutes);

        var (outcome, spent) = store.Redeem(ticket.Id, "session-two", _now);

        Assert.Equal(TicketOutcome.WrongSession, outcome);
        Assert.Null(spent);
    }

    [Fact]
    public void An_unknown_ticket_is_refused()
    {
        var store = new TicketStore();

        var (outcome, spent) = store.Redeem("kp_t_missing", "session-one", _now);

        Assert.Equal(TicketOutcome.Unknown, outcome);
        Assert.Null(spent);
    }

    [Fact]
    public void Issuing_a_ticket_drops_the_ones_whose_window_closed()
    {
        var store = new TicketStore();
        var old = store.Mint("session-one", "Personal/github", null, "password", "one", "agent", _now, TicketValidity.FiveMinutes);

        store.Mint("session-one", "Personal/github", null, "password", "two", "agent", _now.AddMinutes(6), TicketValidity.ThirtyMinutes);

        var (outcome, _) = store.Redeem(old.Id, "session-one", _now.AddMinutes(6));
        Assert.Equal(TicketOutcome.Unknown, outcome);
    }

    [Fact]
    public void Clearing_the_store_drops_every_ticket()
    {
        var store = new TicketStore();
        var ticket = store.Mint("session-one", "Personal/github", null, "password", "secret", "agent", _now, TicketValidity.ThirtyMinutes);

        store.Clear();

        var (outcome, spent) = store.Redeem(ticket.Id, "session-one", _now);
        Assert.Equal(TicketOutcome.Unknown, outcome);
        Assert.Null(spent);
    }

    [Fact]
    public void A_ticket_describes_itself_without_its_value()
    {
        var store = new TicketStore();
        var ticket = store.Mint("session-one", "Personal/github", null, "password", "secret", "agent", _now, TicketValidity.ThirtyMinutes);

        Assert.DoesNotContain("secret", ticket.ToString());
    }
}
