using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Orchestra.Infrastructure.Hubs;
using StackExchange.Redis;

namespace Orchestra.ApiService.HealthChecks;

public sealed class NotificationSignalRHealthCheck : IHealthCheck
{
    private readonly IHubContext<NotificationHub> _hubContext;
    private readonly HubLifetimeManager<NotificationHub> _lifetimeManager;
    private readonly IConnectionMultiplexer _redis;

    public NotificationSignalRHealthCheck(
        IHubContext<NotificationHub> hubContext,
        HubLifetimeManager<NotificationHub> lifetimeManager,
        IConnectionMultiplexer redis)
    {
        _hubContext = hubContext;
        _lifetimeManager = lifetimeManager;
        _redis = redis;
    }

    public Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context,
        CancellationToken cancellationToken = default)
    {
        var hubContextType = _hubContext.GetType().Name;
        var lifetimeManagerType = _lifetimeManager.GetType().Name;
        var redisConnected = _redis.IsConnected;
        var data = new Dictionary<string, object>
        {
            ["hubContextType"] = hubContextType,
            ["hubLifetimeManagerType"] = lifetimeManagerType,
            ["redisConnected"] = redisConnected
        };

        if (_hubContext is NoOpHubContext<NotificationHub> || !redisConnected)
        {
            return Task.FromResult(HealthCheckResult.Unhealthy(
                "SignalR notification infrastructure is unavailable.",
                data: data));
        }

        return Task.FromResult(HealthCheckResult.Healthy(
            "SignalR notification infrastructure is ready.",
            data));
    }
}
