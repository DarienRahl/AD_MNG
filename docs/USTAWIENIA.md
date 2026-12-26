[English](en/SETTINGS.md) · **Polski**

# Ustawienia Sternika AD

Prawie wszystko, co Sternik AD pamięta między uruchomieniami – język i wygląd, sposób łączenia się z domeną, listy i
eksport, progi potwierdzeń, wysyłka wiadomości, karty, komputery, zasady grupy, Watchdog – jest w jednym oknie:
**Narzędzia → Ustawienia** (Ctrl+,). Każda kategoria jest też w palecie poleceń (Ctrl+K) jako *Ustawienia: …*, np.
*Ustawienia: Listy i eksport*, i otwiera okno od razu na niej.

Ustawienia są **wspólne dla wszystkich okien programu** (tytuł okna: *Ustawienia (wspólne dla wszystkich okien)*) i dla
wszystkich połączeń; zapisane od razu obowiązują w każdym otwartym oknie. Program trzyma je w pliku
`%APPDATA%\AdMng\settings.json`: Twoje wybory i to, co zapisałeś – nazwy, nazwy wyróżniające kontenerów, filtry LDAP,
szablony – nigdy danych odczytanych z katalogu ani haseł (rozdział 15).

Okno ma po lewej pole **Szukaj w ustawieniach** i listę jedenastu kategorii w trzech grupach, po prawej stronę wybranej
kategorii: nagłówek z nazwą, jednym zdaniem opisu i rozdziałem tego przewodnika, a pod nim karty – każde ustawienie na
własnej karcie z jednym zdaniem, co robi; dłuższe działy (np. *Bezpośrednio przez SMTP*, *Zdalne akcje*) są rozwijanymi
kartami. Nic nie zmienia się, dopóki nie klikniesz **Zapisz**; **Anuluj** odrzuca zmiany (rozdział 12).

Projekt dla programistów (po angielsku): [dev/v5-settings.md](dev/v5-settings.md).

> **Stan:** okno ustawień w tej postaci weszło do wersji 1.0.0. Jest sprawdzone testami automatycznymi – modelu na
> Linuksie i interfejsu na Windows – ale nikt go jeszcze nie oglądał na ekranie; potwierdzi to pilotaż (rozdział 16).

---

## 1. Ogólne

*Co program robi po uruchomieniu, jak informuje o zdarzeniach i jak wygląda.*

| Ustawienie | Co robi | Domyślnie |
|---|---|---|
| **Język** | język interfejsu: *Domyślny systemu*, *Polski*, *English*; wiadomości do użytkowników mają własny język domyślny (rozdział 5) | *Domyślny systemu* |
| **Po uruchomieniu** | *Pokaż okno połączenia* albo *Od razu połącz (ostatnie połączenie)* | *Pokaż okno połączenia* |
| **Powiadomienia** | jak długo widać komunikaty w rogu okna: *Standardowo (5–12 s)*, *Dłużej (10–24 s)*, *Aż je zamknę* | *Standardowo (5–12 s)* |

**Od razu połącz (ostatnie połączenie)** łączy od razu tylko **pierwsze okno** po uruchomieniu programu i tylko
ostatnim zapisanym połączeniem, które używa **Twojego konta Windows** – nigdy nie jest potrzebne hasło. Przytrzymanie
**Shift** podczas uruchamiania pokazuje okno połączenia; nowe okno (Ctrl+Shift+N) i *Rozłącz* pokazują je zawsze.
Połączenie, które się nie uda, zostawia okno połączenia z komunikatem, jak po kliknięciu *Połącz*.

**Powiadomienia:** przy *Standardowo* błąd zostaje 12 s, ostrzeżenie 8 s, pozostałe 5 s; *Dłużej* – dwa razy tyle; *Aż
je zamknę* – bez limitu czasu. W rogu okna widać najwyżej cztery komunikaty; piąty zastępuje najstarszy, także przy *Aż
je zamknę*. Zmiana obowiązuje od następnego komunikatu.

### Wygląd

| Ustawienie | Co robi | Domyślnie |
|---|---|---|
| **Motyw** | *Jasny*, *Ciemny* albo *Zgodnie z systemem* | *Zgodnie z systemem* |
| **Ikony** | *Kolorowe* obrazki albo *Jednobarwne* symbole; w trybie dużego kontrastu zawsze jednobarwne | *Kolorowe* |
| **Tło** | *Zgodnie z motywem* (w Windows 11 materiał Mica) albo *Jednolite* – dla sesji pulpitu zdalnego i wolniejszych komputerów; działa po ponownym uruchomieniu programu | *Zgodnie z motywem* |
| **Animacje** | *Zgodnie z systemem Windows* (ustawienie systemu „Efekty animacji”; bez akceleracji sprzętowej animacji nie ma), *Włączone*, *Wyłączone*; wskaźniki postępu działają zawsze | *Zgodnie z systemem Windows* |

Język i motyw zmieniają się zaraz po kliknięciu *Zapisz*.

## 2. Połączenia

*Zapisane połączenia, co otwiera się po połączeniu i jak długo program czeka na kontroler domeny.*

| Ustawienie | Co robi | Domyślnie |
|---|---|---|
| **Zapisane połączenia** | liczba zapisanych połączeń; dodajesz, zmieniasz i usuwasz je w oknie połączenia, hasło nigdy nie jest zapisywane; przycisk *Nowe połączenie w nowym oknie…* | – |
| **Po połączeniu otwórz** | kontener pokazany w pierwszej karcie: *Domenę*, *Ostatni kontener tej domeny* albo *Przypięty kontener: …* (lista przypiętych kontenerów) | *Domenę* |

**Ostatni kontener tej domeny** to najnowsza z ostatnich lokalizacji (rozdział 3), która należy do domeny połączenia.
Gdy wybranego kontenera nie ma w tej domenie albo już nie istnieje, pierwsza karta pokazuje domenę i mówi dlaczego.
Gdy kontroler domeny nie odpowie w porę albo jest zajęty, karta otwiera wybrany kontener i sama pokazuje błąd odczytu,
jak każda lista. *Rozłącz* albo *Zmień kontroler domeny* w trakcie tego odczytu nie kończy się komunikatem o błędzie, a
kontener kliknięty w tym czasie w drzewie zostaje wybrany. Zapisywana jest tylko nazwa wyróżniająca kontenera.

### Zaawansowane

Rozwijana karta *Zaawansowane* (domyślnie zwinięta):

| Ustawienie | Co robi | Zakres, domyślnie |
|---|---|---|
| **Limit czasu zapytania** | ile sekund kontroler domeny może odpowiadać na jedno zapytanie; własny limit kontrolera (zwykle 120 s) nadal obowiązuje | 15–120 s, 60 s |
| **Limit czasu łączenia** | po ilu sekundach niedostępny kontroler domeny zostanie zgłoszony | 3–60 s, 10 s |

Oba limity działają od następnego połączenia; *Zmień kontroler domeny* zachowuje limity bieżącego połączenia.

## 3. Listy i eksport

*Jak listy obiektów czytają i pokazują katalog oraz jak są eksportowane i kopiowane.*

| Ustawienie | Co robi | Zakres, domyślnie |
|---|---|---|
| **Rozmiar strony LDAP** | ile obiektów kontroler domeny wysyła w jednej stronie (AD wysyła najwyżej 1000) | 50–5000, 500 |
| **Nieaktywne po (dniach)** | szybki filtr *Nieaktywne* i wbudowane widoki nieaktywnych użytkowników i komputerów | 1–3650, 90 |
| **Wygasające w ciągu (dni)** | szybki filtr *Wygasające*, wbudowany widok wygasających kont i znacznik *Konto wygasa* w wyszukiwaniu właściciela karty | 2–365, 30 |
| **Odświeżaj listy automatycznie** | otwarty kontener sam się odświeża, gdy ktoś inny zmieni jego obiekty | włączone |
| **Wiersz szybkich filtrów** | filtry nad listami obiektów, we wszystkich oknach naraz (także w wynikach okna *Znajdź*); to samo ustawienie zmienia przycisk na pasku narzędzi i *Widok → Pokaż filtry* | włączone |
| **Panel szczegółów** | podsumowanie zaznaczonego obiektu po prawej (Ctrl+D) | włączone |
| **Funkcje zaawansowane** | kontenery systemowe, np. *System* i *LostAndFound*, jak w ADUC; po zapisaniu drzewo każdego okna wczytuje się na nowo | wyłączone |
| **Własne kolumny** | liczba list, w których wybrałeś kolumny; *Przywróć domyślne kolumny* | – |
| **Ostatnie lokalizacje** | liczba ostatnio otwieranych kontenerów (najwyżej 30); *Wyczyść* | – |

Przeglądy kont i komputerów mają **własne** liczby dni (ustawiane w ich oknach) – liczby z tej kategorii ich nie
zmieniają.

*Przywróć domyślne kolumny* i *Wyczyść* działają po kliknięciu *Zapisz* i są liczone jako niezapisane zmiany: otwarte
listy wracają wtedy do domyślnych kolumn, a lista ostatnich lokalizacji – pusta – we wszystkich oknach. Tego nie da się
cofnąć.

### Eksport i kopiowanie

| Ustawienie | Co robi | Domyślnie |
|---|---|---|
| **Separator CSV** | znak między kolumnami w eksportowanych plikach CSV: *Jak w ustawieniach regionalnych Windows* (w polskich ustawieniach średnik), *Średnik (;)*, *Przecinek (,)*, *Tabulator* | jak w ustawieniach regionalnych |
| **Kodowanie CSV** | *UTF-8 z BOM (Excel)* albo *UTF-8 bez BOM* – bez znacznika BOM Excel zgaduje kodowanie | *UTF-8 z BOM (Excel)* |
| **Separator adresów e-mail** | między adresami w *Kopiuj jako → Adres e-mail* i przy kopiowaniu adresów członków grupy: *Średnik (Outlook)*, *Przecinek*, *Jeden w wierszu* | *Średnik (Outlook)* |

Separator i kodowanie obowiązują we **wszystkich eksportach CSV** programu (listy, przeglądy, komputery, dzienniki
zdarzeń, Watchdog, `Export-AdmList` okna PowerShell – tam `-Delimiter` podany w poleceniu ma pierwszeństwo). Raporty
HTML zostają w UTF-8 z BOM. Przy wczytywaniu pliku CSV program nadal sam rozpoznaje separator. Starego kodowania
Windows-1250 program nie oferuje: po cichu gubi ono znaki spoza strony kodowej.

## 4. Zmiany

*Kiedy program pyta przed zapisem i ile zapisuje naraz.*

| Ustawienie | Co robi | Zakres, domyślnie |
|---|---|---|
| **Pytaj o potwierdzenie powyżej (obiektów)** | powyżej tej liczby zmiana otwiera podgląd i prosi o wpisanie liczby obiektów | 1–100 000, 25 |
| **Równoległe operacje zbiorcze** | ile obiektów operacja zbiorcza zmienia jednocześnie na kontrolerze domeny | 1–16, 4 |

Usuwanie, przenoszenie i resetowanie haseł pytają **zawsze**, bez względu na próg. Program ma trzy progi potwierdzenia,
każdy dla swojego narzędzia: zmiany w katalogu (tu, 25), wiadomości do użytkowników (rozdział 5, 10) i Korespondencja
(rozdział 6, 20).

## 5. Wiadomości e-mail

*Kto wysyła wiadomości do użytkowników, jak i z jakimi limitami.* Wiadomości do użytkowników (*Wyślij wiadomość…*) to
wiadomości z szablonów z danymi kont – np. „Twoje hasło wygasa …”. Strona składa się z rozwijanych kart:

| Karta | Co zawiera |
|---|---|
| **Nadawca** | *Adres nadawcy*, *Nazwa nadawcy*, *Adres odpowiedzi*, *DW każdej wiadomości* (np. helpdesk), *Mój adres do wiadomości testowych* |
| **Limity i bezpieczeństwo** | *Domyślny język wiadomości* (dla odbiorców bez preferowanego języka; polski), *Wiadomości na minutę* (30), *Odbiorców na dobę* (10 000), *Potwierdzenie wpisaniem liczby powyżej (wiadomości)* (10), *Dozwolone domeny łączy* (jedna w wierszu – łącza w wiadomościach mogą prowadzić tylko do nich) |
| **Sposób wysyłki** | *Automatycznie* (Watchdog albo SMTP, nigdy Outlook), *Przez usługę Sternik Watchdog*, *Przez Outlooka*, *Bezpośrednio przez SMTP*; przy *Przez Outlooka* także *Konto Outlooka* (z *Pobierz konta z Outlooka*; puste – konto domyślne profilu) i *W imieniu nadawcy* |
| **Bezpośrednio przez SMTP** | nagłówek pokazuje serwer; *Serwer SMTP*, *Port SMTP* (587), *Szyfrowanie (TLS)* (*STARTTLS wymagany (zalecane)*), *Certyfikat serwera* (*Zaufany przez system Windows* albo jeden przypięty certyfikat), *Uwierzytelnianie SMTP* (*Brak (przekaźnik)*, *Bieżące konto Windows (Kerberos/NTLM)*, *Nazwa użytkownika i hasło*), *Nazwa użytkownika SMTP*, *Domena EHLO*; przyciski *Testuj połączenie*, *Wyślij wiadomość testową do mnie* i *Przypnij certyfikat z testu* |
| **Zwroty grzecznościowe** | atrybuty tytułu i płci, wartości płci, zwroty neutralne, zachowanie przy nieznanej płci; listy imion z płcią i tabela tytułów (domyślnie zwinięta) |
| **Podgląd i daty** | *Podgląd sformatowany* (włączony: wiadomości HTML tak, jak będą wyglądać; wyłączony: tylko źródło HTML) i *Strefa czasowa dat* (`Europe/Warsaw`) |

- **Hasło SMTP** wpisujesz w oknie, a program trzyma je **tylko w pamięci** – nigdy nie trafia do pliku ustawień ani do
  eksportu. Testy połączenia i wiadomość testowa mówią w wierszu stanu, jak się skończyły.
- Tryb TLS, który może wysłać bez szyfrowania (*STARTTLS, jeśli dostępny*, *Bez szyfrowania*), trzeba potwierdzić na
  tym komputerze (*Rozumiem ryzyko*); wybranie innego trybu albo przywrócenie domyślnego usuwa to potwierdzenie.
- **Strefa czasowa dat** – daty w wiadomościach i w Korespondencji („hasło wygasa …”) są zapisywane w tej strefie. Lista
  pokazuje nazwy stref Windows (domyślna, `Europe/Warsaw`, to strefa UTC+01:00 z Warszawą w nazwie), a plik zapisuje
  identyfikator IANA, więc otwarcie i zapisanie okna niczego nie zmienia także na komputerze z inną listą stref.
- Otwarte okno wiadomości od razu stosuje zapisany *Podgląd sformatowany*; strefa czasowa obowiązuje od następnego
  planowania albo odczytu z katalogu.

## 6. Korespondencja (Outlook)

*Zasady Korespondencji. Opcje wiadomości ustawia się w jej oknie.*

| Ustawienie | Co robi | Zakres, domyślnie |
|---|---|---|
| **Pytaj o potwierdzenie powyżej (wiadomości)** | powyżej tej liczby wysyłka prosi o wpisanie liczby wiadomości | 1–100 000, 20 |
| **Przechowuj dziennik „już wysłane” (dni)** | jak długo dziennik pamięta, kto dostał wiadomość; krótszy czas szybciej zapomina | 1–3650, 365 |
| **Plik z Pobranych** | *Wczytaj CSV z Pobranych* czyta najnowszy plik pasujący do tego wzorca (sama nazwa pliku, bez folderu) | `*kontakty*.csv` |

Próg obowiązuje od następnej wysyłki, wzorzec – od następnego kliknięcia *Wczytaj CSV z Pobranych* (także w otwartym
oknie), czas przechowywania – od następnego wczytania dziennika. Temat, podpis, szablony, pola i skrzynki ustawia się w
oknie Korespondencji, razem z wiadomością: karta *Opcje wiadomości i szablony* ma przycisk *Otwórz Korespondencję
(Outlook)*. Instrukcja: [KORESPONDENCJA.md](KORESPONDENCJA.md).

## 7. Karty

*Czytnik i numery kart – używane przy przypisywaniu kart i wyszukiwaniu ich właścicieli.*

| Ustawienie | Co robi | Domyślnie |
|---|---|---|
| **Atrybut karty** | atrybut, który zapisuje *Przypisz karty…* i który zawsze przeszukuje *Znajdź właściciela karty…*; lista ze schematu domeny okna | `serialNumber` |
| **Szukaj także w** | najwyżej dwa dodatkowe atrybuty przeszukiwane przy wyszukiwaniu właściciela karty | brak |
| **Format czytnika** | co wysyła czytnik (*Czytnik wysyła*), jak numer jest zapisywany w wybranym atrybucie (*Zapisywane jako*) i czy format potwierdził skan kontrolny; tylko do odczytu, z przyciskiem *Znajdź właściciela karty…* | szesnastkowo |
| **Pokazuj zdjęcia** | wyszukiwanie właściciela karty pokazuje zdjęcie osoby z katalogu; nigdy nie jest zapisywane | włączone |
| **Dźwięki** | dźwięki programu przy odczycie karty; piknięcie czytnika bez dźwięku programu oznacza, że skan trafił gdzie indziej | włączone |

- **Atrybut karty i *Szukaj także w*** wybiera się z tych samych list co w oknach kart (grupy *Sugerowane*, *Nazwa
  wskazuje na kartę*, *Inne atrybuty* – [KARTY.md, rozdział 5](KARTY.md#5-ustawienia)). Listy powstają ze schematu
  domeny okna, z którego otworzono ustawienia; **bez połączenia** są nieaktywne, a strona mówi *Połącz się, aby wybrać
  atrybut kart i zobaczyć jego typ.* (wybrane nazwy zostają).
- Pod atrybutem strona pokazuje jego składnię i domenę, której schemat odczytała, np. *uLLegPracCSN · Ciąg Unicode ·
  schemat domeny contoso.test* – od składni zależy, jak kontroler porównuje wartości.
- To **jeden** atrybut kart: ten sam zapisuje *Przypisz karty…* i przeszukuje *Znajdź właściciela karty…*; *Szukaj
  także w* tylko dokłada atrybuty do wyszukiwania. Ustawienie jest wspólne dla wszystkich domen.
- **Inny atrybut karty** – wybrany tutaj, przywrócony do domyślnego albo zaimportowany – sprawia, że następne
  przypisywanie kart zaczyna się od skanu kontrolnego (pigułka: *Niepotwierdzone – następne przypisywanie zacznie się od
  skanu kontrolnego*).
- **Format czytnika** zmieniasz tam, gdzie jest czytnik: ⚙ w wyszukiwaniu właściciela karty albo *Ustawienia…* w
  *Przypisz karty…* – tam jest przykład i skan kontrolny. *Zapisywane jako* pokazuje zapis numeru w wybranym atrybucie
  tak, jak odczyta go przypisywanie kart (atrybut przyjmujący tylko cyfry dostaje zapis dziesiętny).

Program zapisuje tylko wybory – nazwy atrybutów i format – nigdy numeru karty, skanu, nazwiska ani zdjęcia.

## 8. Komputery

*Zdalne akcje, ponowne uruchomienia i raporty komputerów.* Rozwijane karty:

| Karta | Co zawiera |
|---|---|
| **Zdalne akcje (WinRM, Kerberos)** | *Limit czasu zdalnych akcji (sekundy)* (5–300, 30), *Port WinRM* (puste: 5985 dla HTTP albo 5986 dla HTTPS), *Używaj HTTPS do zdalnych akcji* (wyłączone), *Odświeżaj też zasady użytkowników* (wyłączone) |
| **Ponowne uruchomienie** | *Domyślne opóźnienie ponownego uruchomienia (minuty)* (0–1440, 10), *Domyślny komunikat o ponownym uruchomieniu* (puste: tekst wbudowany w języku interfejsu) |
| **Własne daty końca wsparcia** | *Ostrzegaj przed końcem wsparcia (dni naprzód)* (90; ustawiane także w przeglądzie komputerów) i tabela własnych dat (kompilacja, klasa wydania, data), które mają pierwszeństwo przed wbudowanym katalogiem – np. po wykupieniu ESU |
| **Oczekiwane kontenery (raport „Komputery w niewłaściwych OU”)** | gdzie powinny być stacje robocze i serwery: jeden kontener w wierszu, `{domain}` oznacza domenę połączenia |

Które raporty przeglądu komputerów są uruchamiane, ich parametry i zakres ustawia się w przeglądzie: karta *Raporty
przeglądu komputerów* ma przycisk *Otwórz przegląd komputerów*. Szczegóły: [KOMPUTERY.md, rozdział
6](KOMPUTERY.md#6-ustawienia-kategoria-komputery).

## 9. Zasady grupy i certyfikaty

*Zasady grupy i usługi kluczy publicznych w drzewie, kopie zapasowe i ostrzeżenia o wygasaniu.*

| Ustawienie | Co robi | Domyślnie |
|---|---|---|
| **Zasady grupy w drzewie** | węzły zasad grupy pod domeną; to samo co *Widok → Zasady grupy w drzewie* | włączone |
| **Kopia przed usunięciem** | usunięcie obiektu zasad grupy najpierw tworzy jego kopię; to samo pole jest w oknie usuwania GPO | włączone |
| **Komentarz kopii** | komentarz proponowany dla każdej nowej kopii zapasowej, najwyżej 500 znaków; `{0}` to data | pusty |

### Certyfikaty

| Ustawienie | Co robi | Zakres, domyślnie |
|---|---|---|
| **Usługi kluczy publicznych w drzewie** | węzeł usług kluczy publicznych pod domeną; to samo co *Widok → Usługi kluczy publicznych w drzewie* | włączone |
| **Próg ostrzeżenia o wygasaniu certyfikatów (dni)** | oznaczane są certyfikaty LDAPS kontrolerów domeny, agentów odzyskiwania kluczy i opublikowane, które wygasają w ciągu tylu dni | 1–3650, 30 |
| **Próg ostrzeżenia o wygasaniu certyfikatów urzędów (dni)** | to samo dla certyfikatów urzędów certyfikacji – odnowienie urzędu trzeba zaplanować | 1–3650, 180 |
| **Folder główny plików kluczy** | folder, w którym okno *Certyfikaty* zapisuje pliki `.pfx` i `.sig` osób (podfolder na osobę) i który skanuje strona *W folderze*; ścieżka lokalna albo udział sieciowy | brak – kreator *Wystaw dla wielu osób…* pyta przy pierwszym przebiegu |
| **Szablon certyfikatów do podpisu** | nazwa (`cn`) szablonu użytego ostatnio; kreator proponuje go następnym razem | brak |
| **Certyfikat agenta rejestracji** | odcisk palca certyfikatu agenta rejestracji wybranego ostatnio; kreator wybiera go, jeśli nadal się nadaje | brak |
| **Długość generowanego hasła** | długość losowych haseł do plików `.pfx` i `.sig` | 12–64, 12 |
| **Wymuś zmianę hasła przy pierwszym użyciu** | domyślny stan przełącznika przebiegu: flaga `00` zamiast `01` w pliku `.sig` – program do podpisu każe zmienić hasło | wyłączone |

Próg ostrzeżenia o wygasaniu certyfikatów obowiązuje też na stronach *W katalogu*, *W folderze*, *W bazie urzędu* i
*Kontrole* okna *Certyfikaty*. Pięć ostatnich ustawień to wartości domyślne kreatora *Wystaw dla wielu osób…* – każdy
przebieg może je zmienić; szyfrowanie pliku `.pfx` (AES-256 albo 3DES) wybiera się przy każdym przebiegu, nie w
ustawieniach. Folder główny i certyfikat agenta zależą od komputera i operatora, więc eksport ustawień ich nie zawiera
(rozdział 14).

Zapisane ustawienie drzewa od razu obowiązuje w drzewie każdego okna. Instrukcje: [ZASADY-GRUPY.md](ZASADY-GRUPY.md) i
[CERTYFIKATY.md](CERTYFIKATY.md) (ustawienia wystawiania: rozdziały 9 i 17).

## 10. Watchdog

*Usługa Sternik Watchdog, z którą łączy się ten komputer.*

| Ustawienie | Co robi |
|---|---|
| **Adres usługi** | tylko do odczytu (*Nie ustawiono*, gdy go nie ma); zmienia się go w karcie Watchdog, która sprawdza certyfikat usługi – przycisk *Otwórz Watchdog* |
| **Przypięty certyfikat** | odcisk certyfikatu usługi, któremu ufa ten komputer (używany tylko wtedy, gdy certyfikat nie pochodzi z zaufanego urzędu certyfikacji); *Usuń przypięcie* usuwa go po kliknięciu *Zapisz*, a następne połączenie znowu prosi o potwierdzenie |

Adres i przypięcie **nie** są przywracane do wartości domyślnych ani eksportowane – potwierdza się je na każdym
komputerze. Instrukcja: [WATCHDOG.md](WATCHDOG.md).

## 11. Zapisane dane

*Co zapisano na tym komputerze, gdzie tym zarządzać i jak przenieść albo przywrócić ustawienia. Nic odczytanego z
katalogu nie jest przechowywane.*

Karty zapisanych elementów podają ich liczbę i miejsce, w którym się nimi zarządza (liczby pochodzą z pliku ustawień):

| Karta | Gdzie się nimi zarządza |
|---|---|
| **Zapisane widoki i przypięte kontenery** | menu *Widok*; przyciski *Importuj widoki...* i *Eksportuj widoki...* |
| **Zapisane filtry** | okno *Zapisane filtry* – przycisk *Zarządzaj…* |
| **Zestawy kontroli przeglądu kont**, **Oznaczenia i reguły uprawnień** | przegląd kont (oznaczenia i reguły – karta *Uprawnienia*) – przycisk *Otwórz przegląd kont* |
| **Profile nazewnictwa** | okno *Zakładanie wielu kont* |
| **Zapisane zapytania dzienników zdarzeń** | dzienniki zdarzeń – przycisk *Otwórz dzienniki zdarzeń* |
| **Filtry Watchdog** | karta Watchdog |
| **Szablony wiadomości** | wiadomości do użytkowników |
| **Szablony Korespondencji** | Korespondencja (Outlook) |

Potem karty **Eksportuj ustawienia** i **Importuj ustawienia** (rozdział 14), **Przywróć wszystkie domyślne** (rozdział
13) i **Folder ustawień** – ścieżka folderu, w którym leży `settings.json`, z przyciskiem *Otwórz folder*.

Przycisk, który prowadzi do innego okna (*Zarządzaj…*, *Otwórz przegląd kont*, *Otwórz Korespondencję (Outlook)* i
inne w tym przewodniku), zamyka okno ustawień – przy niezapisanych zmianach najpierw pyta – i otwiera wskazane okno.

## 12. Wyszukiwanie, znaczniki i zapisywanie

### Wyszukiwanie

**Szukaj w ustawieniach** (Ctrl+F albo F3) przeszukuje nazwy, opisy i słowa kluczowe ustawień w języku interfejsu. Nazwy
pasują także bez polskich znaków i z pominiętymi literami (*wyglad* znajduje *Wygląd*), opisy i słowa kluczowe – tylko
wtedy, gdy zawierają każde wpisane słowo (także bez polskich znaków). W polskim interfejsie słowa kluczowe zawierają też
angielskie nazwy techniczne: *SMTP*, *TLS*, *CSV*, *LDAP*, *WinRM*, *BOM*, *Mica*, *theme*.

- Wyniki są pogrupowane według kategorii, z jej nazwą nad grupą; nad wynikami jest *Wyniki dla „…”: N*. Bez wyników:
  *Żadne ustawienie nie pasuje do „…”.* z przyciskiem *Wyczyść wyszukiwanie*.
- **Enter** w polu otwiera pierwszy wynik, Enter albo kliknięcie wiersza – ten wiersz: kategorię, rozwiniętą kartę
  (także zwiniętą, np. *Zwroty grzecznościowe*) i jej pole, wyróżnione na dwie sekundy (bez animacji – obramowaniem).
- **Esc** czyści pole wyszukiwania; kliknięcie kategorii na liście kończy wyszukiwanie i pokazuje jej stronę.

### Znaczniki: Własne, Nie ustawiono, niezapisane zmiany

- **Własne** – preferencja, która różni się od wartości domyślnej; podpowiedź mówi, jaka jest domyślna (*Domyślnie:
  90*).
- **Nie ustawiono** – pusta wartość konfiguracji, np. nadawca, serwer SMTP, oczekiwane kontenery, adres usługi Watchdog.
  Konfiguracja nie ma znacznika *Własne*: po skonfigurowaniu ma się różnić od domyślnej.
- **Przycisk przywracania** (↶) na karcie, której wartość różni się od domyślnej, przywraca domyślną tylko tej karty
  (rozdział 13); karty tylko do odczytu go nie mają.
- **Niezapisane zmiany: N** na dole okna liczy zmienione ustawienia; kategoria ze zmianami ma na liście kropkę, a
  kategoria z niepoprawną wartością – znak błędu. Czytnik ekranu mówi to słowami (*Listy i eksport, niezapisane zmiany:
  2*).

### Zapisz, Anuluj i niepoprawne wartości

- **Zapisz** zapisuje tylko wartości zmienione w oknie – wartości, które w tym czasie zapisało inne okno programu (np.
  folder ostatniej kopii GPO), zostają. Bez żadnej zmiany niczego nie zapisuje: plik ustawień zostaje bez zmian.
- **Anuluj**, Esc albo zamknięcie okna przy niezapisanych zmianach pyta *Odrzucić niezapisane zmiany (N)?*; Enter i Esc
  odpowiadają „nie” i okno zostaje.
- **Niepoprawna wartość** (np. liczba spoza zakresu) wyłącza *Zapisz*; komunikat o błędzie na dole strony ma przycisk
  *Pokaż*, który przechodzi do kategorii, otwiera kartę tej wartości i ustawia w niej kursor. Dopóki wartość w
  *Wiadomości e-mail*, *Komputery* albo w progach certyfikatów jest niepoprawna, przywracanie wartości domyślnych i
  import czekają.
- Okno ustawień jest modalne: dopóki jest otwarte, inne okna programu czekają (operacje w tle trwają dalej).

### Klawiatura i czytnik ekranu

| Klawisz | Działanie |
|---|---|
| Ctrl+, | otwiera okno ustawień |
| Ctrl+F, F3 | pole wyszukiwania |
| Ctrl+Tab, Ctrl+Shift+Tab | następna i poprzednia kategoria (także gdy kursor jest na liście kategorii) |
| Tab | wyszukiwanie → kategorie → karty strony (jedno zatrzymanie na kartę, rozwijana karta – nagłówkiem) → *Zapisz*, *Anuluj* |
| Enter | *Zapisz* (poza polem wyszukiwania, listą wyników i polami wielowierszowymi) |
| Esc | czyści wyszukiwanie; bez wyszukiwania – *Anuluj* |

Pole każdej karty ma nazwę karty i jej opis; preferencja różna od domyślnej ma stan *Własne*. Nagłówek strony jest
nagłówkiem poziomu 1, rozdziały i rozwijane karty – poziomu 2.

## 13. Przywracanie ustawień domyślnych

Każde przywracanie zmienia tylko to, co widać w oknie – zapisuje je dopiero *Zapisz*, *Anuluj* je odrzuca. Ustawienia
mają pięć rodzajów:

| Rodzaj | Przykłady | Przywracane |
|---|---|---|
| **Preferencje** | język, motyw, progi, liczby dni, separatory, przełączniki | przyciskiem karty, *Przywróć domyślne w tej kategorii* i *Przywróć wszystkie domyślne…* |
| **Konfiguracja** | nadawca i serwer SMTP, WinRM, oczekiwane kontenery, własne daty końca wsparcia, atrybut i format kart, zwroty grzecznościowe | przyciskiem karty albo *Przywróć wszystkie domyślne…* z zaznaczonym polem |
| **Zapisane elementy** | połączenia, widoki, filtry, szablony, zestawy kontroli, profile nazewnictwa, listy imion i tytułów | nigdy |
| **Zapamiętany stan** | ostatnie lokalizacje, własne kolumny, parametry przeglądów, ostatni folder kopii GPO | nigdy (kolumny i lokalizacje czyszczą osobne przyciski, rozdział 3) |
| **Decyzje o zaufaniu** | przypięty certyfikat Watchdog, przypięty certyfikat SMTP, zgoda na wysyłkę bez szyfrowania, potwierdzenie skanu kontrolnego | nigdy (zgoda i potwierdzenie znikają, gdy przywrócony zostanie ich tryb TLS albo atrybut kart, rozdziały 5 i 7; przypięcie Watchdog usuwa *Usuń przypięcie*, rozdział 10) |

- **Przycisk karty** (↶) przywraca jedną preferencję albo wartość konfiguracji.
- **Przywróć domyślne w tej kategorii** (na dole strony) przywraca preferencje tej kategorii – nigdy konfiguracji.
- **Przywróć wszystkie domyślne…** (*Zapisane dane*) przywraca wszystkie preferencje. Z zaznaczonym polem *Także
  konfigurację, m.in. nadawcę i serwer SMTP, atrybut i formaty kart, WinRM, reguły rozmieszczenia* przywraca też całą
  konfigurację poza adresem usługi Watchdog. Przed wykonaniem pyta (*Przywrócić wszystkie ustawienia domyślne?*); Enter
  i Esc odpowiadają „nie”.

Atrybut kart przywrócony do domyślnego (`serialNumber`) sprawia, że następne przypisywanie kart zaczyna się od skanu
kontrolnego (rozdział 7). Zanim przywrócisz konfigurację, możesz wyeksportować ustawienia (rozdział 14) – eksport czeka
jednak, aż zapiszesz albo anulujesz zmiany.

## 14. Eksport i import ustawień

Ustawienia przenosi się na inny komputer albo do kolegi plikiem JSON – w *Zapisanych danych*.

### Eksport

**Eksportuj…** zapisuje **zapisane** ustawienia (nie to, co zmieniono w oknie) w pliku `AdMng-settings-RRRR-MM-DD.json`.
Przy niezapisanych zmianach przycisk jest nieaktywny, a obok jest powód: *Najpierw zapisz albo anuluj zmiany.* Dwa pola
decydują, co jeszcze trafi do pliku:

| Część pliku | Zawartość | Domyślnie |
|---|---|---|
| **Preferencje i konfiguracja** | wszystkie preferencje i konfiguracja z wyjątkiem dwóch części niżej i adresu usługi Watchdog | zawsze |
| **E-mail: nadawca i serwer – Twoje adresy i serwer SMTP** | adres i nazwa nadawcy, adres odpowiedzi, DW, adres do wiadomości testowych, konto Outlooka, serwer SMTP z portem, TLS, sposobem sprawdzania certyfikatu, uwierzytelnianiem, nazwą użytkownika i domeną EHLO | zaznaczone |
| **Połączenia (domena, serwer, nazwa konta – nigdy hasło)** | zapisane połączenia | niezaznaczone |

### Import

**Importuj…** wczytuje plik ustawień do okna:

- Plik innego rodzaju albo większy niż 5 MB jest odrzucany (*To nie jest plik ustawień programu Sternik AD.*).
- Import zmienia tylko ustawienia z części, które plik zawiera, i tylko te, które w nim są – plik starszej wersji nie
  zmienia ustawień, których nie znał. Ustawienie z pliku równe temu w oknie nie jest zmianą, więc drugi import tego
  samego pliku niczego nie zmienia (*Wszystkie ustawienia z pliku są już takie jak tutaj – nic się nie zmieniło.*).
- **Nic nie jest zapisywane** przed kliknięciem *Zapisz*: wiersz stanu mówi *Zaimportowane ustawienia: N (kategorie: M)
  – jeszcze niezapisane. Sprawdź je i kliknij Zapisz.*, a *Anuluj* odrzuca import.
- **Zapisane połączenia** z pliku są dopisywane; połączenie o tej samej nazwie zostaje takie, jakie jest.
- **Zaufanie nie przechodzi z plikiem.** Przypięty certyfikat SMTP i zgodę na wysyłkę bez szyfrowania potwierdza się na
  każdym komputerze: bez nich import przyjmuje *Zaufany przez system Windows* i *STARTTLS wymagany* i mówi o tym
  (*Przypięcie certyfikatu SMTP i ostrzeżenie o TLS potwierdza się na każdym komputerze – sprawdź Wiadomości e-mail →
  Bezpośrednio przez SMTP.*). Adresu usługi Watchdog, przypięcia jej certyfikatu i potwierdzenia skanu kontrolnego
  import nigdy nie ustawia.
- Inny atrybut kart z pliku sprawia, że następne przypisywanie kart zaczyna się od skanu kontrolnego.
- Dopóki w oknie jest niepoprawna wartość *Wiadomości e-mail*, *Komputerów* albo progów certyfikatów, import czeka.

### Co plik zawiera, a czego nie

Plik zawiera tylko Twoje wybory – w tym nazwy wyróżniające kontenerów (np. przypiętego kontenera z rozdziału 2 albo
oczekiwanych kontenerów komputerów) i nazwy atrybutów, które wskazałeś w ustawieniach. **Nigdy:** haseł (także hasła
SMTP), zaufanych certyfikatów i potwierdzeń, adresu usługi Watchdog, folderu głównego plików kluczy i certyfikatu agenta
rejestracji, widoków i filtrów (mają własny eksport), szablonów, profili nazewnictwa, list imion i tytułów,
zapamiętanego stanu ani danych katalogu, numerów kart czy zdjęć. Nazwa pliku nie zawiera nazwy komputera ani
użytkownika.

## 15. Co jest zapisywane i gdzie

| Co | Gdzie | Zawartość |
|---|---|---|
| ustawienia | `%APPDATA%\AdMng\settings.json` | wybory z tego okna, zapisane elementy (połączenia bez haseł, widoki = nazwy + DN + filtry LDAP, filtry, szablony, profile), zapamiętany stan (ostatnie lokalizacje jako DN, kolumny, parametry przeglądów) i decyzje o zaufaniu (odciski certyfikatów, potwierdzenia) |
| obrazki szablonów wiadomości | `%APPDATA%\AdMng\message-images` | obrazki wstawione przez operatora do szablonów |
| dziennik „już wysłane” Korespondencji | `%APPDATA%\AdMng\correspondence\` | skróty adresów, czasy wysyłki i tematy – [KORESPONDENCJA.md, rozdział 11](KORESPONDENCJA.md#11-co-jest-zapisywane-na-dysku-a-co-nie) |
| eksport ustawień | miejsce, które wskażesz | preferencje i konfiguracja (rozdział 14) |
| pliki kluczy certyfikatów | folder główny, który wybierzesz w oknie *Certyfikaty* | zaszyfrowane pliki `.pfx` i `.sig` osób i ich kopie `.bak_<czas>` – Twój eksport, nie ustawienia ([CERTYFIKATY.md, rozdział 18](CERTYFIKATY.md#18-pliki-kluczy)) |

**Nie są zapisywane:** wartości z katalogu, wyniki wyszukiwań, numery kart, skany, zdjęcia, liczby z *Zapisanych danych*
(są liczone z ustawień, dopóki okno jest otwarte), hasła połączeń i hasło SMTP (tylko w pamięci okna), hasła plików
kluczy, klucze prywatne i kody QR okna *Certyfikaty* (tylko w pamięci okna połączenia). Plik `settings.json` jest
wspólny dla wszystkich okien programu; zapisy kilku okien nie nadpisują się nawzajem.

## 16. Ograniczenia i pilotaż

- **Nikt jeszcze nie oglądał okna na ekranie.** Testy interfejsu na Windows sprawdzają nazwy, układ, klawiaturę i
  przypisanie stron; wygląd w motywie jasnym, ciemnym i dużego kontrastu, czytelność przy 1366 × 768 i skalowaniu 125 %
  oraz pracę z czytnikiem ekranu potwierdzi pilotaż (scenariusz I9 w [PILOTAZ.md](PILOTAZ.md)).
- **Rozdział przewodnika w nagłówku strony** jest tekstem, nie łączem: przewodniki nie są dołączane do programu.
- **Okno jest modalne**, a jego rozmiar nie jest zapamiętywany.
- **Ustawienia kart są wspólne dla wszystkich domen**, a listy atrybutów pochodzą ze schematu domeny jednego okna.
- **Powrót do wcześniejszej wersji:** starsza wersja nie zna nowych ustawień (m.in. *Po uruchomieniu*, *Powiadomienia*,
  *Po połączeniu otwórz*, limitów czasu, *Wygasające w ciągu (dni)*, separatorów i kodowania CSV, a także pięciu
  ustawień wystawiania certyfikatów z rozdziału 9) – gdy zapisze swoje ustawienia, wracają one do wartości domyślnych.
