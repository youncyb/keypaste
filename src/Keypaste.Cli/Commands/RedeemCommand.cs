using System.CommandLine;
using Keypaste.Core;
using Keypaste.Core.Audit;
using Keypaste.Core.Ipc;
using Keypaste.Infrastructure;

namespace Keypaste.Cli.Commands;

/// <summary><c>keypaste redeem &lt;ticket&gt;</c>: collects the value a credential ticket names, once.</summary>
/// <remarks>
/// The ticket is issued by <c>request_credential</c> in place of the value, so the value never crosses the pipe to the
/// process an agent controls. This verb attaches to the same owner, spends the ticket, and writes the value to standard
/// output so a script can capture it. It opens no vault and asks for no master password.
/// </remarks>
internal static class RedeemCommand
{
    private static readonly TimeSpan _answerBound = TimeSpan.FromSeconds(15);
    private static readonly Argument<string> _ticket = Syntax.Operand("ticket", "the ticket a credential request returned");

    internal static CliVerb Command { get; } = new(
        "redeem",
        "collect the value a credential ticket names, once\n\n"
            + "a credential request returns a ticket instead of a value. this spends it and prints the value to standard output, "
            + "so the process that needs it can read it without the value passing through an agent's conversation. the ticket is "
            + "spent on first use and expires on its own.",
        Execute)
    {
        _ticket, CliOptions.Vault, CliOptions.Approver,
    };

    private static int Execute(ParseResult line, CliContext context)
    {
        ArgumentNullException.ThrowIfNull(line);
        ArgumentNullException.ThrowIfNull(context);

        if (!VaultLocator.TryResolve(line, context.Environment, out var vault, out var locateError))
        {
            context.Stderr.WriteLine($"keypaste redeem: {locateError}");
            return CliApp.ExitUsageError;
        }

        if (!SessionPipe.TryResolve(line, vault, context, out var pipe, out var pipeError))
        {
            context.Stderr.WriteLine($"keypaste redeem: {pipeError}");
            return CliApp.ExitUsageError;
        }

        return RedeemAsync(vault, pipe, line.GetValue(_ticket)!, context).GetAwaiter().GetResult();
    }

    private static async Task<int> RedeemAsync(string vault, string pipe, string ticket, CliContext context)
    {
        using var bound = new CancellationTokenSource(_answerBound);
        await using var attachment = await SessionPipe.AttachAsync(pipe, vault, bound.Token);

        if (attachment is not { Client: { } client, Session: { } session })
        {
            context.Stderr.WriteLine(attachment.Refusal is { } refusal
                ? $"keypaste redeem: {Shown(refusal)}"
                : $"keypaste redeem: nothing holds {vault} unlocked; unlock it in the keypaste app or start `keypaste approve`");
            return CliApp.ExitInternalError;
        }

        var reply = await client.RedeemAsync(
            new RedeemRequest { Ticket = ticket, Vault = vault, Session = session },
            bound.Token);

        if (reply is not { Decision: AuditDecision.Granted, Value: { } value })
        {
            context.Stderr.WriteLine(reply is null
                ? "keypaste redeem: the keypaste process holding the vault did not answer; it may be older than this keypaste"
                : $"keypaste redeem: {Shown(reply.Reason)}");
            return CliApp.ExitInternalError;
        }

        context.Stdout.WriteLine(value);
        return CliApp.ExitSuccess;
    }

    /// <summary>Another process's words, made safe for this terminal.</summary>
    private static string Shown(string text) => EntryNameSanitizer.SanitizeProse(text, 512).Text;
}
