[English](en/CERTIFICATES.md) · **Polski**

# Usługi certyfikatów (AD CS) i okno Certyfikaty w programie Sternik AD

Ten dokument opisuje etapy P1 i P2a + P4a ścieżki P, pierwszą część etapu P2b – jeden certyfikat z pliku żądania albo
dla serwera (rozdział 25) – oraz pierwszą część etapu P3 – naprawy uwag o szablonach certyfikatów (rozdział 5.6). Etap **P1** to **przegląd infrastruktury kluczy publicznych lasu tylko do
odczytu**, czytany na żywo z partycji konfiguracji przez LDAP. Sternik AD pokazuje urzędy certyfikacji przedsiębiorstwa,
zaufane urzędy główne i pośrednie, magazyn NTAuth, listy CRL, agentów odzyskiwania kluczy, identyfikatory OID i szablony
certyfikatów – z odczytanymi flagami i z tym, **kto naprawdę może się na nie zarejestrować**. Ocenia zdrowie w stylu
*PKI przedsiębiorstwa* (`pkiview.msc`), bezpieczeństwo według katalogu ESC (numeracja Certipy) i gotowość na silne
mapowanie certyfikatów (KB5014754), a na kontach dodaje trzy karty właściwości.

Etap **P2a + P4a** zbiera to wszystko w osobnym, dużym oknie **Certyfikaty**. Okno pokazuje certyfikaty opublikowane na
kontach, pliki kluczy w folderze i bazę urzędu certyfikacji. **Wystawia certyfikaty do podpisu dokumentów dla wielu osób
naraz** – w imieniu każdej z nich, przez certyfikat agenta rejestracji operatora, w plikach `.pfx` z hasłem dla każdej
osoby – i przejmuje tę pracę od skryptów, którymi zespół IT robił ją dotąd (bez Cygwina i bez OpenSSL). **Plików `.sig`
ta wersja nie tworzy** – przyjdą później (rozdział 21). Pracuje też z samym urzędem: zatwierdza i odrzuca żądania,
odwołuje certyfikaty, cofa wstrzymanie i publikuje listy CRL. Plan całej ścieżki:
[README, ścieżka P](../README.pl.md#ścieżka-p--urząd-certyfikacji-ad-cs-i-certyfikaty--p1-); projekt techniczny:
[docs/dev/p-certificate-services.md](dev/p-certificate-services.md) (rozdział 2 – P1, rozdział 3 – P2a + P4a).

> **Stan:** etap P1 jest zaimplementowany i czeka na pilotaż na Windows Server AD z AD CS. Etap P2a + P4a sprawdzają
> testy na fałszywym katalogu i fałszywym urzędzie, testy zgodności plików `.pfx` z OpenSSL na Linuksie, testy
> klienta urzędu na samodzielnym urzędzie zainstalowanym w CI na Windows i testy interfejsu na Windows. W domenie z
> urzędem przedsiębiorstwa nie był jeszcze uruchamiany: co potwierdzi dopiero laboratorium, mówi rozdział 24. Pierwszą
> część P2b sprawdzają testy na fałszywym katalogu i urzędzie, a w CI na Windows – testy na samodzielnym urzędzie i testy
> interfejsu; w domenie z urzędem przedsiębiorstwa strona nie była uruchamiana (rozdział 25.8). Naprawy
> z etapu P3 sprawdzają testy na fałszywym katalogu i testy interfejsu na Windows – w prawdziwej domenie też jeszcze
> nie.

Zasady, które obowiązują wszędzie:

- **Zmiany tylko przez plan zmian.** Dokumenty P1 same niczego nie zmieniają w AD. Wystawienie certyfikatu (także ze
  strony *Wystaw certyfikat…*) i każda
  akcja na urzędzie (zatwierdzenie, odrzucenie, odwołanie, cofnięcie wstrzymania, publikacja listy CRL) to akcje planu
  zmian: podgląd, sprawdzenie przed pierwszym wywołaniem urzędu, dziennik sesji i – tam, gdzie się da – plan cofnięcia.
  Wystawienia nie da się cofnąć: wystawiony certyfikat można tylko odwołać. Cofnąć da się tylko wstrzymanie. *Napraw…*
  w przeglądzie bezpieczeństwa zmienia tylko szablony certyfikatów, także przez plan zmian, po wpisaniu nazwy szablonu
  (rozdział 5.6).
- **Jeden kontroler domeny i urząd, który wybierzesz.** Wszystkie odczyty LDAP idą do kontrolera domeny okna (osoby
  szukane po adresie w całym lesie – do wykazu globalnego tego samego kontrolera). Nowe jest połączenie DCOM/RPC z
  serwerem urzędu certyfikacji, który wybierze operator – z szyfrowaniem pakietów (rozdział 15). Program nie korzysta z
  zasad rejestracji CertEnroll ani ze strony rejestracji `/certsrv` i niczego nie pobiera z adresów AIA, CDP ani OCSP.
  Poza tym, jak w P1: uzgadnianie TLS z portami LDAPS kontrolerów domeny i – tylko na przycisk – sprawdzenie adresów
  HTTP z certyfikatów (rozdział 10).
- **Nic z katalogu na dysku poza plikami, o które poprosi operator.** Odczytane obiekty PKI, wiersze bazy urzędu, wyniki
  skanu folderu i wyniki wystawiania istnieją tylko w pamięci okna połączenia. Pliki `.pfx` (i ich kopie
  `.bak_<czas>`) w folderze, który operator wybrał, plik `.pfx` serwera i plik zapisany przez *Zapisz certyfikat…* są
  jego eksportem. Program nie zapisuje znacznika właściciela folderu, dziennika
  wystawień ani spisu certyfikatów: historię czyta na żywo z bazy urzędu, a folder skanuje za każdym razem od nowa. Inny
  plik powstaje tylko wtedy, gdy operator wybierze eksport albo *Zapisz raport…* i wskaże plik.
- **Klucze i hasła tylko w pamięci.** Klucz prywatny osoby (i serwera) program tworzy w pamięci, zapisuje go tylko
  zaszyfrowany w pliku i czyści bufory; klucz nigdy nie trafia do magazynu certyfikatów Windows. Hasło do plików widać tylko na
  ekranie (zakryte, *Pokaż*, *Kopiuj*, kod QR) – nigdy w pliku, e-mailu, raporcie ani dzienniku. Materiał klucza z
  katalogu (`userPKCS12`, poświadczenia mobilne i inne klucze) nadal nie jest pokazywany, kopiowany ani eksportowany –
  także w Edytorze atrybutów i w kolumnach list (rozdział 8).

Przykłady pochodzą z domeny testowej `contoso.test` (nazwa NetBIOS `CONTOSO`) z wymyślonymi urzędami „Kontoso Główny CA”
(urząd główny) i „Kontoso Wystawiający CA” (urząd wystawiający) oraz osobami Łucja Żółć-Nowak (`lucja.zolc`), Jan de la
Cruz (`jan.delacruz`) i Grzegorz Brzęczyszczykiewicz (konto wyłączone).

## 1. Co obejmują etapy P1, P2a + P4a i P2b

| Strona albo karta | Co pokazuje | Zamiast |
|---|---|---|
| *Usługi kluczy publicznych* (przegląd, P1) | urzędy przedsiębiorstwa z certyfikatem, ścieżką i szablonami, zaufane urzędy i NTAuth, listy CRL, agenci odzyskiwania kluczy, identyfikatory OID, zdrowie, certyfikaty LDAPS kontrolerów domeny | `pkiview.msc`, *Edytor ADSI*, `certutil` |
| *Szablony certyfikatów* (P1) | wszystkie szablony lasu z odczytanymi flagami i okresami, urzędy, które je wystawiają, kto może się zarejestrować i kto może zmienić szablon, porównanie dwóch szablonów | `certtmpl.msc` (także karta *Zabezpieczenia*) |
| *Przegląd bezpieczeństwa AD CS* (P1) | ustalenia ESC1–5, 9, 13, 14, 15 i 17 z poziomem, warunkiem, ścieżką ataku, kontami i grupami | `certipy find -vulnerable`, Locksmith |
| *Napraw…* w przeglądzie bezpieczeństwa (P3, pierwsza część) | naprawy szablonu certyfikatu przez plan zmian, z cofnięciem (rozdział 5.6) | ręczne zmiany w `certtmpl.msc` |
| *Gotowość na silne mapowanie i NTAuth* (P1) | konta ze słabymi mapowaniami, szablony uwierzytelniania bez rozszerzenia SID, urzędy spoza NTAuth, certyfikaty LDAPS i KDC kontrolerów domeny | ręczne sprawdzenia według KB5014754 |
| Karty *Opublikowane certyfikaty*, *Mapowania nazw*, *Poświadczenia kluczy* (P1) | certyfikaty, jawne mapowania certyfikatów i klucze Windows Hello / FIDO zapisane na koncie | karty ADUC, *Edytor atrybutów* |
| *Start* (P2a + P4a) | urzędy z ich zdrowiem i Twoimi rolami, żądania oczekujące, wygasające certyfikaty, podsumowanie kontroli, certyfikat agenta | – |
| *W katalogu* (P2a + P4a) | certyfikaty opublikowane na kontach domeny albo OU, ze stanem i odwołaniem z list CRL w AD | ręczne przeglądanie kont, `certutil -verify` |
| *W folderze* (P2a + P4a) | pliki kluczy w folderze głównym (`.pfx` i pliki `.sig` po starych skryptach) – czytane na żywo, z właścicielem sprawdzonym w AD | zakładka przeglądu certyfikatów w skryptach zespołu IT |
| *W bazie urzędu* (P2a + P4a) | wystawione, oczekujące, nieudane i odwołane certyfikaty z filtrami po stronie urzędu; zatwierdzanie, odrzucanie, odwołanie, cofnięcie wstrzymania, publikacja listy CRL | `certsrv.msc`, `certutil -view`, `-resubmit`, `-deny`, `-revoke`, `-crl` |
| *Wystaw dla wielu osób…* (P2a + P4a) | kreator: osoby, urząd i szablon, agent, pliki i hasła, podgląd planu, wyniki z hasłami i kodem QR | skrypty zespołu IT (`certreq`, CertEnroll; budowanie plików `.sig` – jeszcze nie, rozdział 21) |
| *Kontrole* (P2a + P4a) | wygasające certyfikaty, ważne certyfikaty wyłączonych kont, kilka ważnych certyfikatów jednej osoby, foldery innych osób, kopie `.bak`, ryzykowne szablony | – |
| *Wystaw certyfikat…* (P2b, pierwsza część) | jeden certyfikat: z pliku żądania PKCS#10 z dowolnego systemu albo z nowym kluczem dla serwera WWW lub komputera w pliku `.pfx`; *Zapisz certyfikat…* z łańcuchem | `certreq`, *Prześlij nowe żądanie* w `certsrv.msc` |

Przy okazji P1 rozszerza zakładkę *Uprawnienia* w oknie *Przegląd kont* (U4b): delegowania czytane są teraz także z
kontenerów PKI w partycji konfiguracji (lokacje nadal nie), z dwoma nowymi prawami – *Zapis właściwości szablonu
certyfikatu istotnej dla bezpieczeństwa* i *Zapis altSecurityIdentities (jawne mapowania certyfikatów)*. Domyślne
uprawnienia PKI Windows (administratorzy domeny głównej lasu, *Wydawcy certyfikatów*, komputer urzędu na własnych
obiektach) nie są zgłaszane.

**Nie w tych etapach:** klucz w magazynie Windows (wystawianie dla siebie i dla tego komputera), odnowienie,
certyfikaty kontrolerów domeny i szablony pozwalające się logować, certyfikaty z podpisem własnym i CEP/CES (dalsze
części P2b);
naprawy obiektów PKI, NTAuth, mapowań i kont oraz edycja szablonów, uprawnień, NTAuth, mapowań i kluczy (dalsze części
P3); odczyt konfiguracji samego urzędu – a z nim ESC6, ESC7, ESC8, ESC10, ESC11 i ESC16 – i widok anomalii (P4b);
analiza zdarzeń KDC, reguły Watchdoga i historia kluczy z Watchdoga (P5). ESC12 jest poza zakresem programu. Sternik AD **nie podpisuje dokumentów i nie sprawdza podpisów** –
podpisuje się w programie do podpisu, którego używa organizacja (*Podpisz plik* i *Sprawdź podpis* to możliwy późniejszy
etap). Program nie drukuje też instrukcji dla osoby, która dostaje certyfikat.

## 2. Okno Certyfikaty

Wszystko, co opisuje ten dokument, jest w jednym oknie **Certyfikaty**. Każde okno połączenia ma najwyżej jedno takie
okno: drugie otwarcie tylko je pokazuje. Okno należy do okna połączenia, pracuje z jego kontrolerem domeny i kontem i
zamyka się razem z nim. Jest duże (ok. 1280 × 800) i można zmieniać jego rozmiar. Po lewej jest lista stron, po prawej
wybrana strona: nagłówek, wiersz stanu, pasek narzędzi i treść.

| Strona | Co pokazuje | Rozdział |
|---|---|---|
| *Start* | urzędy z ich zdrowiem i Twoimi rolami, żądania oczekujące, wygasające certyfikaty, podsumowanie kontroli | 12 |
| *Usługi kluczy publicznych* | przegląd PKI lasu | 3 |
| *Szablony certyfikatów* | szablony, flagi, kto może się zarejestrować | 4 |
| *Przegląd bezpieczeństwa AD CS* | ustalenia ESC | 5 |
| *Gotowość na silne mapowanie i NTAuth* | raport gotowości | 6 |
| *W katalogu* | certyfikaty opublikowane na kontach | 13 |
| *W folderze* | pliki kluczy w folderze głównym | 14 |
| *W bazie urzędu* | baza urzędu i akcje na urzędzie | 15, 16 |
| *Wystaw dla wielu osób…* | kreator wystawiania | 17–20 |
| *Wystaw certyfikat…* | jeden certyfikat z pliku żądania albo dla serwera | 25 |
| *Kontrole* | problemy ze wszystkich źródeł | 22 |

**Jak otworzyć okno:**

- **Drzewo:** węzeł **Usługi kluczy publicznych** pod węzłem domeny (za węzłami zasad grupy). Kliknięcie węzła otwiera
  okno na stronie *Usługi kluczy publicznych*, a jego trzy węzły podrzędne – *Szablony certyfikatów*, *Przegląd
  bezpieczeństwa AD CS* i *Gotowość na silne mapowanie i NTAuth* – na swoich stronach. Strzałki tylko przechodzą przez
  te węzły, a **Enter** otwiera stronę zaznaczonego. Menu kontekstowe (kliknięcie prawym przyciskiem nie otwiera okna):
  *Otwórz*, a na węźle głównym także cztery polecenia z menu.
- **Widok → Usługi kluczy publicznych w drzewie** pokazuje albo ukrywa węzeł (domyślnie jest widoczny; ustawienie jest
  wspólne dla wszystkich okien; to samo jest w *Ustawienia → Zasady grupy i certyfikaty*).
- **Narzędzia → Usługi certyfikatów (AD CS)**: *Usługi kluczy publicznych…*, *Szablony certyfikatów…*, *Przegląd
  bezpieczeństwa AD CS…*, *Gotowość na silne mapowanie i NTAuth…* – każde otwiera okno na swojej stronie.
- **Menu kontekstowe** użytkowników, grup i jednostek organizacyjnych (także kilku zaznaczonych obiektów): **Wystaw
  certyfikaty…** otwiera kreator *Wystaw dla wielu osób…* z tymi osobami – członkami grupy albo użytkownikami jednostki
  organizacyjnej (rozdział 17.1).
- **Paleta poleceń** (Ctrl+K) – każda strona ma swoje polecenie:

| Strona | Identyfikator | Grupa |
|---|---|---|
| *Start* | `pki.window` | *Narzędzia* |
| *Usługi kluczy publicznych* | `pki.overview` | *Narzędzia* |
| *Szablony certyfikatów* | `pki.templates` | *Narzędzia* |
| *Przegląd bezpieczeństwa AD CS* | `pki.security` | *Narzędzia* |
| *Gotowość na silne mapowanie i NTAuth* | `pki.readiness` | *Narzędzia* |
| *W katalogu* | `pki.directory` | *Narzędzia* |
| *W folderze* | `pki.folder` | *Narzędzia* |
| *W bazie urzędu* | `pki.caDatabase` | *Narzędzia* |
| *Wystaw dla wielu osób…* | `pki.issue` | *Narzędzia* |
| *Wystaw certyfikat…* | `pki.request` | *Narzędzia* |
| *Kontrole* | `pki.checks` | *Narzędzia* |
| *Usługi kluczy publicznych w drzewie* | `view.pkiNodes` | *Widok* |

Cztery dokumenty P1 nie otwierają się już jako karty okna połączenia – są stronami okna *Certyfikaty* i działają jak
dotąd. Strony prowadzą do siebie nawzajem: *Otwórz szablon* przechodzi do strony *Szablony certyfikatów* z zaznaczonym
szablonem, *Otwórz urząd* – do przeglądu z zaznaczonym urzędem, a *Otwórz konto*, *Otwórz grupę*, *Otwórz komputer* i
*Otwórz obiekt* otwierają kartę właściwości obiektu.

**Jeden odczyt na okno.** Strony korzystają z tego samego odczytu PKI okna połączenia (i z jednego liczenia kont –
rozdział 4.2): druga strona nie czyta katalogu ponownie. *Odśwież*, *Sprawdź ponownie*, *Odczytaj ponownie* albo F5 na
dowolnej stronie P1 czyta wszystko od nowa, a pozostałe strony pokazują nowy odczyt. Strony *W katalogu*, *W folderze*
i *W bazie urzędu* czytają swoje dane osobno (rozdziały 13, 14 i 16). *Zmień kontroler domeny…*, rozłączenie i
zamknięcie okna połączenia usuwają odczyt z pamięci.

**Wiersz stanu.** Każda strona ma pod nagłówkiem jeden wiersz stanu. W spoczynku podaje podsumowanie (co odczytano,
kiedy i skąd, zaznaczony wiersz). Podczas odczytu mówi, co się czyta i na jakim etapie (*obiekty AD CS: 1 204*, *konta:
500*), i ma przycisk *Zatrzymaj*; przycisk, który odczyt rozpoczął (*Odśwież*, *Sprawdź ponownie*, *Odczytaj ponownie*),
jest na ten czas przyciskiem *Anuluj*. Odczyt nieudany zostaje w wierszu jako stan strony – błąd z przyczyną i
przyciskiem *Ponów* – a zatrzymany jako uwaga, że strona może nie pokazywać wszystkiego (przegląd bezpieczeństwa: że
pokazuje wyniki wcześniejszego sprawdzenia – rozdział 5), z tym samym przyciskiem, który odczyt rozpoczął (*Odśwież*,
*Sprawdź ponownie*, *Odczytaj ponownie*); stan trwa, dopóki strona nie zostanie odczytana ponownie. Sprawdzenie adresów
HTTP (3.6), sprawdzenie certyfikatów LDAPS (3.7, 6) i sprawdzenie przeglądu bezpieczeństwa (5) mówią o sobie tak samo:
etap, *Zatrzymaj* i – gdy się nie uda albo zostanie zatrzymane – wynik w wierszu. Zdania prawdziwe dla zawartości,
dopóki jest pokazywana (uwagi z odczytu, urząd poza NTAuth, szablon bez ocenionych praw, zakres przeglądu), są uwagami
obok niej, a nie komunikatami wiersza. Zatrzymane sprawdzenie adresów HTTP albo certyfikatów LDAPS nie zmienia wyników i
proponuje swój przycisk (*Sprawdź adresy HTTP*, *Sprawdź certyfikaty LDAPS*); nieudane – *Ponów*.

**Zamykanie, rozłączenie i niezapisane hasła.** Wygenerowane hasła, klucze żądań oczekujących i klucze certyfikatów,
których pliki się nie zapisały, należą do okna połączenia, nie do okna *Certyfikaty*:

- Dopóki któregoś wygenerowanego hasła nie pokazano ani nie skopiowano albo program trzyma któryś klucz, okno
  *Certyfikaty* pyta przed zamknięciem. To tylko przypomnienie: zamknięte okno niczego nie gubi, a otwarte ponownie
  pokazuje te same wiersze, hasła i klucze. Przebieg wystawiania, który trwa dalej po zamknięciu okna (*Zamknij i
  kontynuuj w tle*), też niczego nie gubi: jego wyniki trafiają do pamięci okna połączenia.
- Gdy okno samo coś właśnie wykonuje (np. przebieg wystawiania), pyta przy zamykaniu tylko o to, co z tym zrobić, bez
  tego przypomnienia – *Zatrzymaj i zamknij* zatrzymuje od razu.
- Niezapisany plik `.pfx` serwera (rozdział 25.5) jest inny: należy do okna *Certyfikaty*, które pyta przed jego
  porzuceniem, także gdy coś właśnie wykonuje; pyta też zamykane okno połączenia (i *Zakończ program*).
- Zamykane okno połączenia i **Rozłącz** pytają tak samo i proponują *Odrzuć te żądania* (rozdział 20.2); po odpowiedzi
  hasła i klucze są usuwane z pamięci.
- Gdy okno połączy się innym kontem albo zostanie rozłączone, hasła i klucze też są usuwane; zmiana kontrolera domeny
  ich nie usuwa. Hasła i klucze jednej sesji nigdy nie trafiają do następnej.

## 3. Przegląd „Usługi kluczy publicznych”

Wiersz stanu pod nagłówkiem podaje podsumowanie (np. *Urzędy przedsiębiorstwa: 2 · szablony: 26 · zaufane urzędy główne:
1 · certyfikaty NTAuth: 1*) i skąd oraz kiedy odczytano dane (*odczytano z dc01.contoso.test, 13.10.2026 14:00*). Przegląd czyta jednym
stronicowanym wyszukiwaniem `CN=Public Key Services,CN=Services,CN=Configuration,…` z deskryptorami zabezpieczeń.
*Odśwież* (F5) czyta ponownie.

Panel **Uwagi z odczytu** mówi, czego odczyt nie mógł zobaczyć – AD po cichu pomija obiekty, których konto nie może
odczytać:

| Uwaga | Znaczenie |
|---|---|
| *Nie znaleziono kontenera Usługi kluczy publicznych – w tym lesie nie ma AD CS* | las bez AD CS (np. laboratorium Samba); przegląd jest pusty |
| *Odmowa dostępu do kontenera Usługi kluczy publicznych – PKI nie zostało ocenione* | konto okna nie może czytać kontenera; nic nie jest oceniane jako „bezpieczne” |
| *Obiekt PKI jest niewidoczny – brak obiektu albo brak prawa odczytu* | brakuje dobrze znanego kontenera (`CN=NTAuthCertificates`, `CN=Enrollment Services`, `CN=Certificate Templates`, `CN=Certification Authorities`, `CN=AIA`, `CN=CDP`, `CN=OID`, `CN=KRA`) |
| *Nie można odczytać deskryptora zabezpieczeń szablonu – jego prawa nie zostały ocenione* | brak prawa odczytu uprawnień szablonu; taki szablon nigdy nie jest traktowany jako bezpieczny |
| *Wartość certyfikatu nie jest poprawnym kodowaniem DER* (i to samo dla listy CRL) | wiersz zostaje, ale bez szczegółów |
| *Nie znaleziono obiektu komputera serwera urzędu certyfikacji* | przy urzędzie nie ma *Otwórz komputer* i *Zdalne akcje…* |
| *Serwer urzędu certyfikacji należy do innej domeny – jego SID jest nieznany, więc liczy się jako konto spoza Tier 0* | okno domeny podrzędnej, urząd w domenie głównej (rozdział 11) |
| *Nie można rozpoznać w tym oknie podmiotu zabezpieczeń lub połączonej grupy (inna domena lasu)* | uprawnienie albo grupa z innej domeny lasu – liczba kont nieznana |

Przejściowy błąd kontrolera (serwer niedostępny, zajęty) jest błędem odczytu, a nie komunikatem „w tym lesie nie ma AD
CS”.

### 3.1 Urzędy przedsiębiorstwa

Obiekty `CN=Enrollment Services` – kolumny *Nazwa*, *Host*, *Ważny do*, *Stan*, *NTAuth* i *Szablony*. Panel szczegółów
zaznaczonego urzędu:

- **Certyfikat urzędu** – podmiot, wystawca, ważność, klucz publiczny, algorytm podpisu, numer seryjny, odcisk palca
  (SHA-1) i SHA-256, alternatywna nazwa podmiotu, przeznaczenie, punkty dystrybucji listy CRL i dostęp do informacji o
  urzędzie; liczba certyfikatów w `cACertificate` (z odnowieniami – pokazywany jest najnowszy).
- **Ścieżka certyfikacji** zbudowana wyłącznie z certyfikatów urzędów zapisanych w AD (wystawca = podmiot, identyfikator
  klucza wystawcy = identyfikator klucza podmiotu): *(zaufany urząd główny w AD)* na końcu albo *(certyfikatu wystawcy
  nie ma w AD)*. Nic nie jest pobierane z sieci.
- **Szablony certyfikatów do wystawienia** (`certificateTemplates`) z przyciskiem *Otwórz szablon*.
- **Usługi rejestracji certyfikatów w sieci Web (CES)** z `msPKI-Enrollment-Servers`.
- **Otwórz komputer** i **Zdalne akcje…** (K1, [KOMPUTERY.md](KOMPUTERY.md)) dla serwera urzędu – po obiekcie komputera
  znalezionym w domenie okna (po `dNSHostName`). Serwer z innej domeny lasu: *Serwer urzędu należy do innej domeny lasu
  – otwórz go z okna tamtej domeny.*

### 3.2 Zaufane urzędy i NTAuth

Certyfikaty z `CN=Certification Authorities` (*Zaufany urząd główny*), `CN=AIA` (*Urząd pośredni (AIA)*, *Certyfikat
krzyżowy (AIA)*) i `CN=NTAuthCertificates` (*NTAuth*) – kolumny *Magazyn*, *Podmiot*, *Wystawca*, *Ważny do*, *Stan*,
*Urząd przedsiębiorstwa* (dopasowanie po skrócie certyfikatu, nie po nazwie) i *Odcisk palca*; szczegóły jak w 3.1.

Podsumowanie NTAuth: *Certyfikaty NTAuth: 1 · urzędy przedsiębiorstwa w NTAuth: 1 z 2*. Urząd przedsiębiorstwa jest w
NTAuth, gdy magazyn zawiera którykolwiek z jego certyfikatów. Gdy urząd wystawia szablony logowania (uwierzytelnianie
klienta), a nie ma go w NTAuth, przegląd ostrzega: *Kontoso Główny CA wystawia certyfikaty logowania (Logowanie-Kartą),
ale nie ma go w magazynie NTAuth – logowanie kartą i certyfikatem z jego certyfikatami się nie powiedzie.*

### 3.3 Listy CRL

Listy z `CN=CDP` – kolumny *Urząd*, *Host*, *Rodzaj* (*Podstawowa lista CRL*, *Różnicowa lista CRL* z numerem listy
podstawowej, *Lista odwołań urzędów (ARL)*), *Numer*, *Data wejścia w życie*, *Następna aktualizacja*, *Odwołane* i
*Stan*. Lista jest przypisana do urzędu po wystawcy i identyfikatorze klucza, nigdy po nazwie kontenera (`certutil`
zmienia nazwy urzędów w `CN=CDP` i `CN=AIA`). Odwołane certyfikaty są tylko liczone – ich numerów seryjnych P1 nie
pokazuje.

### 3.4 Agenci odzyskiwania kluczy i identyfikatory OID

- **Agenci odzyskiwania kluczy** (`CN=KRA`): *Agent*, *Podmiot*, *Wystawca*, *Ważny do*, *Stan*. Odzyskiwania kluczy nie
  ma w zakresie programu.
- **Identyfikatory OID** (`CN=OID`): *Nazwa wyświetlana*, *Rodzaj* (*Szablon certyfikatu*, *Zasady wystawiania*, *Zasady
  aplikacji*, *Inny*), *OID* i *Połączona grupa* (`msDS-OIDToGroupLink`) z przyciskiem *Otwórz grupę*. Zasada
  wystawiania połączona z grupą dodaje tę grupę do biletu Kerberos każdego, kto loguje się takim certyfikatem – zob.
  ESC13 w rozdziale 5.

### 3.5 Zdrowie

Karta **Zdrowie** ocenia PKI tak jak *PKI przedsiębiorstwa* (`pkiview.msc`), dla wszystkich urzędów naraz. Kolumny
*Urząd*, *Element*, *Stan*, *Ważny do*, *Lokalizacja* i *Wynik* (wynik sprawdzenia HTTP). Wiersze dla każdego urzędu
przedsiębiorstwa: *Certyfikat urzędu* (najnowszy z `cACertificate`), *Lokalizacja AIA* i *Lokalizacja CDP* z jego
certyfikatu (gdzie są certyfikat i lista CRL jego wystawcy), jego *Podstawowa lista CRL* i *Różnicowa lista CRL* z
`CN=CDP` oraz *Lokalizacja różnicowej listy CRL*; do tego certyfikaty agentów odzyskiwania kluczy i certyfikaty NTAuth.

| Stan | Certyfikat | Lista CRL |
|---|---|---|
| *OK* | ważny i do końca zostało więcej niż próg | do następnej aktualizacji zostało co najmniej `max(1 dzień, 20 % okresu ważności listy)` |
| *Wygasa* | do końca zostało najwyżej tyle dni, ile wynosi próg: 180 dni dla certyfikatów urzędów, 30 dni dla pozostałych (rozdział 9) | zostało mniej niż `max(1 dzień, 20 %)` |
| *Wygasła* | po dacie `NotAfter` | po dacie `nextUpdate` |
| *Niedostępna* | brak obiektu, nieczytelna wartość, lokalizacja bez certyfikatu wystawcy albo nieudane sprawdzenie HTTP | brak listy, lokalizacja bez listy tego urzędu albo nieudane sprawdzenie HTTP |
| *Nieznany* | przed datą `NotBefore` albo lokalizacja, której nie sprawdzono | lista bez `nextUpdate` (nigdy *Wygasła*) albo przed datą wejścia w życie |

Lokalizacje:

- `ldap:///CN=…` (bez hosta) – sprawdzane w tym, co odczytano: znaleziony obiekt ma swój stan, brakujący obiekt albo
  obiekt bez certyfikatu lub listy tego urzędu jest *Niedostępna*; lokalizacja spoza `CN=Public Key Services` jest
  *Nieznany*.
- `ldap://host/…`, `file:` i ścieżki UNC – *Nieznany* (nie sprawdzono): program nie łączy się z innym serwerem.
- `http://` i `https://` – *Nieznany*, dopóki operator nie naciśnie *Sprawdź adresy HTTP* (3.6).
- OCSP nie ma wiersza zdrowia (jak w `pkiview.msc`) – jest tylko na liście *Adresy HTTP*.

W wierszu stanu karty: podsumowanie (*OK: 9 · wygasa: 1 · wygasła: 0 · niedostępna: 1 · nieznany: 4*), a po sprawdzeniu
adresów HTTP także ich liczba; nad listą użyte progi i – dopóki adresy nie były sprawdzone – uwaga, że ich wiersze mają
stan *Nieznany*. Stany są
liczone **w chwili pokazania** z odczytu, bieżących progów i zegara: przy każdym przejściu na kartę, po F5 i po zmianie
progów w ustawieniach – bez ponownego czytania katalogu.

### 3.6 Sprawdzanie adresów HTTP

Adresy `http` i `https` z certyfikatów (AIA – wystawcy urzędu, CDP – podstawowa lista CRL, różnicowa lista CRL, OCSP)
program sprawdza **tylko po naciśnięciu *Sprawdź adresy HTTP*** na karcie *Zdrowie*. Bez tego nic nie jest pobierane.

- Do serwera docelowego nie trafiają żadne poświadczenia, ciasteczka ani wstępne uwierzytelnianie. Gdy stacja używa
  serwera proxy, żądania idą przez niego, a poświadczenia konta Windows dostaje tylko proxy.
- Najwyżej 3 przekierowania – każdy cel sprawdzany według tych samych zasad; 15 s na adres razem z treścią; treść do 20
  MB; 4 adresy naraz.
- `file:`, ścieżki UNC (wysłałyby NTLM do wskazanego hosta), `ldap://` (inny kontroler) i adresy z nazwą użytkownika i
  hasłem nie są kontaktowane: *Nie sprawdzono (to nie jest adres http/https)*.
- Treść AIA musi być certyfikatem (DER, PEM albo paczka PKCS #7 – liczy się pierwszy certyfikat urzędu), treść CDP –
  listą CRL; przy OCSP liczy się tylko osiągalność: każda odpowiedź HTTP to *OK* z kodem stanu (P1 nie wysyła zapytań
  OCSP). Budowanie łańcucha HTTPS niczego nie pobiera.
- Wyniki: lista **Adresy HTTP** z kolumnami *Rodzaj*, *Lokalizacja* i *Wynik* (*OK*, *Nie znaleziono (404)*, *Błąd
  HTTP*, *Brak odpowiedzi w ciągu 15 s*, *Większe niż 20 MB*, *To nie jest certyfikat ani lista CRL*, *Uzgadnianie HTTPS
  nie powiodło się*, *Nie można rozpoznać nazwy hosta*, *Nie można nawiązać połączenia*, *Nie sprawdzono (to nie jest
  adres http/https)*), a wiersze zdrowia dostają swój stan. Pobrana treść jest odrzucana zaraz po odczytaniu; wyniki są
  w pamięci okna do F5.
- Przebieg (*Sprawdzanie adresów AIA, CDP i OCSP – 3 z 8…*) widać w wierszu stanu karty; *Sprawdź adresy HTTP* jest na
  ten czas przyciskiem *Anuluj*, a zatrzymane sprawdzenie nie zmienia wyników.

### 3.7 Certyfikaty LDAPS kontrolerów domeny

Karta **Certyfikaty LDAPS** sprawdza certyfikat, który każdy kontroler domeny okna przedstawia na porcie LDAPS:

- **Kiedy:** przy pierwszym otwarciu karty, po naciśnięciu *Sprawdź certyfikaty LDAPS* oraz – gdy karta była już
  otwarta, a przegląd nadal jest otwarty – po F5 (w dowolnym dokumencie PKI okna: F5 odrzuca wyniki sondy razem z
  odczytem) i po zmianie kontrolera domeny. Nigdy w tle.
- **Co:** połączenie TCP z portem 636 każdego kontrolera domeny (i 3269 na wykazach globalnych) i **samo uzgadnianie
  TLS** – bez powiązania LDAP, bez certyfikatu klienta (kontroler o niego prosi – program żadnego nie oferuje) i bez
  danych aplikacji. Najwyżej 4 kontrolery naraz, po 5 s; kontroler okna pierwszy. Cel to nazwa z `dNSHostName`, nigdy
  adres IP.
- **Kolumny:** *Kontroler domeny*, *Port* (*636* albo *3269 (wykaz globalny)*), *Wynik* (*Przedstawiony certyfikat
  LDAPS*, *Nie można rozpoznać nazwy hosta*, *Port zamknięty*, *DC bez certyfikatu LDAPS (uzgadnianie TLS nie powiodło
  się)*, *Brak odpowiedzi w ciągu 5 s*, *Nieprawidłowa nazwa hosta*), *Sprawdzenia*, *Ważny do* i *Certyfikat KDC*.
- **Wiersz stanu:** sondowanie (*Sprawdzanie certyfikatów LDAPS kontrolerów domeny…*) można zatrzymać – *Sprawdź
  certyfikaty LDAPS* jest na ten czas przyciskiem *Anuluj*, a zatrzymane sondowanie nie zmienia wyników. Wynik to wiersze i
  podsumowanie (*Sprawdzone porty: 3; OK: 2; z problemem: 1.*). Sondowania, którego nie dało się wykonać, karta nie
  ukrywa: wiersz stanu mówi dlaczego i oferuje *Ponów*.
- **Sprawdzenia** przedstawionego certyfikatu: nazwa pasuje do kontrolera (wpis DNS w alternatywnej nazwie podmiotu, bez
  niego nazwa pospolita; symbol wieloznaczny tylko jako cała pierwsza etykieta), nazwa domeny w SAN (tylko ostrzeżenie:
  *nazwy domeny nie ma w SAN (ldaps://contoso.test nie zadziała)*), EKU uwierzytelniania serwera (albo brak EKU),
  ważność (próg dla certyfikatów, nie urzędów), łańcuch do urzędu głównego opublikowanego w AD i wystawca w NTAuth.
  Łańcuch jest budowany tylko z certyfikatów odczytanych z AD – bez pobierania i bez magazynu certyfikatów Windows, więc
  automatyczna aktualizacja certyfikatów głównych Windows też niczego nie pobiera.
- **Certyfikat KDC** to wskaźnik z certyfikatów opublikowanych w `userCertificate` obiektu kontrolera domeny (nie z
  certyfikatu LDAPS i nie z magazynu samego KDC – ten odczyta etap P4b): *Gotowy (z certyfikatów opublikowanych w AD)*,
  *Brak EKU uwierzytelniania KDC* (np. certyfikat z szablonu *Kontroler domeny* w wersji 1: PKINIT działa, ale nie przy
  ścisłej weryfikacji KDC), *Wystawca spoza magazynu NTAuth*, *Wygasły*, *Nieznany – brak certyfikatu opublikowanego w
  AD*.

## 4. Szablony certyfikatów

Lista wszystkich obiektów `CN=Certificate Templates` z kolumnami:

| Kolumna | Skąd |
|---|---|
| *Nazwa wyświetlana*, *Nazwa szablonu (cn)* | `displayName`, `cn` |
| *Schemat*, *Wersja* | `msPKI-Template-Schema-Version` (1–4; brak = 1), `revision` i `msPKI-Template-Minor-Revision` |
| *Przeznaczenie* | zasady aplikacji szablonów w wersji 2 i nowszych (według nich urząd wystawia certyfikat), inaczej `pKIExtendedKeyUsage`; brak = *Dowolny cel (brak EKU)* |
| *Okres ważności*, *Okres odnawiania* | `pKIExpirationPeriod`, `pKIOverlapPeriod` – w największej jednostce, która dzieli okres bez reszty: lata (365 dni), miesiące (30 dni), tygodnie, dni, godziny – jak w `certtmpl.msc` |
| *Minimalny rozmiar klucza, dostawca* | `msPKI-Minimal-Key-Size`, `pKIDefaultCSPs` (w kolejności pierwszeństwa) |
| *Nazwa podmiotu* | *Dostarcz w żądaniu* albo *Kompiluj na podstawie informacji usługi Active Directory* |
| *Zatwierdzenie menedżera certyfikatów*, *Podpisy autoryzowane* | flaga `CT_FLAG_PEND_ALL_REQUESTS`, `msPKI-RA-Signature` (brak = 0) |
| *Publikuj w AD*, *Zastępowane szablony*, *Zasady wystawiania* | `CT_FLAG_PUBLISH_TO_DS`, `msPKI-Supersede-Templates`, `msPKI-Certificate-Policy` |
| *Wystawiany przez* | urzędy przedsiębiorstwa, które mają szablon w `certificateTemplates`; inaczej *niewystawiany przez żaden urząd* |
| *Kto może się zarejestrować* | podsumowanie z 4.2 |

Wiersz stanu podaje podsumowanie *Szablony: 26, niewystawiane przez żaden urząd: 2 · policzone konta: 1 234* i
zaznaczony szablon. Nad listą: wyszukiwanie (Ctrl+F; nazwa, OID, przeznaczenie, urząd, podmiot zabezpieczeń) i pole
*Tylko szablony niewystawiane przez żaden urząd*. Panel szczegółów
zaznaczonego szablonu ma części *Ogólne* (OID szablonu, zasady aplikacji, rozszerzone użycie klucza
(`pKIExtendedKeyUsage`), zasady wymagane w podpisie autoryzowanym, dostawcy usług kryptograficznych), *Flagi*, *Kto może
się zarejestrować* i *Kto może zmienić szablon*. *Kopiuj szczegóły* kopiuje opis szablonu do schowka, *Odśwież* (F5)
czyta ponownie. Liczenie kont jest etapem odczytu (*liczenie kont: 500*) i można je zatrzymać; gdy się nie powiedzie,
wiersz stanu mówi, że lista pokazuje, kto może się zarejestrować, ale nie liczbę kont, i oferuje *Ponów*. Lista bez
wierszy mówi dlaczego: *Żaden szablon nie pasuje do filtrów.* z działaniem *Wyczyść filtry* (wyszukiwanie i pole
*Tylko szablony niewystawiane przez żaden urząd*), a w lesie bez szablonów *Nie znaleziono żadnych szablonów
certyfikatów.* z działaniem *Odśwież*.

### 4.1 Flagi

Cztery grupy: *Nazwa podmiotu (msPKI-Certificate-Name-Flag)*, *Rejestracja (msPKI-Enrollment-Flag)*, *Klucz prywatny
(msPKI-Private-Key-Flag)* i *Ogólne (flags)*. Każdy ustawiony bit to zdanie w języku interfejsu, np. *Wnioskujący podaje
nazwę podmiotu w żądaniu* albo *Rozszerzenie zabezpieczeń z identyfikatorem SID (szOID_NTDS_CA_SECURITY_EXT) nie jest
dodawane*; nazwa techniczna bitu (`CT_FLAG_ENROLLEE_SUPPLIES_SUBJECT`, `CT_FLAG_NO_SECURITY_EXTENSION` …) jest w
podpowiedzi. Bity ogólne, które protokoły ignorują, mają dopisek *(przestarzała, ignorowana)*. Bity, których nie opisuje
specyfikacja MS-CRTD, są pokazane jako *Nieznane bity: 0x…* (dotyczy to też `0x80` i `0x200` flag rejestracji, które
podaje Certipy). Pola klucza prywatnego *Minimalna wersja urzędu* i *Minimalna wersja klienta* są liczbami, nie flagami.

### 4.2 Kto może się zarejestrować i kto może zmienić szablon

Prawa są odczytane z listy DACL szablonu **tak, jak ocenia je Windows** (AccessCheck): o każdym prawie decyduje pierwszy
wpis ACE w kolejności listy, który dotyczy danego konta i obejmuje to prawo – także wpis odmowy; wpisy tylko do
dziedziczenia i wpisy dla innych klas obiektów są pomijane, prawa ogólne (GENERIC_*) rozwijane.

- **Kto może się zarejestrować:** *Rejestruj* i *Autorejestracja* (także przez *Pełną kontrolę*; *Autorejestracja* sama
  nie wystarcza do rejestracji – potrzebne jest też *Rejestruj*).
- **Kto może zmienić szablon:** *Pełna kontrola*, *Modyfikowanie uprawnień*, *Modyfikowanie właściciela*, *Zapis
  wszystkich właściwości*, *Zapis właściwości istotnej dla bezpieczeństwa* (dla każdego z dziewięciu atrybutów
  `msPKI-Certificate-Name-Flag`, `msPKI-Enrollment-Flag`, `pKIExtendedKeyUsage`, `msPKI-Certificate-Application-Policy`,
  `msPKI-RA-Signature`, `msPKI-RA-Application-Policies`, `msPKI-RA-Policies`, `msPKI-Certificate-Policy`,
  `msPKI-Template-Schema-Version` osobno), *Zapis innej właściwości* i *Właściciel*. Prawa, których nikt nie ma, są
  pomijane.

Najpierw – od razu – widać podmioty zabezpieczeń z listy ACL (nazwy z AD). Potem w tle **jeden przebieg po kontach
domeny** (*Liczenie kont…*) rozwija członkostwo w grupach, także zagnieżdżone i podstawowe: przy każdym prawie i
podmiocie pojawia się liczba kont (*kont: 412 (+ wyłączonych: 9)*), pierwsze 20 kont i wiersz *Razem*. Przebieg jest
jeden na okno – korzystają z niego też przegląd bezpieczeństwa i raport gotowości – i kończy się razem z zamknięciem
okna albo zmianą kontrolera. Gdy liczenie się nie uda, zostaje widok podmiotów z przyczyną.

Każdy podmiot ma **klasę**, od której zależy ocena w przeglądzie bezpieczeństwa:

| Klasa | Kto |
|---|---|
| *Tier 0 / infrastruktura* | grupy Tier 0 katalogu programu i każde konto lub grupa, które do nich należą (także zagnieżdżone); SYSTEM, KONTROLERY DOMENY PRZEDSIĘBIORSTWA, SELF, TWÓRCA-WŁAŚCICIEL, Administratorzy; w każdej domenie lasu (po RID): konto Administrator (500), Domain Admins (512), Domain Controllers (516), Cert Publishers (517), Schema Admins (518), Enterprise Admins (519), Read-only Domain Controllers (521), Enterprise Read-only Domain Controllers (498), Key Admins (526), Enterprise Key Admins (527); konto komputera urzędu |
| *Szeroka grupa* | Wszyscy, Użytkownicy uwierzytelnieni, LOGOWANIE ANONIMOWE, Ta organizacja, INTERAKTYWNA, SIEĆ, wbudowane grupy Użytkownicy i Goście oraz Domain Users (513), Domain Guests (514) i Domain Computers (515) każdej domeny lasu |
| *Konto lub grupa spoza Tier 0* | każdy inny podmiot |

Nazwa konta albo grupy z przyciskiem *Otwórz* otwiera jej kartę właściwości (wszyscy członkowie grupy są na jej karcie
*Członkowie*). Przy szerokiej grupie widać tylko liczbę (*Szeroka grupa: należy do niej praktycznie każde konto.*).
Podmiot z innej domeny lasu ma *liczba nieznana (inna domena)*. Szablon, którego deskryptora nie dało się odczytać, ma
komunikat *Nie można odczytać deskryptora zabezpieczeń szablonu – jego prawa nie zostały ocenione (nigdy nie są
traktowane jako bezpieczne).*

### 4.3 Porównanie i eksport

- **Porównaj…** otwiera w dokumencie panel *Porównanie szablonów*: dwa szablony zaznaczone na liście (Ctrl+kliknięcie)
  albo zaznaczony i drugi wybrany w panelu (*z*). Wiersze, którymi się różnią, są wyróżnione; *Tylko różnice* ukrywa
  pozostałe, *Różnice: N* podaje ich liczbę, *Zamknij porównanie* zamyka panel.
- **Eksportuj do CSV…** i **Eksportuj do HTML…** zapisują pokazane (przefiltrowane) szablony do pliku wskazanego przez
  operatora. CSV ma ochronę przed formułami Excela. Raport HTML jest samodzielną stroną (bez skryptów i zasobów z sieci)
  ze stopką: *Raport zawiera nazwy szablonów, identyfikatory OID, przeznaczenie oraz nazwy i liczby kont z katalogu.
  Przechowuj go z taką samą ostrożnością jak sam katalog.*

## 5. Przegląd bezpieczeństwa AD CS

Dokument **Przegląd bezpieczeństwa AD CS** szuka konfiguracji podatnych na znane ataki na AD CS. Po otwarciu korzysta z
odczytu PKI i liczenia kont okna, czyta uprawnienia obiektów PKI (kontenery, NTAuth, obiekty OID, usługi rejestracji,
obiekty urzędów, obiekty komputerów urzędów i konta Tier 0), rozpoznaje konta i grupy, a potem ocenia reguły – dokument
pokazuje w wierszu stanu, który etap trwa, i pozwala go zatrzymać (*Zatrzymaj*). *Sprawdź ponownie* (F5) czyta wszystko
od nowa, a w trakcie sprawdzania jest przyciskiem *Anuluj* (osobnego przycisku nie ma). Zatrzymanie nie usuwa pokazanych
wierszy; wiersz stanu mówi, że karta pokazuje wyniki wcześniejszego sprawdzenia, dopóki sprawdzenie nie zostanie
powtórzone. Nad listą zawsze jest zakres:

> Odczytuje przez LDAP szablony, obiekty PKI i konta (ESC1–5, 9, 13, 14, 15, 17) i niczego nie zmienia. Zakłada, że
> każdy urząd nadaje Użytkownikom uwierzytelnionym prawo „Rejestruj”; ustawienia samego urzędu (ESC6, 7, 8, 10, 11, 16)
> sprawdzi etap P4b.

Domyślne PKI systemu Windows nie daje żadnej uwagi (*Nie znaleziono podatnej konfiguracji – domyślne PKI systemu Windows
nie daje żadnej uwagi.*). Domyślny, zaktualizowany urząd dodaje rozszerzenie SID do certyfikatów, których podmiot
pochodzi z AD, więc domyślny las nie daje ani ESC9 (flaga szablonu wyczyszczona), ani ESC16 (P4b). W lesie bez AD CS
lista mówi *W tym lesie nie ma AD CS – nie ma czego sprawdzać.*

### 5.1 Poziomy, filtry i szczegóły

- **Poziomy:** *Krytyczna*, *Wysoka*, *Średnia*, *Niska*, *Informacja*; kafelki z liczbami (*Krytyczne: 2*, *Wysokie: 1*
  …) filtrują po poziomie.
- **Filtry:** *Ważność*, *Technika* (numer ESC), *Obszar* (*Szablon certyfikatu*, *Urząd certyfikacji*, *Obiekt PKI*,
  *Konto*), *Szablon* (także szablony powiązane – ustalenie agenta rejestracji widać przy jego szablonach docelowych) i
  wyszukiwanie (*Szukaj w uwagach (tytuł, szablon, konto, ESC)*, bez względu na polskie znaki); *Wyczyść filtry*.
- **Lista** jest pogrupowana według obiektu (*Szablon certyfikatu: Użytkownik-VPN-Podatny*), grupy od najpoważniejszej
  uwagi. Kolumny: *Ważność*, *ESC*, *Obiekt*, *Konta i grupy*, *Uwaga*.
- **Szczegóły** zaznaczonej uwagi: *Warunek*, *Ścieżka ataku*, *Co zrobić*, *Czego dotyczy*, *Konta i grupy* (z klasą,
  prawem i liczbą kont; *inna domena – liczba kont nieznana*), *Zastrzeżenia*, *Powiązane obiekty* i *Identyfikatory*
  (*Certipy: ESC1 · Locksmith: ESC1 · MDI: –*).

### 5.2 Sprawdzenia i kody ustaleń

Reguły rejestracji (ESC1, 2, 3, 9, 13, 15, 17) dotyczą szablonu, na który **może się zarejestrować** podmiot spoza Tier
0 – ma skuteczne prawo *Rejestruj* (także przez *Pełną kontrolę* albo wszystkie prawa rozszerzone; sama
*Autorejestracja* nie wystarcza). Poziom zależy od najgroźniejszej klasy: szeroka grupa daje najwyższy poziom reguły,
inne konto lub grupa – *Średnia*; ESC13 i ESC15 mają poziom z tabeli bez względu na klasę. Podmioty Tier 0 nie dają
uwag. Kolumna „Zatwierdzenie” mówi, co robi zatwierdzenie menedżera certyfikatów albo wymagany podpis autoryzowany:
wyłącza uwagę, obniża ją o poziom (z zastrzeżeniem) albo nie chroni (atakujący zmienia szablon albo konto).

| ESC | Kod ustalenia | Locksmith | Kiedy jest uwaga | Poziom | Zatwierdzenie |
|---|---|---|---|---|---|
| ESC1 | `EnrolleeSuppliesSubjectClientAuth` | ESC1 | podmiot dostarcza wnioskujący (*Dostarcz w żądaniu*), a certyfikat pozwala na uwierzytelnianie klienta (także logowanie kartą, PKINIT, dowolny cel) | szeroka grupa: Krytyczna, inne: Średnia | wyłącza |
| ESC2 | `AnyPurposeOrNoEku` | ESC2 | certyfikat jest do dowolnego celu (*Dowolny cel* albo brak EKU) | Krytyczna / Średnia | wyłącza |
| ESC3 | `EnrollmentAgentTemplate` | ESC3 | szablon wystawia certyfikat agenta żądania certyfikatu (*Certificate Request Agent*); *Powiązane obiekty* obejmują – obok urzędów, które go wystawiają – szablony, które przyjmują podpis agenta | Krytyczna / Średnia | wyłącza |
| ESC3 | `EnrollmentAgentTargetTemplate` | ESC3 | szablon w wersji schematu 2 lub nowszej wymaga podpisu agenta rejestracji i pozwala na uwierzytelnianie klienta | Wysoka przy szablonie agenta dostępnym dla szerokiej grupy, Średnia przy innym, Niska bez szablonu agenta | wyłącza tylko zatwierdzenie menedżera |
| ESC4 | `TemplateWriteable` | ESC4 | podmiot spoza Tier 0 ma *Pełną kontrolę*, *Modyfikowanie uprawnień*, *Modyfikowanie właściciela*, *Zapis wszystkich właściwości* albo *Zapis właściwości istotnej dla bezpieczeństwa*, albo jest właścicielem szablonu; sam *Zapis innej właściwości* – Niska | Krytyczna / Średnia | nie chroni |
| ESC5 | `PkiObjectWriteable` | ESC5 | podmiot spoza Tier 0 może zmienić kontener PKI, magazyn NTAuth, obiekt OID, usługę rejestracji, obiekt urzędu w `CN=AIA` / `CN=CDP` / `CN=Certification Authorities` albo obiekt komputera urzędu (pełna kontrola, uprawnienia, właściciel, zapis atrybutów, tworzenie obiektów, reset hasła, odczyt hasła LAPS, delegowanie ograniczone na podstawie zasobów …) | Krytyczna / Średnia | nie chroni |
| ESC9 | `NoSecurityExtensionClientAuth` | ESC9 | szablon z `CT_FLAG_NO_SECURITY_EXTENSION` (`0x80000`) pozwala na uwierzytelnianie klienta | Wysoka / Średnia | obniża |
| ESC13 | `IssuancePolicyLinkedToGroup` | ESC13 | zasada wystawiania szablonu jest połączona z grupą (`msDS-OIDToGroupLink`), a certyfikat pozwala na uwierzytelnianie klienta | grupa Tier 0: Krytyczna, inna: Wysoka | obniża |
| ESC14 | `WeakExplicitMapping` | – | konto Tier 0 ma słabe jawne mapowanie certyfikatu (Wysoka); słabe mapowania pozostałych kont – jedna uwaga zbiorcza (Niska); podmiot spoza Tier 0 może zapisać `altSecurityIdentities` konta Tier 0 (Krytyczna / Średnia) | do Krytycznej | nie chroni |
| ESC15 | `SchemaV1EnrolleeSuppliesSubject` | ESC15/EKUwu | szablon w wersji schematu 1 z podmiotem dostarczanym przez wnioskującego (CVE-2024-49019) | Średnia | obniża |
| ESC17 | `EnrolleeSuppliesSubjectServerAuth` | ESC17 | podmiot dostarcza wnioskujący, a certyfikat pozwala na uwierzytelnianie serwera (także dowolny cel) | Wysoka / Średnia | wyłącza |

Kod ustalenia jest stały i nietłumaczony – trafia do eksportu CSV (kolumna `Code`) i pozwala porównywać wyniki między
przebiegami. Kolumna *MDI* (identyfikator oceny Microsoft Defender for Identity) zostaje pusta, dopóki nie potwierdzimy
prawdziwego identyfikatora.

### 5.3 Zastrzeżenia

| Zastrzeżenie | Znaczenie |
|---|---|
| *Szablon nie jest wystawiany (do wykorzystania dopiero po opublikowaniu)* | żaden urząd przedsiębiorstwa nie wystawia szablonu – uwaga o poziom niżej (nigdy poniżej poziomu *Informacja*) |
| *Zakłada, że urząd nadaje Użytkownikom uwierzytelnionym prawo „Rejestruj” (zabezpieczenia urzędu – etap P4b)* | przy każdej uwadze rejestracji: P1 nie czyta zabezpieczeń samego urzędu |
| *Zależne od poprawki urzędu z listopada 2024 (sprawdzane w etapie P4b)* | ESC15 – na zaktualizowanym urzędzie atak nie działa |
| *Wymagane zatwierdzenie menedżera certyfikatów lub podpis autoryzowany – poziom niżej* | ESC9, ESC13 i ESC15 przy szablonie z zatwierdzeniem |
| *pKIExtendedKeyUsage i zasady aplikacji różnią się* | reguła jest spełniona tylko na jednym z dwóch zestawów EKU (5.4) |
| *Prawo zapisu nierozpoznanego typu obiektu (liczone jako istotne dla bezpieczeństwa)* | ESC4: wpis ACE z typem obiektu, którego nie zna ani schemat, ani program – liczony ostrożnie jako groźny |
| *Brak szablonu agenta rejestracji dostępnego dla innych* | ESC3: szablon docelowy bez dostępnego szablonu agenta – poziom *Niska* |

Najpierw działa zatwierdzenie, potem szablon niewystawiany.

### 5.4 Różnice względem `certipy find -vulnerable` i Locksmith

Reguły porównano z Certipy (commit 3ae3442) i Locksmith (commit 8b555bd). Przegląd ma znaleźć wszystko, co oba narzędzia
znajdują dla ESC z listy LDAP; różnice są celowe:

- **Oba zestawy EKU.** Certipy i Locksmith czytają tylko `pKIExtendedKeyUsage`, a urząd wystawia szablony w wersji 2 i
  nowszych według zasad aplikacji (`msPKI-Certificate-Application-Policy`). Przegląd sprawdza oba zestawy i zgłasza
  uwagę, gdy reguła jest spełniona na którymkolwiek; gdy wynik zależy od zestawu, dodaje zastrzeżenie
  *pKIExtendedKeyUsage i zasady aplikacji różnią się*.
- **Zatwierdzenie przy ESC9, ESC13 i ESC15.** Certipy pomija te uwagi, gdy szablon wymaga zatwierdzenia menedżera
  certyfikatów albo podpisu autoryzowanego; Locksmith zgłasza je zawsze. Przegląd zgłasza je o poziom niżej z
  zastrzeżeniem. Przy ESC1, ESC2, ESC3 i ESC17 zatwierdzenie wyłącza uwagę – jak w obu narzędziach.
- **ESC4 stopniowane.** Certipy zgłasza tylko zapis wszystkich właściwości, Locksmith – każde prawo zapisu poza
  *Rejestruj* i *Autorejestracja*. Przegląd zgłasza oba przypadki: zapis wszystkich właściwości, właściwości istotnej
  dla bezpieczeństwa albo nierozpoznanego typu obiektu na pełnym poziomie, zapis innej właściwości jako *Niska*.
- **ESC15** według warunku Certipy (wersja schematu 1 i podmiot z żądania). Locksmith zgłasza każdy szablon w wersji 1,
  na który ktoś spoza Tier 0 może się zarejestrować – na urzędzie bez poprawki wnioskujący o dowolny taki szablon może
  też dopisać zasadę aplikacji *Certificate Request Agent* (EKUwu → ESC3). Przegląd zostaje przy warunku Certipy, żeby
  domyślny szablon *Użytkownik* nie dawał uwagi.
- **ESC17** według definicji Certipy: uwierzytelnianie serwera albo dowolny cel. Locksmith sprawdza tylko OID
  uwierzytelniania serwera (`1.3.6.1.5.5.7.3.1`).
- **ESC1 i ESC2 razem.** Szablon z podmiotem z żądania i dowolnym celem (albo bez EKU) daje obie uwagi (oraz ESC3 i
  ESC17) – jak w Certipy; lista grupuje je pod jednym szablonem.
- **Cele ESC3.** Szablon w wersji schematu 1 z uwierzytelnianiem klienta (np. domyślny *Użytkownik*) jest tylko
  powiązanym celem uwagi o szablonie agenta („ESC3 Target Template” w Certipy), nigdy osobną uwagą.
- **Bezpieczne podmioty** to zbiór `SafeUsers` z Locksmith uzupełniony o katalog grup Tier 0 programu i konta, które do
  nich należą – dlatego domyślne PKI Windows nie daje uwag.
- **Zabezpieczenia urzędu.** P1 nie czyta prawa *Rejestruj* na samym urzędzie (P4b) i zakłada domyślne *Użytkownicy
  uwierzytelnieni*; mówi to zastrzeżenie przy każdej uwadze rejestracji.
- **Szablony niewystawiane** są zgłaszane o poziom niżej z zastrzeżeniem – stają się groźne dopiero po opublikowaniu.
- **Sama flaga `CT_FLAG_ENROLLEE_SUPPLIES_SUBJECT_ALT_NAME` (`0x10000`)** nie daje ESC1 – jak w Certipy i Locksmith.
- **ESC6, ESC7, ESC8, ESC10, ESC11 i ESC16** wymagają odczytu konfiguracji urzędu albo kontrolerów domeny – sprawdzi
  je etap P4b; ESC12 jest poza zakresem programu. Tych uwag przegląd P1 nie pokazuje.
- **Podmioty z innej domeny lasu** są pokazywane bez liczby kont (*inna domena – liczba kont nieznana*), a liczba kont w
  komunikacie ma wtedy postać `N+`.

### 5.5 Nawigacja, kopiowanie i eksport

- *Otwórz szablon* przechodzi do dokumentu *Szablony certyfikatów*, *Otwórz urząd* – do przeglądu z zaznaczonym urzędem,
  a *Otwórz konto*, *Otwórz komputer* i *Otwórz obiekt* otwierają kartę właściwości (konta z uwag ESC14, obiekty i
  komputery urzędów z ESC5).
- *Kopiuj* kopiuje zaznaczoną uwagę do schowka.
- *Eksportuj do CSV…* i *Eksportuj do HTML…* zapisują **przefiltrowane** uwagi do pliku wskazanego przez operatora. CSV
  (z ochroną przed formułami) ma kolumny poziomu, ESC, obszaru, obiektu, tytułu, warunku, ścieżki ataku, zaleceń, kont i
  grup, zastrzeżeń, powiązanych obiektów, identyfikatorów Certipy, Locksmith i MDI oraz kodu ustalenia. Raport HTML jest
  samodzielną stroną z linią filtrów i stopką: *Raport zawiera nazwy obiektów Twojego katalogu. Przechowuj i udostępniaj
  go jak każdy inny dokument administracyjny.*
- **Samo sprawdzenie niczego nie zmienia.** Uwagi o szablonach certyfikatów naprawia *Napraw…* (5.6); obiekty PKI, konta
  i ustawienia urzędów certyfikacji zmienia się ręcznie, w konsoli Szablony certyfikatów (`certtmpl.msc`), w
  uprawnieniach obiektu albo na urzędzie.

### 5.6 Naprawianie uwag o szablonach certyfikatów

**Napraw…** (przycisk w szczegółach zaznaczonej uwagi i pierwsze polecenie menu listy) naprawia uwagę o **jednym
szablonie certyfikatu** przez plan zmian. Przy uwagach, których program nie naprawia, przycisk jest wyłączony, a pod
przyciskami jest powód.

1. Okno *Naprawa szablonu* pokazuje uwagę i pasujące do niej naprawy. **Żadna nie jest zaznaczona z góry.** Naprawa
   niedostępna jest wyszarzona i mówi dlaczego (już ustawione, wersja schematu szablonu, prawo tylko z dziedziczenia albo
   z bycia właścicielem, uprawnień nie da się odczytać). Przy odbieraniu praw jest lista kont i grup spoza Tier 0 z
   liczbą włączonych kont: szerokie grupy (*Domain Users*, *Użytkownicy uwierzytelnieni*) są zaznaczone, pozostałe nie.
2. **Przygotuj plan** czyta szablon i jego uprawnienia od nowa z kontrolera domeny i liczy włączone konta, które mogą się
   rejestrować przed zmianą i po niej (postęp i *Zatrzymaj*; liczone są wszystkie konta domeny, więc w dużej domenie
   chwilę to trwa). Nic nie zostaje zapisane. Gdy nie ma czego zmienić, okno mówi dlaczego.
3. **Podgląd planu zmian** pokazuje, co się zmieni – ustawienia i prawa słowami oraz ekwiwalent PowerShell – i
   ostrzeżenia: kto straci prawo rejestrowania i ile włączonych kont będzie mogło się rejestrować, kto nadal może się
   rejestrować (i że wtedy uwaga zostanie, chyba że usuwa ją inna zaznaczona zmiana), kto po odebraniu prawa zmiany
   zachowa prawo rejestrowania, kto nadal może zmieniać szablon, że zatwierdzanie zatrzyma też autorejestrację i że
   urząd zastosuje zmianę dopiero po ponownym wczytaniu szablonów. Wykonanie wymaga wpisania nazwy szablonu (`cn`);
   Enter nie wykonuje.
4. Po wykonaniu przegląd sprawdza od nowa. *Cofnij* w podglądzie przywraca poprzednie wartości i wpisy uprawnień
   (kolejność jawnych wpisów może być inna, dostęp jest ten sam). Cofnięcie może się nie udać, gdy naprawa odebrała
   prawa, z których sam korzystasz.

| Naprawa | Co zapisuje w szablonie |
|---|---|
| *Wymagaj zatwierdzenia menedżera certyfikatów* | flagę `CT_FLAG_PEND_ALL_REQUESTS` (`0x2`) w `msPKI-Enrollment-Flag` |
| *Buduj podmiot na podstawie Active Directory* | czyści `0x1` i `0x10000` w `msPKI-Certificate-Name-Flag`; gdy szablon nie ma żadnego źródła podmiotu, dodaje ścieżkę katalogową i UPN (użytkownicy) albo nazwę DNS (komputery) |
| *Dodawaj ponownie rozszerzenie zabezpieczeń z SID* | czyści `0x80000` w `msPKI-Enrollment-Flag` |
| *Wymagaj podpisu agenta rejestracji* | `msPKI-RA-Signature` = 1 i `msPKI-RA-Application-Policies` = Agent żądania certyfikatu – tylko w szablonie w wersji 2 bez takich zasad |
| *Odbierz prawo rejestrowania* | zaznaczonym kontom i grupom odbiera w liście uprawnień (DACL) *Rejestruj* i *Autorejestracja* |
| *Odbierz prawo zmiany szablonu* | zaznaczonym kontom i grupom odbiera prawa zapisu, usuwania, zmiany uprawnień i właściciela |

Każda zmiana ustawień podnosi też wersję pomocniczą szablonu o 1 (jak `certtmpl.msc`; cofnięcie przywraca numer);
wersji głównej program nie podnosi, więc nikt nie rejestruje się ponownie.

| Uwaga | Naprawy |
|---|---|
| ESC1, ESC17 | zatwierdzenie, podmiot z AD, podpis agenta, odebranie rejestrowania |
| ESC2 | zatwierdzenie, podpis agenta, odebranie rejestrowania |
| ESC3 (oba kody) | zatwierdzenie, odebranie rejestrowania |
| ESC4 | odebranie prawa zmiany |
| ESC9 | rozszerzenie z SID, odebranie rejestrowania, zatwierdzenie (tylko obniża wagę) |
| ESC13 | odebranie rejestrowania, zatwierdzenie (tylko obniża wagę) |
| ESC15 | odebranie rejestrowania; zatwierdzenie i podmiot z AD są pokazane jako niedostępne – uwaga dotyczy szablonów w wersji 1, których ustawień się nie edytuje |

**Czego *Napraw…* nie naprawia** (i dlaczego):

- **ESC5** (kontenery PKI, NTAuth, obiekty OID, usługi rejestrowania, komputery urzędów) i **ESC14** (mapowania i konta) –
  to inne obiekty niż szablony; błędny wpis przy obiekcie PKI może zatrzymać urząd.
- **ESC4 wyłącznie z bycia właścicielem** i **prawa dziedziczone** z kontenera: właściciela ani kontenera program nie
  zmienia.
- **ESC15 u źródła** (poprawka urzędu z listopada 2024) i **łącze zasady wystawiania z grupą (ESC13)** na obiekcie OID.
- **ESC6, 7, 8, 10, 11, 12, 16** – ustawienia urzędu, IIS, kontrolerów domeny i HSM (rejestr), których program nie zmienia.
- Wpisów odmowy, właściciela, wpisów dziedziczonych i dziedziczonych dalej ani praw kont Tier 0 program nie rusza.

## 6. Gotowość na silne mapowanie i NTAuth

Osobny dokument PKI (to nie jest *Sprawdź gotowość środowiska…* z etapu S). Odpowiada na pytanie, **kto nie zaloguje się
certyfikatem** przy pełnym wymuszaniu silnego mapowania certyfikatów (KB5014754) i bez urzędu w NTAuth. Wiersze mają
stan *OK*, *Ostrzeżenie*, *Problem* albo *Nie sprawdzono*, opis i *Co zrobić*; w wierszu stanu są liczniki stanów, a po
nich kiedy i skąd odczytano raport.

| Obszar | Co sprawdza | Stany |
|---|---|---|
| *Jawne mapowania certyfikatów (altSecurityIdentities)* | konta z mapowaniami z przebiegu liczenia kont (konta Tier 0 pierwsze) | słabe mapowanie włączonego konta Tier 0 – *Problem*; innego konta – *Ostrzeżenie*; tylko nieprawidłowe wartości – *Ostrzeżenie*; konta tylko z silnymi mapowaniami – jeden wiersz *OK*; nazwy Kerberos są pomijane |
| *Szablony uwierzytelniania a rozszerzenie SID* | wystawiane szablony z uwierzytelnianiem klienta w zasadach aplikacji albo w `pKIExtendedKeyUsage` | `CT_FLAG_NO_SECURITY_EXTENSION` – *Problem* (ESC9); podmiot dostarcza wnioskujący – *Ostrzeżenie* (urząd nie dodaje SID, logowanie wymaga silnego jawnego mapowania); pozostałe – jeden wiersz *OK* |
| *Urzędy przedsiębiorstwa a magazyn NTAuth* | każdy urząd przedsiębiorstwa | w NTAuth – *OK*; poza NTAuth, a wystawia szablony logowania – *Problem* (z listą szablonów); poza NTAuth bez szablonów logowania – *OK* |
| *Certyfikaty LDAPS kontrolerów domeny* | wynik sprawdzenia z rozdziału 3.7 | zła nazwa, brak uwierzytelniania serwera, nieważny, port 636 zamknięty albo nieudane uzgadnianie – *Problem*; wygasa w progu, brak łańcucha do urzędu w AD, brak nazwy domeny, port 3269 zamknięty, brak odpowiedzi, nierozpoznana nazwa – *Ostrzeżenie*; bez sprawdzenia – *Nie sprawdzono* |
| *Certyfikaty KDC (opublikowane na obiektach kontrolerów domeny)* | certyfikaty z `userCertificate` każdego kontrolera domeny | gotowy – *OK* (wygasa w progu – *Ostrzeżenie*); brak EKU uwierzytelniania KDC – *Ostrzeżenie*; wystawca spoza NTAuth albo wygasły – *Problem*; brak opublikowanego certyfikatu – *Nie sprawdzono*; kontrolery tylko do odczytu są oznaczone |
| *Zdarzenia KDC* | zdarzenia 39, 40, 41, 45 i 21 kontrolerów domeny | zawsze *Nie sprawdzono* – analiza zdarzeń przyjdzie w etapie P5; do tego czasu przefiltruj dziennik *System* każdego kontrolera domeny w czytniku dzienników zdarzeń ([DZIENNIKI-ZDARZEN.md](DZIENNIKI-ZDARZEN.md)) |

- **Sprawdź certyfikaty LDAPS** – raport łączy się z kontrolerami domeny **tylko po naciśnięciu tego przycisku** (to
  samo uzgadnianie TLS co w 3.7). Bez tego pokazuje wynik wcześniejszego sprawdzenia z przeglądu albo *Nie sprawdzono*.
  Sprawdzenie widać w wierszu stanu i można je zatrzymać; zatrzymane nie zmienia wyników.
- *Odczytaj ponownie* (F5) czyta obiekty PKI, kontrolery domeny i konta od nowa.
- Wiersze mają przyciski *Otwórz konto*, *Otwórz szablon* i *Otwórz urząd*. Każdy obszar pokazuje do 100 wierszy (*… i
  jeszcze N*); *Kopiuj* i *Eksportuj do CSV…* obejmują wszystkie.
- Progi i zegar działają w chwili pokazania – zmiana progów w ustawieniach przebudowuje raport bez czytania.

## 7. Karty właściwości kont

Trzy karty tylko do odczytu – nic na nich nie da się zmienić (edycja przyjdzie w dalszej części P3). Karta jest widoczna tylko wtedy,
gdy schemat zna jej atrybut.

| Karta | Użytkownik (i `inetOrgPerson`) | Komputer | Kontakt |
|---|---|---|---|
| *Opublikowane certyfikaty* | po *Organizacja* | po *Stan* | tak |
| *Mapowania nazw* | tak | tak | – |
| *Poświadczenia kluczy* | tak | tak | – |

Karty są w kolejności z tabeli, przed kartą *Członek grupy*.

### 7.1 Opublikowane certyfikaty

Certyfikaty z `userCertificate`, potem z `userSMIMECertificate` (paczki PKCS #7, które zapisuje Outlook, są rozpakowane
do certyfikatów użytkownika). Karta czyta je dopiero po otwarciu; *Odśwież* czyta ponownie. Certyfikaty wszystkich kont
domeny albo jednostki organizacyjnej naraz, ze stanem odwołania, pokazuje strona *W katalogu* okna *Certyfikaty*
(rozdział 13).

- Kolumny: *Wystawiony dla* (nazwa pospolita, bez niej UPN, adres e-mail albo pierwsza nazwa DNS z SAN), *Wystawiony
  przez*, *Przeznaczenie* (nazwy znanych EKU, inaczej OID; brak EKU = *Wszystkie (brak EKU)*), *Ważny do*, *Stan*
  (*Ważny*, *Wygasa (pozostało dni: N)* – według progu dla certyfikatów –, *Wygasł*, *Jeszcze nieważny*), *Szablon*,
  *Odcisk palca* (SHA-1) i *Atrybut*.
- *Szczegóły certyfikatu*: podmiot, wystawca, numer seryjny, ważny od i do, przeznaczenie z OID, szablon, główna nazwa
  użytkownika, adres e-mail i nazwy DNS z SAN, SID z adresu URL w SAN (silne mapowanie) i z rozszerzenia zabezpieczeń,
  klucz publiczny, algorytm podpisu, SHA-1 i SHA-256.
- Nazwę szablonu daje rozszerzenie szablonu w certyfikacie; nazwę wyświetlaną program odczytuje z
  `CN=Certificate Templates` na kontrolerze okna (jedno wyszukiwanie).
- **Kopiuj do pliku…** zapisuje certyfikat (DER, `.cer`) do pliku wskazanego przez operatora; **Kopiuj odcisk palca**.
- Wartość, która nie jest certyfikatem, ma wiersz *Nieczytelna wartość (to nie jest certyfikat)*.

### 7.2 Mapowania nazw

Jawne mapowania certyfikatów z `altSecurityIdentities` z oceną siły według KB5014754:

| Forma | Rodzaj | Siła |
|---|---|---|
| `X509:<I>…<SR>…` | *Wystawca i numer seryjny* (numer seryjny w odwróconej kolejności bajtów) | *Silne* |
| `X509:<SKI>…` | *Identyfikator klucza podmiotu* | *Silne* |
| `X509:<SHA1-PUKEY>…` | *Skrót SHA1 klucza publicznego* | *Silne* |
| `X509:<I>…<S>…` | *Wystawca i podmiot* | *Słabe* |
| `X509:<S>…` | *Sam podmiot* | *Słabe* |
| `X509:<RFC822>…` | *Adres e-mail (RFC822)* | *Słabe* |
| inne (np. `<SR>` bez `<I>`) | *Nieprawidłowe mapowanie* | *Nieprawidłowe* |

Lista *Certyfikaty X.509* ma kolumny *Mapowanie*, *Siła (KB5014754)*, *Wystawca* i *Podmiot lub identyfikator* (przy
formie z numerem seryjnym: *Numer seryjny …* w kolejności bajtów certyfikatu); osobna lista *Nazwy Kerberos* pokazuje
wartości `Kerberos:`. Nad listami ostrzeżenia: *Słabe mapowania: N. Przy pełnym wymuszaniu silnego powiązania
certyfikatów (KB5014754) kontroler domeny je odrzuca…* i *Nieprawidłowe wartości: N (KDC je pomija).* *Kopiuj* kopiuje
zaznaczoną wartość w zapisanej postaci. Karta ADUC *Mapowania nazw* tworzy tylko formy słabe.

### 7.3 Poświadczenia kluczy

Metadane kluczy z `msDS-KeyCredentialLink` (Windows Hello dla firm, klucze FIDO, klucze urządzeń): *Identyfikator
klucza* (Base64), *Identyfikator urządzenia*, *Źródło* (*Active Directory*, *Microsoft Entra ID*), *Zastosowanie* (np.
*Windows Hello dla firm (NGC)*, *Klucz zabezpieczeń FIDO*), *Utworzono*, *Ostatnie logowanie (przybliżone)* i *Uwagi*
(*Nieczytelny wpis*, *Skrót klucza się nie zgadza (wpis został zmieniony)*). Samego klucza karta nigdy nie pokazuje.
Ostrzeżenie: *Wpis, którego nikt nie rejestrował, może oznaczać atak Shadow Credentials: ten, kto go zapisał, może
zalogować się jako to konto.* Przyciski *Kopiuj identyfikator klucza* i *Kopiuj identyfikator urządzenia*. Historia
kluczy z usługi Sternik Watchdog przyjdzie w etapie P5.

## 8. Materiał klucza: Edytor atrybutów i listy

Te atrybuty **nigdy** nie są pokazywane, kopiowane, edytowane ani eksportowane: `userPKCS12`, `msPKIAccountCredentials`,
`msPKIDPAPIMasterKeys`, `msFVE-KeyPackage`, `msDS-ManagedPassword`, `supplementalCredentials`,
`msLAPS-EncryptedPassword`, `msLAPS-EncryptedPasswordHistory`, `msLAPS-EncryptedDSRMPassword`,
`msLAPS-EncryptedDSRMPasswordHistory` oraz każdy inny atrybut tajny (znany z nazwy albo poufny w schemacie), któremu
schemat nadaje składnię binarną.

- **Edytor atrybutów:** wartość to `••••••••` (albo *<nie ustawiono>*), wiersz jest tylko do odczytu z kłódką i powodem
  *Wartość poufna (materiał klucza): nie jest wyświetlana, kopiowana ani edytowana*; przyciski *Edytuj* i *Kopiuj* są
  nieaktywne, edytor wartości się nie otwiera i żadnej zmiany tego atrybutu nie da się przygotować.
- **Listy:** okno wyboru kolumn tych atrybutów nie proponuje, a kolumna z zapisanego widoku pokazuje maskę i tylko maskę
  zapisuje eksport CSV; Ctrl+C pomija taką kolumnę, jak każdą kolumnę z sekretem. W komórce listy maskę wyznaczają nazwy
  z listy powyżej (atrybutów binarnych okno wyboru kolumn i tak nie proponuje).
- **Sekrety czytelne dla operatora** – hasło LAPS w postaci jawnej, hasło odzyskiwania funkcji BitLocker i atrybuty
  poufne z tekstem – działają jak dotąd: są maskowane, odsłaniane świadomie i kopiowane bezpiecznym schowkiem. Czy
  maskować je tak samo jak klucze, jest pytaniem do zespołu.
- `userPKCS12` jest też atrybutem tajnym dla usługi Sternik Watchdog: konfiguracji, która chciałaby go obserwować,
  usługa nie przyjmie.

## 9. Ustawienia

*Narzędzia → Ustawienia → Zasady grupy i certyfikaty*, sekcja **Certyfikaty** ([USTAWIENIA.md, rozdział
9](USTAWIENIA.md#9-zasady-grupy-i-certyfikaty)):

- **Próg ostrzeżenia o wygasaniu certyfikatów (dni)** – domyślnie 30: certyfikaty LDAPS i KDC kontrolerów domeny,
  agentów odzyskiwania kluczy, opublikowane na kontach, a w oknie *Certyfikaty* także stany *wygasa* na stronach *W
  katalogu*, *W folderze*, *W bazie urzędu* i *Kontrole*.
- **Próg ostrzeżenia o wygasaniu certyfikatów urzędów (dni)** – domyślnie 180 (odnowienie urzędu trzeba zaplanować).
- **Usługi kluczy publicznych w drzewie** – domyślnie włączone; to samo co *Widok → Usługi kluczy publicznych w
  drzewie*.

Obie wartości: 1–3650 dni. Lista CRL ma stałą regułę: *wygasa*, gdy zostało mniej niż 20 % jej ważności, co najmniej
jeden dzień. Progi działają w chwili pokazania: zmiana od razu przelicza stany w otwartych dokumentach, bez czytania
katalogu.

Cztery ustawienia wystawiania (P2a + P4a) – to domyślne wartości kreatora, które każdy przebieg może zmienić:

| Ustawienie | Domyślnie | Co robi |
|---|---|---|
| **Folder główny plików kluczy** | brak – kreator pyta przy pierwszym przebiegu | folder, w którym są podfoldery osób (rozdział 18.1); ścieżka lokalna albo udział sieciowy; także folder strony *W folderze* |
| **Szablon certyfikatów do podpisu** | brak | nazwa (`cn`) szablonu użytego ostatnio – kreator proponuje go następnym razem |
| **Certyfikat agenta rejestracji** | brak | odcisk palca certyfikatu agenta wybranego ostatnio (rozdział 17.3) |
| **Długość generowanego hasła** | 12 | 12–64 znaki (rozdział 19) |

Folder główny i certyfikat agenta zależą od komputera i operatora, więc eksport ustawień ich nie zawiera. Szyfrowanie
pliku `.pfx` (AES-256 albo 3DES) nie jest ustawieniem – wybiera się je przy każdym przebiegu. Ustawienia nie zawierają
danych osób ani certyfikatów – tylko progi, przełącznik węzła, ścieżkę folderu, nazwę szablonu, odcisk palca
certyfikatu agenta i długość hasła.

## 10. Prywatność i sieć

| Połączenie | Dokąd | Kiedy | Co jest przesyłane |
|---|---|---|---|
| LDAP (Kerberos, podpisywanie i szyfrowanie) | kontroler domeny okna | otwarcie strony PKI, F5, otwarcie karty właściwości, *W katalogu*, osoby kreatora, sprawdzenie właścicieli folderów, *Napraw…* | zapytania o obiekty PKI, szablony, konta, grupy, kontrolery domeny i obiekty `crossRef`; po potwierdzeniu planu naprawy – zapis flag, wersji pomocniczej i uprawnień jednego szablonu |
| LDAP do wykazu globalnego (port 3268, przy LDAPS 3269) | ten sam kontroler domeny, gdy jest wykazem globalnym | kreator: osoby dodane adresem e-mail | zapytanie o konto po `mail`, `userPrincipalName` i `proxyAddresses` w całym lesie – tylko odczyt |
| Uzgadnianie TLS, port 636 i 3269 | każdy kontroler domeny domeny okna | karta *Certyfikaty LDAPS* (3.7): pierwsze otwarcie, przycisk, F5 (na dowolnej stronie P1) i zmiana kontrolera, gdy karta była otwarta; raport gotowości – tylko przycisk | tylko rekordy uzgadniania TLS: bez powiązania LDAP, bez certyfikatu klienta, bez danych aplikacji |
| HTTP i HTTPS | adresy AIA, CDP i OCSP z certyfikatów w AD | tylko po *Sprawdź adresy HTTP* (3.6) | żądanie GET bez poświadczeń i ciasteczek (proxy dostaje poświadczenia Windows) |
| DCOM/RPC (port 135 i dynamiczne porty RPC), z szyfrowaniem pakietów | serwer urzędu certyfikacji, który wybierzesz | *Start* i *W bazie urzędu* (role, widoki), kreator (ograniczenia agentów, role, wysłanie żądań), *Odbierz*, akcje na urzędzie | żądania certyfikatów (PKCS#10 w CMS podpisanym certyfikatem agenta), zapytania do bazy urzędu z filtrami, akcje urzędnika i administratora (rozdział 15) |
| SMB | serwer plików folderu głównego, gdy jest udziałem sieciowym | *W folderze*, zapis plików kluczy | lista plików i zaszyfrowane pliki kluczy – ścieżka, którą wskazałeś, nigdy adres wzięty z AD |
| Zdalne akcje (WinRM) | serwer urzędu | tylko po *Zdalne akcje…* (K1) | jak w [KOMPUTERY.md, rozdział 4](KOMPUTERY.md#4-zdalne-akcje-winrm-kerberos) |

Żadne z tych połączeń nie pobiera niczego samo: budowanie łańcuchów (przegląd, sonda TLS, HTTPS, certyfikat agenta,
lista CRL) korzysta tylko z certyfikatów urzędów odczytanych z AD i nie sięga do adresów AIA ani do magazynu
certyfikatów Windows. Program nie korzysta z zasad rejestracji CertEnroll (ich odczyt LDAP szedłby poza sesją okna) ani
ze strony `/certsrv` i nie czyta konfiguracji ani rejestru urzędu (P4b).

**Dane:**

- Odczyt PKI, liczenie kont (liczby, pierwsze 20 nazw, konta z mapowaniami), ustalenia, wyniki sondy TLS i wyniki HTTP
  są **tylko w pamięci okna połączenia** – wspólne dla jego stron PKI, usuwane przy zmianie kontrolera domeny,
  rozłączeniu i zamknięciu okna; F5 czyta je od nowa. Karty właściwości trzymają swoje wartości tylko, dopóki okno
  właściwości jest otwarte.
- Tak samo **tylko w pamięci** są wiersze bazy urzędu, indeks list CRL, wyniki *W katalogu* i *W folderze*, wyniki
  wystawiania, hasła, klucze żądań oczekujących i treść kodu QR oraz wybory, liczby kont i plan okna *Naprawa
  szablonu*.
- Na dysk trafiają wyłącznie **pliki, o które poprosi operator**:
  - pliki kluczy: `.pfx` osób w folderze głównym, który wybrał, z nazwami folderów i plików z konta, oraz
    starsze pliki przemianowane na `*.bak_<czas>.*` (rozdział 18);
  - eksporty do wskazanego pliku: CSV i HTML szablonów oraz przeglądu bezpieczeństwa, CSV raportu gotowości, `.cer` z
    karty *Opublikowane certyfikaty*, raport przebiegu wystawiania (*Zapisz raport…*: osoba, numer żądania, numer
    seryjny, ważność, nazwy plików, wynik – **nigdy hasło**), CSV dziennika sesji. Raporty HTML mają stopkę o danych z
    katalogu;
  - z jednego certyfikatu (rozdział 25): plik `.pfx` serwera (i starszy plik przemianowany na `*.bak_<czas>.*`) oraz
    plik z certyfikatem z *Zapisz certyfikat…*.
- Program **nie zapisuje** znacznika właściciela folderu (stary `_owner.txt` tylko czyta), dziennika wystawień, spisu
  certyfikatów, kodu QR, haseł ani pliku z wynikami. Historię wystawień czyta na żywo z bazy urzędu.
- **Dziennik sesji** (audyt) ma jeden wpis na krok: urząd (ciąg konfiguracji `<host>\<nazwa>`), DN osoby, akcję, szablon
  i to, co się zmieniło (numer żądania, numer seryjny, stan, powód odwołania) – nigdy klucz ani hasło.
- W ustawieniach są tylko progi, przełącznik węzła i cztery ustawienia wystawiania (rozdział 9). Do dziennika
  diagnostycznego strony zapisują tylko kopię komunikatów swojego wiersza stanu – klucz komunikatu, liczby, czasy i kod
  wyniku, bez nazw urzędów, szablonów, osób, ścieżek i certyfikatów – a typy PKI wypisują (`ToString()`) tylko rodzaje i
  liczby – nigdy podmiotu, odcisku palca, DN, adresu URL, numeru seryjnego, hasła ani klucza.
- Nic z tego nie trafia do usługi Sternik Watchdog.

## 11. Ograniczenia i pilotaż

Ograniczenia etapu P1:

- **Bez odczytu konfiguracji urzędu.** Prawo *Rejestruj* na samym urzędzie jest zakładane (*Użytkownicy
  uwierzytelnieni*), stan poprawki z listopada 2024 (ESC15) i konfiguracja urzędu (ESC6, ESC7, ESC8, ESC11, ESC16) są
  nieznane – P4b. ESC12 poza zakresem.
- **Bez odczytu kontrolerów domeny.** Wymuszanie silnego mapowania na DC (`StrongCertificateBindingEnforcement`,
  `CertificateMappingMethods` Schannel, ESC10) i magazyn certyfikatów KDC – P4b/K1; wskaźnik KDC opiera się tylko na
  certyfikatach opublikowanych w AD. Analiza zdarzeń KDC 39, 40, 41, 45 i 21 – P5.
- **OCSP** – tylko osiągalność, bez zapytania OCSP; z paczki PKCS #7 pod adresem AIA liczy się pierwszy certyfikat
  urzędu. Wiersz zdrowia urzędu dotyczy najnowszego certyfikatu z `cACertificate`.
- **Okno domeny podrzędnej:** komputery urzędów z domeny głównej lasu nie są rozpoznawane (*Serwer urzędu certyfikacji
  należy do innej domeny…*), więc ich uprawnienia na obiektach urzędu liczą się jako konto spoza Tier 0; podmioty z
  innych domen lasu nie mają liczby kont; sonda TLS sprawdza tylko kontrolery domeny okna.
- **Naprawiane są tylko szablony certyfikatów** (5.6): bez edycji szablonów, uprawnień, NTAuth, mapowań i kluczy
  (dalsze części P3). Plan naprawy nie ostrzega, gdy odbiera prawa, z których korzysta sam operator. Historia kluczy z
  Watchdoga na karcie *Poświadczenia kluczy* – P5.
- Bity `0x80` i `0x200` flag rejestracji są pokazywane jako nieznane (nie ma ich w MS-CRTD), a sama flaga
  `CT_FLAG_ENROLLEE_SUPPLIES_SUBJECT_ALT_NAME` nie daje ESC1 – do ponownej oceny w P3/P4b.
- *Otwórz* przy grupie otwiera jej kartę właściwości, a nie od razu kartę *Członkowie*. Raport gotowości nie ma eksportu
  HTML i pokazuje do 100 wierszy na obszar.

Ograniczenia etapu P2a + P4a:

- **Urząd tylko z kontem Windows.** W tej wersji program łączy się z urzędem przez składniki Windows `certcli` i
  `certadm` z kontem Windows, którym jesteś zalogowany (jak skrypty). W oknie połączonym innym kontem strony urzędu i
  kreator mówią, którego konta Windows użyłyby, i nie wysyłają niczego; w oknie z logowaniem prostym (DN) nie ma konta
  Windows. Połączenie z poświadczeniami okna przyjdzie, gdy potwierdzi je laboratorium (rozdział 15).
- **Stałe limity klienta urzędu:** 2 minuty na każde wywołanie (także na połączenie), 5 sekund na zamknięcie sesji
  urzędu, ponawianie co 150 ms przez najwyżej 30 s, gdy urząd jest zajęty (rozdział 15).
- **Komputer bez narzędzi urzędu (`certadm`)** wystawia certyfikaty, ale nie czyta ról, widoków bazy ani ograniczeń
  agentów rejestracji i nie wykonuje akcji urzędnika (rozdział 15).
- **Tylko klucze RSA.** Szablon, który wymaga innego algorytmu (np. ECDSA w szablonie w wersji 4), jest *nieobsługiwany
  w tej wersji*.
- **Bez plików `.sig`.** Ta wersja wystawia tylko pliki `.pfx`; plik `.sig` dla programu do podpisu przyjdzie później
  (rozdział 21). Ponowne wystawienie osobie, która ma w folderze stary plik `.sig`, nie zmienia go i nie odwołuje jego
  certyfikatu (rozdział 20.1).
- **Folder z samym `.pfx` nie mówi, czyj jest** (np. po wystawieniu przez program): przy ponownym wystawieniu trzeba go
  zaznaczyć ręcznie, a poprzedniego certyfikatu program nie odwoła sam – nie odczyta go z pliku bez hasła (rozdziały
  18.2 i 20.1).
- **Klucze żądań oczekujących są tylko w pamięci okna połączenia.** Rozłączenie, zamknięcie okna połączenia albo
  połączenie innym kontem je usuwa; certyfikat wystawiony później dla takiego żądania jest bezużyteczny – odrzuć żądanie
  albo odwołaj certyfikat (rozdział 20.2).
- **Grupa:** członkowie z innych domen lasu nie są dodawani. **Ograniczenia agentów rejestracji** dotyczą szablonów i
  grup (nie jednostek organizacyjnych); ich ocena w podglądzie jest podpowiedzią – ostatnie słowo ma urząd.
- **Konta Tier 0** (chronione przez AdminSDHolder) nie dostają certyfikatu opublikowanego w AD (KB 281271).
- **W katalogu:** wyszukiwanie kont z certyfikatami nie korzysta z indeksu, więc w dużej domenie może trwać długo
  (*Zatrzymaj* działa); stare wartości `userCertificate` z zastąpionych szablonów (KB 2884551) są pokazywane takie,
  jakie są. Odwołanie program zna tylko z list CRL opublikowanych w AD i z bazy urzędu.
- Okno, kreator i zrzuty ekranu sprawdza tylko CI na Windows.

**Do potwierdzenia w pilotażu na Windows Server AD z AD CS** – fałszywy katalog testów (urzędy, szablony z polskimi
nazwami, celowo podatny szablon dla każdej reguły ESC i bezpieczny odpowiednik, fałszywy urząd) i laboratorium Samba
(bez AD CS: tylko puste kontenery PKI i sonda LDAPS kontrolera `localhost`) tego nie rozstrzygną; scenariusze i wyniki:
[PILOTAZ.md, rozdział 3.5](PILOTAZ.md#35-usługi-certyfikatów-p1-p2a--p4a), laboratorium etapu P2a + P4a: rozdział 24.

- stan zdrowia zgodny z `pkiview.msc` w domenie z co najmniej dwoma urzędami (urząd główny i wystawiający, listy
  podstawowe i różnicowe, lokalizacje `ldap:///` i `http://`);
- właściwości i uprawnienia każdego szablonu zgodne z `certtmpl.msc` (zdania flag, okresy, *Rejestruj* i
  *Autorejestracja* z odmowami i grupami zagnieżdżonymi), także na prawdziwych wartościach AD (ujemne maski `msPKI-*`,
  `msPKI-RA-Application-Policies` szablonów w wersji 4, `CN=OID` jako obiekt `msPKI-Enterprise-Oid`, wartości-zaślepki
  `0x00`, `crossCertificatePair`, nazwy urzędów zmienione przez `certutil`);
- na celowo podatnych szablonach przegląd znajduje wszystko, co `certipy find -vulnerable` i Locksmith (różnice jak w
  5.4), a domyślne PKI Windows – także z okna domeny podrzędnej – nie daje uwag ani delegowań w zakładce *Uprawnienia*;
- sonda TLS na kontrolerach Windows: prośba o certyfikat klienta w uzgadnianiu SChannel, kontroler bez certyfikatu LDAPS
  (*DC bez certyfikatu LDAPS*), port 3269 wykazu globalnego, RODC, łańcuch do urzędu z AD bez dostępu do internetu;
- wskaźnik KDC wobec certyfikatu, którego naprawdę używa KDC (szablony *Uwierzytelnianie Kerberos*, *Uwierzytelnianie
  kontrolera domeny*, *Kontroler domeny* w wersji 1);
- sprawdzenie adresów HTTP przez serwer proxy i z prawdziwymi adresami AIA, CDP i OCSP;
- karty kont wobec ADUC i `Get-ADUser`: certyfikaty S/MIME zapisane przez Outlooka, mapowania z karty ADUC (słabe),
  klucze Windows Hello dla firm i Entra ID (identyfikatory i daty);
- maskowanie `userPKCS12`, `msPKIAccountCredentials` i `msPKIDPAPIMasterKeys` w Edytorze atrybutów i w kolumnie
  zapisanego widoku na schemacie Windows Server;
- czas liczenia kont w dużej domenie (testy: 100 000 wygenerowanych kont w około sekundę);
- wystawianie dla wielu osób, pliki `.pfx`, baza urzędu i akcje na urzędzie – punkty z rozdziału 24.

## 12. Strona Start

Pierwsza strona okna zbiera to, co wymaga uwagi:

- **Urzędy przedsiębiorstwa** lasu – każdy ze swoim stanem zdrowia z przeglądu (rozdział 3.5) i Twoimi rolami na nim
  (rozdział 15). Gdy wywołania urzędu nie mogą działać w tym oknie (np. okno jest połączone innym kontem niż konto
  Windows), strona mówi dlaczego i którego konta Windows by użyły.
- **Żądania oczekujące** na zatwierdzenie – liczba i najstarsze.
- **Certyfikaty, które wygasają w progu** (rozdział 9) – na kontach w AD, w folderze głównym i w bazie urzędu.
- **Podsumowanie kontroli** (rozdział 22) i **ważność Twojego certyfikatu agenta rejestracji** (rozdział 17.3).
- Przyciski **Wystaw certyfikaty dla wielu osób…** i **Wystaw certyfikat z żądania lub dla serwera…** (rozdział 25).

## 13. W katalogu

Strona pokazuje certyfikaty **opublikowane na kontach**: w `userCertificate` i w `userSMIMECertificate` (paczki PKCS #7,
które zapisuje Outlook, są rozpakowane do certyfikatów użytkownika). Zakres to domena okna albo jednostka organizacyjna.
Konta są czytane stronicowanym wyszukiwaniem z kontrolera domeny okna, a wiersze pojawiają się na bieżąco; *Zatrzymaj*
kończy odczyt.

- **Jeden wiersz na certyfikat konta** – także wtedy, gdy ten sam certyfikat jest w obu atrybutach (Outlook, *Publikuj w
  GAL*). Wartość, która nie jest certyfikatem, ma wiersz ze stanem *nieznany*.
- **Kolumny:** konto, podmiot, szablon (nazwa z odczytu PKI), wystawca, numer seryjny, ważność, przeznaczenie, odcisk
  palca, stan certyfikatu i stan konta (wyłączone).
- **Stany:** *jeszcze nieważny*, *ważny*, *wygasa* (w progu z rozdziału 9), *wygasł*, *odwołany* (z powodem i datą) albo
  *nie wiadomo, czy odwołany*.
- Zastąpione szablony mogą zostawić w `userCertificate` stare wartości (KB 2884551) – strona pokazuje je takie, jakie
  są.

**Odwołanie z list CRL w AD.** Program buduje indeks odwołań z list CRL, które przegląd i tak czyta z `CN=CDP` (listy
podstawowe i różnicowe). Podpis każdej listy jest sprawdzany certyfikatem urzędu z AD; lista, której podpis się nie
zgadza, nie jest używana. Certyfikat trafia do swojej listy przez punkt dystrybucji CRL w certyfikacie, więc listy
podzielone na części (`CRLPartitionIndex` urzędów Windows Server 2025) są rozróżniane. Odpowiedź to *odwołany*,
*nieodwołany* albo **nie wiadomo** – gdy w AD nie ma listy tego wystawcy i tej części (punkt dystrybucji może nie
publikować w LDAP), lista jest po dacie następnej aktualizacji, podpis się nie zgadza albo brakuje listy różnicowej.
Odwołanie z każdego powodu poza *wstrzymaniem* jest ostateczne, także z listy po dacie następnej aktualizacji;
wstrzymanie liczy się tylko z list aktualnych, bo lista różnicowa może je cofnąć. Nic nie jest pobierane z sieci.

**Koszt.** Atrybuty certyfikatów nie są indeksowane, więc w dużej domenie wyszukiwanie przegląda wszystkie konta
zakresu. Jak długo to trwa na prawdziwej, dużej domenie, sprawdzi laboratorium.

## 14. W folderze

Strona pokazuje **pliki kluczy w folderze głównym** (ustawienie z rozdziału 9 albo folder wybrany dla strony). Folder
jest skanowany **na żywo, w tle i strumieniowo, za każdym razem od nowa** – nie ma pliku spisu ani pamięci podręcznej.

- **Co jest czytane:** pliki kluczy w folderze i jego podfolderach (najwyżej 8 poziomów), także pliki ukryte i
  systemowe: pliki `.pfx` i pliki `.sig`, które zostawiły stare skrypty (ta wersja ich nie tworzy). Pliki systemu
  operacyjnego (`desktop.ini`, `Thumbs.db`, `.DS_Store`, `._*` z komputerów Mac) nie są czytane. Skan nigdy nie wchodzi
  w łącze symboliczne ani punkt połączenia. Pomija kopie `.bak_` (chyba że zaznaczysz *Pokaż kopie .bak*), folder
  `_logs` starych skryptów i pliki tymczasowe programu.
- **Plik `.sig`** jest czytany bez hasła: certyfikat jest w nim jawny (rozdział 18.5). Plik ręcznie zrobiony, który ma
  certyfikat PEM w pierwszych 64 KiB, ale inny pierwszy wiersz, ma uwagę *nieznany nagłówek*; każdy inny –
  *nieczytelny*. Plik `<baza>_<czas>.sig`, który zapisywały stare skrypty, gdy pierwotny był zablokowany, jest
  pokazywany przy osobie jako starsza kopia.
- **Sam plik `.pfx`** (bez pliku `.sig` obok) to wiersz *Plik .pfx (nieotwierany)* ze stanem *nieznany*: program nigdy
  nie pyta o hasło, żeby przeskanować folder. Taki wiersz nie liczy się jako problem.
- **Plik `.sig` starszy niż jego plik `.pfx`** (o więcej niż minutę, np. po ponownym wystawieniu) nie opisuje już tego
  pliku `.pfx`. Jego wiersz to *starsza kopia* z certyfikatem z pliku `.sig`: sam stan tego certyfikatu nie robi z niej
  problemu i *Kontrole* nie zgłaszają jej jako wygasającej w folderze. Plik `.pfx` ma wtedy osobny wiersz *Plik .pfx
  (nieotwierany)*.
- **Stany** (jak w przeglądzie skryptów): *nieaktywny* (jeszcze nieważny), *wygasł*, *wygasa* (w progu), *ważny*,
  *nieznany*; do tego *odwołany* (z indeksu list CRL albo z bazy urzędu).
- **Właściciel w AD:** nazwa podfolderu to `sAMAccountName` osoby; program szuka tego konta i porównuje je z
  certyfikatem w pliku według zasady z rozdziału 18.2: *inna osoba*, *konto wyłączone*, *brak konta*.
- **Kopie `.bak`** osoby: liczba i data najstarszej.
- Problemy są na górze (najpierw stan, potem liczba dni do końca), nad listą są sumy według stanów, pole filtru
  (dosłowny tekst w osobie, pliku i adresie e-mail) i pole *Tylko problemy*. Enter albo dwukrotne kliknięcie to **Otwórz
  folder** – Eksplorator plików z zaznaczonym plikiem.
- Podfolder, którego nie da się odczytać, to jeden wiersz *nieznany*; folder główny, którego nie da się odczytać – błąd
  w wierszu stanu z *Ponów*.

## 15. Połączenie z urzędem certyfikacji

Strony *Start*, *W bazie urzędu* i *Wystaw certyfikat…*, kreator wystawiania i *Odbierz* łączą się z urzędem przedsiębiorstwa, który
wybierzesz z odczytu PKI (`<dNSHostName>\<nazwa urzędu>`). Połączenie to DCOM/RPC – port 135 i dynamiczne porty RPC
serwera urzędu – z szyfrowaniem pakietów, więc powinien je przyjąć także urząd, który wymaga szyfrowanych żądań
(poprawka ESC11; potwierdzi to laboratorium, rozdział 24, punkt 1). Okno ma jedną sesję na urząd; zamyka się ona razem
z oknem połączenia.

**Konto.** W tej wersji program woła urząd przez składniki Windows `certcli` (żądania) i `certadm` (role, baza, akcje) –
z **kontem Windows, którym jesteś zalogowany**:

| Okno połączenia | Wywołania urzędu |
|---|---|
| połączone bieżącym kontem Windows | działają |
| połączone innym kontem (np. kontem administracyjnym z hasłem) | nie działają: strony i kreator podają, którego konta Windows by użyły, i niczego nie wysyłają |
| z logowaniem prostym (DN) | nie działają: nie ma konta Windows |

Połączenie z poświadczeniami okna (własny klient DCOM albo RPC) przyjdzie, gdy laboratorium potwierdzi, który sposób
działa (rozdział 24).

**Role.** Program pyta każdy urząd o Twoje role i włącza tylko akcje, na które pozwalają; pozostałe są nieaktywne z
podaną przyczyną:

| Rola na urzędzie (karta *Zabezpieczenia* w `certsrv.msc`) | Na co pozwala w programie |
|---|---|
| *Odczyt* (*Read*) | widoki bazy urzędu; dają je też trzy role niżej |
| *Żądanie certyfikatów* (*Request Certificates*) | wystawianie – ani rola urzędnika, ani administratora jej nie zawiera |
| *Wystawianie certyfikatów i zarządzanie nimi* (*Issue and Manage Certificates*) – urzędnik | zatwierdzenie i odrzucenie żądania, odwołanie, cofnięcie wstrzymania |
| *Zarządzanie urzędem certyfikacji* (*Manage CA*) – administrator | publikacja listy CRL |

Urzędnik, któremu ograniczenia menedżera certyfikatów na urzędzie nie pozwalają zarządzać danym wnioskującym, dostaje
przy tej osobie odmowę: komunikat mówi, że brakuje roli urzędnika albo że ograniczenia urzędu wykluczają tego
wnioskującego. Czy osoba bez roli urzędnika widzi wszystkie wiersze bazy, czy tylko swoje, sprawdzi laboratorium.

**Stałe limity** (nie ma ich w ustawieniach):

- **2 minuty** na każde wywołanie urzędu, także na połączenie, liczone od chwili, gdy wywołanie trafi do kolejki sesji.
  To więcej, niż RPC potrzebuje, żeby zgłosić niedostępny serwer (20–45 s), i więcej niż publikacja listy CRL albo
  porcja widoku na zajętym urzędzie. Wywołanie, które czekało w kolejce za długo albo zostało anulowane, zanim się
  zaczęło, nie jest wysyłane wcale – wiersz mówi, że żądanie nie zostało wysłane.
- **5 sekund** na zamknięcie sesji urzędu. Wywołanie, które utknęło w DCOM, kończy się w tle, a okno na nie nie czeka.
- Urząd, który odpowiada „zajęty”, dostaje to samo wywołanie ponownie **co 150 ms przez najwyżej 30 s**.
- Nieudane połączenie z urzędem w trakcie przebiegu jest pamiętane do jego końca – pozostałe osoby tego przebiegu nie
  próbują ponownie.

**Komputer bez narzędzi urzędu.** `certcli` jest częścią Windows, `certadm` – częścią narzędzi administracji zdalnej
urzędu (RSAT, *Narzędzia urzędu certyfikacji*) i serwera urzędu. Bez `certadm` program **wystawia** certyfikaty, ale nie
czyta ról, widoków bazy ani ograniczeń agentów rejestracji i nie wykonuje akcji urzędnika – strony mówią, że to
nieobsługiwane na tym komputerze. Że `certadm` przychodzi tylko z RSAT, potwierdzi laboratorium.

**Błędy** mają czytelny opis: serwer urzędu nie odpowiada; odmowa dostępu (brak członkostwa w
*Certificate Service DCOM Access* na serwerze urzędu albo roli *Odczyt* lub *Żądanie certyfikatów*); nie jesteś
urzędnikiem (dla tego wnioskującego); ograniczenia agentów rejestracji nie pozwalają wystawić (`0x80094009` przy
wysłaniu żądania); odmowa modułu zasad; urząd nie wystawia tego szablonu; nie ma takiego żądania ani numeru seryjnego;
inny błąd urzędu (wtedy z jego kodem liczbowym); brak odpowiedzi w ciągu 2 minut; anulowane; nieobsługiwane w tym
oknie.

## 16. W bazie urzędu

Strona czyta **bazę wybranego urzędu** na żywo – zamiast `certsrv.msc` i `certutil -view`.

### 16.1 Widoki i filtry

| Widok | Stan żądania w bazie urzędu |
|---|---|
| *Wystawione* | 20 – wystawiony |
| *Oczekujące* | 9 – w trakcie przesyłania (czeka na zatwierdzenie) |
| *Nieudane* | 30 – błąd, 31 – odmowa |
| *Odwołane* | 21 – odwołany |

To te same wartości, których używają `certutil -view` i `certsrv.msc`.

- **Kolumny:** identyfikator żądania, stan, data wysłania, data rozstrzygnięcia, wnioskujący (`Request.RequesterName` –
  przy wystawieniu w imieniu: osoba), wywołujący (`Request.CallerName` – agent), kod i komunikat stanu, data odwołania,
  data, od której odwołanie obowiązuje, powód odwołania, numer seryjny, szablon (nazwa z odczytu PKI), ważność od i do,
  nazwa pospolita, adres e-mail i skrót certyfikatu. Sam certyfikat jest czytany tylko w szczegółach wiersza.
- **Filtry po stronie urzędu** (urząd zwraca tylko pasujące wiersze): szablon, wnioskujący (dokładnie `DOMENA\login`),
  *wygasa w ciągu N dni*, zakres dat wysłania, identyfikator żądania.
- **Strumieniowo:** wiersze przychodzą porcjami i dopisują się do listy, która rysuje tylko widoczne wiersze;
  *Zatrzymaj* kończy odczyt między porcjami. Baza ze 100 000 wierszy nie blokuje okna.
- **Historia osoby** (przed wystawieniem i przy wierszach *W katalogu* i *W folderze*): wystawione i oczekujące wiersze,
  których wnioskujący to `DOMENA\login` tej osoby – kto (agent) i kiedy wystawił, do kiedy certyfikat jest ważny, także
  certyfikaty zrobione skryptami albo przez kogoś innego.

### 16.2 Akcje

Każda akcja to **plan zmian** z podglądem i dziennikiem sesji. Tuż przed planem program czyta ponownie zaznaczone
wiersze i Twoje role, a po akcji czyta ponownie zmieniony wiersz. **Odwołanie z powodem ostatecznym** (każdym innym niż
*wstrzymanie*) i **duża akcja** – na większej liczbie żądań i certyfikatów niż próg *Pytaj o potwierdzenie powyżej
(obiektów)* z ustawień – wymagają w podglądzie wpisania ich liczby.

| Akcja (nazwa w podglądzie planu) | Rola | Czy można cofnąć | Odpowiednik w podglądzie |
|---|---|---|---|
| *Zatwierdź oczekujące żądanie* | urzędnik | nie – certyfikat jest wystawiony | `certutil -config … -resubmit <ID>` |
| *Odrzuć oczekujące żądanie* | urzędnik | nie | `certutil -config … -deny <ID>` |
| *Odwołaj certyfikat* – z powodem | urzędnik | tylko *wstrzymanie* | `certutil -config … -revoke <numer> <powód>` |
| *Cofnij odwołanie certyfikatu* – zdejmuje wstrzymanie | urzędnik | tak (ponowne wstrzymanie) | `certutil -config … -revoke <numer> unrevoke` |
| *Opublikuj listę CRL* – podstawową albo różnicową | administrator urzędu | nie | `certutil -config … -crl` |

**Zapisz certyfikat…** (przy wystawionym certyfikacie) czyta go z bazy i zapisuje, z łańcuchem z AD, do pliku, który
wskażesz (rozdział 25.6). To eksport, a nie akcja na urzędzie.

- **Powody odwołania:** *nieokreślony* (0), *naruszenie klucza* (1), *zmiana przynależności* (3), *zastąpiony* (4),
  *zaprzestanie działalności* (5) i *wstrzymanie* (6) – od teraz albo od wybranej chwili. Certyfikat wstrzymany można
  odwołać tylko z powodem ostatecznym; wstrzymać go ponownie się nie da.
- **Podgląd** podaje urząd, identyfikator żądania albo numer seryjny, osobę (z wnioskującego albo z certyfikatu) i
  szablon i mówi wprost, czego nie da się cofnąć. Odpowiednik `certutil` ma komentarz tam, gdzie polecenie robi co
  innego niż krok: odwołanie od wybranej chwili (`certutil -revoke` odwołuje od teraz) i publikacja samej listy
  podstawowej (`certutil -crl` publikuje też różnicową, gdy urząd ją ma).
- Gdy zatwierdzasz żądanie, które wysłał przebieg wystawiania z tego okna połączenia, program od razu je odbiera i
  zapisuje pliki osoby (*Odbierz*, rozdział 20.2).
- **Dziennik sesji:** jeden wpis na krok – urząd jako serwer, konto osoby (gdy wnioskującego nie da się znaleźć w AD:
  obiekt usługi rejestracji urzędu), akcja, szablon, identyfikator żądania, numer seryjny, stan i powód przed i po.

## 17. Wystawianie dla wielu osób

Strona **Wystaw dla wielu osób…** wystawia certyfikaty do podpisu dokumentów osobom z AD – jednej albo wielu naraz – **w
imieniu każdej z nich** (rejestracja w imieniu, *enroll on behalf of*). Dane osoby pochodzą z jej konta w AD, a żądanie
podpisuje Twój certyfikat agenta rejestracji, więc osoba nic nie robi. Dla każdej osoby program tworzy klucz w pamięci,
wysyła żądanie do urzędu, a wystawiony certyfikat z kluczem zapisuje w jej pliku `.pfx` chronionym jej hasłem. Urząd i
szablon trzeba najpierw przygotować (rozdział 23).

Kreator ma kroki **Osoby**, **Urząd i szablon**, **Agent**, **Pliki i hasła**, podgląd planu i **Wyniki**.

### 17.1 Osoby

- **Skąd:** zaznaczenie w oknie głównym (tylko użytkownicy), członkowie grupy (także zagnieżdżeni i ci, dla których to
  grupa podstawowa – w domenie okna), użytkownicy jednostki organizacyjnej z poddrzewem albo adresy e-mail – wpisane
  (Enter dodaje adres) lub wklejone (jeden w wierszu).
- **Adres e-mail** jest szukany tak jak w skryptach: w `mail`, `userPrincipalName` i `proxyAddresses` (`smtp:`) – w
  całym lesie, przez wykaz globalny tego samego kontrolera domeny. Gdy kontroler okna nie jest wykazem globalnym, tylko
  w domenie okna (krok to mówi). Tekst, który nie jest adresem, jest błędem wiersza; adres bez konta – też; kilka kont
  otwiera okno wyboru obiektu.
- **Sprawdzenie każdego wiersza:** konto **wyłączone** (ostrzeżenie; wiersz jest odznaczony), konto bez `mail` i bez UPN
  (ostrzeżenie), konto Tier 0 (ostrzeżenie – konto chronione przez AdminSDHolder nie dostaje też certyfikatu
  opublikowanego w AD), konto innej domeny lasu (informacja z nazwą domeny), stan folderu osoby – właściciel i
  istniejące pliki (rozdział 18.2).
- **Historia osoby** z bazy urzędu pokazuje, czy i kiedy osoba dostała już certyfikat (rozdział 16.1).

### 17.2 Urząd i szablon

Lista szablonów to szablony z odczytu PKI, które wystawia któryś urząd przedsiębiorstwa. Urząd wybierasz sam
(`<host>\<nazwa urzędu>`), a gdy szablon wystawia tylko jeden urząd – program wybiera go sam. Przy urzędzie widać jego
stan zdrowia.

Szablon **można wybrać** tylko wtedy, gdy:

- ma wersję schematu 2 lub nowszą i wymaga **jednego podpisu autoryzowanego** z zasadą aplikacji *Agent żądania
  certyfikatu* (*Certificate Request Agent*, `1.3.6.1.4.1.311.20.2.1`);
- pozwala **eksportować klucz prywatny**;
- używa klucza **RSA** – szablon w wersji 4 z innym algorytmem jest *nieobsługiwany w tej wersji*.

Pozostałe szablony są na liście, nieaktywne, z przyczyną. Wymóg podpisu agenta znaczy też, że nikt nie zarejestruje się
na taki szablon sam ani przez autorejestrację.

**Ostrzeżenia** (szablon da się wybrać; podgląd je powtarza):

- podmiot jest dostarczany w żądaniu (*Dostarcz w żądaniu*) – to nie ESC1, ale *każdy, kto ma prawo Rejestruj do tego
  szablonu, może dostać certyfikat do podpisu na dowolne nazwisko*;
- ustalenia ESC szablonu z przeglądu bezpieczeństwa (rozdział 5);
- zatwierdzenie menedżera certyfikatów – żądania będą czekać (rozdział 20.2);
- użycie klucza z *keyEncipherment*: certyfikat opublikowany w `userCertificate` pozwala Outlookowi szyfrować pocztę
  kluczem, który osoba może zgubić – zalecany jest klucz tylko do podpisu;
- brak zasady *Podpisywanie dokumentów* (*Document Signing*, `1.3.6.1.4.1.311.10.3.12`) i *Bezpieczna poczta e-mail*
  (*Secure Email*).

Ostatnio użyty szablon program pamięta (rozdział 9).

### 17.3 Agent

Lista certyfikatów agenta rejestracji z `CurrentUser\My` i `LocalMachine\My` – z zasadą *Agent żądania certyfikatu* i
kluczem prywatnym. Certyfikat na karcie inteligentnej też jest w `CurrentUser\My`; Windows prosi o PIN, kiedy program
podpisuje nim żądanie. Klucz w `LocalMachine` może wymagać programu uruchomionego jako administrator – wiersz to mówi.

Każdy wiersz ma ważność (od – do), łańcuch do urzędu w AD (budowany tylko z certyfikatów z AD, bez pobierania) i stan
odwołania z list CRL w AD, gdy jest znany. Certyfikat wygasły albo jeszcze nieważny zostaje na liście ze swoim stanem.
Podpisywać może tylko certyfikat ważny teraz, z łańcuchem do AD, o którym nie wiadomo, że jest odwołany, i niewymagający
uprawnień administratora.

**Wybór automatyczny:**

1. certyfikat zapamiętany ostatnio (rozdział 9), jeśli nadal się nadaje;
2. inaczej jedyny certyfikat, którego adres e-mail (w podmiocie `E=` albo w alternatywnej nazwie) jest równy `mail`
   Twojego konta okna;
3. tylko gdy adres nie pasuje do żadnego – jedyny certyfikat z Twoim UPN.

Gdy nie ma dokładnie jednego takiego certyfikatu, wybierasz z listy – program nigdy nie wybiera „ostatniego, który
został”. Krok pokazuje, kiedy wygasa wybrany certyfikat.

### 17.4 Pliki i hasła

- **Folder główny** – ustawienie z rozdziału 9 albo inny folder dla tego przebiegu (lokalny albo udział sieciowy).
- **Szyfrowanie pliku .pfx** – AES-256 (domyślnie) albo **3DES** z ostrzeżeniem – tylko dla starego oprogramowania:
  Windows Server 2016, stara Java i macOS (rozdział 18.4).
- **Hasła** – losowe, jedno na osobę, długość z ustawienia; albo własne – tylko przy jednej osobie (rozdział 19).

### 17.5 Podgląd i wykonanie

**Podgląd planu** ma jeden obiekt na osobę z krokiem wystawienia (poprzedniego certyfikatu nie odwołuje – rozdział
20.1). **Wszystko jest sprawdzane przed pierwszym wywołaniem urzędu:**

- szablon (rozdział 17.2), nazwy folderów i plików (rozdział 18.1), właściciel istniejącego folderu (rozdział 18.2),
  konto osoby (rozdział 17.1), certyfikat agenta – nadal w magazynie i nadal ważny;
- Twoje role (rozdział 15): bez *Żądania certyfikatów* na urzędzie wystawiającym każdy krok wystawienia jest błędem;
- czy urząd jest osiągalny z tego okna – gdy nie (rozdział 15), podgląd mówi dlaczego i nic nie jest wysyłane;
- **ograniczenia agentów rejestracji** urzędu, czytane raz na przebieg: osoba, dla której Twoje ograniczenia nie
  pozwalają wystawić tego szablonu, jest błędem wiersza; ograniczenia bez żadnego wpisu wykluczają wszystkich; urząd bez
  ograniczeń dodaje uwagę ESC3 z przeglądu (każdy agent może wystawić dla każdego); ograniczenia, których nie można
  odczytać (Twoja rola albo komputer bez `certadm`), dają uwagę *ograniczeń agentów rejestracji nie sprawdzono*.
  Ostatnie słowo i tak ma urząd.

Podgląd powtarza ostrzeżenia szablonu, mówi, które pola urząd i tak weźmie z AD (podmiot zbudowany z AD, rozszerzenie
SID), które pliki zostaną przemianowane na `.bak` i że **wystawienia nie da się cofnąć** – można tylko odwołać
certyfikat. Własne hasło jest zamaskowane. Odpowiednik w PowerShell to plik INF dla `certreq` z
`RequesterName = DOMENA\login`, `certreq -new -cert <odcisk palca agenta>` i `certreq -submit -config "<host>\<urząd>"`
– z uwagą, że `certreq` zostawia klucz w magazynie operatora i nie zapisuje plików kluczy. Hasła nie ma ani w
odpowiedniku, ani w eksporcie planu.

**Zmiany zaznaczeń.** Po zaznaczeniu albo odznaczeniu właściciela folderu program przygotowuje podgląd od nowa. Dopóki
podgląd nie zgadza się z zaznaczeniami – także gdy przygotowanie zatrzymano albo się nie udało – nic nie można wykonać,
a kreator proponuje **Przygotuj podgląd ponownie**.

**Potwierdzenie liczbą.** Przebieg dla większej liczby osób niż próg *Pytaj o potwierdzenie powyżej (obiektów)* przed
wykonaniem każe wpisać tę liczbę.

**Wykonanie.** Certyfikaty są wystawiane osobom po kolei. Osoba z błędem jest pomijana, a niepowodzenie jednej nie
zatrzymuje pozostałych. Pliki osoby są zapisywane w jej kroku wystawienia, zaraz po tym, jak urząd wystawił certyfikat.
**Zatrzymaj** kończy przebieg po bieżącej osobie – jej wywołań urzędu program nie przerywa, bo przerwane wysłanie
mogłoby zostawić wystawiony certyfikat bez klucza. Przy certyfikacie agenta na karcie inteligentnej Windows może prosić
o PIN. W trakcie lista operacji w tle pokazuje liczby i ostatnią skończoną osobę, a wiersze wyników przychodzą po końcu
przebiegu.

### 17.6 Wyniki

Wiersz na osobę: *wystawiono*, *oczekuje* (z identyfikatorem żądania), *odrzucono* (z komunikatem urzędu), *błąd*,
*pliki niezapisane* albo *urząd mógł wystawić certyfikat* – z numerem seryjnym, ważnością, nazwami plików i hasłem
(rozdział 19). Przyciski:

- **Otwórz folder** – Eksplorator plików z zaznaczonym plikiem `.pfx`;
- **Pokaż**, **Kopiuj**, **Wyczyść hasła** i kod QR (rozdział 19);
- **Odbierz**, **Zapisz ponownie…**, **Sprawdź w bazie urzędu** – przy wierszach bez gotowych plików (rozdział 20);
- **Wystaw kolejne** – nowy przebieg z tymi samymi opcjami;
- **Zapisz raport…** – CSV do wskazanego pliku: osoba, identyfikator żądania, numer seryjny, ważność, nazwy
  plików i wynik – **nigdy hasło**.

Każdy krok jest w dzienniku sesji (rozdział 10) – bez klucza i bez hasła.

## 18. Pliki kluczy

### 18.1 Układ folderów i nazwy plików

Zasady nazw są przeniesione ze skryptów jeden do jednego, więc istniejące foldery działają dalej:

```
<folder główny>\<sAMAccountName>\<baza>.pfx
```

- **Podfolder** ma nazwę `sAMAccountName` osoby bez zmian.
- **Baza nazwy pliku** to pierwsza litera imienia i nazwisko, obie przekształcone niżej; gdy ich brak, kolejno:
  nazwisko, `sAMAccountName`, nazwa wyświetlana, część adresu `mail` przed `@` (przekształcone) i na końcu
  `sAMAccountName` bez zmian.
- **Przekształcenie:** małe litery; `ą→a ć→c ę→e ł→l ń→n ó→o ś→s ź→z ż→z`; inne znaki diakrytyczne usunięte; odstępy →
  `.`; wszystko poza `a–z`, `0–9`, `.`, `_` i `-` usunięte; kilka kropek z rzędu → jedna; kropki na początku i końcu
  usunięte.

| Osoba | Podfolder | Pliki |
|---|---|---|
| Łucja Żółć-Nowak | `lucja.zolc` | `lzolc-nowak.pfx` |
| Jan de la Cruz | `jan.delacruz` | `jde.la.cruz.pfx` |

Zanim cokolwiek zostanie zapisane, program sprawdza ścieżki: żadnej zarezerwowanej nazwy urządzenia (`CON`, `PRN`,
`AUX`, `NUL`, `COM1`–`COM9`, `LPT1`–`LPT9`), żadnej kropki ani spacji na końcu, cała ścieżka najwyżej 259 znaków (także
na udziale `\\serwer\udział` i ze ścieżką `\\?\`). Nazwa, która tego nie spełnia, jest błędem wiersza.

### 18.2 Właściciel folderu

Ten sam login może należeć do dwóch osób: w dwóch domenach lasu albo po tym, jak ktoś odszedł, a jego login dostał ktoś
nowy. Dlatego program sprawdza, czy istniejący folder należy do tej osoby – w podglądzie, przed pierwszym wywołaniem
urzędu, i jeszcze raz tuż przed zapisem plików:

1. **Plik `<baza>.sig`** po starych skryptach (gdy go nie ma – inny plik `.sig` folderu, nie kopia `.bak`): SID z
   certyfikatu w pliku (rozszerzenie zabezpieczeń albo adres URL z SID w alternatywnej nazwie) porównany z `objectSid`
   konta; bez SID – główna nazwa użytkownika z certyfikatu z `userPrincipalName`, potem adres e-mail (z alternatywnej
   nazwy albo `E=`) z `mail`. Certyfikat innej osoby w którymkolwiek pliku `.sig` folderu to niezgodność.
2. **Plik `_owner.txt` starych skryptów**, gdy nie ma czytelnego `.sig`: wiersze `SamAccountName=`, `UserPrincipalName=`
   i `Mail=` porównane z kontem. Program ten plik tylko czyta – nigdy go nie zapisuje ani nie odświeża.
3. **Folder, którego nie ma, albo pusty** (pliki systemu operacyjnego, np. `desktop.ini` i `Thumbs.db`, się nie liczą) –
   w porządku.
4. **Folder z plikami, ale bez żadnego dowodu** (np. sam plik `.pfx`) – wiersz ma uwagę *nie można potwierdzić
   właściciela folderu* i trzeba go zaznaczyć ręcznie. Dotyczy to także folderów, do których program zapisał wcześniej
   pliki `.pfx`: tej informacji nie da się odczytać z pliku bez hasła.

Niezgodność zatrzymuje wiersz tej osoby. SID wyłapuje też login użyty ponownie, którego znacznik skryptów nie wykrywał.

### 18.3 Zapis plików

Pliki osoby są zapisywane w jej kroku wystawienia, **po** tym, jak urząd wystawił certyfikat:

1. nowy plik jest zapisywany w folderze osoby pod nazwą tymczasową (`*.admng-tmp`, tylko zaszyfrowana treść) i czytany z
   powrotem;
2. stary plik `.pfx` dostaje nazwę `<baza>.bak_<data>_<godzina>.pfx`, np. `lzolc-nowak.bak_20261215_143005.pfx` (czas
   lokalny operatora, jak w skryptach);
3. plik tymczasowy dostaje właściwą nazwę.

Pliku `.sig` po starych skryptach program nie zmienia ani nie przemianowuje.

Niepowodzenie przed ostatnim krokiem cofa zmiany w odwrotnej kolejności: plik tymczasowy znika, a stare pliki zostają
takie, jakie były. Plik zablokowany przez inny program jest błędem wiersza z *Zapisz ponownie…* (do tego samego albo
innego folderu). Nic nie jest usuwane przy ponownym uruchomieniu komputera i nic nie wymaga uprawnień administratora.
Program nie ustawia uprawnień plików ani folderów – o uprawnienia folderu głównego dba zespół IT (rozdział 23, krok 6).
Kopie `.bak` zbierają się w folderach; ich liczbę i wiek pokazują *W folderze* i *Kontrole*.

### 18.4 Plik .pfx

PKCS #12 z certyfikatem osoby, łańcuchem (urząd wystawiający i jego urzędy nadrzędne – certyfikaty z AD, nic nie jest
pobierane) i kluczem prywatnym, z przyjazną nazwą `EOBO - <nazwa wyświetlana>` (jak w skryptach):

| Szyfrowanie | Parametry | Dla kogo |
|---|---|---|
| **AES-256** (domyślnie) | PBES2: AES-256-CBC, PBKDF2-HMAC-SHA256; MAC HMAC-SHA256; 2048 iteracji | Windows 10/11, Windows Server 2019 i nowsze, aktualna Java i macOS |
| **3DES** (z ostrzeżeniem) | `pbeWithSHAAnd3-KeyTripleDES-CBC`, MAC SHA-1, 2000 iteracji | Windows Server 2016, stara Java i stary macOS |

Bezpieczeństwo pliku zależy przede wszystkim od hasła, dlatego ma ono co najmniej 12 znaków, a folder główny powinny
czytać tylko osoby, które wystawiają certyfikaty. Program czyta pliki `.pfx` tylko w pamięci i nigdy nie importuje ich
do magazynu certyfikatów Windows.

### 18.5 Pliki .sig po starych skryptach

Stare skrypty zapisywały obok `.pfx` plik `.sig` – kontener klucza dla programu do podpisu, którego używa organizacja.
**Ta wersja programu plików `.sig` nie tworzy i nie zmienia** (rozdział 21). Czyta z nich tylko certyfikat, który jest w
nich jawny, bez hasła i bez klucza: na stronie *W folderze* (rozdział 14) i przy sprawdzaniu właściciela folderu
(rozdział 18.2).

## 19. Hasła i kod QR

**Hasło losowe** – jedno na osobę:

- bez znaków łatwych do pomylenia (`i I l L 1 o O 0`), symbole tylko `! @ # $ %`, co najmniej jedna wielka litera, mała
  litera, cyfra i symbol; kryptograficzny generator liczb losowych;
- długość z ustawienia (12–64, domyślnie 12);
- powstaje przy wykonaniu, tuż przed wysłaniem żądania. Żądanie, które czeka na zatwierdzenie, dostanie przy *Odbierz*
  to hasło, które jego wiersz już pokazał.

**Hasło własne** – tylko przy przebiegu z jedną osobą: dwa pola, co najmniej 12 drukowalnych znaków ASCII bez spacji.
Program nigdy go ponownie nie pokazuje, nie kopiuje i nie umieszcza w kodzie QR; nie ma go w raporcie, eksporcie planu
ani odpowiedniku w PowerShell.

**Hasła w wynikach:**

- kolumna hasła ma maskę o stałej szerokości – nie zdradza długości hasła;
- **Pokaż** w wierszu odsłania hasło (**Ukryj** je zakrywa);
- **Kopiuj** umieszcza hasło w schowku z pominięciem historii schowka i schowka w chmurze i czyści schowek po 60 s;
- **Wyczyść hasła** usuwa hasła z wierszy;
- żadnego e-maila, pliku, kolumny raportu ani wydruku z hasłem.

**Kod QR z gotowym SMS-em** – po *Pokaż* hasła losowego:

1. wpisz numer telefonu osoby – za każdym razem, program nie bierze go z AD i nie pamięta; spacje, myślniki, kropki i
   nawiasy są usuwane, `+` na początku zostaje, numer ma 3–15 cyfr;
2. program pokazuje kod QR z treścią `SMSTO:<numer>:<tekst z hasłem>`; tekst jest w języku okna i bez polskich znaków,
   żeby SMS zmieścił się w jednej wiadomości;
3. zeskanuj kod telefonem – aplikacja SMS otwiera się z gotową wiadomością; naciśnij *Wyślij*.

Kod QR powstaje tylko w pamięci (bez pliku obrazu) i znika po *Ukryj*, przy następnym wierszu i z oknem. Ani numer, ani
kod nie są nigdzie zapisywane.

**Przypomnienie przy zamykaniu:** dopóki któregoś hasła losowego nie pokazano ani nie skopiowano, okno pyta przed
zamknięciem (rozdział 2).

## 20. Ponowne wystawienie i żądania bez certyfikatu

### 20.1 Ponowne wystawienie

Przy ponownym wystawieniu stary plik `.pfx` dostaje dopisek `.bak_<czas>` (rozdział 18.3). **W tej wersji ponowne
wystawienie nie odwołuje poprzedniego certyfikatu:**

- plik `.sig` po starych skryptach zostaje bez zmian i osoba może go nadal używać, więc jego certyfikat pozostaje ważny
  (podgląd to mówi i podaje nazwę pliku); na stronie *W folderze* jest odtąd starszą kopią (rozdział 14);
- certyfikatu z samego pliku `.pfx` program nie odczyta bez hasła.

Gdy poprzedni certyfikat nie jest już potrzebny, odwołaj go na stronie *W bazie urzędu* (rozdział 16) albo z *Kontroli*
(kilka ważnych certyfikatów jednej osoby, rozdział 22). Odwołania z powodem *zastąpiony* nie da się cofnąć.

### 20.2 Żądania oczekujące

Gdy szablon wymaga zatwierdzenia menedżera certyfikatów, wiersz mówi *oczekuje* i podaje identyfikator żądania:

- klucz tej osoby jest trzymany w pamięci okna połączenia, dopóki połączenie jest otwarte – także po zamknięciu okna
  *Certyfikaty*;
- urzędnik zatwierdza żądanie na stronie *W bazie urzędu* (to okno od razu je odbiera) albo w `certsrv.msc`;
- **Odbierz** pobiera certyfikat po identyfikatorze żądania, zapisuje pliki z hasłem, które wiersz już pokazał, i usuwa
  klucz z pamięci;
- zamknięcie okna połączenia, **Rozłącz** i połączenie innym kontem pytają najpierw i proponują **Odrzuć te żądania** –
  certyfikat wystawiony później dla utraconego klucza jest bezużyteczny i trzeba go odrzucić albo odwołać.

Wiersz *wystawiony – nie odebrano* to żądanie, które urząd wystawił, ale jego certyfikat nie wrócił w odpowiedzi.
Program trzyma jego klucz tak samo, a *Odbierz* pobiera certyfikat. Takiego żądania urząd nie pozwala odrzucić – *Odrzuć
te żądania* je pomija, a jego certyfikat trzeba odwołać, gdy zostanie odebrany albo znaleziony w *W bazie urzędu*.

### 20.3 Brak odpowiedzi, odmowa i pliki niezapisane

- **Brak odpowiedzi w ciągu 2 minut:** wysłane żądanie mogło dotrzeć do urzędu, więc wiersz mówi *urząd mógł wystawić
  certyfikat* i proponuje **Sprawdź w bazie urzędu** – po identyfikatorze żądania, a gdy go nie ma, po wnioskującym i
  czasie przebiegu. Żądanie, które nie wyszło z kolejki (rozdział 15), jest zwykłym niepowodzeniem.
- **Odmowa albo błąd:** komunikat urzędu. Kod `0x80094009` przy wysłaniu żądania znaczy: *ograniczenia agentów
  rejestracji na urzędzie nie pozwalają temu agentowi wystawić tego szablonu dla tej osoby*. Błędy szablonu i dostępu
  DCOM mają swoje opisy (rozdział 15).
- **Błąd po stronie programu** (brak certyfikatu agenta, anulowany PIN karty, klucz `LocalMachine` bez uprawnień
  administratora): żądanie nie zostało wysłane, a wiersz mówi dlaczego – urząd nie jest winny.
- **Pliki niezapisane** po wystawieniu: klucz zostaje w pamięci, a wiersz proponuje **Zapisz ponownie…** (także w innym
  folderze) i odwołanie nowego certyfikatu.

### 20.4 Cofnięcie

Po wykonaniu planu *Cofnij* proponuje plan cofnięcia – z podglądem, jak każdy plan:

- certyfikat wystawiony → jego odwołanie (*nieokreślony*); nowe pliki zostają w folderze, a wcześniejsze – z nazwami
  `.bak`;
- żądanie oczekujące → jego odrzucenie, ale tylko póki czeka (żądania *wystawiony – nie odebrano* urząd nie odrzuci);
- wstrzymanie → cofnięcie odwołania (zdjęcie wstrzymania), a cofnięcie odwołania → ponowne wstrzymanie;
- zatwierdzenie, odrzucenie, inne odwołanie i publikacja listy CRL – nie da się cofnąć (podgląd to mówi).

## 21. Pliki .sig – w późniejszej wersji

Ta wersja wystawia **tylko pliki `.pfx`**. Plik `.sig` – kontener klucza dla programu do podpisu, którego używa
organizacja – i tworzenie go z istniejącego pliku `.pfx` przyjdą w późniejszej wersji, gdy właściciel udostępni program,
który czyta pliki `.sig`, i opisze, jak działa (decyzja z 25 grudnia 2026). Do tego czasu okno *Certyfikaty* nie ma
żadnej strony, polecenia ani ustawienia do tworzenia plików `.sig`. Pliki `.sig`, które zostawiły stare skrypty, program
tylko czyta (rozdziały 14 i 18.2) i niczego w nich nie zmienia; gdy program do podpisu potrzebuje pliku `.sig` z nowego
pliku `.pfx`, na razie buduje się go poza programem, tak jak dotąd (potwierdzi to pilotaż).

## 22. Kontrole

Strona łączy trzy źródła – katalog, folder i bazę urzędu – i pokazuje problemy. Każdy wiersz prowadzi do swojej strony,
wiele ma od razu działanie:

| Kontrola | Działanie |
|---|---|
| certyfikaty, które wygasają w progu – w AD, w folderze, w bazie urzędu (bez tych, które już odnowiono; w folderze z plików `.sig`, bez starszych niż ich plik `.pfx` – plików `.pfx` program nie otwiera) | przejście do strony |
| ważne certyfikaty **wyłączonych kont** | *Odwołaj…* |
| ważne certyfikaty, których wnioskującego nie ma już w AD | przejście do *W bazie urzędu* |
| kilka ważnych certyfikatów do podpisu jednej osoby (np. poprzedni po ponownym wystawieniu) | *Odwołaj…* |
| foldery innej osoby, nieczytelne pliki `.sig` po starych skryptach | *Otwórz folder* |
| kopie `.bak` osób (liczba i wiek) | *Otwórz folder* |
| wystawiany szablon do podpisu z podmiotem w żądaniu (ostrzeżenie o podszywaniu się) i szablon agenta bez zatwierdzenia menedżera (ESC3) | *Otwórz szablon* |
| Twój certyfikat agenta blisko końca ważności | – |
| żądania oczekujące, najstarsze pierwsze | przejście do *Oczekujące* |
| lista CRL w AD blisko następnej aktualizacji | *Otwórz urząd* |

Błędy są na górze, potem wiersze w kolejności stron, potem według liczby dni do końca. Kontrole wnioskujących działają
tylko wtedy, gdy program może ich odnaleźć w AD (nazwa NetBIOS domeny → domena → konto).

## 23. Przygotowanie urzędu – dla zespołu, który administruje AD CS

Organizacja sama prowadzi swój urząd, więc szablony, certyfikaty agentów, ograniczenia i role przygotowuje zespół, który
nim administruje – raz. Program tylko sprawdza, czy to, co zastanie, się nadaje (rozdział 17.2), i nic w urzędzie ani w
szablonach nie zmienia. Kroki (nazwy z `certtmpl.msc` i `certsrv.msc`; w nawiasie angielskie):

1. **Szablon do podpisu** – duplikat szablonu podpisu użytkownika (wersja schematu 2 lub nowsza):
   - zasady aplikacji *Podpisywanie dokumentów* (*Document Signing*), a gdy osoby mają też podpisywać pocztę –
     *Bezpieczna poczta e-mail* (*Secure Email*); bez *Uwierzytelniania klienta* (*Client Authentication*);
   - klucz tylko do podpisu (*digitalSignature*, *nonRepudiation*; cel *Podpis*); RSA 2048 lub więcej;
   - *Zezwalaj na eksportowanie klucza prywatnego* (*Allow private key to be exported*); bez archiwizacji klucza;
   - nazwa podmiotu *Kompiluj na podstawie informacji usługi Active Directory* z adresem e-mail i UPN w alternatywnej
     nazwie (zalecane – *Dostarcz w żądaniu* daje ostrzeżenie o podszywaniu się);
   - *Wymagania wystawiania* (*Issuance Requirements*): **1 podpis autoryzowany** z zasadą aplikacji *Agent żądania
     certyfikatu* (*Certificate Request Agent*);
   - prawo *Rejestruj* dla grupy agentów (czyje prawo sprawdza urząd – agenta czy osoby – potwierdzi laboratorium);
   - szablon wystawiany przez urząd (*Szablon certyfikatu do wystawienia*).
2. **Szablon agenta rejestracji** – duplikat szablonu *Agent rejestracji* (*Enrollment Agent*): *Rejestruj* tylko dla
   grupy IT, **zatwierdzenie menedżera certyfikatów** (wystawiany kilku osobom raz na jakiś czas – usuwa też trwałe
   ustalenie ESC3 na poziomie *Średnia*, które przegląd zgłasza dla szablonu agenta bez zatwierdzenia), krótki okres
   ważności.
3. **Certyfikat agenta** dla każdego operatora – w `CurrentUser\My` albo na karcie inteligentnej.
4. **Ograniczenia agentów rejestracji** na urzędzie (*Właściwości urzędu → Agenci rejestracji*, *Enrollment Agents*):
   grupa agentów może wystawiać szablon do podpisu tylko dla grup pracowników. Ograniczenia dotyczą szablonów i grup,
   nie jednostek organizacyjnych; domyślnie ich nie ma (uwaga ESC3 w przeglądzie).
5. **Role na urzędzie** (karta *Zabezpieczenia* urzędu): *Żądanie certyfikatów* dla grupy agentów, *Wystawianie
   certyfikatów i zarządzanie nimi* dla tych, którzy zatwierdzają, odrzucają i odwołują, *Zarządzanie urzędem
   certyfikacji* dla tych, którzy publikują listy CRL. Na serwerze urzędu operatorzy muszą być w grupie lokalnej
   *Certificate Service DCOM Access* (SID `S-1-5-32-574`), a z ich komputerów do serwera urzędu musi być otwarty port
   TCP 135 i dynamiczne porty RPC.
6. **Folder główny** – udział działu IT, który czytają i zapisują tylko osoby wystawiające certyfikaty. Program nie
   ustawia uprawnień, a kopie `.bak` zbierają się w folderach (*W folderze* je pokazuje).

Potem w programie: *Wystaw dla wielu osób…* → *Urząd i szablon* pokazuje szablon jako możliwy do wybrania, a *Agent* –
certyfikat agenta z łańcuchem do AD.

## 24. Laboratorium – domena testowa Windows

Samba nie ma AD CS, więc wystawianie i bazę urzędu sprawdza się w osobnej domenie testowej Windows. Przepis:
[WATCHDOG-LINUX.md, rozdział 1](WATCHDOG-LINUX.md#1-domena-testowa--przepis) z urzędem przedsiębiorstwa z [rozdziału
1.7](WATCHDOG-LINUX.md#17-urząd-certyfikacji-w-laboratorium-opcjonalnie) (DC01 z urzędem typu Enterprise Root),
rozszerzony o:

- szablon do podpisu i szablon agenta z rozdziału 23 oraz certyfikat agenta dla operatora testowego;
- ograniczenia agentów rejestracji na urzędzie;
- dwóch operatorów testowych: jednego z rolą urzędnika i jednego bez niej;
- stację Windows 10/11 z programem – raz z RSAT, raz bez;
- Windows Server 2016 do sprawdzenia pliku `.pfx` z 3DES;
- program do podpisu, którego używa organizacja, gdy będzie znana jego nazwa (pliki `.sig` – w późniejszej wersji,
  rozdział 21).

**Testy laboratoryjne** klienta urzędu (`tests/AdMng.CertificateAuthority.Tests`) czytają zmienne `ADMNG_TEST_CA_CONFIG`
(`<host>\<nazwa urzędu>`), `ADMNG_TEST_CA_TEMPLATE` (nazwa szablonu do podpisu), `ADMNG_TEST_CA_AGENT_THUMBPRINT`
(odcisk palca certyfikatu agenta w `CurrentUser\My`) i `ADMNG_TEST_CA_STANDALONE` (`1` – urząd samodzielny bez
szablonów); bez nich są pomijane.

**Co sprawdzają testy automatyczne:**

- na Linuksie (CI, zadanie `key-files`): parametry plików `.pfx` w obu szyfrowaniach i ich zgodność z `openssl`,
  odczyt plików `.sig` po starych skryptach, nazwy plików z polskimi literami, właściciela folderu,
  hasła, żądanie i jego opakowanie CMS, indeks list CRL oraz plan wystawiania i jego wykonanie na fałszywym katalogu i
  fałszywym urzędzie;
- na Windows (CI, zadanie `windows`): wszystkie testy jednostkowe, w tym model okna, akcje na urzędzie w planie zmian i
  klient urzędu na atrapie, a także interfejs okna, test dymny i to, że odczyt i zapis plików kluczy nie zostawia nic w
  magazynach kluczy i certyfikatów profilu;
- na Windows z samodzielnym urzędem zainstalowanym na maszynie CI (zadanie `ca-lab`): połączenie i role, zatwierdzenie i
  odrzucenie, odbiór, wstrzymanie i jego cofnięcie, odwołanie od wybranej chwili (daty w UTC), publikacja list CRL,
  widoki i filtr wnioskującego, ograniczenia jako wynik, a dla rozdziału 25 – żądanie PKCS#10 wysłane do urzędu,
  zatwierdzone i odebrane, i plik `.pfx` z jego kluczem. Szablonów i wystawiania w imieniu na urzędzie samodzielnym się
  nie sprawdzi.

**Co potwierdzi dopiero laboratorium:**

1. który sposób połączenia działa z poświadczeniami okna i szyfrowaniem pakietów, także wobec urzędu, który wymaga
   szyfrowanych żądań (flagi `IF_ENFORCEENCRYPTICERTREQUEST` i `IF_ENFORCEENCRYPTICERTADMIN`); czy `certadm` jest bez
   RSAT; czy DCOM działa z wersji ze sklepu Microsoft Store;
2. że urząd przyjmuje żądanie programu (porównane z tym, które `certreq -new` robi z pliku INF z `RequesterName`), czy
   samo rozszerzenie szablonu wystarcza, i że `certsrv.msc` pokazuje osobę jako wnioskującego, a agenta jako
   wywołującego; okno PIN karty inteligentnej;
3. czyje prawo *Rejestruj* sprawdza urząd przy żądaniu w imieniu – agenta czy osoby;
4. ograniczenia agentów rejestracji: odpowiedź `0x80094009`, wywołanie, które je czyta, i konto, które urząd uznaje za
   agenta;
5. żądanie oczekujące zatwierdzone w oknie i odebrane; co widzi osoba bez roli urzędnika; odwołanie, cofnięcie
   wstrzymania i publikacja listy CRL przy każdej roli oraz nowa lista w `CN=CDP`;
6. plik `.pfx` z AES-256 importowany na Windows 10/11 i Windows Server 2019 lub nowszym i odrzucany na Windows Server
   2016, gdzie działa plik z 3DES; stara Java i pęk kluczy macOS, jeśli są potrzebne;
7. nic nie zostaje: żadnego kontenera klucza w profilu, nic w *Żądaniach rejestracji certyfikatów* (*Certificate
   Enrollment Requests*) ani w `CurrentUser\My` po przebiegu;
8. plik `.sig` zbudowany dotychczasowym skryptem z pliku `.pfx` programu działa w programie do podpisu organizacji;
9. Office i Acrobat przyjmują certyfikat *Podpisywanie dokumentów*;
10. listy CRL podzielone na części na urzędzie Windows Server 2025 w indeksie odwołań; czas strony *W katalogu* w dużej
    domenie;
11. naprawy szablonów (5.6): kontroler domeny przyjmuje zapis z delegowanymi uprawnieniami, urząd wczytuje zmianę (także
    cofniętą wersję pomocniczą), `certtmpl.msc` otwiera zmieniony szablon, rejestrowanie i autorejestracja zachowują się
    tak, jak mówią ostrzeżenia, a Certipy i Locksmith nie zgłaszają już uwagi.

Scenariusze pilotażu: [PILOTAZ.md, rozdział 3.5](PILOTAZ.md#35-usługi-certyfikatów-p1-p2a--p4a).

## 25. Jeden certyfikat: z pliku żądania albo dla serwera

Pierwsza część etapu **P2b** (projekt: [docs/dev/p2b-certificate-issuance.md](dev/p2b-certificate-issuance.md)): strona
**Wystaw certyfikat…** okna *Certyfikaty*. Zastępuje `certreq -submit` i *Prześlij nowe żądanie* w `certsrv.msc` oraz –
dla serwerów – pliki INF i wyjmowanie klucza z magazynu Windows.

### 25.1 Dwa rodzaje

| Rodzaj | Co robisz | Gdzie jest klucz |
|---|---|---|
| *Z pliku żądania* | otwierasz żądanie PKCS#10 utworzone w dowolnym systemie (IIS, `certreq`, OpenSSL, urządzenie sieciowe) | zostaje tam, gdzie powstał; program go nie widzi |
| *Nowy klucz dla serwera* (serwer WWW albo komputer) | wpisujesz nazwy i podmiot | powstaje w pamięci, trafia tylko do pliku `.pfx`, który wskażesz, i jest czyszczony |

Stronę otwierają: lista stron okna, paleta poleceń (`pki.request`, *Wystaw certyfikat z żądania lub dla serwera…*) i
przycisk o tej samej nazwie na stronie *Start*. Nowej pozycji w drzewie ani w menu nie ma. Wysłanie żądania jest krokiem
planu zmian: podgląd, sprawdzenie przed pierwszym wywołaniem urzędu, dziennik sesji i cofnięcie (odwołanie albo
odrzucenie). Potrzebne jest połączenie oknem z kontem Windows (rozdział 15) i rola *Żądanie certyfikatów* na urzędzie.

### 25.2 Plik żądania

Ścieżkę wpisujesz albo wybierasz przyciskiem *Przeglądaj…*; *Odczytaj* (albo Enter) czyta plik. Program przyjmuje PEM
(`CERTIFICATE REQUEST` i `NEW CERTIFICATE REQUEST`), sam base64 i DER, ze znacznikiem BOM albo bez, do 64 KiB. Pokazuje
podmiot, alternatywne nazwy, klucz, to, czy podpis żądania się zgadza, szablon wskazany w żądaniu, przeznaczenie, o
które żądanie prosi, i identyfikatory innych rozszerzeń. Hasło żądania (`challengePassword`) program zgłasza tylko jako
obecne – nie czyta go ani nie pokazuje; wartości innych atrybutów też nie pokazuje. Do urzędu trafia to samo żądanie,
bez zmian.

Żaden szablon nie przyjmie żądania, które (powody są pod plikiem):

- nie jest czytelnym PKCS#10 albo jest większe niż 64 KiB;
- ma niepoprawny podpis, klucz inny niż RSA i ECDSA albo RSA krótszy niż 2048 bitów;
- podaje się za użytkownika: nazwa UPN albo inna *inna nazwa* (`otherName`), adres URL z SID konta albo rozszerzenie
  z SID (`1.3.6.1.4.1.311.25.2`) – taki certyfikat mógłby zalogować się jako ktoś inny;
- ma w atrybutach pary `SAN` albo `CertificateUsage`, które urząd mógłby zastosować bez rozszerzeń i których strona
  nie pokazałaby;
- prosi o certyfikat urzędu certyfikacji;
- nie ma żadnej nazwy (ani CN, ani alternatywnej);
- ma nazwę kontrolera domeny albo samej domeny (certyfikaty kontrolerów domeny – późniejszy etap).

### 25.3 Urząd i szablon

Lista urzędów to urzędy przedsiębiorstwa lasu. Po wybraniu urzędu strona pokazuje **wszystkie jego szablony**: te,
które przyjmą żądanie, na górze, a pozostałe – nieaktywne, z każdym powodem:

| Powód | Dlaczego |
|---|---|
| nazwy buduje urząd z Active Directory | urząd nazwałby Twoje konto, a klucz do takiego certyfikatu byłby tam, gdzie powstało żądanie |
| pozwala się logować (albo nie ogranicza przeznaczenia) | *Uwierzytelnianie klienta*, logowanie kartą, KDC, *Agent żądania certyfikatu*, dowolne przeznaczenie albo żadne: wpisana albo cudza nazwa mogłaby się zalogować |
| to szablon urzędu certyfikacji | |
| wymaga podpisów autoryzujących | ten etap niczego nie podpisuje |
| inny algorytm klucza albo klucz krótszy niż wymagany | klucz z żądania (albo RSA programu) nie pasuje do szablonu |
| żądanie wskazuje inny szablon | urząd mógłby iść za żądaniem, a nie za wyborem |
| szablon w wersji 1, a żądanie ma zasady aplikacji | ESC15 |
| dla serwera: nie służy do uwierzytelniania serwera, wymaga zatwierdzenia menedżera certyfikatów albo nie pozwala eksportować klucza | klucz trafiłby do pliku albo musiałby czekać na menedżera |

Pod listą strona mówi zdaniami, czego żąda wybrany szablon (skąd są nazwy, przeznaczenie, klucz, eksport, zatwierdzanie,
podpisy, ważność), i ostrzega: żądanie będzie czekać na menedżera certyfikatów (z pliku), nazwa z gwiazdką, brak
alternatywnej nazwy, adresy e-mail lub URI, uwagi bezpieczeństwa szablonu (rozdział 5). Czy masz prawo *Rejestruj* na
szablonie, sprawdza urząd przy wysłaniu – strona tego nie zakłada ani nie ukrywa szablonów.

### 25.4 Nowy klucz dla serwera

- **Nazwy DNS i adresy IP** – co najmniej jedna, najwyżej 100. Możesz wkleić kilka naraz (rozdzielone spacją,
  przecinkiem, średnikiem albo nową linią). Nazwa DNS ma w etykietach litery, cyfry i łączniki (nie na brzegach, do 63
  znaków, razem do 253); gwiazdka tylko jako cała pierwsza etykieta, przed co najmniej dwiema kolejnymi. Nazwa z innymi
  literami (np. polskimi) jest wysyłana w zapisie punycode – strona pokazuje, jak. Adres IP trzeba wpisać w całości;
  nie przyjmuje się adresu nieokreślonego, grupowego ani rozgłoszeniowego.
- **Podmiot:** CN (domyślnie pierwsza nazwa DNS, a bez niej pierwszy adres; gdy jest dłuższy niż 64 znaki, trzeba wpisać
  krótszy), O, OU, L, S i C (dwie litery). Nazwa kontrolera domeny (pełna, krótka i nazwa obiektu) albo domeny jest
  odrzucana.
- **Klucz** RSA o rozmiarze z szablonu (co najmniej 2048 bitów) powstaje dopiero przy wykonaniu planu.
- **Hasło** wpisujesz dwa razy (co najmniej 12 drukowalnych znaków ASCII bez spacji, jak w rozdziale 19). Program nigdy go nie
  pokazuje, nie zapisuje i nie dołącza do podglądu, skryptu ani dziennika.
- **Plik `.pfx`** wskazujesz sam. Zawiera klucz, certyfikat i łańcuch urzędu z AD; przyjazna nazwa to CN; szyfrowanie
  AES-256, a 3DES tylko dla starych programów (z ostrzeżeniem). Istniejący plik o tej nazwie dostaje dopisek
  `.bak_<czas>` (rozdział 18.3). Zanim cokolwiek trafi do urzędu, program sprawdza ścieżkę i to, czy w folderze da się
  zapisać plik.

### 25.5 Podgląd, wysłanie i wyniki

*Podgląd i wysłanie…* pokazuje urząd, szablon, nazwy, klucz i plik; *Wykonaj* nie jest przyciskiem domyślnym, więc
Enter nie wysyła, a nazwę z gwiazdką trzeba przepisać. Przed pierwszym wywołaniem urzędu program sprawdza, czy urząd
jest osiągalny, rolę *Żądanie certyfikatów*, żądanie albo nazwy, dopasowanie szablonu, hasło i ścieżkę. Odpowiednik
PowerShell to `certreq -submit -config … -attrib "CertificateTemplate:<nazwa>"` (dla serwera także plik INF dla
`certreq -new`; `certreq` zostawia klucz w magazynie Windows i nie tworzy `.pfx`).

| Odpowiedź urzędu | Z pliku żądania | Dla serwera |
|---|---|---|
| certyfikat wystawiony | sukces; *Zapisz certyfikat…* (gdy odpowiedź nie ma certyfikatu, program pobiera go raz po identyfikatorze) | certyfikat musi pasować do nowego klucza; zapisany `.pfx`; klucz wyczyszczony. Gdy certyfikat nie wraca albo nie pasuje, pliku nie ma: odwołaj certyfikat |
| żądanie czeka na zatwierdzenie | sukces; *Otwórz w bazie urzędu* | niepowodzenie: klucz przepada; odrzuć żądanie w bazie urzędu (szablony z zatwierdzaniem są odmawiane, więc to tylko zasada urzędu) |
| odmowa albo błąd | komunikat urzędu | jak obok; klucz wyczyszczony |
| brak odpowiedzi | urząd mógł wystawić certyfikat – sprawdź w bazie urzędu | jak obok; jeśli wystawił, odwołaj certyfikat |
| plik niezapisany | – | zaszyfrowane bajty pliku zostają w pamięci: *Zapisz plik .pfx ponownie…* |

Wynik stoi nad formularzem, z przyciskami *Zapisz certyfikat…*, *Zapisz plik .pfx ponownie…*, *Otwórz w bazie urzędu*,
*Otwórz folder* i *Nowe żądanie*.

**Niezapisany `.pfx`** jest jedyną kopią klucza. Okno *Certyfikaty* pyta przed zamknięciem, czy go porzucić; rozłączenie,
zmiana kontrolera domeny i ponowne połączenie go nie usuwają, dopóki okno jest otwarte. Tak samo pyta zamykane okno
połączenia i *Zakończ program*. Po porzuceniu pliku bajty przepadają, a certyfikat trzeba odwołać i wystawić od nowa.

**Dziennik sesji** ma urząd, obiekt usługi rejestracji, akcję, szablon, identyfikator żądania, stan i numer seryjny –
bez nazw z żądania i bez ścieżek. **Cofnięcie:** certyfikat wystawiony → odwołanie (*nieokreślony*), żądanie oczekujące →
odrzucenie.

### 25.6 Zapisz certyfikat

*Zapisz certyfikat…* jest w wyniku strony i na stronie *W bazie urzędu* przy wystawionym certyfikacie. Zapisuje do
pliku, który wskażesz: `.pem` (certyfikat i łańcuch), `.p7b` (certyfikat i łańcuch) albo `.cer` (sam certyfikat).
Łańcuch pochodzi z certyfikatów urzędów w AD – niczego nie pobiera się z sieci; gdy AD nie ma całego łańcucha, strona to
mówi. To Twój eksport, a nie akcja planu zmian: zapisuje tylko wskazany plik i nigdy klucza.

### 25.7 Przygotowanie szablonów

Dla zespołu, który administruje AD CS (program niczego w szablonach nie zmienia):

- szablon z nazwą podmiotu *Dostarcz w żądaniu* i tylko z przeznaczeniem, które nie loguje – dla serwera
  *Uwierzytelnianie serwera*; bez *Uwierzytelniania klienta*, bez podpisów autoryzujących;
- dla rodzaju serwera: *Zezwalaj na eksportowanie klucza prywatnego* (wbudowany *Serwer sieci Web* tego nie ma – zrób
  jego kopię) i bez zatwierdzania przez menedżera certyfikatów; żądania z pliku mogą czekać na zatwierdzenie;
- prawo *Rejestruj* na szablonie dla osób, które wystawiają, i rola *Żądanie certyfikatów* na urzędzie (rozdział 23,
  punkt 5);
- szablon wystawiany przez urząd (*Szablon certyfikatu do wystawienia*).

### 25.8 Czego tu nie ma i co potwierdzi domena Windows

Późniejsze części P2b: klucz w magazynie Windows (dla siebie albo dla tego komputera), odnowienie, certyfikaty z
podpisem własnym, certyfikaty kontrolerów domeny (LDAPS, KDC) i szablony, które pozwalają się logować, rejestracja w
imieniu na karty inteligentne, pliki żądań PKCS#7 i CMC, CEP/CES, przekazanie certyfikatu HTTPS usłudze Sternik
Watchdog, wejście z węzła urzędu, szablonu i konta, klucze ECDSA tworzone przez program, generowane hasło `.pfx`
i oczekujące żądania dla serwera.

Do potwierdzenia w domenie z urzędem przedsiębiorstwa (rozdział 24):

- urząd bierze podmiot i alternatywne nazwy z PKCS#10 wysłanego z `CertificateTemplate` (szablony w wersji 1 i nowszych);
- co robi z przeznaczeniem i innymi rozszerzeniami z żądania oraz jakie kody zwraca przy odmowie;
- zatwierdzenie czekającego żądania i *Zapisz certyfikat…*;
- pliki żądań z IIS, `certreq`, OpenSSL i urządzeń sieciowych;
- `.pfx` zaimportowany do IIS, a `.pem` i `.p7b` na serwerach, które ich używają;
- że łańcuch z AD jest kompletny i że DCOM działa z kontem Windows.
