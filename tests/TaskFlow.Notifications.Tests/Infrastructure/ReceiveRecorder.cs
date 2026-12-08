using System.Collections.Concurrent;
using MassTransit;

namespace TaskFlow.Notifications.Tests.Infrastructure;

/// <summary>
/// Counts, per transport message id, what the receive endpoints did with each delivery: how many deliveries FINISHED
/// (after the whole receive pipeline: retries, inbox transaction committed, message acknowledged or moved to the error
/// queue), how many were ACKNOWLEDGED as consumed, and how many times consuming them FAULTED.
/// </summary>
/// <remarks>
/// The harness's own "consumed" list is not precise enough for idempotency tests: it is keyed by message id (a second
/// consumption of the same id is not recorded separately), it is recorded before the inbox transaction commits, and a
/// delivery skipped by the inbox does not appear at all. "Acknowledged" is reported by the EF inbox middleware once its
/// transaction is done, for a first delivery as well as for a duplicate it skipped. When retries are exhausted the
/// message goes to the error queue and the receive still completes, so faults are counted where they happen.
/// </remarks>
public sealed class ReceiveRecorder : IReceiveObserver
{
    private readonly ConcurrentDictionary<Guid, int> _finished = new();
    private readonly ConcurrentDictionary<Guid, int> _acknowledged = new();
    private readonly ConcurrentDictionary<Guid, int> _faults = new();

    public int Finished(Guid messageId) => _finished.GetValueOrDefault(messageId);

    public int Acknowledged(Guid messageId) => _acknowledged.GetValueOrDefault(messageId);

    public int Faults(Guid messageId) => _faults.GetValueOrDefault(messageId);

    public Task PreReceive(ReceiveContext context) => Task.CompletedTask;

    public Task PostReceive(ReceiveContext context)
    {
        Increment(_finished, context.GetMessageId());
        return Task.CompletedTask;
    }

    public Task PostConsume<T>(ConsumeContext<T> context, TimeSpan duration, string consumerType)
        where T : class
    {
        Increment(_acknowledged, context.MessageId);
        return Task.CompletedTask;
    }

    public Task ConsumeFault<T>(ConsumeContext<T> context, TimeSpan duration, string consumerType, Exception exception)
        where T : class
    {
        Increment(_faults, context.MessageId);
        return Task.CompletedTask;
    }

    public Task ReceiveFault(ReceiveContext context, Exception exception)
    {
        Increment(_finished, context.GetMessageId());
        return Task.CompletedTask;
    }

    private static void Increment(ConcurrentDictionary<Guid, int> counts, Guid? messageId)
    {
        if (messageId is { } id)
        {
            counts.AddOrUpdate(id, 1, (_, count) => count + 1);
        }
    }
}
