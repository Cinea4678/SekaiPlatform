using System.Collections.Concurrent;

namespace SekaiPlatform.ClaimService.Claiming;

/// <summary>
/// Coordinates HTTP claim requests waiting for their queued attempt decision.
/// </summary>
internal sealed class ClaimAttemptCompletionRegistry
{
    private readonly ConcurrentDictionary<long, TaskCompletionSource<ClaimSubmitResponse>> waiters = new();

    /// <summary>
    /// Registers one HTTP waiter before its attempt is placed on the queue.
    /// </summary>
    public ClaimAttemptWaitRegistration Register(long attemptId)
    {
        var completion = new TaskCompletionSource<ClaimSubmitResponse>(
            TaskCreationOptions.RunContinuationsAsynchronously);
        waiters[attemptId] = completion;
        return new ClaimAttemptWaitRegistration(attemptId, completion.Task, this);
    }

    /// <summary>
    /// Completes the HTTP waiter for an attempt when the consumer finishes the decision.
    /// </summary>
    public void Complete(long attemptId, ClaimSubmitResponse response)
    {
        if (waiters.TryRemove(attemptId, out var completion))
        {
            completion.TrySetResult(response);
        }
    }

    private void Remove(long attemptId)
    {
        waiters.TryRemove(attemptId, out _);
    }

    /// <summary>
    /// Represents a registered HTTP wait and removes it when disposed.
    /// </summary>
    public sealed class ClaimAttemptWaitRegistration(
        long attemptId,
        Task<ClaimSubmitResponse> task,
        ClaimAttemptCompletionRegistry registry) : IDisposable
    {
        /// <summary>
        /// Gets the task completed by the queue consumer.
        /// </summary>
        public Task<ClaimSubmitResponse> Task { get; } = task;

        /// <inheritdoc />
        public void Dispose()
        {
            registry.Remove(attemptId);
        }
    }
}
