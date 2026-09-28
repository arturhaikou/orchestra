using System.Diagnostics.Metrics;
using Microsoft.Extensions.Diagnostics.Metrics;
using Orchestra.Infrastructure.Services;

namespace Orchestra.Infrastructure.Tests.Services;

public class NotificationMetricsTests
{
    [Fact]
    public void Metrics_RecordConnectionAndNotificationMeasurementsWithBoundedTags()
    {
        using var meter = new Meter(NotificationMetrics.MeterName);
        var meterFactory = Substitute.For<IMeterFactory>();
        meterFactory.Create(Arg.Any<MeterOptions>()).Returns(meter);

        var measurements = new List<(string Name, long Value, KeyValuePair<string, object?>[] Tags)>();
        var durationMeasurements = new List<(string Name, double Value, KeyValuePair<string, object?>[] Tags)>();
        using var listener = new MeterListener();
        listener.InstrumentPublished = (instrument, meterListener) =>
        {
            if (instrument.Meter.Name == NotificationMetrics.MeterName)
                meterListener.EnableMeasurementEvents(instrument);
        };
        listener.SetMeasurementEventCallback<long>((instrument, value, tags, _) =>
            measurements.Add((instrument.Name, value, tags.ToArray())));
        listener.SetMeasurementEventCallback<double>((instrument, value, tags, _) =>
            durationMeasurements.Add((instrument.Name, value, tags.ToArray())));
        listener.Start();

        var metrics = new NotificationMetrics(meterFactory);
        metrics.ConnectionOpened();
        metrics.GroupJoinFailed("workspace", "unauthorized");
        metrics.NotificationSendAttempted("WorkflowStepStarted");
        metrics.NotificationSendFailed("WorkflowStepStarted");
        metrics.NotificationSendCompleted("WorkflowStepStarted", 12.5);
        listener.RecordObservableInstruments();
        metrics.ConnectionClosed(hasError: false);

        Assert.Contains(measurements, measurement =>
            measurement.Name == "signalr.connections.active" && measurement.Value == 1);
        Assert.Contains(measurements, measurement =>
            measurement.Name == "signalr.connections.opened" && measurement.Value == 1);
        Assert.Contains(measurements, measurement =>
            measurement.Name == "signalr.connections.closed" &&
            measurement.Value == 1 &&
            measurement.Tags.Single().Value.Equals("clean"));
        Assert.Contains(measurements, measurement =>
            measurement.Name == "signalr.group.join.failures" &&
            measurement.Value == 1 &&
            measurement.Tags.ToDictionary(tag => tag.Key, tag => tag.Value).Count == 2 &&
            measurement.Tags.Single(tag => tag.Key == "group.kind").Value.Equals("workspace") &&
            measurement.Tags.Single(tag => tag.Key == "failure.reason").Value.Equals("unauthorized"));
        Assert.Contains(measurements, measurement =>
            measurement.Name == "signalr.notification.send.attempts" &&
            measurement.Value == 1 &&
            measurement.Tags.Single().Value.Equals("WorkflowStepStarted"));
        Assert.Contains(measurements, measurement =>
            measurement.Name == "signalr.notification.send.failures" &&
            measurement.Value == 1 &&
            measurement.Tags.Single().Value.Equals("WorkflowStepStarted"));
        Assert.Contains(durationMeasurements, measurement =>
            measurement.Name == "signalr.notification.send.duration" &&
            measurement.Value == 12.5 &&
            measurement.Tags.Single().Value.Equals("WorkflowStepStarted"));
    }
}
