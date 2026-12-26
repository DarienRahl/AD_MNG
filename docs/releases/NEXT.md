<!-- DRAFT of the next release notes (docs/dev/releasing.md). Every user-visible change adds its paragraph here while it
     is being developed. `tools/release/release.sh` turns this file into docs/releases/v<version>.md: it drops this
     comment, fills {{VERSION}}, {{PREVIOUS}} and {{DOWNLOADS}}, and refuses to release while a TODO comment or an
     empty section is left. Sections "Nowe: ...", "Inne zmiany" and "Co dalej" may be removed or repeated; the others
     are required. Notes are in Polish with an English summary at the end. -->
Wersja {{VERSION}} programu **Sternik AD** przynosi osobne, duże okno **Certyfikaty**. Zbiera ono cztery dokumenty
przeglądu PKI z wersji 0.15.0, pokazuje certyfikaty opublikowane na kontach, pliki kluczy w folderze i bazę urzędu
certyfikacji, a przede wszystkim **wystawia certyfikaty do podpisu dokumentów dla wielu osób naraz** – w imieniu każdej
z nich, przez certyfikat agenta rejestracji operatora, z kluczem tylko w pamięci, w plikach `.pfx` z osobnym hasłem dla
każdej osoby – zamiast skryptów, którymi zespół IT robił to dotąd (bez Cygwina i bez OpenSSL). **Plików `.sig` dla
programu do podpisu to wydanie nie tworzy** – przyjdą w późniejszym. Okno
**pracuje też z samym urzędem**: widoki bazy z filtrami po stronie urzędu, zatwierdzanie i odrzucanie żądań, odwołanie,
cofnięcie wstrzymania i publikacja listy CRL – każda akcja przez plan zmian z podglądem i dziennikiem sesji. Nowe są
też: strefy i rekordy DNS z przeglądem bezpieczeństwa (tylko do odczytu), zmiany z okna PowerShell przez plan zmian,
kopiowanie użytkownika, wyciąganie wartości z wielu obiektów, wklejona lista i koszyk obiektów, historia zmian, LAPS,
BitLocker i zasady haseł, opcje uprawnień, adresy e-mail wielu odbiorców, zmiana nazwiska i sufiksu UPN, kopiowanie
członkostw oraz synchronizacja członków grupy (rozdziały *Nowe: …*). Poza tym wersja poprawia listę bardzo dużego
kontenera na kontrolerach domeny Windows Server (rozdział *Inne zmiany*).

> **Przed pilotażem ({{VERSION}}).** Okno *Certyfikaty* przeszło testy jednostkowe, testy modeli widoku na fałszywym
> katalogu i fałszywym urzędzie certyfikacji, testy zgodności plików `.pfx` z OpenSSL na Linuksie, testy
> klienta urzędu na samodzielnym urzędzie zainstalowanym w CI na Windows (zatwierdzanie, odrzucanie, odwołanie,
> wstrzymanie i jego cofnięcie, publikacja listy CRL, widoki bazy) oraz testy interfejsu na Windows. **W domenie z
> urzędem przedsiębiorstwa nie było jeszcze uruchamiane:** wystawiania w imieniu innych osób przez agenta rejestracji,
> ograniczeń agentów rejestracji ani importu plików `.pfx` w Windows nikt jeszcze nie sprawdził na prawdziwym urzędzie.
> Potwierdzą to laboratorium
> ([CERTYFIKATY.md, rozdział 24](https://github.com/DarienRahl/AD_MNG/blob/v{{VERSION}}/docs/CERTYFIKATY.md#24-laboratorium--domena-testowa-windows))
> i scenariusze P9–P23 pilotażu.
> Lista kontrolna pilotażu: [PILOTAZ.md](https://github.com/DarienRahl/AD_MNG/blob/v{{VERSION}}/docs/PILOTAZ.md).

## Pobieranie

{{DOWNLOADS}}

## Nowe: okno Certyfikaty i certyfikaty do podpisu dla wielu osób

**Gdzie:** węzeł *Usługi kluczy publicznych* w drzewie, *Narzędzia → Usługi certyfikatów (AD CS)*, paleta poleceń
(`pki.window`, `pki.issue` …) i *Wystaw certyfikaty…* w menu kontekstowym użytkowników, grup i jednostek
organizacyjnych.

- **Jedno okno na okno połączenia** ze stronami *Start*, *Usługi kluczy publicznych*, *Szablony certyfikatów*,
  *Przegląd bezpieczeństwa AD CS*, *Gotowość na silne mapowanie i NTAuth*, *W katalogu*, *W folderze*, *W bazie
  urzędu*, *Wystaw dla wielu osób…* i *Kontrole*. Cztery dokumenty przeglądu PKI nie
  otwierają się już jako karty okna głównego, tylko jako strony tego okna, i działają jak dotąd.
- **W drzewie** okno otwiera kliknięcie węzła *Usługi kluczy publicznych* albo węzła pod nim, a z klawiatury
  **Enter**. Strzałki tylko przechodzą przez te węzły, a kliknięcie prawym przyciskiem pokazuje menu i okna nie otwiera.
- **Wystaw dla wielu osób…** – kreator: osoby z zaznaczenia, grupy, jednostki organizacyjnej albo listy adresów e-mail
  (szukanych jak w skryptach w `mail`, UPN i `proxyAddresses` w całym lesie), urząd i szablon z AD z objaśnieniem, czego
  szablon wymaga (podpis agenta, eksport klucza, RSA) i z ostrzeżeniami (podmiot w żądaniu, ustalenia ESC, zatwierdzenie
  menedżera), certyfikat agenta z magazynu Windows albo z karty inteligentnej, podgląd planu sprawdzający wszystko przed
  pierwszym wywołaniem urzędu i wyniki. Dane osoby pochodzą z jej konta w AD; klucz powstaje tylko w pamięci i nigdy nie
  trafia do magazynu certyfikatów Windows.
- **Pliki jak w skryptach:** podfolder z loginem osoby i plik `<pierwsza litera imienia><nazwisko>.pfx` bez polskich
  znaków, wcześniejsze pliki jako `.bak_<data>_<godzina>`. Plik `.pfx` jest szyfrowany AES-256 (3DES tylko na życzenie,
  dla Windows Server 2016 i starej Javy). Program sprawdza, czy istniejący folder należy do tej osoby (SID z certyfikatu
  w pliku `.sig`, który zostawiły stare skrypty, albo stary `_owner.txt`, oba tylko do odczytu); folder z samym `.pfx`
  potwierdzasz ręcznie. Poprzedniego certyfikatu ponowne wystawienie nie odwołuje – zrobisz to na *W bazie urzędu* albo
  z *Kontroli*.
- **Zanim cokolwiek zostanie wykonane:** przebieg dla większej liczby osób niż próg potwierdzenia każe wpisać ich
  liczbę, a po zmianie zaznaczeń w podglądzie program przygotowuje go od nowa (gdy to się nie uda, proponuje *Przygotuj
  podgląd ponownie*) i nie wykona planu, który nie zgadza się z zaznaczeniami.
- **Hasła** – losowe, bez znaków łatwych do pomylenia, od 12 znaków, jedno na osobę: zakryte, z *Pokaż*, *Kopiuj*
  (schowek z pominięciem historii, czyszczony po minucie) i kodem QR z gotowym SMS-em rysowanym w pamięci. Przy jednej
  osobie można wpisać własne (od 12 znaków), którego program ponownie nie pokazuje. Żadne hasło nie trafia do pliku,
  e-maila, raportu ani dziennika.
- **Żądania oczekujące** na zatwierdzenie menedżera: klucz czeka w pamięci okna połączenia, a *Odbierz* zapisuje pliki
  po zatwierdzeniu; *Rozłącz* pyta i proponuje odrzucenie takich żądań.
- **W katalogu** – certyfikaty opublikowane na kontach domeny albo jednostki organizacyjnej ze stanem i odwołaniem z
  list CRL w AD; **W folderze** – pliki kluczy czytane na żywo, bez pliku spisu, z właścicielem sprawdzonym w AD (pliki
  `.sig` po starych skryptach też); **Kontrole** – wygasające certyfikaty, ważne certyfikaty wyłączonych kont,
  poprzednie certyfikaty, których nikt nie odwołał, kopie `.bak`.
- **Nic z katalogu na dysku poza plikami kluczy:** bez dziennika wystawień, spisu i znacznika właściciela – historię
  program czyta na żywo z bazy urzędu; raport przebiegu (bez haseł) tylko na żądanie.
- **Ustawienia:** cztery nowe w *Ustawienia → Zasady grupy i certyfikaty → Certyfikaty* (folder główny, szablon,
  certyfikat agenta, długość hasła).
- Przygotowanie urzędu (szablony, certyfikaty agentów, ograniczenia, role) dla zespołu, który administruje AD CS:
  [CERTYFIKATY.md, rozdział 23](https://github.com/DarienRahl/AD_MNG/blob/v{{VERSION}}/docs/CERTYFIKATY.md#23-przygotowanie-urzędu--dla-zespołu-który-administruje-ad-cs);
  instrukcja: [CERTYFIKATY.md](https://github.com/DarienRahl/AD_MNG/blob/v{{VERSION}}/docs/CERTYFIKATY.md), decyzja:
  [ADR-0012](https://github.com/DarienRahl/AD_MNG/blob/v{{VERSION}}/docs/adr/0012-okno-certyfikaty-klucze-i-urzad.md).

## Nowe: praca z urzędem certyfikacji

**Gdzie:** okno *Certyfikaty* → *W bazie urzędu* (paleta: `pki.caDatabase`).

- **Widoki** *Wystawione*, *Oczekujące*, *Nieudane* i *Odwołane* z filtrami po stronie urzędu (szablon, wnioskujący,
  *wygasa w ciągu N dni*, data wysłania, identyfikator żądania), czytane strumieniowo – także baza ze 100 000 wierszy
  nie blokuje okna. Przy wystawieniu w imieniu baza pokazuje osobę jako wnioskującego, a agenta jako wywołującego, więc
  historia obejmuje też certyfikaty zrobione skryptami.
- **Akcje:** zatwierdzenie i odrzucenie żądania, odwołanie z powodem (od teraz albo od wybranej chwili), cofnięcie
  wstrzymania i publikacja listy CRL – każda jako plan zmian z podglądem, odpowiednikiem `certutil` i dziennikiem sesji;
  program pyta urząd o Twoje role i włącza tylko dozwolone akcje. Odwołanie z powodem ostatecznym (każdym innym niż
  *wstrzymanie*) i akcja na większej liczbie żądań i certyfikatów niż próg potwierdzenia każą wpisać tę liczbę.
- **Połączenie:** DCOM/RPC z szyfrowaniem pakietów do urzędu, który wybierzesz – w tej wersji kontem Windows operatora
  (okno połączone innym kontem mówi, którego konta Windows by użyło, i niczego nie wysyła). Na komputerze bez `certadm`
  (składnika narzędzi urzędu certyfikacji; czy przychodzi tylko z RSAT, potwierdzi laboratorium) program wystawia
  certyfikaty, ale nie czyta ról ani bazy i nie wykonuje akcji urzędnika. Opis:
  [CERTYFIKATY.md, rozdziały 15 i 16](https://github.com/DarienRahl/AD_MNG/blob/v{{VERSION}}/docs/CERTYFIKATY.md#15-połączenie-z-urzędem-certyfikacji).

## Nowe: strefy i rekordy DNS (tylko do odczytu)

**Gdzie:** *Narzędzia → Strefy DNS…* i paleta poleceń (`tools.dns`).

- **Karta *Strefy DNS*** czyta na żywo z Active Directory, przez LDAP z kontrolera domeny okna, strefy ze wszystkich
  partycji DNS (`DomainDnsZones`, `ForestDnsZones`, własne partycje aplikacji i starszy kontener `CN=System`): rodzaj,
  aktualizacje dynamiczne, przedawnianie z odstępami, serwery oczyszczające i nadrzędne oraz właściciela. Partycję,
  której kontroler domeny nie przechowuje, program wymienia razem z kontrolerami, które ją przechowują.
- **Rekordy strefy** (podwójne kliknięcie albo Enter) w osobnej karcie: typ, dane, TTL, sygnatura czasowa lub
  *statyczny*, właściciel, oznaczenie rekordów przedawnionych i nazw usuniętych przez serwer DNS; filtry po tekście,
  adresie IP i typie oraz *Tylko przedawnione* i *Tylko usunięte*.
- **Wyszukiwanie we wszystkich strefach** po części nazwy, adresie IP lub typie – wyniki w jednej karcie wyszukiwania;
  wiersz stanu mówi, gdy którejś strefy lub partycji nie udało się przeszukać.
- **Odczyt można zatrzymać** (*Anuluj* na miejscu *Odśwież*), F5 czyta od nowa, a *Eksportuj CSV…* zapisuje pokazane
  wiersze do wskazanego pliku. Program niczego w DNS nie zmienia i nie łączy się z serwerem DNS; dane nie trafiają na
  dysk poza tym plikiem. Węzła *DNS* w drzewie jeszcze nie ma. Instrukcja:
  [DNS.md](https://github.com/DarienRahl/AD_MNG/blob/v{{VERSION}}/docs/DNS.md).
- **Ograniczenia:** odczyt sprawdzono na fałszywym katalogu i na laboratorium Samba, bez serwera DNS Windows – zapis
  stref warunkowego przesyłania dalej, sygnatur czasowych i rekordów DNSSEC na prawdziwej domenie Windows potwierdzi
  pilotaż. Kart DNS nikt jeszcze nie oglądał na ekranie, a ich testów interfejsu na Windows jeszcze nie uruchomiono.

## Nowe: przegląd bezpieczeństwa DNS

**Gdzie:** *Narzędzia → Przegląd bezpieczeństwa DNS…* i paleta poleceń (`tools.dnsReview`).

- **Co sprawdza** (przez LDAP z kontrolera domeny okna, niczego nie zmieniając): kto może tworzyć i zmieniać rekordy
  stref (uprawnienia i właściciel), brakujące albo odpowiadające adresem rekordy `*` i `wpad`, niezabezpieczone
  aktualizacje dynamiczne, nieaktualne rekordy w strefach bez przedawniania oraz członków grup `DnsAdmins`
  i `DnsUpdateProxy`.
- **Wynik:** uwagi od najpoważniejszych z filtrami po wadze, strefie i tekście, a przy każdej: co znaleziono, dlaczego to
  ważne i co zrobić. Z uwagi otworzysz rekordy strefy i właściwości konta lub grupy, skopiujesz szczegóły i zapiszesz
  listę do CSV. To, czego nie dało się sprawdzić, przegląd wymienia i nie uznaje za bezpieczne.
- **Ograniczenia:** ustawień przechowywanych tylko na serwerze DNS (lista zablokowanych zapytań, transfery stref,
  oczyszczanie, wtyczki) przegląd nie czyta i niczego nie naprawia. Na domenie Windows nikt go jeszcze nie uruchamiał, a
  widoku nikt nie oglądał na ekranie. Instrukcja:
  [DNS.md, rozdział 7](https://github.com/DarienRahl/AD_MNG/blob/v{{VERSION}}/docs/DNS.md#7-przegląd-bezpieczeństwa-dns).

## Nowe: zmiany z okna PowerShell przez plan zmian

**Gdzie:** okno *PowerShell* (*Narzędzia → PowerShell…*, **Ctrl+Shift+P**, paleta poleceń `tools.powershell`).

- **Polecenia zmieniające** `Set-AdmObject`, `Enable-AdmAccount`, `Disable-AdmAccount`, `Unlock-AdmAccount`,
  `Add-AdmGroupMember`, `Remove-AdmGroupMember`, `Move-AdmObject`, `Rename-AdmObject` i `Remove-AdmObject` **niczego nie
  zapisują** – dodają operacje do planu zmian okna (także z potoku, np. `Get-AdmUser -Department 'IT' | Disable-AdmAccount`);
  `Show-AdmPlan` wypisuje plan, `Clear-AdmPlan` go opróżnia, `Invoke-AdmPlan` otwiera podgląd. Obiekt z błędem (brak praw,
  chroniony, nieistniejąca grupa) jest odrzucany z powodem.
- **Panel planu** pod wynikami: liczba zmian i obiektów, lista obiektów z ich zmianami, uwagi o usunięciach, przeniesieniach i
  zmianach, które się nie wykonają, *Podgląd…* i *Wyczyść plan*. Podgląd planuje wszystko od nowa na świeżych wartościach i
  jest tym samym podglądem co gdzie indziej (błędy, ostrzeżenia, PowerShell, wpisanie liczby przy usunięciach,
  przeniesieniach i dużej liczbie obiektów, wyniki, *Cofnij*). **Enter nie wykonuje w nim planu**, bo polecenie może go
  otworzyć, gdy akurat piszesz. Udane obiekty znikają z planu; plan jest tylko w pamięci okna, a zamknięcie okna pyta przed
  jego odrzuceniem.
- **Tryb domyślny nie zapisuje w AD poza planem:** obiekty `[adsi]`, `[adsisearcher]`, `[wmi]`, `[wmiclass]`,
  `[wmisearcher]` i `[cimsession]` nie są już w nim typami podstawowymi – w poprzednich wersjach skrypt w trybie domyślnym mógł
  nimi zmieniać katalog na tożsamości Windows operatora (`SetInfo()`, WMI), bez podglądu i dziennika. Teraz nie można
  wywołać ich metod ani ustawić właściwości. Tryb zaufany i programy konsolowe działają jak dotąd.
- Instrukcja: [POWERSHELL.md, rozdział 9](https://github.com/DarienRahl/AD_MNG/blob/v{{VERSION}}/docs/POWERSHELL.md#9-zmiany-plan-zmian-okna-etap-r2a).
- **Ograniczenia:** tworzenia obiektów i haseł w planie jeszcze nie ma. Panelu i podglądu planu nikt jeszcze nie oglądał na
  ekranie, a ich testów interfejsu na Windows ani blokady obiektów ADSI i WMI na Windows jeszcze nie uruchomiono. Prawa
  zgłaszane przez kontroler domeny wobec tych, które potem odrzuca, potwierdzi pilotaż.

## Nowe: kopiowanie użytkownika (*Kopiuj…*)

**Gdzie:** menu kontekstowe konta użytkownika na liście (*Kopiuj…*), *Akcja → Kopiuj…* i paleta poleceń (*Kopiuj
użytkownika…*, `object.copyUser`) – dla jednego konta `user` albo `inetOrgPerson`.

- **Nowe konto na wzór istniejącego**, jak *Kopiuj…* w ADUC: atrybuty oznaczone w schemacie jako kopiowane przy
  duplikowaniu, opcje konta, data wygaśnięcia, godziny logowania, ścieżki profilu z nową nazwą logowania i członkostwa
  w grupach z grupą podstawową (grupy uprzywilejowane domyślnie odznaczone).
- **Nazwy według reguł nazewnictwa** kontenera, hasło wpisane albo wygenerowane (pokazywane tylko na życzenie, także
  nad planem po utworzeniu konta); okno pokazuje, co zostanie skopiowane, co nie i dlaczego.
- **Przez plan zmian:** podgląd i odpowiednik PowerShell (bez haseł) w tym samym oknie, wykonanie, wyniki i *Cofnij*;
  potem nowe konto jest zaznaczone na liście. Z danych wzorca nic nie trafia na dysk.
- Instrukcja: [ZAKLADANIE-KONT.md, rozdział
  13](https://github.com/DarienRahl/AD_MNG/blob/v{{VERSION}}/docs/ZAKLADANIE-KONT.md#13-kopiowanie-istniejącego-konta-kopiuj).
- Sprawdzone testami na fałszywym katalogu, jeszcze nie na kontrolerze domeny Windows Server. Testy interfejsu na
  Windows są napisane, ale jeszcze ich nie uruchomiono.

## Nowe: wyciąganie wartości z wielu obiektów (*Wyciągnij wartości...*)

**Gdzie:** menu kontekstowe jednostki organizacyjnej, kontenera, domeny i zapisanego widoku w drzewie, menu kontekstowe
listy i *Akcja* (*Wyciągnij wartości...*, dla grupy też *Wyciągnij wartości członków...*) i paleta poleceń
(`object.extractValues`, `object.extractMemberValues`).

- **Skąd:** kontener (sam albo z podkontenerami), zapisany widok, członkowie grupy (domyślnie także zagnieżdżeni) albo
  zaznaczenie; typy obiektów i warunki jak na listach (włączone konta, szybkie i zapisane filtry).
- **Co:** najczęstsze wartości jednym przyciskiem albo dowolny atrybut schematu, kilka kolumn naraz; wartości poufne są
  niedostępne, puste i powtórzone są pomijane z licznikiem.
- **Format z podglądem na żywo:** lista `; ` do Outlooka i Teams, po jednej w wierszu, przecinki albo własny separator,
  paczki po N, tabela do Excela i CSV (z kolumną DN lub `sAMAccountName`); do schowka albo do wskazanego pliku.
- **Przepisy:** wybór zapisany pod nazwą (bez wartości z katalogu). Wynik istnieje tylko w pamięci okna.
- Instrukcja: [EXTRACT-VALUES.md](https://github.com/DarienRahl/AD_MNG/blob/v{{VERSION}}/docs/EXTRACT-VALUES.md).
- Sprawdzone testami na fałszywym katalogu, jeszcze nie na kontrolerze domeny Windows Server. Testy interfejsu na
  Windows są napisane, ale jeszcze ich nie uruchomiono.

## Nowe: wklejona lista i koszyk obiektów (*Wklej listę…*, *Koszyk…*)

**Gdzie:** *Narzędzia → Wklej listę…* i *Narzędzia → Koszyk…* (także paleta poleceń: `tools.pasteList`, `tools.basket`) oraz
*Dodaj do koszyka* (`object.addToBasket`) w menu kontekstowym listy, w menu *Akcja* i w wynikach okna *Znajdź*.

- **Wklej listę:** nazwy logowania, UPN, adresy e-mail, identyfikatory pracowników, nazwy wyświetlane albo DN – wklejone,
  wpisane albo z pliku `.txt`, `.csv` lub `.xlsx`; dla tabeli wybiera się kolumnę (kolumny z nagłówkiem hasła nie są
  czytane). Każdy wpis dostaje stan: znaleziony, kilka pasujących (wybiera osoba obsługująca), nieznaleziony,
  nieprawidłowy, z innej domeny. Nieznalezione można skopiować.
- **Koszyk:** użytkownicy, komputery, grupy i kontakty z różnych miejsc, bez powtórzeń; stąd do *Edycji zbiorczej*, okna
  *Wyciągnij wartości*, *Adresy e-mail*, wiadomości, *Korespondencji* i schowka. Przed przekazaniem obiekty są czytane
  ponownie.
- **Dodaj do koszyka:** działa, gdy w zaznaczeniu są użytkownicy, komputery, grupy lub kontakty (w oknie głównym wyszarzona
  pozycja menu mówi, co zaznaczyć). Komunikat mówi, ile obiektów dodano i ile nie (np. jednostki organizacyjne, wiersze
  jeszcze wczytywane); w katalogu nic się nie zmienia.
- Lista, wyniki i koszyk są tylko w pamięci; katalog zmieniają dopiero otwarte okna przez plan zmian.
- Instrukcja: [PASTE-LIST.md](https://github.com/DarienRahl/AD_MNG/blob/v{{VERSION}}/docs/PASTE-LIST.md).
- Sprawdzone testami na fałszywym katalogu, jeszcze nie na kontrolerze domeny Windows Server. Testy interfejsu na
  Windows są napisane, ale jeszcze ich nie uruchomiono.

## Nowe: historia zmian, LAPS, BitLocker i zasady haseł

**Gdzie:** karty *Historia*, *LAPS*, *BitLocker* i *Zasady haseł* we właściwościach obiektu, *Narzędzia → Znajdź klucz
odzyskiwania BitLocker…* i *Narzędzia → Zasady haseł…* (także w palecie poleceń i w menu kontekstowym węzła domeny).

- **Historia obiektu:** kiedy i na którym kontrolerze domeny zmieniono każdy atrybut i każdą wartość połączoną (członków,
  kierownika), także członków usuniętych. Active Directory nie przechowuje poprzednich wartości ani autora – karta to
  mówi.
- **LAPS:** czas wygaśnięcia hasła (Windows LAPS i starszego LAPS), hasło dopiero po *Pokaż* albo *Kopiuj hasło* i
  *Wygaś teraz* przez plan zmian. Zaszyfrowanych haseł Windows LAPS program jeszcze nie odszyfrowuje (mówi, że są
  zaszyfrowane).
- **BitLocker:** klucze odzyskiwania komputera i wyszukiwanie po pierwszych 8 znakach identyfikatora klucza z ekranu
  odzyskiwania w całej domenie.
- **Zasady haseł:** zasady obowiązujące konto użytkownika (domeny albo szczegółowe) oraz okno z zasadami domeny,
  szczegółowymi zasadami haseł i tym, kogo dotyczą.
- Hasła są zakryte, czytane tylko na żądanie, kopiowane z pominięciem historii schowka i usuwane z niego po minucie; nie
  trafiają do dzienników ani raportów.
- Instrukcja: [HELPDESK.md](https://github.com/DarienRahl/AD_MNG/blob/v{{VERSION}}/docs/HELPDESK.md).

## Nowe: opcje uprawnień – ochrona przed usunięciem, zmiana hasła, lista członków

**Gdzie:** karty *Obiekt*, *Konto* i *Zarządzany przez* we właściwościach, *Opcje uprawnień…* w menu kontekstowym listy
i w menu *Akcja* (paleta: `object.permissionOptions`), operacja *Opcja uprawnień* w edycji zbiorczej.

- **Trzy pola wyboru z ADUC**, czytane z uprawnień obiektu: *Chroń obiekt przed przypadkowym usunięciem*, *Użytkownik
  nie może zmienić hasła* i *Menedżer może aktualizować listę członków* (idzie za menedżerem: nowy dostaje uprawnienie,
  poprzedni je traci). Opcja ustawiona częściowo ma pole o trzech stanach z powodem, a tam, gdzie nie dotyczy albo nie
  masz prawa zmieniać uprawnień, pole jest zablokowane i mówi dlaczego.
- **Wiele obiektów naraz:** okno pokazuje, ile obiektów ma każdą opcję włączoną, wyłączoną, częściową albo nie do
  odczytania, a *Zastosuj* otwiera podgląd planu zmian w edycji zbiorczej (także wpis w kontenerze nadrzędnym, który
  dostaje chroniony obiekt), z wynikami, ponowieniem i cofnięciem.
- Ochrona nie obejmuje usunięcia całego poddrzewa, a dla nowej jednostki organizacyjnej trzeba ją włączyć ręcznie (ADUC
  robi to w swoim oknie). Nie sprawdzono jeszcze na Windows Server AD.
- Instrukcja: [HELPDESK.md, rozdział
  5](https://github.com/DarienRahl/AD_MNG/blob/v{{VERSION}}/docs/HELPDESK.md#5-opcje-uprawnień).

## Nowe: adresy e-mail wielu odbiorców (*Adresy e-mail…*)

**Gdzie:** menu kontekstowe listy obiektów i kontenera w drzewie (*Adresy e-mail…*, a dla jednej grupy także *Adresy
e-mail członków…*), *Akcja* i paleta poleceń (`object.mailAddresses`, `object.memberMailAddresses`) – dla użytkowników,
grup i kontaktów z zaznaczenia, jednostki organizacyjnej albo grupy.

- **Widok adresów przed zmianą:** adres główny, `mail`, liczba aliasów i uwagi (brak adresu, brak albo kilka adresów
  głównych, `mail` inny niż główny), informacje dla Exchange; każdego odbiorcę można odznaczyć.
- **Jedno działanie dla wielu:** dodanie aliasu, ustawienie adresu głównego (według wzorca z polskimi literami
  zamienionymi na łacińskie), usunięcie aliasów domeny, wyrównanie `mail`, ukrycie na listach adresów i pokazanie.
- **Sprawdzane przed zapisem:** poprawność i to, czy adresu nie ma już inny obiekt w domenie albo w całym lesie (wykaz
  globalny); po zmianie zostaje dokładnie jeden adres `SMTP:`, inne wartości `proxyAddresses` zostają bez zmian.
- **Przez plan zmian:** podgląd i odpowiednik PowerShell w tym samym oknie, wykonanie, wyniki i *Cofnij*. Tylko atrybuty
  AD – bez połączeń z serwerem Exchange; zasada adresów e-mail Exchange może te adresy później nadpisać.
- Instrukcja: [E-MAIL.md](https://github.com/DarienRahl/AD_MNG/blob/v{{VERSION}}/docs/E-MAIL.md).
- Sprawdzone testami na fałszywym katalogu, jeszcze nie w domenie Windows z Exchange. Testy interfejsu na Windows są
  napisane, ale jeszcze ich nie uruchomiono.

## Nowe: zmiana nazwiska, zmiana sufiksu UPN i kopiowanie członkostw (*Zmień nazwisko…*, *Zmień sufiks UPN…*, *Kopiuj członkostwa…*)

**Gdzie:** menu kontekstowe listy obiektów, *Akcja* i paleta poleceń (`object.changeSurname`, `object.changeUpnSuffix`,
`object.changeMemberUpnSuffix`, `object.copyMemberships`). Zmiana nazwiska dotyczy jednego zaznaczonego użytkownika,
kopiowanie członkostw – jednego użytkownika lub komputera, a zmiana sufiksu UPN – zaznaczonych użytkowników, jednostki
organizacyjnej (także z menu w drzewie) albo członków grupy.

- **Zmiana nazwiska** w jednym oknie: nowe nazwisko (i opcjonalnie imię) podpowiada nazwę wyświetlaną, nazwę obiektu,
  nazwy logowania i adres e-mail – w formacie konta (`a.kowalska` → `a.nowak`) albo według reguł nazw. Każdą wartość
  można zmienić lub pominąć, stary adres zostaje jako alias, a nazwa logowania sprzed systemu Windows 2000 jest domyślnie
  odznaczona.
- **Zmiana sufiksu UPN** dla wielu kont naraz: lista kont z obecną i nową nazwą logowania, sufiks wpisany albo wybrany z
  domen i sufiksów UPN lasu, opcjonalnie tylko z jednego obecnego sufiksu. Konta bez nazwy logowania, z nazwą usługi,
  `krbtgt` i te z już nowym sufiksem są pomijane, konta chronione i konflikty nazw – odznaczone, a o karcie inteligentnej,
  nazwach SPN i kontach wyłączonych okno mówi przy wierszu. Unikalność nowych nazw sprawdzana jest w całym lesie. Zmienia
  tylko `userPrincipalName`; zapisane widoki nie są źródłem (zaznacz ich wiersze).
- **Kopiowanie członkostw** z jednego konta na wiele: grupy źródła z polami wyboru (uprzywilejowane odznaczone), liczba
  kont, które już w nich są, i konta docelowe z wyboru obiektów. Tylko dodaje – nic nie jest usuwane.
- **Przez plan zmian** z podglądem, odpowiednikiem PowerShell i *Cofnij* w tym samym oknie; *Enter* nie wykonuje planu.
- Instrukcja: [WIZARDS.md](https://github.com/DarienRahl/AD_MNG/blob/v{{VERSION}}/docs/WIZARDS.md).
- Sprawdzone testami na fałszywym katalogu, jeszcze nie w domenie Windows. Testy interfejsu na Windows są napisane, ale
  jeszcze ich nie uruchomiono.

## Nowe: synchronizacja członków grupy (*Synchronizuj członków…*)

**Gdzie:** menu kontekstowe jednej grupy i menu *Akcja* (*Synchronizuj członków…*, `object.syncMembers`), *Narzędzia →
Synchronizacja członków grupy…* (bez wybranej grupy, `tools.groupSync`) i paleta poleceń.

- **Źródło:** wklejona lista lub plik (jak w oknie *Wklej listę*) albo zapytanie – kontener z filtrem LDAP lub zapisanymi
  filtrami, albo zapisany widok; do wyboru typy obiektów.
- **Porównanie:** kto będzie dodany, kto jest spoza źródła, kto zostaje, kogo okno zostawia bez zmian i dlaczego, czego z
  listy nie rozpoznano. Usuwanie jest wyłączone, dopóki nie zostanie wybrane, przy nierozpoznanych wpisach wymaga
  potwierdzenia, a bywa zablokowane. Przy grupie uprzywilejowanej okno ostrzega i przed wykonaniem prosi o nazwę grupy.
- **Tylko różnica, przez plan zmian:** po jednym kroku na każdego członka, z podglądem, odpowiednikiem w PowerShellu i
  *Cofnij*; atrybutu `member` program nigdy nie nadpisuje.
- Instrukcja: [GROUP-SYNC.md](https://github.com/DarienRahl/AD_MNG/blob/v{{VERSION}}/docs/GROUP-SYNC.md).
- Sprawdzone testami na fałszywym katalogu, jeszcze nie na kontrolerze domeny Windows Server. Testy interfejsu na
  Windows są napisane, ale jeszcze ich nie uruchomiono.

## Inne zmiany

- **Etapy ścieżki P mają nowe nazwy:** wystawianie dla wielu osób i praca z urzędem to etap P2a + P4a, reszta
  wystawiania – P2b, a odczyt konfiguracji urzędu – P4b. Komunikaty przeglądu PKI, które mówiły o etapie P4, mówią teraz
  o etapie P4b.
- **Lista bardzo dużego kontenera (lista wirtualna) na kontrolerach domeny Windows Server.** W kontenerze z tysiącami
  obiektów (np. kilka tysięcy studentów jednego wydziału) wiersze przełączały się między nazwami a „Ładowanie…”, a osoba
  wybrana z podpowiedzi szybkiego wyszukiwania nie była zaznaczana. Kontroler domeny Active Directory podaje pozycję
  i liczbę obiektów listy wirtualnej (VLV) w przybliżeniu, a Sternik AD brał je za dokładne i przy każdej różnicy
  wczytywał listę od nowa. Teraz przybliżone liczby nie powodują ponownego wczytywania: wiersze zostają na miejscu,
  osoba z podpowiedzi jest zaznaczana i pokazywana, a wyszukiwanie po wpisaniu pierwszych liter, filtr listy
  i odświeżanie na żywo działają jak na kontrolerze Samba. Lista kończy się na ostatnim obiekcie także wtedy, gdy
  kontroler poda za dużą albo za małą liczbę obiektów; przy liczbie za dużej (nawet dwukrotnie) klawisz End
  i przeciągnięcie suwaka w dół od razu pokazują ostatni obiekt, bez skracania listy porcja po porcji. Przejście do
  obiektu nie kończy się też bez wyniku, gdy kontroler domeny w międzyczasie zapomniał tę listę (np. po otwarciu kilku
  innych dużych list). Gdy obiektu nie ma na liście, wiersz stanu mówi o tym i podpowiada pole *Filtruj tę listę* albo
  *Odśwież*; gdy odczyt się nie powiódł, pokazuje błąd odczytu.
- **Lista bardzo wielu wartości mogła zostać odczytana jako pusta.** Gdy atrybut ma więcej niż 1500 wartości (np.
  `member` bardzo dużej grupy), kontroler domeny Active Directory oddaje je porcjami, a obok nich pusty wpis o tej samej
  nazwie. Sternik AD i usługa Sternik Watchdog potrafiły zachować tylko ten pusty wpis i traktowały np. taką grupę jak
  grupę bez członków; czy tak się stało, zależało od uruchomienia programu. Teraz wartości nie giną i są doczytywane do
  końca.
- **Okno PowerShell: błąd nie pokazuje hasła z wpisanego wiersza.** Wiersz z hasłem jawnym tekstem okno pokazywało już
  z `***`, ale błąd silnika (od drugiego wiersza skryptu albo po `$ErrorActionPreference = 'Stop'`) cytował ten wiersz
  w całości, razem z hasłem. Teraz błąd polecenia z rozpoznanym hasłem pojawia się bez miejsca w skrypcie. Do historii
  poleceń taki wiersz nie trafiał i program nie zapisywał go na dysk.
- **Okno PowerShell: aktualizacja bezpieczeństwa silnika.** Wbudowany PowerShell 7 ma teraz wersję 7.6.11 (było 7.6.10).
  Ta wersja przynosi poprawioną bibliotekę .NET `System.Net.Http.WinHttpHandler` (luka GHSA-8965-ccpx-x224, waga
  umiarkowana). Okno działa tak samo jak wcześniej.
- **Menu *Kopiuj jako* na pasku narzędzi pokazywało prostokąty zamiast tekstu.** Menu otwierane przyciskiem *Kopiuj
  jako* rysowało swoje pozycje czcionką ikon, więc zamiast nazw, np. *Adres e-mail*, widać było same prostokąty. Teraz
  to menu i każde inne menu kontekstowe pokazują tekst tą samą czcionką co okno. Tak samo poprawione są menu, które
  brały czcionkę kodu: menu linku w oknie PowerShell oraz menu wycinania, kopiowania i wklejania w polach, w które
  wpisuje się kod, np. filtr LDAP.

## Sternik Watchdog {{VERSION}}

- Bez migracji bazy. Członkowie bardzo dużej obserwowanej grupy (ponad 1500) są odczytywani w całości (rozdział *Inne
  zmiany*). Jeśli usługa zapisała wcześniej taką grupę jako pustą, przy następnym jej odczycie może raz zgłosić jej
  członków jako dodanych.

## Aktualizacja z {{PREVIOUS}}

- **Sternik AD:** rozpakuj archiwum w miejsce poprzedniego; ustawienia w `%APPDATA%\AdMng` zostają bez zmian.
- **Sternik Watchdog:** aktualizacja jest potrzebna, jeśli usługa obserwuje grupy z ponad 1500 członkami (wyżej), w
  innym przypadku nie; pakiet {{VERSION}} instaluje `apt install ./admng-watchdog_{{VERSION}}-1_amd64.deb`.
- **Powrót do {{PREVIOUS}}:** bez ograniczeń, ale starsza wersja nie zna czterech ustawień wystawiania certyfikatów ani
  przepisów wyciągania wartości – gdy zapisze swoje ustawienia, ustawienia certyfikatów wracają do wartości domyślnych, a
  zapisane przepisy przepadają. Pliki kluczy zapisane w folderze głównym zostają, a klucze żądań, które jeszcze czekają,
  giną razem z oknem połączenia – przed powrotem odbierz albo odrzuć te żądania.

## Znane ograniczenia

- Wszystkie ograniczenia z wersji {{PREVIOUS}} obowiązują nadal.
- **Urząd tylko z kontem Windows.** Wywołania urzędu certyfikacji działają tylko w oknie połączonym bieżącym kontem
  Windows; połączenie z poświadczeniami okna przyjdzie po sprawdzeniu w laboratorium. Każde wywołanie ma 2 minuty, a
  zamknięcie sesji urzędu – 5 sekund.
- **Wystawianie w imieniu nie było uruchamiane na prawdziwym urzędzie przedsiębiorstwa** – urząd w CI jest samodzielny,
  bez szablonów. Nie wiadomo jeszcze, czyje prawo *Rejestruj* urząd sprawdza (agenta czy osoby), które konto uznaje za
  agenta przy ograniczeniach agentów rejestracji – lista w [CERTYFIKATY.md, rozdział
  24](https://github.com/DarienRahl/AD_MNG/blob/v{{VERSION}}/docs/CERTYFIKATY.md#24-laboratorium--domena-testowa-windows).
- **Tylko klucze RSA**; szablon z innym algorytmem jest nieobsługiwany.
- **Bez plików `.sig`.** To wydanie wystawia tylko pliki `.pfx`; plik `.sig` dla programu do podpisu (także utworzony z
  pliku `.pfx`) przyjdzie później, gdy właściciel udostępni program, który je czyta. Gdy w folderze osoby leży stary
  plik `.sig`, ponowne wystawienie go nie zmienia, a jego certyfikat zostaje ważny; na stronie *W folderze* taki plik
  jest odtąd starszą kopią, a nowy plik `.pfx` ma osobny wiersz.
- **Klucze żądań oczekujących są tylko w pamięci okna połączenia** – rozłączenie i zamknięcie okna połączenia je usuwa.
- **W katalogu** w dużej domenie może trwać długo (atrybuty certyfikatów nie są indeksowane); odwołanie program zna
  tylko z list CRL opublikowanych w AD i z bazy urzędu.
- **Okna *Certyfikaty* nikt jeszcze nie oglądał na ekranie** – sprawdzają je testy interfejsu na Windows; wygląd w
  motywach i przy skalowaniu sprawdzi pilotaż.
- Listy wirtualnej po tej poprawce nie sprawdzono jeszcze na prawdziwym kontrolerze domeny Windows Server – tylko na
  modelach takiego kontrolera w testach i na kontrolerze Samba. Kontroler, który ustawia porcje wierszy (po 200) tylko
  w przybliżeniu, może na styku dwóch porcji pokazać jeden obiekt dwa razy albo go pominąć. Gdy kontroler zaczyna porcje
  tym wcześniej, im dalej są na liście, ostatnie obiekty nie trafiają do żadnej porcji – Sternik AD doczytuje je wtedy
  osobno (do 200 obiektów). Gdyby było ich więcej albo gdy liczba obiektów podana przez kontroler wypada dokładnie na
  końcu porcji, część z nich nie pojawi się na końcu listy. Taki obiekt mimo to znajdziesz: wybrany z podpowiedzi
  szybkiego wyszukiwania albo znaleziony po wpisaniu pierwszych liter nazwy na liście jest zaznaczany i pokazywany –
  Sternik AD wczytuje wtedy porcję wierszy wokół niego. Na styku tej porcji z sąsiednią może za to inny obiekt pokazać
  się dwa razy albo zniknąć z listy; pole *Filtruj tę listę* zawsze pokazuje wszystkie pasujące obiekty.
- Na liście wirtualnej posortowanej według innej kolumny niż nazwa (np. według opisu) obiekt wybrany z podpowiedzi
  szybkiego wyszukiwania nie zawsze zostanie pokazany: gdy nie ma wartości w tej kolumnie albo ma ją wspólną z bardzo
  wieloma innymi obiektami. Wiersz stanu mówi wtedy, dlaczego, i podpowiada pole *Filtruj tę listę* albo sortowanie
  według nazwy.
- **Nowych kart, okien i paneli** opisanych w rozdziałach *Nowe: …* (poza oknem *Certyfikaty*, wyżej) nikt jeszcze nie
  oglądał na ekranie, a ich testów interfejsu na Windows jeszcze nie uruchomiono.
- **Historia zmian, LAPS, BitLocker i zasady haseł** nie były jeszcze uruchamiane w domenie Windows: laboratorium Samba
  nie ma metadanych replikacji w formacie Windows ani schematu LAPS (lista w [HELPDESK.md, rozdział
  7](https://github.com/DarienRahl/AD_MNG/blob/v{{VERSION}}/docs/HELPDESK.md#7-ograniczenia-i-pilotaż)).

## Co dalej

Gdy właściciel przekaże program, który czyta pliki `.sig`, okno *Certyfikaty* zacznie je tworzyć. Następny jest
**szkielet strony** (V3: nagłówek strony, karta paska narzędzi, pasek listy), potem **powłoka** (V4:
pasek tytułu z wyszukiwaniem, obszary, strona startowa) i dalsze etapy ścieżki **DNS i DHCP** (N); okno *Certyfikaty* dostanie nowy
wygląd w etapie V6 razem z innymi dużymi oknami. Równolegle laboratorium etapu P2a + P4a w osobnej domenie testowej
Windows i pilotaż według listy kontrolnej
[PILOTAZ.md](https://github.com/DarienRahl/AD_MNG/blob/v{{VERSION}}/docs/PILOTAZ.md) – także scenariuszy P9–P23.

## English summary

Sternik AD {{VERSION}} adds the **Certificates** window: the four PKI overview documents move into it as pages, and it
shows the certificates published on accounts (*In the directory*, with the revocation from the CRLs in AD), the key
files of a folder (*In the folder*, read live) and the CA database (*In the CA database*). **Issue for many people…**
issues document-signing certificates on behalf of many people at once through the operator's enrollment agent
certificate, with the key in memory only, into `.pfx` files (AES-256, 3DES on request) named as the IT team's scripts
named them, with a random password per person shown masked with *Show*, *Copy* and an on-screen QR code for a text
message – taking over from those scripts without Cygwin or OpenSSL (`.sig` files are not created yet; they follow in a
later release). It checks the folder's owner and holds the keys of pending requests in memory until *Retrieve*. The CA
actions – approve, deny, revoke, unrevoke, publish a CRL – are change plan actions with a preview and the session log,
and a revocation for a final reason or a large action asks to type the number; the CA is called over DCOM with the
Windows account in this version. Nothing from the directory reaches the disk except the key files the operator asks for:
no issuance journal, inventory or ownership marker
([CERTIFICATES.md](https://github.com/DarienRahl/AD_MNG/blob/v{{VERSION}}/docs/en/CERTIFICATES.md),
[ADR-0012](https://github.com/DarienRahl/AD_MNG/blob/v{{VERSION}}/docs/en/adr/0012-certificates-window-keys-and-ca.md)).
Tested by unit and view-model tests against a fake directory and a fake CA, OpenSSL interop tests on Linux, CA client
tests against a standalone CA in the Windows CI and Windows UI tests; not yet run against an enterprise CA – the lab
([CERTIFICATES.md, chapter
24](https://github.com/DarienRahl/AD_MNG/blob/v{{VERSION}}/docs/en/CERTIFICATES.md#24-the-lab--a-windows-test-domain))
and the pilot scenarios P9–P23 will confirm it.

A new *DNS zones* tab (*Tools → DNS zones…*) reads the Active Directory-integrated DNS zones and their records over
LDAP, read-only, with a search across all zones, stale and deleted records and a CSV export
([DNS.md](https://github.com/DarienRahl/AD_MNG/blob/v{{VERSION}}/docs/en/DNS.md)). A *DNS security review*
(*Tools → DNS security review…*) reports, over LDAP and read-only, who can create and change zone records, missing or
answering `*` and `wpad` records, nonsecure dynamic updates, stale records with aging off and the members of `DnsAdmins`
and `DnsUpdateProxy`, each finding with what to do ([chapter
7](https://github.com/DarienRahl/AD_MNG/blob/v{{VERSION}}/docs/en/DNS.md#7-dns-security-review); not yet run against a
Windows domain). In the PowerShell window the commands that change objects (`Set-AdmObject`, `Disable-AdmAccount`, group
members, move, rename, delete) now add to a pending change plan shown in a panel, previewed and executed like every other
change (Enter does not execute it), and the default mode no longer lets ADSI, WMI or CIM session objects change the
directory around the plan
([POWERSHELL.md, chapter 9](https://github.com/DarienRahl/AD_MNG/blob/v{{VERSION}}/docs/en/POWERSHELL.md#9-changing-objects-the-pending-plan-stage-r2a)).

*Copy…* for a user or inetOrgPerson account (menus and command palette) creates a new account with the attributes the
schema marks as copied, the account options, paths and group memberships, names by the naming rules and a typed or
generated password, previewed and executed as a change plan in the same window
([CREATING-ACCOUNTS.md, chapter
13](https://github.com/DarienRahl/AD_MNG/blob/v{{VERSION}}/docs/en/CREATING-ACCOUNTS.md#13-copying-an-existing-account-copy)).
*Extract values...* (context menus of an OU, container, domain, saved view and list, *Action* and the command palette)
takes values of many objects – the members of a group, a container with its sub-containers, a saved view or a selection –
as a `; ` list, one per line, batches, an Excel table or CSV, to the clipboard or a file, with saved recipes that hold no
directory values
([EXTRACT-VALUES.md](https://github.com/DarienRahl/AD_MNG/blob/v{{VERSION}}/docs/en/EXTRACT-VALUES.md)). *Paste a list…*
and a *Basket* (*Tools*, command palette, *Add to basket* on lists and Find results, which says how many objects were
added and how many were not): logon names, UPNs, e-mail addresses, employee IDs, names or DNs – pasted, typed or loaded
from a text, CSV or Excel file – are looked up in the domain with every entry's state shown, and users, computers, groups
and contacts collected from several places are handed to the batch editor, the extraction window, messages,
correspondence and the clipboard; everything stays in memory
([PASTE-LIST.md](https://github.com/DarienRahl/AD_MNG/blob/v{{VERSION}}/docs/en/PASTE-LIST.md); not yet run against a
Windows domain).

*History*, *LAPS*, *BitLocker* and *Password policy* tabs join the property sheets, with a BitLocker recovery key search
by key ID and a password policies window (read only apart from *Expire now*, which goes through the change plan; secrets
masked, read on demand and copied through the protected clipboard; encrypted Windows LAPS passwords are not decrypted yet;
not yet run against a Windows domain –
[HELPDESK.md](https://github.com/DarienRahl/AD_MNG/blob/v{{VERSION}}/docs/en/HELPDESK.md)). ADUC's permission options –
protection from accidental deletion, *User cannot change password* and *Manager can update membership list* – are check
boxes of the properties, with a *Permission options…* window for many objects and an operation of the bulk editor, all
through the change plan (not yet run against a Windows domain; [HELPDESK.md, chapter
5](https://github.com/DarienRahl/AD_MNG/blob/v{{VERSION}}/docs/en/HELPDESK.md#5-permission-options)).

*E-mail addresses…* for the users, groups and contacts of a selection, an OU or a group (context menus, *Action*, command
palette) shows the addresses and what is inconsistent in them, then runs one action for all of them – add an alias, set
the primary address by a pattern, remove a domain's aliases, align `mail`, hide from the address lists – with a uniqueness
check across the forest, a preview and *Undo*; AD attributes only, no Exchange server
([E-MAIL.md](https://github.com/DarienRahl/AD_MNG/blob/v{{VERSION}}/docs/en/E-MAIL.md)). *Change surname…* proposes a
user's new names, logon names and e-mail address (keeping the account's format or by the naming rules), *Change UPN
suffix…* changes the logon name suffix of the users of a selection, an OU or a group (to a domain or UPN suffix of the
forest, skipping or flagging the accounts it should and checking the new names across the forest), and *Copy
memberships…* adds other accounts to the groups of one, adding only; all preview, execute and undo through the change plan
([WIZARDS.md](https://github.com/DarienRahl/AD_MNG/blob/v{{VERSION}}/docs/en/WIZARDS.md); not yet run against a Windows
domain). *Synchronise group members* (context menu of a group, *Action*, *Tools*, command palette) compares a group with a
pasted list, a file or a query; members are added and – only if chosen – removed as single steps of a change plan with
preview and undo, with a warning and a typed group name for privileged groups
([GROUP-SYNC.md](https://github.com/DarienRahl/AD_MNG/blob/v{{VERSION}}/docs/en/GROUP-SYNC.md); not yet run against a
Windows domain).

Nobody has seen the new tabs, windows and panels on a screen yet, and, apart from those of the Certificates window, their
Windows interface tests are written but have not run.

The release also fixes the list of a very large container on Windows Server domain controllers and the toolbar's *Copy as*
menu, and updates the PowerShell window's engine to 7.6.11. Lists of more than 1500 values (the members of a very large
group) could be read as empty, in the program and in Sternik Watchdog; they are now read in full (the service may once
report the members of such a watched group as added). An error in the PowerShell window no longer quotes a typed line
that holds a password. The stages of track P have new names: issuing for many people and working with the CA are stage
P2a + P4a, the rest of issuing P2b and reading the CA configuration P4b; the PKI overview's messages that named stage P4
now name P4b.
