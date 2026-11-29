using System.Text.Json.Serialization;

namespace NutritionApi.Pagination;

/// <summary>Cursor-paginated response. Cursors are opaque base64 of "sortkey|id".</summary>
public class CursorPage<T>
{
    public List<T> Items { get; set; } = new();
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? NextCursor { get; set; }
    public bool HasMore { get; set; }
}

public static class CursorPaging
{
    public static string Encode(DateTime at, Guid id) =>
        Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes($"{at:O}|{id}"));

    public static string Encode(string sortKey, Guid id) =>
        Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes($"{sortKey}|{id}"));

    public static (DateTime At, Guid Id)? DecodeDateTime(string? cursor)
    {
        var p = DecodeParts(cursor);
        if (p is null) return null;
        return (DateTime.Parse(p.Value.At, null, System.Globalization.DateTimeStyles.RoundtripKind), p.Value.Id);
    }

    public static (string Key, Guid Id)? DecodeString(string? cursor) => DecodeParts(cursor);

    private static (string At, Guid Id)? DecodeParts(string? cursor)
    {
        if (string.IsNullOrEmpty(cursor)) return null;
        try
        {
            var s = System.Text.Encoding.UTF8.GetString(Convert.FromBase64String(cursor));
            var i = s.LastIndexOf('|');
            return (s[..i], Guid.Parse(s[(i + 1)..]));
        }
        catch { return null; }
    }

    /// <summary>Pages an IQueryable already ordered by (sortKey desc, id desc).</summary>
    public static CursorPage<T> Page<T, TKey>(IReadOnlyList<T> all, string? cursor, int limit,
        Func<T, TKey> keyOf, Func<T, Guid> idOf, Func<TKey, string> keyStr, bool desc = true)
    {
        var items = all;
        if (DecodeParts(cursor) is { } d)
        {
            items = items.Where(e =>
            {
                var k = keyStr(keyOf(e));
                var cmp = string.CompareOrdinal(k, d.At);
                return desc ? (cmp < 0 || (cmp == 0 && idOf(e).CompareTo(d.Id) < 0))
                            : (cmp > 0 || (cmp == 0 && idOf(e).CompareTo(d.Id) > 0));
            }).ToList();
        }
        var page = items.Take(limit + 1).ToList();
        var hasMore = page.Count > limit;
        var result = page.Take(limit).ToList();
        return new CursorPage<T>
        {
            Items = result,
            HasMore = hasMore,
            NextCursor = hasMore && result.Count > 0 ? Encode(keyStr(keyOf(result[^1])), idOf(result[^1])) : null,
        };
    }
}
