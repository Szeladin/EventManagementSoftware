using UbbEvents.Domain.Accounts;
using UbbEvents.Infrastructure.Identity;

namespace UbbEvents.IntegrationTests.Accounts;

public sealed class PersonalDataFieldsTests
{
    [Fact]
    public void FileHasPersonalDataWithoutSecrets()
    {
        var user = new ApplicationUser
        {
            Email = "anna@test.local",
            UserName = "anna@test.local",
            PasswordHash = "hash",
            SecurityStamp = "stamp",
        };
        var account = Account.Register(user.Id, "Anna", "Nowak", Language.Pl, DateTimeOffset.UnixEpoch);

        var data = PersonalDataFields.From(user, account);

        Assert.Equal(("Anna", "Nowak", "anna@test.local"), (data["FirstName"], data["LastName"], data["Email"]));
        Assert.DoesNotContain("PasswordHash", data.Keys);
        Assert.DoesNotContain("SecurityStamp", data.Keys);
        Assert.DoesNotContain("hash", data.Values);
    }
}
