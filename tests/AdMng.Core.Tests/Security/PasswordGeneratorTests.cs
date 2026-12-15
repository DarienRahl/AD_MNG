using AdMng.Core.Pki.KeyFiles;
using AdMng.Core.Security;

namespace AdMng.Core.Tests.Security;

public class PasswordGeneratorTests
{
    private readonly PasswordGenerator _generator = new();

    [Theory]
    [InlineData(12)]
    [InlineData(16)]
    [InlineData(64)]
    [InlineData(256)]
    public void Generate_HasRequestedLengthAndAllCharacterClasses(int length)
    {
        for (var i = 0; i < 200; i++)
        {
            var password = _generator.Generate(length);

            Assert.Equal(length, password.Length);
            Assert.Contains(password, char.IsAsciiLetterUpper);
            Assert.Contains(password, char.IsAsciiLetterLower);
            Assert.Contains(password, char.IsAsciiDigit);
            Assert.Contains(password, c => PasswordGenerator.Symbols.Contains(c));
        }
    }

    [Fact]
    public void Generate_DefaultsToSixteenCharacters()
    {
        Assert.Equal(PasswordGenerator.DefaultLength, _generator.Generate().Length);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(11)]
    [InlineData(257)]
    public void Generate_RejectsUnsafeLengths(int length)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => _generator.Generate(length));
    }

    [Fact]
    public void Generate_NeverUsesAmbiguousOrProblematicCharacters()
    {
        var all = string.Concat(Enumerable.Range(0, 2000).Select(_ => _generator.Generate(32)));

        foreach (var forbidden in "0Oo1lI| \"'`\\;,=+-@")
        {
            Assert.DoesNotContain(forbidden, all);
        }

        Assert.All(all, c => Assert.Contains(c, PasswordGenerator.AllCharacters));
    }

    [Fact]
    public void Generate_ProducesUniquePasswords()
    {
        var passwords = Enumerable.Range(0, 5000).Select(_ => _generator.Generate()).ToHashSet(StringComparer.Ordinal);

        Assert.Equal(5000, passwords.Count);
    }

    [Fact]
    public void Generate_UsesTheWholeAlphabet()
    {
        var seen = string.Concat(Enumerable.Range(0, 3000).Select(_ => _generator.Generate(16))).ToHashSet();

        Assert.Equal(PasswordGenerator.AllCharacters.Length, seen.Count);
    }

    [Fact]
    public void Generate_AvoidsForbiddenTokensCaseInsensitively()
    {
        // Every 3-letter combination of a, b, c: without the check about 1% of passwords would contain one.
        var letters = "abc";
        var tokens = (from x in letters from y in letters from z in letters select $"{x}{y}{z}").ToList();

        for (var i = 0; i < 3000; i++)
        {
            var password = _generator.Generate(16, [.. tokens, "ab", null]);

            Assert.DoesNotContain(tokens, t => password.Contains(t, StringComparison.OrdinalIgnoreCase));
        }
    }

    // The KeyFile profile (docs/dev/p-certificate-services.md 3.3, decision 10).

    [Theory]
    [InlineData(12)]
    [InlineData(16)]
    [InlineData(64)]
    public void GenerateKeyFile_HasRequestedLengthAndAllCharacterClasses(int length)
    {
        for (var i = 0; i < 200; i++)
        {
            var password = _generator.GenerateKeyFile(length);

            Assert.Equal(length, password.Length);
            Assert.Contains(password, c => PasswordGenerator.KeyFileUpperCase.Contains(c));
            Assert.Contains(password, c => PasswordGenerator.KeyFileLowerCase.Contains(c));
            Assert.Contains(password, c => PasswordGenerator.KeyFileDigits.Contains(c));
            Assert.Contains(password, c => PasswordGenerator.KeyFileSymbols.Contains(c));
            Assert.Equal(KeyFilePasswordProblem.None, KeyFilePassword.Check(password));
        }
    }

    [Fact]
    public void GenerateKeyFile_DefaultsToTwelveCharacters()
    {
        Assert.Equal(12, PasswordGenerator.KeyFileDefaultLength);
        Assert.Equal(PasswordGenerator.KeyFileDefaultLength, _generator.GenerateKeyFile().Length);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(11)]
    [InlineData(65)]
    public void GenerateKeyFile_RejectsLengthsOutsideTheSetting(int length)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => _generator.GenerateKeyFile(length));
    }

    [Fact]
    public void GenerateKeyFile_TheAlphabetIsTheScripts()
    {
        Assert.Equal(59, PasswordGenerator.KeyFileCharacters.Length);
        Assert.Equal(59, PasswordGenerator.KeyFileCharacters.Distinct().Count());
        Assert.Equal("!@#$%", PasswordGenerator.KeyFileSymbols);
        foreach (var confusable in "iIlL1oO0")
        {
            Assert.DoesNotContain(confusable, PasswordGenerator.KeyFileCharacters);
        }
    }

    [Fact]
    public void GenerateKeyFile_UsesOnlyAndTheWholeAlphabet()
    {
        var seen = new HashSet<char>();
        for (var i = 0; i < 3000; i++)
        {
            var password = _generator.GenerateKeyFile(16);
            Assert.All(password, c => Assert.Contains(c, PasswordGenerator.KeyFileCharacters));
            seen.UnionWith(password);
        }

        Assert.Equal(PasswordGenerator.KeyFileCharacters.Length, seen.Count);
    }

    [Fact]
    public void GenerateKeyFile_ProducesUniquePasswords()
    {
        var passwords = Enumerable.Range(0, 5000).Select(_ => new string(_generator.GenerateKeyFile())).ToHashSet(StringComparer.Ordinal);

        Assert.Equal(5000, passwords.Count);
    }

    [Fact]
    public void GenerateKeyFile_SpreadsTheClassesOverThePositions()
    {
        // The guaranteed characters are shuffled: every position holds a symbol now and then (5 of 59 characters).
        var symbolAt = new int[12];
        for (var i = 0; i < 4000; i++)
        {
            var password = _generator.GenerateKeyFile(12);
            for (var position = 0; position < password.Length; position++)
            {
                if (PasswordGenerator.KeyFileSymbols.Contains(password[position]))
                {
                    symbolAt[position]++;
                }
            }
        }

        Assert.All(symbolAt, count => Assert.InRange(count, 200, 900));
    }

    [Fact]
    public void GenerateKeyFile_ReturnsAFreshArrayEveryTime()
    {
        var first = _generator.GenerateKeyFile();
        var second = _generator.GenerateKeyFile();

        Assert.NotSame(first, second);
    }
}
