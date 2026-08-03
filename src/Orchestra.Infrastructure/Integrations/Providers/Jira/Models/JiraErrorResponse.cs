using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace Orchestra.Infrastructure.Integrations.Providers.Jira.Models
{
    public class JiraErrorResponse
    {
        [JsonPropertyName("errorMessages")]
        public List<string> ErrorMessages { get; set; } = new();

        [JsonPropertyName("errors")]
        public Dictionary<string, string> Errors { get; set; } = new();
    }
}
