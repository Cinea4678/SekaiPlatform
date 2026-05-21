using SekaiPlatform.Database;

namespace SekaiPlatform.ClaimService.Claiming;

/// <summary>
/// Provides the fixed claiming role catalog used by task management and Demo generation.
/// </summary>
internal static class ClaimRoleCatalog
{
    private static readonly ClaimRoleDefinition[] Roles =
    [
        new(ClaimRoleKeys.TranslationApproval, "翻译（合意）", 1),
        new(ClaimRoleKeys.Proofreading, "校对", 2),
        new(ClaimRoleKeys.Timing, "时轴", 3),
        new(ClaimRoleKeys.TimingReview, "轴校", 4),
        new(ClaimRoleKeys.Typesetting, "嵌字", 5)
    ];

    /// <summary>
    /// Gets the complete role catalog in display order.
    /// </summary>
    public static IReadOnlyList<ClaimRoleDefinition> All => Roles;

    /// <summary>
    /// Checks whether a role key is part of the fixed claiming role catalog.
    /// </summary>
    /// <param name="roleKey">The role key to check.</param>
    /// <returns>True when the key is supported.</returns>
    public static bool IsValidRoleKey(string roleKey)
    {
        return Roles.Any(role => role.Key == roleKey);
    }

    /// <summary>
    /// Selects catalog roles by requested key while preserving catalog display order.
    /// </summary>
    /// <param name="roleKeys">The requested role keys.</param>
    /// <param name="roles">The resolved roles when validation succeeds.</param>
    /// <returns>True when the set is non-empty, unique, and valid.</returns>
    public static bool TrySelectRoles(
        IReadOnlyList<string>? roleKeys,
        out IReadOnlyList<ClaimRoleDefinition> roles)
    {
        roles = [];
        if (roleKeys is null || roleKeys.Count is < 1 or > 5)
        {
            return false;
        }

        var normalized = roleKeys
            .Select(roleKey => roleKey.Trim())
            .ToArray();
        if (normalized.Any(string.IsNullOrWhiteSpace)
            || normalized.Distinct(StringComparer.Ordinal).Count() != normalized.Length
            || normalized.Any(roleKey => !IsValidRoleKey(roleKey)))
        {
            return false;
        }

        var selected = normalized.ToHashSet(StringComparer.Ordinal);
        roles = Roles
            .Where(role => selected.Contains(role.Key))
            .ToArray();
        return true;
    }

    /// <summary>
    /// Finds the fixed catalog definition for one role key.
    /// </summary>
    /// <param name="roleKey">The role key to resolve.</param>
    /// <returns>The matching role definition.</returns>
    public static ClaimRoleDefinition GetRequired(string roleKey)
    {
        return Roles.Single(role => role.Key == roleKey);
    }
}

/// <summary>
/// Describes one fixed claiming role available under a task.
/// </summary>
/// <param name="Key">The stable API role key.</param>
/// <param name="Label">The user-facing role label.</param>
/// <param name="SortOrder">The stable display order.</param>
internal sealed record ClaimRoleDefinition(string Key, string Label, int SortOrder);
