using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;
using System.Web;
using Microsoft.Extensions.Logging;
using Orchestra.Infrastructure.Integrations.Providers.Jira.Models;

namespace Orchestra.Infrastructure.Integrations.Providers.Jira;

/// <summary>
/// Jira On-Premise API (v2) client implementation.
/// Handles API calls to self-hosted or data center Jira instances using REST API v2 endpoints.
/// </summary>
public class JiraOnPremiseApiClient : IJiraApiClient
{
    private readonly HttpClient _httpClient;
    private readonly ILogger<JiraOnPremiseApiClient> _logger;

    public JiraOnPremiseApiClient(HttpClient httpClient, ILogger<JiraOnPremiseApiClient> logger)
    {
        _httpClient = httpClient;
        _logger = logger;
    }

    public async Task<JiraSearchResponse> SearchIssuesAsync(
        string jql,
        string fields,
        int startAt = 0,
        int maxResults = 50,
        string? nextPageToken = null,
        CancellationToken cancellationToken = default)
    {
        try
        {
            // On-Premise Jira does not support nextPageToken, so we ignore it and use startAt/maxResults
            var query = HttpUtility.ParseQueryString(string.Empty);
            query["jql"] = jql;
            query["fields"] = fields;
            query["startAt"] = startAt.ToString();
            query["maxResults"] = maxResults.ToString();

            var requestUrl = $"rest/api/2/search?{query}";
            var response = await _httpClient.GetAsync(requestUrl, cancellationToken);

            EnsureSuccessOrThrowAuthError(response);

            var content = await response.Content.ReadAsStringAsync(cancellationToken);

            JiraSearchResponse searchResponse;
            try
            {
                searchResponse = JsonSerializer.Deserialize<JiraSearchResponse>(
                    content,
                    new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
            }
            catch (JsonException ex)
            {
                _logger.LogError(ex, "Failed to deserialize search response from Jira On-Premise: {ResponseContent}", content);
                throw;
            }

            if (searchResponse != null)
            {
                // Jira On-Premise (Data Center / Server) v2 API does not include an isLast field.
                // We derive it from the total count returned by the API:
                //   isLast = startAt + fetched >= total
                var fetched = searchResponse.Tickets?.Count ?? 0;
                searchResponse.IsLast = searchResponse.Total == 0 || (searchResponse.StartAt + fetched) >= searchResponse.Total;
            }

            return searchResponse ?? new JiraSearchResponse { Tickets = new List<JiraTicket>(), IsLast = true };
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to search issues in Jira On-Premise: JQL={Jql}, StartAt={StartAt}, MaxResults={MaxResults}",
                jql, startAt, maxResults);
            throw;
        }
    }

    public async Task<JiraTicket?> GetIssueAsync(
        string issueKey,
        string fields,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var response = await _httpClient.GetAsync(
                $"/rest/api/2/issue/{issueKey}?fields={fields}",
                cancellationToken);

            if (response.StatusCode == HttpStatusCode.NotFound)
            {
                _logger.LogWarning("Jira issue {IssueKey} not found in On-Premise API", issueKey);
                return null;
            }

            EnsureSuccessOrThrowAuthError(response);

            var content = await response.Content.ReadAsStringAsync(cancellationToken);
            var jiraTicket = JsonSerializer.Deserialize<JiraTicket>(
                content,
                new JsonSerializerOptions { PropertyNameCaseInsensitive = true });

            return jiraTicket;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to get issue {IssueKey} from Jira On-Premise", issueKey);
            throw;
        }
    }

    public async Task<CreateIssueResponse> CreateIssueAsync(
        CreateIssueRequest request,
        CancellationToken cancellationToken = default)
    {
        try
        {
            // For v2, wrap fields in the request
            var v2Request = new { fields = request.Fields };

            var response = await _httpClient.PostAsJsonAsync(
                "/rest/api/2/issue",
                v2Request,
                cancellationToken: cancellationToken);

            await HandleCreateIssueErrors(response);

            var content = await response.Content.ReadAsStringAsync(cancellationToken);
            var createResponse = JsonSerializer.Deserialize<CreateIssueResponse>(
                content,
                new JsonSerializerOptions { PropertyNameCaseInsensitive = true });

            return createResponse ?? throw new InvalidOperationException("Failed to parse create issue response");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to create issue in Jira On-Premise: Summary='{Summary}'", request.Fields?.Summary);
            throw;
        }
    }

    public async Task UpdateIssueAsync(
        string issueKey,
        object fields,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var jsonContent = new StringContent(
                JsonSerializer.Serialize(new { fields }),
                System.Text.Encoding.UTF8,
                "application/json");

            var response = await _httpClient.PutAsync(
                $"/rest/api/2/issue/{issueKey}",
                jsonContent,
                cancellationToken);

            EnsureSuccessOrThrowAuthError(response);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to update issue {IssueKey} in Jira On-Premise", issueKey);
            throw;
        }
    }

    public async Task DeleteIssueAsync(
        string issueKey,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var response = await _httpClient.DeleteAsync(
                $"/rest/api/2/issue/{issueKey}",
                cancellationToken);

            EnsureSuccessOrThrowAuthError(response);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to delete issue {IssueKey} from Jira On-Premise", issueKey);
            throw;
        }
    }

    public async Task AddCommentAsync(
        string issueKey,
        object body,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var jsonContent = new StringContent(
                JsonSerializer.Serialize(new { body }),
                System.Text.Encoding.UTF8,
                "application/json");

            var response = await _httpClient.PostAsync(
                $"/rest/api/2/issue/{issueKey}/comment",
                jsonContent,
                cancellationToken);

            EnsureSuccessOrThrowAuthError(response);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to add comment to issue {IssueKey} in Jira On-Premise", issueKey);
            throw;
        }
    }

    public async Task<List<IssueType>> GetIssueTypesAsync(
        CancellationToken cancellationToken = default)
    {
        try
        {
            // v2 API uses /issue/createmeta for issue types, but this requires projectKeys
            // Fallback to global issue types endpoint if available
            var response = await _httpClient.GetAsync("/rest/api/2/issuetype", cancellationToken);
            EnsureSuccessOrThrowAuthError(response);

            var content = await response.Content.ReadAsStringAsync(cancellationToken);
            var issueTypes = JsonSerializer.Deserialize<List<IssueType>>(
                content,
                new JsonSerializerOptions { PropertyNameCaseInsensitive = true });

            return issueTypes ?? new List<IssueType>();
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to get issue types from Jira On-Premise");
            throw;
        }
    }

    public async Task<List<IssueType>> GetProjectIssueTypesAsync(
        string projectKey,
        CancellationToken cancellationToken = default)
    {
        try
        {
            _logger.LogDebug("Fetching issue types for project {ProjectKey} from Jira On-Premise", projectKey);

            // v2 API: Use /rest/api/2/issue/createmeta to get issue types available for a project
            var response = await _httpClient.GetAsync(
                $"/rest/api/2/issue/createmeta?projectKeys={projectKey}&expand=projects.issuetypes",
                cancellationToken);

            if (response.StatusCode == HttpStatusCode.NotFound)
            {
                _logger.LogWarning("Project {ProjectKey} not found or has no issue types in Jira On-Premise", projectKey);
                return new List<IssueType>();
            }

            EnsureSuccessOrThrowAuthError(response);

            var content = await response.Content.ReadAsStringAsync(cancellationToken);
            using var doc = JsonDocument.Parse(content);

            var issueTypes = new List<IssueType>();

            // Parse the nested structure: { projects: [ { issuetypes: [...] } ] }
            if (doc.RootElement.TryGetProperty("projects", out var projectsElement) &&
                projectsElement.ValueKind == JsonValueKind.Array && projectsElement.GetArrayLength() > 0)
            {
                var projectObj = projectsElement[0];
                if (projectObj.TryGetProperty("issuetypes", out var issueTypesElement))
                {
                    issueTypes = JsonSerializer.Deserialize<List<IssueType>>(
                        issueTypesElement.GetRawText(),
                        new JsonSerializerOptions { PropertyNameCaseInsensitive = true }) ?? new List<IssueType>();
                }
            }

            _logger.LogDebug(
                "Retrieved {Count} issue types for project {ProjectKey}: {TypeNames}",
                issueTypes.Count,
                projectKey,
                string.Join(", ", issueTypes.Select(it => it.Name)));

            return issueTypes;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to get project issue types for {ProjectKey} from Jira On-Premise", projectKey);
            throw;
        }
    }

    public async Task<List<Project>> GetProjectsAsync(
        CancellationToken cancellationToken = default)
    {
        try
        {
            var response = await _httpClient.GetAsync("/rest/api/2/project", cancellationToken);
            EnsureSuccessOrThrowAuthError(response);

            var content = await response.Content.ReadAsStringAsync(cancellationToken);

            // On-Premise v2 API returns a direct array of projects
            var projects = JsonSerializer.Deserialize<List<Project>>(
                content,
                new JsonSerializerOptions { PropertyNameCaseInsensitive = true }) ?? new List<Project>();

            return projects;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to get projects from Jira On-Premise");
            throw;
        }
    }

    public async Task<string?> GetProjectIdByKeyAsync(
        string projectKey,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var response = await _httpClient.GetAsync(
                $"/rest/api/2/project/{projectKey}",
                cancellationToken);

            if (response.StatusCode == HttpStatusCode.NotFound)
            {
                _logger.LogWarning("Project {ProjectKey} not found in Jira On-Premise", projectKey);
                return null;
            }

            EnsureSuccessOrThrowAuthError(response);

            var content = await response.Content.ReadAsStringAsync(cancellationToken);
            using var doc = JsonDocument.Parse(content);

            if (doc.RootElement.TryGetProperty("id", out var idElement))
            {
                return idElement.GetString();
            }

            _logger.LogWarning("Project {ProjectKey} response missing 'id' field in Jira On-Premise", projectKey);
            return null;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to get project {ProjectKey} from Jira On-Premise", projectKey);
            throw;
        }
    }

    public async Task<JiraAttachmentResponse> UploadAttachmentAsync(
        string issueKey,
        Stream fileStream,
        string fileName,
        string mimeType,
        CancellationToken cancellationToken = default)
    {
        try
        {
            using var form = new MultipartFormDataContent();
            var fileContent = new StreamContent(fileStream);
            fileContent.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue(mimeType);
            form.Add(fileContent, "file", fileName);

            var request = new HttpRequestMessage(HttpMethod.Post, $"/rest/api/2/issue/{issueKey}/attachments")
            {
                Content = form
            };
            request.Headers.Add("X-Atlassian-Token", "no-check");

            var response = await _httpClient.SendAsync(request, cancellationToken);
            EnsureSuccessOrThrowAuthError(response);
            response.EnsureSuccessStatusCode();

            var content = await response.Content.ReadAsStringAsync(cancellationToken);
            var attachments = JsonSerializer.Deserialize<List<JiraAttachmentResponse>>(
                content,
                new JsonSerializerOptions { PropertyNameCaseInsensitive = true });

            return attachments?.FirstOrDefault()
                ?? throw new InvalidOperationException("Empty attachment upload response from Jira On-Premise");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to upload attachment '{FileName}' to issue {IssueKey} in Jira On-Premise", fileName, issueKey);
            throw;
        }
    }

    private async Task HandleCreateIssueErrors(HttpResponseMessage response)
    {
        // Check for auth/redirect issues first
        EnsureSuccessOrThrowAuthError(response, forbiddenMessage: "You do not have permission to create issues in Jira.");

        if (response.StatusCode == HttpStatusCode.BadRequest)
        {
            var errorMessage = await ExtractJiraErrorMessage(response);
            _logger.LogError("Jira On-Premise API validation error: {ErrorMessage}", errorMessage);
            throw new ArgumentException(errorMessage);
        }

        if ((int)response.StatusCode >= 500)
        {
            _logger.LogError("Jira On-Premise server error: {StatusCode}", response.StatusCode);
            throw new HttpRequestException("Jira server error occurred. Please try again later.");
        }

        response.EnsureSuccessStatusCode();
    }

    private async Task<string> ExtractJiraErrorMessage(HttpResponseMessage response)
    {
        try
        {
            var content = await response.Content.ReadAsStringAsync();
            var errorResponse = JsonSerializer.Deserialize<JiraErrorResponse>(
                content,
                new JsonSerializerOptions { PropertyNameCaseInsensitive = true });

            if (errorResponse?.ErrorMessages?.Count > 0)
            {
                return string.Join("; ", errorResponse.ErrorMessages);
            }

            if (errorResponse?.Errors?.Count > 0)
            {
                var errorDetails = string.Join("; ", errorResponse.Errors.Select(e => $"{e.Key}: {e.Value}"));
                return errorDetails;
            }

            return "Jira validation failed (no details provided)";
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to extract error details from Jira response");
            return "Jira validation failed (unable to parse error details)";
        }
    }

    /// <summary>
    /// Checks the response for auth-related failures before attempting to read the body.
    /// Handles:
    /// - 3xx redirects: Jira On-Premise SSO plugins redirect unauthenticated requests to an HTML
    ///   login page. With AllowAutoRedirect=false these show up as 3xx here and produce a clear error
    ///   instead of a JsonException when the caller tries to deserialize the HTML body.
    /// - 401/403: Missing, expired, or insufficient-scope Personal Access Token.
    /// </summary>
    private void EnsureSuccessOrThrowAuthError(
        HttpResponseMessage response,
        string? forbiddenMessage = null)
    {
        var statusCode = (int)response.StatusCode;

        if (statusCode is >= 300 and < 400)
        {
            var location = response.Headers.Location?.ToString() ?? "(unknown)";
            _logger.LogError(
                "Jira On-Premise returned a redirect ({StatusCode}) to '{Location}'. " +
                "This usually means the Personal Access Token is missing, expired, or the Jira instance " +
                "requires authentication before accepting API requests.",
                statusCode, location);
            throw new InvalidOperationException(
                "Jira On-Premise redirected the request to a login page. " +
                "Please verify that a valid Personal Access Token is configured for this integration.");
        }

        if (response.StatusCode == HttpStatusCode.Unauthorized)
        {
            _logger.LogError("Jira On-Premise returned 401 Unauthorized. The Personal Access Token may be missing or expired.");
            throw new InvalidOperationException(
                "Failed to authenticate with Jira On-Premise (401). " +
                "Please verify that your Personal Access Token is valid and has not expired.");
        }

        if (response.StatusCode == HttpStatusCode.Forbidden)
        {
            var message = forbiddenMessage ?? "You do not have permission to perform this action in Jira On-Premise.";
            _logger.LogError("Jira On-Premise returned 403 Forbidden.");
            throw new InvalidOperationException(message);
        }
    }

    public async Task<(byte[] Data, string MimeType)> GetAttachmentContentAsync(
        string contentUrl,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var response = await _httpClient.GetAsync(contentUrl, cancellationToken);
            EnsureSuccessOrThrowAuthError(response);
            response.EnsureSuccessStatusCode();

            var data = await response.Content.ReadAsByteArrayAsync(cancellationToken);
            var mimeType = response.Content.Headers.ContentType?.MediaType ?? "image/png";
            return (data, mimeType);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to download attachment content from {ContentUrl} in Jira On-Premise", contentUrl);
            throw;
        }
    }
}
