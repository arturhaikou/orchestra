using System.Diagnostics;
using System.Diagnostics.Metrics;

namespace Orchestra.Infrastructure.Services;

public interface INotificationMetrics
{
    void ConnectionOpened();
    void ConnectionClosed(bool hasError);
    void GroupJoinFailed(string groupKind, string failureReason);
    void NotificationSendAttempted(string eventName);
    void NotificationSendFailed(string eventName);
    void NotificationSendCompleted(string eventName, double durationMilliseconds);
}

public sealed class NotificationMetrics : INotificationMetrics
{
    public const string MeterName = "orchestra.notification.metrics";

    private readonly Counter<long> _connectionsOpened;
    private readonly Counter<long> _connectionsClosed;
    private readonly Counter<long> _groupJoinFailures;
    private readonly Counter<long> _notificationSendAttempts;
    private readonly Counter<long> _notificationSendFailures;
    private readonly Histogram<double> _notificationSendDuration;
    private long _activeConnections;

    public NotificationMetrics(IMeterFactory meterFactory)
    {
        var meter = meterFactory.Create(MeterName);
        _connectionsOpened = meter.CreateCounter<long>(
            "signalr.connections.opened", "connections", "SignalR connections established");
        _connectionsClosed = meter.CreateCounter<long>(
            "signalr.connections.closed", "connections", "SignalR connections closed");
        _groupJoinFailures = meter.CreateCounter<long>(
            "signalr.group.join.failures", "failures", "SignalR group join failures");
        _notificationSendAttempts = meter.CreateCounter<long>(
            "signalr.notification.send.attempts", "sends", "SignalR notification send attempts");
        _notificationSendFailures = meter.CreateCounter<long>(
            "signalr.notification.send.failures", "failures", "SignalR notification send failures");
        _notificationSendDuration = meter.CreateHistogram<double>(
            "signalr.notification.send.duration", "ms", "SignalR notification send duration");
        meter.CreateObservableGauge(
            "signalr.connections.active",
            () => Interlocked.Read(ref _activeConnections),
            "connections",
            "Active SignalR connections on this API instance");
    }

    public void ConnectionOpened()
    {
        Interlocked.Increment(ref _activeConnections);
        _connectionsOpened.Add(1);
    }

    public void ConnectionClosed(bool hasError)
    {
        Interlocked.Decrement(ref _activeConnections);
        _connectionsClosed.Add(
            1,
            new TagList { { "outcome", hasError ? "error" : "clean" } });
    }

    public void GroupJoinFailed(string groupKind, string failureReason) =>
        _groupJoinFailures.Add(
            1,
            new TagList
            {
                { "group.kind", groupKind },
                { "failure.reason", failureReason }
            });

    public void NotificationSendAttempted(string eventName) =>
        _notificationSendAttempts.Add(1, new TagList { { "event.name", eventName } });

    public void NotificationSendFailed(string eventName) =>
        _notificationSendFailures.Add(1, new TagList { { "event.name", eventName } });

    public void NotificationSendCompleted(string eventName, double durationMilliseconds) =>
        _notificationSendDuration.Record(
            durationMilliseconds,
            new TagList { { "event.name", eventName } });
}
