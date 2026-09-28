using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Orchestra.Infrastructure;
using Orchestra.Infrastructure.Hubs;

namespace Orchestra.ApiService.Tests.Tests.Hubs;

public class SignalRServiceRegistrationTests
{
    [Fact]
    public void AddInfrastructureServices_WhenSignalRIsRegisteredFirst_UsesRealHubContext()
    {
        var builder = Host.CreateApplicationBuilder();
        builder.Services.AddSignalR();
        builder.AddInfrastructureServices();

        using var host = builder.Build();
        using var scope = host.Services.CreateScope();

        var hubContext = scope.ServiceProvider.GetRequiredService<IHubContext<NotificationHub>>();

        Assert.IsNotType<NoOpHubContext<NotificationHub>>(hubContext);
    }
}
