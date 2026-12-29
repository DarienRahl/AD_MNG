[English](README.md) · **Polski**

# Laboratorium testowe (Samba AD DC)

Jednorazowy kontroler domeny do rozwoju i testów integracyjnych – **nigdy** nie uruchamiaj tych skryptów
na komputerze należącym do prawdziwej domeny (nadpisują `/etc/samba/smb.conf` i `/etc/krb5.conf`).

```bash
sudo LAB_USERS=400 LAB_COMPUTERS=250 LAB_BULK_USERS=0 tools/testlab/setup-samba-dc.sh
```

Skrypt instaluje Sambę (Ubuntu 24.04), tworzy domenę `CONTOSO.TEST` i ładuje dane wygenerowane przez
`generate_ldif.py` (deterministyczne, ziarno 2026):

```
DC=contoso,DC=test
└── OU=Firma
    ├── OU=Pracownicy        OU=IT, Księgowość, Sprzedaż, Kadry, Marketing, Logistyka, Zarząd
    ├── OU=Komputery         OU=Warszawa, Kraków, Gdańsk, Wrocław, Poznań  (każde: Laptopy, Stacjonarne)
    ├── OU=Serwery
    ├── OU=Grupy             OU=Bezpieczeństwa, OU=Dystrybucyjne (grupy globalne/lokalne/uniwersalne, zagnieżdżenia)
    ├── OU=Konta serwisowe   konta testowe i usługowe
    ├── OU=Wyłączone
    ├── OU=Kontakty
    └── OU=Masowe            tylko gdy LAB_BULK_USERS > 0 (testy wydajności, grupa > 1500 członków)
```

| Konto | Hasło | Uprawnienia |
|---|---|---|
| `Administrator@contoso.test` | `P@ssw0rd!2026` | Domain Admin |
| `helpdesk.test@contoso.test` | `Passw0rd!Lab2026` | delegacja na `OU=Pracownicy`: reset hasła, odblokowanie, `pwdLastSet`, telefony |
| `odczyt.test@contoso.test` | `Passw0rd!Lab2026` | zwykły użytkownik – tylko odczyt |

Kilka kont w `OU=Sprzedaż` jest celowo zablokowanych (próg blokady = 5).

Testy integracyjne:

```bash
export ADMNG_TEST_LDAP_SERVER=127.0.0.1
export ADMNG_TEST_LDAP_USER='Administrator@contoso.test'
export ADMNG_TEST_LDAP_PASSWORD='P@ssw0rd!2026'
dotnet test tests/AdMng.Directory.IntegrationTests
dotnet test tests/AdMng.PowerShell.Tests   # testy silnika, z testami poleceń odczytu PowerShell w laboratorium
```

Lab dopuszcza proste wiązanie (simple bind) bez TLS wyłącznie po to, by działały `ldapsearch -x` i testy na
Linuksie. Aplikacja produkcyjnie używa Negotiate (Kerberos) z podpisywaniem i szyfrowaniem lub LDAPS.

Jeśli laboratorium nie odpowiada na porcie 389 (np. po restarcie kontenera), uruchom je ponownie poleceniem
`samba -D` i poczekaj, aż port 389 zacznie przyjmować połączenia.

### ServerUnavailable (LDAP 81) w testach

Sporadyczne w CI błędy „Add failed: ServerUnavailable (LDAP 81)” podczas masowego tworzenia kontaktów nie pochodziły od
Samby. Błędy CI, przy których był dziennik błędów, miały przy pierwszym nieudanym żądaniu połączenia błąd systemowy 4
(przerwane wywołanie). W laboratorium ten sam błąd pojawiał się przy równoległych zapisach, gdy kończyły się procesy
potomne procesu testów, przy czym Samba nie zamykała żadnego połączenia (w nagraniu ruchu każde FIN/RST wysyłał klient,
w jej dzienniku na poziomie 3 są tylko rozłączenia rozpoczęte przez klienta), a każdy „nieudany” obiekt istniał po
teście. Przyczyna leżała w kliencie: zakończenie procesu potomnego (`ldapsearch`, `samba-tool`, `smbclient` i procesy
sondy uruchamiane przez testy) wysyła do procesu testów sygnał `SIGCHLD`, który przerywa `poll()` libldap czekającej na
odpowiedź, a libldap bez opcji `LDAP_OPT_RESTART` zgłasza to jako „server down”. Opcja jest teraz włączana dla całego
procesu przed pierwszym połączeniem (`OpenLdapTls.EnableRestartOnSignals` w `src/AdMng.Directory/OpenLdapTls.cs`,
wywoływane przez `LdapConnectionFactory`); test `tests/AdMng.Directory.IntegrationTests/Integration/SignalTests.cs`,
szczegóły w `tests/AdMng.Directory.IntegrationTests/README.md`. Wcześniejsze LDAP 81 w czasie działania `samba-tool`,
z powodu których kolekcja testów `SambaTool` działa osobno, miały prawdopodobnie tę samą przyczynę (zakończenie
`samba-tool` wysyła ten sam sygnał); ten przypadek wywnioskowano, nie odtworzono.

Jeśli LDAP 81 wróci, najpierw sprawdź, kto zamyka połączenia. Zadanie laboratorium w CI zakłada laboratorium
z `LAB_SAMBA_LOG_LEVEL=3` i wypisuje powody obok błędów zapisanych przez testy (`ADMNG_TEST_LDAP_ERROR_LOG`: komunikat
libldap i błąd systemowy, 4 = przerwane wywołanie). W działającym laboratorium przełącz procesy serwera LDAP Samby na
poziom dziennika 3 (potem z powrotem na poprzedni, który pokazuje `smbcontrol <pid> debuglevel`) i policz powody
zakończenia połączeń:

```bash
for pid in $(pgrep -f 'task\[ldap\]'); do sudo smbcontrol "$pid" debug 3; done
sudo grep -o "Terminating connection - .*" /var/log/samba/log.samba | sort | uniq -c
```

`NT_STATUS_LOCAL_DISCONNECT` (po żądaniu unbind), `NT_STATUS_CONNECTION_DISCONNECTED`, `NT_STATUS_END_OF_FILE`,
`NT_STATUS_CONNECTION_RESET` (klient zamknął TCP) oraz `tstream_tls_accept_recv` (klient przerwał uzgadnianie TLS) to
rozłączenia, które zaczął klient; każdy inny powód oznacza, że połączenie zakończyła Samba.

### Kerberos (SASL GSSAPI) przez LDAP

Sternik Watchdog na Linuksie łączy się z DC przez LDAP 389 z Kerberosem i szyfrowaniem SASL (GSSAPI, SSF ≥ 56). Do tego
konto DC musi mieć SPN-y `ldap/<nazwa DC>` (np. `ldap/vm.contoso.test`), a pełna nazwa DC musi się rozwiązywać.
Wcześniej laboratorium miało tylko SPN-y `HOST/…` i GSSAPI kończyło się błędem `Server not found in Kerberos
database`. Przyczyna: Samba dopisuje SPN-y `ldap/` zadaniem `dnsupdate`, które uruchamia `samba_spnupdate` przez
`#!/usr/bin/python3`; gdy `/usr/bin/python3` to inna wersja niż ta, dla której zbudowano moduły Samby (tu 3.13 zamiast
3.12), skrypt kończy się po cichu błędem `No module named 'ldb'`. Dodatkowo `--dns-backend=NONE` nie daje żadnego
rekordu dla nazwy DC.

`setup-samba-dc.sh` robi teraz oba kroki sam (bez zmiany `smb.conf`). W działającym, starszym laboratorium wystarczy
raz (jako root):

```bash
dc=$(ldapsearch -x -LLL -H ldap://127.0.0.1 -b '' -s base dnsHostName | sed -n 's/^dnsHostName: //p')
getent hosts "$dc" || echo "127.0.0.1 $dc" >> /etc/hosts
/usr/bin/python3.12 /usr/sbin/samba_spnupdate --verbose      # interpreter z modułami Samby
```

Sprawdzenie (prywatny `krb5.conf` z `kdc = <nazwa DC>`, bilet w prywatnej pamięci podręcznej):

```bash
KRB5_CONFIG=… KRB5CCNAME=FILE:… kinit Administrator@CONTOSO.TEST
LDAPCONF=… ldapsearch -Y GSSAPI -H "ldap://$dc" -b 'DC=contoso,DC=test' -s base dn   # SASL SSF: 256
```

`LDAPCONF` wskazuje plik z `SASL_NOCANON on` i `SASL_SECPROPS minssf=56,noanonymous,noplain` (jak
`packaging/admng-watchdog/etc/ldap.conf`, w pakiecie `/etc/admng-watchdog/ldap.conf`). Testy narzędzia keytabu i GSSAPI opisuje
[`watchdog/README.md`](watchdog/README.pl.md) („Konto usługi i keytab”).

### Sprzątanie po testach

Każdy przebieg testów pracuje we własnym OU bezpośrednio pod domeną: `OU=AdMngIntegration-<czas UTC>-<losowe>`
(`tests/AdMng.Directory.IntegrationTests`), `OU=AdMngPowerShell-<czas UTC>-<losowe>` (testy poleceń odczytu okna
PowerShell w laboratorium, `tests/AdMng.PowerShell.Tests`) albo `OU=WatchdogIT-<czas UTC>-<losowe>`
(`tests/AdMng.Watchdog.IntegrationTests`), więc równoległe przebiegi (kilka kopii roboczych, zadania CI) nie
przeszkadzają sobie. Opis OU wskazuje proces testów (`[run <host> pid <id> started <czas>]`). Na starcie przebieg usuwa
OU przebiegów, które się skończyły – proces na tym samym hoście już nie działa (przebieg przerwany) albo OU jest
starsze niż 2 godziny (właściciel na innym hoście, stare `OU=AdMngIntegration` wcześniejszych wersji) – a OU
trwających przebiegów zostawia. Na końcu usuwa własne OU. Testy wykrywania w laboratorium
(`tests/AdMng.Watchdog.Core.Tests`, `LabDetectionTests`) nie mają OU przebiegu: każdy test zakłada
`OU=WD-Detect-<cel>-<losowe>` bezpośrednio pod domeną i usuwa je na końcu; przerwany przebieg je zostawia, a żaden
kolejny go nie usuwa – usuń je ręcznie.

Samba wykonuje naraz tylko jedną transakcję zapisu (w laboratorium ok. 0,1 s na usunięty obiekt) i przerywa każde
żądanie LDAP po 300 s. Usunięcie drzewa po stronie serwera (kontrolka tree delete) dla OU z tysiącami obiektów –
przebieg testów katalogu tworzy dwie grupy po 1600 członków i 3200 kontaktów, czyli ok. 5 minut pracy – kończyło się
więc błędem `timeLimitExceeded`, zostawiało obiekty i przez cały ten czas blokowało zapisy innych przebiegów. Dlatego
testy usuwają drzewa po stronie klienta (`tests/AdMng.Directory.IntegrationTests/Infrastructure/LabCleanup.cs`): grupy
tracą członków jedną modyfikacją, potem każdy obiekt jest usuwany osobno, od najgłębszych, z limitem 10 minut na
żądanie. Każde żądanie trwa ułamek sekundy, więc zapisy innych przebiegów przeplatają się z nimi. Jeśli laboratorium
jest zajęte (przekroczony czas, LDAP busy) albo nie działa, przebieg kończy się komunikatem, co zrobić; pozostałości,
których nie udało się usunąć, są tylko zgłaszane (komunikaty diagnostyczne:
`dotnet test ... -- xUnit.DiagnosticMessages=true`) i usunie je następny przebieg.

Ręcznie (tylko własne OU testów, nigdy `OU=Firma`):

```bash
ldapsearch -x -H ldap://127.0.0.1 -D 'Administrator@contoso.test' -w 'P@ssw0rd!2026' \
  -b 'DC=contoso,DC=test' -s one '(|(ou=AdMngIntegration*)(ou=AdMngPowerShell-*)(ou=WatchdogIT-*)(ou=WD-Detect-*))' dn description whenCreated
ldapdelete -x -H ldap://127.0.0.1 -D 'Administrator@contoso.test' -w 'P@ssw0rd!2026' -r 'OU=WatchdogIT-…,DC=contoso,DC=test'
```

### Przebieg, który kończy się kodem wyjścia 134 (DLR-4)

Testy integracyjne Watchdoga w przebiegu CI 45409758368 (commit `7e13cff6`) skończyły się po ok. 9 s komunikatem
`Catastrophic failure: Test process crashed with exit code 134` (SIGABRT), bez żadnego nieudanego testu. Raport awarii
wskazał przyczynę: `__libc_free` ← `LdapConnection.ConstructEntry` ← `ldap_next_attribute` ← `ConstructEntry` ←
`SendRequest` ← `AdMng.Directory.LdapAsync` (wątek roboczy, który wykonuje wyszukiwanie). System.DirectoryServices.Protocols
zwalnia każdą nazwę atrybutu wpisu odpowiedzi (`ldap_memfree`), a potem wywołuje `ldap_next_attribute` z uchwytem
połączenia; gdy połączenie zostało w międzyczasie zwolnione (Dispose), to wywołanie rzuca wyjątek, a blok `finally` metody
zwalnia tę samą nazwę drugi raz ([dotnet/runtime#35189](https://github.com/dotnet/runtime/issues/35189), otwarte od 2020).
glibc przerywa proces (`free(): double free detected in tcache 2`, `corrupted double-linked list`) albo sterta zostaje
uszkodzona i proces kończy się później sygnałem SIGSEGV (kod wyjścia 139) lub zawiesza się w `malloc`. Sternik AD
zwalniał połączenia z puli, gdy wyszukiwanie na nich jeszcze budowało odpowiedź: na Linuksie wyszukiwanie wykonuje
blokujące `SendRequest` na wątku roboczym, które trwa dalej po anulowaniu wywołującego, a zamknięcie sesji zwalniało od
razu wszystkie połączenia – host Watchdoga, który się zatrzymuje (każdy host testowy, `systemctl stop` lub `restart`,
aktualizacja pakietu), sesja porzucana przez usługę po chwilowym błędzie, gdy inne zadanie czyta, połączenie anulowane
lub nieudane w trakcie pierwszych odczytów. Ten sam kod działa na Windows (sesja okna połączenia); tam błędu nie
odtworzono.

Od tej poprawki połączenie nigdy nie jest zwalniane, gdy trwa na nim żądanie (`src/AdMng.Directory/LdapConnectionPool.cs`).
Żądanie trwa, dopóki S.DS.P z nim nie skończy, także gdy wywołujący dawno przestał czekać; połączenie, które opuszcza pulę
(zerwane, bezczynne albo sesja się zamyka), nie przyjmuje nowych żądań i jest zwalniane po zakończeniu ostatniego z nich.
Zamknięcie sesji anuluje jej żądania (wywołujący dostają od razu `ObjectDisposedException`), wyłącza (shutdown) gniazdo
zajętego połączenia (żądanie czekające na serwer wraca) i czeka najwyżej 2 s; połączenie, na którym żądanie trwa dłużej, jest
zwalniane po jego zakończeniu. Tak samo nawiązywanie połączenia postępuje ze swoim pierwszym połączeniem.

Sprawdza to `tests/AdMng.Directory.IntegrationTests`: `Unit/PoolCloseTests` ze sztucznym nadawcą (bez laboratorium) oraz
`Integration/CloseWhileRequestRunsTests` przeciw laboratorium w procesie potomnym – program `tests/AdMng.Directory.DisposeProbe`
zamyka sesję w wielu chwilach wyszukiwania wszystkich użytkowników i komputerów ze wszystkimi atrybutami, a chwilę, w której
S.DS.P buduje wpisy, rozpoznaje po pamięci, którą przydziela (`ldap_result` czekając nie przydziela żadnej). Kontrola
pozytywna zwalnia w ten sam sposób zwykłe połączenia S.DS.P i ten proces potomny musi zginąć. W laboratorium, 20 przebiegów
po 20 zamknięć na przypadek: przed poprawką żaden z 60 procesów potomnych nie przetrwał (zwolnienie w trakcie wyszukiwania
6 × 134, 10 × 139 i 4 × żądanie na zwolnionym połączeniu; anulowanie, potem zwolnienie 6 × 134 i 14 × 139; anulowane
nawiązywanie połączenia 16 × 134 i 4 × 139), po niej każdy z 60 zakończył się kodem wyjścia 0 (1200 zamknięć). Z biblioteką
System.DirectoryServices.Protocols 10.0.13, którą dostarcza Watchdog i której ten projekt testów używa od wersji 0.16.1
(wcześniej dostawał 10.0.15, wersję Sternika AD, przez PowerShell SDK), wynik jest ten sam: 15 z 15 przebiegów trzech
przypadków przetrwało, 5 z 5 przebiegów kontroli pozytywnej zginęło.
Same testy integracyjne Watchdoga przed poprawką nie wywróciły się w 20 lokalnych przebiegach – przerwanie wymaga, by
zamknięcie trafiło w pętlę wpisów dużej odpowiedzi, a to wymusza dopiero ten program – a po niej przeszły w 20 z 20
przebiegów. Ręcznie:

```bash
dotnet build tests/AdMng.Directory.IntegrationTests -c Release
cd tests/AdMng.Directory.IntegrationTests/bin/Release/net10.0
dotnet AdMng.Directory.DisposeProbe.dll dispose-during-search 20   # także cancel-then-dispose, cancel-connect: kod wyjścia 0
dotnet AdMng.Directory.DisposeProbe.dll raw 60                     # kontrola pozytywna: ginie (134 lub 139) albo się zawiesza
```

Gdyby przebieg znów skończył się kodem wyjścia 134, zadanie CI „Integration tests” wypisuje raport awarii procesu (krok
„Crash reports”, `crash-report-summary.py`: wątek, który się wywrócił, z ramkami natywnymi i zarządzanymi).

### Schemat kart (wyszukiwanie właściciela karty)

Testy laboratoryjne wyszukiwania właściciela karty
(`tests/AdMng.Directory.IntegrationTests/Integration/CardOwnerLookupLabTests.cs`, `docs/dev/phase3-card-lookup.md`,
etap 1) potrzebują własnych atrybutów kart. `add-card-schema.sh` dodaje je z pliku `card-schema.ldf` poleceniem
`samba-tool domain schemaupgrade --ldf-file`: klasę pomocniczą `admngTestCardHolder` z atrybutami `admngTestCsnText`
(Unicode String, jednowartościowy) i `admngTestCsnPrintable` (Printable String, wielowartościowy), oba po 1–64 znaki i
bez indeksu, dołączoną do klasy `user` (a więc także do inetOrgPerson i komputerów, nie do kontaktów).

```bash
sudo tools/testlab/add-card-schema.sh
ADMNG_TEST_CARD_SCHEMA=required dotnet test tests/AdMng.Directory.IntegrationTests \
  --filter "FullyQualifiedName~CardOwnerLookupLabTests" -- xUnit.DiagnosticMessages=true
```

- Tylko laboratorium: zmiany schematu nie da się cofnąć, a klasa `user` zachowuje nową klasę pomocniczą na stałe. Skrypt
  można uruchamiać wielokrotnie – laboratorium, w którym klasa jest już dołączona do `user`, jest tylko sprawdzane – i
  odmawia pracy, gdy schemat ma tylko część zmian.
- Restart nie jest potrzebny: działająca Samba (w laboratorium 4.19) od razu korzysta z nowego schematu. Skrypt to
  sprawdza – każde z 12 nowych połączeń musi wymienić nowe atrybuty w `allowedAttributes` istniejącego użytkownika
  (każdy proces roboczy LDAP Samby ma własną kopię schematu) – i restartuje `samba` tylko wtedy, gdy nie nastąpi to w
  ciągu `LAB_SCHEMA_WAIT` sekund (domyślnie 180).
- Samba przy zmianie schematu przebudowuje indeks całej bazy, więc ten krok trwa tym dłużej, im większa jest baza: 1–2 s
  w domyślnym laboratorium (26 MB), około 25 s w laboratorium przygotowanym z `LAB_BULK_USERS=20000` (860 MB). W
  laboratorium, którego zestawy testów używały od tygodni (1,6 GB, głównie usunięte obiekty, 270 000 rekordów), trwało
  to ponad 9 minut i zostało przerwane; takie laboratorium najpierw przygotuj od nowa (`setup-samba-dc.sh`).
- Bez schematu testy są pomijane (z komunikatem wskazującym skrypt); z `ADMNG_TEST_CARD_SCHEMA=required` kończą się
  błędem. CI uruchamia je w osobnym zadaniu („Card lookup lab tests”) na laboratorium przygotowanym tylko dla nich, więc
  schemat nigdy nie trafia do laboratorium pozostałych zestawów testów.
- Co testy zapisują (komunikaty diagnostyczne): dopasowanie równości przy innej wielkości liter – Unicode String ją
  znajduje (bez rozróżniania wielkości liter, jak w AD), Printable String nie (z rozróżnianiem, jak `serialNumber`,
  dlatego wyszukiwanie zawsze wysyła oba warianty); oraz czas wyszukiwania. W laboratorium z `LAB_BULK_USERS=20000`
  (20 444 osoby, trzy nieindeksowane atrybuty kart, 66–69 warunków równości) szybkie wyszukiwanie trwało 680–720 ms, a
  pełne przeszukanie 820–930 ms (trzy przebiegi); cel notatki – 1 s przy 20 000 osób – pozostaje pomiarem pilotażowym na
  AD (A20).

### Strefy DNS

Testy laboratoryjne odczytu stref DNS (`tests/AdMng.Directory.IntegrationTests/Integration/DnsZoneLabTests.cs`,
`docs/dev/n-dns-dhcp.md`, etap N1) potrzebują partycji DNS, których laboratorium nie ma (`setup-samba-dc.sh` przygotowuje
domenę z `--dns-backend=NONE`). `add-dns-zones.sh` tworzy `DomainDnsZones` i `ForestDnsZones` ze strefami domeny
laboratorium i wskazówkami do serwerów głównych (`samba_upgradedns --dns-backend=SAMBA_INTERNAL`, po dodaniu kont DNS,
których to narzędzie potrzebuje, żeby odczytać domenę).

```bash
sudo tools/testlab/add-dns-zones.sh
ADMNG_TEST_DNS_ZONES=required dotnet test tests/AdMng.Directory.IntegrationTests \
  --filter "FullyQualifiedName~DnsZoneLabTests" -- xUnit.DiagnosticMessages=true
```

- Tylko laboratorium. Skrypt zatrzymuje `samba` na czas aktualizacji i uruchamia ją ponownie; laboratorium, które ma już
  strefy, jest tylko sprawdzane. Kontroler nadal nie odpowiada na zapytania DNS (`smb.conf` nie ma `dns` w
  `server services`): program czyta strefy przez LDAP, a `samba-tool dns`, którego używają testy, działa przez RPC.
- Aktualizacja wymaga adresu IPv4 innego niż `127.x` dla rekordów `A` kontrolera: pierwszego z `hostname -I` albo
  `LAB_DNS_IPV4`. Ustawienie `interfaces = lo` laboratorium jest zmieniane tylko na czas tego przebiegu.
- Testy tworzą strefy o nazwach `admngit-…` (poleceniem `samba-tool dns`, a węzeł usunięty i warunkową strefę
  przekazującą przez LDAP) i potem je usuwają. Bez partycji są pomijane; z `ADMNG_TEST_DNS_ZONES=required` kończą się
  błędem. CI uruchamia je w zadaniu „Card lookup lab tests”, którego laboratorium jest do tego przygotowane.

## Sternik Watchdog

Usługę monitorującą **Sternik Watchdog** uruchamia się przeciwko temu laboratorium skryptami z
[`watchdog/`](watchdog/README.pl.md): Mailpit jako serwer SMTP z podglądem wiadomości, odbiornik webhooków i kart Teams,
scenariusz zmian w jednorazowym `OU=WatchdogDemo` oraz opcjonalny prawdziwy Kerberos.

```bash
tools/testlab/watchdog/run-watchdog-lab.sh --reset --background   # usługa + Mailpit + odbiornik
tools/testlab/watchdog/configure-lab.sh --test                    # SMTP, kanały, odbiorcy (przez API)
tools/testlab/watchdog/lab-scenario.sh --verify                   # zmiany w katalogu i sprawdzenie powiadomień
tools/testlab/watchdog/run-watchdog-lab.sh --stop
```

Testy integracyjne usługi (`tests/AdMng.Watchdog.IntegrationTests`) potrzebują dodatkowo konta tylko do odczytu i
Mailpit:

```bash
tools/testlab/watchdog/start-mailpit.sh
export ADMNG_TEST_LDAP_READONLY_USER='odczyt.test@contoso.test' ADMNG_TEST_LDAP_READONLY_PASSWORD='Passw0rd!Lab2026'
export ADMNG_TEST_SMTP_HOST=127.0.0.1 ADMNG_TEST_SMTP_PORT=1025 ADMNG_TEST_MAILPIT_API=http://127.0.0.1:8025
dotnet test tests/AdMng.Watchdog.IntegrationTests
```
