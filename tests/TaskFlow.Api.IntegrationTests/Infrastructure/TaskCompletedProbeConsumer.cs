using MassTransit;
using TaskFlow.Contracts;

namespace TaskFlow.Api.IntegrationTests.Infrastructure;

/// <summary>
/// Test-only subscriber of <see cref="TaskCompletedIntegrationEvent"/>. It does nothing itself: subscribing gives the
/// message a receive endpoint, so the test harness records every event that the outbox actually delivered.
/// </summary>
public sealed class TaskCompletedProbeConsumer : IConsumer<TaskCompletedIntegrationEvent>
{
    public Task Consume(ConsumeContext<TaskCompletedIntegrationEvent> context) => Task.CompletedTask;
}
