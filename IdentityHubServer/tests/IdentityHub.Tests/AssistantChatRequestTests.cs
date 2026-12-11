using System.Collections;
using System.ComponentModel.DataAnnotations;
using System.Reflection;
using IdentityHub.Application.Requests;

namespace IdentityHub.Tests;

public class AssistantChatRequestTests
{
    private static bool IsValid(object instance)
    {
        var type = instance.GetType();
        var constructor = type.GetConstructors().OrderByDescending(item => item.GetParameters().Length).First();

        foreach (var parameter in constructor.GetParameters())
        {
            var value = type.GetProperty(parameter.Name!)!.GetValue(instance);
            var attributes = parameter.GetCustomAttributes<ValidationAttribute>();
            var context = new ValidationContext(instance) { MemberName = parameter.Name };

            if (!Validator.TryValidateValue(value!, context, [], attributes))
            {
                return false;
            }

            if (value is IEnumerable items and not string && items.Cast<object>().Any(item => !IsValid(item)))
            {
                return false;
            }
        }

        return instance is not IValidatableObject validatable
            || !validatable.Validate(new ValidationContext(instance)).Any();
    }

    [Fact]
    public void Request_WithLastMessageFromUser_IsValid()
    {
        var request = new AssistantChatRequest(
            [new AssistantMessageRequest("user", "Hi"), new AssistantMessageRequest("assistant", "Hello"), new AssistantMessageRequest("user", "Count users")],
            "pt");

        Assert.True(IsValid(request));
    }

    [Fact]
    public void Request_WithLastMessageFromAssistant_IsRejected()
    {
        var request = new AssistantChatRequest(
            [new AssistantMessageRequest("user", "Hi"), new AssistantMessageRequest("assistant", "Hello")], "en");

        Assert.False(IsValid(request));
    }

    [Fact]
    public void Request_WithMoreThanTwentyMessages_IsRejected()
    {
        var messages = Enumerable.Range(0, 21).Select(_ => new AssistantMessageRequest("user", "Hi")).ToList();

        Assert.False(IsValid(new AssistantChatRequest(messages, "en")));
    }

    [Theory]
    [InlineData("es")]
    [InlineData("")]
    public void Request_WithUnsupportedLanguage_IsRejected(string language)
    {
        Assert.False(IsValid(new AssistantChatRequest([new AssistantMessageRequest("user", "Hi")], language)));
    }

    [Theory]
    [InlineData("system", "Hi")]
    [InlineData("user", "")]
    public void Message_WithInvalidRoleOrContent_IsRejected(string role, string content)
    {
        Assert.False(IsValid(new AssistantMessageRequest(role, content)));
    }

    [Fact]
    public void Message_LongerThanLimit_IsRejected()
    {
        Assert.False(IsValid(new AssistantMessageRequest("user", new string('a', 2001))));
        Assert.True(IsValid(new AssistantMessageRequest("user", new string('a', 2000))));
    }
}
