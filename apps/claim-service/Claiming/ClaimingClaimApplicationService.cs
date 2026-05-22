using System.Globalization;
using System.Net;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using SekaiPlatform.Database;
using SekaiPlatform.Shared.Web.Context;
using SekaiPlatform.Shared.Web.Http;

namespace SekaiPlatform.ClaimService.Claiming;

/// <summary>
/// Handles claim submission, queue persistence, and serialized role assignment decisions.
/// </summary>
internal sealed class ClaimingClaimApplicationService(
    SekaiPlatformDbContext dbContext,
    ICurrentRequestContextAccessor contextAccessor,
    IClaimAttemptQueue queue,
    ClaimAttemptCompletionRegistry completionRegistry,
    IClaimCaptchaVerifier captchaVerifier,
    IOptions<ClaimQueueOptions> queueOptions)
{
    private static readonly JsonSerializerOptions MetadataSerializerOptions = new(JsonSerializerDefaults.Web);

    /// <summary>
    /// Persists a claim attempt, enqueues it, and waits briefly for the single consumer decision.
    /// </summary>
    public async Task<IResult> SubmitClaimAsync(
        long claimTaskId,
        ClaimSubmitRequest? request,
        HttpContext httpContext,
        CancellationToken cancellationToken)
    {
        var requestContext = contextAccessor.GetCurrent();
        if (requestContext.UserId is null || requestContext.TenantId is null)
        {
            return Forbidden();
        }

        if (!TryValidateSubmitRequest(request, out var input, out var validationError))
        {
            return BadRequest(validationError);
        }

        if (!await EnsureCurrentMemberAsync(
                requestContext.TenantId.Value,
                requestContext.UserId.Value,
                cancellationToken))
        {
            return Forbidden();
        }

        var persistResult = await PersistPendingAttemptAsync(
            claimTaskId,
            requestContext,
            input,
            httpContext,
            cancellationToken);
        if (persistResult.Error is not null)
        {
            return persistResult.Error;
        }

        using var waitRegistration = completionRegistry.Register(persistResult.AttemptId);
        try
        {
            await queue.EnqueueAsync(persistResult.AttemptId, input.CaptchaVerifyParam, cancellationToken);
        }
        catch
        {
            await MarkAttemptInvalidAsync(persistResult.AttemptId, "抢活队列暂不可用。", cancellationToken);
            return ClaimingEndpointResults.Error(
                contextAccessor,
                StatusCodes.Status500InternalServerError,
                "抢活队列暂不可用。");
        }

        try
        {
            var response = await waitRegistration.Task.WaitAsync(queueOptions.Value.HttpWaitTimeout, cancellationToken);
            return Results.Json(response);
        }
        catch (TimeoutException)
        {
            return Results.Json(
                new ClaimSubmitResponse(
                    ClaimAttemptResults.Pending,
                    claimTaskId,
                    persistResult.AttemptId,
                    null,
                    null,
                    DateTimeOffset.UtcNow),
                statusCode: StatusCodes.Status202Accepted);
        }
    }

    /// <summary>
    /// Re-enqueues persisted pending attempts during consumer startup recovery.
    /// </summary>
    public async Task EnqueuePersistedPendingAttemptsAsync(CancellationToken cancellationToken)
    {
        var pendingAttemptIds = await dbContext.ClaimAttempts
            .AsNoTracking()
            .Where(attempt => attempt.Result == ClaimAttemptResults.Pending)
            .OrderBy(attempt => attempt.ReceivedAt)
            .ThenBy(attempt => attempt.ArrivalSequence)
            .ThenBy(attempt => attempt.Id)
            .Select(attempt => attempt.Id)
            .ToArrayAsync(cancellationToken);

        foreach (var attemptId in pendingAttemptIds)
        {
            await queue.EnqueueAsync(attemptId, null, cancellationToken);
        }
    }

    /// <summary>
    /// Decides the earliest pending attempt for the queued task and returns the processed response.
    /// </summary>
    public async Task<ClaimDecisionOutcome> DecideAttemptAsync(
        long attemptId,
        string? captchaVerifyParam,
        CancellationToken cancellationToken)
    {
        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);
        var attempt = await dbContext.ClaimAttempts
            .SingleOrDefaultAsync(item => item.Id == attemptId, cancellationToken);
        if (attempt is null)
        {
            throw new InvalidOperationException($"Claim attempt {attemptId} no longer exists.");
        }

        await ClaimingAdvisoryLocks.AcquireTaskLockAsync(
            dbContext,
            attempt.TenantId,
            attempt.TaskId,
            cancellationToken);
        if (attempt.Result != ClaimAttemptResults.Pending)
        {
            await transaction.CommitAsync(cancellationToken);
            return ClaimDecisionOutcome.Completed(
                attemptId,
                attempt.Id,
                await BuildSubmitResponseAsync(attempt.Id, cancellationToken));
        }

        var earliestPendingAttemptId = await dbContext.ClaimAttempts
            .Where(item =>
                item.TenantId == attempt.TenantId
                && item.TaskId == attempt.TaskId
                && item.Result == ClaimAttemptResults.Pending)
            .OrderBy(item => item.ArrivalSequence)
            .ThenBy(item => item.ReceivedAt)
            .ThenBy(item => item.Id)
            .Select(item => item.Id)
            .FirstAsync(cancellationToken);
        if (earliestPendingAttemptId != attempt.Id)
        {
            await transaction.CommitAsync(cancellationToken);
            return ClaimDecisionOutcome.Requeue(attemptId);
        }

        var task = await dbContext.ClaimTasks
            .SingleOrDefaultAsync(item =>
                item.Id == attempt.TaskId
                && item.TenantId == attempt.TenantId
                && item.DeletedAt == null,
                cancellationToken);
        var choices = await dbContext.ClaimAttemptChoices
            .Where(choice => choice.AttemptId == attempt.Id)
            .OrderBy(choice => choice.PreferenceOrder)
            .ThenBy(choice => choice.Id)
            .ToArrayAsync(cancellationToken);
        var now = DateTimeOffset.UtcNow;

        if (!await EnsureCurrentMemberAsync(attempt.TenantId, attempt.UserId, cancellationToken))
        {
            FinalizeTaskLevelFailure(attempt, choices, ClaimAttemptResults.Forbidden, now, "用户不再是当前租户 active 成员。");
        }
        else if (task is null)
        {
            FinalizeTaskLevelFailure(attempt, choices, ClaimAttemptResults.InvalidRequest, now, "抢活任务不存在或已删除。");
        }
        else if (task.Status == ClaimTaskStatuses.Cancelled)
        {
            FinalizeTaskLevelFailure(attempt, choices, ClaimAttemptResults.Cancelled, now, "任务已取消。");
        }
        else if (task.Status != ClaimTaskStatuses.Published)
        {
            FinalizeTaskLevelFailure(attempt, choices, ClaimAttemptResults.InvalidRequest, now, "任务当前状态不可抢活。");
        }
        else if (task.UnlockAt > attempt.ReceivedAt)
        {
            FinalizeTaskLevelFailure(attempt, choices, ClaimAttemptResults.NotUnlocked, now, "任务尚未到达解锁时间。");
        }
        else
        {
            var captcha = await captchaVerifier.VerifyAsync(
                new ClaimCaptchaVerificationInput(
                    attempt.Id,
                    attempt.TenantId,
                    attempt.TaskId,
                    attempt.UserId,
                    captchaVerifyParam,
                    attempt.ClientIp,
                    attempt.TraceId),
                cancellationToken);
            attempt.CaptchaRequestId = captcha.RequestId;
            attempt.CaptchaCode = captcha.Code;
            attempt.CaptchaVerifyCode = captcha.VerifyCode;
            attempt.CaptchaCertifyId = captcha.CertifyId;

            if (!captcha.Succeeded)
            {
                FinalizeTaskLevelFailure(
                    attempt,
                    choices,
                    ClaimAttemptResults.CaptchaFailed,
                    now,
                    captcha.DiagnosticSummary);
            }
            else
            {
                await DecideRoleChoicesAsync(attempt, choices, now, captcha.DiagnosticSummary, cancellationToken);
            }
        }

        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return ClaimDecisionOutcome.Completed(
            attemptId,
            attempt.Id,
            await BuildSubmitResponseAsync(attempt.Id, cancellationToken));
    }

    private async Task<PendingAttemptResult> PersistPendingAttemptAsync(
        long claimTaskId,
        CurrentRequestContext requestContext,
        ValidatedClaimInput input,
        HttpContext httpContext,
        CancellationToken cancellationToken)
    {
        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);
        await ClaimingAdvisoryLocks.AcquireTaskLockAsync(
            dbContext,
            requestContext.TenantId!.Value,
            claimTaskId,
            cancellationToken);

        var task = await dbContext.ClaimTasks
            .SingleOrDefaultAsync(item =>
                item.Id == claimTaskId
                && item.TenantId == requestContext.TenantId.Value
                && item.DeletedAt == null
                && item.Status != ClaimTaskStatuses.Draft,
                cancellationToken);
        if (task is null)
        {
            return PendingAttemptResult.WithError(NotFound());
        }

        var now = DateTimeOffset.UtcNow;
        if (task.IsDemo && ClaimDemoMaintenance.IsExpired(task.UnlockAt, now))
        {
            task.DeletedAt = now;
            task.UpdatedAt = now;
            await dbContext.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return PendingAttemptResult.WithError(NotFound());
        }

        var roleIds = input.RoleChoices.Select(choice => choice.TaskRoleId).ToArray();
        var validRoleCount = await dbContext.ClaimTaskRoles.CountAsync(
            role =>
                role.TenantId == requestContext.TenantId.Value
                && role.TaskId == claimTaskId
                && roleIds.Contains(role.Id),
            cancellationToken);
        if (validRoleCount != roleIds.Length)
        {
            return PendingAttemptResult.WithError(BadRequest("职能志愿无效。"));
        }

        var arrivalSequence = await dbContext.ClaimAttempts
            .Where(attempt =>
                attempt.TenantId == requestContext.TenantId.Value
                && attempt.TaskId == claimTaskId)
            .Select(attempt => (long?)attempt.ArrivalSequence)
            .MaxAsync(cancellationToken) ?? 0;
        if (!TryResolveReceivedAt(httpContext, out var receivedAt))
        {
            return PendingAttemptResult.WithError(BadRequest("请求到达时间无效。"));
        }
        var attempt = new ClaimAttempt
        {
            TenantId = requestContext.TenantId.Value,
            TaskId = claimTaskId,
            UserId = requestContext.UserId!.Value,
            ReceivedAt = receivedAt,
            ArrivalSequence = arrivalSequence + 1,
            Result = ClaimAttemptResults.Pending,
            ClientIp = ResolveClientIp(httpContext),
            TraceId = requestContext.TraceId,
            ClientTimeOffsetMs = input.ClientTimeOffsetMs,
            Metadata = CreateMetadata("抢活请求已入队，等待单线程消费者判定。"),
            CreatedAt = now
        };
        dbContext.ClaimAttempts.Add(attempt);
        await dbContext.SaveChangesAsync(cancellationToken);

        foreach (var choice in input.RoleChoices)
        {
            dbContext.ClaimAttemptChoices.Add(new ClaimAttemptChoice
            {
                TenantId = requestContext.TenantId.Value,
                AttemptId = attempt.Id,
                TaskId = claimTaskId,
                TaskRoleId = choice.TaskRoleId,
                PreferenceOrder = choice.PreferenceOrder,
                Result = ClaimAttemptChoiceResults.Pending,
                CreatedAt = now
            });
        }

        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return PendingAttemptResult.WithAttempt(attempt.Id);
    }

    private async Task DecideRoleChoicesAsync(
        ClaimAttempt attempt,
        IReadOnlyList<ClaimAttemptChoice> choices,
        DateTimeOffset now,
        string captchaDiagnosticSummary,
        CancellationToken cancellationToken)
    {
        var choiceRoleIds = choices.Select(choice => choice.TaskRoleId).ToArray();
        var assignedRoleIds = (await dbContext.ClaimAssignments
                .Where(assignment =>
                    assignment.TenantId == attempt.TenantId
                    && assignment.TaskId == attempt.TaskId
                    && choiceRoleIds.Contains(assignment.TaskRoleId)
                    && assignment.Status == ClaimAssignmentStatuses.Active)
                .Select(assignment => assignment.TaskRoleId)
                .ToArrayAsync(cancellationToken))
            .ToHashSet();

        ClaimAssignment? assignment = null;
        foreach (var choice in choices)
        {
            if (assignment is not null)
            {
                choice.Result = ClaimAttemptChoiceResults.SkippedAfterAssignment;
                continue;
            }

            if (assignedRoleIds.Contains(choice.TaskRoleId))
            {
                choice.Result = ClaimAttemptChoiceResults.AlreadyClaimed;
                continue;
            }

            assignment = new ClaimAssignment
            {
                TenantId = attempt.TenantId,
                TaskId = attempt.TaskId,
                TaskRoleId = choice.TaskRoleId,
                UserId = attempt.UserId,
                AttemptId = attempt.Id,
                AssignedAt = now,
                Status = ClaimAssignmentStatuses.Active,
                CreatedAt = now,
                UpdatedAt = now
            };
            dbContext.ClaimAssignments.Add(assignment);
            choice.Result = ClaimAttemptChoiceResults.Assigned;
            attempt.AssignedTaskRoleId = choice.TaskRoleId;
            attempt.Result = ClaimAttemptResults.Succeeded;
            attempt.DecidedAt = now;
            attempt.Metadata = CreateMetadata($"{captchaDiagnosticSummary} 命中第 {choice.PreferenceOrder.ToString(CultureInfo.InvariantCulture)} 志愿。");
        }

        if (assignment is null)
        {
            foreach (var choice in choices)
            {
                if (choice.Result == ClaimAttemptChoiceResults.Pending)
                {
                    choice.Result = ClaimAttemptChoiceResults.AlreadyClaimed;
                }
            }

            attempt.Result = ClaimAttemptResults.NoAvailableRole;
            attempt.DecidedAt = now;
            attempt.Metadata = CreateMetadata($"{captchaDiagnosticSummary} 所选职能均已被抢走。");
        }
    }

    private static void FinalizeTaskLevelFailure(
        ClaimAttempt attempt,
        IReadOnlyList<ClaimAttemptChoice> choices,
        string result,
        DateTimeOffset now,
        string diagnosticSummary)
    {
        attempt.Result = result;
        attempt.DecidedAt = now;
        attempt.Metadata = CreateMetadata(diagnosticSummary);
        foreach (var choice in choices)
        {
            choice.Result = ClaimAttemptChoiceResults.NotEvaluated;
        }
    }

    private async Task<ClaimSubmitResponse> BuildSubmitResponseAsync(
        long attemptId,
        CancellationToken cancellationToken)
    {
        var row = await (
                from attempt in dbContext.ClaimAttempts.AsNoTracking()
                join assignmentJoin in dbContext.ClaimAssignments.AsNoTracking() on attempt.Id equals assignmentJoin.AttemptId into assignments
                from assignment in assignments.DefaultIfEmpty()
                where attempt.Id == attemptId
                select new
                {
                    attempt.TaskId,
                    AttemptId = attempt.Id,
                    attempt.Result,
                    attempt.AssignedTaskRoleId,
                    AssignmentId = assignment == null ? (long?)null : assignment.Id
                })
            .SingleAsync(cancellationToken);

        return new ClaimSubmitResponse(
            row.Result,
            row.TaskId,
            row.AttemptId,
            row.AssignedTaskRoleId,
            row.AssignmentId,
            DateTimeOffset.UtcNow);
    }

    private async Task MarkAttemptInvalidAsync(
        long attemptId,
        string diagnosticSummary,
        CancellationToken cancellationToken)
    {
        var attempt = await dbContext.ClaimAttempts.SingleOrDefaultAsync(item => item.Id == attemptId, cancellationToken);
        if (attempt is null || attempt.Result != ClaimAttemptResults.Pending)
        {
            return;
        }

        var choices = await dbContext.ClaimAttemptChoices
            .Where(choice => choice.AttemptId == attemptId)
            .ToArrayAsync(cancellationToken);
        FinalizeTaskLevelFailure(
            attempt,
            choices,
            ClaimAttemptResults.InvalidRequest,
            DateTimeOffset.UtcNow,
            diagnosticSummary);
        await dbContext.SaveChangesAsync(cancellationToken);
    }

    /// <summary>
    /// Fails a pending attempt closed after repeated queue processing errors.
    /// </summary>
    public async Task<ClaimSubmitResponse?> FinalizeProcessingFailureAsync(
        long attemptId,
        string diagnosticSummary,
        CancellationToken cancellationToken)
    {
        var attempt = await dbContext.ClaimAttempts.SingleOrDefaultAsync(item => item.Id == attemptId, cancellationToken);
        if (attempt is null)
        {
            return null;
        }

        if (attempt.Result == ClaimAttemptResults.Pending)
        {
            var choices = await dbContext.ClaimAttemptChoices
                .Where(choice => choice.AttemptId == attemptId)
                .ToArrayAsync(cancellationToken);
            FinalizeTaskLevelFailure(
                attempt,
                choices,
                ClaimAttemptResults.InvalidRequest,
                DateTimeOffset.UtcNow,
                diagnosticSummary);
            await dbContext.SaveChangesAsync(cancellationToken);
        }

        return await BuildSubmitResponseAsync(attemptId, cancellationToken);
    }

    private async Task<bool> EnsureCurrentMemberAsync(
        long tenantId,
        long userId,
        CancellationToken cancellationToken)
    {
        return await dbContext.UserTenants.AnyAsync(
            membership =>
                membership.TenantId == tenantId
                && membership.UserId == userId
                && membership.Status == UserTenantStatuses.Active,
            cancellationToken);
    }

    private static bool TryValidateSubmitRequest(
        ClaimSubmitRequest? request,
        out ValidatedClaimInput input,
        out string error)
    {
        input = ValidatedClaimInput.Empty;
        error = string.Empty;
        if (request is null)
        {
            error = "请求体不能为空。";
            return false;
        }

        if (string.IsNullOrWhiteSpace(request.CaptchaVerifyParam))
        {
            error = "验证码参数不能为空。";
            return false;
        }

        if (request.RoleChoices is null || request.RoleChoices.Count is < 1 or > 5)
        {
            error = "职能志愿无效。";
            return false;
        }

        if (request.RoleChoices.Any(choice => choice.TaskRoleId <= 0 || choice.PreferenceOrder <= 0))
        {
            error = "职能志愿无效。";
            return false;
        }

        if (request.RoleChoices.Select(choice => choice.TaskRoleId).Distinct().Count() != request.RoleChoices.Count
            || request.RoleChoices.Select(choice => choice.PreferenceOrder).Distinct().Count() != request.RoleChoices.Count)
        {
            error = "职能志愿不能重复。";
            return false;
        }

        var orderedChoices = request.RoleChoices
            .OrderBy(choice => choice.PreferenceOrder)
            .ToArray();
        for (var index = 0; index < orderedChoices.Length; index++)
        {
            if (orderedChoices[index].PreferenceOrder != index + 1)
            {
                error = "志愿顺序必须从 1 连续递增。";
                return false;
            }
        }

        input = new ValidatedClaimInput(
            request.CaptchaVerifyParam,
            orderedChoices,
            request.ClientTimeOffsetMs);
        return true;
    }

    private static bool TryResolveReceivedAt(HttpContext httpContext, out DateTimeOffset receivedAt)
    {
        var raw = httpContext.Request.Headers[SekaiHeaders.ClaimReceivedAt].ToString();
        return DateTimeOffset.TryParse(
            raw,
            CultureInfo.InvariantCulture,
            DateTimeStyles.RoundtripKind,
            out receivedAt);
    }

    private static IPAddress? ResolveClientIp(HttpContext httpContext)
    {
        var raw = httpContext.Request.Headers[SekaiHeaders.ClientIp].ToString();
        return IPAddress.TryParse(raw, out var ipAddress) ? ipAddress : null;
    }

    private static string CreateMetadata(string diagnosticSummary)
    {
        return JsonSerializer.Serialize(new
        {
            diagnostic_summary = diagnosticSummary
        }, MetadataSerializerOptions);
    }

    private IResult BadRequest(string message)
    {
        return ClaimingEndpointResults.Error(contextAccessor, StatusCodes.Status400BadRequest, message);
    }

    private IResult Forbidden()
    {
        return ClaimingEndpointResults.Error(contextAccessor, StatusCodes.Status403Forbidden, "无权访问。");
    }

    private IResult NotFound()
    {
        return ClaimingEndpointResults.Error(contextAccessor, StatusCodes.Status404NotFound, "资源不存在。");
    }

    private sealed record ValidatedClaimInput(
        string? CaptchaVerifyParam,
        IReadOnlyList<ClaimSubmitRoleChoiceRequest> RoleChoices,
        long? ClientTimeOffsetMs)
    {
        public static readonly ValidatedClaimInput Empty = new(null, [], null);
    }

    private sealed record PendingAttemptResult(long AttemptId, IResult? Error)
    {
        public static PendingAttemptResult WithAttempt(long attemptId)
        {
            return new PendingAttemptResult(attemptId, null);
        }

    public static PendingAttemptResult WithError(IResult error)
        {
            return new PendingAttemptResult(0, error);
        }
    }
}

/// <summary>
/// Describes whether a dequeued queue item was decided or should be retried later.
/// </summary>
/// <param name="RequestedAttemptId">The attempt identifier carried by the dequeued queue item.</param>
/// <param name="ProcessedAttemptId">The attempt identifier decided under the task-level arrival sequence lock.</param>
/// <param name="Response">The public submit response for the processed attempt.</param>
/// <param name="ShouldRequeue">Whether the same queue item should be retried later.</param>
internal sealed record ClaimDecisionOutcome(
    long RequestedAttemptId,
    long? ProcessedAttemptId,
    ClaimSubmitResponse? Response,
    bool ShouldRequeue)
{
    /// <summary>
    /// Creates a completed queue decision.
    /// </summary>
    public static ClaimDecisionOutcome Completed(
        long requestedAttemptId,
        long processedAttemptId,
        ClaimSubmitResponse response)
    {
        return new ClaimDecisionOutcome(requestedAttemptId, processedAttemptId, response, false);
    }

    /// <summary>
    /// Creates an outcome that asks the worker to requeue this item because an earlier attempt must run first.
    /// </summary>
    public static ClaimDecisionOutcome Requeue(long requestedAttemptId)
    {
        return new ClaimDecisionOutcome(requestedAttemptId, null, null, true);
    }
}
