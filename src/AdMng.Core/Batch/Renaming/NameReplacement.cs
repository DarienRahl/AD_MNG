using System.Globalization;
using System.Text;
using AdMng.Core.Batch.Creation;
using AdMng.Core.Model;
using AdMng.Core.Templates;

namespace AdMng.Core.Batch.Renaming;

/// <summary>
/// The replacement of an old name inside a value (docs/dev/p3-wizards.md 3, <em>keep the account's format</em>). The search
/// ignores case and Polish (and other Latin) letters' marks. Among the matches of the surname a whole word wins, then one at
/// a word end, then any; among equals one that is spelled exactly, then the last. A given name is replaced only as a whole
/// word. The replacement takes the case of the match, and no marks when the value stores the name without them. A name whose
/// new form the value holds already is left alone, so that it is never written twice. Pure.
/// </summary>
internal static class NameReplacement
{
    /// <summary>One spelling of an old name and what replaces it.</summary>
    /// <param name="Old">The name as searched for.</param>
    /// <param name="New">What it becomes.</param>
    internal readonly record struct Spelling(string Old, string New)
    {
        public override string ToString() => "Spelling";
    }

    /// <summary>One changing name: what to look for and replace, and how the new name may stand in a value already.</summary>
    /// <param name="Replacements">The spellings of the old name and what replaces each.</param>
    /// <param name="NewForms">The spellings of the new name (a name of several parts with every join).</param>
    internal sealed record NameForms(IReadOnlyList<Spelling> Replacements, IReadOnlyList<string> NewForms)
    {
        /// <summary>A name that does not change.</summary>
        public static NameForms None { get; } = new([], []);

        public override string ToString() => "Name forms";
    }

    private static readonly char[] PartSeparators = [' ', '-'];

    private static readonly string[] IdentifierJoins = ["-", string.Empty, ".", "_"];

    private static readonly string[] TextJoins = [" ", "-"];

    /// <summary>The spellings of a name inside free text (<c>cn</c>, <c>displayName</c>).</summary>
    public static NameForms ForText(string? oldName, string? newName)
    {
        if (string.IsNullOrEmpty(oldName) || string.IsNullOrEmpty(newName))
        {
            return NameForms.None;
        }

        var parts = newName.Split(PartSeparators, StringSplitOptions.RemoveEmptyEntries);
        return new([new Spelling(oldName, newName)], [newName, .. TextJoins.Select(j => string.Join(j, parts))]);
    }

    /// <summary>
    /// The spellings of a name inside an identifier (UPN prefix, local part, <c>sAMAccountName</c>): transliterated and
    /// cleaned; a name of several parts (<c>Kowalska-Nowak</c>) also joined with <c>-</c>, nothing, <c>.</c> or <c>_</c>.
    /// </summary>
    public static NameForms ForIdentifier(string? oldName, string? newName, ObjectKind kind, string attribute)
    {
        if (string.IsNullOrEmpty(oldName) || string.IsNullOrEmpty(newName))
        {
            return NameForms.None;
        }

        var oldParts = Parts(oldName, kind, attribute);
        var newParts = Parts(newName, kind, attribute);
        if (oldParts.Count == 0 || newParts.Count == 0)
        {
            return NameForms.None;
        }

        var whole = CreationNames.SanitizeIdentifier(newName, kind, attribute);
        IReadOnlyList<Spelling> replacements = oldParts.Count == 1
            ? [new Spelling(oldParts[0], whole)]
            : [.. IdentifierJoins.Select(j => new Spelling(string.Join(j, oldParts), string.Join(j, newParts)))];
        return new(replacements, [whole, .. IdentifierJoins.Select(j => string.Join(j, newParts))]);
    }

    /// <summary>
    /// <paramref name="value"/> with the surname and given name replaced. A name whose new form the value holds already is not
    /// replaced (<c>Held</c>): a second surname that contains the first, or a value updated by hand, would get it twice.
    /// <c>Found</c> is false when nothing was replaced.
    /// </summary>
    public static (string Value, bool Found, bool Held) Replace(string value, NameForms surname, NameForms givenName)
    {
        var folded = new Folded(value);
        var surnameMatch = Best(folded, surname.Replacements, wholeWordsOnly: false, exclude: null);
        var surnameHeld = Holding(folded, surname.NewForms, surnameMatch, wholeWordsOnly: false);
        if (surnameHeld is not null)
        {
            surnameMatch = null;
        }

        // A single letter is an initial, never a given name.
        var givenMatch = Best(folded, [.. givenName.Replacements.Where(s => Fold(s.Old).Length > 1)], wholeWordsOnly: true,
            exclude: surnameHeld ?? surnameMatch);
        var givenHeld = Holding(folded, givenName.NewForms, givenMatch, wholeWordsOnly: true);
        if (givenHeld is not null)
        {
            givenMatch = null;
        }

        var result = value;
        foreach (var match in new[] { surnameMatch, givenMatch }.OfType<Match>().OrderByDescending(m => m.Start))
        {
            var replacement = Adapt(value[match.Start..match.End], match.Spelling);
            result = string.Concat(result.AsSpan(0, match.Start), replacement, result.AsSpan(match.End));
        }

        return (result, surnameMatch is not null || givenMatch is not null, surnameHeld is not null || givenHeld is not null);
    }

    private static List<string> Parts(string name, ObjectKind kind, string attribute) =>
        [.. name.Split(PartSeparators, StringSplitOptions.RemoveEmptyEntries)
            .Select(p => CreationNames.SanitizeIdentifier(p, kind, attribute))
            .Where(p => p.Length > 0)];

    private static string Fold(string value) => Diacritics.Remove(value).ToLowerInvariant();

    private static Match? Best(Folded folded, IReadOnlyList<Spelling> spellings, bool wholeWordsOnly, Match? exclude)
    {
        Match? best = null;
        foreach (var spelling in spellings)
        {
            var key = Fold(spelling.Old);
            if (key.Length == 0)
            {
                continue;
            }

            // One letter counts as a whole word only, two not inside a word ("Li" is no part of "Alina").
            var required = wholeWordsOnly || key.Length < 2 ? 2 : key.Length < 3 ? 1 : 0;
            foreach (var (start, end, tier) in Occurrences(folded, key))
            {
                if (tier < required || (exclude is not null && start < exclude.End && end > exclude.Start))
                {
                    continue;
                }

                var exact = string.Equals(folded.Value[start..end], spelling.Old, StringComparison.OrdinalIgnoreCase);
                var candidate = new Match(start, end, tier, exact, spelling);
                if (best is null || candidate.IsBetterThan(best))
                {
                    best = candidate;
                }
            }
        }

        return best;
    }

    /// <summary>
    /// Where the value holds the new name already, or null: around the match to replace (the new name contains the old one), or
    /// apart from it as a word of its own (without such a match also at the end of a word, like an initial before a surname).
    /// An occurrence inside the match does not count: a double surname reduced to one of its parts is replaced.
    /// </summary>
    private static Match? Holding(Folded folded, IReadOnlyList<string> newForms, Match? replaced, bool wholeWordsOnly)
    {
        foreach (var form in newForms)
        {
            var key = Fold(form);
            if (key.Length < 2)
            {
                continue;
            }

            var required = replaced is null && !wholeWordsOnly && key.Length > 2 ? 1 : 2;
            foreach (var (start, end, tier) in Occurrences(folded, key))
            {
                var inside = replaced is not null && start >= replaced.Start && end <= replaced.End;
                var around = replaced is not null && !inside && start <= replaced.Start && end >= replaced.End;
                if (around || (!inside && tier >= required))
                {
                    return new Match(start, end, tier, Exact: false, new Spelling(form, form));
                }
            }
        }

        return null;
    }

    /// <summary>
    /// The places of a folded name in the value. The tier is 2 for a whole word, 1 at the end of one, 0 elsewhere.
    /// </summary>
    private static IEnumerable<(int Start, int End, int Tier)> Occurrences(Folded folded, string key)
    {
        for (var at = folded.Text.IndexOf(key, StringComparison.Ordinal); at >= 0;
             at = folded.Text.IndexOf(key, at + 1, StringComparison.Ordinal))
        {
            if (folded.Span(at, key.Length) is not var (start, end))
            {
                continue;
            }

            var startsWord = start == 0 || !IsWordCharacter(folded.Value[start - 1]);
            var endsWord = end == folded.Value.Length || !IsWordCharacter(folded.Value[end]);
            yield return (start, end, startsWord && endsWord ? 2 : endsWord ? 1 : 0);
        }
    }

    private static bool IsWordCharacter(char c) =>
        char.IsLetter(c) || CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark;

    /// <summary>The new name in the case (and without marks, when the value has none) of the match.</summary>
    private static string Adapt(string match, Spelling spelling)
    {
        if (string.Equals(spelling.Old, spelling.New, StringComparison.Ordinal))
        {
            return match;
        }

        var result = Diacritics.Remove(match) == match && Diacritics.Remove(spelling.Old) != spelling.Old
            ? Diacritics.Remove(spelling.New)
            : spelling.New;
        var letters = match.Where(char.IsLetter).ToList();
        if (letters.Count == 0)
        {
            return result;
        }

        if (letters.Count > 1 && letters.All(char.IsUpper))
        {
            return result.ToUpperInvariant();
        }

        if (letters.All(char.IsLower))
        {
            return result.ToLowerInvariant();
        }

        // Typed all in lower case: capitalize it like the old name. Capitals the operator typed stay where they are.
        return char.IsUpper(letters[0]) && !result.Any(char.IsUpper) ? Capitalize(result) : result;
    }

    private static string Capitalize(string value)
    {
        var builder = new StringBuilder(value.Length);
        var start = true;
        foreach (var c in value)
        {
            builder.Append(start ? char.ToUpperInvariant(c) : c);
            start = c is '-' or ' ' or '.' or '_';
        }

        return builder.ToString();
    }

    private sealed record Match(int Start, int End, int Tier, bool Exact, Spelling Spelling)
    {
        public bool IsBetterThan(Match other) =>
            Tier != other.Tier ? Tier > other.Tier
            : Exact != other.Exact ? Exact
            : Start > other.Start;

        public override string ToString() => "Match";
    }

    /// <summary>A value folded for the search, with the way back to the positions of the value.</summary>
    private sealed class Folded
    {
        private readonly List<int> _source = [];
        private readonly List<bool> _first = [];

        public Folded(string value)
        {
            Value = value;
            var text = new StringBuilder(value.Length);
            var position = 0;
            foreach (var rune in value.EnumerateRunes())
            {
                var part = Fold(rune.ToString());
                for (var i = 0; i < part.Length; i++)
                {
                    _source.Add(position);
                    _first.Add(i == 0);
                }

                text.Append(part);
                position += rune.Utf16SequenceLength;
            }

            Text = text.ToString();
        }

        public string Value { get; }

        public string Text { get; }

        /// <summary>
        /// The part of the value the folded range stands for; null when it starts or ends inside a letter that folds to several
        /// (<c>ß</c>).
        /// </summary>
        public (int Start, int End)? Span(int at, int length)
        {
            var end = at + length;
            if (!_first[at] || (end < _first.Count && !_first[end]))
            {
                return null;
            }

            return (_source[at], end < _source.Count ? _source[end] : Value.Length);
        }
    }
}
