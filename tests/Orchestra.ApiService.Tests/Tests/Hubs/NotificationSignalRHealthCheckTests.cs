using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Orchestra.ApiService.HealthChecks;
using Orchestra.Infrastructure.Hubs;
using StackExchange.Redis;

namespace Orchestra.ApiService.Tests.Tests.Hubs;

public class NotificationSignalRHealthCheckTests
{
    [Fact]
    public async Task CheckHealthAsync_WhenHubContextIsNoOp_ReturnsUnhealthy()
    {
        var check = CreateCheck(new NoOpHubContext<NotificationHub>(), redisConnected: true);

        var result = await check.CheckHealthAsync(new HealthCheckContext());

        Assert.Equal(HealthStatus.Unhealthy, result.Status);
        Assert.Equal(typeof(NoOpHubContext<NotificationHub>).Name, result.Data["hubContextType"]);
        Assert.Equal(true, result.Data["redisConnected"]);
    }

    [Fact]
    public async Task CheckHealthAsync_WhenRedisIsDisconnected_ReturnsUnhealthy()
    {
        var check = CreateCheck(Substitute.For<IHubContext<NotificationHub>>(), redisConnected: false);

        var result = await check.CheckHealthAsync(new HealthCheckContext());

        Assert.Equal(HealthStatus.Unhealthy, result.Status);
        Assert.Equal(false, result.Data["redisConnected"]);
    }

    [Fact]
    public async Task CheckHealthAsync_WhenHubAndRedisAreReady_ReturnsHealthy()
    {
        var lifetimeManager = Substitute.For<HubLifetimeManager<NotificationHub>>();
        var check = CreateCheck(
            Substitute.For<IHubContext<NotificationHub>>(),
            redisConnected: true,
            lifetimeManager);

        var result = await check.CheckHealthAsync(new HealthCheckContext());

        Assert.Equal(HealthStatus.Healthy, result.Status);
        Assert.Equal(lifetimeManager.GetType().Name, result.Data["hubLifetimeManagerType"]);
        Assert.Equal(true, result.Data["redisConnected"]);
    }

    private static NotificationSignalRHealthCheck CreateCheck(
        IHubContext<NotificationHub> hubContext,
        bool redisConnected,
        HubLifetimeManager<NotificationHub>? lifetimeManager = null)
    {
        var redis = Substitute.For<IConnectionMultiplexer>();
        redis.IsConnected.Returns(redisConnected);
        return new NotificationSignalRHealthCheck(
            hubContext,
            lifetimeManager ?? Substitute.For<HubLifetimeManager<NotificationHub>>(),
            redis);
    }
}
