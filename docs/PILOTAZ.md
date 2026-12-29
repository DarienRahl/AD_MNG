[English](en/PILOT.md) · **Polski**

# Pilotaż Sternika AD – lista kontrolna

Prawie wszystko, co Sternik AD potrafi, sprawdzono testami na fałszywym katalogu, laboratorium Samba i w testach
interfejsu na Windows. **Nie sprawdzono jeszcze tego, co wymaga prawdziwego Windows Server AD**: kontrolerów Windows,
GPMC i klientów stosujących zasady grupy, dzienników zdarzeń czytanych przez RPC, zdalnych akcji, urzędów certyfikacji
(AD CS), klasycznego Outlooka i Exchange. Ten dokument prowadzi przez pilotaż: przygotowanie, sprawdzenie gotowości,
scenariusze z oczekiwanym wynikiem i sposób zgłaszania problemów. Szczegółowe listy usługi Sternik Watchdog i
Korespondencji są w ich instrukcjach (odnośniki niżej) – tu ich nie powtarzamy.

> Zacznijcie od **domeny testowej** albo konta z ograniczonymi uprawnieniami. Każda zmiana w AD i SYSVOL przechodzi przez
> podgląd planu zmian z możliwością cofnięcia, ale pilotaż ma dopiero potwierdzić zgodność z narzędziami Microsoftu.

---

## 1. Środowisko

| Element | Zalecenie |
|---|---|
| Kontrolery domeny | co najmniej dwa: Windows Server 2025 i Windows Server 2022 (różne poziomy funkcjonalne do sprawdzenia), jeden z nich emulator PDC |
| Stacja administratora | Windows 11 24H2/25H2, konto z uprawnieniami do OU testowej (osobno: konto helpdesku z ograniczonymi uprawnieniami) |
| Komputery testowe | stacja Windows 11 i serwer członkowski w OU testowej – do zdalnych akcji, zasad grupy i dzienników zdarzeń |
| Sternik Watchdog (opcjonalnie) | Debian 13 według [WATCHDOG-LINUX.md](WATCHDOG-LINUX.md) |
| Korespondencja (opcjonalnie) | klasyczny Outlook z profilem Exchange (lokalny lub Exchange Online) |
| Usługi certyfikatów (opcjonalnie, P1, P2a + P4a) | AD CS z urzędem głównym i urzędem przedsiębiorstwa wystawiającym, listy CRL publikowane w AD i pod adresem HTTP; celowo podatne kopie szablonów tylko w domenie testowej (przepis laboratorium: [WATCHDOG-LINUX.md, 1.7](WATCHDOG-LINUX.md#17-urząd-certyfikacji-w-laboratorium-opcjonalnie)); do wystawiania: szablon do podpisu i szablon agenta rejestracji, certyfikat agenta dla operatora testowego, ograniczenia agentów rejestracji, jeden operator z rolą urzędnika i jeden bez niej, stacja z RSAT i bez, Windows Server 2016 do pliku `.pfx` z 3DES, program do podpisu organizacji ([CERTYFIKATY.md, rozdziały 23 i 24](CERTYFIKATY.md#23-przygotowanie-urzędu--dla-zespołu-który-administruje-ad-cs)) |
| Czytnik kart (opcjonalnie) | Elatec TWN4 MultiTech w trybie emulacji klawiatury na stacji administratora, kilkanaście kart MIFARE Classic 1K (część z wydrukowanym numerem) i – jeśli jest – podgląd numerów, które przechowuje system kontroli dostępu; do *Znajdź właściciela karty* kilka osób, których karty inny system zapisał w katalogu (w testowym AD właściciela: w `uLLegPracCSN`) |
| Narzędzia do porównań | GPMC, `gpresult /h`, `secedit`, LockoutStatus i EventCombMT, Podgląd zdarzeń, ADUC/ADAC, PowerShell `ActiveDirectory` i `GroupPolicy`; dla PKI: `pkiview.msc`, `certtmpl.msc`, `certlm.msc`, `certutil`, Certipy (`certipy find -vulnerable`) i Locksmith |

Pliki Sternika AD nie są jeszcze podpisane cyfrowo: SmartScreen, AppLocker albo WDAC mogą zablokować `AdMng.exe` –
na czas pilotażu potrzebny jest wyjątek dla folderu programu albo skrótu pliku (`SHA256SUMS.txt` z wydania).

## 2. Przygotowanie i gotowość

1. Na kontrolerach i komputerach testowych włączcie to, czego potrzebują funkcje (szczegóły w instrukcjach):
   - zdalne akcje – WinRM ([KOMPUTERY.md, rozdział 5](KOMPUTERY.md#5-włączenie-winrm-na-komputerach-zasadą-grupy));
   - dzienniki zdarzeń – grupa reguł zapory *Zdalne zarządzanie dziennikiem zdarzeń*, konto operatora w grupie
     *Czytelnicy dziennika zdarzeń*, inspekcja na DC ([DZIENNIKI-ZDARZEN.md, rozdział 2](DZIENNIKI-ZDARZEN.md#2-wymagania)).
2. Uruchomcie **Narzędzia → Sprawdź gotowość środowiska…** – najpierw *Szybkie*, potem *Pełne sprawdzenie* z
   komputerem testowym. Każdy błąd i ostrzeżenie ma podpowiedź, co zrobić. Zapiszcie raport (HTML) jako punkt wyjścia.
3. Zanotujcie wersję Sternika AD (prawy dolny róg) i wersje systemów.

## 3. Scenariusze

Wpisujcie wynik w tabeli z rozdziału 5. *Porównaj z* – narzędzie Microsoftu, z którym wynik ma się zgadzać.

### 3.1 Codzienna praca (fazy 1–3)

| # | Scenariusz | Oczekiwany wynik | Porównaj z |
|---|---|---|---|
| A1 | Połączenie bieżącym kontem i innym kontem (Kerberos, podpisywanie i szyfrowanie; LDAPS) | połączenie bez ostrzeżeń, w pasku stanu DC i sposób zabezpieczenia | – |
| A2 | Duże OU (10 000+ obiektów), przewijanie, wyszukiwanie w trakcie pisania | pierwsza strona < 300 ms w LAN, okno nie zamarza | ADUC |
| A3 | Karty właściwości użytkownika, grupy, komputera (kraj, godziny logowania, wygasanie konta, zakres grupy) | te same wartości co w ADUC | ADUC |
| A4 | Konto helpdesku: pola bez uprawnień | pola tylko do odczytu, zrozumiałe komunikaty (odmowa dostępu, zasady haseł) | ADUC |
| A5 | Edycja zbiorcza 50 kont z podglądem, wykonaniem i *Cofnij* | zmiany jak w podglądzie, cofnięcie przywraca stan | PowerShell |
| A6 | Kosz AD: usunięcie i przywrócenie konta i OU z poddrzewem | obiekty i członkostwa wracają | ADAC |
| A7 | „Żadnych danych katalogu na dysku”: po pracy przejrzyjcie `%APPDATA%\AdMng` i `%TEMP%` | tylko ustawienia (profile bez haseł, definicje widoków, szablony wiadomości i ich obrazki) i dziennik Korespondencji (skróty adresów, czasy, tematy) | – |
| A8 | *Wiele kont…* w OU testowej: wklejenie z Excela ok. 20 wierszy (*Telefon komórkowy, Imię, Nazwisko, Dział, E-mail*), profil *Konta numerowane (kd201…)*, sufiks UPN, grupa; *Sprawdzenie*, *Podgląd*, *Wykonaj*, *Kopiuj tabelę z hasłami…*; logowanie jednym kontem na stacji testowej; na koniec *Cofnij* | numery od pierwszego wolnego, UPN i atrybuty jak w kroku *Sprawdzenie*, konta włączone z wymuszoną zmianą hasła i członkostwem; pierwsze logowanie wymusza zmianę hasła; cofnięcie usuwa wszystkie utworzone konta (przy włączonym Koszu AD trafiają do Kosza) | ADUC, `Get-ADUser -Properties *` |
| A9 | Ten sam arkusz w kreatorze otwartym kontem z delegowanym tworzeniem kont w OU, ale bez prawa resetu hasła | wykonanie zatrzymuje się po pierwszym koncie (*Wstrzymano po pierwszym koncie…*), konto zostaje wyłączone i bez grup, pozostałe wiersze niewykonane | ADUC |
| A10 | Zamknięcie okna w trakcie wykonania: edytor zbiorczy z 300 obiektami (np. opis), trzy razy – *Zatrzymaj i zamknij*, *Zamknij i kontynuuj w tle*, *Nie zamykaj*; potem okno główne zamknięte, gdy wykonanie trwa w tle, i *Rozłącz*, gdy trwa w tle | *Zatrzymaj i zamknij*: obiekt w toku dokończony, okno zamyka się po końcu, potem żółte powiadomienie okna głównego „Wykonywanie „…” w domenie … zatrzymano: wykonano N z 300 obiektów, niepowodzenia: 0, …” (przy niepowodzeniach zamiast niego okno z przyczynami; powiadomienia edytora z liczbami nie ma); *w tle*: okno znika od razu, wiersz na liście operacji w tle dochodzi do końca, powiadomienie okna głównego (niepowodzenia – okno z przyczynami); *Nie zamykaj*: nic się nie zmienia; okno główne pyta raz, wymienia wykonanie w tle, nie proponuje tła i zamyka się po końcu obiektów w toku; *Rozłącz* czeka na ich koniec; każda zmiana w dzienniku sesji | dziennik sesji, `Get-ADUser -Properties description` |
| A11 | Kosz AD: przywrócenie dwóch obiektów kontem, któremu kontroler odmówi jednego z nich; w trakcie *Zatrzymaj* w wierszu stanu, potem zamknięcie okna; drugi raz zamknięcie okna z *Zatrzymaj i zamknij*, gdy przywracanie właśnie się kończy | bez pytania (zatrzymanie było wcześniej), okno zamyka się po końcu przywracania; dopiero po jego zamknięciu okno główne pokazuje okno z niepowodzeniami (domena, obiekt i przyczyna, zdanie o dzienniku sesji) – nie znika razem z zamkniętym oknem; za drugim razem okno zamyka się po ponownym odczycie listy, a wynik podaje okno główne | dziennik sesji, ADAC |
| A12 | Przypisywanie kart (tylko z czytnikiem kart): zaznaczonych 11 użytkowników OU testowej – 10 bez karty i jeden, który ma już kartę w `serialNumber`, zapisaną tak, jak zapisuje ją system kontroli dostępu – *Przypisz karty…*; sprawdzenie czytnika dowolną kartą zeskanowaną dwa razy, potem *Porównaj z zapisaną kartą* dla osoby z kartą, *Użyj tego formatu*, *Potwierdź i zacznij*; potem 10 kart jedna po drugiej; *Podgląd*, *Wykonaj*; porównanie zapisanych wartości z systemem kontroli dostępu i z numerami wydrukowanymi na kartach | oba odczyty dają ten sam tekst, a wśród odczytań jest wydrukowany numer; *Porównaj* wymienia ustawienie, które odtwarza zapisaną wartość; każdy skan daje dźwięk programu i przechodzi do następnej osoby, wiersz *Ostatnia* nazywa kartę i osobę; podgląd ma 10 zmian, zapisane wartości są w formacie systemu kontroli dostępu | system kontroli dostępu, `Get-ADUser -Properties serialNumber` |
| A13 | Sprawdzanie duplikatów: w *Edytorze atrybutów* zapisanie numeru jednej karty na koncie testowym dziesiętnie w odwróconej kolejności (`3283263748` dla `04A1B2C3`), a drugiej karty na drugim koncie małymi literami z dwukropkami (`0b:b2:c3:d4`); w nowym przejściu zeskanowanie tych dwóch kart dla innych osób; *Podgląd* | oba wiersze mają stan *W użyciu* z właścicielem, zapisaną wartością i odczytaniem (*dziesiętnie, odwrócona kolejność bajtów*; *szesnastkowo*); podgląd pokazuje oba jako błędy i nic dla nich nie zapisuje | `Get-ADUser -LDAPFilter '(serialNumber=*)' -Properties serialNumber` |
| A14 | Poprawki: *Cofnij ostatni skan* (Ctrl+Z) dwa razy z rzędu; karta przytrzymana przy czytniku przez kilka sekund; skan, gdy na wierzchu jest arkusz właściwości innego użytkownika z kursorem w polu *Opis*; na kroku *Podgląd* skan przy fokusie na *Wykonaj* | Cofnij zdejmuje dwie ostatnie karty i ustawia ich osobę znów jako bieżącą; powtórzone odczyty są pomijane z *Ta sama karta ponownie – pominięto* i bez dźwięku; pole arkusza właściwości wraca do poprzedniego tekstu, *OK* nie zostaje naciśnięte, nic nie jest zapisane, a okno z kartami wychodzi na wierzch z dźwiękiem uwagi i *Karta została odczytana do okna „…” i nie została użyta. Pole zostało przywrócone*; na *Podglądzie* nic nie zostaje wykonane, a okno mówi *Karta została odczytana, gdy okno nie było gotowe – nie została użyta. Wróć, aby przypisać więcej kart* | dziennik sesji |
| A15 | Po A12: *Cofnij* w wynikach; wcześniej inny operator dodaje drugą wartość jednej z 10 osób | 10 kart zostaje zdjętych; u osoby z wartością innego operatora znika tylko karta, a dodana wartość zostaje | `Get-ADUser -Properties serialNumber`, dziennik sesji |
| A16 | Przejście przez pulpit zdalny (czytnik przy komputerze lokalnym, program w sesji zdalnej): *Sprawdź czytnik…*, potem 5 kart | zapisz *Największy odstęp* ze sprawdzenia; z odstępem, którego nauczyło się sprawdzenie, skany nie mają uwagi *Wpisano ręcznie* – jeśli mają, zapisz to | – |
| A17 | Największa dostępna domena: *Przypisz karty…* dla jednego użytkownika; zmierzenie czasu *Odczytywanie kart już przypisanych (serialNumber)* w wierszu stanu i skanowanie w jego trakcie | odczyt się kończy (zapisz czas i liczbę); skany w tym czasie mają stan *Sprawdzanie…* i po jego końcu stają się *Zeskanowano* albo *W użyciu*; okno nie zamarza | – |
| A18 | Wyszukiwanie właściciela karty (tylko z czytnikiem kart; w testowym AD właściciela numery kart są w `uLLegPracCSN`): *Narzędzia → Znajdź właściciela karty…* (Ctrl+Shift+K); ⚙ → *Szukaj także w* `uLLegPracCSN` (atrybut karty zostaje `serialNumber`), *Zastosuj*; zeskanowanie kart trzech osób, których numery są w `uLLegPracCSN`, jednej karty, której nikt nie ma (potem *Przeszukaj wszystkie zapisane wartości*), i jeszcze raz jednej z trzech kart – wpisanej numerem wydrukowanym na karcie; jeśli *Szukaj także w* nie oferuje `uLLegPracCSN`, zapisz jego składnię z *Edytora atrybutów* ([KARTY.md, rozdział 12](KARTY.md#12-atrybuty-kart-i-ich-formaty)) | *Przeszukiwane atrybuty: serialNumber, uLLegPracCSN*; każda z trzech kart pokazuje swoją osobę – zdjęcie, nazwisko, nazwę logowania, dział, stan konta – z wierszem karty `uLLegPracCSN = … (…)` i dźwiękiem przyjęcia (dwa dźwięki przy koncie wyłączonym, zablokowanym albo wygasłym); *Przypisz nową kartę…* jest niedostępne z powodem *Karta została znaleziona w atrybucie uLLegPracCSN; przypisywanie kart zapisuje atrybut serialNumber – stara karta zostałaby w uLLegPracCSN*; karta, której nikt nie ma: *Nikt w domenie … nie ma tej karty w atrybutach: serialNumber, uLLegPracCSN*, niski dźwięk, *Co zostało sprawdzone* wymienia numery, a *Przeszukaj wszystkie zapisane wartości* kończy się tą samą odpowiedzią; wpisany numer znajduje tę samą osobę, gdy wydrukowany numer jest jedną z postaci numeru karty z [KARTY.md, rozdział 4](KARTY.md#4-numer-wydrukowany-na-karcie) (inaczej zapisz, co jest wydrukowane), a *Ostatnie wyszukiwania* oznaczają go *Wpisano ręcznie* | *Edytor atrybutów* (`uLLegPracCSN` trzech osób), system kontroli dostępu |
| A19 | *Użyj tego formatu* z wyniku (tylko z czytnikiem kart; OU testowa): na koncie testowym zapisanie karty tak, jak zapisuje ją system kontroli dostępu, w atrybucie, który zapisuje *Przypisz karty…*, i w formacie innym niż format programu (np. dziesiętnie w odwróconej kolejności `3283263748` w `serialNumber`, gdy program zapisuje szesnastkowo); w *Znajdź właściciela karty* zeskanowanie tej karty i *Użyj tego formatu przy przypisywaniu kart*; potem *Przypisz karty…* dla drugiego konta testowego bez karty – jedna nowa karta, *Podgląd*, *Wykonaj* – i zeskanowanie tej nowej karty w *Znajdź właściciela karty* | wynik mówi *Zapisano jako Dziesiętnie, Odwrócona, bez zer wiodących* (albo format, którego używa system kontroli dostępu); po *Użyj tego formatu* przycisku już nie ma, a *Przypisz karty…* zaczyna się bez sprawdzenia czytnika; nowa karta jest zapisana w tym samym formacie co pierwsza; wyszukiwanie znajduje drugie konto z tym samym *Zapisano jako* i dźwiękiem przyjęcia | *Edytor atrybutów*, `Get-ADUser -Properties serialNumber` |
| A20 | Czas wyszukiwania w największej dostępnej domenie: atrybuty z A18; zeskanowanie karty, którą ktoś ma, i karty, której nikt nie ma, po trzy razy (między odczytami zabierz kartę), potem *Przeszukaj wszystkie zapisane wartości* dla drugiej; pytanie do administratora schematu, czy przeszukiwane atrybuty są indeksowane (bit 0 `searchFlags` – polecenie PowerShell w [KARTY.md, rozdział 12](KARTY.md#12-atrybuty-kart-i-ich-formaty)) | zapisz czas od skanu do odpowiedzi (cel: do 1 s), czy atrybuty są indeksowane, oraz czas i liczbę z *Odczytywanie zapisanych kart (…) – odczytano …*; okno nie zamarza, a nowy skan w trakcie wyszukiwania je zastępuje | – |
| A21 | Praca przy biurku (tylko z czytnikiem kart): *Znajdź właściciela karty* otwarte jako jedyne okno z kartami przez godzinę zwykłej pracy w oknie głównym; *Otwórz właściwości* jednego wyniku, potem skan, gdy ten arkusz właściwości jest na wierzchu z kursorem w polu *Opis*; jeśli przy biurku używa się menedżera haseł – jego automatyczne wpisanie hasła w oknie połączenia albo w *Resetuj hasło…*, gdy wyszukiwanie jest otwarte | pole arkusza właściwości wraca do poprzedniego tekstu, *OK* nie zostaje naciśnięte, nic nie jest zapisane; wyszukiwanie wychodzi na wierzch z dźwiękiem uwagi i *Karta została odczytana do okna „…” i nie została użyta. Pole zostało przywrócone*, a ta karta nie jest wyszukiwana – następny skan w oknie wyszukiwania już tak; automatycznie wpisany Enter jest zatrzymywany (*Sprawdź tamto okno – pole hasła nigdy nie jest odczytywane, więc nie zostało przywrócone*) – zapisz, czy to przeszkadza przy biurku (nie ma przełącznika, który wyłącza ochronę); wpisywanie ręczne w innych oknach działa jak zwykle | dziennik sesji |

**Zakładanie wielu kont – do potwierdzenia na kontrolerach Windows** (fałszywy katalog testów i laboratorium Samba z jedną
domeną w lesie tego nie rozstrzygną; szczegóły:
[ZAKLADANIE-KONT.md, rozdział 12](ZAKLADANIE-KONT.md#12-ograniczenia-i-pilotaż)):

- las z kilkoma domenami: unikalność UPN i adresów sprawdzana przez wykaz globalny kontrolera okna (*Unikalność UPN i
  adresów: cały las (wykaz globalny na …)*), *sprawdzone tylko w domenie*, gdy kontroler nie jest wykazem globalnym, i
  kontrola unikalności UPN w lesie, którą Windows wykonuje sam przy zapisie (błąd 0x21C8 → *UPN może być już używany w
  innej domenie lasu.*);
- unikalność nazwy obiektu w kontenerze dla różnych typów (np. grupa *Księgowość* obok jednostki *Księgowość*);
- konta komputerów: KB5020276 (dołączenie do przygotowanego konta przez osobę spoza administratorów) i KB5008102 (zasady
  znaku `$`), przebieg „wyłączone → losowe hasło → włączone” oraz okno *Nowy komputer* (K1), które zakłada konto włączone
  bez hasła;
- wyczerpanie puli RID przy dużej paczce (ostrzeżenie o małej puli, błędy kolejnych kont, *Ponów nieudane*);
- logowanie nowym kontem przez inny kontroler przed zakończeniem replikacji;
- administrator OU z delegowanymi uprawnieniami bez prawa resetu hasła – zatrzymanie po pierwszym koncie (scenariusz A9).

**Przypisywanie kart – do potwierdzenia na kontrolerach Windows i z czytnikiem** (A12–A21 wymagają czytnika kart;
laboratorium Samba tego nie rozstrzygnie; szczegóły: [KARTY.md, rozdział 10](KARTY.md#10-ograniczenia-i-pilotaż)):

- kto może odczytać `serialNumber`: `Get-ADUser <konto> -Properties serialNumber` zwykłym kontem użytkownika, i czy
  atrybut należy do zestawu właściwości (`attributeSecurityGUID` obiektu `CN=Serial-Number` w schemacie); w laboratorium
  Samba nie należy do żadnego, nie jest indeksowany i nie ma go w wykazie globalnym;
- informacyjnie, nic w programie od tego nie zależy: czy porównanie równości `serialNumber` uwzględnia wielkość liter –
  `Get-ADUser -LDAPFilter '(serialNumber=0bb2c3d4)'` dla wartości zapisanej jako `0BB2C3D4` (laboratorium Samba porównuje
  dokładnie);
- nazwy ustawień TWN4 w narzędziu konfiguracyjnym Elateca ([KARTY.md, rozdział 2](KARTY.md#2-czytnik));
- dla *Znajdź właściciela karty*: składnia `uLLegPracCSN` w testowym AD (przeszukiwane są składnie tekstowe i *Numeric
  String*, jeszcze nie *Integer*, *Large Integer* ani *Octet String*), postać jego wartości obok wyjścia TWN4 w Notatniku
  oraz to, czy jest poufny albo indeksowany (`searchFlags` 128 i 1) –
  [KARTY.md, rozdział 12](KARTY.md#12-atrybuty-kart-i-ich-formaty).

### 3.2 Komputery (K1)

[KOMPUTERY.md, rozdział 7](KOMPUTERY.md#7-ograniczenia-i-pilotaż): zdalne akcje z kontem innym niż konto Windows,
ponowne uruchomienie z komunikatem, odświeżenie zasad użytkowników, uruchamianie narzędzi (`mmc`, Podgląd zdarzeń),
przygotowanie konta komputera i dołączenie do domeny (KB5020276), inwentarz zgodny z `Get-ADComputer`.

### 3.3 Zasady grupy (K2–K7)

| # | Scenariusz | Oczekiwany wynik | Porównaj z |
|---|---|---|---|
| G1 | Nowe GPO, połączenie z OU testową, kolejność, wymuszanie, blokowanie dziedziczenia | GPMC pokazuje to samo; `gpresult /h` na komputerze testowym | GPMC, `gpresult` |
| G2 | Filtrowanie zabezpieczeń i delegowanie | GPMC nie zgłasza niespójnych uprawnień folderu | GPMC |
| G3 | Kopia zapasowa w programie Sternik AD → przywrócenie w GPMC i odwrotnie | ustawienia i uprawnienia odtworzone | GPMC |
| G4 | Szablony administracyjne: kilka zasad (Windows, Edge), zapis | `Registry.pol` daje w GPMC te same ustawienia; klient je stosuje | GPMC, `gpresult` |
| G5 | Aktualizacja magazynu centralnego (paczka Windows 11 / Edge) | różnice przed zapisem, kopia poprzedniej wersji | – |
| G6 | Ustawienia zabezpieczeń: grupa z ograniczeniami, prawo użytkownika, zasada haseł, zaawansowana inspekcja | GPMC pokazuje je jak swoje; `secedit /analyze` i `gpresult` na kliencie | GPMC, `secedit` |
| G7 | Model „co dostanie komputer” dla komputera testowego | lista GPO i wygrywające ustawienia jak w *Modelowaniu zasad grupy* i `gpresult` | GPMC, `gpresult` |
| G8 | Zakładka *Ustawienia* i *Raport HTML…* | nazwy i wartości jak w raporcie GPMC (`Get-GPOReport`) | `Get-GPOReport` |
| G9 | Diagnostyka zasad grupy (pełna) | uwagi trafne; *Napraw…* działa przez podgląd planu | wiedza o domenie |
| G10 | *Wyszukiwarka ustawień GPO*: ustawienie (np. minimalna długość hasła), wartość, klucz techniczny, konto (nazwa i SID) | te same GPO i wartości co *Znajdź* w edytorze GPMC; wygrywająca wartość zgodna z `gpresult /h` | GPMC (*Znajdź*), `gpresult` |
| G11 | *Kopiuj do innego GPO…*: zasada ADMX, prawo użytkownika, ustawienie zabezpieczeń, mapowanie dysku do testowego GPO; potem *Cofnij* | GPMC pokazuje skopiowane ustawienia jak swoje; `gpresult /h` na komputerze testowym je stosuje; po cofnięciu znikają; hasło GPP odrzucone z powodem | GPMC, `gpresult` |
| G12 | *Scal z…* dwóch testowych GPO połączonych z tą samą OU | ustawienia w docelowym GPO, połączenie scalanego zastąpione, scalany wyłączony; `gpresult /h` bez zmian w działaniu; *Cofnij* przywraca stan | GPMC, `gpresult` |
| G13 | *Porządki w GPO*: każda propozycja (puste, bez połączeń, wyłączone, z jednym ustawieniem, duplikaty, kandydaci do scalenia) | propozycje zgodne z obrazem w GPMC; *Usuń GPO…* proponuje kopię zapasową i odmawia, gdy GPO zmieniono od analizy | GPMC |

Ograniczenia i szczegóły: [ZASADY-GRUPY.md, rozdział 15](ZASADY-GRUPY.md#15-ograniczenia-i-pilotaż).

### 3.4 Dzienniki zdarzeń (E)

| # | Scenariusz | Oczekiwany wynik | Porównaj z |
|---|---|---|---|
| E1 | Czytnik: kanał *Zabezpieczenia* wszystkich DC z ostatnich 24 godzin, filtr po koncie | te same zdarzenia co w Podglądzie zdarzeń; zasięg dziennika podany | Podgląd zdarzeń |
| E2 | Komputer bez reguły zapory / konto spoza *Czytelników dziennika zdarzeń* | czytelna przyczyna i podpowiedź | – |
| E3 | Zablokowanie konta testowego z komputera testowego (złe hasło 5×), potem *Skąd blokada konta* | źródło: komputer testowy; stan na wszystkich DC zgodny z LockoutStatus | LockoutStatus, EventCombMT |
| E4 | Usługa albo zadanie zaplanowane ze starym hasłem konta testowego | *Sprawdź komputer źródłowy* wskazuje usługę lub zadanie | – |
| E5 | Nieudane logowania: kilka kont ze złym hasłem z jednego komputera | ustalenie *Rozpylanie haseł* albo *Zgadywanie hasła* | Podgląd zdarzeń |
| E6 | Plik `.evtx` zapisany na DC („Zapisz wszystkie zdarzenia jako…”) | zdarzenia i opisy jak w Podglądzie zdarzeń | Podgląd zdarzeń |
| E7 | Konto testowe: utworzone, zresetowane hasło, dodane do grupy, zablokowane i odblokowane, potem *Historia z dzienników DC…* z *Uwzględnij bilety usług* | zmiany z czasem, wykonawcą i kontrolerem domeny jak w Podglądzie zdarzeń; logowania z komputerem i adresem, z których logowano; formaty pól 4768, 4769, 4776 i 4625 rozpoznane | Podgląd zdarzeń |
| E8 | Grupa testowa: dodanie i usunięcie członka na dwóch różnych DC, potem *Historia z dzienników DC…* | oba wpisy, każdy z DC, na którym wykonano zmianę, i z wykonawcą | Podgląd zdarzeń |
| E9 | Konto testowe usługi z SPN, tylko z RC4 (*Obsługiwane typy szyfrowania* bez AES), i konto z hasłem sprzed domeny z AES; zażądanie biletu (np. `klist get` z SPN usługi), potem *Gotowość na utwardzenie* z ostatniej godziny | wiersz biletu z RC4 (usługa, konto, adres) i konta z powodami *AES niedozwolony* oraz *hasło starsze niż klucze AES*; nazwy pól 4768 i 4769 (typ biletu, klucza sesji, wstępnego uwierzytelniania) rozpoznane | Podgląd zdarzeń |
| E10 | Dostęp do udziału kontrolera domeny po adresie IP (NTLM), potem *Gotowość na utwardzenie* → *NTLM* | wiersze 4624 (z wersją NTLM) i 4776 (bez wersji) z kontem i stacją; logowania anonimowe tylko liczone | Podgląd zdarzeń |
| E11 | Na testowym DC „16 LDAP Interface Events” = 2; powiązanie bez podpisywania i proste powiązanie jawnym tekstem (np. `ldp.exe` na porcie 389), sprawdzenie, potem przywrócenie poziomu | klient z adresem, tożsamością i rodzajem powiązania; wiersz DC z podsumowaniami 2886–2888; kolejność wartości w 2886–2889 zgodna z opisem zdarzeń; zapisz, czy *Czytelnicy dziennika zdarzeń* czytają dziennik *Usługa katalogowa* | Podgląd zdarzeń |
| E12 | *Gotowość na utwardzenie*, gdy jeden DC jest niedostępny i gdy inspekcja Kerberos jest wyłączona na testowym DC | pusta tabela mówi, że odczyt jest niepełny (nigdy, że nikt nie używa); uwaga i tabela inspekcji wskazują DC; czas odczytu zapracowanego DC zanotowany | – |
| E13 | Testowa stacja: logowanie przy komputerze, blokada i odblokowanie ekranu, wylogowanie; logowanie innym kontem przez pulpit zdalny, rozłączenie, ponowne połączenie z drugiego komputera, wylogowanie; `runas` trzeciego konta; potem ponowne uruchomienie z otwartą sesją i *Logowania na tym komputerze…* | każda sesja z rodzajem, początkiem, końcem i adresem klienta jak w Podglądzie zdarzeń; administrator z UAC to jeden wiersz z dwoma identyfikatorami logowania; sesja z dwóch dzienników to jeden wiersz; sesja otwarta przy uruchomieniu jest *zakończona przez ponowne uruchomienie*; zanotowane pola, które się nie zgadzały, i to, co zapisuje ponowne połączenie pulpitu zdalnego | Podgląd zdarzeń |
| E14 | Ten sam komputer z kontem tylko z grupy *Czytelnicy dziennika zdarzeń*, potem z wyłączoną grupą reguł zapory, potem z wyłączoną inspekcją *Inne zdarzenia logowania/wylogowywania* | to, co da się odczytać, jest pokazane, a czego nie, ma jasną przyczynę w *Zasięg i inspekcja* (zanotować, czy *Czytelnicy dziennika zdarzeń* czytają dziennik pulpitu zdalnego); przy wyłączonej inspekcji karta nigdy nie mówi, że nikt się nie logował; zanotowany czas odczytu tygodnia z zapracowanego komputera | Podgląd zdarzeń |

Ograniczenia: [DZIENNIKI-ZDARZEN.md, rozdział 10](DZIENNIKI-ZDARZEN.md#10-ograniczenia-i-pilotaż).

### 3.5 Usługi certyfikatów (P1, P2a + P4a)

Scenariusze P1–P8 są tylko do odczytu; celowo podatne szablony i wpisy ACL twórzcie wyłącznie w domenie testowej i
usuńcie je po pilotażu. Scenariusze P9–P23 (okno *Certyfikaty*, wystawianie i urząd) wystawiają i odwołują certyfikaty
i zapisują pliki kluczy – uruchamiajcie je tylko na urzędzie domeny testowej, na kontach testowych i w folderze
testowym.

| # | Scenariusz | Oczekiwany wynik | Porównaj z |
|---|---|---|---|
| P1 | *Usługi kluczy publicznych* w domenie z urzędem głównym i wystawiającym: urzędy, zaufane urzędy i NTAuth, listy CRL, karta *Zdrowie*; potem *Sprawdź adresy HTTP* | stany certyfikatów urzędów, lokalizacji AIA i CDP oraz list podstawowych i różnicowych jak w *PKI przedsiębiorstwa*; adresy HTTP kontaktowane dopiero po przycisku | `pkiview.msc` |
| P2 | *Szablony certyfikatów*: szablony domyślne i ich kopie (wersje schematu 1–4) – flagi, okresy, dostawcy, *Wystawiany przez*, *Kto może się zarejestrować* i *Kto może zmienić szablon*, także z wpisem odmowy i grupą zagnieżdżoną | te same właściwości i uprawnienia co w konsoli; liczby kont zgodne z członkostwem | `certtmpl.msc`, `Get-ADGroupMember -Recursive` |
| P3 | *Przegląd bezpieczeństwa AD CS* w niezmienionym, domyślnym PKI – z okna domeny głównej i domeny podrzędnej | brak uwag; zakładka *Uprawnienia* (*Przegląd kont*) bez delegowań na obiektach PKI | Certipy, Locksmith |
| P4 | Celowo podatne kopie szablonów (ESC1, ESC2, ESC3, ESC4, ESC9, ESC13, ESC15, ESC17), prawo zapisu na kontenerze PKI dla grupy testowej (ESC5), słabe mapowanie konta Tier 0 testowego (ESC14) | każde ustalenie `certipy find -vulnerable` i Locksmith dla ESC z listy LDAP ma odpowiednik; różnice tylko te z [CERTYFIKATY.md, rozdział 5.4](CERTYFIKATY.md#54-różnice-względem-certipy-find--vulnerable-i-locksmith); eksport CSV i HTML na żądanie | `certipy find -vulnerable`, Locksmith |
| P5 | Karta *Certyfikaty LDAPS* na wszystkich DC (także RODC i wykaz globalny), jeden DC bez certyfikatu LDAPS, stacja bez dostępu do internetu | certyfikat i łańcuch jak w magazynie komputera DC; DC bez certyfikatu – *DC bez certyfikatu LDAPS (uzgadnianie TLS nie powiodło się)*; nic nie jest pobierane z sieci | `certlm.msc` na DC |
| P6 | *Gotowość na silne mapowanie i NTAuth* z *Sprawdź certyfikaty LDAPS*: konto ze słabym i konto z silnym mapowaniem, urząd spoza NTAuth wystawiający szablon logowania, logowanie certyfikatem testowym | wiersze zgodne z rzeczywistością; wynik logowania zgodny z oceną (przy pełnym wymuszaniu słabe mapowanie odrzucone) | zdarzenia KDC 39/40/41 w dzienniku *System* DC |
| P7 | Karty *Opublikowane certyfikaty*, *Mapowania nazw* i *Poświadczenia kluczy* użytkownika z certyfikatem S/MIME z Outlooka, mapowaniem z karty ADUC i kluczem Windows Hello dla firm | te same certyfikaty i mapowania co w ADUC; mapowanie z ADUC oznaczone jako słabe; klucze zgodne z `msDS-KeyCredentialLink` | ADUC (*Funkcje zaawansowane*), `Get-ADUser -Properties *` |
| P8 | Edytor atrybutów i zapisany widok z kolumną `msPKIAccountCredentials` na koncie z poświadczeniami mobilnymi | wartość tylko jako maska, *Edytuj* i *Kopiuj* nieaktywne, CSV listy z maską | – |
| P9 | Okno *Certyfikaty*: otwarcie z węzła *Usługi kluczy publicznych*, z *Narzędzia → Usługi certyfikatów (AD CS)*, z palety (`pki.window`, `pki.caDatabase`) i z menu kontekstowego grupy (*Wystaw certyfikaty…*); to samo z drugiego okna połączenia; zamknięcie okna połączenia | jedno okno na okno połączenia, otwierane na właściwej stronie; cztery dokumenty P1 jako strony działają jak wcześniej; kreator ma członków grupy; okno zamyka się razem z oknem połączenia | – |
| P10 | *W katalogu* dla OU testowej z kontami z certyfikatami: S/MIME z Outlooka (*Publikuj w GAL*), certyfikat odwołany, wstrzymany, wygasły i ważny na koncie wyłączonym | stany zgodne z bazą urzędu; odwołanie z powodem i datą; ten sam certyfikat w obu atrybutach – jeden wiersz; po przeterminowaniu listy CRL – *nie wiadomo, czy odwołany* | `certsrv.msc`, `certutil -verify`, ADUC |
| P11 | *W folderze* na kopii folderu, który zbudowały skrypty: podfoldery osób z `.sig`, `.pfx` bez `.sig`, kopie `.bak_`, folder `_logs`, `_owner.txt`, plik ukryty, łącze symboliczne do folderu nadrzędnego | stany jak w przeglądzie skryptów; sam `.pfx` – *Plik .pfx (nieotwierany)*, stan *nieznany*, bez problemu; `_logs` i `.bak_` pominięte (z *Pokaż kopie .bak* widoczne); łącze nieodwiedzane; właściciele sprawdzeni w AD; program nie pyta o hasło | przegląd certyfikatów skryptów, Eksplorator plików |
| P12 | *Wystaw dla wielu osób…* dla trzech osób z OU testowej (jedna wyłączona) z szablonu przygotowanego według [CERTYFIKATY.md, rozdział 23](CERTYFIKATY.md#23-przygotowanie-urzędu--dla-zespołu-który-administruje-ad-cs), okno połączone bieżącym kontem Windows; jeden certyfikat agenta na karcie inteligentnej | konto wyłączone odznaczone; certyfikaty wystawione; w `certsrv.msc` osoba jako *Requester Name*, agent jako *Caller Name*; podfoldery i pliki nazwane jak w skryptach (tylko `.pfx`, żadnego nowego `.sig`); każdy `.pfx` importuje się na stacji testowej z pokazanym hasłem; Windows prosi o PIN karty; nigdzie w kreatorze, podglądzie, wynikach ani raporcie nie ma mowy o `.sig` | `certsrv.msc`, `certutil -dump` |
| P13 | Osoby dodane adresem e-mail: adres główny, alias z `proxyAddresses`, UPN różny od `mail`, adres z innej domeny lasu, adres bez konta, tekst bez `@`; kreator na DC, który nie jest wykazem globalnym | trafienia w całym lesie (na DC bez wykazu globalnego – tylko w domenie okna, z uwagą); adres bez konta i tekst bez `@` – błędy wierszy | `Get-ADUser -Filter`, `Get-ADObject` na wykazie globalnym |
| P14 | Szablony, które się nie nadają: bez podpisu agenta, bez eksportu klucza, z kluczem ECDSA; szablony z ostrzeżeniem: podmiot w żądaniu, zatwierdzenie menedżera, *keyEncipherment* | pierwsze trzy nieaktywne z przyczyną (ECDSA: *nieobsługiwany w tej wersji*); ostrzeżenia w kroku i w podglądzie | `certtmpl.msc` |
| P15 | Ponowne wystawienie osobie z P12 i osobie z folderem po skryptach (z `_owner.txt` i `.sig`); potem folder z podmienionym `.sig` innej osoby i sam `.pfx` | stary `.pfx` z `.bak_<czas>`, pliki `.sig` bez zmian; poprzedni certyfikat nie jest odwołany (podgląd to mówi dla folderu z `.sig`); folder innej osoby – wiersz zatrzymany; sam `.pfx` – trzeba zaznaczyć ręcznie | `certsrv.msc` |
| P16 | Szablon z zatwierdzeniem menedżera: przebieg dla dwóch osób, zatwierdzenie jednego żądania na *W bazie urzędu* kontem urzędnika, potem *Rozłącz* z drugim żądaniem w toku i *Odrzuć te żądania* | pierwsza osoba dostaje pliki od razu po zatwierdzeniu, z hasłem pokazanym wcześniej; *Rozłącz* pyta, a drugie żądanie jest w bazie urzędu odrzucone | `certsrv.msc` |
| P17 | Hasła: *Pokaż*, *Kopiuj* i wklejenie, historia schowka (Win+V) i schowek po 60 s; kod QR z numerem telefonu testowego zeskanowany telefonem; własne hasło przy jednej osobie (11 znaków, potem 12); zamknięcie okna, zanim hasło zostało pokazane | hasła nie ma w historii schowka, po 60 s schowek jest pusty; SMS gotowy do wysłania, bez polskich znaków, jedna wiadomość; 11 znaków – odmowa; własnego hasła nie da się pokazać; okno pyta przed zamknięciem, a otwarte ponownie pokazuje te same hasła | telefon, Win+V |
| P18 | *W bazie urzędu* na bazie z tysiącami wierszy: widoki *Wystawione*, *Oczekujące*, *Nieudane*, *Odwołane* z filtrami (szablon, wnioskujący, *wygasa w ciągu 30 dni*); *Zatrzymaj*; to samo kontem bez roli urzędnika | te same wiersze co `certutil -view` z tym samym ograniczeniem; okno nie zamarza; akcje urzędnika nieaktywne z przyczyną | `certutil -view -restrict`, `certsrv.msc` |
| P19 | Akcje: odwołanie z powodem *wstrzymanie* i cofnięcie odwołania, odwołanie od wybranej chwili, zatwierdzenie i odrzucenie żądania, publikacja listy CRL kontem administratora urzędu i kontem bez tej roli | stan w bazie urzędu jak w podglądzie; bez roli – akcja nieaktywna z przyczyną; nowa lista CRL w `CN=CDP` widoczna w przeglądzie i na *W katalogu*; dziennik sesji ma każdy krok | `certsrv.msc`, `certutil -view` |
| P20 | `.pfx` z 3DES i z AES-256 (z P12) na Windows Server 2016; z pliku `.pfx` programu dotychczasowym skryptem zbudowany plik `.sig` (program plików `.sig` nie tworzy) | Windows Server 2016 importuje `.pfx` z 3DES, a z AES-256 – nie; program do podpisu otwiera plik `.sig` zbudowany skryptem | program do podpisu, Windows Server 2016 |
| P21 | Okno połączone innym kontem niż konto Windows; stacja bez RSAT | strony urzędu i kreator mówią, którego konta Windows by użyły, i niczego nie wysyłają; bez RSAT wystawianie działa, a role, widoki i akcje urzędnika są nieobsługiwane | – |
| P22 | „Nic poza plikami kluczy”: po P12–P20 przejrzyjcie `%APPDATA%\AdMng`, `%TEMP%`, `%APPDATA%\Microsoft\Crypto\Keys`, `%APPDATA%\Microsoft\Crypto\RSA`, `certmgr.msc` (*Osobisty*, *Żądania rejestracji certyfikatów*) i folder główny | w folderze głównym przybyły tylko pliki `.pfx` i kopie `.bak_`; żadnego nowego `.sig`, `_owner.txt`, dziennika ani spisu (stare pliki skryptów zostają nietknięte); nic nowego w kontenerach kluczy i magazynach certyfikatów; w ustawieniach tylko ustawienia wystawiania z rozdziału 9 | Process Monitor, `certmgr.msc` |
| P23 | *Kontrole* po P10–P20 | ważny certyfikat wyłączonego konta, kilka ważnych certyfikatów jednej osoby, szablon agenta bez zatwierdzenia i oczekujące żądania są na liście (sam `.pfx` nie jest kontrolą); *Odwołaj…* prowadzi do planu (z liczbą do wpisania przy powodzie ostatecznym) | – |

Do scenariusza A7 dołączcie pracę z oknem *Certyfikaty*: poza plikami kluczy w folderze głównym i wskazanymi eksportami
nie powstaje żaden plik. Ograniczenia i szczegóły: [CERTYFIKATY.md, rozdział
11](CERTYFIKATY.md#11-ograniczenia-i-pilotaż), laboratorium i to, czego jeszcze nie potwierdzono: [rozdział
24](CERTYFIKATY.md#24-laboratorium--domena-testowa-windows).

### 3.6 Sternik Watchdog i Korespondencja

- **Watchdog:** lista kontrolna
  [WATCHDOG-LINUX.md, rozdział 7](WATCHDOG-LINUX.md#7-pilotaż--lista-kontrolna) – przekazywanie zdarzeń z DC do
  OpenWEC, „kto i skąd”, treść GPO „było → jest”, powiadomienia.
- **Korespondencja:** lista kontrolna
  [KORESPONDENCJA.md, rozdział 14](KORESPONDENCJA.md#14-lista-kontrolna-pilotażu) – klasyczny Outlook 32- i 64-bitowy,
  wysyłka jako i w imieniu, obrazy, głosowania, Exchange lokalny i Online.

### 3.7 Okno PowerShell (R1, R2a, R2b)

Okno samo niczego nie zmienia w AD: polecenia zmieniające tylko zbierają operacje w planie, który wykonuje operator.
Nikt jeszcze nie widział go na ekranie, więc pierwsze scenariusze dotyczą patrzenia. Uruchom je raz kontem helpdesku i raz
administratorem pilotażu; scenariusze PW13–PW15 – w jednostce testowej, bo zmieniają obiekty.

| # | Scenariusz | Oczekiwany wynik | Porównaj z |
|---|---|---|---|
| PW1 | *Narzędzia → PowerShell…* i **Ctrl+Shift+P** z dwóch okien połączeń; wpisz `Get-AdmUser -Department 'IT' -Pro` i naciśnij **Tab**; obejrzyj okno w motywie jasnym, ciemnym i wysokiego kontrastu przy skalowaniu 125 %–200 % | jedno okno na połączenie, w tytule domena, DC i konto; kolory dobrze się czyta, kursor stoi na tekście, lista uzupełnień otwiera się przy kursorze i nie wychodzi poza ekran | – |
| PW2 | `Get-AdmUser`, `Get-AdmGroup`, `Get-AdmComputer` z kilkoma filtrami (także `-Properties`, `-SearchBase`), 20 obiektów porównanych jeden po drugim | te same obiekty i wartości co na listach programu i w Edytorze atrybutów; daty w czasie lokalnym, flagi jako nazwy | listy programu, `Get-ADUser` |
| PW3 | `Get-AdmGroupMember <grupa> -Recursive` dla grupy z grupami zagnieżdżonymi (i cyklem); z `-ExcludeGroups` | ta sama lista co *Wszystkie (zagnieżdżone)* na stronie *Członkowie*; `-ExcludeGroups` daje tylko konta i komputery | `Get-ADGroupMember -Recursive` |
| PW4 | `Search-AdmObject` z wartościami zawierającymi `(`, `)`, `*`, `\` i polskie litery (utwórz takie obiekty w jednostce testowej) | tylko obiekty z dokładnie taką wartością (albo `-Match StartsWith`); bez dodatkowych wyników | – |
| PW5 | `Get-AdmUser … \| Out-AdmGrid`: sortowanie, filtr, **Enter** na wierszu, **Ctrl+C** do Excela, *Eksportuj listę…*; `Export-AdmList` ze ścieżką, bez ścieżki (*Zapisz jako*), na istniejący plik | siatka i CSV mają te same wartości; formuła w wartości (`=1+1`) nie uruchamia się w Excelu; istniejący plik jest zastępowany tylko z `-Force` | lista obiektów |
| PW6 | Włącz transkrypcję (potem rejestrowanie bloków skryptów) zasadami grupy dla konta pilotażu, otwórz okno, wykonaj polecenie | przed pierwszym poleceniem okno mówi, co i gdzie rejestrują zasady; transkrypcja zawiera polecenia i wyniki; okno nie próbuje tego omijać | GPO, folder transkrypcji, dziennik *PowerShellCore/Operational* |
| PW7 | Komputer z WDAC albo AppLocker wymuszającym ConstrainedLanguage | okno zostaje w trybie ograniczonym, przełącznik *Tryb zaufany* jest wyłączony z podanym powodem, polecenia Sternika AD i `ForEach-Object` okna działają | `$ExecutionContext.SessionState.LanguageMode`; `1, 2 \| ForEach-Object { $_ * 2 }` |
| PW8 | Tryb zaufany: włącz, zdefiniuj funkcję z wywołaniem .NET (`function Get-Tmp { [System.IO.Path]::GetTempPath() }`) i ją wywołaj, wyłącz tryb, wywołaj ją znowu; potem `cls` i `exit 3`; zamknij okno, otwórz nowe | najpierw pytanie z nazwą domeny, które mówi też, że wyłączenie uruchamia nową sesję; tytuł i uwaga mówią *tryb zaufany*; przy wyłączaniu wiersz stanu przez chwilę mówi *Wyłączanie trybu zaufanego…*, okno pisze, że sesja jest nowa, a `Get-Tmp` jest nierozpoznane; `cls` czyści okno, `exit 3` mówi o kodzie wyjścia, a okno zostaje otwarte; nowe okno znów jest w trybie ograniczonym | – |
| PW9 | Polecenie, które zwraca 100 000 obiektów, potem **Zatrzymaj**; zamknięcie okna w trakcie polecenia | okno pozostaje responsywne, Zatrzymaj kończy odczyt na DC, zamknięcie zadaje pytanie; po zamknięciu w profilu i w *Temp* nie zostaje plik z danymi katalogu (sprawdzenie AppLockera przez silnik tworzy i od razu usuwa w *Temp* dwa pliki `__PSScriptPolicyTest_*` przy otwarciu pierwszego okna – wiersz komentarza, żadnych danych z katalogu) | Process Monitor |
| PW10 | Narrator albo NVDA w oknie | wiersz poleceń, wyniki i wiersz stanu są czytane; wiersz błędu albo ostrzeżenia jest czytany z „Błąd:” / „Ostrzeżenie:” na początku; lista uzupełnień nie jest ogłaszana (znane) | – |
| PW11 | `while ($true) { 'x' }`, potem kliknięcie **Zatrzymaj** myszą; jeszcze raz i zatrzymanie przez **Ctrl+C**; jeszcze raz, **Ctrl+L** w trakcie napływu wierszy, potem **Zatrzymaj** | okno przyjmuje kliknięcia i klawisze, choć wiersze napływają bez przerwy, Zatrzymaj i Ctrl+C kończą polecenie w ciągu sekundy, Ctrl+L czyści wyniki bez komunikatu o błędzie (dotąd okno zalewał tylko test automatyczny) | – |
| PW12 | Bez żadnej zasady rejestrowania bloków skryptów i bez sekcji `ScriptBlockLogging` we własnym `powershell.config.json`, na komputerze, na którym zarejestrowano dostawcę zdarzeń PowerShell 7 (PowerShell 7 zainstalowany z pakietu MSI z domyślnymi opcjami albo `RegisterManifest.ps1` z folderu PowerShell 7 uruchomiony jako administrator): wykonaj `Write-Output 'Add-Type'`; potem włącz zasadą grupy *Turn on PowerShell Script Block Logging* (PowerShell Core), uruchom Sternika AD ponownie i wykonaj `Get-AdmUser <konto>` | bez zasady pierwszy wiersz jest w dzienniku ostrzeżeniem 4104 (`Add-Type` to słowo z listy silnika); przy zasadzie uwaga okna mówi, że rejestrowanie bloków skryptów jest włączone, a każdy wykonany wiersz, także drugi, jest w dzienniku (zdarzenie 4104) | dziennik *PowerShellCore/Operational* |
| PW13 | W jednostce testowej: `Get-AdmUser -SearchBase '<jednostka>' \| Disable-AdmAccount`, `Add-AdmGroupMember`, `Move-AdmObject`, `Remove-AdmObject` (konto testowe), potem panel planu, **Podgląd…** i `Invoke-AdmPlan`; w podglądzie najpierw **Enter**, potem *Wykonaj* | przed *Wykonaj* w AD nic się nie zmienia (sprawdź w programie); panel liczy zmiany i obiekty, ostrzega o usunięciach i przeniesieniach; **Enter** nie wykonuje planu; po wykonaniu udane obiekty znikają z planu, a dziennik sesji i historia PowerShell mają wpisy; *Cofnij* działa | lista obiektów, dziennik sesji |
| PW14 | W trybie domyślnym: `([adsi]'LDAP://<dn konta testowego>').SetInfo()`, `[cimsession]::Create('<DC>')`; potem to samo po włączeniu trybu zaufanego | w trybie domyślnym oba są odrzucane (*… only on core types in this language mode*) i nic w AD się nie zmienia; w trybie zaufanym działają jak w PowerShellu | *Edytor atrybutów* |
| PW15 | W jednostce testowej: `New-AdmUser 'Test Nowy' -SamAccountName test.nowy -Path '<jednostka>' -GeneratePassword -Enabled $true`, kilka osób z pliku przez `Import-Csv … \| New-AdmUser`, `New-AdmGroup`, `New-AdmOrganizationalUnit`, `New-AdmContact`, `Set-AdmAccountPassword` (konto testowe: `-GeneratePassword` i `-NewPassword (Read-Host -AsSecureString 'Hasło')`); potem **Podgląd…** i *Wykonaj*; to samo przez LDAPS; hasło za słabe dla domeny; pierwsze logowanie nowego konta; UPN zajęty w innej domenie lasu (jeśli jest) | przed *Wykonaj* w AD nic się nie zmienia; po wykonaniu obiekty istnieją, konta z `-Enabled $true` są włączone i przy pierwszym logowaniu żądają zmiany hasła; wygenerowane hasła są tylko na karcie *Hasła*, żadnego hasła nie ma w wynikach ani w historii; słabe hasło jest odrzucone z powodem; dla UPN z innej domeny okno ostrzega, że sprawdza tylko swoją domenę (zanotuj, co zrobi DC); uprawnienia do tworzenia zgłoszone w podglądzie zgadzają się z tym, co przyjmuje DC | ADUC, *Edytor atrybutów* |

Ograniczenia i szczegóły: [POWERSHELL.md, rozdział 13](POWERSHELL.md#13-ograniczenia-i-pilotaż).

### 3.8 Odnowa interfejsu (V1, V2, V5a)

Nowego wyglądu (V1), nowych komunikatów (V2) i nowego okna ustawień (V5a) nikt jeszcze nie obejrzał na ekranie: testy
automatyczne na Windows sprawdzają właściwości, układ i model, a nie to, jak program wygląda i co słychać. Te
scenariusze dotyczą patrzenia – uruchomcie je w motywie jasnym, ciemnym i wysokiego kontrastu, przy skalowaniu 100 %,
125 %, 150 % i 200 %, w dużym i w zwężonym oknie. Zamknięcie okna w trakcie zapisu (pytanie z trzema odpowiedziami)
sprawdzają scenariusze A10 i A11; przy nich obejrzyjcie też samo pytanie: czy tekst się zawija, czy to, co trwa, stoi po
jednym w wierszu, i w jakiej kolejności okno główne zadaje swoje pytania (najpierw o to, co trwa, potem o niezapisane
zmiany kart i wygenerowane hasła).

| # | Scenariusz | Oczekiwany wynik | Porównaj z |
|---|---|---|---|
| I1 | *Ustawienia → Ogólne → Wygląd*: *Ikony* (*Kolorowe*, *Jednobarwne*) i *Tło* (*Zgodnie z motywem*, *Jednolite* – działa po ponownym uruchomieniu); obejrzyjcie drzewo, listę obiektów, karty, panel szczegółów, okno połączenia i właściwości konta włączonego, wyłączonego i zablokowanego | ikony ostre i łatwe do odróżnienia przy każdym skalowaniu, konto wyłączone i zablokowane ze swoim znaczkiem; w wysokim kontraście ikony zawsze jednobarwne, w kolorach systemu; w Windows 11 przy *Zgodnie z motywem* tło Mica prześwituje między panelami, *Jednolite* je wyłącza; samo okno ustawień – scenariusz I9 | – |
| I2 | *Animacje*: otwarcie dokumentu i przełączanie kart, otwarcie panelu szczegółów, powiadomienie w rogu okna, wskazanie przycisku z ikoną; potem *Animacje: Wyłączone*, *Zgodnie z systemem Windows* przy wyłączonych w systemie „Efektach animacji” i sesja pulpitu zdalnego | ruch krótki (najwyżej ćwierć sekundy) i niczego nie opóźnia – klawiatura i mysz działają od pierwszej chwili; tekst listy w przesuwanym dokumencie zostaje ostry; nowy dokument widać w ruchu, nie tylko jego koniec; bez animacji nic się nie rusza poza kółkiem postępu; w sesji zdalnej bez akceleracji sprzętowej animacji nie ma | – |
| I3 | Wiersz stanu: odczyt dużego OU (A2) z *Zatrzymaj*, potem *Odśwież*; odczyt, który się nie udaje (np. kontroler domeny niedostępny), z *Ponów*; zapis właściwości, którego kontroler odmawia kontu helpdesku (A4); szybkie przełączanie kart właściwości | *Trwa* z kółkiem pojawia się dopiero po chwili, więc szybka operacja nie miga; wiersz stanu nie znika, gdy nie ma nic do powiedzenia – treść pod nim się nie przesuwa; wynik dłuższy niż wiersz zawija się najwyżej do trzech wierszy, dłuższy ma wielokropek i dymek z całym tekstem; rodzaj komunikatu widać po ikonie i słowie, nie tylko po kolorze; tekst jest czytelny na tle uwagi i błędu w każdym motywie | – |
| I4 | Przyciski, które same się anulują: *Znajdź teraz* (okno *Znajdź*), *Porównaj* (*Porównaj z obiektem w innym połączeniu…*), *Dokładne ostatnie logowanie (wszystkie DC)* (*Przegląd komputerów*), *Podgląd* edytora zbiorczego – naciśnijcie i zaraz naciśnijcie ponownie | przycisk od razu zmienia się w *Anuluj* z kółkiem, a po naciśnięciu mówi *Zatrzymywanie…*, dopóki operacja się nie skończy; przycisk ma stałą szerokość (tyle, ile potrzebuje *Zatrzymywanie…*), więc nic obok się nie przesuwa – i nie razi szerokością obok innych przycisków | – |
| I5 | Zatrzymanie wykonania w wierszu stanu: *Resetuj hasło…* dla 20 zaznaczonych kont i edytor zbiorczy z 300 obiektami – w trakcie *Zatrzymaj* w wierszu stanu | obiekt w toku zostaje dokończony (żadne konto nie zostaje z nowym hasłem bez wymuszonej zmiany hasła); wiersz mówi, ile wykonano, a zdanie zawija się do dwóch–trzech wierszy i daje się przeczytać; postęp resetu haseł jest tylko w wierszu stanu (okno bez własnego przycisku na pasku zadań), edytora zbiorczego – także na jego przycisku na pasku zadań | dziennik sesji, ADUC |
| I6 | Puste listy, wiersze zastępcze i plakietki: pusta jednostka organizacyjna; szybki filtr, który ukrywa wszystkie obiekty; okno *Znajdź* bez wyników; lista GPO z wyszukiwaniem bez dopasowań; lista szablonów certyfikatów z filtrami bez wyników; pierwsze otwarcie dużego OU; raport gotowości środowiska (rozdział 2) | pośrodku listy duży obrazek, jedno zdanie i jedno działanie (*Odśwież*, *Wyczyść filtr*, *Wyczyść wyszukiwanie*, *Wyczyść filtry*); działanie wybrane klawiaturą (Tab, Enter) zostawia fokus na liście; w oknie *Znajdź* zdanie pustej listy zgadza się z wierszem stanu okna; przy pierwszym odczycie szare wiersze zastępcze pod nagłówkami kolumn (najwyżej 12) odcinają się od tła w każdym motywie i stoją nieruchomo bez animacji; w raporcie gotowości plakietka (obrazek i słowo) przed tytułem każdego sprawdzenia jest czytelna w ciemnym motywie i w wysokim kontraście (obrys), a w wąskim oknie nie ucina słowa | – |
| I7 | Pasek zadań: edytor zbiorczy z 300 obiektami, a w trakcie przejście do innego programu; to samo przy zminimalizowanym oknie, w sesji pulpitu zdalnego i z automatycznie ukrywanym paskiem zadań; odczyt, który się nie udaje (np. kontroler domeny niedostępny), w oknie z własnym przyciskiem (*Przegląd komputerów*, Kosz AD); podgląd planu zmian i *Resetuj hasło…* | na przycisku okna zielony pasek pokazuje, ile zrobiono, albo pasek w ruchu, gdy nie wiadomo, ile zostało, i znika po końcu; po operacji, która zostawiła trwały stan (np. listy nie udało się odczytać), pasek jest żółty albo czerwony, dopóki okno nie powie czegoś innego; okno główne pokazuje postęp karty, która jest na wierzchu; okna dialogowe bez własnego przycisku (podgląd planu, reset hasła) pokazują postęp tylko w wierszu stanu, a przycisk okna głównego go nie przejmuje | – |
| I8 | Narrator albo NVDA: lista obiektów (odczyt, zatrzymanie, błąd), *Wyszukiwarka ustawień GPO* (wpisanie słowa, potem chwila przerwy), raport gotowości, pusta lista | nowy komunikat wiersza stanu jest odczytywany sam; zmieniona liczba w podsumowaniu jest odczytana raz, bez przerywania mowy, ok. 0,8 s po ostatniej zmianie – nie po każdym znaku – i tylko w aktywnym oknie; plakietka jest czytana słowem stanu; pusta lista – zdaniem i nazwą działania | – |
| I9 | Okno ustawień (*Narzędzia → Ustawienia*, Ctrl+,) przy 1366 × 768 i skalowaniu 125 % oraz w dużym oknie, w motywie jasnym, ciemnym i wysokiego kontrastu: przejdźcie wszystkie jedenaście kategorii z listy i przez Ctrl+Tab; wyszukajcie *smtp*, *wyglad* (w angielskim interfejsie *appearance* – przeszukiwany jest tylko język interfejsu) i *theme* i otwórzcie wynik Enterem; zmieńcie *Nieaktywne po (dniach)* i *Separator CSV*, przywróćcie jedno przyciskiem karty, potem *Przywróć domyślne w tej kategorii* i *Przywróć wszystkie domyślne…* bez pola i z polem, na koniec *Anuluj*; wyeksportujcie ustawienia, zaimportujcie plik na drugim komputerze i zapiszcie; Narrator albo NVDA na liście kategorii, na kartach i w wynikach wyszukiwania | okno mieści się na ekranie, a lista kategorii się nie przewija; nagłówek strony z rozdziałem przewodnika zostaje na miejscu, gdy karty się przewijają; znaczniki *Własne* i *Nie ustawiono* są czytelne w każdym motywie; kropkę niezapisanych zmian i znak błędu widać nie tylko po kolorze; znaleziona karta jest rozwinięta, ma kursor i jest wyróżniona przez ok. 2 s (bez animacji – obramowaniem); *Anuluj* pyta *Odrzucić niezapisane zmiany (N)?*, a Enter i Esc odpowiadają „nie”; po *Przywróć wszystkie domyślne…* bez pola nadawca, serwer SMTP i atrybut kart zostają; plik eksportu nie zawiera haseł, adresu Watchdog ani przypięć, a import na drugim komputerze nie przyjmuje przypiętego certyfikatu SMTP i mówi o tym; czytnik ekranu podaje nazwę kategorii z liczbą niezapisanych zmian oraz nazwę i opis karty | – |

Co dokładnie nie było oglądane, wymienia notatka projektowa [v-interface-renewal.md](dev/v-interface-renewal.md) (po
angielsku; punkty *Not seen on a screen* etapów V1 i V2), a dla okna ustawień – [v5-settings.md](dev/v5-settings.md)
(rozdział 9, punkty *Only the Windows CI confirms*); okno opisuje [USTAWIENIA.md](USTAWIENIA.md). Okno PowerShell ma
własne scenariusze (3.7).

### 3.9 Wersja ze sklepu Microsoft Store

Pakiet dla sklepu Microsoft Store (MSIX) zawiera ten sam `AdMng.exe` co archiwum zip. Każdy przebieg CI instaluje kopię
podpisaną certyfikatem testowym na Windows Server 2025, uruchamia w niej test dymny i sprawdza spoza pakietu, gdzie trafiają
jego pliki; tego, czego maszyna CI nie pokaże – menu Start, trzech narzędzi Windows, Outlooka, WebView2, schowka Office,
profilu mobilnego albo FSLogix – dotyczy ten rozdział. Zainstaluj wersję ze sklepu, gdy zostanie opublikowana, albo kopię
podpisaną certyfikatem testowym tak, jak instaluje ją `tools/packaging/test-msix-install.ps1`. Uruchom scenariusze
administratorem pilotażu i kontem helpdesku; MS2 i MS3 wymagają dwóch komputerów (albo dwóch kont Windows): jednego, na
którym działała już wersja zip, i jednego, na którym nigdy nie działała.

| # | Scenariusz | Oczekiwany wynik | Porównaj z |
|---|---|---|---|
| MS1 | Uruchom program z menu Start oraz jako `AdMng` z konsoli (albo **Win+R**); *Pomoc → O programie* i *Pomoc → Zgłoś problem…*; Process Explorer: bieżący folder `AdMng.exe` uruchomionego z menu Start; w oknie PowerShell `Get-Location` | program uruchamia się na oba sposoby; *O programie* podaje *Edycja: Microsoft Store (MSIX)*, raport *Edycja: pakiet MSIX, rodzina …, pochodzenie Store* (kopia podpisana certyfikatem testowym: *DeveloperSigned*); zanotuj bieżący folder, który daje menu Start (CI widzi tylko folder programu, który go uruchamia); okno PowerShell jest w *Dokumentach* | – |
| MS2 | Tam, gdzie działała już wersja zip (istnieje `%APPDATA%\AdMng`): uruchom wersję ze sklepu, zmień ustawienie (motyw), zamknij ją, uruchom wersję zip; potem wyślij wiadomość przez Korespondencję w jednej wersji i poszukaj jej w dzienniku „już wysłane” drugiej | wersja ze sklepu startuje z ustawieniami i dziennikiem wersji zip, a wersja zip widzi zmianę: obie wersje dzielą `%APPDATA%\AdMng` (zmierzone w CI: zapisy do folderu, który istnieje w prawdziwym `%APPDATA%`, trafiają do prawdziwych plików) | `%APPDATA%\AdMng\settings.json` |
| MS3 | Tam, gdzie wersja zip nigdy nie działała: uruchom wersję ze sklepu, zmień ustawienie, *Ustawienia → Zapisane dane → Folder ustawień → Otwórz folder*, *Korespondencja → Sprawdź Outlooka* (folder dziennika); wyloguj się i zaloguj ponownie – także na hoście RDS/VDI z FSLogix i z profilem mobilnym na drugim komputerze | zmierzone w CI: ustawienia trafiają do prywatnej kopii pakietu `%LOCALAPPDATA%\Packages\<rodzina>\LocalCache\Roaming\AdMng`, którą program widzi jako `%APPDATA%\AdMng`, a Eksplorator plików nie – zanotuj, co pokazuje *Otwórz folder*; oczekiwane: na zwykłym komputerze ustawienia zostają po wylogowaniu, z FSLogix giną przy wylogowaniu (FSLogix usuwa `LocalCache`) i nie przenoszą się z profilem mobilnym | – |
| MS4 | Odinstaluj wersję ze sklepu (*Ustawienia → Aplikacje*) po MS2 i po MS3 | po MS2 `%APPDATA%\AdMng` zostaje z ustawieniami i dziennikiem; po MS3 ustawienia znikają razem z pakietem | – |
| MS5 | *Komputery*: Pulpit zdalny, Zarządzanie komputerem i Podgląd zdarzeń dla komputera, raz kontem okna, raz z podanym poświadczeniem | każde narzędzie uruchamia się i łączy jak w wersji zip | wersja zip |
| MS6 | *Korespondencja*: wiadomość z obrazami w treści i załącznikami przez klasycznego Outlooka, także z Microsoft 365 Apps w wersji Click-to-Run | Outlook zostaje uruchomiony albo podłączony, wiadomość ma obrazy i załączniki, a pliki tymczasowe znikają po zapisaniu (zmierzone w CI: `%TEMP%` wersji ze sklepu to prawdziwy folder, który widzą inne programy) | wersja zip |
| MS7 | *Zasady grupy*: *Zaktualizuj szablony…* z pakietu MSI Windows i z szablonów administracyjnych Office | szablony zostają rozpakowane i wczytane | wersja zip |
| MS8 | Podgląd wiadomości (WebView2) oraz obraz wklejony do wiadomości z Worda albo Outlooka | podgląd pokazuje wiadomość; wklejony obraz się pojawia | wersja zip |
| MS9 | Okno PowerShell: `Export-AdmList lista.csv` i otwórz plik w Excelu; potem `Export-AdmList` do nowego folderu w `%APPDATA%` | pierwszy plik jest w *Dokumentach* i się otwiera; drugiego nie widzą Excel ani Eksplorator plików (prywatny magazyn pakietu) – w tej wersji eksportuj do *Dokumentów* albo na udział sieciowy | – |
| MS10 | Windows Server 2022 albo 2025 oraz Windows 10/11 LTSC: sklep albo `winget install <Store ID> -s msstore` | zanotuj, czy wersja ze sklepu się instaluje; tam, gdzie nie, używaj wersji zip | – |

Co zmierzyło CI i decyzja o własnym folderze ustawień wersji ze sklepu są w notatce projektowej
[microsoft-store.md](dev/microsoft-store.md) (rozdział 7, *As built (M3)*, oraz Q8).

## 4. Zgłaszanie problemów

**Pomoc → Zgłoś problem…** tworzy opis bez danych katalogu: wersja programu i systemu, sposób połączenia (bez nazw
serwerów i kont), wyniki sprawdzenia gotowości jako kody i ostatnie wpisy dziennika diagnostycznego jako szablony
komunikatów (bez wartości). Dołączcie go do zgłoszenia razem z numerem scenariusza, krokami i tym, co pokazało
narzędzie Microsoftu. Zrzuty ekranu i eksporty z nazwami z katalogu przekazujcie tylko zgodnie z zasadami organizacji.

## 5. Wyniki

| # | Data | Wersja | Wynik (zgodne / różnice / błąd) | Uwagi i numer zgłoszenia |
|---|---|---|---|---|
| A1 | | | | |
| … | | | | |

Pilotaż kończy się, gdy wszystkie scenariusze A, G, E, P, PW, I i MS (A12–A21 tylko z czytnikiem kart, MS tylko z wersją
ze sklepu Microsoft Store) oraz lista kontrolna komputerów z rozdziału 3.2 (a także listy Watchdoga i Korespondencji,
jeśli są używane) mają wynik „zgodne” albo zgłoszone i poprawione różnice; wtedy wersję można uznać za gotową do pracy
na produkcji.
