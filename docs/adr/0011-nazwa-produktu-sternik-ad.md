[English](../en/adr/0011-product-name-sternik-ad.md) · **Polski**

# ADR-0011: Nazwa produktu – Sternik AD i Sternik Watchdog

- Status: **przyjęta** (2026-12-07). Decyzje właściciela projektu: nazwę **Sternik AD** dla programu w Windows
  właściciel wybrał 2026-12-02 (i sprawdził w sieci, czy nie koliduje z inną); potem przyjął wszystkie zalecane
  odpowiedzi na pytania RN-Q1–RN-Q10 notatki zakresu, a RN-Q11 (adres opiekuna pakietów Debiana) zostawił na razie bez
  zmian
- Data: 2026-12-07 (nazwa wybrana 2026-12-02)
- Zmiana: 2026-12-08, decyzja właściciela – wydanie ze zmianą nazwy to **1.0.0** (wersji 0.18.0 nie ma: „0.18.0” poniżej
  czytaj jako 1.0.0), a nic, co użytkownik widzi w wersji 1.0.0, nie nazywa programu ani usługi wcześniejszą nazwą.
  Wiersze przejściowe RN-D9 znikają przed tym wydaniem – te do wersji 1.0.0 i zdanie na końcu „Pobierz i uruchom”, które
  miało zostać na stałe; akapit pary `WATCHDOG-LINUX.md` podaje identyfikatory bez wcześniejszej nazwy, rozdział 8
  instrukcji PowerShell podaje tylko nową nazwę hosta, a stare kotwice RN-D13 znikają razem ze starymi nazwami
  nagłówków. To, co zapisała instalacja – przedrostek tematu `[AD Watchdog]`, nazwa instancji, wpisy historii
  konfiguracji, opis użytkownika systemowego – jest podawane jako zapisana wartość, a pierwsze wiersze komentarza trzech
  plików konfiguracji pakietów (conffiles) zostają bez zmian, bajt w bajt (RN-D12). Decyzja obejmuje teksty pakietów,
  więc `admng-openwec` też nie czeka na następną przebudowę (RN-Q9): wersja 1.0.0 buduje go jako rewizję 2 Debiana, z
  tekstami, które podają nazwę Sternik Watchdog. Historia zachowuje stare nazwy
  ([rename-sternik-ad.md](../dev/rename-sternik-ad.md), decyzja właściciela pod RN-D9)
- Dotyczy: wszystkie nazwy, które widzi użytkownik albo czytelnik – okna i komunikaty programu, powiadomienia i
  dzienniki usługi, opisy pakietów Debiana, dokumentacja; identyfikatory się nie zmieniają (decyzja 4)
- Notatka zakresu: [`docs/dev/rename-sternik-ad.md`](../dev/rename-sternik-ad.md) (spis starych nazw, decyzje
  RN-D1–RN-D17, jednostki zmiany nazwy RN-U1–RN-U11, ryzyka; wiążąca dla zmiany nazwy); zasada dla nowych tekstów to
  punkt *Naming* w [`CLAUDE.md`](../../CLAUDE.md)

## Kontekst

Do wersji 0.17.0 program w Windows nazywał się w oknach i dokumentach „AD Manager”, a niektóre teksty nazywały go
nazwą repozytorium, „AD_MNG” (e-mail z alertem pisze „W AD_MNG: Narzędzia → Watchdog → …”). Usługa na Linuksie była w
pakietach i dokumentach „AdMng Watchdog”, a we własnych powiadomieniach „AD Watchdog” (domyślny przedrostek tematu
`[AD Watchdog]`, nazwa instancji, karty Teams). Tytuł głównego okna nie był nazwą produktu, tylko nazwą przystawki
Microsoftu, „Użytkownicy i komputery usługi Active Directory”.

Program miał więc trzy nazwy i usługa trzy, z czego jedna bliska komercyjnemu „ManageEngine ADManager Plus”, a tytuł
okna ukrywał produkt w Alt+Tab, na pasku zadań i na zrzutach ekranu, a do tego mógł uchodzić za przystawkę – czego
zaplanowany wpis w Microsoft Store mieć nie może ([microsoft-store.md](../dev/microsoft-store.md), jego decyzje D25 i
D29). 2026-12-02 właściciel wybrał nazwę produktu **Sternik AD**, także dla wpisu w Sklepie.

Notatka zakresu naliczyła około 1500 miejsc ze starą nazwą w mniej więcej 320 plikach poza historią i wiele
identyfikatorów, na których polegają instalacje, zapisane dane, skrypty i inne systemy: plik `AdMng.exe` i folder
ustawień `%APPDATA%\AdMng`, formaty eksportu i schowka, klucze i cele, które chronią zapisane sekrety, pakiety Debiana
z plikami konfiguracyjnymi, które administratorzy edytują, konto usługi i obiekty GPO w katalogach klientów, adresy API,
nagłówki poczty. Zmiana nazwy musi zmienić to, co widać, i nie zepsuć żadnej z tych rzeczy.

## Decyzja

1. **Nazwy wyświetlane (RN-D1).** Program to **Sternik AD** w obu językach, usługa to **Sternik Watchdog** (RN-Q1).
   Krótkie formy w kontekście zostają jak dotąd: „Watchdog” dla zakładki, polecenia menu *Narzędzia → Watchdog* i
   „Watchdog” w tekście ciągłym. Samo „Sternik” nie jest nazwą, a „Sternik AD” nigdy nie jest skracany. Okno PowerShell
   to „okno PowerShell programu Sternik AD”, a jego host – „Sternik AD PowerShell”. `AD_MNG` to wyłącznie nazwa
   repozytorium, nigdy programu. Tytuły okien kończą się nazwą produktu zamiast „Użytkownicy i komputery usługi Active
   Directory”: `contoso.com – CONTOSO\anna – Sternik AD`, bez połączenia „Sternik AD” (RN-D5, RN-Q2).
2. **Postać identyfikatora (RN-D2).** Tam, gdzie nazwa nie może mieć spacji: `SternikAD` (agent użytkownika programu
   przy pobieraniu szablonów administracyjnych zmienia się na `SternikAD/1.0`; tę postać dostaną też nazwy plików albo
   pakietów, które wybierze notatka o Sklepie); w adresach URL małe litery z łącznikiem, `sternik-ad`. Żaden istniejący
   identyfikator nie zmienia się na tę postać (decyzja 4). Agent użytkownika usługi przy wysyłkach do Teams i webhooków,
   `AdMng-Watchdog/{wersja}`, zostaje: proxy klientów, Teams Workflows i odbiorniki SIEM mogą go dopasowywać.
3. **Gramatyka polska (RN-D3).** „Sternik” to zwykły polski rzeczownik i się odmienia; „AD” nie odmienia się nigdy:

   | Przypadek | Forma | Przykład |
   |---|---|---|
   | mianownik | Sternik AD | Sternik AD działa tylko w Windows. |
   | dopełniacz | Sternika AD | do zamknięcia Sternika AD |
   | celownik | Sternikowi AD | (rzadko) |
   | biernik (rzeczownik osobowy: = dopełniacz) | Sternika AD | Uruchom Sternika AD bez „Uruchom jako administrator”. |
   | narzędnik | Sternikiem AD | połączenie ze Sternikiem AD |
   | miejscownik | nigdy *w Sterniku AD* – piszemy *w programie Sternik AD* | Dzienniki zdarzeń można czytać tylko w programie Sternik AD uruchomionym w Windows. |

   „Sternik Watchdog” się nie odmienia; przypadek niesie rzeczownik nadrzędny: *usługa Sternik Watchdog, usługi Sternik
   Watchdog, w usłudze Sternik Watchdog, przez usługę Sternik Watchdog*. Polskie teksty przepisuje się, czytając je,
   nigdy przez wyszukiwanie i zamianę.
4. **Co zostaje (RN-D4).** Nazwa zmienia się tylko w tekście; każdy identyfikator zachowuje dawną postać:

   | Zostaje | Dlaczego |
   |---|---|
   | przestrzenie nazw, nazwy projektów i zestawów `AdMng.*`, `AdMng.slnx`, nazwy kluczy resx, nazwy elementów XAML, adresy pack `/AdMng;component/…` | użytkownik ich nie widzi; zmiana dotknęłaby każdego pliku i każdej otwartej gałęzi |
   | `AdMng.exe` | reguły AppLocker i WDAC, reguły zapory, przypięte skróty, skrypty, kroki testu dymnego w CI, alias pakietu ze Sklepu |
   | `%APPDATA%\AdMng` i nazwy jego plików | istniejące ustawienia, profile połączeń, zapisane widoki i dziennik Korespondencji muszą działać dalej |
   | nazwy plików: archiwum wydania `AdMng-<wersja>-win-x64.zip`, artefakt CI `AdMng-win-x64`, domyślne nazwy zapisu `admng-problem-report-<czas>.txt`, `admng-<czas>.ps1` i `AdMng-settings-<data>.json`; nowa domyślna nazwa, która potrzebuje przedrostka programu, zaczyna się od `AdMng-` (RN-D7, RN-Q5) | odnośniki do pobrania, skrypty i instrukcje wsparcia je znajdują |
   | formaty zapisane albo wymieniane: formaty eksportu `AdMng.Views`, `AdMng.Filters`, `AdMng.MessageTemplates`, `AdMng.CorrespondenceTemplates`, `AdMng.Settings`; formaty schowka `AdMng.*`; nagłówek dziennika Korespondencji i jego entropia DPAPI; nazwa aplikacji Data Protection, cel sekretów i dane powiązane usługi; domena Content-ID `@admng`; właściwości MAPI `AdMngCampaign` / `AdMngKeys`; dysk PowerShell `ADMNG`; zmienne środowiskowe `ADMNG_*`; nazwy folderów tymczasowych, zadań i subskrypcji WEC; wstawka `*.admng-*.tmp`; plik towarzyszący kopii GPO `admng.json` | zmiana uniemożliwia odczyt już zapisanych danych albo psuje system, który dopasowuje nazwę |
   | nazwy poleceń PowerShell `…-Adm…` i nazwy typów `AdMng.*` | nawyki, przewodnik, wynik `Get-Member` |
   | pakiety Debiana `admng-watchdog` i `admng-openwec`, ich użytkownicy i grupy systemowe, jednostki systemd, ścieżki (`/etc/admng-watchdog`, `/var/lib/admng-watchdog`), polecenia `admng-watchdog` i `admng-watchdog-keytab`, identyfikator w journald | ścieżka aktualizacji apt, monitoring, reguły sudo, uprawnienia do keytabu |
   | **pliki konfiguracyjne pakietów, co do bajtu** – ich komentarze zachowują „AdMng Watchdog” | gdy w pakiecie zmienia się plik konfiguracyjny, który administrator edytował, dpkg pyta o niego przy aktualizacji; aktualizacje bez interakcji się nie udają, a `unattended-upgrades` pomija pakiet (RN-D12) |
   | konto usługi `ADMNG-WD$`, grupy ról `AdMng-Watchdog-Admins` / `-Viewers`, nazwy GPO `AdMng - WEF`, `AdMng - inspekcja DC`, `AdMng - ograniczenia konta Watchdog`, przykładowy host `admng-wd.contoso.com` | obiekty w katalogach klientów, skonfigurowane przez SID albo wskazywane nazwą |
   | adresy API, nagłówki `X-AdMng-*` w API i w poczcie, agent użytkownika usługi `AdMng-Watchdog/{wersja}` | zgodność między wersjami; reguły poczty i transportu, listy dozwolonych w proxy |
   | przedrostek tematu `[AD Watchdog]` i nazwa instancji zapisane przez instalacje skonfigurowane przed zmianą nazwy | reguły Outlooka i Exchange oraz monitoring je dopasowują; dopiero nowe instalacje dostają `[Sternik Watchdog]` (RN-D10) |
   | nazwa repozytorium `AD_MNG`, właściciel praw autorskich „AD_MNG contributors” (RN-Q4) | odnośniki, odznaki i projekt podpisywania; zmiana nazwy repozytorium to osobna decyzja |
   | historia: informacje o wydaniach `docs/releases/v*.md`, ADR 0001–0010, notatki projektowe, para `RESEARCH.md`, dawne wpisy changelogu Debiana, komentarze SQL zastosowanych migracji, tytuły opublikowanych wydań na GitHubie | historia zostaje tak, jak ją napisano |

## Konsekwencje

- **Jedno wydanie.** Wszystkie jednostki zmiany nazwy trafiają do kodu przed wydaniem 0.18.0; żadne wydanie nie wychodzi
  z nazwą zmienioną w połowie (RN-D16). Kontrola nazw w `tools/docs/check_docs.py` z plikiem wyjątków (RN-U10)
  zatrzymuje potem `tools/release/release.sh check` i zadanie CI `checks`, gdy stara nazwa pojawi się poza dozwolonymi
  miejscami – także nazwa rozdzielona końcem wiersza i `AD_MNG` użyte jako nazwa programu; tytułu okna pilnują testy, bo
  żadne wyszukiwanie starych nazw go nie znajduje.
- **Wiersze przejściowe (RN-D9, RN-Q8).** „Sternik AD (dawniej AD Manager)” / „Sternik AD (formerly AD Manager)” i to
  samo dla usługi stoją pod banerem README, w oknie *O programie*, na początku przewodników Watchdoga i w długim opisie
  pakietu Debiana do wersji 1.0.0, ale nie krócej niż do 2027-03-01. Na stałe: jedno zdanie na końcu „Pobierz i
  uruchom” w parze README, akapit pary `WATCHDOG-LINUX.md` o zachowanych nazwach, uwaga o zapisanym przedrostku w parze
  `WATCHDOG.md` i wiersz w `docs/dev/README.md`, że notatki pisane przed 0.18.0 używają starych nazw.
- **Instalacje Watchdoga zachowują to, co zapisały (RN-D10, RN-Q3).** Nowe wartości domyślne to „Sternik Watchdog”
  i „[Sternik Watchdog]”; instalacje, które zapisały konfigurację, zachowują „AD Watchdog” i „[AD Watchdog]”, dopóki
  administrator ich nie zmieni – w zakładce Watchdog (dwa pola, RN-U5) albo przez API. Teksty powiadomień, które
  nazywają instalację, biorą jej skonfigurowaną nazwę instancji, więc jedna instalacja nie miesza dwóch nazw.
- **Zespoły bezpieczeństwa.** Nazwa hosta PowerShell w polu „Host Name” zdarzenia 4103 (rejestrowanie modułów) zmienia
  się z „AD Manager PowerShell” na „Sternik AD PowerShell”; zapytania SIEM oparte na starej wartości trzeba poprawić.
  Mówią o tym informacje o wydaniu, a rozdział 8 przewodnika PowerShell podaje obie wartości do wersji 1.0.0 (RN-D15).
  Skrypty, które szukają głównego okna po starym tytule, muszą szukać „Sternik AD” albo nazwy procesu `AdMng.exe`.
- **Właściwości plików (RN-D6).** `Product` to „Sternik AD” dla każdego zestawu i „Sternik Watchdog” dla projektów,
  które trafiają tylko do pakietu Debiana; `AdMng.exe` ma opis pliku „Sternik AD”, więc tak pokazuje go Menedżer zadań.
  CI sprawdza obie wartości, a ustawia się je przed pierwszym podpisanym wydaniem, żeby reguły wydawcy AppLocker
  zrobione z podpisanych plików nazywały ostateczny produkt; SignPath Foundation dowiaduje się o nowej nazwie wcześniej
  (zadanie właściciela).
- **Tytuły wydań (RN-D8).** Nowe wydania mają tytuł „Sternik AD X.Y.Z”; opublikowane zachowują „AD Manager X.Y.Z”, a
  przepływ wydania nadaje tytuł tylko wtedy, gdy tworzy wydanie.
- **Dwie nazwy jednej rzeczy w kilku miejscach.** `apt show admng-watchdog` mówi „Sternik Watchdog”, a pakiet, ścieżki i
  komentarze plików konfiguracyjnych – `admng-` / „AdMng Watchdog”; wyjaśnia to przewodnik `WATCHDOG-LINUX.md`. To
  przyjęta cena aktualizacji bez pakietu przejściowego.
- **Poza tą decyzją:** nowa ikona (RN-Q6 – obecna nie ma tekstu), nazwa repozytorium (RN-Q4), adres opiekuna pakietów
  Debiana (RN-Q11, na razie bez zmian), teksty `admng-openwec`, które czekają na jego następną przebudowę (RN-Q9; zmiana:
  przebudowany w wersji 1.0.0), oraz
  tożsamość i treść wpisu w Sklepie ([microsoft-store.md](../dev/microsoft-store.md)).

## Rozważone alternatywy

- **Zmiana identyfikatorów razem z nazwą** (`SternikAD.exe`, nowy folder ustawień, pakiety `sternik-watchdog`,
  przestrzenie nazw) – odrzucona: zgubiłaby ustawienia, profile i dziennik Korespondencji, zepsułaby reguły AppLocker,
  skrypty i zapisane sekrety, a wymagałaby pakietów przejściowych i przeniesienia każdej ścieżki, użytkownika i
  jednostki; tych nazw nikt nie widzi.
- **„Sternik AD Watchdog” dla usługi** – nazwa dłuższa, a samo „Watchdog” nazywa ją już w zakładce, w menu, w grupach
  ról i w pakiecie (RN-Q1).
- **Przeniesienie zapisanego przedrostka tematu na nową nazwę** – odrzucone: cicha zmiana tematu e-maili zepsułaby
  reguły poczty i monitoring, które dopasowują „[AD Watchdog]” (RN-D10).
- **Druga kopia archiwum wydania pod nową nazwą** – odrzucona: podwójny rozmiar, dwie sumy kontrolne jednej kompilacji i
  dwie nazwy jednego pliku (RN-D7).
