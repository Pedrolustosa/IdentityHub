using System.Collections;
using System.ComponentModel.DataAnnotations;
using System.Reflection;

namespace IdentityHub.Tests;

internal static class RequestValidation
{
    public static bool IsValid(object instance)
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
}
