using System.Net.Http;
using System.Text.Json;
using Orchestra.Infrastructure.Integrations.Providers.Jira.Models;

namespace Orchestra.Infrastructure.Integrations.Providers.Jira;

/// <summary>
/// Abstract API client interface for Jira operations.
/// Implementations support both Cloud (v3) and On-Premise (v2) API versions.
/// </summary>
public interface IJiraApiClient
{
    /// <summary>
    /// Searches for issues using JQL (Jira Query Language).
    /// </summary>
    /// <param name="jql">The JQL query string.</param>
    /// <param name="fields">Comma-separated list of fields to retrieve.</param>
    /// <param name="startAt">Pagination offset.</param>
    /// <param name="maxResults">Maximum number of results to return.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Search response containing issues and pagination info.</returns>
    Task<JiraSearchResponse> SearchIssuesAsync(
        string jql,
        string fields,
        int startAt = 0,
        int maxResults = 50,
        string? nextPageToken = null,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Retrieves a single issue by key.
    /// </summary>
    /// <param name="issueKey">The issue key (e.g., PROJECT-123).</param>
    /// <param name="fields">Comma-separated list of fields to retrieve.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The Jira ticket, or null if not found.</returns>
    Task<JiraTicket?> GetIssueAsync(
        string issueKey,
        string fields,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Creates a new issue.
    /// </summary>
    /// <param name="request">The create issue request with fields.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The create issue response with issue key and ID.</returns>
    Task<CreateIssueResponse> CreateIssueAsync(
        CreateIssueRequest request,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Updates an existing issue.
    /// </summary>
    /// <param name="issueKey">The issue key to update.</param>
    /// <param name="fields">The fields to update.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    Task UpdateIssueAsync(
        string issueKey,
        object fields,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Deletes an issue.
    /// </summary>
    /// <param name="issueKey">The issue key to delete.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    Task DeleteIssueAsync(
        string issueKey,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Adds a comment to an issue.
    /// </summary>
    /// <param name="issueKey">The issue key.</param>
    /// <param name="body">The comment body (format depends on API version).</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    Task AddCommentAsync(
        string issueKey,
        object body,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Retrieves available issue types (global, all issue types in the Jira instance).
    /// </summary>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>List of available issue types.</returns>
    Task<List<IssueType>> GetIssueTypesAsync(
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Retrieves issue types available for a specific project.
    /// This respects the project's workflow and template configuration.
    /// </summary>
    /// <param name="projectKey">The project key (e.g., PROJ).</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>List of issue types available for this project.</returns>
    Task<List<IssueType>> GetProjectIssueTypesAsync(
        string projectKey,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Retrieves all accessible projects.
    /// </summary>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>List of projects.</returns>
    Task<List<Project>> GetProjectsAsync(
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Resolves a project key to its ID.
    /// </summary>
    /// <param name="projectKey">The project key (e.g., PROJ).</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The project ID, or null if not found.</returns>
    Task<string?> GetProjectIdByKeyAsync(
        string projectKey,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Uploads a file as an attachment to an issue.
    /// </summary>
    /// <param name="issueKey">The issue key (e.g., PROJ-123).</param>
    /// <param name="fileStream">The file content stream.</param>
    /// <param name="fileName">The file name including extension.</param>
    /// <param name="mimeType">The MIME type of the file.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The attachment metadata including mediaApiFileId for ADF embedding.</returns>
    Task<JiraAttachmentResponse> UploadAttachmentAsync(
        string issueKey,
        Stream fileStream,
        string fileName,
        string mimeType,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Downloads the raw bytes of an attachment from its content URL.
    /// Used to pre-fetch authenticated attachment images for injection into the agent's
    /// multimodal context (the LLM cannot authenticate to Jira directly).
    /// </summary>
    /// <param name="contentUrl">
    /// The full URL of the attachment content, e.g.
    /// https://jira.company.com/rest/api/3/attachment/content/12345
    /// </param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>A tuple of the raw image bytes and the MIME type from the Content-Type header.</returns>
    Task<(byte[] Data, string MimeType)> GetAttachmentContentAsync(
        string contentUrl,
        CancellationToken cancellationToken = default);
}
