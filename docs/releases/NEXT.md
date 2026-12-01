<!-- DRAFT of the next release notes (docs/dev/releasing.md). Every user-visible change adds its paragraph here while it
     is being developed. `tools/release/release.sh` turns this file into docs/releases/v<version>.md: it drops this
     comment, fills {{VERSION}}, {{PREVIOUS}} and {{DOWNLOADS}}, and refuses to release while a TODO comment or an
     empty section is left. Sections "Nowe: ...", "Inne zmiany" and "Co dalej" may be removed or repeated; the others
     are required. Notes are in Polish with an English summary at the end. -->
Wersja zapoznawcza **AD Manager {{VERSION}}** przynosi **przypisywanie kart RFID**: karty zbliżeniowe MIFARE Classic 1K
skanuje się czytnikiem w trybie klawiatury jedną po drugiej, a numer seryjny każdej karty (UID) trafia do wybranego
atrybutu konta – domyślnie `serialNumber` – przez plan zmian z podglądem, cofnięciem i sprawdzeniem, czy karty nie ma już
ktoś inny w domenie. Poza tym **wiadomości SMTP** nazywają serwer, który przestał odpowiadać, po imieniu, a **strona
główna projektu** i jej dokumenty opisują już wszystko, co weszło do wydań 0.14.0–0.16.1, z nowymi zrzutami ekranu.
AdMng Watchdog działa bez zmian (zob. jego rozdział niżej).

> **Wersja zapoznawcza ({{VERSION}}).** Przypisywanie kart przeszło testy jednostkowe, testy modeli widoku na fałszywym
> katalogu, testy interfejsu na Windows (prawdziwe okna, klawisze czytnika symulowane) i testy integracyjne na
> kontrolerze Samba AD. **Nie było jeszcze uruchamiane z prawdziwym czytnikiem ani na prawdziwej domenie Windows Server
> i nikt go jeszcze nie obejrzał na ekranie** – potwierdzi to pilotaż (scenariusze A12–A17).
> Lista kontrolna pilotażu: [PILOTAZ.md](https://github.com/DarienRahl/AD_MNG/blob/v{{VERSION}}/docs/PILOTAZ.md).

## Pobieranie

{{DOWNLOADS}}

## Nowe: Przypisywanie kart RFID

Karty zbliżeniowe MIFARE Classic 1K można teraz przypisywać użytkownikom, skanując jedną kartę po drugiej czytnikiem w
trybie klawiatury (np. Elatec TWN4): każdy odczyt zapisuje numer seryjny karty (UID) w atrybucie, który wybierzesz –
domyślnie `serialNumber`. **Gdzie:** menu *Akcja* i menu kontekstowe listy obiektów → *Przypisz karty…* (także paleta
poleceń, Ctrl+K), dla zaznaczonych kont użytkowników (także `inetOrgPerson`); jedno zaznaczone konto wystarczy. Inne
zaznaczone obiekty są pomijane, a okno mówi, ile ich było. Zapis idzie, jak każda zmiana, przez plan zmian z podglądem.
Instrukcja: [KARTY.md](https://github.com/DarienRahl/AD_MNG/blob/v{{VERSION}}/docs/KARTY.md) (po angielsku:
[CARDS.md](https://github.com/DarienRahl/AD_MNG/blob/v{{VERSION}}/docs/en/CARDS.md)).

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
  kartę*, wejście (szesnastkowo albo dziesiętnie, przedrostek i przyrostek do usunięcia, *Akceptuj inne długości*,
  *Kończ wiersz po przerwie*), wyjście (szesnastkowo wielkimi albo małymi literami, dziesiętnie albo *Tak jak
  wysłano*, kolejność bajtów, separator, zera wiodące), format numerów wpisywanych ręcznie, przykład i podgląd ostatniego
  skanu w nowym formacie. *Zastosuj* mówi, co zrobi („Zastosuj – 30 zeskanowanych kart zostanie pokazanych w nowym formacie”), a gdy
  któraś karta nie pasuje do nowych ustawień, mówi dlaczego i nie da się go nacisnąć; *Anuluj* odrzuca zmiany.
- **Wpisz numer…** (Alt+T). Numer nadrukowany na karcie, z własnym formatem (domyślnie dziesiętnie); karta jest
  oznaczona *Wpisano ręcznie* i ostrzeżeniem w podglądzie. Odczyt z czytnika wpadający w to pole jest odrzucany.
- **Klawiatura i czytnik.** Okno samo pilnuje, dokąd trafia odczyt: znaki wpisane w dowolnym miejscu okna – także gdy
  fokus jest na przycisku, na liście osób, na *Zamknij* albo *Podgląd* czy w otwartym menu kontekstowym – trafiają do
  pola skanowania, więc spacja i Enter odczytu niczego nie naciskają; Tab albo Enter, który czytnik wysyła zaraz po
  końcu wiersza, jest pomijany, a pojedyncza spacja na przycisku nadal go naciska. Po aktywowaniu okna fokus ma pole
  skanowania, a notatka mówi *Gotowy – zeskanuj kartę: …* albo *Wstrzymano – to okno nie ma klawiatury*. Na kroku
  *Podgląd* i dalej albo przy otwartych *Ustawieniach…* odczyt nie jest używany: nic nie zostaje naciśnięte – także
  *Wykonaj* – pole, do którego wpadł, wraca do poprzedniej treści, a okno mówi *Karta została odczytana, gdy okno nie
  było gotowe – nie została użyta*. Czytnik, który nie wysyła końca wiersza, okno rozpoznaje po sekundzie ciszy
  i proponuje *Kończ wiersz po przerwie*.
- **Odczyt w innym oknie programu.** Dopóki okno z kartami jest otwarte, odczyt wpisany do innego okna AD_MNG – na
  przykład do pola arkusza właściwości albo do głównej listy – jest cofany: jego Enter nie naciska *OK* i nie otwiera
  obiektu, pole wraca do poprzedniej treści (pole hasła nie jest odczytywane, a zaznaczenia listy się nie przywraca –
  notatka to mówi), a okno z kartami wychodzi na wierzch z notatką *Karta została odczytana do okna „…” i nie została
  użyta*. Odczytów trafiających do innych programów nie da się zatrzymać – brak dźwięku programu to znak, że karta
  poszła gdzie indziej.
- **Dźwięki.** Przypisana karta – krótki wysoki dźwięk, odrzucony odczyt – niski, coś do sprawdzenia – dwa dźwięki;
  każdemu towarzyszy krótki błysk pola skanowania i panelu osoby bieżącej (także przy wyłączonych dźwiękach i przez
  pulpit zdalny bez dźwięku). Dźwięki powstają w pamięci programu, nie zależą od schematu dźwięków Windows i wyłącza je
  pole *Dźwięki* w *Ustawieniach…* okna.
- **Osoby, które mają już kartę,** są domyślnie pomijane. Po włączeniu *Także osoby, które mają już kartę* nowa karta
  zastępuje starą – zgubiona karta przestaje działać – a *Zachowaj też starą kartę* w szczegółach wiersza dodaje nową
  obok starej. Karta, którą osoba już ma w innym formacie, jest *Już ma*; *Zapisz w wybranym formacie* przepisuje ją.
- **Zapis, cofnięcie, zamknięcie.** *Podgląd* pokazuje zmiany z uwagami w filtrze *Ostrzeżenia*, potem *Wykonaj*, *Ponów
  nieudane* i *Cofnij* całej partii jak w edytorze zbiorczym – każdy zapis tylko wtedy, gdy wartości odczytane przez plan
  się nie zmieniły (w atrybucie wielowartościowym, np. `serialNumber`, inna wartość, którą ktoś w międzyczasie dodał,
  zostaje obok karty). Zamknięcie okna z kartami, które nie zostały zapisane, pyta (*Najpierw wyeksportuj listę*);
  *Eksportuj listę…* zapisuje nazwiska, loginy i niezapisane numery kart do pliku CSV (plik zawiera numery kart – chroń
  go jak dane systemu kontroli dostępu). Po zakończeniu sesji okna osoby i skany zostają widoczne do eksportu.
- **Nic nie trafia na dysk** poza plikiem, który sam wyeksportujesz. Numery kart, zdjęcia i lista osób istnieją tylko w
  pamięci okna i znikają z nim; ustawienia zapamiętują wyłącznie wybory – atrybut, formaty, dźwięki, przerwę między
  znakami odczytu – nigdy numerów kart.
- **Numer seryjny.** Atrybut `serialNumber` nazywa się teraz w programie *Numer seryjny* (po angielsku *Serial number*)
  tam, gdzie las nie ma dla niego opisu wyświetlania – np. w nagłówku kolumny i na liście kolumn do wyboru.

## Inne zmiany

- **Wiadomości do użytkowników przez SMTP: serwer, który przestał odpowiadać, to „Serwer nie odpowiedział na czas”.**
  Gdy serwer SMTP przy połączeniu szyfrowanym (STARTTLS albo TLS od początku) nie odpowiedział w czasie z ustawień,
  *Testuj połączenie* i raport wysyłki mówiły „Połączenie zostało przerwane”, choć połączenie trwało – teraz mówią, że
  serwer nie odpowiedział na czas, jak przy połączeniu bez szyfrowania.
- **Dokumentacja: strona główna, pilotaż i wdrożenie Watchdoga.** README opisuje już wszystko, co weszło do wydań
  0.14.0–0.16.1 (zakładanie kont z Excela, przegląd AD CS, okno PowerShell, odnowa interfejsu, wyszukiwanie i porządki
  w GPO), a roadmapa, znane ograniczenia i tabela pokrycia odpowiadają wydanym wersjom; roadmapa ma też nową, planowaną
  pozycję fazy 4 – wyciąganie wartości z całego OU (z podfolderami) do schowka lub pliku CSV. Pilotaż kończy się dopiero
  wtedy, gdy wynik mają także scenariusze okna PowerShell (PW), odnowy interfejsu (I) i lista kontrolna komputerów.
  Instrukcja wdrożenia AdMng Watchdog każe instalować pakiety z najnowszego wydania zamiast z 0.3.0.

## AdMng Watchdog {{VERSION}}

- Bez zmian w działaniu usługi i bez migracji bazy.

## Aktualizacja z {{PREVIOUS}}

- **AD Manager:** rozpakuj archiwum w miejsce poprzedniego; ustawienia w `%APPDATA%\AdMng` zostają bez zmian.
- **AdMng Watchdog:** aktualizacja nie jest potrzebna (bez zmian w działaniu); pakiet {{VERSION}} można zainstalować
  `apt install ./admng-watchdog_{{VERSION}}-1_amd64.deb`.
- **Powrót do {{PREVIOUS}}:** bez ograniczeń (starsza wersja pomija nowe ustawienia).

## Znane ograniczenia

- Wszystkie ograniczenia z wersji {{PREVIOUS}} obowiązują nadal.
- **Przypisywanie kart RFID – tylko czytnik w trybie klawiatury.** Czytniki PC/SC (CCID) i na porcie COM nie są
  czytane. Okno z kartami musi być na wierzchu (mieć klawiaturę), a odczytów, które trafią do innych programów, nie da się
  zatrzymać – znakiem jest piknięcie czytnika bez dźwięku programu. Przez pulpit zdalny tempo klawiszy jest niepewne:
  skany mogą dostać uwagę *Wpisano ręcznie*.
- **Sprawdzanie, czy karta jest już przypisana,** obejmuje jeden wybrany atrybut, osoby (użytkowników, `inetOrgPerson`
  i kontakty) i jedną domenę – nie widzi komputerów, innych domen lasu, wartości, których konto nie może odczytać, karty
  zapisanej przed chwilą na innym kontrolerze (replikacja) ani skanów drugiego okna z kartami. Wartości złożone z samych
  cyfr mogą pasować w dwóch odczytaniach (szesnastkowo i dziesiętnie), więc rzadko inna karta wygląda na zajętą – tej
  wersji nie da się tego obejść.
- **Karty: bez formatów Wiegand i kodu obiektu** – zapis *Tak jak wysłano* przenosi taki wiersz bez zmian.
- **Przypisywania kart nie sprawdzono z prawdziwym czytnikiem ani w domenie Windows Server:** testy interfejsu na Windows
  symulują klawisze czytnika. Ustawienia i tempo TWN4, numery wydrukowane na kartach, *Porównaj z zapisaną kartą* na
  prawdziwych danych, `serialNumber` w Windows Server AD i czas odczytu kart w dużej domenie potwierdzi pilotaż
  (scenariusze A12–A17 w PILOTAZ.md).

## Co dalej

Pilotaż według listy kontrolnej [PILOTAZ.md](https://github.com/DarienRahl/AD_MNG/blob/v{{VERSION}}/docs/PILOTAZ.md),
także scenariuszy A12–A17 przypisywania kart z prawdziwym czytnikiem. Dalej **szkielet strony** (V3: nagłówek strony,
karta paska narzędzi, pasek listy), **wystawianie certyfikatów** z szablonów urzędu (P2), **powłoka** (V4: pasek tytułu
z wyszukiwaniem, obszary, strona startowa) i **DNS i DHCP** (ścieżka N). Na roadmapie czeka też okno **Wyciągnij
wartości…** (faza 4): wybrany atrybut użytkowników albo komputerów całego OU z podfolderami – do schowka (np. do pola
„Do” w Outlooku i Teams) albo do pliku CSV. AdMng Watchdog na razie nie dostaje nowych funkcji.

## English summary

AD Manager {{VERSION}} (preview) adds **RFID card assignment**: *Assign cards…* (the *Action* menu and the object list's
context menu, for the selected user accounts) opens a window in which MIFARE Classic 1K cards are scanned one after
another with a reader in keyboard mode (e.g. Elatec TWN4), and each card's serial number (UID) goes to the attribute you
choose – `serialNumber` by default – through the change plan with preview, execute, retry of failures and undo. Every
scan is checked at once against the cards already assigned in the domain, also when they are stored in another format;
the window has a reader check, input and output formats, manual entry of printed numbers, a guard that keeps scans out
of the program's other windows, tones and an export of cards not yet written. Card numbers, photos and the list of
people stay in memory only
([CARDS.md](https://github.com/DarienRahl/AD_MNG/blob/v{{VERSION}}/docs/en/CARDS.md)). It was tested with simulated reader
keys only: a real reader and a Windows Server domain are for the pilot
([PILOT.md](https://github.com/DarienRahl/AD_MNG/blob/v{{VERSION}}/docs/en/PILOT.md), scenarios A12–A17). Direct SMTP
now reports a server that stops answering on an encrypted connection as a timeout, and the main page and its documents
describe everything released up to 0.16.1, with new pictures. AdMng Watchdog is unchanged.
