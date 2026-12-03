using System.Globalization;
using System.Text.RegularExpressions;

namespace Reparo.Web.Infrastructure;

/// <summary>Helpers for hand-written SQL. Values always travel as parameters; these only shape text.</summary>
public static partial class SqlText
{
    /// <summary>The SQL as it was sent, for the "Ver SQL" panels: the values show as @p0, @p1…, never inline.</summary>
    public static string Show(FormattableString sql) =>
        string.Format(CultureInfo.InvariantCulture, sql.Format, [.. Enumerable.Range(0, sql.ArgumentCount).Select(i => (object)$"@p{i}")]);

    /// <summary>A LIKE pattern for "contains", with the user's %, _ and [ taken literally (use with ESCAPE N'\').</summary>
    public static string LikeContains(string text) => "%" + LikeSpecial().Replace(text, @"\$0") + "%";

    [GeneratedRegex(@"[\\%_\[]")]
    private static partial Regex LikeSpecial();
}
