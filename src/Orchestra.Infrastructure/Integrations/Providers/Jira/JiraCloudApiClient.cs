using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;
using System.Web;
using Microsoft.Extensions.Logging;
using Orchestra.Infrastructure.Integrations.Providers.Jira.Models;

namespace Orchestra.Infrastructure.Integrations.Providers.Jira;

/// <summary>
/// Jira Cloud API (v3) client implementation.
/// Handles API calls to Atlassian Cloud instances using REST API v3 endpoints.
/// </summary>
public class JiraCloudApiClient : IJiraApiClient
{
    private readonly HttpClient _httpClient;
    private readonly ILogger<JiraCloudApiClient> _logger;

    public JiraCloudApiClient(HttpClient httpClient, ILogger<JiraCloudApiClient> logger)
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
            var query = HttpUtility.ParseQueryString(string.Empty);
            query["jql"] = jql;
            query["fields"] = fields;
            query["maxResults"] = maxResults.ToString();
            // Only use nextPageToken if provided, otherwise use startAt for initial page
            if (!string.IsNullOrEmpty(nextPageToken))
            {
                query["nextPageToken"] = nextPageToken;
            }
            else
            {
                query["startAt"] = startAt.ToString();
            }

            var requestUrl = $"rest/api/3/search/jql?{query}";
            var response = await _httpClient.GetAsync(requestUrl, cancellationToken);

            response.EnsureSuccessStatusCode();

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
                _logger.LogError(ex, "Failed to deserialize search response from Jira Cloud: {ResponseContent}", content);
                throw;
            }

            return searchResponse ?? new JiraSearchResponse { Tickets = new List<JiraTicket>(), IsLast = true };
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to search issues in Jira Cloud: JQL={Jql}, StartAt={StartAt}, MaxResults={MaxResults}",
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
                $"/rest/api/3/issue/{issueKey}?fields={fields}",
                cancellationToken);

            if (response.StatusCode == HttpStatusCode.NotFound)
            {
                _logger.LogWarning("Jira issue {IssueKey} not found in Cloud API", issueKey);
                return null;
            }

            response.EnsureSuccessStatusCode();

            var content = await response.Content.ReadAsStringAsync(cancellationToken);
            var jiraTicket = JsonSerializer.Deserialize<JiraTicket>(
                content,
                new JsonSerializerOptions { PropertyNameCaseInsensitive = true });

            return jiraTicket;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to get issue {IssueKey} from Jira Cloud", issueKey);
            throw;
        }
    }

    public async Task<CreateIssueResponse> CreateIssueAsync(
        CreateIssueRequest request,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var response = await _httpClient.PostAsJsonAsync(
                "/rest/api/3/issue",
                request,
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
            _logger.LogError(ex, "Failed to create issue in Jira Cloud: Summary='{Summary}'", request.Fields?.Summary);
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
                $"/rest/api/3/issue/{issueKey}",
                jsonContent,
                cancellationToken);

            response.EnsureSuccessStatusCode();
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to update issue {IssueKey} in Jira Cloud", issueKey);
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
                $"/rest/api/3/issue/{issueKey}",
                cancellationToken);

            response.EnsureSuccessStatusCode();
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to delete issue {IssueKey} from Jira Cloud", issueKey);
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
                $"/rest/api/3/issue/{issueKey}/comment",
                jsonContent,
                cancellationToken);

            response.EnsureSuccessStatusCode();
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to add comment to issue {IssueKey} in Jira Cloud", issueKey);
            throw;
        }
    }

    public async Task<List<IssueType>> GetIssueTypesAsync(
        CancellationToken cancellationToken = default)
    {
        try
        {
            var response = await _httpClient.GetAsync("/rest/api/3/issuetype", cancellationToken);
            response.EnsureSuccessStatusCode();

            var content = await response.Content.ReadAsStringAsync(cancellationToken);
            var issueTypes = JsonSerializer.Deserialize<List<IssueType>>(
                content,
                new JsonSerializerOptions { PropertyNameCaseInsensitive = true });

            return issueTypes ?? new List<IssueType>();
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to get issue types from Jira Cloud");
            throw;
        }
    }

    public async Task<List<IssueType>> GetProjectIssueTypesAsync(
        string projectKey,
        CancellationToken cancellationToken = default)
    {
        try
        {
            _logger.LogDebug("Fetching issue types for project {ProjectKey} from Jira Cloud", projectKey);

            var projectId = await GetProjectIdByKeyAsync(projectKey, cancellationToken);
            if (projectId == null)
            {
                _logger.LogWarning("Project {ProjectKey} not found in Jira Cloud", projectKey);
                return new List<IssueType>();
            }

            var response = await _httpClient.GetAsync(
                $"/rest/api/3/issuetype/project?projectId={projectId}",
                cancellationToken);

            if (response.StatusCode == HttpStatusCode.NotFound)
            {
                _logger.LogWarning("No issue types found for project {ProjectKey} (ID: {ProjectId}) in Jira Cloud", projectKey, projectId);
                return new List<IssueType>();
            }

            response.EnsureSuccessStatusCode();

            var content = await response.Content.ReadAsStringAsync(cancellationToken);
            var issueTypes = JsonSerializer.Deserialize<List<IssueType>>(
                content,
                new JsonSerializerOptions { PropertyNameCaseInsensitive = true });

            _logger.LogDebug(
                "Retrieved {Count} issue types for project {ProjectKey}: {TypeNames}",
                issueTypes?.Count ?? 0,
                projectKey,
                string.Join(", ", issueTypes?.Select(it => it.Name) ?? new List<string>()));

            return issueTypes ?? new List<IssueType>();
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to get project issue types for {ProjectKey} from Jira Cloud", projectKey);
            throw;
        }
    }

    public async Task<List<Project>> GetProjectsAsync(
        CancellationToken cancellationToken = default)
    {
        try
        {
            var response = await _httpClient.GetAsync("/rest/api/3/projects", cancellationToken);
            response.EnsureSuccessStatusCode();

            var content = await response.Content.ReadAsStringAsync(cancellationToken);

            // Cloud API returns a wrapper object with "values" property
            using var doc = JsonDocument.Parse(content);
            var projects = new List<Project>();

            if (doc.RootElement.TryGetProperty("values", out var valuesElement))
            {
                projects = JsonSerializer.Deserialize<List<Project>>(
                    valuesElement.GetRawText(),
                    new JsonSerializerOptions { PropertyNameCaseInsensitive = true }) ?? new List<Project>();
            }

            return projects;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to get projects from Jira Cloud");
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
                $"/rest/api/3/project/{projectKey}",
                cancellationToken);

            if (response.StatusCode == HttpStatusCode.NotFound)
            {
                _logger.LogWarning("Project {ProjectKey} not found in Jira Cloud", projectKey);
                return null;
            }

            response.EnsureSuccessStatusCode();

            var content = await response.Content.ReadAsStringAsync(cancellationToken);
            using var doc = JsonDocument.Parse(content);

            if (doc.RootElement.TryGetProperty("id", out var idElement))
            {
                return idElement.GetString();
            }

            _logger.LogWarning("Project {ProjectKey} response missing 'id' field in Jira Cloud", projectKey);
            return null;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to get project {ProjectKey} from Jira Cloud", projectKey);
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

            var request = new HttpRequestMessage(HttpMethod.Post, $"/rest/api/3/issue/{issueKey}/attachments")
            {
                Content = form
            };
            request.Headers.Add("X-Atlassian-Token", "no-check");

            var response = await _httpClient.SendAsync(request, cancellationToken);
            response.EnsureSuccessStatusCode();

            var content = await response.Content.ReadAsStringAsync(cancellationToken);
            var attachments = JsonSerializer.Deserialize<List<JiraAttachmentResponse>>(
                content,
                new JsonSerializerOptions { PropertyNameCaseInsensitive = true });

            return attachments?.FirstOrDefault()
                ?? throw new InvalidOperationException("Empty attachment upload response from Jira Cloud");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to upload attachment '{FileName}' to issue {IssueKey} in Jira Cloud", fileName, issueKey);
            throw;
        }
    }

    private async Task HandleCreateIssueErrors(HttpResponseMessage response)
    {
        if (response.StatusCode == HttpStatusCode.Unauthorized)
        {
            _logger.LogError("Failed to authenticate with Jira Cloud API");
            throw new InvalidOperationException("Failed to authenticate with Jira. Please verify the API key.");
        }

        if (response.StatusCode == HttpStatusCode.Forbidden)
        {
            _logger.LogError("Access forbidden when creating issue in Jira Cloud");
            throw new InvalidOperationException("You do not have permission to create issues in Jira.");
        }

        if (response.StatusCode == HttpStatusCode.BadRequest)
        {
            var errorMessage = await ExtractJiraErrorMessage(response);
            _logger.LogError("Jira Cloud API validation error: {ErrorMessage}", errorMessage);
            throw new ArgumentException(errorMessage);
        }

        if ((int)response.StatusCode >= 500)
        {
            _logger.LogError("Jira Cloud server error: {StatusCode}", response.StatusCode);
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

    public async Task<(byte[] Data, string MimeType)> GetAttachmentContentAsync(
        string contentUrl,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var response = await _httpClient.GetAsync(contentUrl, cancellationToken);
            response.EnsureSuccessStatusCode();

            var data = await response.Content.ReadAsByteArrayAsync(cancellationToken);
            var mimeType = response.Content.Headers.ContentType?.MediaType ?? "image/png";
            return (data, mimeType);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to download attachment content from {ContentUrl} in Jira Cloud", contentUrl);
            throw;
        }
    }
}
