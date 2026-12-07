using Keypaste.Core.Audit;
using Keypaste.Core.Ipc;
using Xunit;

namespace Keypaste.Core.Tests;

/// <summary>The <c>ticket-redeem</c> kind on the owner's pipe, and the ticket a credential reply may carry instead of a value.</summary>
[Trait("Level", "Unit")]
public sealed class ApproverTicketProtocolTests
{
    [Fact]
    public void A_redeem_request_round_trips()
    {
        var sent = new RedeemRequest
        {
            Ticket = "kp_t_abc",
            Vault = "/vaults/acme.kdbx",
            Session = "session-one",
        };

        var frame = ApproverProtocol.Encode(sent);

        Assert.Equal(ApproverMessageKind.TicketRedeem, ApproverProtocol.KindOf(frame));
        Assert.True(ApproverProtocol.TryDecode(frame, out RedeemRequest? received));
        Assert.Equal(sent.Ticket, received.Ticket);
        Assert.Equal(sent.Vault, received.Vault);
        Assert.Equal(sent.Session, received.Session);
    }

    [Fact]
    public void A_credential_reply_with_a_ticket_round_trips()
    {
        var sent = new CredentialReply
        {
            Decision = AuditDecision.Granted,
            Method = AuditMethod.Token,
            Reason = "the ticket was issued",
            Ticket = "kp_t_abc",
            TicketSeconds = 300,
            Session = "session-one",
            Recorded = true,
        };

        var frame = ApproverProtocol.Encode(sent);

        Assert.True(ApproverProtocol.TryDecode(frame, out CredentialReply? received));
        Assert.Equal(sent.Ticket, received.Ticket);
        Assert.Equal(sent.TicketSeconds, received.TicketSeconds);
        Assert.Null(received.Value);
    }

    [Fact]
    public void A_ticket_never_appears_in_a_reply_description()
    {
        var reply = new CredentialReply
        {
            Decision = AuditDecision.Granted,
            Method = AuditMethod.Token,
            Reason = "the ticket was redeemed",
            Ticket = "kp_t_abc",
            TicketSeconds = 300,
        };

        Assert.DoesNotContain("kp_t_abc", reply.ToString());
        Assert.Contains("redacted", reply.ToString(), StringComparison.Ordinal);
    }
}
