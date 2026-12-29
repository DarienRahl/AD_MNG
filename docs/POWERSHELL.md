[English](en/POWERSHELL.md) · **Polski**

# Okno PowerShell w programie Sternik AD (etapy R1, R2a i R2b)

Ten dokument opisuje okno **PowerShell**: wiersz poleceń przy oknie połączenia z własnymi **poleceniami odczytu** Sternika AD
(`Get-AdmUser`, `Search-AdmObject` i pozostałe), wynikami, które są zwykłymi obiektami PowerShell, siatką dla nich, **poleceniami,
które zbierają zmiany w planie** (`Set-AdmObject`, `Disable-AdmAccount` i inne, a także `New-AdmUser` i `Set-AdmAccountPassword`,
rozdział 9) i zasadami, które utrzymują okno w bezpiecznych granicach. Żadne polecenie nie zmienia katalogu samo: zmiany trafiają do planu i wykonujesz je z jego podglądu.
Projekt techniczny: [docs/dev/r1-powershell-window.md](dev/r1-powershell-window.md),
[docs/dev/r2-powershell-writes.md](dev/r2-powershell-writes.md) i [docs/dev/r2b-powershell-create.md](dev/r2b-powershell-create.md); decyzje właściciela i ich uzasadnienie:
[ADR-0010](adr/0010-okno-powershell-osadzony-silnik.md).

Zasady, które obowiązują wszędzie:

- **Nic z katalogu nie trafia na dysk.** Tekst w oknie, wyniki i historia poleceń istnieją tylko w pamięci okna i znikają
  razem z nim. Plik powstaje wyłącznie wtedy, gdy operator go wskaże albo wybierze w oknie *Zapisz jako* (rozdział 5). Zasady
  grupy mogą to zmienić z zewnątrz programu – rozdział 8.
- **Żadne polecenie nie zapisuje w katalogu.** Zapisy przechodzą przez plan zmian (podgląd, audyt, cofnięcie): polecenia
  zmieniające tylko dodają do niego operacje, a wykonujesz je w podglądzie (rozdział 9).
- **Jeden kontroler domeny na okno.** Polecenia czytają przez własną sesję okna: ten sam kontroler domeny i to samo konto co
  okno, do którego należą. Nie mają parametrów `-Server` ani `-Credential`, a skrypt w trybie domyślnym nie dosięga sesji okna
  ani jego hasła (rozdział 7).
- **Wartości są zabezpieczane.** Cokolwiek wpiszesz w parametrze, jest wartością, nigdy kawałkiem filtra (rozdział 3).

## 1. Czym jest okno i jak je otworzyć

*Narzędzia → PowerShell…* w oknie połączenia, **Ctrl+Shift+P** albo paleta poleceń (`tools.powershell`). Każde okno połączenia
ma jedno okno PowerShell; należy do tego połączenia, w tytule pokazuje jego domenę, kontroler domeny i konto (*contoso.test –
dc01.contoso.test – CONTOSO\admin – PowerShell*) i zamyka się razem z nim. Okna dwóch połączeń niczego nie dzielą: każde ma
własną sesję PowerShell (*runspace*) i własne zmienne.

Okno uruchamia **PowerShell 7.6 wbudowany w program Sternik AD**. Nie potrzebujesz `pwsh.exe`, Windows PowerShell ani modułów RSAT
i nie logujesz się ponownie. Pierwsze okno w uruchomieniu programu startuje krócej niż sekundę (wiersz stanu mówi *Uruchamianie
PowerShell…*); następne są szybkie.

Od góry okno ma:

- **wiersz stanu**: co okno robi (*Wykonywanie polecenia…*, *Polecenie zakończyło się: 12 wierszy danych wyjściowych w oknie,
  0,8 s*, *Polecenie zatrzymano po 3 s*) z przyciskiem **Zatrzymaj**; błędy i ostrzeżenia mają ikonę, nie tylko kolor,
  a czytnik ekranu słyszy przed takim wierszem wyników *Błąd:*, *Ostrzeżenie:* albo *Uwaga:*;
- **uwagi, które trwają** – co rejestrują zasady grupy albo Twój `powershell.config.json` (rozdział 8), *Tryb zaufany jest włączony* (rozdział 7) i *Najstarsze
  wiersze usunięto z tego okna* (okno zachowuje ostatnie 20 000 wierszy);
- **obszar wyników**: uruchomione polecenia i to, co napisały, z błędami i ostrzeżeniami w kolorach okna;
- **wiersz poleceń** z przyciskami *Uruchom* (gdy polecenie trwa, jest to *Zatrzymaj*), *Wyczyść* i przełącznikiem *Tryb zaufany
  (FullLanguage)*.

Po otwarciu okno pisze trzy wiersze: w jakim jest trybie języka, jak znaleźć polecenia (`Get-Command *-Adm*`,
`Get-Help <polecenie>`, razem z nazwą tego dokumentu) i że polecenia zmieniające tylko dodają zmiany do planu. Pod wynikami
pojawia się panel **planu zmian**, gdy plan coś zawiera (rozdział 9).

Zamknięcie okna w trakcie polecenia zadaje pytanie *Zatrzymać trwającą operację i zamknąć okno?* – w trybie zaufanym to, co
wpiszesz, może zrobić wszystko, więc okno traktuje trwające polecenie jak każdą operację, która może zapisywać.

## 2. Polecenia

Nazwy są takie same w angielskim i polskim interfejsie. `Get-Command *-Adm*` wypisuje je, `Get-Help <polecenie> -Examples`
pokazuje pomoc z przykładami (po angielsku, jak pomoc samego PowerShella). Błędy i ostrzeżenia poleceń Sternika AD są w języku
interfejsu; komunikaty silnika PowerShell (np. *The term '…' is not recognized*) i odmowy samej sesji okna (rozdział 7) są po
angielsku, jak w każdej konsoli PowerShell. Polecenia nie mają parametrów `-Server` ani `-Credential`: zawsze używają sesji
okna.

| Polecenie | Co robi | Przykład |
|---|---|---|
| `Get-AdmVersion` | Wersje Sternika AD i silnika, tryb języka oraz domena, kontroler i konto okna | `Get-AdmVersion` |
| `Get-AdmObject` | Jeden obiekt według tożsamości albo obiekty znalezione gotowym filtrem LDAP | `Get-AdmObject 'OU=IT,OU=Pracownicy,OU=Firma,DC=contoso,DC=test' -Properties description` |
| `Get-AdmUser` | Konta użytkowników według tożsamości albo filtrów | `Get-AdmUser -Department 'Księgowość' -Enabled $true -Properties mail,title` |
| `Get-AdmGroup` | Grupy według tożsamości albo filtrów | `Get-AdmGroup -Name 'GG_*' -GroupScope Global -GroupCategory Security` |
| `Get-AdmComputer` | Konta komputerów według tożsamości albo filtrów | `Get-AdmComputer -OperatingSystem 'Windows 11*' -Enabled $true` |
| `Get-AdmGroupMember` | Członkowie grupy; z `-Recursive` także członkowie grup zagnieżdżonych | `Get-AdmGroupMember GG_IT -Recursive` |
| `Search-AdmObject` | Obiekty według wartości atrybutu albo gotowym filtrem LDAP | `Search-AdmObject -Attribute description -Value 'Łukasz (Kraków)*' -Match StartsWith` |
| `Out-AdmGrid` | Obiekty potoku w oknie z siatką (rozdział 4) | `Get-AdmUser -Department IT \| Out-AdmGrid -Title 'IT staff'` |
| `Open-AdmObject` | Otwiera właściwości obiektu w programie | `Open-AdmObject jan.kowalski` |
| `Export-AdmList` | Obiekty potoku do pliku CSV (rozdział 5) | `Get-AdmUser -Department IT \| Export-AdmList C:\Temp\it.csv` |

**Tożsamość** (`-Identity`, pierwszy parametr poleceń `Get-AdmObject`, `Get-AdmUser`, `Get-AdmGroup`, `Get-AdmComputer`,
`Get-AdmGroupMember` i `Open-AdmObject`) jest rozpoznawana po kształcie, nie zgadywana: nazwa wyróżniająca (czytana tam, gdzie
jest), `objectGUID` (także `<GUID=…>`), SID (`S-1-5-…`, także `<SID=…>`), w pozostałych przypadkach `sAMAccountName` (użytkownik
lub obiekt także po głównej nazwie użytkownika; komputer z `$` albo bez). Typ polecenia jest częścią wyszukiwania: `Get-AdmUser`
zwraca tylko konta użytkowników, więc komputer o tej samej nazwie nigdy przez nie nie wróci. Tożsamość, która niczego nie
znajduje, to błąd, który to mówi (*Nie znaleziono użytkownika o tożsamości 'nobody' …: nie istnieje albo to konto go nie
widzi*); błąd ma zawsze ten sam identyfikator (`AdmObjectNotFound`) w każdym języku, a odczyt, którego kontroler domeny nie wykonał
(przekroczony czas, odmowa dostępu), jest jednym błędem z identyfikatorem tej przyczyny, nie także „nie znaleziono”. Nazwę wyróżniającą z przecinkiem w wartości trzeba ująć w cudzysłów: `'CN=Kowalski\, Jan,OU=IT,DC=contoso,DC=test'`.

**Filtry** poleceń `Get-AdmUser`, `Get-AdmGroup` i `Get-AdmComputer`: każdy parametr zawęża wynik (łączą się przez *i*) i
przyjmuje `*` jako wieloznacznik.

- Użytkownicy: `-Name`, `-SamAccountName`, `-UserPrincipalName`, `-GivenName`, `-Surname`, `-DisplayName`, `-Mail`,
  `-Department`, `-Title`, `-Company`, `-Description`, `-Enabled`.
- Grupy: `-Name`, `-SamAccountName`, `-Description`, `-GroupScope` (`DomainLocal`, `Global`, `Universal`), `-GroupCategory`
  (`Security`, `Distribution`).
- Komputery: `-Name`, `-SamAccountName`, `-DnsHostName`, `-OperatingSystem`, `-Location`, `-Description`, `-Enabled`.
- Każde z tych trzech przyjmuje też `-LdapFilter`, gotowy filtr LDAP dodawany do pozostałych. Jego składnia jest sprawdzana
  najpierw (tym samym sprawdzeniem co w oknie *Znajdź*), więc pomyłka jest błędem, zanim cokolwiek zostanie odczytane.

**Wspólne parametry** poleceń odczytu:

- `-Properties nazwa1,nazwa2` – atrybuty zwracane oprócz zwykłych (nazwy ze schematu, uzupełniane klawiszem Tab; nieznana nazwa
  jest błędem, zanim cokolwiek zostanie odczytane; `*` prosi o wszystko, co konto może czytać);
- `-SearchBase 'OU=…'` i `-SearchScope Base|OneLevel|Subtree` (alias `-Scope`) – gdzie szukać; Tab uzupełnia konteksty nazw
  domeny i kontenery, które okno już zwróciło. Tożsamość podaną jako nazwa wyróżniająca czyta się tam, gdzie jest, ale
  `-SearchBase`, które nie jest nazwą wyróżniającą, jest błędem także obok takich tożsamości;
- `-ResultPageSize` (1–10000, domyślnie 500) i `-ResultSetSize` (0 = wszystko) – rozmiar strony i limit wyniku. Limit dotyczy
  całego polecenia, a nie każdego odczytu: `'jan.kowalski', 'anna.nowak', 'piotr.zielinski' | Get-AdmUser -ResultSetSize 2`
  zwraca dwa obiekty, a trzeciej tożsamości już nie czyta (ani nie zgłasza jej jako nieznalezionej czy nieprawidłowej); tak
  samo dla grup `Get-AdmGroupMember`.

**`Get-AdmGroupMember`.** Bez `-Recursive`: bezpośredni członkowie (grupa dowolnej wielkości, także powyżej 1500 członków). Z
`-Recursive`: ta sama lista co *Wszystkie (zagnieżdżone)* na stronie *Członkowie* programu – zagnieżdżenia oblicza kontroler
domeny, cykl grup go kończy, a **same grupy zagnieżdżone są w wyniku**; `-ExcludeGroups` je pomija i zostawia tylko konta i
komputery. Członkowie, dla których ta grupa jest *grupą podstawową*, nie są tu członkami (jak na zakładce *Członkowie*).

**`Search-AdmObject`.** `Search-AdmObject <nazwa>` szuka obiektów, których `name` jest dokładnie taka; `-Attribute a,b -Value
x,y` szuka obiektów, w których którykolwiek z atrybutów ma którąkolwiek z wartości; `-Match Exact|StartsWith|Contains|EndsWith`
mówi, jak wartość jest porównywana; `-ObjectClass` zawęża typ; `-Filter '(…)'` to gotowy filtr LDAP. Polecenie odmawia
porównywania atrybutów tajnych (np. hasła LAPS): wyszukiwanie mogłoby posłużyć do ich zgadywania.

**Zwykłe cmdlety do pracy z obiektami działają jak w każdym PowerShellu.** `Where-Object`, `Select-Object`, `Sort-Object`,
`Group-Object`, `Measure-Object`, `Format-Table`, `Format-List`, `ForEach-Object`, zmienne, `if`, `foreach` i podobne – okno ma
zamkniętą listę poleceń, podaną w rozdziale 7. Blok skryptu wpisuje się wprost, np.
`Get-AdmUser -Enabled $true | Where-Object { $_.LockedOut } | Select-Object Name, sAMAccountName`.

Prawdziwa sesja (przykładowa firma z testowego katalogu):

```text
PS> Get-AdmVersion

ApplicationVersion : 1.2.3-test
EngineVersion      : 7.6.11
LanguageMode       : Constrained
Domain             : contoso.test
DomainController   : dc01.contoso.test
Account            : CONTOSO\Administrator

PS> Get-AdmUser -Department 'Księgowość' -Enabled $true

Name                   sAMAccountName       Enabled DistinguishedName
----                   --------------       ------- -----------------
Małgorzata Wójcik      malgorzata.wojcik    True    CN=Małgorzata Wójcik,OU=Księgowość,OU=Pracownicy,OU=Firma,DC=conto…
Grażyna Dąbrowska      grazyna.dabrowska    True    CN=Grażyna Dąbrowska,OU=Księgowość,OU=Pracownicy,OU=Firma,DC=conto…

PS> Get-AdmUser -Identity nobody
Get-AdmUser: Nie znaleziono użytkownika o tożsamości 'nobody' w 'DC=contoso,DC=test': nie istnieje albo to konto go nie widzi.
```

## 3. Znaki specjalne i wieloznaczniki

Polecenia nigdy nie wklejają Twojego tekstu do filtra. Każda wartość jest zabezpieczana tym samym kodem, którego używa
wyszukiwarka programu (RFC 4515), więc nawias, gwiazdka, ukośnik odwrotny, cudzysłów czy polska litera w wartości to po prostu
znak.

- W `Get-AdmUser`, `Get-AdmGroup` i `Get-AdmComputer` **gwiazdka jest wieloznacznikiem** (`-Name 'Jan*'` to to, o co chodzi
  administratorowi); wszystko inne w wartości jest dosłowne.
- W `Search-AdmObject` **żaden znak nie jest wieloznacznikiem**: wartość jest brana dosłownie, a `-Match` mówi, jak jest
  porównywana. `Search-AdmObject 'Łukasz (Kraków)*\'` znajduje dokładnie obiekt o nazwie `Łukasz (Kraków)*\`, nic więcej. Do
  wyszukiwania „zaczyna się od” użyj `-Match StartsWith`.
- Gotowy filtr (`-LdapFilter`, `-Filter`) jest **Twój**: sprawdzana jest jego składnia i jest wysyłany tak, jak go napisano.
  Wartości w nim zabezpiecz sam (`\28` dla `(`, `\29` dla `)`, `\2a` dla `*`, `\5c` dla `\`).

PowerShell ma własne zasady dla tego, co wpisujesz:

- Używaj **apostrofów**. W cudzysłowie `$` zaczyna zmienną: `"CN=$name"` wstawia zmienną `$name`, a `'CN=$name'` to tekst taki,
  jak go napisano. Apostrof wewnątrz apostrofów podwaja się: `'O''Brien'`.
- Wartość ze spacją, przecinkiem lub nawiasem wymaga cudzysłowu: `-Name 'Jan Kowalski'`.
- Ścieżkę z nawiasami kwadratowymi, np. `C:\Temp\[2026]\it.csv`, `Export-AdmList -Path` bierze dosłownie; inne cmdlety czytają
  nawiasy w `-Path` jako wieloznacznik (użyj `-LiteralPath`).

## 4. Wyniki i siatka

**Wyniki to obiekty.** Okno pokazuje je w formatowaniu samego silnika (tabela albo lista), ale pod spodem to prawdziwe obiekty:
działają na nich `Where-Object`, `Select-Object`, `Sort-Object` i reszta. Każdy obiekt ma `DistinguishedName`, `Name` i
`ObjectKind`; konta mają `Enabled`, użytkownicy `LockedOut` i `UserAccountControlFlags` (nazwy flag, np. `NORMAL_ACCOUNT`);
grupy mają `GroupScope`, `GroupCategory` i `GroupTypeFlags`. Dalej są atrybuty pod swoimi nazwami LDAP (`sAMAccountName`,
`mail`, `memberOf`). `Get-Member` je wypisuje.

**Wartości są dekodowane tak jak w oknach programu**, a test porównuje je dla 1000 obiektów:

- atrybut *tak/nie* to `$true` / `$false`; liczby są liczbami (`userAccountControl` jako liczba: można porównywać jego bity);
- daty to `DateTime` w czasie lokalnym; „nigdy” (zero, największa wartość) to `$null`;
- `objectGUID` to `Guid`, SID to tekst (`S-1-5-21-…`); wartości binarne to bajty;
- atrybut o wielu wartościach to tablica (pusta, gdy nie ma wartości); atrybut bez wartości to `$null`;
- **sekrety są maskowane** jak w *Edytorze atrybutów*: materiał kluczy, hasła zarządzane i szyfrowane i podobne pokazują tekst
  maski programu. Sekrety, które Edytor atrybutów pokazuje operatorowi (hasło LAPS jawnym tekstem, hasło odzyskiwania
  BitLockera), są tu pokazane także – **nie czytaj ich w oknie, gdy zasady grupy rejestrują polecenia i wyniki**
  (rozdział 8).

**Tabela i nazwa wyróżniająca.** Każde polecenie pokazuje swoje wyniki jedną tabelą: `Get-AdmUser`, `Get-AdmGroup` i
`Get-AdmComputer` – tabelą swojego rodzaju (`Get-AdmComputer` także dla konta usługi zarządzanego, którego `ObjectKind` mówi, czym
jest), a polecenia, które zwracają obiekty różnych rodzajów (`Get-AdmObject`, `Get-AdmGroupMember`, `Search-AdmObject`) – tabelą
`ObjectKind`, `Name`, `DistinguishedName` dla wszystkich. Domyślne tabele kończą się kolumną `DistinguishedName`, która dostaje
resztę wiersza. Nazwę
dłuższą niż wiersz silnik ucina znakiem `…`. Szersze okno albo `Select-Object -ExpandProperty DistinguishedName` pokazują ją
w całości w jednym wierszu; *Format-List* też pokazuje ją całą, ale łamie ją na szerokości okna w dowolnym miejscu. Nazwa, która
w wynikach jest cała, jest **odnośnikiem**: kliknij ją, aby otworzyć obiekt w programie (*Otwórz w programie*), prawym
przyciskiem – *Kopiuj nazwę wyróżniającą*; **Enter** na zaznaczonym wierszu otwiera pierwszą nazwę tego wiersza. Ucięta nazwa
nie jest odnośnikiem, tak samo jak nazwa, którą formatowanie mogło złamać: kończąca wiersz o pełnej szerokości albo przecinkiem
na końcu wiersza i zaczynająca wcięty wiersz kontynuacji – każda z nich otworzyłaby inny obiekt albo żaden.

**Wiele wyników.** Wyniki przychodzą w miarę czytania: 100 000 obiektów nie blokuje okna, a **Zatrzymaj** (albo **Ctrl+C**)
kończy odczyt na kontrolerze domeny. Okno przyjmuje wyniki porcjami, najwyżej jedną co 40 ms, i dopiero po klawiaturze, myszy
i rysowaniu okna, więc nawet polecenie, które pisze bez przerwy (`while ($true) { 'x' }`), nie odbiera działania przyciskowi
Zatrzymaj ani Ctrl+C (test automatyczny na Windows zalewa okno wynikami i naciska Ctrl+C; nikt jeszcze nie sprawdził tego na
ekranie). `Select-Object -First 50` kończy odczyt po 50 obiektach. Obszar wyników zachowuje ostatnie
20 000 wierszy, a wiersz ma najwyżej 8000 znaków – dłuższy tekst ciągnie się w następnym wierszu (także postęp pisany kropka po
kropce przez `Write-Host -NoNewline`, który nie spowalnia okna).

**`Out-AdmGrid`** otwiera obiekty potoku w **osobnym oknie** (każde wywołanie to nowe okno, jak `Out-GridView`; należy do okna
połączenia i zamyka się razem z nim). Naraz otwartych jest najwyżej **10 okien siatki**, tak jak `Open-AdmObject` otwiera
najwyżej 10 okien: wywołanie, gdy 10 jest otwartych, żadnego nie otwiera i kończy się błędem, który to mówi – zamknij któreś z
nich i uruchom polecenie ponownie. W siatce:

- kolumny to właściwości obiektów, najpierw nazwa wyróżniająca; daty są pokazane jako `2026-11-16 08:30:00`, listy złączone
  przez `; `, wartości binarne jako `(binary, 12 bytes)`;
- kliknięcie nagłówka kolumny sortuje (liczby jako liczby, puste komórki na końcu); pole filtra nad listą szuka tekstu w
  dowolnej kolumnie (wielkość liter i polskie znaki nie mają znaczenia);
- **Enter** albo dwukrotne kliknięcie otwiera obiekt w programie (najwyżej 10 okien za jednym naciśnięciem); menu prawego przycisku ma *Otwórz w
  programie*, *Kopiuj wiersze*, *Kopiuj wiersze z nazwami kolumn*, *Kopiuj nazwę wyróżniającą* i *Eksportuj listę…*;
  **Ctrl+C** kopiuje zaznaczone wiersze (rozdzielone tabulatorami, formuły chronione jak w listach programu);
- *Eksportuj listę…* zapisuje CSV do wybranego pliku – rozdział 5.

**`Open-AdmObject`** przyjmuje tożsamość albo nazwę wyróżniającą z potoku: `Get-AdmGroup GG_IT | Open-AdmObject`. Jedno
polecenie otwiera najwyżej 10 okien właściwości; nazwa, która nie istnieje, jest błędem i okno się dla niej nie otwiera.

## 5. Eksport

Plik powstaje w dokładnie trzech przypadkach i tylko wtedy, gdy o to prosisz:

- **`Export-AdmList`** zapisuje obiekty potoku jako CSV tak jak program eksportuje listę: **formuły są chronione** (wartość
  zaczynająca się od `=`, `+`, `-` lub `@` nie może uruchomić się w Excelu), separator i kodowanie z *Ustawienia → Listy
  i eksport → Eksport i kopiowanie* (domyślnie separator z ustawień regionalnych i UTF-8 ze znacznikiem kolejności bajtów;
  `-Delimiter ';'` zastępuje separator). Zapisuje **tylko do pliku, który wskażesz** w
  `-Path` (pierwszy parametr) **albo wybierzesz w oknie *Zapisz jako***, gdy nie podasz ścieżki. Nigdy nie zapisuje w
  miejscu domyślnym; istniejący plik zastępuje tylko z `-Force`; bez ścieżki i z anulowanym oknem nie zapisuje niczego i
  mówi o tym. Ścieżkę, `-Force` i separator sprawdza, zanim polecenie przed nim cokolwiek przeczyta, więc
  `Get-AdmUser | Export-AdmList istniejący.csv` kończy się błędem od razu, a nie po odczytaniu całej domeny. Wypisuje ścieżkę
  oraz liczbę wierszy i kolumn, nigdy wartości.
- ***Eksportuj listę…*** w oknie siatki `Out-AdmGrid`: ten sam CSV do wybranego pliku. *Zatrzymaj* w wierszu stanu przerywa zapis
  między dwoma wierszami i usuwa zapisaną już część pliku (wiersz stanu mówi o tym).
- **Kolumny z sekretami** – hasło LAPS jawnym tekstem (`ms-Mcs-AdmPwd`, `msLAPS-Password`), hasło odzyskiwania BitLockera
  (`msFVE-RecoveryPassword`) i atrybuty, które schemat oznacza jako poufne – `Export-AdmList` i eksport siatki zapisują dopiero po
  tym samym pytaniu, które zadaje eksport listy programu (*Dołączyć hasła?*); odpowiedź *Nie* pomija te kolumny. Kopiowanie
  wierszy siatki (Ctrl+C) zawsze je pomija i mówi, które – jak kopiowanie listy programu. `-Properties *` zwraca te atrybuty,
  gdy konto może je czytać.
- **`Start-Transcript -Path <plik>`** (albo `-LiteralPath`) zapisuje przebieg sesji – polecenia i wszystko, co pokazały, a więc
  także dane z katalogu – do pliku, który wskażesz, aż do `Stop-Transcript` albo do zamknięcia okna. Bez ścieżki jest odrzucany:
  silnik zapisałby wtedy plik o nadanej przez siebie nazwie w Twoim folderze *Dokumenty*. Nie ma tu ochrony formuł; traktuj ten plik
  jak eksport.

Żadne inne polecenie nie zapisuje pliku. `Export-Csv`, `Export-Clixml`, `Out-File`, `Set-Content` i `Add-Content` odpowiadają
komunikatem, który to mówi, a przekierowanie do pliku (`>`, `>>`, `2>`) jest odrzucane, zanim polecenie ruszy (`> $null` nadal
odrzuca wynik, a `2>&1` nadal łączy strumienie). Do CSV użyj `Export-AdmList`.

**Ścieżka względna oznacza folder *Dokumenty*.** Okno zaczyna pracę w Twoim folderze *Dokumenty*, niezależnie od tego, skąd
uruchomiono program, więc `Export-AdmList lista.csv` zapisuje `Dokumenty\lista.csv`, a `Start-Transcript -Path log.txt` –
`Dokumenty\log.txt`. `Set-Location` (`cd`) zmienia folder na czas sesji; nowe okno i sesja po wyłączeniu trybu zaufanego
(rozdział 7) zaczynają znowu w *Dokumentach*. `Get-Location` pokazuje, gdzie jesteś. Gdy profil nie ma folderu *Dokumenty*, okno
zaczyna w folderze, z którego uruchomiono program.

## 6. Historia i to, co zostaje w pamięci

- **Historia poleceń jest tylko w pamięci okna** – ostatnie 500 wierszy, bez powtórzeń z rzędu. **Góra** i **Dół** chodzą po
  niej (najpierw po wierszach polecenia wielowierszowego), **Ctrl+R** ją przeszukuje (*Szukanie w historii: …*; Enter bierze
  trafienie, Esc anuluje). Nie jest zapisywana i znika, gdy okno się zamyka. *Wyczyść* (Ctrl+L) czyści wyniki, nie historię.
- **Wiersz z hasłem jawnym tekstem nie jest zapamiętywany:** z `-AsPlainText` (przy `ConvertTo-SecureString` także skróconym do
  `-As` albo `-A`), z `ConvertTo-SecureString 'tekst'`, z napisem zamienianym na `[securestring]` (`[securestring]$x = 'tekst'`)
  albo z wartością wpisaną wprost dla nazwy sekretu – parametru (`-Password 'tekst'`), klucza tablicy skrótów (`@{ Password = 'tekst' }`,
  także przekazanej przez `@h` i klucza złożonego ze zmiennej, jak `"Pass$x"`) albo zmiennej lub właściwości (`$password = 'tekst'`,
  `$cred.Password = 'tekst'`). Nazwą sekretu jest nazwa, która zawiera `Password`, `Passwd`, `Passphrase`, `Pwd`, `Secret`,
  `Token`, `ApiKey` lub `PrivateKey`, nazwa `Pw`, `Pin` albo `Key` w całości i skróty `-Pa`, `-Pas`, `-Pass`, `-AccountP`, `-NewP`,
  `-OldP` i dłuższe, a przy `New-AdmUser` i `Set-AdmAccountPassword` każdy skrót parametru hasła, także `-A` i `-N`. Wartość w
  nawiasach albo złożona z samych napisów (`-Password ('tekst')`, `$password = 'te' + 'kst'`, `$password = $x = 'tekst'`) liczy
  się tak samo jak wpisana wprost. Nie jest zapamiętywany także
  wiersz z wartością wpisaną bez nazwy parametru dla polecenia, którego nazwa mówi o haśle (`Set-AdmAccountPassword jan 'tekst'`),
  ani dla `New-AdmUser` po nazwie (`New-AdmUser jan 'tekst'`; sama nazwa tego polecenia, sama tożsamość `Set-AdmAccountPassword`
  przy `-NewPassword` albo `-GeneratePassword` bez `-Identity` i liczba po `-PasswordLength` nie są sekretem, więc taki wiersz
  jest pamiętany),
  z napisem, który trafia do nazwy sekretu przez zmienną ustawioną w tym samym wierszu (`$p = 'tekst'; Set-Thing -Password $p`),
  z poświadczeniem złożonym z napisu (`New-Object PSCredential 'jan', 'tekst'`, `[pscredential]::new('jan', 'tekst')`) ani z
  hasłem programu konsolowego: po `net user jan` (`net user jan tekst`) i po `net use \\serwer\udział`, w przełączniku z nazwą
  sekretu albo krótką nazwą hasła (`/pass:tekst`, `/password:tekst`, `/pd:tekst`, `/p:tekst`, `/rp tekst`) i po `-p` lub `-P`
  programów `psexec`, `sqlcmd` i podobnych. Zmienna albo `Read-Host -AsSecureString` jako wartość jest w porządku. Filtr nie
  rozpozna każdego hasła: wartości bez nazwy parametru dla innego polecenia, hasła wewnątrz dłuższego tekstu, przełącznika programu
  konsolowego spoza tych nazw ani nazwy spoza listy (np. polskiej: `$haslo = 'tekst'` zostaje zapamiętany). Wpisany wiersz zostaje
  też w obszarze wyników, dopóki go nie wyczyścisz albo nie zamkniesz okna – z hasłem, które filtr rozpoznał, zastąpionym przez
  `***` (polecenie działa z hasłem, jak je wpisano) – a zasady grupy albo sam PowerShell mogą go zarejestrować (rozdział 8), więc nie wpisuj hasła do
  polecenia w ogóle. Błąd polecenia z rozpoznanym hasłem okno pokazuje bez miejsca w skrypcie (silnik zacytowałby tam cały
  wiersz, z hasłem); komunikat, który sam powtarza wartość (np. nieudana konwersja), nie jest maskowany. Hasło, o które prosi `Read-Host -AsSecureString` albo parametr obowiązkowy, wpisuje się w polu hasła i
  nigdy nie jest pokazywane.
- **Program nie zapisuje niczego więcej.** PSReadLine nie jest ładowany (nie ma pliku historii), żaden profil nie jest
  uruchamiany (`$PROFILE` nigdy nie jest ładowany), telemetria i kanał diagnostyczny silnika są wyłączone, automatyczne
  ładowanie modułów i pamięć podręczna analizy modułów są wyłączone, a test sprawdza, że praca w oknie nie zostawia pliku w
  żadnym folderze, w którym silnik trzyma pliki – folder tymczasowy jest obserwowany przez cały czas, a na Windows Twoje
  foldery PowerShella (*AppData*, *Dokumenty*) są też porównywane przed i po. Jedyne pliki, które silnik zapisuje sam z siebie, są na Windows: żeby
  sprawdzić, czy działa AppLocker, zapisuje w Twoim folderze tymczasowym dwa małe pliki testowe,
  `__PSScriptPolicyTest_<losowo>.ps1` i `.psm1` (wiersz komentarza, żadnych danych z katalogu), i od razu je usuwa – raz na
  jedno uruchomienie Sternika AD, gdy otwiera się pierwsze okno PowerShell. Dziennik diagnostyczny programu nigdy nie zawiera
  polecenia ani wartości.

## 7. Tryby języka i tryb zaufany

**Okno zaczyna w trybie *ConstrainedLanguage*.** Polecenia Sternika AD, zwykłe cmdlety, zmienne, pętle, warunki i bloki
skryptów działają; ograniczony jest dowolny kod .NET:

- `[pscustomobject]@{ a = 1 }` jest odrzucane (*Only core types are supported in this language mode*); użyj `New-Object PSObject
  -Property @{ a = 1 }` albo `Select-Object` z właściwościami obliczanymi (`@{ Name = 'x'; Expression = { … } }`);
- wywołanie metody typu, który nie jest typem podstawowym, np. `[System.IO.File]::ReadAllText(…)` albo
  `$PSCmdlet.ShouldProcess()`, jest odrzucane (*Method invocation is supported only on core types in this language mode*);
  definiowanie nowego typu (`Add-Type -TypeDefinition`) jest odrzucane;
- `Format-*`, `Out-String`, `Select-Object`, `Sort-Object`, `Group-Object` i `Measure-Object` działają;
- obiekty, które mogłyby zmieniać katalog z pominięciem planu, nie są w tym trybie typami podstawowymi: `[adsi]`,
  `[adsisearcher]`, `[wmi]`, `[wmiclass]`, `[wmisearcher]` i `[cimsession]`. Sam obiekt może powstać, ale nie można wywołać
  jego metod (`SetInfo()`, `CommitChanges()`, `Create()`…) ani ustawić właściwości (*… is supported only on core types in this
  language mode*). Programy konsolowe (np. `dsmod`, `ldifde`) i tryb zaufany nadal działają poza planem (niżej).

**Okno ma zamkniętą listę poleceń** – tę samą w obu trybach, na każdym komputerze:

- polecenia Sternika AD (rozdział 2) i polecenia planu zmian (rozdział 9);
- obiekty i potok: `Where-Object`, `Select-Object`, `Sort-Object`, `Group-Object`, `Measure-Object`, `Compare-Object`,
  `ForEach-Object` (bez `-Parallel`, `-AsJob` i pozostałych parametrów równoległych), `Tee-Object` (do zmiennej, `-Variable`),
  `Get-Unique`, `Join-String`, `Get-Member`, `Add-Member`, `New-Object` (bez `-ComObject`);
- wyświetlanie: `Format-Table`, `Format-List`, `Format-Wide`, `Format-Custom`, `Format-Hex`, `Out-String`, `Out-Host`, `Out-Null`,
  `Out-Default`;
- dane w pamięci: `ConvertTo-Csv`, `ConvertFrom-Csv`, `ConvertTo-Json`, `ConvertFrom-Json`, `ConvertTo-SecureString`;
- pliki i lokalizacje, tylko do odczytu: `Get-Content`, `Import-Csv`, `Select-String`, `Test-Path`, `Get-ChildItem`, `Get-Item`,
  `Resolve-Path`, `Join-Path`, `Split-Path`, `Get-Location`, `Set-Location`, `Push-Location`, `Pop-Location`, `Get-PSDrive`;
- zmienne i aliasy: `Get-Variable`, `Set-Variable`, `New-Variable`, `Remove-Variable`, `Clear-Variable`, `Get-Alias`,
  `Set-Alias`, `New-Alias`;
- pomoc i wartości: `Get-Command`, `Get-Help` (także `help`, bez stronicowania), `Get-Date`, `New-TimeSpan`, `Get-Random`,
  `New-Guid`, `Get-Culture`, `Get-UICulture`, `Get-ExecutionPolicy`;
- komunikaty i pytania: `Write-Host`, `Write-Output`, `Write-Error`, `Write-Warning`, `Write-Verbose`, `Write-Debug`,
  `Write-Information`, `Write-Progress`, `Read-Host`;
- skrypty wpisywane w oknie: `Start-Sleep`, `Measure-Command`, `Set-StrictMode`, `Clear-Host` (`cls` – czyści okno jak Ctrl+L,
  w miejscu polecenia, w którym stoi; historia zostaje); zapis przebiegu sesji: `Start-Transcript -Path` i `Stop-Transcript`
  (rozdział 5). `exit` kończy polecenie tam, gdzie stoi – także w funkcji – a okno pisze o tym z kodem wyjścia i zostaje otwarte.

Nic poza tym. Nie ma zadań w tle, wątków ani osobnych runspace'ów (`Start-Job`, `ForEach-Object -Parallel`, `&` na końcu
potoku), sesji zdalnych (`Invoke-Command`, `Enter-PSSession`), `Invoke-Expression`, `Start-Process`, ładowania modułów ani
zestawów (`Import-Module`, `using module`, `using assembly`, `Add-Type`), zdarzeń, debugera, `Update-Help`, `Set-ExecutionPolicy`
ani żadnego polecenia, które zapisuje plik (rozdział 5). Kilka nazw, które łatwo wpisać z przyzwyczajenia, odpowiada komunikatem,
dlaczego ich nie ma i czego użyć zamiast nich: `Start-Job`, `Import-Module`, `Invoke-Command`, `Invoke-Expression`,
`Get-Credential` (okno pracuje z poświadczeniami swojego połączenia), `Start-Process`, `Out-GridView` (użyj `Out-AdmGrid`),
`Export-Csv`, `Export-Clixml`, `Out-File`, `Set-Content` i `Add-Content`; pozostałe są *nierozpoznane* (*not recognized*).
`using module`, `using assembly`, `&` na końcu potoku, przekierowanie do pliku i wpisane `ForEach-Object -Parallel` są
odrzucane, zanim ruszy cokolwiek z polecenia. Tak samo w całości polecenie dłuższe niż 262 144 znaki albo zagnieżdżone zbyt
głęboko – setki nawiasów lub bloków skryptu jeden w drugim albo łańcuch setek operatorów (`1+1+1+…`): silnik PowerShella mógłby na
nim zakończyć cały program; takie polecenie nie trafia też do historii. Pliki skryptów (`.ps1`) się nie uruchamiają – na Windows okno odrzuca je
niezależnie od polityki wykonywania. Nie ma profilu ani PSReadLine. Żadne zadanie nie trwa dłużej niż polecenie, które je
uruchomiło: zadanie pozostawione w sesji jest zatrzymywane, gdy polecenie się kończy, po *Zatrzymaj* i przy zamknięciu okna.
Programy konsolowe (`whoami`, `nltest`, `repadmin`) działają jak w każdej konsoli – jako osobny proces z Twoją tożsamością
Windows, nigdy z poświadczeniami okna. To, co wypisują – także na wyjście błędów, jako zwykły tekst, tak jak pokazuje je konsola
PowerShell 7 – pojawia się w oknie, na swoim miejscu wśród wyników (`whoami /groups` na końcu polecenia wypisuje grupy w oknie).

Polecenia, które o coś pytają – `Read-Host`, parametr obowiązkowy, `-Confirm` – pytają w oknie, a *Zatrzymaj* anuluje pytanie.
Parametr obowiązkowy, który przyjmuje listę (np. `-Identity`), okno – jak konsola PowerShella – pyta element po elemencie
(`Identity[0]`, `Identity[1]`, …), aż odpowiesz pustym wierszem. Odpowiedź nie jest dzielona na przecinkach, więc nazwa
wyróżniająca to jedna tożsamość. Pytanie, które przyjdzie, gdy piszesz już następne polecenie, nie kasuje go: wpisany tekst wraca do
wiersza poleceń po odpowiedzi. Pierwsze puste **Enter** po takim pytaniu z wyborem (np. `-Confirm`) nie wybiera odpowiedzi
domyślnej – okno pyta jeszcze raz, bo to Enter było najpewniej przeznaczone dla polecenia. Hasło z pola hasła trafia do polecenia
od razu jako `SecureString`; pole jest puste po odpowiedzi. **Ctrl+C** w polu hasła zatrzymuje polecenie, jak wszędzie w
wierszu poleceń, a to, co wpisano w pole, jest odrzucane.

**Tryb zaufany (FullLanguage)** to przełącznik pod wierszem poleceń:

- jego **włączenie** najpierw pyta. Pytanie wymienia domenę i mówi, na co tryb pozwala: na dowolny kod .NET w procesie
  Sternika AD, który może sięgnąć do sesji katalogu okna i jej poświadczeń, i zmiany katalogu wykonywane bezpośrednio, **z
  pominięciem planu zmian** – bez podglądu, dziennika sesji i cofania zmian Sternika AD, a także że wyłączenie trybu uruchamia
  nową sesję. Dopóki tryb jest włączony, mówi to samo wiersz stanu. W tym trybie nic nie powstrzymuje skryptu przed zapisem (polecenia Sternika AD nie
  zapisują same, ale .NET potrafi więcej): kod .NET sięga do wszystkiego w procesie Sternika AD, także do sesji katalogu okna i jej
  poświadczeń.
  Włączenie zachowuje sesję i jej zmienne (funkcje zdefiniowane wcześniej w ConstrainedLanguage silnik PowerShella sam usuwa);
- nie dodaje poleceń: lista wyżej jest ta sama. Zadanie, które kod .NET umieści w sesji (własne `ForEach-Object -Parallel
  -AsJob` silnika, osiągnięte przez .NET), jest zatrzymywane razem z poleceniem jak każde inne (gdy silnik otwiera akurat runspace
  dla jednego z jego zadań podrzędnych – gdy go otworzy), a jego zadania podrzędne, które czekały jeszcze na swoją kolej, już się
  nie uruchamiają (poza tym, na które kolej przyjdzie akurat w tej chwili – jest zatrzymywane razem z resztą). Zatrzymanie
  zadania podrzędnego to zatrzymanie samego silnika PowerShella: gdy trafi na chwilę, w której silnik dopiero wczytuje moduł
  pierwszego polecenia tego zadania (na przykład `Start-Sleep`), to polecenie kończy się błędem, a zadanie wykonuje jeszcze
  następną instrukcję, zanim się zatrzyma – na przykład zapis pliku przez .NET. Okno tego nie zmienia; skrypt zadania, który po
  zatrzymaniu nie może zrobić już nic, zaczyna się od `$ErrorActionPreference = 'Stop'` (taki błąd kończy wtedy cały skrypt).
  Wątek albo runspace, który kod .NET utworzy sam, jest poza zasięgiem okna, jak reszta procesu – działa dalej po *Zatrzymaj* i
  po zamknięciu okna; blok skryptu, który taki licznik czasu albo wątek wywoła po zamknięciu okna, już się nie wykona (nie ma
  runspace'u), a jego błąd nie zamyka programu;
- dopóki jest włączony, tytuł okna ma dopisek *– tryb zaufany* i trwa uwaga, która mówi to samo;
- jego **wyłączenie** nie pyta, ale uruchamia w oknie **nową sesję PowerShell** w ConstrainedLanguage. Przez ułamek sekundy, gdy
  powstaje, wiersz stanu mówi *Wyłączanie trybu zaufanego: uruchamianie nowej sesji PowerShell…*, a polecenia, Tab i przełącznik
  czekają. Zmienne, funkcje, aliasy i bloki skryptu z trybu zaufanego znikają razem ze starą sesją, więc nic z nich nie działa
  dalej w FullLanguage w oknie, które mówi ConstrainedLanguage; okno pisze o tym w wynikach, a historia poleceń i zawartość okna
  zostają. Gdy nowej sesji nie da się uruchomić, okno nie zostaje w trybie zaufanym: mówi *Nie można uruchomić PowerShell* i nie
  wykonuje już poleceń (rozdział 12);
- to, co kod .NET trybu zaufanego zmienił **poza sesją**, zostaje do zamknięcia programu – także w innych oknach PowerShell i
  w nowym oknie: wątek albo licznik czasu, który uruchomił, i składowa, którą `Add-Member` dodał do typu .NET albo obiektu
  całego procesu (np. `[string] | Add-Member -MemberType ScriptMethod …` albo to samo na kulturze z `Get-Culture`) – taką
  składową okno w ConstrainedLanguage może nadal wywołać i działa ona w FullLanguage. Żadna sesja tego nie cofa; jeśli tak
  zrobiłeś, zamknij program;
- dotyczy tylko tego okna i **nigdy nie jest zapamiętywany**: nowe okno znów zaczyna w ConstrainedLanguage;
- nie można go zmienić, gdy polecenie trwa ani zanim PowerShell się uruchomi;
- gdy system wymusza ConstrainedLanguage (WDAC albo AppLocker), okno w nim zostaje, a przełącznik jest **wyłączony** – podpowiedź
  podaje powód, tak jak w każdym innym stanie, w którym przełącznik jest wyłączony.

W ConstrainedLanguage żadne polecenie okna nie uruchamia kodu w innym trybie języka, a nic w sesji – żadna zmienna, parametr ani
nic z `$Host` – nie przekazuje skryptowi sesji katalogu okna ani jej poświadczeń: polecenia Sternika AD znajdują swoje okno
w tablicy silnika, której skrypt nie odczyta. Każdy znaleziony dotąd sposób obejścia tego – przez audyt R1 i trzy późniejsze
próby obejścia okna – jest testem automatycznym, który musi pozostać odrzucony.

Tryb języka i lista poleceń to **zabezpieczenie przed pomyłką, a nie granica bezpieczeństwa.** Granicą są uprawnienia konta okna
w AD: okno nigdy nie daje więcej, niż konto ma, a zmiany wykonanej z pominięciem planu nie ma w dzienniku sesji programu i nie
można jej cofnąć (*Cofnij*) – Sternik Watchdog widzi ją jak każdą inną zmianę w AD.

## 8. Co robi z oknem rejestrowanie z zasad grupy

Zasady grupy – komputera albo użytkownika – mogą włączyć w PowerShell **transkrypcję**, **rejestrowanie bloków skryptów** i
**rejestrowanie modułów**. Dotyczą każdego programu, który hostuje silnik PowerShell, **także Sternika AD**: transkrypcja
zapisuje polecenia wykonywane tutaj **i ich wyniki** – czyli dane z katalogu – w katalogu wskazanym przez zasadę, rejestrowanie
bloków skryptów zapisuje treść poleceń w dzienniku zdarzeń systemu Windows (*PowerShellCore/Operational*), a rejestrowanie modułów
zapisuje w tym samym dzienniku szczegóły poleceń (zdarzenie 4103), wśród których mogą być **wyniki**. Sternik AD nie zmienia tych
zasad i ich nie omija.

**Rejestrowania bloków skryptów nie ustawia program.** Sternik AD ani go nie włącza, ani nie wyłącza: decydują zasady grupy, a
gdy żadna zasada grupy go nie ustawia – Twój własny `powershell.config.json` (uwaga okna mówi wtedy o tym). Gdy jest włączone,
treść każdego polecenia wykonanego tutaj trafia do dziennika zdarzeń (zdarzenie 4104), jak w `pwsh.exe`; zasada ustawiona na
*Wyłączone* je wyłącza.

**Bez zasady PowerShell i tak rejestruje niektóre polecenia.** PowerShell 7 ma wbudowane sprawdzenie podejrzanej treści – listę
słów, np. `Add-Type`, i pewne konstrukcje – i polecenie, które oznaczy, i tak zapisuje w tym samym dzienniku jako ostrzeżenie
(zdarzenie 4104). Które polecenia oznacza, decyduje silnik, nie Sternik AD, i mogą to być zwykłe polecenia: np. nazwa konta może
zawierać słowo z listy. Traktuj więc każdy wiersz wpisany w oknie jak taki, który może trafić do dziennika, i nigdy nie wpisuj
sekretu jawnym tekstem. Uwaga okna mówi, co rejestrują zasady i pliki; o tym domyślnym zachowaniu silnika nie wspomina.

**Dokąd trafiają zdarzenia.** Do dziennika trafiają tylko tam, gdzie zarejestrowano dostawcę zdarzeń PowerShell 7: robi to
domyślnie instalator MSI PowerShell 7 (opcja *Register Windows Event Logging Manifest*) albo skrypt `RegisterManifest.ps1` z
folderu PowerShell 7 uruchomiony jako administrator; pakiety zip i MSIX (Microsoft Store) PowerShella 7 tego nie robią,
a Sternik AD niczego nie rejestruje. Gdzie dostawcy nie zarejestrowano, nic nie jest zapisywane.

**Znane różnice wobec zwykłego `pwsh.exe`:**

- `powershell.config.json` w folderze samego zainstalowanego PowerShell 7 (np. `C:\Program Files\PowerShell\7`) obowiązuje tylko
  `pwsh.exe` – okno czyta zamiast niego plik obok `AdMng.exe`;
- Twój własny `powershell.config.json`, który włącza transkrypcję albo rejestrowanie modułów, działa w `pwsh.exe`, ale nie w oknie,
  bo plik obok `AdMng.exe` wyłącza oba (niżej; zasada grupy włącza je w obu);
- rejestrowanie modułów (zdarzenie 4103) działa według modułów: polecenia Sternika AD i własne wersje `ForEach-Object`,
  `New-Object`, `Tee-Object` i `Start-Transcript` w oknie nie należą do żadnego modułu, więc nie rejestruje ich tak, jak rejestruje
  polecenia modułu (w `pwsh.exe` te cztery są poleceniami modułów PowerShell);
- zdarzenie, które podaje swój host (np. 4103), podaje jako *Host Name* nazwę *Sternik AD PowerShell*, a jako *Host
  Application* `AdMng.exe`; zdarzenia, które `pwsh.exe` zapisuje o swojej konsoli (40961, 40962) i o swoim potoku dla
  `Enter-PSHostProcess` (53504), nigdy nie pochodzą z okna, które nie ma konsoli i ten potok wyłącza.

**Co okno robi w tej sprawie:**

- przy otwarciu odczytuje zasady według reguł kodu samego silnika, każdą z nich – transkrypcję, rejestrowanie bloków skryptów,
  rejestrowanie modułów i zasady wykonywania – osobno: najpierw zasady komputera (`HKLM`), potem zasady użytkownika (`HKCU`)
  PowerShell 7 (`Software\Policies\Microsoft\PowerShellCore` i jego klucze `Transcription`, `ScriptBlockLogging`,
  `ModuleLogging`). Zasadę, w której zaznaczono *Use Windows PowerShell Policy setting*, odczytuje zamiast tego z klucza Windows
  PowerShell tej samej gałęzi rejestru (`Software\Policies\Microsoft\Windows\PowerShell`); to zaznaczenie jest ustawieniem
  każdej zasady z osobna, nie wszystkich naraz. O całej zasadzie decyduje pierwsza gałąź, która ustawia cokolwiek z tej zasady.
  Dopiero zasada, której nie ustawiają żadne zasady grupy, pochodzi z dwóch plików `powershell.config.json` (silnika, obok
  `AdMng.exe`, potem Twojego, w *Dokumenty\PowerShell*). Okno odczytuje też stan blokady systemowej;
- zanim uruchomisz pierwsze polecenie, mówi wprost, co i gdzie rejestrują zasady, np. *Transkrypcja jest włączona (zasady
  komputera): polecenia wykonywane w tym oknie i ich wyniki, także dane z katalogu, są zapisywane w D:\PSLogs.* Uwaga jest w
  wierszu stanu (dopóki wynik polecenia jej nie przykrywa), w układzie pod nim i w pierwszych wierszach wyników; trwa do
  zamknięcia okna;
- gdy zasad nie da się odczytać, mówi o tym i podaje klucz albo plik: *Nie wiadomo, czy polecenia i wyniki są rejestrowane.*
  Brak wiedzy to też uwaga.

Sam PowerShell odczytuje każdą z tych zasad raz na jedno uruchomienie Sternika AD, wtedy, gdy pierwszy raz jej potrzebuje: zasada
zmieniona w czasie pracy programu obowiązuje silnik dopiero po ponownym uruchomieniu Sternika AD, a uwaga okna otwartego w tym
czasie mówi już o nowym stanie.

**Co z tym zrobić:** jeśli włączono transkrypcję, rejestrowanie bloków skryptów albo rejestrowanie modułów, nie oglądaj w oknie
wrażliwych atrybutów (haseł LAPS, haseł odzyskiwania BitLockera). Nie wpisuj hasła do polecenia w ogóle – nawet bez zasady
PowerShell może zapisać polecenie w dzienniku (powyżej). Zapytaj zespół bezpieczeństwa, dokąd trafiają transkrypcje i kto może je
czytać – zawierają te same dane, które pokazuje okno. Plik `powershell.config.json`, który Sternik AD dostarcza obok `AdMng.exe`,
wyłącza transkrypcję i rejestrowanie modułów włączone w **Twoim** `powershell.config.json`; nie wyłączy zasad komputera, a uwaga
mówi wtedy, że zasada jest włączona. Systemy bezpieczeństwa (EDR) mogą zgłaszać *silnik PowerShell w procesie innym niż
`powershell.exe`* – tym procesem jest `AdMng.exe` – oraz dwa pliki `__PSScriptPolicyTest_`, które zapisuje on w `%TEMP%` i od razu
usuwa (rozdział 6), jak każdy PowerShell; uprzedź zespół bezpieczeństwa (SOC).

## 9. Zmiany: plan zmian okna (etapy R2a i R2b)

Polecenia zmieniające **nie zapisują w katalogu**. Każde dodaje operacje do **oczekującego planu zmian** okna: jednego na okno,
tylko w pamięci. Plan wykonujesz z jego podglądu, tak jak zmiany z edytora zbiorczego.

| Polecenie | Co dodaje do planu | Przykład |
|---|---|---|
| `Set-AdmObject` | Zmiany atrybutów: `-DisplayName`, `-Description`, tablice `-Add`, `-Remove`, `-Replace` i lista `-Clear` | `Set-AdmObject jan.kowalski -Description 'Kraków' -Replace @{ department = 'IT' }` |
| `Enable-AdmAccount`, `Disable-AdmAccount` | Włączenie albo wyłączenie konta | `Get-AdmUser -Department 'Księgowość' \| Disable-AdmAccount` |
| `Unlock-AdmAccount` | Odblokowanie konta | `Unlock-AdmAccount zaneta.szymanska` |
| `Add-AdmGroupMember`, `Remove-AdmGroupMember` | Dodanie do grupy albo usunięcie z niej | `Add-AdmGroupMember GG_IT -Members anna.nowak,jan.kowalski` |
| `Move-AdmObject` | Przeniesienie do kontenera | `Move-AdmObject jan.kowalski -TargetPath 'OU=IT,OU=Pracownicy,OU=Firma,DC=contoso,DC=test'` |
| `Rename-AdmObject` | Nowa nazwa jednego obiektu | `Rename-AdmObject jan.kowalski -NewName 'Jan Kowalski-Nowak'` |
| `Remove-AdmObject` | Usunięcie obiektu (z `-Recursive` wraz z zawartością) | `Remove-AdmObject 'OU=Stare,OU=Firma,DC=contoso,DC=test' -Recursive` |
| `New-AdmUser` | Nowego użytkownika (także z hasłem) | `New-AdmUser 'Anna Testowa' -SamAccountName anna.testowa -GeneratePassword -Enabled $true` |
| `New-AdmGroup` | Nową grupę | `New-AdmGroup GG_Nowa -GroupScope Global` |
| `New-AdmOrganizationalUnit` | Nową jednostkę organizacyjną | `New-AdmOrganizationalUnit Projekty -Path 'OU=Firma,DC=contoso,DC=test'` |
| `New-AdmContact` | Nowy kontakt | `New-AdmContact 'Anna Kontrahent' -EmailAddress anna@example.com` |
| `Set-AdmAccountPassword` | Reset hasła użytkowników | `Get-AdmUser -Department IT \| Set-AdmAccountPassword -GeneratePassword` |
| `Show-AdmPlan` | Nic: wypisuje cały plan z odczytanymi teraz wartościami | `Show-AdmPlan` |
| `Clear-AdmPlan` | Opróżnia plan | `Clear-AdmPlan` |
| `Invoke-AdmPlan` | Nic nie wykonuje: otwiera podgląd planu | `Invoke-AdmPlan` |

**Co robi polecenie zmieniające.** Znajduje obiekty według tożsamości (jak polecenia odczytu, ale **nigdy nie wybiera jednego z
kilku dopasowań**), także z potoku po właściwości `DistinguishedName`. Planuje tylko te obiekty ze świeżymi wartościami z
kontrolera domeny: obiekt z błędem (np. brak uprawnień, chroniony obiekt, nieistniejąca grupa) jest odrzucany z powodem,
ostrzeżenia są wypisywane, a obiekt, w którym nie ma nic do zmiany, nie trafia do planu. Wynikiem są wiersze *obiekt, zmiana,
przed, po*. `-WhatIf` niczego nie dodaje, `-Confirm` pyta o każdy obiekt. Jedno polecenie bierze najwyżej 5000 obiektów i tyle
też mieści plan. Zatrzymane polecenie (**Zatrzymaj**, Ctrl+C) nie dodaje niczego. Późniejsze polecenie zastępuje wcześniejsze,
które straciło sens (drugie przeniesienie, zmiana nazwy albo włączenie konta); usunięcia nie łączy się z innymi zmianami tego
samego obiektu. Obiekt, który plan usuwa, przenosi albo zmienia mu nazwę, nie może być potrzebny innemu obiektowi planu (jako
przełożony, grupa, kontener docelowy): wtedy przygotuj dwa plany. `Set-AdmObject` odmawia atrybutów tajnych; hasła ustawiają
tylko `New-AdmUser` i `Set-AdmAccountPassword` (niżej).

**Panel planu** pod wynikami pojawia się, gdy plan coś zawiera:

- liczbę zmian i obiektów (*Plan zmian: 3 zmiany, 2 obiekty.*) oraz przypomnienie, że nic nie jest zapisywane przed *Wykonaj*
  w podglądzie;
- **uwagi**: ile obiektów plan usuwa i przenosi, ile haseł ustawia (i że wygenerowane pokaże podgląd) oraz ilu obiektów
  zmiany nie zostaną wykonane. Hasło w opisie zmian obiektu to tylko *Hasło wygenerowane* albo *Hasło wpisane*;
- **listę obiektów** z ich zmianami; znak ostrzeżenia albo błędu (z powodem w podpowiedzi) pokazuje, co powiedziało ostatnie
  planowanie tych zmian. **Enter** albo dwukrotne kliknięcie otwiera właściwości obiektu, menu pod prawym przyciskiem ma też
  *Kopiuj nazwę wyróżniającą*. **Nowego obiektu nie da się z listy otworzyć** (nie ma go jeszcze w katalogu);
- **Podgląd…** i **Wyczyść plan** (bez pytania; niczego nie zapisuje).

**Podgląd i wykonanie.** *Podgląd…* (albo `Invoke-AdmPlan`) planuje **cały plan od nowa** ze świeżymi wartościami; przy dużym
planie panel pokazuje, jak daleko to jest, a przycisk jest wtedy *Anuluj*. Otwiera się ten sam podgląd zmian co gdzie indziej:
wiersze *przed → po*, błędy i ostrzeżenia, zakładka z równoważnym skryptem PowerShell. Gdy plan usuwa albo przenosi obiekty lub
zmienia ich więcej niż próg z *Ustawienia → Zmiany → Pytaj o potwierdzenie powyżej (obiektów)* (domyślnie 25), albo gdy
ustawia hasło (także nowego użytkownika), *Wykonaj* każe wpisać liczbę obiektów. W tym podglądzie **Enter nie wykonuje
planu** (przycisk *Wykonaj* nie jest domyślny): `Invoke-AdmPlan` może otworzyć okno, gdy akurat piszesz. Obiekty są wykonywane po jednym, błąd jednego nie zatrzymuje pozostałych. Potem są
wyniki i *Cofnij*, dziennik sesji i historia PowerShell – jak przy każdej zmianie. Po zamknięciu podglądu **udane obiekty
znikają z planu**, a nieudane, anulowane i odrzucone zostają (*Cofnij* nie przywraca ich do planu). Utworzony obiekt znika z
planu także wtedy, gdy późniejszy krok się nie powiódł (np. nie dało się ustawić hasła): istnieje, więc hasło ustaw mu przez
`Set-AdmAccountPassword`. *Cofnij* usuwa utworzone obiekty (z wpisaniem liczby obiektów), ale **resetu hasła nie da się
cofnąć**.

**Wygenerowane hasła.** Po wykonaniu podgląd ma kartę **Hasła** (karta *Wyniki* mówi, że tam są): dla każdego konta z
wygenerowanym i ustawionym hasłem – nazwa, hasło ukryte, **pokaż** (oko), **kopiuj** (schowek chroniony, wyłączony z historii
schowka i czyszczony po chwili) i komunikat, gdy późniejszy krok się nie powiódł; **Eksportuj wyniki…** zapisuje raport z
hasłami dopiero po ostrzeżeniu (odpowiedź *Nie* zapisuje raport bez haseł). Zamknięcie okna, zanim któreś hasło pokażesz,
skopiujesz albo wyeksportujesz, wymaga potwierdzenia; potem hasła nie da się odzyskać – zresetuj je ponownie. Haseł wpisanych
program nie pokazuje ani nie eksportuje.

Plan nie jest zapisywany i nie przechodzi między oknami. Zamknięcie okna z planem pyta, czy go odrzucić; zamknięcie okna
połączenia odrzuca go bez pytania. Po zakończeniu sesji połączenia *Podgląd…* jest niedostępne.

### Nowe obiekty

`New-AdmUser`, `New-AdmGroup`, `New-AdmOrganizationalUnit` i `New-AdmContact` dodają do planu **jeden obiekt na wywołanie albo na
rekord potoku**, a parametry biorą wartości z potoku po nazwie właściwości – lista osób z pliku CSV (kolumny nazwane jak
parametry: `Name`, `SamAccountName`, `GivenName`, `Surname`, …) trafia do planu jednym wierszem:

```powershell
Import-Csv C:\Temp\nowi.csv | New-AdmUser -Path 'OU=IT,OU=Pracownicy,OU=Firma,DC=contoso,DC=test' -GeneratePassword -Enabled $true
```

Nazwy parametrów są jak w module ActiveDirectory:

- `New-AdmUser`: `-Name` (pierwszy), `-SamAccountName`, `-UserPrincipalName`, `-GivenName`, `-Surname`, `-Initials`,
  `-DisplayName`, `-Description`, `-EmailAddress`, `-Title`, `-Department`, `-Company`, `-Office`, `-OfficePhone`,
  `-MobilePhone`, `-EmployeeID`, `-EmployeeNumber`, `-Manager`, `-Path`, `-OtherAttributes`, hasło (niżej), `-Enabled`,
  `-ChangePasswordAtLogon`;
- `New-AdmContact`: te same dane osoby, bez konta i hasła;
- `New-AdmGroup`: `-Name`, `-GroupScope` (drugi, wymagany: `DomainLocal`, `Global`, `Universal`), `-GroupCategory` (domyślnie
  `Security`), `-SamAccountName`, `-DisplayName`, `-Description`, `-ManagedBy`, `-Path`, `-OtherAttributes`;
- `New-AdmOrganizationalUnit`: `-Name`, `-Path`, `-DisplayName`, `-Description`, `-ManagedBy`,
  `-ProtectedFromAccidentalDeletion`, `-OtherAttributes`.

Zasady:

- **Wartości są zapisywane dokładnie tak, jak je podano.** Nic nie jest skracane ani numerowane. Zajęta nazwa w kontenerze,
  `sAMAccountName`, UPN czy adres e-mail (także przez inny obiekt tego planu) to błąd; gdy numer pracownika, telefon komórkowy
  lub imię i nazwisko pasują do istniejącego konta albo dwa nowe obiekty planu wyglądają na tę samą osobę, dostajesz
  ostrzeżenie, że to może być ta sama osoba. W lesie z wieloma
  domenami UPN i adresy są sprawdzane tylko w domenie okna (ostrzeżenie to mówi). Pusta wartość lub `$null` parametru (pusta
  komórka pliku CSV) znaczy „nie podano”. Parametry tak/nie (`Enabled`, `ChangePasswordAtLogon`, `GeneratePassword`,
  `ProtectedFromAccidentalDeletion`) przyjmują z pliku `True`/`False` albo `1`/`0`, `PasswordLength` liczbę, `GroupCategory`
  `Security` albo `Distribution`; inny tekst jest błędem tego wiersza, a pozostałe wiersze trafiają do planu.
- **Domyślnie:** `-Path` to kontener *Users* domeny (dla jednostki organizacyjnej: sama domena), `-SamAccountName` to `-Name`
  (użytkownik i grupa). `userPrincipalName` i `displayName` powstają tylko, gdy je podasz (jak w RSAT). Użytkownik bez hasła
  jest tworzony **wyłączony**; `-Enabled` domyślnie `$false`, a `-Enabled $true` wymaga hasła.
- `-Manager` (użytkownik lub kontakt) i `-ManagedBy` (użytkownik, kontakt lub grupa) wskazują obiekt, który już jest w AD.
  `-OtherAttributes` odmawia atrybutów tajnych oraz tych, które ustawia parametr, katalog albo których ten rodzaj obiektu nie
  ma (`userAccountControl`, `pwdLastSet`, `groupType`, `member`, `proxyAddresses` i inne).
- **Nowa jednostka organizacyjna jest domyślnie chroniona przed przypadkowym usunięciem**, jak w RSAT;
  `-ProtectedFromAccidentalDeletion $false` to wyłącza. Ochrona to wpisy w uprawnieniach jednostki i kontenera
  nadrzędnego (widać je w planie). Gdy uprawnień kontenera nadrzędnego nie da się odczytać albo zmienić, polecenie jest
  odrzucane i podpowiada `$false`. *Cofnij* najpierw zdejmuje ochronę, a potem usuwa jednostkę. Skrypt PowerShell w
  podglądzie ma `Set-ADObject -ProtectedFromAccidentalDeletion`.
- **Nowego obiektu nie można użyć w tym samym planie** (jako `-Path`, `-Identity`, `-Members`, `-Manager` czy `-ManagedBy`):
  polecenia widzą tylko obiekty, które są w AD. Żeby utworzyć jednostkę i użytkowników w niej, wykonaj najpierw plan z
  jednostką.
- `-WhatIf` i `-Confirm` działają jak w pozostałych poleceniach. Skrypt PowerShell w podglądzie nie zawiera haseł (ma
  `Read-Host -AsSecureString`).

### Hasła

- Hasło przyjmują tylko `New-AdmUser -AccountPassword` i `Set-AdmAccountPassword -NewPassword` (oba mają też alias
  `-Password`) i **tylko jako `SecureString`**, np. `(Read-Host -AsSecureString 'Hasło')`. Zwykły tekst jest odrzucany
  komunikatem, który go nie powtarza, i nic nie trafia do planu. Jedno ograniczenie silnika: błąd polecenia, któremu hasło
  podano zwykłym tekstem, ma w `$Error[0].InvocationInfo.Line` cały wpisany wiersz, jak każdy błąd PowerShella (okno go nie
  pokazuje i nie zapamiętuje w historii).
- Zamiast tego `-GeneratePassword` każe planowi **wygenerować** hasło, osobne dla każdego konta (`-PasswordLength` od 12 do 256
  znaków, domyślnie 16). Hasło razem z `-GeneratePassword` to błąd.
- Gdy plan ustawia hasło, domyślnie użytkownik musi je zmienić przy następnym logowaniu (`-ChangePasswordAtLogon $true`), a
  `Set-AdmAccountPassword` domyślnie także odblokowuje konto (`-Unlock`) – tak jak okna programu; RSAT tego nie robi.
  `Set-AdmAccountPassword` zawsze resetuje hasło (bez starego; `-Reset` jest przyjmowany i niczego nie zmienia) i działa tylko
  na użytkownikach i `inetOrgPerson`.
- Jedno wpisane hasło może trafić na wiele kont jednym poleceniem, jak w edytorze zbiorczym.
- **Wpisane hasło jest trzymane tylko w pamięci planu** i znika, gdy obiekt opuszcza plan (po udanym wykonaniu, *Wyczyść plan*
  albo przez późniejsze polecenie, które je zastępuje), po zamknięciu okna i po zakończeniu sesji połączenia. Żadnego hasła nie ma
  w konsoli, historii, wierszach wyników, wierszach podglądu, skrypcie PowerShell, audycie ani dzienniku; wygenerowane istnieje
  dopiero po wykonaniu, na karcie *Hasła* podglądu. Rejestrowanie z zasad grupy (rozdział 8) widzi jednak to, co sam wpiszesz
  jako zwykły tekst (np. w `ConvertTo-SecureString -AsPlainText`) – używaj `Read-Host -AsSecureString` albo `-GeneratePassword`.

## 10. Czego okno jeszcze nie robi

- **Nie wszystko przez plan (reszta R2).** Nie da się usunąć z planu jednego obiektu (jest *Wyczyść plan*), przenieść polecenia
  z historii PowerShell do okna ani użyć w tym samym planie obiektu, który plan dopiero tworzy. Nie ma `New-AdmComputer`,
  parametrów `-Instance`, `-Type`, `-PassThru`, `-PasswordNeverExpires`, `-CannotChangePassword`, `-AccountExpirationDate` i
  `-Country` ani dodawania nowego obiektu do grup. Nie ma dysku `AD:`. Tego
  dokonasz w oknach programu.
- **Brak modułów RSAT (etap R3).** `Import-Module ActiveDirectory` i `GroupPolicy` są odrzucane, a `Get-ADUser` i inne polecenia
  `…-AD…` w oknie nie istnieją. Używaj `Get-AdmUser` i jego krewnych; R3 doda moduły skierowane na kontroler domeny okna i
  przetłumaczy ich polecenia zapisu na plan zmian.
- **Brak modułów Microsoft 365** (ścieżka C), zdalnych sesji PowerShell do serwerów, zadań w tle, skryptów z plików (`.ps1`)
  i skryptów uruchamianych według harmonogramu.
- **Brak uzupełniania nazw plików.** Tab uzupełnia polecenia, parametry, zmienne, nazwy atrybutów i kontenery okna, nie nazwy
  plików; okno nigdy nie czyta katalogu na każdy klawisz. Uzupełnianie trwa najwyżej 5 sekund: własna funkcja `TabExpansion2`,
  która się zapętla, jest wtedy zatrzymywana (także przez *Zatrzymaj* albo następny Tab), a taka, której zatrzymać się nie da,
  zostaje porzucona jak polecenie – okno działa dalej w nowej sesji, bez wcześniejszych zmiennych i funkcji.
- **Wiersz stanu liczy wiersze, nie obiekty.** Okno pokazuje sformatowany tekst silnika, więc mówi *12 wierszy danych
  wyjściowych*, nie *12 obiektów*.
- `LockedOut` to własna flaga kontrolera domeny, gdy ją zwraca, a w przeciwnym razie „ma czas blokady”; lista kont w programie
  stosuje dodatkowo czas blokady z zasad domeny.

## 11. Klawiatura

| Gdzie | Klawisz | Co robi |
|---|---|---|
| Wiersz poleceń | **Enter** | Uruchamia polecenie, gdy jest kompletne; dodaje wiersz, gdy nie jest (otwarty cudzysłów, nawias, blok skryptu, `\|` na końcu). Przy otwartej liście uzupełnień bierze zaznaczone dopasowanie; gdy polecenie czeka na odpowiedź, wysyła odpowiedź. |
| | **Shift+Enter** | Zawsze dodaje wiersz |
| | **Tab**, **Shift+Tab**, **Ctrl+Spacja** | Uzupełnia (jedno dopasowanie jest wstawiane, kilka otwiera listę), cofa się na liście, otwiera listę |
| | **Esc** | Zamyka listę albo wyszukiwanie w historii |
| | **Góra**, **Dół** | Wiersze polecenia wielowierszowego, potem historia, potem z powrotem do tego, co pisałeś |
| | **Ctrl+R** | Przeszukuje historię; wpisuj, aby zawężać, **Backspace** usuwa znak |
| | **Ctrl+L** | Czyści wyniki (`cls` w poleceniu robi to samo) |
| | **Ctrl+C** | Kopiuje, gdy zaznaczono tekst; w przeciwnym razie **zatrzymuje trwające polecenie** – także w polu hasła pytania, którego wpisany tekst jest odrzucany |
| | **Ctrl+Z** | Cofa ostatnią zmianę tekstu; polecenie, które zostało uruchomione, i wysłana odpowiedź nie wracają |
| Obszar wyników | **Ctrl+C** | Kopiuje zaznaczone wiersze (bez zaznaczenia: zatrzymuje polecenie) |
| | **Enter** | Otwiera pierwszą nazwę wyróżniającą zaznaczonego wiersza |
| | **Esc** | Powrót do wiersza poleceń |
| Lista planu | **Enter**, dwukrotne kliknięcie | Otwiera właściwości zaznaczonego obiektu (nowego, którego jeszcze nie ma, nie otwiera) |
| | **Esc** | Powrót do wiersza poleceń |
| Okno siatki | **Enter**, dwukrotne kliknięcie | Otwiera obiekt |
| | **Ctrl+C** | Kopiuje zaznaczone wiersze |

Edytor koloruje polecenie w trakcie pisania: polecenia, parametry, zmienne, ciągi znaków, liczby, słowa kluczowe i komentarze
(kolory podążają za motywem jasnym, ciemnym i wysokiego kontrastu; w wysokim kontraście zlewają się z kolorem tekstu).

## 12. Gdy coś nie działa

| Co widzisz | Co sprawdzić |
|---|---|
| *Ta instalacja nie zawiera silnika PowerShell.* | To wydanie Sternika AD zbudowano bez silnika. Użyj standardowego pakietu. |
| *Nie można uruchomić PowerShell* | Zamknij okno i otwórz je ponownie – także wtedy, gdy stało się to po wyłączeniu trybu zaufanego (nowa sesja nie wystartowała) albo po pozostawionym poleceniu. Powód jest w komunikacie. Jeśli się powtarza, zgłoś to ([PILOTAZ.md, rozdział 4](PILOTAZ.md#4-zgłaszanie-problemów)) z wersją programu. |
| Polecenie się nie kończy | **Zatrzymaj** (albo Ctrl+C). Jedno dopasowanie wyrażenia regularnego (`-match`, `-replace`, `-split`, `switch -regex`, `Select-String`, `[regex]`) trwa najwyżej 2 sekundy, potem kończy się błędem *The Regex engine has timed out…*. Polecenie utknięte w kodzie .NET, którego zatrzymanie nie przerywa (tryb zaufany albo `[regex]` z własnym, dłuższym limitem czasu), okno zostawia po 5 sekundach i mówi o tym w wierszu stanu i w oknie wyników: następne polecenie działa od razu, w nowej sesji, ale zmiennych, funkcji i modułów z wcześniejszych poleceń już w niej nie ma. Pozostawione polecenie może zajmować rdzeń procesora, dopóki się nie skończy albo nie zamkniesz programu; zamknięciu programu nie przeszkadza. |
| *Nie znaleziono użytkownika o tożsamości …* | Tożsamość nie istnieje, jest innego typu (`Get-AdmUser` nie znajdzie komputera) albo konto jej nie widzi. Nazwa wyróżniająca z przecinkiem w wartości wymaga cudzysłowu. |
| *Odmowa dostępu przy odczycie …* / *Atrybut '…' obiektu '…' nie został zwrócony …* | Konto okna nie ma prawa czytać obiektu albo atrybutu; kontroler domeny odpowiada na nieczytelny atrybut tak, jakby był pusty. Komunikat podaje atrybut jeden raz. |
| *The LDAP filter is not valid* | Składnia `-LdapFilter` lub `-Filter`: zrównoważone nawiasy, `(atrybut=wartość)`. |
| Nic nie wraca | Sprawdź filtr i `-SearchBase`; przy kilku parametrach filtra muszą pasować wszystkie. Nieistniejąca baza wyszukiwania to błąd, który ją nazywa. |
| *Only core types are supported in this language mode* | Zob. rozdział 7: użyj `New-Object PSObject -Property` albo włącz tryb zaufany. |
| *Method invocation is supported only on core types…* po `[adsi]`, `[wmiclass]` albo `[cimsession]` | W trybie domyślnym te obiekty nie zmieniają katalogu. Użyj poleceń `…-Adm…` (rozdział 9), które dodają zmiany do planu. |
| *-AccountPassword przyjmuje tylko SecureString…* (albo *-NewPassword…*) | Hasło podano zwykłym tekstem. Użyj `(Read-Host -AsSecureString 'Hasło')` albo `-GeneratePassword`. |
| Nie widać karty *Hasła* po wykonaniu | Karta jest tylko, gdy plan wygenerował hasło i udało się je ustawić; haseł wpisanych nie pokazuje. Sprawdź kartę *Wyniki*. |
| Polecenie zmieniające nic nie dodało do planu | Błąd w wynikach mówi dlaczego (brak obiektu, kilka dopasowań, odmowa planowania, konflikt z innym obiektem planu) albo ostrzeżenie mówi, że nie ma czego zmieniać. |
| *… is not available in the Sternik AD PowerShell window* / *The term '…' is not recognized* | Okno ma zamkniętą listę poleceń (rozdział 7). Komunikat mówi, czego użyć zamiast – do pliku `Export-AdmList` albo `Start-Transcript -Path` (rozdział 5). |
| Nazwy wyróżniające kończą się `…` | Użyj `Format-List`, szerszego okna albo `Select-Object -ExpandProperty DistinguishedName`. |
| Przełącznik trybu zaufanego jest wyłączony | Podpowiedź mówi, dlaczego: trwa polecenie, PowerShell się uruchamia, właśnie wyłącza tryb zaufany albo nie dał się uruchomić, w tej instalacji nie ma silnika, sesja połączenia się skończyła albo system wymusza ConstrainedLanguage (WDAC, AppLocker). |
| Uwaga mówi, że włączono transkrypcję lub rejestrowanie | Rozdział 8. To ustawienie zasad grupy tego komputera lub konta (rejestrowanie bloków skryptów: albo Twojego `powershell.config.json`), nie Sternika AD. |
| *Nie ma obiektów do pokazania: nie otwarto siatki* | Potok `Out-AdmGrid` był pusty. |
| *Otwartych jest już 10 okien siatki Out-AdmGrid …* | Naraz otwartych jest najwyżej 10 okien siatki (rozdział 4). Zamknij któreś z nich i uruchom polecenie ponownie. |
| *Plik … istnieje. Nic nie zapisano; użyj -Force* / *Nie wybrano pliku: nic nie zapisano.* | `Export-AdmList` zastępuje plik tylko z `-Force` i nie zapisuje niczego bez ścieżki ani pliku wybranego w oknie *Zapisz jako*. |
| `Get-Help` nie pokazuje przykładów | Usunięto plik `AdMng.PowerShell.dll-Help.xml` obok `AdMng.exe`. Przywróć go z pakietu. |

## 13. Ograniczenia i pilotaż

**Nikt jeszcze nie widział okna na ekranie**, także panelu planu. Silnik, polecenia i model okna są objęte testami automatycznymi na Linuksie i
Windows, a prawdziwe okno z prawdziwym silnikiem nad sztucznym katalogiem działa w testach na Windows. Testy tego, co dodał etap R2a (polecenia zmieniające, panel planu, blokada ADSI i WMI), przechodzą na Windows; testy tego, co dodał
etap R2b (nowe obiekty w panelu, karta *Hasła*), też przechodzą na Windows. Ustawiania haseł
przez szyfrowane i podpisywane LDAP oraz LDAPS, odmowy słabego hasła przez DC, praw do tworzenia i duplikatów UPN w lesie
nikt nie sprawdził na prawdziwej domenie Windows Server. Pilotaż na Windows
musi potwierdzić:

- wygląd kolorowanego tekstu (pole edytuje tekst przezroczysty, kolory rysuje warstwa pod nim), kursor i zaznaczenie w motywie
  jasnym, ciemnym i wysokiego kontrastu, przy skalowaniu 125 %–200 % oraz listę uzupełnień przy krawędzi ekranu;
- czytnik ekranu (Narrator, NVDA) z oknem: lista uzupełnień nie jest ogłaszana (wiersz błędu, ostrzeżenia albo uwagi ma nazwę
  zaczynającą się od swojego rodzaju – nazwy są sprawdzone testem, nikt ich jeszcze nie usłyszał);
- zasady okna pod **prawdziwymi zasadami grupy** (transkrypcja, rejestrowanie bloków skryptów, rejestrowanie modułów; klucze
  i reguły, który z nich wygrywa, pochodzą z kodu samego silnika i z udokumentowanych szablonów), własne ostrzeżenie 4104 silnika dla
  podejrzanego polecenia bez takiej zasady (pokazane testem silnika, jeszcze niewidziane w dzienniku zdarzeń Windows) oraz silnik pod
  **WDAC / AppLocker**;
- polecenia na **prawdziwym Windows Server AD** (testy przeszły nad sztucznym katalogiem i kontrolerem Samba), w tym prawa,
  które kontroler domeny zgłasza, wobec tych, które potem odrzuca (ochrona przed usunięciem, ograniczenia przenoszenia);
- że w trybie domyślnym żaden obiekt ADSI ani WMI nie zapisuje w prawdziwej domenie (testy i test opublikowanego programu,
  które sprawdzają to na Windows na maszynie bez domeny, przechodzą w CI).

Scenariusze pilotażu są w [PILOTAZ.md, rozdział 3.7](PILOTAZ.md#37-okno-powershell-r1-r2a-r2b).

Inne ograniczenia: PowerShell 7.6 powiększa `AdMng.exe` o około 38 MB, a każda poprawka bezpieczeństwa PowerShella oznacza nowe
wydanie Sternika AD. Skrypt w trybie zaufanym, który używa `System.Data.SqlClient`, nie znajdzie `sni.dll` (pakiet nie jest
otwartoźródłowy, więc go pominięto). Silnika nie ma w pakiecie Watchdoga.
