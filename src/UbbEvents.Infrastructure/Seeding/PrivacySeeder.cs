using Microsoft.EntityFrameworkCore;
using UbbEvents.Application.Common;
using UbbEvents.Domain.Privacy;
using UbbEvents.Infrastructure.Persistence;

namespace UbbEvents.Infrastructure.Seeding;

internal static class PrivacySeeder
{
    public static async Task SeedAsync(AppDbContext db, TimeProvider time, CancellationToken ct)
    {
        if (await db.PrivacyClauseVersions.AnyAsync(ct))
        {
            return;
        }

        var now = time.GetUtcNow();
        var today = time.Today();
        db.PrivacyClauseVersions.Add(PrivacyClauseVersion.Create(1, ContentPl, ContentEn, today, today, null, now));
        await db.SaveChangesAsync(ct);
    }

    private const string ContentPl = """
        ## Kto jest administratorem danych
        Administratorem danych osobowych jest Uniwersytet Bielsko-Bialski, ul. Willowa 2, 43-309 Bielsko-Biała.

        ## Kontakt w sprawie danych
        W sprawach dotyczących danych osobowych można kontaktować się z Inspektorem Ochrony Danych: [adres e-mail Inspektora Ochrony Danych — do uzupełnienia].

        ## Jakie dane przetwarzamy i po co
        - Konto: imię, nazwisko, adres e-mail oraz hasło zapisane w postaci skrótu — żeby można było się zalogować i korzystać z systemu.
        - Rezerwacje: liczba uczestników i opiekunów, a przy grupach nazwa i adres szkoły lub instytucji oraz opis grupy — żeby przygotować zajęcia i miejsca.
        - Oferty zajęć: imię, nazwisko i adres e-mail prowadzących — żeby zaplanować zajęcia i kontaktować się w ich sprawie. Imię i nazwisko prowadzącego publikujemy w programie wydarzenia, dostępnym dla wszystkich bez logowania.
        - Wiadomości e-mail wysyłane przez system: potwierdzenia, informacje o zmianach i odwołaniach, przypomnienia.
        - Dziennik zdarzeń: informacje o logowaniu i o operacjach wykonanych w systemie — dla bezpieczeństwa i rozliczalności.

        ## Podstawa prawna
        Dane przetwarzamy w związku z organizacją wydarzeń popularyzujących naukę, czyli zadaniem realizowanym w interesie publicznym (art. 6 ust. 1 lit. e RODO), a w zakresie prowadzenia konta — w celu świadczenia usługi, o którą prosi użytkownik (art. 6 ust. 1 lit. b RODO). [Podstawa prawna do potwierdzenia przez Inspektora Ochrony Danych.]

        ## Jak długo przechowujemy dane
        - Dane konta — do czasu usunięcia konta. Konto można usunąć samodzielnie w ustawieniach konta.
        - Dane rezerwacji i dane prowadzących powiązane z wydarzeniem — do zakończenia wydarzenia i krótkiego okresu po nim. Potem są anonimizowane: w systemie zostają liczby potrzebne do statystyk oraz nazwa i adres instytucji.
        - Dziennik zdarzeń — przez okres ustawiony przez administratora systemu (domyślnie jeden miesiąc).
        - Informacja o zapoznaniu się z klauzulą (wersja klauzuli i data) — także po usunięciu konta, już bez powiązania z kontem, jako dowód zgodności z przepisami.

        ## Komu przekazujemy dane
        Dane widzą wyłącznie osoby upoważnione przez Uniwersytet: organizatorzy i koordynatorzy wydarzeń oraz administratorzy systemu. Danych nie sprzedajemy i nie przekazujemy poza Europejski Obszar Gospodarczy. [Do uzupełnienia: podmioty przetwarzające dane w imieniu Uniwersytetu, na przykład dostawca poczty lub usługi ochrony formularzy, jeżeli są używane.]

        ## Twoje prawa
        Masz prawo dostępu do swoich danych, ich sprostowania, usunięcia, ograniczenia przetwarzania, wniesienia sprzeciwu oraz wniesienia skargi do Prezesa Urzędu Ochrony Danych Osobowych. Kopię swoich danych — konta, rezerwacji, zgłoszeń na listach oczekujących, zapoznania się z klauzulą i wpisów jako prowadzący — możesz pobrać w ustawieniach konta.

        ## Czy podanie danych jest obowiązkowe
        Podanie danych jest dobrowolne, ale bez nich nie można założyć konta ani zarezerwować miejsca.

        ## Pliki cookie
        System używa wyłącznie plików cookie niezbędnych do działania: sesji logowania, ochrony formularzy, zapamiętania języka i zamknięcia komunikatu o plikach cookie. Nie używamy plików cookie do reklam ani do śledzenia.
        """;

    private const string ContentEn = """
        ## Who is the data controller
        The controller of personal data is the University of Bielsko-Biala, ul. Willowa 2, 43-309 Bielsko-Biała, Poland.

        ## Contact about your data
        In matters concerning personal data you can contact the Data Protection Officer: [e-mail address of the Data Protection Officer — to be completed].

        ## What data we process and why
        - Account: first name, last name, e-mail address and a password stored as a hash — so that you can sign in and use the system.
        - Reservations: number of participants and guardians and, for groups, the name and address of the school or institution and a description of the group — to prepare the activities and the places.
        - Activity offers: first name, last name and e-mail address of the people who run an activity — to plan the activities and to contact them. The first and last name of the person running an activity is published in the event programme, which anyone can see without signing in.
        - E-mail messages sent by the system: confirmations, information about changes and cancellations, reminders.
        - Event log: information about signing in and about operations performed in the system — for security and accountability.

        ## Legal basis
        We process data in connection with organising events that popularise science, which is a task carried out in the public interest (Article 6(1)(e) GDPR), and, as regards keeping an account, in order to provide the service requested by the user (Article 6(1)(b) GDPR). [Legal basis to be confirmed by the Data Protection Officer.]

        ## How long we keep data
        - Account data — until the account is deleted. You can delete your account yourself in the account settings.
        - Reservation data and data of the people running activities linked to an event — until the event ends and for a short period afterwards. After that they are anonymised: the system keeps the numbers needed for statistics and the name and address of the institution.
        - Event log — for the period set by the system administrator (one month by default).
        - Information that you read the clause (clause version and date) — also after the account is deleted, no longer linked to the account, as evidence of compliance.

        ## Who receives the data
        Data are seen only by people authorised by the University: event organisers and coordinators and system administrators. We do not sell data and do not transfer them outside the European Economic Area. [To be completed: entities processing data on behalf of the University, for example a mail provider or a form protection service, if they are used.]

        ## Your rights
        You have the right of access to your data, to have them rectified or erased, to restrict processing, to object, and to lodge a complaint with the President of the Personal Data Protection Office (Prezes Urzędu Ochrony Danych Osobowych). You can download a copy of your data — your account, reservations, waiting list entries, acknowledgements of the clause and entries as a person running an activity — in the account settings.

        ## Is providing data mandatory
        Providing data is voluntary, but without them you cannot create an account or reserve a place.

        ## Cookies
        The system uses only cookies that are necessary for it to work: the sign-in session, form protection, remembering the language and closing the cookie notice. We do not use cookies for advertising or tracking.
        """;
}