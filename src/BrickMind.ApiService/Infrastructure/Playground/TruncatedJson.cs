using System.Text;

namespace BrickMind.ApiService.Infrastructure.Playground;

/// <summary>
/// Completa un JSON interrotto (risposta del modello troncata dal limite di token) chiudendo stringhe, oggetti
/// e array rimasti aperti. Propone prima il testo intero chiuso, poi tagli via via più corti fino a ogni
/// virgola precedente, così si scartano i valori a metà ma si tengono quelli completi.
/// </summary>
internal static class TruncatedJson
{
    /// <summary>Tagli proposti al massimo: oltre, la parte recuperabile è troppo poca.</summary>
    private const int MaxCandidates = 40;

    public static IEnumerable<string> Completions(string text)
    {
        var stack = new Stack<char>();
        // Per ogni virgola fuori dalle stringhe: posizione e contenitori aperti in quel punto.
        var cuts = new List<(int Index, char[] Open)>();
        var inString = false;
        var escaped = false;

        for (var i = 0; i < text.Length; i++)
        {
            var c = text[i];
            if (inString)
            {
                if (escaped)
                {
                    escaped = false;
                }
                else if (c == '\\')
                {
                    escaped = true;
                }
                else if (c == '"')
                {
                    inString = false;
                }

                continue;
            }

            switch (c)
            {
                case '"':
                    inString = true;
                    break;
                case '{':
                case '[':
                    stack.Push(c);
                    break;
                case '}':
                case ']':
                    if (stack.Count == 0)
                    {
                        yield break; // JSON già chiuso: non c'è nulla da completare
                    }

                    stack.Pop();
                    break;
                case ',':
                    cuts.Add((i, stack.ToArray()));
                    break;
            }
        }

        if (stack.Count == 0)
        {
            yield break;
        }

        // 1. Il testo intero: chiude la stringa interrotta (con l'eventuale escape a metà) e i contenitori.
        var whole = new StringBuilder(text);
        if (inString)
        {
            if (escaped)
            {
                whole.Length--;
            }

            whole.Append('"');
        }

        yield return Close(whole, stack.ToArray());

        // 2. Tagli alle virgole precedenti, dalla più vicina alla fine.
        foreach (var (index, open) in Enumerable.Reverse(cuts).Take(MaxCandidates))
        {
            yield return Close(new StringBuilder(text, 0, index, index + open.Length), open);
        }
    }

    /// <param name="open">Contenitori aperti, dal più interno (come <see cref="Stack{T}.ToArray"/>).</param>
    private static string Close(StringBuilder json, char[] open)
    {
        foreach (var container in open)
        {
            json.Append(container == '{' ? '}' : ']');
        }

        return json.ToString();
    }
}
