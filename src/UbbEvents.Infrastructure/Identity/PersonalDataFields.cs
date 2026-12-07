using System.Globalization;
using Microsoft.AspNetCore.Identity;
using UbbEvents.Domain.Accounts;

namespace UbbEvents.Infrastructure.Identity;

public static class PersonalDataFields
{
    public static IReadOnlyDictionary<string, string> From(ApplicationUser user, Account account)
    {
        var fields = typeof(ApplicationUser).GetProperties()
            .Where(p => Attribute.IsDefined(p, typeof(PersonalDataAttribute)))
            .ToDictionary(p => p.Name, p => Convert.ToString(p.GetValue(user), CultureInfo.InvariantCulture) ?? "");
        fields[nameof(Account.FirstName)] = account.FirstName;
        fields[nameof(Account.LastName)] = account.LastName;
        return fields;
    }
}
