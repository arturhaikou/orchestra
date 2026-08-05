using System;
using System.Collections.Generic;
using System.Dynamic;
using System.Net;
using System.Net.Http;
using System.Reflection;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using System.Linq;
using Microsoft.Extensions.Logging;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using Xunit;
using Orchestra.Application.Common.Interfaces;
using Orchestra.Application.Common.Exceptions;
using Orchestra.Domain.Entities;
using Orchestra.Domain.Enums;
using Orchestra.Domain.Interfaces;
using Orchestra.Infrastructure.Integrations.Providers.Jira;
using Orchestra.Infrastructure.Tools.Attributes;
using Orchestra.Infrastructure.Tools.Models;
using Orchestra.Infrastructure.Tools.Models.Jira;
using Orchestra.Infrastructure.Tools.Services;
using Orchestra.Tests.Shared.Builders;
using Orchestra.Tests.Shared.Fixtures;

namespace Orchestra.Infrastructure.Tests.Tools.Services;

public class JiraToolServiceTests : ServiceTestFixture<JiraToolService>
{
    private readonly Guid _testWorkspaceId = new("12345678-1234-1234-1234-123456789012");
    private readonly IIntegrationResolver _integrationResolver = Substitute.For<IIntegrationResolver>();
    private readonly IJiraTextContentConverter _contentConverter = Substitute.For<IJiraTextContentConverter>();
    private readonly JiraToolService _sut;

    public JiraToolServiceTests()
    {
        var mockHttpClientFactory = Substitute.For<IHttpClientFactory>();
        var mockCredentialService = Substitute.For<ICredentialEncryptionService>();
        var mockLoggerFactory = Substitute.For<ILoggerFactory>();

        var apiClientFactory = new JiraApiClientFactory(mockHttpClientFactory, mockCredentialService, mockLoggerFactory);
        var richContentBuilder = Substitute.For<IJiraRichContentBuilder>();
        _sut = new JiraToolService(apiClientFactory, _integrationResolver, Logger, _contentConverter, richContentBuilder);
    }

    #region Attribute Verification Tests

    [Fact]
    public void IJiraToolService_HasToolCategoryAttribute_WithCorrectValues()
    {
        var attr = typeof(IJiraToolService).GetCustomAttribute<ToolCategoryAttribute>();

        Assert.NotNull(attr);
        Assert.Equal("Jira", attr!.Name);
        Assert.Equal(ProviderType.JIRA, attr.ProviderType);
        Assert.NotEmpty(attr.Description);
    }

    [Fact]
    public void IJiraToolService_HasToolActionAttribute_ForCreateIssue_WithModerateDangerLevel()
    {
        var method = typeof(IJiraToolService).GetMethod("CreateIssueAsync");
        var attr = method?.GetCustomAttribute<ToolActionAttribute>();

        Assert.NotNull(attr);
        Assert.Equal("create_issue", attr!.Name);
        Assert.Equal(DangerLevel.Moderate, attr.DangerLevel);
        Assert.NotEmpty(attr.Description);
    }

    [Fact]
    public void IJiraToolService_HasToolActionAttribute_ForGetIssue_WithSafeDangerLevel()
    {
        var method = typeof(IJiraToolService).GetMethod("GetIssueAsync");
        var attr = method?.GetCustomAttribute<ToolActionAttribute>();

        Assert.NotNull(attr);
        Assert.Equal("get_issue", attr!.Name);
        Assert.Equal(DangerLevel.Safe, attr.DangerLevel);
    }

    [Fact]
    public void IJiraToolService_HasToolActionAttribute_ForAddComment_WithModerateDangerLevel()
    {
        var method = typeof(IJiraToolService).GetMethod("AddCommentAsync");
        var attr = method?.GetCustomAttribute<ToolActionAttribute>();

        Assert.NotNull(attr);
        Assert.Equal("add_comment", attr!.Name);
        Assert.Equal(DangerLevel.Moderate, attr.DangerLevel);
        Assert.NotEmpty(attr.Description);
    }

    #endregion

    #region FR-02: Integration Resolution by ID Tests

    [Fact]
    public async Task CreateIssueAsync_ReturnsError_WhenIntegrationIdIsEmpty()
    {
        // Arrange — resolver throws when integrationId is empty (enforced by IntegrationResolver)
        _integrationResolver
            .ResolveAsync(Arg.Any<Guid>(), Arg.Is<string>(s => string.IsNullOrWhiteSpace(s)), Arg.Any<ProviderType>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new InvalidOperationException("integrationId is required for this tool action; no integration credentials were accessed."));

        // Act — pass empty string as integrationId
        var result = await _sut.CreateIssueAsync(
            _testWorkspaceId.ToString(),
            string.Empty,
            "Test summary",
            "Bug",
            [new ContentBlock("text", "Description")]);

        // Assert
        var resultDict = SerializeToDict(result);
        Assert.False(GetBooleanValue(resultDict["success"]));
        Assert.Contains("integrationId is required", resultDict["error"].ToString());
    }

    [Fact]
    public async Task CreateIssueAsync_ReturnsError_WhenIntegrationIdIsNull()
    {
        // Arrange — resolver throws when integrationId is null (enforced by IntegrationResolver)
        _integrationResolver
            .ResolveAsync(Arg.Any<Guid>(), Arg.Is<string>(s => string.IsNullOrWhiteSpace(s)), Arg.Any<ProviderType>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new InvalidOperationException("integrationId is required for this tool action; no integration credentials were accessed."));

        // Act
        var result = await _sut.CreateIssueAsync(
            _testWorkspaceId.ToString(),
            null!,
            "Test summary",
            "Bug",
            [new ContentBlock("text", "Description")]);

        // Assert
        var resultDict = SerializeToDict(result);
        Assert.False(GetBooleanValue(resultDict["success"]));
        Assert.Contains("integrationId is required", resultDict["error"].ToString());
    }

    [Fact]
    public async Task CreateIssueAsync_ReturnsError_WhenIntegrationIdNotFoundInWorkspace()
    {
        // Arrange — resolver throws when integration is not found (enforced by IntegrationResolver)
        _integrationResolver
            .ResolveAsync(Arg.Any<Guid>(), Arg.Any<string>(), Arg.Any<ProviderType>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new InvalidOperationException("No active integration found for the supplied ID within this workspace."));

        // Act
        var result = await _sut.CreateIssueAsync(
            _testWorkspaceId.ToString(),
            Guid.NewGuid().ToString(),
            "Test summary",
            "Bug",
            [new ContentBlock("text", "Description")]);

        // Assert
        var resultDict = SerializeToDict(result);
        Assert.False(GetBooleanValue(resultDict["success"]));
        Assert.Contains("No active integration found for the supplied ID", resultDict["error"].ToString());
    }

    [Fact]
    public async Task CreateIssueAsync_ReturnsError_WhenIntegrationBelongsToDifferentWorkspace()
    {
        // Arrange — resolver throws not-found to prevent cross-workspace data leakage
        _integrationResolver
            .ResolveAsync(Arg.Any<Guid>(), Arg.Any<string>(), Arg.Any<ProviderType>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new InvalidOperationException("No active integration found for the supplied ID within this workspace."));

        // Act — caller is _testWorkspaceId; integration belongs to a different workspace
        var result = await _sut.CreateIssueAsync(
            _testWorkspaceId.ToString(),
            Guid.NewGuid().ToString(),
            "Test summary",
            "Bug",
            [new ContentBlock("text", "Description")]);

        // Assert — must return not-found (no cross-workspace data leakage)
        var resultDict = SerializeToDict(result);
        Assert.False(GetBooleanValue(resultDict["success"]));
        Assert.Contains("No active integration found for the supplied ID", resultDict["error"].ToString());
    }

    [Fact]
    public async Task CreateIssueAsync_ReturnsError_WhenIntegrationHasWrongProviderType()
    {
        // Arrange — resolver throws provider-mismatch error (enforced by IntegrationResolver)
        _integrationResolver
            .ResolveAsync(Arg.Any<Guid>(), Arg.Any<string>(), Arg.Any<ProviderType>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new InvalidOperationException(
                "No active Jira integration found for the supplied integrationId; the specified integration is not a Jira integration."));

        // Act
        var result = await _sut.CreateIssueAsync(
            _testWorkspaceId.ToString(),
            Guid.NewGuid().ToString(),
            "Test summary",
            "Bug",
            [new ContentBlock("text", "Description")]);

        // Assert
        var resultDict = SerializeToDict(result);
        Assert.False(GetBooleanValue(resultDict["success"]));
        Assert.Contains("not a Jira integration", resultDict["error"].ToString());
    }

    #endregion

    #region AddCommentAsync Tests

    [Fact]
    public async Task AddCommentAsync_ReturnsError_WhenWorkspaceIdIsInvalid()
    {
        var result = await _sut.AddCommentAsync("not-a-guid", "integration-id", "PROJ-1", [new Orchestra.Infrastructure.Tools.Models.ContentBlock("text", "A comment", null)]);

        var resultDict = SerializeToDict(result);
        Assert.False(GetBooleanValue(resultDict["success"]));
        Assert.Equal("INVALID_WORKSPACE_ID", resultDict["errorCode"].ToString());
    }

    [Fact]
    public async Task AddCommentAsync_ReturnsError_WhenIntegrationNotFound()
    {
        _integrationResolver
            .ResolveAsync(Arg.Any<Guid>(), Arg.Any<string>(), Arg.Any<ProviderType>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new Orchestra.Application.Common.Exceptions.IntegrationNotFoundException(Guid.NewGuid()));

        var result = await _sut.AddCommentAsync(
            _testWorkspaceId.ToString(), "some-integration-id", "PROJ-1", [new Orchestra.Infrastructure.Tools.Models.ContentBlock("text", "A comment", null)]);

        var resultDict = SerializeToDict(result);
        Assert.False(GetBooleanValue(resultDict["success"]));
        Assert.Equal("INTEGRATION_NOT_FOUND", resultDict["errorCode"].ToString());
    }

    [Fact]
    public async Task AddCommentAsync_ReturnsError_WhenIntegrationIdIsEmpty()
    {
        _integrationResolver
            .ResolveAsync(Arg.Any<Guid>(), Arg.Is<string>(s => string.IsNullOrWhiteSpace(s)), Arg.Any<ProviderType>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new InvalidOperationException("integrationId is required for this tool action; no integration credentials were accessed."));

        var result = await _sut.AddCommentAsync(
_testWorkspaceId.ToString(), string.Empty, "PROJ-1", [new Orchestra.Infrastructure.Tools.Models.ContentBlock("text", "A comment", null)]);

        var resultDict = SerializeToDict(result);
        Assert.False(GetBooleanValue(resultDict["success"]));
        Assert.Contains("integrationId is required", resultDict["error"].ToString());
    }

    [Fact]
    public async Task UpdateIssueAsync_OmitsNullSummary_FromJiraPayload()
    {
        // Arrange
        var integration = new IntegrationBuilder()
            .WithWorkspaceId(_testWorkspaceId)
            .WithProvider(ProviderType.JIRA)
            .WithType(IntegrationType.TRACKER)
            .WithUrl("https://mycompany.atlassian.net")
            .Build();
        string? capturedBody = null;

        var handler = new StubJiraHttpMessageHandler(request =>
        {
            if (request.Method == HttpMethod.Put && request.RequestUri?.AbsolutePath == "/rest/api/3/issue/PROJ-123")
            {
                capturedBody = request.Content!.ReadAsStringAsync().GetAwaiter().GetResult();
                return CreateJsonResponse("{\"key\":\"PROJ-123\"}");
            }

            return CreateJsonResponse("{\"message\":\"unexpected request\"}", HttpStatusCode.BadRequest);
        });

        var sut = CreateService(handler, _integrationResolver, _contentConverter);

        _integrationResolver
            .ResolveAsync(_testWorkspaceId, "jira-integration-id", ProviderType.JIRA, Arg.Any<CancellationToken>())
            .Returns(integration);

        _contentConverter
            .ConvertMarkdownToDescriptionAsync(Arg.Any<string>(), Arg.Any<JiraType>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<object>(new { type = "doc", version = 1, content = Array.Empty<object>() }));

        // Act
        var result = await sut.UpdateIssueAsync(
            _testWorkspaceId.ToString(),
            "jira-integration-id",
            "PROJ-123",
            null,
            "Updated description");

        // Assert
        var resultDict = SerializeToDict(result);
        Assert.True(GetBooleanValue(resultDict["success"]));
        Assert.NotNull(capturedBody);

        using var doc = JsonDocument.Parse(capturedBody!);
        var fields = doc.RootElement.GetProperty("fields");
        Assert.False(fields.TryGetProperty("summary", out _));
        Assert.True(fields.TryGetProperty("description", out _));
    }

    #endregion

    #region Image Path Validation Tests

    [Theory]
    [InlineData("./screenshots/image.png")]
    [InlineData("screenshots/image.png")]
    [InlineData("../images/screenshot.png")]
    public async Task AddCommentAsync_ReturnsInvalidArgument_WhenImagePathIsRelative(string relativePath)
    {
        // Arrange — OnPremise integration (non-atlassian.net URL) so the local-path branch is exercised
        var integration = new IntegrationBuilder()
            .WithWorkspaceId(_testWorkspaceId)
            .WithProvider(ProviderType.JIRA)
            .WithUrl("https://jira.mycompany.local")
            .Build();

        _integrationResolver
            .ResolveAsync(_testWorkspaceId, Arg.Any<string>(), ProviderType.JIRA, Arg.Any<CancellationToken>())
            .Returns(integration);

        var blocks = new List<ContentBlock>
        {
            new ContentBlock("image", relativePath, "screenshot.png")
        };

        // Act
        var result = await _sut.AddCommentAsync(
            _testWorkspaceId.ToString(), Guid.NewGuid().ToString(), "PROJ-1", blocks);

        // Assert
        var resultDict = SerializeToDict(result);
        Assert.False(GetBooleanValue(resultDict["success"]));
        Assert.Equal("INVALID_ARGUMENT", resultDict["errorCode"].ToString());
        Assert.Contains("relative path", resultDict["error"].ToString());
        Assert.Contains(relativePath, resultDict["error"].ToString());
    }

    [Theory]
    [InlineData("./screenshots/image.png")]
    [InlineData("screenshots/image.png")]
    public async Task CreateIssueAsync_ReturnsInvalidArgument_WhenImagePathIsRelative(string relativePath)
    {
        // Arrange — validation fires before any API call, so no integration setup needed
        var blocks = new List<ContentBlock>
        {
            new ContentBlock("text", "Description text"),
            new ContentBlock("image", relativePath, "screenshot.png")
        };

        // Act
        var result = await _sut.CreateIssueAsync(
            _testWorkspaceId.ToString(), Guid.NewGuid().ToString(), "Test issue", "Bug", blocks);

        // Assert
        var resultDict = SerializeToDict(result);
        Assert.False(GetBooleanValue(resultDict["success"]));
        Assert.Equal("INVALID_ARGUMENT", resultDict["errorCode"].ToString());
        Assert.Contains("relative path", resultDict["error"].ToString());
        Assert.Contains(relativePath, resultDict["error"].ToString());
    }

    #endregion

    #region CreateEpicAsync Tests

    [Fact]
    public void IJiraToolService_HasToolActionAttribute_ForCreateEpic_WithModerateDangerLevel()
    {
        var method = typeof(IJiraToolService).GetMethod("CreateEpicAsync");
        var attr = method?.GetCustomAttribute<ToolActionAttribute>();

        Assert.NotNull(attr);
        Assert.Equal("create_epic", attr!.Name);
        Assert.Equal(DangerLevel.Moderate, attr.DangerLevel);
        Assert.NotEmpty(attr.Description);
        Assert.Contains("epic", attr.Description, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task CreateEpicAsync_ReturnsError_WhenIntegrationNotFound()
    {
        // Arrange
        _integrationResolver
            .ResolveAsync(Arg.Any<Guid>(), Arg.Any<string>(), Arg.Any<ProviderType>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new IntegrationNotFoundException(Guid.NewGuid()));

        // Act
        var result = await _sut.CreateEpicAsync(
            _testWorkspaceId.ToString(),
            Guid.NewGuid().ToString(),
            "Epic Title",
            "Epic description",
            new List<StoryRequest> { new("Story 1", "Description") });

        // Assert
        var resultDict = SerializeToDict(result);
        Assert.False(GetBooleanValue(resultDict["success"]));
        Assert.Equal("INTEGRATION_NOT_FOUND", resultDict["errorCode"].ToString());
    }

    [Fact]
    public void IJiraToolService_CreateEpicAsync_HasOptionalEpicKeyParameter()
    {
        // Arrange & Act
        var method = typeof(IJiraToolService).GetMethod("CreateEpicAsync");
        var parameters = method?.GetParameters();

        // Assert — verify epicKey parameter exists and is optional
        var epicKeyParamInfo = parameters?.FirstOrDefault(p => p.Name == "epicKey");
        Assert.NotNull(epicKeyParamInfo);
        Assert.True(epicKeyParamInfo!.IsOptional, "epicKey should be optional");
    }

    [Fact]
    public async Task CreateEpicAsync_ReturnsJiraMessageAndAvailableTypes_WhenIssueTypeIsUnavailable()
    {
        // Arrange
        var handler = new StubJiraHttpMessageHandler(request =>
        {
            if (request.Method == HttpMethod.Get && request.RequestUri?.AbsolutePath == "/rest/api/3/project/PROJ")
            {
                return CreateJsonResponse("{\"id\":\"10000\"}");
            }

            if (request.Method == HttpMethod.Get && request.RequestUri?.AbsolutePath == "/rest/api/3/projects/PROJ/issueTypes")
            {
                return CreateJsonResponse("[{\"id\":\"1001\",\"name\":\"Story\"},{\"id\":\"1002\",\"name\":\"Task\"}]");
            }

            return CreateJsonResponse("{\"message\":\"unexpected request\"}", HttpStatusCode.BadRequest);
        });

        var sut = CreateService(handler, _integrationResolver, _contentConverter);
        var integration = Integration.Create(
            _testWorkspaceId,
            "Test Jira",
            [IntegrationType.TRACKER],
            ProviderType.JIRA,
            "https://example.atlassian.net",
            "user",
            "encrypted-key",
            "project = PROJ");

        _integrationResolver.ResolveAsync(
                Arg.Any<Guid>(),
                Arg.Any<string>(),
                Arg.Any<ProviderType>(),
                Arg.Any<CancellationToken>())
            .Returns(integration);

        _contentConverter.ConvertMarkdownToDescriptionAsync(
                Arg.Any<string>(),
                Arg.Any<JiraType>(),
                Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<object>(new { type = "doc", content = Array.Empty<object>() }));

        // Act
        var result = await sut.CreateEpicAsync(
            _testWorkspaceId.ToString(),
            Guid.NewGuid().ToString(),
            "Epic title",
            "Epic description",
            [new StoryRequest("Story 1", "Story description")],
            storyTypeName: "Bug",
            epicType: "Epic");

        // Assert
        var resultDict = SerializeToDict(result);
        Assert.False(GetBooleanValue(resultDict["success"]));
        Assert.Equal("Bug", resultDict["requestedIssueType"].ToString());
        Assert.Equal("JIRA_VALIDATION_ERROR", resultDict["errorCode"].ToString());
        Assert.Contains("Issue type 'Bug' is not available in project 'PROJ'", resultDict["jiraMessage"].ToString());

        var availableIssueTypes = ((JsonElement)resultDict["availableIssueTypes"]).EnumerateArray()
            .Select(element => element.GetString())
            .Where(value => value != null)
            .Select(value => value!)
            .ToList();

        Assert.Contains("Story", availableIssueTypes);
        Assert.Contains("Task", availableIssueTypes);
    }

    [Fact]
    public async Task CreateEpicAsync_ReturnsJiraContext_WhenStoryCreationPartiallyFails()
    {
        // Arrange
        var issueCreateCallCount = 0;
        var handler = new StubJiraHttpMessageHandler(request =>
        {
            if (request.Method == HttpMethod.Get && request.RequestUri?.AbsolutePath == "/rest/api/3/project/PROJ")
            {
                return CreateJsonResponse("{\"id\":\"10000\"}");
            }

            if (request.Method == HttpMethod.Get && request.RequestUri?.AbsolutePath == "/rest/api/3/projects/PROJ/issueTypes")
            {
                return CreateJsonResponse("[{\"id\":\"1001\",\"name\":\"Story\"},{\"id\":\"1002\",\"name\":\"Epic\"}]");
            }

            if (request.Method == HttpMethod.Post && request.RequestUri?.AbsolutePath == "/rest/api/3/issue")
            {
                issueCreateCallCount++;
                if (issueCreateCallCount == 1)
                {
                    return CreateJsonResponse("{\"key\":\"SDD-19\"}");
                }

                return CreateJsonResponse(
                    "{\"errorMessages\":[\"Issue type 'Story' is not available in project 'PROJ'. Available types: Story, Task.\"]}",
                    HttpStatusCode.BadRequest);
            }

            return CreateJsonResponse("{\"message\":\"unexpected request\"}", HttpStatusCode.BadRequest);
        });

        var sut = CreateService(handler, _integrationResolver, _contentConverter);
        var integration = Integration.Create(
            _testWorkspaceId,
            "Test Jira",
            [IntegrationType.TRACKER],
            ProviderType.JIRA,
            "https://example.atlassian.net",
            "user",
            "encrypted-key",
            "project = PROJ");

        _integrationResolver.ResolveAsync(
                Arg.Any<Guid>(),
                Arg.Any<string>(),
                Arg.Any<ProviderType>(),
                Arg.Any<CancellationToken>())
            .Returns(integration);

        _contentConverter.ConvertMarkdownToDescriptionAsync(
                Arg.Any<string>(),
                Arg.Any<JiraType>(),
                Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<object>(new { type = "doc", content = Array.Empty<object>() }));

        // Act
        var result = await sut.CreateEpicAsync(
            _testWorkspaceId.ToString(),
            Guid.NewGuid().ToString(),
            "Epic title",
            "Epic description",
            [new StoryRequest("Story 1", "Story description")],
            storyTypeName: "Story",
            epicType: "Epic");

        // Assert
        var resultDict = SerializeToDict(result);
        Assert.False(GetBooleanValue(resultDict["success"]));
        Assert.Equal("Story", resultDict["requestedIssueType"].ToString());
        Assert.Contains("Issue type 'Story' is not available in project 'PROJ'", resultDict["jiraMessage"].ToString());

        var availableIssueTypes = ((JsonElement)resultDict["availableIssueTypes"]).EnumerateArray()
            .Select(element => element.GetString())
            .Where(value => value != null)
            .Select(value => value!)
            .ToList();

        Assert.Contains("Story", availableIssueTypes);
        Assert.Contains("Task", availableIssueTypes);
    }

    #endregion

    // ── Helper ──────────────────────────────────────────────────────────────────

    private static Dictionary<string, object> SerializeToDict(object result)
    {
        var json = System.Text.Json.JsonSerializer.Serialize(result);
        return System.Text.Json.JsonSerializer.Deserialize<Dictionary<string, object>>(json)!;
    }

    private static bool GetBooleanValue(object value)
    {
        if (value is bool b)
            return b;

        if (value is System.Text.Json.JsonElement je)
            return je.GetBoolean();

        return Convert.ToBoolean(value);
    }

    private JiraToolService CreateService(HttpMessageHandler handler, IIntegrationResolver integrationResolver, IJiraTextContentConverter contentConverter)
    {
        var httpClientFactory = Substitute.For<IHttpClientFactory>();
        var httpClient = new HttpClient(handler);
        httpClientFactory.CreateClient(Arg.Any<string>()).Returns(httpClient);

        var credentialService = Substitute.For<ICredentialEncryptionService>();
        credentialService.Decrypt(Arg.Any<string>()).Returns("test-token");

        var loggerFactory = Substitute.For<ILoggerFactory>();
        var apiClientFactory = new JiraApiClientFactory(httpClientFactory, credentialService, loggerFactory);
        var richContentBuilder = Substitute.For<IJiraRichContentBuilder>();

        return new JiraToolService(apiClientFactory, integrationResolver, Logger, contentConverter, richContentBuilder);
    }

    private static HttpResponseMessage CreateJsonResponse(string content, HttpStatusCode statusCode = HttpStatusCode.OK)
    {
        return new HttpResponseMessage(statusCode)
        {
            Content = new StringContent(content, Encoding.UTF8, "application/json")
        };
    }

    private sealed class StubJiraHttpMessageHandler : HttpMessageHandler
    {
        private readonly Func<HttpRequestMessage, HttpResponseMessage> _handler;

        public StubJiraHttpMessageHandler(Func<HttpRequestMessage, HttpResponseMessage> handler)
        {
            _handler = handler;
        }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            return Task.FromResult(_handler(request));
        }
    }
}
