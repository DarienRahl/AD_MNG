<!-- DRAFT of the next release notes (docs/dev/releasing.md). Every user-visible change adds its paragraph here while it
     is being developed. `tools/release/release.sh` turns this file into docs/releases/v<version>.md: it drops this
     comment, fills {{VERSION}}, {{PREVIOUS}} and {{DOWNLOADS}}, and refuses to release while a TODO comment or an
     empty section is left. Sections "Nowe: ...", "Inne zmiany" and "Co dalej" may be removed or repeated; the others
     are required. Notes are in Polish with an English summary at the end. -->
<!-- TODO: wstęp – jeden akapit: która to wersja zapoznawcza i co w niej najważniejsze (pogrubione nazwy funkcji) -->

> **Wersja zapoznawcza ({{VERSION}}).** <!-- TODO: czym zostało sprawdzone i czego nie uruchomiono na prawdziwej domenie Windows Server -->
> Lista kontrolna pilotażu: [PILOTAZ.md](https://github.com/DarienRahl/AD_MNG/blob/v{{VERSION}}/docs/PILOTAZ.md).

## Pobieranie

{{DOWNLOADS}}

## Nowe: Przypisywanie kart RFID

Karty zbliżeniowe MIFARE Classic 1K można teraz przypisywać użytkownikom, skanując jedną kartę po drugiej czytnikiem w
trybie klawiatury (np. Elatec TWN4): każdy odczyt zapisuje numer seryjny karty (UID) w atrybucie, który wybierzesz –
domyślnie `serialNumber`. **Gdzie:** menu *Akcja* i menu kontekstowe listy obiektów → *Przypisz karty…* (także paleta
poleceń, Ctrl+K), dla zaznaczonych kont użytkowników (także `inetOrgPerson`); jedno zaznaczone konto wystarczy. Inne
zaznaczone obiekty są pomijane, a okno mówi, ile ich było. Zapis idzie, jak każda zmiana, przez plan zmian z podglądem.
<!-- TODO (jednostka 5): link do instrukcji docs/KARTY.md (po angielsku docs/en/CARDS.md) z tagiem v{{VERSION}} -->

- **Okno *Przypisywanie kart*.** Osoby są w kolejności listy. Po lewej osoba bieżąca – nazwisko, login, dział,
  stanowisko i zdjęcie (`thumbnailPhoto`, gdy jest; przydaje się przy kartach z nadrukowanym zdjęciem) – pole
  skanowania, notatka *Gotowy – zeskanuj kartę: Jan Kowalski* i wiersz *Ostatnia: 04A1B2C3 → Jan Kowalski (3 z 50)* z
  poleceniem *Cofnij*. Po prawej wszystkie osoby ze stanem – plakietka z obrazkiem i słowem, nie sam kolor: *Czeka*, *Ma
  kartę*, *Zeskanowano*, *Sprawdzanie…*, *W użyciu*, *Już ma*, *Nie sprawdzono*, *Pominięto* – z kartą i uwagami
  (*Wpisano ręcznie*, *Zastąpiono*, *Zastępuje …*, *Przeniesiono od: …*, *Same cyfry*, *Nietypowa długość*). Odczyt
  zakończony klawiszem Enter (albo Tab) przypisuje kartę bieżącej osobie, a okno przechodzi do następnej osoby, która
  czeka. Ile kart zeskanowano, ile osób wymaga uwagi i ile zostało, mówi wiersz stanu okna; wczytywanie osób i kart ma
  tam *Zatrzymaj* i *Ponów*.
- **Poprawki w trakcie.** *Cofnij ostatni skan* (Ctrl+Z, wiele razy z rzędu) przywraca też kartę, którą skan zastąpił.
  Kliknięcie wiersza tylko pokazuje jego szczegóły; bieżącą osobę zmienia się świadomie: *Ustaw jako bieżącą* (Alt+C,
  dwukrotne kliknięcie, Enter na wierszu), *Poprzednia osoba* (Alt+P), *Pomiń* (Alt+S). *Usuń kartę* zdejmuje kartę z
  wiersza. Ten sam odczyt powtórzony przez czytnik jest pomijany po cichu; ta sama karta dla drugiej osoby daje *Już
  zeskanowana dla: …* z poleceniem *Przenieś tutaj* (Alt+M); nowa karta dla osoby, która ma już kartę z tego okna, czeka
  na odpowiedź *Zastąp* (Alt+R) albo *Zostaw* (Alt+K). Skróty mają zawsze Ctrl albo Alt – czytnik w trybie klawiatury
  ich nie wysyła – i żaden przycisk okna nie jest domyślny.
- **Karty już przypisane w domenie.** Okno raz wczytuje do pamięci wartości wybranego atrybutu wszystkich osób w domenie
  i sprawdza każdy skan od razu: karta, którą ma ktoś inny – także zapisana w innym formacie (dziesiętnie, w odwrotnej
  kolejności bajtów, z separatorami, małymi literami, bez zer wiodących) – jest *W użyciu*, a szczegóły wiersza podają
  właściciela, jego DN, zapisaną wartość i sposób dopasowania, z poleceniem *Otwórz właściciela*. Podgląd sprawdza to
  jeszcze raz przed zapisem.
- **Sprawdź czytnik…** Gdy format czytnika nie był jeszcze potwierdzony, okno zaczyna od sprawdzenia, które niczego nie
  przypisuje: dwa odczyty dowolnej karty pokazują surowy tekst (spacje widoczne jako ·), liczbę bajtów, największą
  przerwę między znakami i wszystkie możliwe odczytania; *Porównaj z zapisaną kartą* wskazuje ustawienia, w których
  system kontroli dostępu już przechowuje numer karty wybranej osoby. *Użyj tego formatu* albo *Zachowaj moje
  ustawienia*, potem *Potwierdź i zacznij*.
- **Ustawienia…** (Alt+O). Panel nad oknem z wersją roboczą: atrybut (nazwa, nazwa LDAP, jedno- czy wielowartościowy,
  limit długości; atrybuty tajne i poufne, tożsamości i `description` nie są oferowane), *Także osoby, które mają już
  kartę*, wejście (szesnastkowo albo dziesiętnie, prefiks i sufiks do usunięcia, *Akceptuj inne długości*, *Kończ wiersz
  po przerwie*), wyjście (szesnastkowo wielkimi albo małymi literami, dziesiętnie albo *Tak jak wysłano*, kolejność
  bajtów, separator, zera wiodące), format numerów wpisywanych ręcznie, przykład i podgląd ostatniego skanu w nowym
  formacie. *Zastosuj* mówi, co zrobi („Zastosuj – 30 zeskanowanych kart zostanie pokazanych w nowym formacie”), a gdy
  któraś karta nie pasuje do nowych ustawień, mówi dlaczego i nie da się go nacisnąć; *Anuluj* odrzuca zmiany.
- **Wpisz numer…** (Alt+T). Numer nadrukowany na karcie, z własnym formatem (domyślnie dziesiętnie); karta jest
  oznaczona *Wpisano ręcznie* i ostrzeżeniem w podglądzie. Odczyt z czytnika wpadający w to pole jest odrzucany.
- **Osoby, które mają już kartę,** są domyślnie pomijane. Po włączeniu *Także osoby, które mają już kartę* nowa karta
  zastępuje starą – zgubiona karta przestaje działać – a *Zachowaj też starą kartę* w szczegółach wiersza dodaje nową
  obok starej. Karta, którą osoba już ma w innym formacie, jest *Już ma*; *Zapisz w wybranym formacie* przepisuje ją.
- **Zapis, cofnięcie, zamknięcie.** *Podgląd* pokazuje zmiany z uwagami w filtrze *Ostrzeżenia*, potem *Wykonaj*, *Ponów
  nieudane* i *Cofnij* całej partii jak w edytorze zbiorczym – każdy zapis tylko wtedy, gdy wartość w katalogu się nie
  zmieniła. Zamknięcie okna z kartami, które nie zostały zapisane, pyta (*Najpierw wyeksportuj listę*); *Eksportuj
  listę…* zapisuje nazwiska, loginy i niezapisane numery kart do pliku CSV (plik zawiera numery kart – chroń go jak dane
  systemu kontroli dostępu). Po zakończeniu sesji okna osoby i skany zostają widoczne do eksportu.
- **Nic nie trafia na dysk** poza plikiem, który sam wyeksportujesz. Numery kart, zdjęcia i lista osób istnieją tylko w
  pamięci okna i znikają z nim; ustawienia zapamiętują wyłącznie wybory – atrybut, formaty, dźwięki, przerwę między
  znakami odczytu – nigdy numerów kart.
- **Numer seryjny.** Atrybut `serialNumber` nazywa się teraz w programie *Numer seryjny* (po angielsku *Serial number*)
  tam, gdzie las nie ma dla niego opisu wyświetlania – np. w nagłówku kolumny i na liście kolumn do wyboru.

## Inne zmiany

<!-- TODO: lista mniejszych zmian widocznych dla użytkownika (albo usuń ten rozdział) -->
- **Wiadomości do użytkowników przez SMTP: serwer, który przestał odpowiadać, to „Serwer nie odpowiedział na czas”.**
  Gdy serwer SMTP przy połączeniu szyfrowanym (STARTTLS albo TLS od początku) nie odpowiedział w czasie z ustawień,
  *Testuj połączenie* i raport wysyłki mówiły „Połączenie zostało przerwane”, choć połączenie trwało – teraz mówią, że
  serwer nie odpowiedział na czas, jak przy połączeniu bez szyfrowania.

## AdMng Watchdog {{VERSION}}

- Bez zmian w działaniu usługi i bez migracji bazy.

## Aktualizacja z {{PREVIOUS}}

- **AD Manager:** rozpakuj archiwum w miejsce poprzedniego; ustawienia w `%APPDATA%\AdMng` zostają bez zmian.
- **AdMng Watchdog:** aktualizacja nie jest potrzebna (bez zmian w działaniu); pakiet {{VERSION}} można zainstalować
  `apt install ./admng-watchdog_{{VERSION}}-1_amd64.deb`.
- **Powrót do {{PREVIOUS}}:** bez ograniczeń (starsza wersja pomija nowe ustawienia).

## Znane ograniczenia

<!-- TODO: ograniczenia nowych funkcji i to, czego nie sprawdzono na prawdziwej domenie -->
- Wszystkie ograniczenia z wersji {{PREVIOUS}} obowiązują nadal.

## Co dalej

<!-- TODO: następne kroki z ROADMAP.md (albo usuń ten rozdział) -->

## English summary

<!-- TODO: one paragraph in English: "AD Manager {{VERSION}} (preview) adds ...", links to docs/en with the tag v{{VERSION}} -->
