using System.Text.Json;
using ModelContextProtocol.Protocol;
using Xunit;

namespace Keypaste.Mcp.Tests;

/// <summary>The value a ticket names, spent the way `keypaste redeem` spends it.</summary>
internal static class TicketAssertions
{
    /// <summary>Spends the ticket in a result and returns the value it named.</summary>
    /// <param name="harness">The harness whose fake approver holds the value.</param>
    /// <param name="result">The tool result carrying the ticket.</param>
    /// <returns>The value the ticket named.</returns>
    internal static string Redeem(McpHarness harness, CallToolResult result)
    {
        var content = Assert.IsType<JsonElement>(result.StructuredContent);
        var ticket = content.GetProperty("ticket").GetString();

        Assert.False(string.IsNullOrEmpty(ticket), "the result carried no ticket");
        return harness.Approver.Redeem(ticket!) ?? throw new Xunit.Sdk.XunitException("the approver held no value for the ticket");
    }
}
