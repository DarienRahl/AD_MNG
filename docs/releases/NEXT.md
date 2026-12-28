<!-- DRAFT of the next release notes (docs/dev/releasing.md). Every user-visible change adds its paragraph here while it
     is being developed. `tools/release/release.sh` turns this file into docs/releases/v<version>.md: it drops this
     comment, fills {{VERSION}}, {{PREVIOUS}} and {{DOWNLOADS}}, and refuses to release while a TODO comment or an
     empty section is left. Sections "Nowe: ...", "Inne zmiany" and "Co dalej" may be removed or repeated; the others
     are required. Notes are in Polish with an English summary at the end. -->
Wersja {{VERSION}} programu **Sternik AD** dodaje: **strefy i rekordy DNS** z przeglądem bezpieczeństwa i **zmianami
rekordów przez plan zmian**, **zmiany z okna PowerShell przez plan zmian**, **kopiowanie użytkownika**, **wyciąganie
wartości z wielu obiektów**, **wklejoną listę i koszyk obiektów**, **historię zmian, LAPS, BitLocker i zasady haseł**,
**opcje uprawnień**, **kartę Zabezpieczenia (tylko do odczytu)**, **adresy e-mail wielu odbiorców**, **zmianę nazwiska i
sufiksu UPN**, **kopiowanie członkostw**, **synchronizację członków grupy**, **raporty**, **zapisane zapytania w
folderach w drzewie**, **edytor arkuszowy**, **historię konta i grup z dzienników DC**, **naprawę szablonów certyfikatów
z przeglądu AD CS**, **rzadsze karty właściwości** oraz **kwarantannę nieaktywnych kont i komputerów** (rozdziały *Nowe:
…*).

> **Przed pilotażem ({{VERSION}}).** Nowe funkcje przeszły testy jednostkowe i testy modeli widoku na fałszywym
> katalogu. Testy interfejsu na Windows są napisane, ale jeszcze ich nie uruchomiono. **Na domenie Windows Server żadnej
> z nich jeszcze nie uruchamiano.**
> Lista kontrolna pilotażu: [PILOTAZ.md](https://github.com/DarienRahl/AD_MNG/blob/v{{VERSION}}/docs/PILOTAZ.md).

## Pobieranie

{{DOWNLOADS}}

## Nowe: strefy i rekordy DNS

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
  wiersze do wskazanego pliku. Przeglądanie niczego nie zmienia (zmiany rekordów opisuje rozdział niżej), a program nie
  łączy się z serwerem DNS; dane nie trafiają na dysk poza tym plikiem. Węzła *DNS* w drzewie jeszcze nie ma. Instrukcja:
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

## Nowe: zmiany rekordów DNS przez plan zmian

**Gdzie:** karta rekordów strefy – *Dodaj rekord…*, *Zmień…*, *Usuń…* (także menu kontekstowe, Enter i podwójne
kliknięcie dla *Zmień*, klawisz Delete).

- **Co można:** dodać, zmienić i usunąć po jednym rekordzie A, AAAA, CNAME, PTR, TXT, MX lub SRV w podstawowej strefie
  zapisanej w Active Directory. Okno rekordu sprawdza nazwę, dane i TTL w trakcie pisania; CNAME nie może stać obok
  innych rekordów nazwy.
- **Zawsze przez plan zmian:** podgląd przed i po z ostrzeżeniami i poleceniami PowerShell, *Wykonaj*, wpis w dzienniku
  sesji i *Cofnij*. Każde usunięcie oraz nazwy, od których zależy domena (sama strefa, rekordy lokalizatora
  kontrolerów domeny, nazwy kontrolerów), wymagają wpisania pełnej nazwy. Gdy nazwa zmieniła się po przygotowaniu
  podglądu, nic nie jest zapisywane.
- **Zapis przez LDAP** na kontrolerze domeny okna: tylko `dnsRecord` i `dNSTombstoned`. Dodany lub zmieniony rekord jest
  statyczny, usunięcie ostatniego rekordu nazwy zostawia znacznik usunięcia, a numer seryjny strefy nie jest zwiększany
  (serwery pomocnicze pobiorą zmianę dopiero, gdy wzrośnie).
- **Ograniczenia:** sprawdzone testami na fałszywym katalogu i na laboratorium Samba; **z serwerem DNS Windows nikt tego
  jeszcze nie próbował** – czy przyjmuje zmiany bez przeładowania strefy oraz numery seryjne, przedawnianie, znaczniki
  usunięcia i polecenia PowerShell potwierdzi pilotaż. Widoków nikt nie oglądał na ekranie. Instrukcja:
  [DNS.md, rozdział 8](https://github.com/DarienRahl/AD_MNG/blob/v{{VERSION}}/docs/DNS.md#8-zmiany-rekordów).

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

## Nowe: karta *Zabezpieczenia* (tylko do odczytu)

**Gdzie:** karta *Zabezpieczenia* we właściwościach dowolnego obiektu, zaraz po karcie *Obiekt* (zawsze widoczna).

- **Właściciel i dziedziczenie** oraz stan opcji uprawnień ustawionych na obiekcie (ochrona przed usunięciem, zmiana
  hasła, lista członków).
- **Każdy wpis listy dostępu** po kolei: podmiot po nazwie, zezwolenie albo odmowa, uprawnienia słowami, czego dotyczy,
  czy jest dziedziczony i z jakiego obiektu (gdy da się to wskazać dokładnie).
- **Oznaczenia ryzyka** (*Wysokie*, *Ostrzeżenie*) na wpisach zezwalających szerokim grupom, takim jak *Wszyscy* czy
  *Użytkownicy uwierzytelnieni*, na groźne prawa; filtry, grupowanie według podmiotu i eksport do CSV.
- Program niczego w uprawnieniach nie zmienia i nie pokazuje dostępu skutecznego ani wpisów inspekcji (SACL); dane są
  tylko w pamięci karty, poza plikiem CSV, o który poprosisz.
- Instrukcja: [HELPDESK.md, rozdział
  6](https://github.com/DarienRahl/AD_MNG/blob/v{{VERSION}}/docs/HELPDESK.md#6-karta-zabezpieczenia).
- Sprawdzone testami na fałszywym katalogu i odczytem na laboratorium Samba, jeszcze nie na kontrolerze domeny Windows
  Server. Karty nikt jeszcze nie oglądał na ekranie, a jej testów interfejsu na Windows jeszcze nie uruchomiono.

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

## Nowe: raporty – duże grupy i liczba obiektów w OU (*Duże grupy…*, *Liczba obiektów…*)

**Gdzie:** *Narzędzia → Duże grupy…* i *Narzędzia → Liczba obiektów…* oraz paleta poleceń (`tools.largeGroups`,
`tools.containerCounts`); liczba obiektów także z menu kontekstowego OU, kontenera i domeny w drzewie, z menu
kontekstowego jednego zaznaczonego kontenera na liście i z menu *Akcja* (`object.containerCounts`).

- **Duże grupy:** grupy domeny lub wybranego kontenera według liczby członków bezpośrednich (atrybut `member` i konta z
  tą grupą jako podstawową), czytane na żywo i pokazywane w trakcie odczytu; filtry po liczbie, rodzaju i nazwie bez
  nowego odczytu; członków przez zagnieżdżenie program liczy na żądanie, dla zaznaczonych grup.
- **Liczba obiektów w OU:** użytkownicy, komputery, grupy i kontakty w każdej jednostce i kontenerze – bezpośrednio i z
  podkontenerami, w układzie drzewa, z ukrywaniem pustych.
- Z obu: eksport CSV, a dla grup także *Właściwości*, *Edycja zbiorcza* i *Dodaj do koszyka*. Raporty tylko czytają.
  Instrukcja: [REPORTS.md](https://github.com/DarienRahl/AD_MNG/blob/v{{VERSION}}/docs/REPORTS.md).
- Sprawdzone testami na fałszywym katalogu, jeszcze nie w domenie Windows Server. Okien nikt jeszcze nie oglądał na
  ekranie, a ich testów interfejsu na Windows jeszcze nie uruchomiono.

## Nowe: raport członkostwa wielu użytkowników (*Członkostwo wielu użytkowników…*, *Raport członkostwa…*)

**Gdzie:** *Narzędzia → Członkostwo wielu użytkowników…* (bez użytkowników) i paleta poleceń (`tools.membershipReport`);
dla zaznaczonych użytkowników menu kontekstowe listy obiektów i menu *Akcja* (*Raport członkostwa…*,
`object.membershipReport`).

- **Użytkownicy raportu** (najwyżej 200): z zaznaczenia, z koszyka i z wklejonej listy (nazwy logowania, UPN, adresy
  e-mail, identyfikatory pracowników, nazwy, DN; wpisy niejednoznaczne i nieznalezione są wymienione).
- **Wszystkie grupy każdego konta** – bezpośrednie, przez zagnieżdżenie i podstawowa – jako **macierz** (grupa w wierszu,
  użytkownik w kolumnie) i **lista ze ścieżkami**; filtry *wspólne dla wszystkich* i *różnice* oraz tylko grupy
  zabezpieczeń działają bez nowego odczytu.
- **Dalej:** eksport CSV macierzy i listy, *Edycja zbiorcza* użytkowników lub grup, *Dodaj do koszyka* i *Właściwości*.
  Raport tylko czyta, a to, co czyta, trzyma w pamięci okna.
  Instrukcja: [REPORTS.md, rozdział
  4](https://github.com/DarienRahl/AD_MNG/blob/v{{VERSION}}/docs/REPORTS.md#4-członkostwo-wielu-użytkowników).
- Sprawdzone testami na fałszywym katalogu, jeszcze nie w domenie Windows Server. Okna nikt jeszcze nie oglądał na
  ekranie, a jego testów interfejsu na Windows jeszcze nie uruchomiono.

## Nowe: zapisane zapytania w folderach w drzewie

**Gdzie:** węzeł *Zapisane zapytania* w drzewie (między *Widokami* a domeną), *Plik → Importuj zapytania (XML)…*
i *Eksportuj zapytania (XML)…* oraz paleta poleceń (`queries.new`, `queries.newFolder`, `queries.importXml`,
`queries.exportXml`).

- **Foldery jak w ADUC:** zapytanie to zapisany widok w folderze. Menu węzła *Zapisane zapytania* i folderu: *Nowe
  zapytanie…* i *Nowy folder…*, a folderu także *Zmień nazwę…*, *Przenieś do* i *Usuń folder…* (po potwierdzeniu
  z liczbą zapytań i podfolderów). Menu zapytania: *Edytuj zapytanie…*, *Usuń zapytanie*, *Zmień nazwę…* i *Przenieś do*.
  Otwarcie zapytania pokazuje zwykłą listę; widoki z *Widoków* można przenieść do folderów i z powrotem.
- **Import i eksport XML** zapisanych zapytań: przed dodaniem program pokazuje, co doda; niczego nie nadpisuje ani nie
  uruchamia. **Formatu XML nie sprawdzono z `dsa.msc`** – opiera się na założonym układzie pliku, więc przed użyciem warto
  sprawdzić go w domenie testowej.
- Eksport widoków (JSON) przenosi teraz także foldery. Starsza wersja programu nie zna folderów: gdy zapisze swoje
  ustawienia, foldery przepadają, a zapytania zostają jako zwykłe widoki.
- Instrukcja: [SAVED-QUERIES.md](https://github.com/DarienRahl/AD_MNG/blob/v{{VERSION}}/docs/SAVED-QUERIES.md).
- Sprawdzone testami na fałszywym katalogu, jeszcze nie w domenie Windows. Testy interfejsu na Windows są napisane, ale
  jeszcze ich nie uruchomiono.

## Nowe: edytor arkuszowy (*Edytuj w arkuszu…*)

**Gdzie:** menu kontekstowe listy i menu *Akcja* (*Edytuj w arkuszu…*, `object.sheetEditor`, bez skrótu) oraz paleta
poleceń; przy zaznaczonych użytkownikach, komputerach, grupach lub kontaktach.

- **Arkusz:** zaznaczone obiekty jako wiersze (najwyżej 5000), wybrane atrybuty jako kolumny (najwyżej 20; domyślnie m.in.
  nazwa wyświetlana, stanowisko, dział, firma, telefon, biuro, opis). Tylko atrybuty tekstowe i logiczne o jednej
  wartości; haseł i atrybutów tajnych w arkuszu nie ma.
- **Edycja jak w Excelu:** wpisywanie, wklejanie bloku z Excela (puste komórki niczego nie zmieniają, posortowana lista nie
  trafi na niewłaściwe wiersze), wypełnianie w dół, czyszczenie, przywracanie, cofanie i ponawianie w siatce, kopiowanie do
  Excela z ochroną przed formułami. Zmienione, błędne i sporne komórki mają własne znaki.
- **Przez plan zmian** z podglądem i *Cofnij*; zapisywane są tylko zmienione komórki. Wartość zmieniona w katalogu po
  odczycie nie jest nadpisywana: po ponownym odczycie trzeba wybrać *Zachowaj moją wartość* albo *Przywróć*.
- Dane tylko w pamięci: nic nie trafia na dysk, do ustawień ani do dzienników.
- Instrukcja: [SHEET.md](https://github.com/DarienRahl/AD_MNG/blob/v{{VERSION}}/docs/SHEET.md).
- Sprawdzone testami na fałszywym katalogu, jeszcze nie na kontrolerze domeny Windows Server. Testy interfejsu na
  Windows są napisane, ale jeszcze ich nie uruchomiono.

## Nowe: historia konta i grup z dzienników DC (*Historia z dzienników DC…*)

**Gdzie:** menu kontekstowe użytkownika lub grupy na liście, *Akcja → Historia z dzienników DC…* i paleta poleceń
(`events.history`); bez zaznaczenia program pozwala wybrać obiekt z AD.

- **Dla użytkownika:** zmiany konta (utworzenie, włączenie, wyłączenie, zmiana i reset hasła – także nieudane, blokada,
  odblokowanie, zmiana nazwy logowania, usunięcie, dodanie do grup i usunięcie z nich) z tym, kto je wykonał, kiedy i na
  którym kontrolerze domeny, oraz **historia logowań** (logowanie na kontrolerze, bilety Kerberos, wstępne
  uwierzytelnianie, NTLM, na życzenie bilety usług 4769) z komputerem źródłowym, adresem IP i jego nazwą DNS oraz
  zestawieniem źródeł. **Dla grupy:** dodawanie i usuwanie członków.
- **Skąd:** dzienniki *Zabezpieczenia* wszystkich kontrolerów domeny, tym samym czytnikiem i poświadczeniami okna co
  *Skąd blokada konta*, ze stanem i zasięgiem każdego DC, *Zatrzymaj* i częściowym wynikiem. Pusta lista nie jest
  przedstawiana jako „nic się nie działo”: mówi, ile DC odczytano i czy odczyt jest pełny.
- **Tylko odczyt i tylko w pamięci:** na dysk trafia wyłącznie CSV, który sam zapiszesz (z uwagą o danych osobowych).
- **Co musi być inspekcjonowane i jak daleko wstecz:** potrzebne podkategorie zaawansowanej inspekcji na DC i to, co nie
  zostawia zdarzenia, opisuje [DZIENNIKI-ZDARZEN.md, rozdział
  6](https://github.com/DarienRahl/AD_MNG/blob/v{{VERSION}}/docs/DZIENNIKI-ZDARZEN.md#6-historia-konta-i-grup). Kontroler
  domeny sięga tylko tak daleko, jak jego dziennik *Zabezpieczenia*.
- **Ograniczenia:** sprawdzone testami na fałszywych dziennikach; testy interfejsu na Windows są napisane, ale jeszcze ich
  nie uruchomiono, a na domenie Windows Server nikt tej funkcji jeszcze nie uruchamiał (formaty pól 4769, 4768, 4776 i
  4625 potwierdzi pilotaż).

## Nowe: naprawa szablonów certyfikatów (*Napraw…*)

**Gdzie:** okno *Certyfikaty* → *Przegląd bezpieczeństwa AD CS*: przycisk **Napraw…** w szczegółach uwagi i pierwsze
polecenie menu listy.

- **Uwagi o szablonie certyfikatu naprawia się przez plan zmian:** wymaganie zatwierdzenia menedżera certyfikatów,
  budowanie podmiotu z Active Directory, ponowne dodawanie rozszerzenia z SID, wymaganie podpisu agenta rejestracji,
  odebranie prawa rejestrowania albo zmiany szablonu wybranym kontom i grupom (szerokie grupy są zaznaczone z góry, żadna
  naprawa nie jest).
- **Przed wykonaniem** plan liczy, ile włączonych kont może się rejestrować teraz i po zmianie, mówi, kto straci prawo i
  kto nadal może się rejestrować albo zmieniać szablon, i prosi o nazwę szablonu; *Cofnij* przywraca poprzedni stan.
- **Zmieniane są tylko obiekty szablonów w AD** – nigdy ustawienia urzędu certyfikacji (rejestr). Uwagi o obiektach PKI
  i kontach (ESC5, ESC14) oraz o ustawieniach urzędów, IIS i kontrolerów domeny zmienia się ręcznie – przycisk mówi
  dlaczego.
- Instrukcja: [CERTYFIKATY.md, rozdział
  5.6](https://github.com/DarienRahl/AD_MNG/blob/v{{VERSION}}/docs/CERTYFIKATY.md#56-naprawianie-uwag-o-szablonach-certyfikatów).
- Sprawdzone testami na fałszywym katalogu, jeszcze nie w domenie Windows Server z AD CS. Testy interfejsu na Windows są
  napisane, ale jeszcze ich nie uruchomiono.

## Nowe: rzadsze karty właściwości

**Gdzie:** okno właściwości obiektu; karta pojawia się tylko tam, gdzie schemat i obiekt ją obsługują.

- **Ostrzeżenia w planie zmian** (także w edytorze zbiorczym i imporcie CSV): zapis numeru `uidNumber` (lub numeru
  `gidNumber` grupy), który ma już inny obiekt domeny albo który powtarza się w jednej operacji; dodanie konta lub grupy
  uprzywilejowanej albo bardzo szerokiej (np. *Domain Users*) do listy dozwolonych haseł kontrolera domeny tylko do
  odczytu oraz usunięcie domyślnego wpisu z listy odmów. Ostrzeżenia niczego nie blokują.
- **Telefonowanie** (użytkownicy i komputery): uprawnienie dostępu sieciowego, opcje wywołania zwrotnego, statyczny
  adres IP i trasy statyczne. Trasa o nieznanej postaci zostaje bez zmian, można ją tylko usunąć.
- **Atrybuty systemu UNIX** (użytkownicy: UID, GID grupy podstawowej, katalog domowy i powłoka; grupy: GID): obok GID
  widać nazwę grupy, *Wybierz grupę…* przepisuje GID ze wskazanej grupy, a lista pokazuje grupy konta, które mają GID.
  Karta pojawia się tylko wtedy, gdy schemat ma te atrybuty.
- **Zasady replikacji haseł** kontrolera domeny tylko do odczytu: listy dozwolonych i odmów (dodawanie i usuwanie,
  z pytaniem przy wpisach ryzykownych) oraz lista kont, których hasła są na kontrolerze, czytana dopiero po otwarciu.
- **Listy powiązane zapisywane częściami:** dodanie i usunięcie w jednym zapisie (np. na karcie *Członkowie* grupy albo
  na listach replikacji haseł) zmienia tylko te wartości, a nie całą listę, więc zmiany zrobione w tym czasie przez inną
  osobę zostają.
- Zapis przechodzi przez plan zmian; kart usług pulpitu zdalnego i COM+ nie ma. Instrukcja:
  [ADUC-TABS.md](https://github.com/DarienRahl/AD_MNG/blob/v{{VERSION}}/docs/ADUC-TABS.md).
- Sprawdzone testami na fałszywym katalogu, jeszcze nie na kontrolerze domeny Windows Server (ani z serwerem NPS
  i kontrolerem RODC). Testy interfejsu na Windows są napisane, ale jeszcze ich nie uruchomiono.

## Nowe: nieaktywne konta i komputery (*Nieaktywne konta…*)

**Gdzie:** *Narzędzia → Nieaktywne konta…*, menu kontekstowe domeny, jednostki organizacyjnej lub kontenera w drzewie i
paleta poleceń (`tools.inactiveAccounts`).

- **Wyszukiwanie** nieaktywnych użytkowników i komputerów (`lastLogonTimestamp` starszy niż wybrana liczba dni, co
  najmniej 30, albo brak logowania przy starym koncie) w domenie lub kontenerze, na żądanie także z dokładnym
  `lastLogon` ze wszystkich kontrolerów domeny. Konta uprzywilejowane, chronione przed usunięciem, usług, niedawno
  utworzone, z niedawno zmienionym hasłem i już opisane są odznaczone, z powodem przy wierszu; własnego konta, obiektów
  systemowych, kontrolerów domeny i konta `AZUREADSSOACC` (logowanie jednokrotne Microsoft Entra) okno nie pokazuje.
- **Wyłączenie, notatka i przeniesienie:** zaznaczone konta są wyłączane, dostają datowaną notatkę dopisaną do opisu
  (dotychczasowy tekst zostaje) i trafiają do wybranej jednostki kwarantanny. Obiekt chroniony przed usunięciem, gdy go
  zaznaczysz, jest wyłączany i opisywany, ale nie przenoszony.
- **Przez plan zmian** z podglądem, odpowiednikiem PowerShell, wpisaniem liczby obiektów przed wykonaniem i *Cofnij* w
  tym samym oknie. Niczego nie usuwa – usuwanie po czasie w kwarantannie będzie osobnym etapem.
- Instrukcja: [WIZARDS.md, rozdział
  5](https://github.com/DarienRahl/AD_MNG/blob/v{{VERSION}}/docs/WIZARDS.md#5-nieaktywne-konta-i-komputery).
- Sprawdzone testami na fałszywym katalogu, jeszcze nie w domenie Windows. Testy interfejsu na Windows są napisane, ale
  jeszcze ich nie uruchomiono.

## Sternik Watchdog {{VERSION}}

- Bez zmian w działaniu usługi i bez migracji bazy.

## Aktualizacja z {{PREVIOUS}}

- **Sternik AD:** rozpakuj archiwum w miejsce poprzedniego; ustawienia w `%APPDATA%\AdMng` zostają bez zmian.
- **Sternik Watchdog:** aktualizacja nie jest potrzebna (bez zmian w działaniu); pakiet {{VERSION}} można zainstalować
  `apt install ./admng-watchdog_{{VERSION}}-1_amd64.deb`.
- **Powrót do {{PREVIOUS}}:** starsza wersja nie zna folderów zapisanych zapytań (gdy zapisze swoje ustawienia, foldery
  przepadają, a zapytania zostają jako zwykłe widoki) ani ustawień okna *Nieaktywne konta* (jednostka kwarantanny,
  notatka, liczby dni).

## Znane ograniczenia

- Wszystkie ograniczenia z wersji {{PREVIOUS}} obowiązują nadal.
- **Nowych kart, okien i paneli** opisanych w rozdziałach *Nowe: …* nikt jeszcze nie
  oglądał na ekranie, a ich testów interfejsu na Windows jeszcze nie uruchomiono.
- **Zmian rekordów DNS** nie próbowano jeszcze z serwerem DNS Windows; przed pierwszym użyciem w domenie warto
  sprawdzić je na strefie testowej.
- **Historia zmian, LAPS, BitLocker i zasady haseł** nie były jeszcze uruchamiane w domenie Windows: laboratorium Samba
  nie ma metadanych replikacji w formacie Windows ani schematu LAPS (lista w [HELPDESK.md, rozdział
  8](https://github.com/DarienRahl/AD_MNG/blob/v{{VERSION}}/docs/HELPDESK.md#8-ograniczenia-i-pilotaż)).

## Co dalej

Następne są dalsze etapy z [ROADMAP.md](https://github.com/DarienRahl/AD_MNG/blob/v{{VERSION}}/docs/ROADMAP.md).
Gdy właściciel przekaże program, który czyta pliki `.sig`, okno *Certyfikaty* zacznie je tworzyć.

## English summary

Sternik AD {{VERSION}} adds the features below; they are tested against a fake directory, not yet on a Windows domain.

A new *DNS zones* tab (*Tools → DNS zones…*) reads the Active Directory-integrated DNS zones and their records over
LDAP, with a search across all zones, stale and deleted records and a CSV export
([DNS.md](https://github.com/DarienRahl/AD_MNG/blob/v{{VERSION}}/docs/en/DNS.md)). A *DNS security review*
(*Tools → DNS security review…*) reports, over LDAP and read-only, who can create and change zone records, missing or
answering `*` and `wpad` records, nonsecure dynamic updates, stale records with aging off and the members of `DnsAdmins`
and `DnsUpdateProxy`, each finding with what to do ([chapter
7](https://github.com/DarienRahl/AD_MNG/blob/v{{VERSION}}/docs/en/DNS.md#7-dns-security-review); not yet run against a
Windows domain). On the records tabs, *Add record…*, *Change…* and *Delete…* write A, AAAA, CNAME, PTR, TXT, MX and SRV
records of AD-integrated primary zones, always through the change plan with preview, undo and a typed full name for
deletions and for names the domain depends on (not yet tried against a Windows DNS server;
[chapter 8](https://github.com/DarienRahl/AD_MNG/blob/v{{VERSION}}/docs/en/DNS.md#8-changing-records)). In the
PowerShell window the commands that change objects (`Set-AdmObject`, `Disable-AdmAccount`, group members, move, rename,
delete) now add to a pending change plan shown in a panel, previewed and executed like every other change (Enter does not
execute it), and the default mode no longer lets ADSI, WMI or CIM session objects change the directory around the plan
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
5](https://github.com/DarienRahl/AD_MNG/blob/v{{VERSION}}/docs/en/HELPDESK.md#5-permission-options)). A *Security*
tab on the property sheet of every object shows, read only, the owner, whether inheritance is disabled and every access
entry with names, rights in words, scope, source and risk marks, with filters, grouping by principal and a CSV export
(not yet run against a Windows domain; [HELPDESK.md, chapter
6](https://github.com/DarienRahl/AD_MNG/blob/v{{VERSION}}/docs/en/HELPDESK.md#6-security-tab)).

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
Windows domain). *Large groups…* and *Object counts…* (*Tools* and command palette; object counts also from the context menu of an OU,
container or domain) are read-only reports: the groups by their number of direct members, with nested counts on request,
and the users, computers, groups and contacts per OU and container, each with a CSV export
([REPORTS.md](https://github.com/DarienRahl/AD_MNG/blob/v{{VERSION}}/docs/en/REPORTS.md); not yet run against a Windows
domain). *Membership of several users…* (*Tools* and command palette; *Membership report…* on a selection) shows every
group of up to 200 users – from a selection, the basket or a pasted list – direct, through nesting or through the primary
group, as a matrix (group by user) and a list with the path, with filters, CSV export and hand-off to the batch editor and
the basket ([REPORTS.md, chapter
4](https://github.com/DarienRahl/AD_MNG/blob/v{{VERSION}}/docs/en/REPORTS.md#4-membership-of-several-users); read-only, not
yet run against a Windows domain).

The tree has a new node *Saved queries*: saved views in folders, as ADUC keeps its saved queries, with new, rename, move
and delete, and import and export of saved query XML files with a preview that overwrites and runs nothing. **The XML
format has not been checked with `dsa.msc`.** The JSON export of views now carries the folders
([SAVED-QUERIES.md](https://github.com/DarienRahl/AD_MNG/blob/v{{VERSION}}/docs/en/SAVED-QUERIES.md); not yet run against a
Windows domain).

*Edit in sheet…* (context menu of a list, *Action*, command palette) shows the selected users, computers, groups and
contacts as rows and chosen text and Boolean attributes as columns: type, paste a block from Excel, fill down, undo in the
grid; only the changed cells go into the change plan with preview and *Undo*, and a value changed in the directory since it
was read is never overwritten without a decision
([SHEET.md](https://github.com/DarienRahl/AD_MNG/blob/v{{VERSION}}/docs/en/SHEET.md); not yet run against a Windows
domain).

*History in DC logs…* (context menu of a user or group, *Action*, command palette) reads the *Security* logs of every
domain controller: for a user the changes of the account and of its group memberships – who did each, when and on which DC –
and the logon history with the source computer, IP address and DNS name; for a group the members added and removed. It is
read only, kept in memory (the only file is a CSV you export), and says what was read and what needs auditing
([EVENT-LOGS.md, chapter
6](https://github.com/DarienRahl/AD_MNG/blob/v{{VERSION}}/docs/en/EVENT-LOGS.md#6-account-and-group-history); verified on fake
logs, its Windows UI tests have not run, not yet run against a Windows domain).

In the AD CS security review of the Certificates window, *Repair…* repairs a finding about a certificate template through
the change plan: require CA certificate manager approval, build the subject from Active Directory, add the SID extension
again, require a signature of an enrollment agent, or remove the right to enroll or to change the template from the
checked accounts and groups – with the number of accounts that can enroll before and after, the template name to type and
undo. Only template objects in Active Directory are changed, never the settings of the CA
([CERTIFICATES.md, section
5.6](https://github.com/DarienRahl/AD_MNG/blob/v{{VERSION}}/docs/en/CERTIFICATES.md#56-repairing-findings-about-certificate-templates);
not yet run against a Windows domain).

The property sheet gets the *Dial-in* tab of users and computers, *UNIX Attributes* of users and groups and *Password
Replication Policy* of a read-only domain controller, each only when the schema has the attributes; all write through the
change plan. The plan also warns when a `uidNumber` or a group's `gidNumber` is already in use, and about risky changes of
a read-only domain controller's password replication lists; the warnings block nothing (not yet run against a Windows
domain; [ADUC-TABS.md](https://github.com/DarienRahl/AD_MNG/blob/v{{VERSION}}/docs/en/ADUC-TABS.md)). Adding and removing
values of a linked list in one change (group members, the replication lists) now writes only those values instead of the
whole list.

*Inactive accounts…* (*Tools*, command palette, context menu of a domain, OU or container) finds inactive users and
computers – privileged, protected, service, recently created, recently changed and already noted accounts unchecked – and
disables the checked ones, adds a dated note to the description without overwriting it and moves them to a chosen
quarantine OU, previewed, executed and undone as a change plan; nothing is deleted
([WIZARDS.md, chapter
5](https://github.com/DarienRahl/AD_MNG/blob/v{{VERSION}}/docs/en/WIZARDS.md#5-inactive-accounts-and-computers); not yet
run against a Windows domain).

Nobody has seen the new tabs, windows and panels on a screen yet, and their Windows interface tests are written but have
not run.
