<!-- DRAFT of the next release notes (docs/dev/releasing.md). Every user-visible change adds its paragraph here while it
     is being developed. `tools/release/release.sh` turns this file into docs/releases/v<version>.md: it drops this
     comment, fills {{VERSION}}, {{PREVIOUS}} and {{DOWNLOADS}}, and refuses to release while a TODO comment or an
     empty section is left. Sections "Nowe: ...", "Inne zmiany" and "Co dalej" may be removed or repeated; the others
     are required. Notes are in Polish with an English summary at the end. -->
Wersja poprawkowa **AD Manager {{VERSION}}** – poprawki wersji 0.16.0, bez nowych funkcji. Poprawione są **okno
PowerShell** (`Out-AdmGrid` otwiera najwyżej 10 okien siatki naraz, Ctrl+C przy pytaniu o hasło zatrzymuje polecenie,
alias `Out-Default` nie wycisza już okna, `-ResultSetSize` ogranicza wynik całego polecenia, dwa okna uruchomione w tej
samej chwili nie zostają bez dysków), **okna zasad grupy** (kopia zapasowa, aktualizacja szablonów ADMX, porównanie
dwóch GPO), **lista obiektów i puste listy**, **przeglądy kont i komputerów** z oknem *Zdalne akcje*, **kreator
zakładania kont** oraz **wiadomości do użytkowników i Korespondencja** – najczęściej to, co okno mówi po zatrzymaniu
albo błędzie. Zapis i odczyt obiektu nie wychodzą już **połączeniem z kontrolerem domeny, które właśnie się zerwało**, a
notatki prostują dwa miejsca notatek wersji 0.16.0: ostrzeżenie o sekretach w wynikach okna PowerShell i cztery cytaty
komunikatów. AdMng Watchdog działa bez zmian (zob. jego rozdział niżej).

> **Wersja zapoznawcza ({{VERSION}}).** Poprawki przeszły testy jednostkowe, testy modeli widoku na fałszywym katalogu,
> testy interfejsu na Windows (prawdziwe okna, także okno PowerShell z prawdziwym silnikiem nad fałszywym katalogiem),
> testy integracyjne na kontrolerze Samba AD, testy silnika PowerShell na Linuksie i Windows oraz test dymny
> opublikowanego `AdMng.exe`. **Na prawdziwej domenie Windows Server nie były jeszcze uruchamiane i nikt ich jeszcze nie
> obejrzał na ekranie** – Ctrl+C i Ctrl+Z w oknie PowerShell, fokus po działaniu pustej listy i wygląd uwagi
> o replikacji w wynikach kreatora sprawdziły tylko testy interfejsu na Windows. Nie sprawdzono ich też z prawdziwym
> czytnikiem ekranu (Narrator, NVDA).
> Lista kontrolna pilotażu ma nowy rozdział 3.8 – scenariusze I1–I8 odnowy interfejsu (wygląd, animacje, wiersz stanu,
> puste listy, pasek zadań, czytnik ekranu):
> [PILOTAZ.md](https://github.com/DarienRahl/AD_MNG/blob/v{{VERSION}}/docs/PILOTAZ.md).

## Pobieranie

{{DOWNLOADS}}

## Inne zmiany

- **Zapis i odczyt obiektu nie wychodzą już połączeniem z kontrolerem domeny, które właśnie się zerwało.** Okno
  połączenia rozkłada równoczesne operacje na kilka połączeń z tym samym kontrolerem domeny. Gdy jedno z nich zostało
  zerwane albo przestało odpowiadać pod innym żądaniem, żądanie, które w tej samej chwili miało nim wyjść, mogło jeszcze
  zostać nim wysłane i skończyć się błędem: od razu – przy zapisie, którego program nie powtarza, gdy ten mógł dotrzeć do
  serwera – albo dopiero po upływie limitu czasu żądania. Teraz pojedyncza operacja – zapis albo odczyt jednego obiektu –
  nie wychodzi połączeniem, o którym program już wie, że się zerwało, tylko innym połączeniem z tym samym kontrolerem
  domeny. Wyszukiwanie stronicowane (np. w oknie wyszukiwania) działa jak dotąd: jego strona wychodzi połączeniem, które
  wyszukiwanie dostało, także gdy to właśnie zostało zerwane, bo serwer wiąże z nim kolejne strony wyniku. Pierwsza
  strona przechodzi wtedy na inne połączenie, gdy serwer to połączenie zerwał; kolejna strona – i pierwsza, gdy
  połączenie przestało odpowiadać – może w tym samym wyścigu jeszcze zakończyć wyszukiwanie błędem. Był to rzadki wyścig,
  możliwy przy kilku operacjach naraz w jednym oknie.
- **Lista obiektów: pusty kontener z tekstem filtra, ponowiony pierwszy odczyt i *Wyczyść filtr* dużego kontenera.**
  Gdy w kontenerze bez obiektów wpisano tekst szybkiego filtra, lista mówiła *Żaden obiekt nie pasuje do filtra.* z
  działaniem *Wyczyść filtr*, choć tekst niczego nie ukrywał – a *Wyczyść filtr* prowadził tylko do drugiego zdania;
  teraz mówi *Brak elementów do pokazania w tym widoku.* z *Odśwież* (gotowy szybki filtr, np. *Włączone*, nadal liczy
  się jako filtr, bo filtruje na serwerze). Gdy pierwszy odczyt kontenera nie udał się albo zatrzymano go przed pierwszym
  obiektem, *Ponów* lub *Odśwież* w wierszu stanu – albo ponowne otwarcie tego samego kontenera – pokazywały pustą
  listę; teraz pokazują szare wiersze zastępcze pierwszego odczytu, dopóki nie przyjdą obiekty. *Wyczyść filtr* na
  bardzo dużym kontenerze (lista wirtualna VLV, gdzie tekst filtruje na serwerze) z włączonym gotowym szybkim filtrem i
  tekstem czytał kontener dwa razy – drugi raz po chwili, gdy minęło opóźnienie wpisywanego tekstu; teraz czyta go raz,
  od razu, także gdy włączony był sam tekst.
- **Puste listy: po działaniu wybranym klawiaturą fokus zostaje na liście.** Gdy lista obiektów (także w oknie *Znajdź*),
  lista obiektów zasad grupy albo lista szablonów certyfikatów nie miała wierszy, a operator przeszedł klawiszem Tab do
  działania pustej listy (*Wyczyść filtr*, *Wyczyść wyszukiwanie*, *Wyczyść filtry*, *Odśwież*) i nacisnął Enter, napis
  pustej listy znikał razem z przyciskiem, a fokus klawiatury trafiał do okna – kolejny Tab zaczynał od pierwszego
  elementu okna. Teraz fokus przechodzi na listę, więc strzałki i Tab działają od niej.
- **Dokładne ostatnie logowanie znowu mówi, dlaczego kontrolera domeny nie udało się odczytać.** W *Przeglądzie kont*
  (karta *Stan kont*) i w *Przeglądzie komputerów* wynik odczytu ze wszystkich kontrolerów domeny wymieniał tylko nazwy
  kontrolerów, z których nie udało się odczytać – jako „Brak odpowiedzi: dc02.contoso.test.”, także gdy kontroler
  odpowiedział, tylko odmówił. Teraz wiersz stanu podaje każdy z nich z powodem, np. „Nie udało się odczytać z:
  dc02.contoso.test (Upłynął limit czasu operacji); dc03.contoso.test (Odmowa dostępu).”, więc widać, czy kontroler jest
  niedostępny, czy brakuje uprawnień. W *Przeglądzie komputerów* wynik podaje teraz „Dokładne ostatnie logowanie odczytano
  na 1 z 3 kontrolerów domeny”, a nie „Odpowiedziało 1 z 3 kontrolerów domeny”, bo kontroler, który odmówił, też
  odpowiedział. Dziennik diagnostyczny nadal zapisuje tylko liczby, bez nazw kontrolerów.
- **Okno *Zdalne akcje* nazywa właściwą przyczynę, gdy nie może działać.** Gdy komputera nie udało się odczytać z
  katalogu, wiersz stanu okna podawał sam powód („Kontroler domeny jest niedostępny.”); teraz mówi też, czego nie udało
  się zrobić, i podaje kod: *Nie udało się odczytać komputera „KRK-PC101”: Kontroler domeny jest niedostępny. (LDAP
  52)*. Kopia komunikatu w dzienniku diagnostycznym mówiła przy każdej przyczynie, że komputer nie ma nazwy DNS; teraz
  zapisuje właściwą: obiekt nie jest komputerem, brak nazwy DNS, nieudany odczyt (z kodem) albo brak zdalnych akcji w tym
  programie. *Ping* w *Przeglądzie komputerów*, gdy nie udało się odczytać komputera, też podaje teraz kod błędu.
- **Zatrzymane sprawdzanie w kreatorze zakładania kont nie rusza już samo od nowa.** Gdy w trakcie sprawdzania (krok
  *Sprawdzenie*) poprawiono komórkę albo odznaczono wiersz, a potem – zanim sprawdzanie, które ta zmiana przerwała,
  zdążyło się zakończyć, np. w czasie długiego odczytu z kontrolera domeny – wybrano *Zatrzymaj* w wierszu stanu (albo
  *Anuluj* przycisku *Sprawdź ponownie*), ponowne wyliczenie, które czekało na tę zmianę, zaczynało się chwilę później i
  przykrywało uwagę o zatrzymaniu. Teraz *Zatrzymaj* odwołuje je razem ze sprawdzaniem: krok mówi, że sprawdzanie
  zatrzymano, a *Podgląd* i tak wylicza wiersze jeszcze raz, z tą zmianą. Był to rzadki przypadek.
- **Uwaga o replikacji w wynikach kreatora zakładania kont wygląda jak informacja.** Od 0.16.0 miała ikonę informacji,
  ale w kolorze ostrzeżenia, jak ikony pozostałych uwag nad wynikami (zatrzymanie po pierwszym koncie, konta zostawione
  wyłączone, UPN w innej domenie lasu), więc jednocześnie informowała i ostrzegała. Teraz jest zwykłą uwagą
  informacyjną – ikona i tekst w szarym kolorze tekstu pomocniczego, jak inne uwagi informacyjne – a pozostałe uwagi
  zostają ostrzeżeniami.
- **Okna *Przywróć z kopii zapasowej* i *Importuj ustawienia* nie mówią już „Brak kopii zapasowych w folderze” o
  folderze, którego nie odczytały.** Gdy folderu z kopiami nie udało się odczytać, a potem zatrzymano (*Zatrzymaj*)
  odczyt kolejnego folderu – np. na udziale, który nie odpowiada – wiersz stanu po zamknięciu komunikatu o zatrzymaniu
  podawał, że w folderze nie ma kopii, a powód pustej listy znikał. Teraz zatrzymany odczyt zostawia listę i jej powód
  tak, jak były: wiersz znowu mówi, dlaczego listy nie wczytano, z przyciskiem *Ponów*, a liczbę kopii w folderze
  podaje dopiero po odczycie, który się udał.
- **Kopia zapasowa GPO odmienia liczbę GPO.** Zatrzymana albo nieudana kopia jednego GPO – w oknie *Kopia zapasowa
  obiektów zasad grupy* i w kopii przed usunięciem GPO (*Utwórz kopię zapasową przed usunięciem*) – mówiła „zapisano 0 z
  1 obiektów GPO” i „Nie udało się utworzyć kopii zapasowych 1 z 1 obiektów GPO” – teraz „z 1 obiektu GPO” (po angielsku
  „0 of 1 GPO was written”, „1 of 1 GPO”).
- **Okno *Aktualizacja szablonów ADMX* nie zostaje już z paczką bez plików i bez *Ponów*.** Gdy po zmianie wybranych
  języków paczki albo opcji *Zastąp stare szablony z tą samą przestrzenią nazw* trwało porównanie z magazynem
  centralnym, a operator w tym czasie wczytał inną paczkę (plik, folder, szablony tego komputera, pobranie), wczytywanie
  przerywało porównanie bez słowa. Jeśli nowej paczki nie wczytano – błąd albo *Zatrzymaj* – okno pokazywało poprzednią
  paczkę bez listy plików, bez podsumowania i bez niczego, co porównałoby ją ponownie. Teraz po zamknięciu komunikatu
  wczytywania wiersz stanu mówi, że porównanie przerwano, aby wczytać inną paczkę, i że pliki nie są pokazane, z
  przyciskiem *Ponów*. Porównanie po aktualizacji magazynu jest jej ostatnim etapem: źródła paczek, języki i opcje
  czekają na nie tak jak przy wczytywaniu (zmiana wybranych języków w tym czasie przerywała je i wiersz nie mówił już, co
  aktualizacja zapisała), a wynik aktualizacji – *Magazyn centralny zaktualizowany: …* – wiersz podaje także wtedy, gdy
  to porównanie zatrzymano albo się nie udało.
- **Porównanie dwóch GPO: nieudany eksport w trakcie porównania i uwaga o SYSVOL po zatrzymanym odświeżeniu.** Wiersze
  porównania są widoczne, zanim skończy się wczytywanie szablonów administracyjnych, więc *Eksportuj CSV…* można wybrać
  już wtedy; eksport, który się w tym czasie nie udał (np. plik jest otwarty w innym programie albo brak uprawnień do
  folderu), nie był nigdzie zgłaszany. Teraz mówi o nim powiadomienie, a wiersz stanu zostaje przy trwającym porównaniu
  i jego *Zatrzymaj*. Uwaga nad wierszami o tym, czego nie porównano (SYSVOL niedostępny), znikała, gdy *Odśwież*
  zatrzymano albo się nie udało, choć wiersze poprzedniego porównania zostawały – teraz zostaje razem z nimi.
- **Okno *Wyślij wiadomość do użytkowników*: wybór z paska transportu czeka, aż okno skończy pracę.** Gdy wiadomości nie
  pasowały do transportu (np. AdMng Watchdog nie przyjmuje obrazów), pasek nad przyciskiem *Wyślij* oferuje *Wyślij
  bezpośrednio przez SMTP* i *Wyślij bez obrazów*. Gdy po tym ponownie wybrano *Przygotuj podgląd*, pasek – dotyczący
  jeszcze poprzedniego podglądu – był widoczny przez cały odczyt kont, a jego przyciski działały: *Wyślij bezpośrednio
  przez SMTP* przerywał bez słowa przygotowywanie nowego podglądu i wysyłał wiadomości poprzedniego. Teraz oba przyciski
  znikają z paska, dopóki okno przygotowuje podgląd; nowy podgląd zamyka pasek, a przy ponownym *Wyślij* pasek wraca,
  jeśli wiadomości nadal nie pasują.
- **Korespondencja: dwa okna, które wysyłają naraz, nie kończą się błędem zapisu „Już wysłane”.** Gdy dwa okna połączenia
  jednego programu wysyłały w tym samym czasie, jedno z nich mogło czekać na zapis do dziennika *Już wysłane* dłużej niż
  15 s i zgłosić błąd, bo drugie zajmowało plik raz po raz. Teraz okna jednego programu zapisują po kolei, w kolejności,
  w jakiej zaczęły.
- **Korespondencja: plik listy *Nie wysyłać*, którego nie udało się wczytać, to jedna odpowiedź.** Gdy wśród plików
  wybranych w *Nie wysyłać → Z pliku…* był taki, którego nie udało się wczytać, karta *Odbiorcy* mówiła najpierw, że
  adresy dodano, a zaraz potem to samo z nazwą pliku, którego nie wczytano; w czasie odczytu z katalogu były to dwa
  powiadomienia, pierwsze jako sukces. Teraz wiersz stanu podaje jedną uwagę – ile adresów dodano i którego pliku nie
  wczytano – a w czasie odczytu z katalogu jest to jedno powiadomienie z ostrzeżeniem.
- **Korespondencja: zdania o tym, co wybrać dalej, nazywają przyciski tak jak okno.** Wynik zatrzymanej wysyłki, wersji
  roboczych albo testu i wysyłki z błędami (karta *Wysyłka*) oraz zatrzymanego wyszukiwania właścicieli skrzynek (karta
  *Skrzynki*) mówił „Naciśnij „Wyślij”, …”, a nazwy przycisków były wpisane w zdania na stałe. Teraz mówią „Wybierz
  „Wyślij”, …”, jak pozostałe okna programu, a nazwy przycisków (*Wyślij*, *Utwórz wersje robocze*, *Test do siebie*,
  *Ponów nieudane*, *Ponów*) i pola *Pomijaj już wysłane* biorą z tych samych tekstów co okno. Zatrzymane wczytywanie
  jednego pliku odbiorców mówi „po 0 z 1 pliku”, a nie „po 0 z 1 plików” (po angielsku „after 0 of 1 file”).
- **Okno PowerShell: `Out-AdmGrid` otwiera najwyżej 10 okien siatki naraz.** Każde wywołanie otwierało nowe okno, więc
  pętla w rodzaju `foreach ($u in Get-AdmUser) { $u | Out-AdmGrid }` otwierała okno dla każdego obiektu. Teraz, tak jak
  `Open-AdmObject` otwiera najwyżej 10 okien, naraz otwartych jest najwyżej 10 okien siatki: wywołanie, gdy 10 jest
  otwartych, żadnego nie otwiera i kończy się błędem *Otwartych jest już 10 okien siatki Out-AdmGrid – najwięcej, ile może
  być naraz: nie otwarto siatki. Zamknij któreś z nich i uruchom polecenie ponownie.* (po angielsku *10 grid windows of
  Out-AdmGrid are already open …*); zamknięte okno siatki zwalnia miejsce.
- **Okno PowerShell: Ctrl+C przy pytaniu o hasło zatrzymuje polecenie.** Gdy polecenie pytało o hasło (`Read-Host
  -AsSecureString`, obowiązkowy parametr typu `SecureString`), Ctrl+C w polu hasła nic nie robiło, choć instrukcja mówi,
  że Ctrl+C zatrzymuje polecenie. Teraz zatrzymuje je jak w każdym innym miejscu wiersza poleceń, a to, co wpisano w pole
  hasła, od razu jest odrzucane.
- **Okno PowerShell: Ctrl+Z nie przywraca już polecenia, które zostało uruchomione.** Po *Enter* wiersz poleceń jest pusty,
  ale Ctrl+Z przywracało w nim uruchomione polecenie – także takie, którego historia nie zapamiętuje, bo zawiera hasło
  jawnym tekstem – a po odpowiedzi na pytanie polecenia tę odpowiedź. Teraz Ctrl+Z cofa tylko to, co wpisano od tej chwili;
  wiersz z historii albo podpowiedź (Tab) da się cofnąć jak dotąd.
- **Okno PowerShell: uwaga o rejestrowaniu modułów i pytanie o tryb zaufany mówią dokładniej, co się dzieje.** Uwaga o
  rejestrowaniu modułów (zasady grupy) mówi teraz, że szczegóły poleceń zapisywane w dzienniku zdarzeń mogą obejmować ich
  wyniki, także dane z katalogu – tak jak mówi to instrukcja. Pytanie przed włączeniem trybu zaufanego i wiersz stanu w tym
  trybie mówią, że kod .NET działa w procesie programu i może sięgnąć do sesji katalogu okna i jej poświadczeń, a zamiast
  „dziennika audytu i wycofywania” nazywają to, czego zmiana z pominięciem planu nie ma, tak jak program: dziennik sesji i
  cofanie zmian (po angielsku *session log* i *Undo*).
- **Sprostowanie do notatek 0.16.0: sekrety z wyników okna PowerShell może zapisać także rejestrowanie modułów.** Notatki
  wersji 0.16.0 (*Zasady PowerShella tego komputera*) mówiły, że wyniki okna pokazują te same sekrety, które pokazuje
  Edytor atrybutów (np. hasło LAPS jawnym tekstem), więc przy włączonej transkrypcji trafią one do transkrypcji. Nie
  tylko tam: rejestrowanie modułów włączone zasadą grupy zapisuje w dzienniku zdarzeń *PowerShellCore/Operational*
  szczegóły poleceń (zdarzenie 4103), wśród których mogą być ich wyniki – także te sekrety. Program działał tak samo
  w 0.16.0; poprawione jest ostrzeżenie, a uwaga okna o rejestrowaniu modułów mówi to teraz z góry (wyżej). Gdy zasady
  włączają transkrypcję albo rejestrowanie modułów, nie oglądaj w oknie wrażliwych atrybutów (haseł LAPS, haseł
  odzyskiwania BitLockera) – tak jak radzi rozdział 8 instrukcji okna (POWERSHELL.md).
- **Sprostowanie do notatek 0.16.0: cytaty komunikatów.** Notatki wersji 0.16.0 cytowały cztery komunikaty inaczej, niż
  brzmią w programie: odświeżenie zasad w oknie *Zdalne akcje* kończy się komunikatem „KRK-PC101: zasady odświeżone
  (zasady komputera przetworzono …)”, a nie „KRK-PC101: zasady grupy odświeżone”; podpowiedź o wygenerowanym kluczu
  podpisu webhooka mówi „Po zapisaniu konfiguracji nie będzie już widoczny.”, a nie „pokazany tylko raz”; uwaga dla roli
  Viewer brzmi „Wymaga roli administratora Watchdog”, a nie „Wymaga roli administratora”; wynik aktualizacji magazynu
  centralnego kończy się zdaniem „Kopię zapasową zapisano w …”, a nie „Kopia zapasowa zapisana w …”. Program działał tak
  samo w 0.16.0; poprawione są tylko cytaty.
- **Okno PowerShell: alias albo funkcja o nazwie `Out-Default` nie wycisza już okna.** Okno kończy każde polecenie
  poleceniem `Out-Default` i szukało go po nazwie, więc jeden wiersz w rodzaju `Set-Alias Out-Default Out-Null -Scope
  Global` albo `function global:Out-Default { }` sprawiał, że żadne następne polecenie nie pokazywało w oknie wyników,
  błędów ani tego, co wypisały programy konsolowe. Teraz okno zawsze kończy polecenie własnym `Out-Default` silnika
  PowerShell, bez względu na aliasy i funkcje sesji. Nie działa na nie też już wartość domyślna parametru: po wierszu
  `$PSDefaultParameterValues['Out-Default:Transcript'] = $true` (albo `'*:Transcript'`) żadne następne polecenie nie
  pokazywało w oknie wyników ani tego, co wypisały programy konsolowe (widać było tylko błędy, ostrzeżenia, komunikaty
  szczegółowe i informacyjne oraz to, co wypisał `Write-Host`). Rejestrowanie modułów (zasady grupy) zapisuje polecenia
  okna tak jak dotąd; przy `Out-Default` zapisuje teraz także `Transcript` równe `False`.
- **Okno PowerShell: `-ResultSetSize` ogranicza wynik całego polecenia.** Pomoc mówi „najwięcej obiektów do zwrócenia”, ale
  limit obowiązywał każdy odczyt osobno: `'jan.kowalski', 'anna.nowak', 'piotr.zielinski' | Get-AdmUser -ResultSetSize 2`
  zwracało trzy obiekty, a `Get-AdmGroupMember -ResultSetSize 10` dla kilku grup – do 10 członków każdej. Teraz polecenie
  zwraca najwyżej tyle obiektów, ile podano, liczonych po wszystkich tożsamościach, grupach i danych z potoku, a po
  osiągnięciu limitu nic więcej nie czyta i nie zgłasza dalszych tożsamości ani jako nieznalezionych, ani jako
  nieprawidłowych. `-SearchBase`, które nie jest nazwą wyróżniającą, jest błędem także obok tożsamości podanych jako nazwy
  wyróżniające (takie tożsamości nadal czyta się tam, gdzie są); dotąd polecenie przyjmowało je bez słowa.
- **Okno PowerShell: dwa okna PowerShell uruchomione w tej samej chwili nie zostają już bez dysków.** Gdy dwa okna (na
  przykład z dwóch okien połączenia) uruchamiały PowerShell jednocześnie jako pierwsze w programie, silnik PowerShell mógł
  przygotować jedną z sesji bez dostawców: bez dysków `Env:`, `Variable:`, `Alias:` ani systemu plików, więc `$env:NAZWA` było
  puste bez błędu, a `Get-Location` i `Get-ChildItem` kończyły się błędem. To wyścig w samym silniku (jego pamięć podręczna
  poleceń i dostawców wypełnia się w dwóch krokach bez blokady). Teraz program przygotowuje sesje po kolei i sprawdza, czy
  sesja ma dostawców i polecenia silnika; gdyby nie miała, przygotowuje ją ponownie, a w ostateczności okno mówi, że nie
  udało się uruchomić PowerShella, zamiast działać bez dysków.

## AdMng Watchdog {{VERSION}}

- Bez zmian w działaniu usługi i bez migracji bazy. Pakiet jest zbudowany ponownie ze wspólną biblioteką LDAP, w której
  pojedyncza operacja nie wychodzi już połączeniem, o którym program wie, że się zerwało (pierwszy punkt *Innych
  zmian*). W usłudze ten wyścig jest prawie nieosiągalny: na Linuksie jedno połączenie prowadzi naraz tylko jedno
  żądanie, a żądanie, przy którym połączenie się zerwało albo które nie dostało odpowiedzi w czasie, oznacza swoje
  połączenie jako zerwane, zanim może nim wyjść następne – z jednym wyjątkiem: gdy spóźniona odpowiedź na wyszukiwanie,
  które przekroczyło limit czasu, nadejdzie akurat wtedy, gdy usługa porzuca to połączenie. Odczyt jednego obiektu, który
  wtedy czekał na to połączenie, wychodzi teraz innym połączeniem z tym samym kontrolerem domeny, a nie porzuconym; strona
  wyszukiwania stronicowanego wychodzi nim jak dotąd. Aktualizacja nie jest potrzebna.

## Aktualizacja z {{PREVIOUS}}

- **AD Manager:** rozpakuj archiwum w miejsce poprzedniego; ustawienia w `%APPDATA%\AdMng` zostają bez zmian.
- **AdMng Watchdog:** aktualizacja nie jest potrzebna (bez zmian w działaniu – poprawka wspólnej biblioteki LDAP dotyczy
  usługi tylko w wąskim wyścigu opisanym wyżej); pakiet {{VERSION}} można zainstalować
  `apt install ./admng-watchdog_{{VERSION}}-1_amd64.deb`.
- **Powrót do {{PREVIOUS}}:** bez ograniczeń (ta wersja nie dodaje ustawień).

## Znane ograniczenia

- **Nie sprawdzone na prawdziwej domenie Windows Server ani na ekranie:** poprawki tej wersji sprawdzały testy
  automatyczne. Ctrl+C przy pytaniu o hasło i Ctrl+Z w oknie PowerShell, fokus po działaniu pustej listy wybranym
  klawiaturą i wygląd uwagi o replikacji w wynikach kreatora sprawdziły tylko testy interfejsu na Windows; nikt ich nie
  oglądał na ekranie ani nie słuchał z czytnikiem ekranu. Pilotaż: rozdział 3.8 (I1–I8) i scenariusze okna PowerShell
  PW1–PW12.
- **Połączenie z kontrolerem domeny, które właśnie się zerwało:** poprawkę sprawdzają testy jednostkowe, które zrywają
  połączenie dokładnie w tej chwili; samego wyścigu nie odtworzono na prawdziwym kontrolerze domeny. Wyszukiwanie
  stronicowane może w tym wyścigu nadal zakończyć się błędem (zob. *Inne zmiany*).
- **Korespondencja:** po kolei zapisują do dziennika *Już wysłane* tylko okna jednego programu. Dwa osobno uruchomione
  programy AD Manager, które wysyłają w tej samej chwili, czekają na siebie jak dotąd tylko przez blokadę pliku
  dziennika – najwyżej 15 s, potem wysyłka zgłasza błąd zapisu.
- **Błędy samego silnika PowerShell 7.6:** przygotowanie dwóch pierwszych sesji naraz (zob. *Inne zmiany*) i zatrzymanie
  zadania `ForEach-Object -Parallel -AsJob` (tryb zaufany) w chwili, gdy silnik otwiera runspace jednego z jego zadań
  podrzędnych, to wyścigi w silniku, nie w oknie. Program omija je po swojej stronie, ale kod .NET trybu zaufanego,
  który sam zatrzyma takie zadanie w tej chwili, nadal może zakończyć program. Opisy obu błędów dla projektu PowerShell
  są przygotowane, ale jeszcze nie zgłoszone. Zadanie podrzędne zatrzymane, gdy silnik wczytuje moduł jego pierwszego
  polecenia, wykonuje jeszcze następną instrukcję (instrukcja okna, rozdział 7).
- Wszystkie ograniczenia z wersji {{PREVIOUS}} obowiązują nadal.

## Co dalej

Pilotaż według listy kontrolnej [PILOTAZ.md](https://github.com/DarienRahl/AD_MNG/blob/v{{VERSION}}/docs/PILOTAZ.md),
także jej nowego rozdziału 3.8. Dalej **szkielet strony** (V3: nagłówek strony, karta paska narzędzi, pasek listy),
**wystawianie certyfikatów** z szablonów urzędu (P2), **powłoka** (V4: pasek tytułu z wyszukiwaniem, obszary, strona
startowa) i **DNS i DHCP** (ścieżka N). AdMng Watchdog na razie nie dostaje nowych funkcji – wrócimy do niego później.

## English summary

AD Manager {{VERSION}} (preview) is a fix release of 0.16.0 with no new feature. In the **PowerShell window**
`Out-AdmGrid` opens at most 10 grid windows at a time, Ctrl+C at a password question stops the command, Ctrl+Z no longer
brings back a line that ran, an alias or function named `Out-Default` or a default value of its `-Transcript` no longer
silences the window, `-ResultSetSize` limits what the whole command returns, and two windows started at the same moment
no longer get a session without drives
([POWERSHELL.md](https://github.com/DarienRahl/AD_MNG/blob/v{{VERSION}}/docs/en/POWERSHELL.md)). The 0.16.0 notes named
only transcription as a record of the secrets the window's results can show; module logging can record them too, and
the window's note on module logging now says so. Four messages that the 0.16.0 notes quoted differently from the program
are quoted correctly here. The **Group Policy windows** (GPO backup, the ADMX central store update, the comparison of
two GPOs – [GROUP-POLICY.md](https://github.com/DarienRahl/AD_MNG/blob/v{{VERSION}}/docs/en/GROUP-POLICY.md)), the
**object list** and empty lists, the **account and computer reviews** – each domain controller that could not be read
is named with the reason – and the remote actions window
([COMPUTERS.md](https://github.com/DarienRahl/AD_MNG/blob/v{{VERSION}}/docs/en/COMPUTERS.md)), the bulk account
wizard, the message window and **Korespondencja**
([CORRESPONDENCE.md](https://github.com/DarienRahl/AD_MNG/blob/v{{VERSION}}/docs/en/CORRESPONDENCE.md)) are fixed,
mostly in what they say after a stop or a failure. A single write or read of one object no longer goes out on a
connection to the domain controller that the program already knows has broken. AdMng Watchdog is unchanged apart from
that: the package is rebuilt, and in the service the shared LDAP fix matters only in a narrow race after a search timed
out, when a single-object read waiting for that connection now takes another one (a paged search still uses it, as
before); no update is needed. Not yet piloted on a real Windows Server domain; the fixes were checked by automated
tests, not by eye or with a real screen reader
([PILOT.md](https://github.com/DarienRahl/AD_MNG/blob/v{{VERSION}}/docs/en/PILOT.md)).
