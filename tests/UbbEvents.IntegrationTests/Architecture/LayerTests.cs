using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Identity;
using System.Reflection;
using UbbEvents.Application.Common;
using UbbEvents.Application.Security;
using UbbEvents.Domain.Common;
using UbbEvents.Infrastructure.Identity;

namespace UbbEvents.IntegrationTests.Architecture;

public sealed class LayerTests
{
    private static readonly Assembly Domain = typeof(DomainException).Assembly;
    private static readonly Assembly Application = typeof(Result).Assembly;
    private static readonly Assembly Infrastructure = typeof(UbbEvents.Infrastructure.DependencyInjection).Assembly;

    private static List<string> Forbidden(Assembly assembly, params string[] prefixes) =>
        [.. assembly.GetReferencedAssemblies()
            .Select(reference => reference.Name!)
            .Where(name => prefixes.Any(prefix => name.StartsWith(prefix, StringComparison.Ordinal)))];

    [Fact]
    public void DomainDependsOnNothing()
    {
        Assert.Empty(Forbidden(Domain, "UbbEvents.", "Microsoft.EntityFrameworkCore", "Microsoft.AspNetCore", "Microsoft.Extensions", "System.Text.Json"));
    }

    [Fact]
    public void DomainHasNoDatabaseOnlyFields()
    {
        var fields = Domain.GetTypes()
            .SelectMany(type => type.GetProperties(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly))
            .Where(property => property.Name == "RowVersion" || property.PropertyType == typeof(byte[]))
            .Select(property => $"{property.DeclaringType!.Name}.{property.Name}");

        Assert.Empty(fields);
    }

    [Fact]
    public void ApplicationDependsOnlyOnDomain()
    {
        Assert.Empty(Forbidden(Application, "UbbEvents.Infrastructure", "UbbEvents.Web", "Microsoft.", "MailKit", "MimeKit", "SkiaSharp"));
        Assert.Contains(Application.GetReferencedAssemblies(), reference => reference.Name == Domain.GetName().Name);
    }

    [Fact]
    public void IdentityUserHasOnlyLoginFields()
    {
        var own = typeof(ApplicationUser).GetProperties(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.DeclaredOnly);

        Assert.Empty(own);
    }

    [Fact]
    public void InfrastructureDoesNotKnowWeb()
    {
        Assert.Empty(Forbidden(Infrastructure, "UbbEvents.Web", "Microsoft.AspNetCore.Components"));
    }

    [Fact]
    public void ComponentsDoNotUseIdentityDirectly()
    {
        Type[] identity = [typeof(UserManager<>), typeof(SignInManager<>), typeof(ApplicationUser)];
        static Type Open(Type type) => type.IsGenericType ? type.GetGenericTypeDefinition() : type;

        var offenders = typeof(UbbEvents.Web.ApplicationServices).Assembly.GetTypes()
            .Where(type => typeof(ComponentBase).IsAssignableFrom(type))
            .SelectMany(type => type
                .GetProperties(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.DeclaredOnly)
                .Select(p => (Type: type, Member: p.Name, MemberType: p.PropertyType))
                .Concat(type.GetFields(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.DeclaredOnly)
                    .Select(f => (Type: type, Member: f.Name, MemberType: f.FieldType))))
            .Where(m => identity.Contains(Open(m.MemberType)))
            .Select(m => $"{m.Type.Name}.{m.Member}");

        Assert.Empty(offenders);
    }

    [Fact]
    public void EveryUseCaseDeclaresAccess()
    {
        var useCases = Application.GetTypes()
            .Where(type => type.IsClass && type.IsPublic && type.GetMethod("ExecuteAsync") is not null)
            .ToList();

        Assert.NotEmpty(useCases);
        Assert.Empty(useCases
            .Where(type => type.GetCustomAttributes<UseCaseAccessAttribute>(inherit: false).Count() != 1)
            .Select(type => type.Name));
    }

    [Fact]
    public void WebUsesInfrastructureOnlyInAdapters()
    {
        string[] allowed = ["UbbEvents.Web.Identity", "UbbEvents.Web.Security", "UbbEvents.Web.Components.Account"];
        const BindingFlags all = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;

        static bool FromInfrastructure(Type type) =>
            type.Assembly == Infrastructure || (type.IsGenericType && type.GetGenericArguments().Any(FromInfrastructure))
            || (type.HasElementType && FromInfrastructure(type.GetElementType()!));

        static Type Outermost(Type type) => type.DeclaringType is { } outer ? Outermost(outer) : type;

        var offenders = typeof(UbbEvents.Web.ApplicationServices).Assembly.GetTypes()
            .Where(type => Outermost(type) is var owner && owner.Name != "Program" && !allowed.Contains(owner.Namespace))
            .Where(type => type.GetFields(all).Select(f => f.FieldType)
                .Concat(type.GetProperties(all).Select(p => p.PropertyType))
                .Concat(type.GetConstructors(all).SelectMany(c => c.GetParameters()).Select(p => p.ParameterType))
                .Concat(type.GetMethods(all).SelectMany(m => m.GetParameters().Select(p => p.ParameterType).Append(m.ReturnType)))
                .Any(FromInfrastructure))
            .Select(type => type.FullName);

        Assert.Empty(offenders);
    }
}
