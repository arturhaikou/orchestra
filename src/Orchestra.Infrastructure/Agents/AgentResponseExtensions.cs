using Microsoft.Agents.AI;
using Microsoft.Extensions.AI;

namespace Orchestra.Infrastructure.Agents;

internal static class AgentResponseExtensions
{
    internal static string? GetFinalText(this AgentResponse response) =>
        response.Messages
            .LastOrDefault(m => m.Role == ChatRole.Assistant && !string.IsNullOrEmpty(m.Text))
            ?.Text;
}
