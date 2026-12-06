using System.Text.RegularExpressions;
using BrickMind.Data.Sets;

namespace BrickMind.ApiService.Domain.Sets;

/// <summary>
/// Normalizza il numero di set inserito dall'utente nel formato del catalogo:
/// <c>75192</c> → <c>75192-1</c>, <c> 10294-1 </c> → <c>10294-1</c>.
/// </summary>
public static partial class SetNumber
{
    public const string DefaultVariant = "-1";

    [GeneratedRegex(@"^[A-Za-z0-9]+(?:-[A-Za-z0-9]+)?(?:-\d+)?$")]
    private static partial Regex Pattern();

    public static bool TryNormalize(string? input, out string setNumber)
    {
        setNumber = string.Empty;
        var value = input?.Trim();

        if (string.IsNullOrEmpty(value) || !Pattern().IsMatch(value))
        {
            return false;
        }

        // Senza variante si assume la prima (la più comune).
        if (!value.Contains('-'))
        {
            value += DefaultVariant;
        }

        if (value.Length > CatalogSet.SetNumberMaxLength)
        {
            return false;
        }

        setNumber = value.ToLowerInvariant();
        return true;
    }

    public static bool IsValid(string? input) => TryNormalize(input, out _);
}
