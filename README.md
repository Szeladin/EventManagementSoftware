# UBB Event Management Software

System wspomagający obsługę wydarzeń uczelnianych UBB: zbieranie ofert zajęć, akceptacja przez
koordynatorów, harmonogram i rezerwacje uczestników. Praca inżynierska, .NET 10 i Blazor.

## Budowa

| Projekt | Rola |
| --- | --- |
| `UbbEvents.Domain` | encje i reguły, bez zależności |
| `UbbEvents.Application` | przypadki użycia i porty; każdy przypadek sprawdza dostęp |
| `UbbEvents.Infrastructure` | EF Core i SQL Server, Identity, e-maile, zdjęcia, zadania w tle |
| `UbbEvents.Web` | Blazor (strony publiczne renderowane na serwerze, panel interaktywny), PL i EN |

Testy: `UbbEvents.Domain.Tests`, `UbbEvents.Application.Tests` i `UbbEvents.IntegrationTests`
(baza LocalDB i aplikacja przez HTTP).

## Uruchomienie

Wymagane: .NET SDK 10 i SQL Server LocalDB.

    dotnet user-secrets set "InitialAdmin:Email" "<adres>" --project src/UbbEvents.Web
    dotnet user-secrets set "InitialAdmin:Password" "<hasło, min. 10 znaków>" --project src/UbbEvents.Web
    dotnet ef database update -p src/UbbEvents.Infrastructure -s src/UbbEvents.Web
    dotnet run --project src/UbbEvents.Web

Panel administratora wymaga włączenia 2FA po pierwszym logowaniu. Dane pokazowe włącza
`DemoData:Enabled` (tylko środowisko Development).
