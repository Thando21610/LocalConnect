namespace LocalConnect.Application.Common;

/// <summary>Expected failures that the API turns into Problem Details responses.</summary>
public sealed class AppException(int status, string message, IDictionary<string, string[]>? errors = null)
    : Exception(message)
{
    public int Status { get; } = status;
    public IDictionary<string, string[]>? Errors { get; } = errors;

    public static AppException BadRequest(string message) => new(400, message);
    public static AppException Unauthorized(string message) => new(401, message);
    public static AppException Forbidden(string message) => new(403, message);
    public static AppException NotFound(string what) => new(404, $"{what} was not found.");
    public static AppException Conflict(string message) => new(409, message);
}

public sealed class Validator
{
    private readonly Dictionary<string, string[]> _errors = [];

    public Validator Check(bool ok, string field, string message)
    {
        if (!ok)
            _errors.TryAdd(field, [message]);
        return this;
    }

    public Validator Text(string? value, string field, int min, int max)
    {
        var length = value?.Trim().Length ?? 0;
        return Check(length >= min && length <= max, field, $"Must be between {min} and {max} characters.");
    }

    public Validator Optional(string? value, string field, int max) =>
        Check((value?.Trim().Length ?? 0) <= max, field, $"Must be at most {max} characters.");

    public void ThrowIfInvalid()
    {
        if (_errors.Count > 0)
            throw new AppException(400, "Some fields are invalid.", _errors);
    }
}

public sealed record Page<T>(IReadOnlyList<T> Items, int PageNumber, int PageSize, int Total);

public static class Paging
{
    public static (int Page, int Size) Normalize(int? page, int? size) =>
        (Math.Clamp(page ?? 1, 1, 10_000), Math.Clamp(size ?? 20, 1, 100));
}

public static class Clean
{
    public static string? Trimmed(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    /// <summary>Escapes LIKE wildcards so user search text is matched literally.</summary>
    public static string Contains(string value) =>
        "%" + value.Trim().Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_") + "%";
}
