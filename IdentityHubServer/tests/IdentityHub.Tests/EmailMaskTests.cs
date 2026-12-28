using IdentityHub.Application.Common;

namespace IdentityHub.Tests;

public class EmailMaskTests
{
    [Theory]
    [InlineData("alice@example.test", "a***@example.test")]
    [InlineData("Alice.Smith+tag@Sub.Example.COM", "A***@Sub.Example.COM")]
    [InlineData("x@a-b.example.test", "x***@a-b.example.test")]
    [InlineData("Minha@Secreta1.com", "M***@Secreta1.com")]
    [InlineData("o'brien@xn--exmple-cua.test", "o***@xn--exmple-cua.test")]
    public void ValidEmail_KeepsOnlyTheFirstCharacterAndTheDomain(string input, string expected)
    {
        Assert.Equal(expected, EmailMask.Mask(input));
    }

    public static TheoryData<string?> Hidden() => new()
    {
        null,
        "",
        "   ",
        "\t\n",
        "username",
        "john doe@example.test",
        "user@localhost",
        "user@exa_mple.test",
        "user@-example.test",
        "user@example-.test",
        "user@example..test",
        "user@.example.test",
        "user@example.test.",
        "user@example.123",
        "user@",
        "@example.test",
        "a@b@example.test",
        "P@ssw0rd!",
        "Sup3r$ecret@2024",
        "correct horse battery staple",
        "joão@example.test",
        "user@exämple.test",
        "us\u0000er@example.test",
        "user@example.test\n",
        "user\u202e@example.test",
        "👩‍💻@example.test",
        "\ud800@example.test",
        new string('a', 65) + "@example.test",
        "a@" + string.Join('.', Enumerable.Repeat(new string('b', 60), 5)) + ".test",
        "a@" + new string('b', 64) + ".test",
        new string('x', 100_000) + "@example.test",
        new string('x', 100_000)
    };

    [Theory]
    [MemberData(nameof(Hidden))]
    public void AnythingElse_KeepsNoCharacterOfTheInput(string? input)
    {
        Assert.Equal(EmailMask.Hidden, EmailMask.Mask(input));
    }

    [Fact]
    public void RandomInput_NeverThrowsAndRevealsAtMostTheFirstCharacterAndTheDomain()
    {
        var random = new Random(20261222);
        var alphabet = "aZ09._%+-@ !\"#$&'()*,/:;<=>?[\\]^`{|}~\u0000\u001f\u00e9\u4e2d\ud83d\ude00\ud800".ToCharArray();

        for (var sample = 0; sample < 20_000; sample++)
        {
            var input = new string(Enumerable.Range(0, random.Next(0, 80))
                .Select(_ => alphabet[random.Next(alphabet.Length)])
                .ToArray());

            var masked = EmailMask.Mask(input);

            if (masked == EmailMask.Hidden)
            {
                continue;
            }

            var at = input.IndexOf('@');
            Assert.Equal($"{input[0]}{EmailMask.Hidden}@{input[(at + 1)..]}", masked);
        }
    }
}
