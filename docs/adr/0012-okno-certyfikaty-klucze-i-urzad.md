[English](../en/adr/0012-certificates-window-keys-and-ca.md) · **Polski**

# ADR-0012: Certyfikaty w imieniu innych osób – klucze w pamięci, pliki kluczy i połączenie z urzędem

- Status: **przyjęta** (2026-12-15). Decyzje właściciela projektu z 14 i 15 grudnia 2026 (rozdział 3.1 notatki
  wykonawczej); dotyczą etapu P2a + P4a. **Zmiana z 25 grudnia 2026:** pliki `.sig` przyjdą później (niżej)
- Data: 2026-12-15
- Zmienia: [ADR-0003](0003-brak-lokalnych-danych.md) (pliki kluczy certyfikatów wystawianych w imieniu innych osób jako
  eksport operatora; ich hasła i klucze tylko w pamięci) i [ADR-0005](0005-sesja-przypieta-do-dc.md) (drugi kierunek
  sieciowy obok kontrolera domeny: urząd certyfikacji, który wybierze operator); stosuje
  [ADR-0004](0004-jeden-potok-zmian.md) do akcji na urzędzie, nie zmieniając jej
- Dotyczy: okno *Certyfikaty*, wystawianie dla wielu osób i praca z urzędem ([CERTYFIKATY.md](../CERTYFIKATY.md));
  zasady 1, 2, 4 i 5 w `CLAUDE.md` są zmienione razem z tą decyzją
- Notatka wykonawcza: [`docs/dev/p-certificate-services.md`](../dev/p-certificate-services.md), rozdział 3 (wiążąca dla
  etapu P2a + P4a; podrozdział 3.14 opisuje, co faktycznie zbudowano)

## Kontekst

Zespół IT właściciela wystawia certyfikaty do podpisu dokumentów skryptami: silnik PowerShell rejestruje certyfikat w
imieniu jednej osoby (agent rejestracji, CertEnroll), okno WPF go uruchamia, a skrypt bash z OpenSSL w Cygwinie buduje
plik `.sig` – kontener klucza dla programu do podpisu, którego używa organizacja. Skrypty zostawiają klucz każdej osoby
w magazynie `CurrentUser\My` operatora, przekazują hasła przez pliki tymczasowe, zapisują w folderze dziennik i spis z
imionami, nazwiskami i adresami e-mail, budują część filtrów LDAP bez zabezpieczania wartości i czytają zasady
rejestracji CertEnroll z dowolnego kontrolera domeny.

Właściciel zdecydował, że Sternik AD zastąpi te skrypty: certyfikaty dla wielu osób naraz, pliki `.pfx` i `.sig` w
folderze, który wybierze operator, hasło dla każdej osoby, kod QR z gotowym SMS-em, historia z bazy urzędu i pełna praca
z urzędem już w pierwszej wersji (etap P4 przyspieszony jako P4a). To nie mieści się w dotychczasowych zasadach:

- [ADR-0003](0003-brak-lokalnych-danych.md) – nic z katalogu na dysku; na dysku tylko ustawienia, eksport na wyraźne
  polecenie; hasła nigdy nie są zapisywane ani logowane;
- [ADR-0005](0005-sesja-przypieta-do-dc.md) i zasada 4 – wszystkie odczyty i zapisy sesji idą do jednego kontrolera
  domeny, a połączenia poza sesją są wymienione z nazwy;
- zasada 5 – każda zmiana przechodzi przez plan zmian, a żądanie do urzędu nie jest zapisem LDAP.

## Decyzja

1. **Klucze dla innych osób powstają tylko w pamięci.** Program tworzy klucz RSA osoby w pamięci (rozmiar z szablonu, co
   najmniej 2048 bitów), eksportuje go raz do bufora PKCS #8, zamyka go w plikach osoby i zeruje bufor. Klucz nigdy nie
   trafia do magazynu kluczy ani certyfikatów Windows: pliki PKCS #12 program czyta przez `Pkcs12Info` albo z
   `EphemeralKeySet` (pilnuje tego test źródeł). Klucz żądania, które czeka na zatwierdzenie, i klucz certyfikatu,
   którego pliki się nie zapisały, są tylko w pamięci zakresu okna połączenia i znikają z nim, przy rozłączeniu i przy
   połączeniu innym kontem.
2. **Pliki kluczy są eksportem operatora** (zmiana ADR-0003, punkty 2 i 3). W folderze głównym, który operator wybrał
   dla przebiegu, program zapisuje dla każdej osoby podfolder z plikami `.pfx` i `.sig`; nazwy podfolderu i plików
   pochodzą z konta (`sAMAccountName`, pierwsza litera imienia i nazwisko), a przemianowanie wcześniejszych plików na
   `*.bak_<czas>.*` jest częścią tego eksportu. Nic więcej: żadnego znacznika właściciela folderu (stary `_owner.txt`
   skryptów program tylko czyta), dziennika wystawień, spisu ani pamięci podręcznej, obrazu kodu QR, pliku z hasłami czy
   wynikami. Historię program czyta na żywo z bazy urzędu, a folder skanuje za każdym razem od nowa. Raport przebiegu
   (CSV albo HTML, nigdy z hasłem) powstaje tylko wtedy, gdy operator go zapisze. Ustawienia mogą zawierać folder
   główny, nazwę ostatniego szablonu, odcisk palca certyfikatu agenta operatora, długość hasła i domyślną flagę pliku
   `.sig`.
3. **Hasła plików kluczy są tylko w pamięci i na ekranie** (zmiana ADR-0003, punkt 5). Hasło losowe (alfabet 59 znaków
   bez znaków łatwych do pomylenia, kryptograficzny generator, co najmniej 12 znaków) jest przechowywane w
   `KeyFilePassword` – w tablicy `char[]` zerowanej przy czyszczeniu. Hasło wpisane przez operatora (tylko przy jednej
   osobie, co najmniej 12 drukowalnych znaków ASCII) zostaje w planie zmian (`PlannedChange.Password`), zamaskowane w
   podglądzie jak hasło przy resetowaniu: to zwykły napis (`string`), którego nie da się wyzerować i który żyje tak
   długo jak plan i jego wyniki. Na czas wywołania wystawcy jest kopiowane do `KeyFilePassword` zerowanego po nim; przy
   żądaniu oczekującym i przy niezapisanych plikach zostaje też druga taka kopia, którą pliki zostaną zapisane.
   `ToString()` każdego typu, który może nieść hasło, podaje tylko rodzaje i liczby. Hasło losowe jest pokazywane
   zakryte, z *Pokaż* i *Kopiuj* (schowek z pominięciem historii i chmury, czyszczony po 60 s) i jako kod QR rysowany w
   pamięci; wpisanego program nigdy ponownie nie pokazuje, nie kopiuje i nie umieszcza w kodzie QR. Żadne hasło nie
   trafia do pliku poza zaszyfrowanymi plikami kluczy, do procesu potomnego, audytu, odpowiednika planu w PowerShell,
   wyjątku, dziennika, e-maila ani raportu.
4. **Drugi kierunek sieciowy: urząd certyfikacji** (zmiana ADR-0005). Odczyty LDAP zostają przy jednym kontrolerze
   domeny okna (wyszukiwanie osób po adresie w całym lesie idzie do wykazu globalnego tego samego kontrolera, tylko do
   odczytu). Nowe jest połączenie DCOM/RPC z szyfrowaniem pakietów z serwerem urzędu przedsiębiorstwa, który operator
   wybierze z odczytu PKI: MS-WCCE (wysłanie i odbiór żądania) i MS-CSRA (widoki bazy, role, ograniczenia agentów
   rejestracji, zatwierdzenie, odrzucenie, odwołanie, cofnięcie odwołania, publikacja listy CRL). Nigdy zasady
   rejestracji CertEnroll, strona `/certsrv` ani pobieranie z adresów AIA, CDP i OCSP – łańcuchy i listy CRL pochodzą z
   AD. Pierwsza wersja woła urząd przez `certcli` i `certadm` z kontem Windows operatora i tylko wtedy, gdy okno jest
   połączone tym kontem; połączenie z poświadczeniami okna przyjdzie po potwierdzeniu w laboratorium. Folder główny na
   udziale sieciowym to ścieżka operatora, nie adres wzięty z AD. Zasada 4 w `CLAUDE.md` staje się listą połączeń poza
   sesją.
5. **Akcje na urzędzie są akcjami planu zmian** (zgodnie z [ADR-0004](0004-jeden-potok-zmian.md)). Wystawienie,
   zatwierdzenie, odrzucenie, odwołanie, cofnięcie odwołania i publikacja listy CRL mają podgląd, sprawdzenie przed
   pierwszym wywołaniem urzędu, audyt bez wartości tajnych, odpowiednik w PowerShell (`certreq`, `certutil`) i – gdzie
   się da – plan cofnięcia. Wystawienia nie da się cofnąć (cofnięciem jest odwołanie); odwracalne jest tylko
   wstrzymanie. Plan wystawiania idzie po jednej osobie; pliki osoby są zapisywane w jej kroku wystawienia, a
   *Zatrzymaj* działa między osobami, nigdy w trakcie wywołania urzędu. *Utwórz .sig z pliku .pfx…* i skan folderu nie
   są akcjami planu: niczego nie zapisują w katalogu ani w urzędzie.

## Konsekwencje

- Dwa nowe projekty, używane tylko przez aplikację i nigdy niedostarczane w pakiecie usługi Sternik Watchdog:
  `AdMng.Pki` (pakiet `System.Security.Cryptography.Pkcs`, MIT; osobny projekt, bo `AdMng.Watchdog.Core` korzysta z
  `AdMng.Core`) i `AdMng.CertificateAuthority` (klient urzędu, tylko Windows w czasie działania). Kod QR rysuje QRCoder
  (MIT). Żadne narzędzie zewnętrzne (`certreq`, OpenSSL, Cygwin) nie dostaje klucza ani hasła; ani Cygwin, ani OpenSSL
  nie są potrzebne.
- Format `.sig` to format właściciela. Słabo zabezpiecza klucz (jeden skrót SHA-256 na próbę hasła) i nie zmieni się bez
  programu do podpisu. Chronią go długość hasła (co najmniej 12 znaków, ustawienie nie zejdzie niżej) i uprawnienia
  folderu głównego, które ustawia organizacja – program żadnych nie ustawia.
- Klucze żądań oczekujących giną przy rozłączeniu; program pyta wcześniej i proponuje odrzucenie tych żądań.
- Testy: zgodność plików `.sig` i `.pfx` z `openssl` w CI na Linuksie (zadanie `key-files`), klient urzędu na
  samodzielnym urzędzie w CI na Windows (zadanie `ca-lab`), test, że praca z plikami kluczy nie zostawia nic w
  magazynach profilu; reszta to punkty laboratorium (rozdział 3.9 notatki, [CERTYFIKATY.md, rozdział
  24](../CERTYFIKATY.md#24-laboratorium--domena-testowa-windows)).
- Polityka prywatności nie dostaje nowego połączenia z internetem: urząd certyfikacji jest serwerem organizacji, który
  wybiera operator.
- Dziennik diagnostyczny nadal nie zawiera wartości: liczby i czasy, nigdy nazwa osoby, numer seryjny, odcisk palca,
  ścieżka, szablon, hasło ani klucz.
- Etap P2b (pierwsza część, [`p2b-certificate-issuance.md`](../dev/p2b-certificate-issuance.md)) stosuje te same zasady
  do certyfikatów serwerów z *Wystaw certyfikat…*: klucz powstaje w pamięci, wpisane hasło nigdzie nie jest zapisywane,
  a plik `.pfx` (z kopią `.bak`) we wskazanym przez operatora miejscu jest jego eksportem.

## Rozważone alternatywy

- **Uruchamianie skryptów właściciela** (PowerShell, Cygwin i OpenSSL) jako procesów potomnych – hasło musiałoby trafić
  do innego procesu (wiersz poleceń, plik), a każdy komputer operatora potrzebowałby Cygwina. Odrzucone.
- **CertEnroll w kontekście operatora**, jak w skryptach – klucz zostaje w magazynie operatora, a zasady rejestracji
  czytane są przez LDAP poza sesją okna. Odrzucone.
- **Zapisywanie `_owner.txt`** jako znacznika właściciela folderu – wartości z katalogu zapisane na potrzeby programu.
  Odrzucone: folder identyfikuje certyfikat w jego pliku `.sig` (SID, UPN, adres e-mail).
- **Własny dziennik wystawień** (jak dziennik Korespondencji, ze skrótami) – właściciel wybrał bazę urzędu jako
  historię; dziennik byłby kolejnym wyjątkiem od ADR-0003.
- **Rejestracja przez stronę `/certsrv`** – wymaga roli rejestracji przez sieć Web na serwerze (a z nią ryzyka ESC8) i
  nie daje widoków bazy ani akcji urzędnika. Odrzucone.

## Zmiana ADR-0003 i ADR-0005

- **ADR-0003**, punkt 2: na dysku mogą być także pliki kluczy certyfikatów wystawianych w imieniu innych osób – w
  folderze, który wybrał operator, z nazwami z konta i kopiami `.bak` (punkt 2 tej decyzji). Punkt 3: ich zapis i raport
  przebiegu są eksportem na wyraźne polecenie operatora. Punkt 5: hasła plików kluczy nigdy nie są zapisywane ani
  logowane, a klucze, które program generuje, trafiają na dysk tylko zaszyfrowane, w plikach kluczy (punkty 1 i 3).
- **ADR-0005:** sesja nadal pracuje z jednym kontrolerem domeny. Wywołania urzędu certyfikacji nie są częścią sesji LDAP
  i idą do jednego serwera urzędu, który wybrał operator (punkt 4).

## Zmiana z 25 grudnia 2026 – pliki `.sig` później

Właściciel zdecydował, że na razie nie dodajemy `.sig`: dodamy go później, gdy przekaże program, który czyta pliki
`.sig`, i opisze, jak działa (decyzja 22 notatki wykonawczej). Wydanie etapu P2a + P4a wystawia więc tylko pliki `.pfx`.
Jeden przełącznik ustawiany w kodzie, nigdy ustawienie użytkownika (`CertificateFeatures.SigFiles`, wyłączony), chowa
zapisywanie plików `.sig`, *Utwórz .sig z pliku .pfx…*, ustawienie wymuszenia zmiany hasła i każde sformułowanie o
`.sig`; kod i jego testy zostają. Pliki `.sig`, które już istnieją, program nadal czyta – żeby sprawdzić, czyj to
folder, i pokazać jego zawartość – i niczego w nich nie zmienia. Do tego czasu punkty 2 i 5 dotyczą tylko plików `.pfx`,
a ponowne wystawienie nie odwołuje poprzedniego certyfikatu: trzyma go plik `.sig`, który zostaje w użyciu, a pliku
`.pfx` nie da się odczytać bez hasła.
