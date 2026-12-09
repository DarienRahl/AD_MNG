<!-- DRAFT of the next release notes (docs/dev/releasing.md). Every user-visible change adds its paragraph here while it
     is being developed. `tools/release/release.sh` turns this file into docs/releases/v<version>.md: it drops this
     comment, fills {{VERSION}}, {{PREVIOUS}} and {{DOWNLOADS}}, and refuses to release while a TODO comment or an
     empty section is left. Sections "Nowe: ...", "Inne zmiany" and "Co dalej" may be removed or repeated; the others
     are required. Notes are in Polish with an English summary at the end. -->
Wersja {{VERSION}} programu **Sternik AD** – szybkiej konsoli Active Directory, która zastępuje przystawkę `dsa.msc` –
przynosi **wyszukiwanie właściciela karty**: zeskanowana karta albo wpisany numer pokazuje osobę, do której karta jest
przypisana – program szuka numeru w każdym typowym zapisie, w atrybucie kart i w najwyżej dwóch wybranych atrybutach
dodatkowych (np. we własnym atrybucie systemu kontroli dostępu). Nowe jest też **okno ustawień**: jedenaście kategorii
z wyszukiwaniem, znacznikami zmienionych wartości, przywracaniem wartości domyślnych oraz **eksportem i importem
ustawień**, a w nim nowe ustawienia – m.in. połączenie od razu po uruchomieniu, kontener otwierany po połączeniu, limity
czasu oraz separator i kodowanie plików CSV. Tytuły głównych okien kończą się teraz nazwą programu, a nazwę instancji
i przedrostek tematu powiadomień usługi **Sternik Watchdog** zmienia się w programie (rozdziały niżej). Wersja
{{VERSION}} wychodzi przed pilotażem na Windows Server AD i przed podpisywaniem kodu – tak zdecydował właściciel
projektu; jedno i drugie to cele wydań po wersji 1.0
([CELE.md](https://github.com/DarienRahl/AD_MNG/blob/v{{VERSION}}/docs/CELE.md#cele-po-wersji-10-propozycja)).

> **Przed pilotażem ({{VERSION}}).** Ta wersja przeszła testy jednostkowe, testy modeli widoku na fałszywym katalogu,
> testy interfejsu na Windows (prawdziwe okna – także wyszukiwanie właściciela karty z symulowanymi klawiszami czytnika
> i okno ustawień), test dymny opublikowanego `AdMng.exe` (z każdą kategorią okna ustawień), testy integracyjne na
> kontrolerze Samba AD (wyszukiwanie właściciela karty także w laboratorium z własnymi atrybutami kart), testy silnika
> PowerShell na Linuksie i Windows, scenariusz laboratoryjny usługi Sternik Watchdog oraz test instalacji jej pakietów
> w kontenerach Debiana 12 i 13. **Na prawdziwej domenie Windows Server nie była jeszcze uruchamiana:** wyszukiwania
> właściciela karty nikt nie sprawdził z prawdziwym czytnikiem, okna ustawień nikt nie obejrzał na ekranie ani nie
> sprawdził z czytnikiem ekranu, a usługa Sternik Watchdog nie przeszła jeszcze pilotażu na kontrolerach domeny Windows
> Server. Potwierdzą to scenariusze A18–A21 i I9 oraz pilotaż usługi.
> Lista kontrolna pilotażu: [PILOTAZ.md](https://github.com/DarienRahl/AD_MNG/blob/v{{VERSION}}/docs/PILOTAZ.md).

## Pobieranie

{{DOWNLOADS}}

## Nazwy w oknach, zdarzeniach i pakietach

Program nazywa się **Sternik AD**, a usługa – **Sternik Watchdog**, i tak są teraz podpisane tytuły okien (kończą się
nazwą programu zamiast „Użytkownicy i komputery usługi Active Directory”), okno *O programie*, komunikaty, raport
problemu, okno PowerShell, nagłówek eksportowanych skryptów, powiadomienia usługi, opisy pakietów i dokumentacja. Bez
zmian zostaje wszystko, na czym może polegać instalacja albo skrypt: plik `AdMng.exe` i archiwum
`AdMng-<wersja>-win-x64.zip`, folder ustawień `%APPDATA%\AdMng` (ustawienia, profile połączeń, zapisane widoki
i dziennik Korespondencji działają dalej), pliki eksportu widoków, filtrów i szablonów (starsze i nowsze wersje czytają
je nawzajem), polecenia `…-Adm…` okna PowerShell, pakiety `admng-watchdog` i `admng-openwec` z ich plikami
konfiguracyjnymi, jednostki systemd, konto `ADMNG-WD$`, nazwy obiektów GPO z instrukcji, adresy API i nagłówki
`X-AdMng-*`.

- **Dla zespołu bezpieczeństwa:** zdarzenie 4103 (rejestrowanie modułów PowerShell) podaje teraz w polu *Host Name*
  `Sternik AD PowerShell`. Reguły SIEM, które szukają w tym polu wartości z wcześniejszych wersji, trzeba poprawić;
  pole *Host Application* (`AdMng.exe`) i transkrypcje się nie zmieniły. Krótkotrwałe zadanie harmonogramu, które
  rejestruje akcja zdalna odświeżania zasad grupy zalogowanych użytkowników, ma teraz opis „Sternik AD: Group Policy
  refresh of the logged-on users” – widać go w Harmonogramie zadań i w zdarzeniu 4698.
- Skrypty, które szukają okna po tytule (np. AutoHotkey z „Active Directory Users and Computers”), trzeba przestawić na
  `Sternik AD` albo na nazwę procesu `AdMng.exe`. Menedżer zadań i właściwości pliku `AdMng.exe` podają teraz opis
  i nazwę produktu „Sternik AD”.
- Przycisk szczegółów zdarzenia na karcie Watchdog, który otwiera obiekt, nazywa się teraz *Pokaż obiekt* – otwiera
  obiekt w jego bieżącej lokalizacji (wymaga połączenia z domeną obiektu), a usunięty obiekt – w Koszu AD.
- Pobieranie szablonów administracyjnych (Edge, Chrome, Firefox) przedstawia się serwerom jako `SternikAD/1.0` – ważne
  tylko wtedy, gdy serwer proxy przepuszcza żądania według nagłówka `User-Agent`: lista dozwolonych potrzebuje tej
  wartości.

## Nowe: Wyszukiwanie właściciela karty

**Gdzie:** Narzędzia → *Znajdź właściciela karty…* (Ctrl+Shift+K) albo paleta poleceń (wpisz „kart”).

- Zeskanuj kartę (czytnik w trybie klawiatury) albo wpisz wydrukowany numer – okno pokazuje osobę, do której karta jest
  przypisana: zdjęcie (można je wyłączyć: *Pokazuj zdjęcia*), imię i nazwisko, login, dział, stanowisko i stan konta
  (włączone, wyłączone, zablokowane, wygasłe). Szuka wśród użytkowników, `inetOrgPerson` i kontaktów; wystarczy konto
  z prawem odczytu, np. w recepcji albo w ochronie.
- Karta jest szukana w atrybutach wybranych w ustawieniach kart (⚙ w oknie wyszukiwania albo *Ustawienia…* w *Przypisz
  karty…*; domyślnie w atrybucie, który zapisuje *Przypisz karty…*, a w polu *Szukaj także w* można wskazać jeszcze dwa,
  np. własny atrybut `uLLegPracCSN`), w każdym typowym zapisie: szesnastkowo i dziesiętnie, w obu kolejnościach bajtów,
  z separatorami i zerami wiodącymi lub bez; okno mówi, w jakim formacie znalazło numer.
- Kilku właścicieli, brak właściciela (z listą sprawdzonych form i pełnym przeszukaniem zapisanych wartości), historia
  wyszukiwań tylko w pamięci okna.
- Akcje: właściwości, pokaż w drzewie, kopiuj, *Przypisz nową kartę…* (nowa karta zastępuje starą; tylko gdy karta
  została znaleziona w atrybucie, który zapisuje *Przypisz karty…*), *Użyj tego formatu przy przypisywaniu kart* (format,
  w którym system kontroli dostępu zapisał znalezioną kartę, staje się formatem *Przypisz karty…*), *Wyszukaj ponownie*.
- Gdy to okno jest otwarte, bardzo szybkie wpisywanie zakończone klawiszem Enter w innych oknach programu jest
  zatrzymywane – także automatyczne wpisywanie hasła przez menedżer haseł.
- Instrukcja: [KARTY.md, rozdziały 11 i 12](https://github.com/DarienRahl/AD_MNG/blob/v{{VERSION}}/docs/KARTY.md#11-wyszukiwanie-właściciela-karty).

## Nowe: okno ustawień

**Gdzie:** Narzędzia → *Ustawienia* (Ctrl+,).

- Nowy układ okna: po lewej pole *Szukaj w ustawieniach* i jedenaście kategorii w trzech grupach (*Ogólne*,
  *Połączenia*, *Listy i eksport*, *Zmiany*; *Wiadomości e-mail*, *Korespondencja (Outlook)*, *Karty*, *Komputery*,
  *Zasady grupy i certyfikaty*, *Watchdog*; *Zapisane dane*), po prawej strona wybranej kategorii: nagłówek z jednym
  zdaniem opisu i rozdziałem instrukcji, który ją opisuje (*Przewodnik: USTAWIENIA.md, rozdział 3 „Listy i eksport”*), a
  pod nim każde ustawienie na własnej karcie z jednym zdaniem, co robi; dłuższe działy (np. *Bezpośrednio przez SMTP*,
  *Zdalne akcje*) są w rozwijanych kartach. Okno można powiększać; przy najmniejszym rozmiarze mieści się na ekranie
  1366 × 768 przy skalowaniu 125 %, a lista kategorii nie musi się przewijać. Jasny, ciemny i duży kontrast.
- Preferencja, która różni się od domyślnej, ma znacznik *Własne* (podpowiedź: wartość domyślna), a pusta wartość
  konfiguracji (np. nadawca, serwer SMTP, reguły umieszczania komputerów, adres usługi Watchdog) – napis *Nie ustawiono*.
  Ustawienie zmieniane w oknie, które różni się od domyślnego, ma przycisk przywracający wartość domyślną (karty tylko do
  odczytu go nie mają); na dole strony *Przywróć domyślne w tej kategorii*, a w *Zapisanych danych*
  *Przywróć wszystkie domyślne…* (konfiguracja – m.in. nadawca i serwer SMTP, WinRM – tylko po zaznaczeniu pola). Nic
  nie zmienia się przed kliknięciem *Zapisz*.
- Liczba niezapisanych zmian jest na dole okna, a kategoria ze zmianami ma kropkę na liście; kategoria z niepoprawną
  wartością ma znak błędu, a przycisk *Pokaż* przy komunikacie o błędzie przechodzi do niej, otwiera kartę tej wartości
  (także zwiniętą, np. *Zwroty grzecznościowe*) i ustawia w niej kursor. Zamknięcie okna z niezapisanymi zmianami
  (*Anuluj*, Esc albo przycisk zamykania okna) pyta *Odrzucić niezapisane zmiany (N)?* – Enter i Esc odpowiadają „nie” i
  okno zostaje. *Zapisz* zapisuje tylko wartości zmienione w oknie; bez żadnej zmiany niczego nie zapisuje (plik
  ustawień zostaje bez zmian).
- Wyszukiwanie (Ctrl+F albo F3) przeszukuje nazwy, opisy i słowa kluczowe ustawień – bez polskich znaków też
  (*wyglad* znajduje *Wygląd*), a w polskim interfejsie także angielskie nazwy techniczne (SMTP, TLS, CSV). Enter otwiera
  pierwszy wynik: kategorię, rozwiniętą kartę i jej pole, wyróżnione na chwilę; Esc czyści pole wyszukiwania. Wyniki
  są pogrupowane według kategorii, z jej nazwą nad grupą; kliknięcie kategorii na liście kończy wyszukiwanie i pokazuje
  jej stronę. Ctrl+Tab i Ctrl+Shift+Tab przechodzą między kategoriami. Nagłówek strony zostaje na miejscu, gdy karty się
  przewijają.
- Ustawienia, które dotąd można było zmienić tylko w pliku albo tylko w menu, są w oknie: strefa czasowa dat i podgląd
  sformatowany wiadomości, próg potwierdzenia, czas przechowywania dziennika „już wysłane” i wzorzec pliku z Pobranych
  Korespondencji, komentarz kopii zapasowej GPO, *Kopia przed usunięciem*, zasady grupy i usługi kluczy publicznych w
  drzewie. *Zapisane dane* liczą zapisane widoki, filtry, zestawy kontroli, profile nazewnictwa, zapytania dzienników i
  szablony – liczby pochodzą z ustawień, nic odczytanego z katalogu nie jest przechowywane.
- **Nowe ustawienia** (wszystkie domyślnie działają jak dotąd):
  - *Ogólne → Po uruchomieniu*: *Od razu połącz (ostatnie połączenie)* – pierwsze okno programu łączy się od razu
    ostatnim zapisanym połączeniem, ale tylko wtedy, gdy używa ono Twojego konta Windows (nigdy nie jest potrzebne
    hasło). Przytrzymanie Shift podczas uruchamiania pokazuje okno połączenia; nowe okno (Ctrl+Shift+N) i *Rozłącz*
    pokazują je zawsze. Nieudane połączenie zostawia okno połączenia z komunikatem, jak po kliknięciu *Połącz*.
  - *Ogólne → Powiadomienia*: komunikaty w rogu okna znikają jak dotąd (5–12 s, błędy najpóźniej), dwa razy wolniej
    albo zostają, aż je zamkniesz – piąty komunikat nadal zastępuje najstarszy.
  - *Połączenia → Po połączeniu otwórz*: domenę (jak dotąd), ostatni kontener tej domeny albo wybrany przypięty
    kontener. Kontener spoza domeny albo już nieistniejący otwiera domenę, a karta mówi dlaczego; gdy kontroler domeny
    nie odpowie w porę albo jest zajęty, karta otwiera wybrany kontener i sama pokazuje błąd odczytu, jak każda lista.
    *Rozłącz* albo *Zmień kontroler domeny* w trakcie tego odczytu nie kończy się komunikatem o błędzie, a karta
    kontenera klikniętego w tym czasie w drzewie pozostaje wybrana – program nie dokłada drugiej. W *Zaawansowanych*
    limit czasu zapytania (15–120 s, domyślnie 60) i łączenia (3–60 s, domyślnie 10) – od następnego połączenia;
    *Zmień kontroler domeny* zachowuje limity bieżącego połączenia.
  - *Listy i eksport*: *Wygasające w ciągu (dni)* (2–365, domyślnie 30) dla szybkiego filtru i wbudowanego widoku
    wygasających kont oraz znacznika wygasającego konta w wyszukiwaniu właściciela karty (przegląd kont ma własną liczbę);
    *Wiersz szybkich filtrów* – przycisk na pasku narzędzi i *Widok → Pokaż filtry* są teraz zapamiętywane i działają we
    wszystkich oknach naraz (także w wynikach okna *Znajdź*), jak panel szczegółów; *Przywróć domyślne kolumny* i
    *Wyczyść* ostatnie lokalizacje (po kliknięciu *Zapisz*; otwarte listy wracają do domyślnych kolumn, a lista adresów –
    pusta – we wszystkich oknach).
  - *Listy i eksport → Eksport i kopiowanie*: separator CSV (jak w ustawieniach regionalnych Windows, średnik, przecinek,
    tabulator) i kodowanie CSV (UTF-8 z BOM dla Excela albo bez BOM) we wszystkich eksportach CSV programu – raporty HTML
    zostają w UTF-8 z BOM, a `-Delimiter` podany w `Export-AdmList` ma pierwszeństwo; separator adresów e-mail (średnik
    dla Outlooka, przecinek, jeden w wierszu) w *Kopiuj jako → Adres e-mail* i przy kopiowaniu adresów członków grupy.
- **Eksport i import ustawień** (*Zapisane dane*): *Eksportuj…* zapisuje zapisane preferencje i konfigurację w pliku
  JSON (`AdMng-settings-RRRR-MM-DD.json`) – nadawcę i serwer SMTP tylko wtedy, gdy zaznaczone jest ich pole (domyślnie
  zaznaczone), zapisane połączenia tylko wtedy, gdy zaznaczone jest ich pole (domyślnie nie). W pliku nigdy nie ma
  haseł, zaufanych certyfikatów, adresu usługi Watchdog, widoków, filtrów, szablonów ani danych katalogu – tylko Twoje
  wybory (w tym nazwy kontenerów i atrybutów, które wskazałeś w ustawieniach). Przy niezapisanych zmianach eksport
  czeka, aż je zapiszesz albo anulujesz. *Importuj…* wczytuje plik ustawień programu do okna (inny plik i plik większy
  niż 5 MB odrzuca): nic nie jest zapisane przed kliknięciem *Zapisz*, *Anuluj* odrzuca import, a wiersz stanu mówi,
  ile ustawień i kategorii się zmieniło. Przypięcie certyfikatu SMTP i zgodę na połączenie bez TLS potwierdza się na
  każdym komputerze: bez nich import przyjmuje sprawdzanie certyfikatu przez system i wymagany STARTTLS i mówi o tym.
  Zapisane połączenia z pliku są dopisywane – połączenie o tej samej nazwie zostaje takie, jakie jest. *Folder
  ustawień* pokazuje, gdzie leży `settings.json`, z przyciskiem *Otwórz folder*.
- **Łącza i paleta:** przy zapisanych widokach, filtrach, zestawach kontroli, uprawnieniach i zapytaniach dzienników są
  przyciski miejsc, w których się nimi zarządza (*Importuj widoki...*, *Eksportuj widoki...*, *Zarządzaj…*, *Otwórz
  przegląd kont*, *Otwórz dzienniki zdarzeń*), a w innych kategoriach *Nowe połączenie w nowym oknie…*, *Otwórz
  Korespondencję (Outlook)*, *Znajdź właściciela karty…*, *Otwórz przegląd komputerów* i *Otwórz Watchdog*. Taki
  przycisk zamyka okno ustawień – przy niezapisanych zmianach najpierw pyta – i otwiera wskazane okno. Każda kategoria
  jest też w palecie poleceń (Ctrl+K) jako *Ustawienia: …*, np. *Ustawienia: Listy i eksport*, i otwiera okno ustawień
  od razu na niej.
- **Karty:** atrybut kart (zapisywany przez *Przypisz karty…* i zawsze przeszukiwany przez *Znajdź właściciela
  karty…*) oraz *Szukaj także w* wybiera się także w ustawieniach – z tych samych list co w oknach kart, ze schematu
  domeny okna (bez połączenia listy są nieaktywne, a strona mówi, że trzeba się połączyć). Strona pokazuje składnię
  atrybutu i domenę, której schemat odczytano, format czytnika (zmienia się go tam, gdzie jest czytnik: ⚙ w
  wyszukiwaniu właściciela karty albo *Ustawienia…* w *Przypisz karty…*) i to, czy potwierdził go skan kontrolny,
  sposób zapisu numeru w wybranym atrybucie (atrybut, który przyjmuje tylko cyfry, dostaje numer dziesiętny, tak jak
  przy przypisywaniu kart), oraz przełączniki *Pokazuj zdjęcia* i *Dźwięki*. Po zmianie atrybutu karty – także przez
  przywrócenie wartości domyślnej albo import – następne przypisywanie kart zaczyna się od skanu kontrolnego.
- Zapisane ustawienia od razu obowiązują we wszystkich otwartych oknach: drzewo (zasady grupy, usługi kluczy
  publicznych), podgląd sformatowany w otwartym oknie wiadomości, wzorzec pliku z Pobranych w otwartej Korespondencji
  (przy następnym kliknięciu *Wczytaj CSV z Pobranych*), strefa czasowa dat (przy następnym planowaniu albo odczycie z
  katalogu); czas przechowywania dziennika „już wysłane” – przy następnym wczytaniu dziennika.
- Instrukcja: [USTAWIENIA.md](https://github.com/DarienRahl/AD_MNG/blob/v{{VERSION}}/docs/USTAWIENIA.md) – rozdział na
  każdą kategorię, wyszukiwanie i zapisywanie, przywracanie wartości domyślnych, eksport i import, co jest zapisywane i
  gdzie. Lista kontrolna pilotażu ma nowy scenariusz I9 dla okna ustawień.

## Inne zmiany

- **Atrybuty kart.** Lista atrybutów kart ma grupę *Nazwa wskazuje na kartę*; gdy zapamiętanego atrybutu nie można
  użyć, okno mówi dlaczego, zamiast po cichu przejść na `serialNumber`. Atrybut, który wnosi tylko klasa pomocnicza
  części kont, ma dopisek *tylko na kontach, których klasy go dopuszczają*, a osoby, których klasy go nie dopuszczają,
  są pomijane z podaniem powodu; atrybut przyjmujący tylko cyfry jest na liście zawsze, a jego wybór ustawia zapis
  dziesiętny. Instrukcja: [KARTY.md](https://github.com/DarienRahl/AD_MNG/blob/v{{VERSION}}/docs/KARTY.md).
- **Edycja w oknie O programie.** Okno *O programie* podaje pod numerem wersji edycję programu: *Edycja: archiwum zip*.
  Raport problemu (*Pomoc → Zgłoś problem…*) też ma wiersz *Edycja*; gdy Sternika AD uruchomił program zainstalowany
  jako pakiet MSIX i Sternik AD przejął tożsamość tego pakietu, wiersz podaje nazwę rodziny tego pakietu – Windows może
  wtedy zapisywać nowe pliki Sternika AD spod `%APPDATA%` w prywatnym folderze tamtego pakietu.
- **Okno PowerShell zaczyna w folderze Dokumenty.** Ścieżka względna, np. `Export-AdmList lista.csv`, oznacza teraz plik
  w Dokumentach, a nie w folderze, z którego uruchomiono program; nowe okno i sesja po wyłączeniu trybu zaufanego zaczynają
  znowu w Dokumentach. Instrukcja:
  [POWERSHELL.md, rozdział 5](https://github.com/DarienRahl/AD_MNG/blob/v{{VERSION}}/docs/POWERSHELL.md#5-eksport).
- **Aktualizacja szablonów ADMX: uszkodzony plik w archiwum ZIP.** Plik archiwum ZIP, którego zawartość nie zgadza się
  z sumą kontrolną zapisaną w archiwum, jest traktowany jak plik, którego nie da się rozpakować: szablon `.admx` dostaje
  ocenę *Pominięty: nieprawidłowy szablon*, a plik językowy `.adml` jest pomijany – dotąd taki plik mógł zostać
  wczytany mimo uszkodzenia. Instrukcja:
  [ZASADY-GRUPY.md, rozdział 8](https://github.com/DarienRahl/AD_MNG/blob/v{{VERSION}}/docs/ZASADY-GRUPY.md#8-aktualizacja-szablonów-admx-magazyn-centralny).

## Sternik Watchdog {{VERSION}}

- Opis pakietu i jednostek systemd oraz dziennik podają nazwę Sternik Watchdog: wpis o zatrzymaniu usługi brzmi teraz
  „Sternik Watchdog zatrzymany – …”, a wpis o starcie „Sternik Watchdog … started …”. Identyfikator `admng-watchdog`,
  priorytet `crit` i numery zdarzeń się nie zmieniły – monitoring, który szuka tekstu tych wpisów, przestaw na
  identyfikator. Nowa instalacja zakłada użytkownika `admng-watchdog` z opisem „Sternik Watchdog”; istniejący
  użytkownik zachowuje swój.
- Pakiet OpenWEC ma nową rewizję (`…-2-deb13`, `…-2-deb12`): jego opis, `README.Debian` i opis jednostki
  `openwecd.service` podają nazwę Sternik Watchdog. To ten sam OpenWEC, zbudowany z tego samego commitu, a plik
  `/etc/openwec.conf.toml` jest bez zmian.
- Pliki konfiguracyjne w `/etc/admng-watchdog` i `/etc/default/admng-wec-rotate` są bez zmian, więc aktualizacja nie
  pyta o nie (także w `unattended-upgrades`).
- Usługa z zapisaną konfiguracją wysyła powiadomienia z zapisanym przedrostkiem tematu (zwykle `[AD Watchdog]`)
  i zapisaną nazwą instancji, więc reguły poczty działają jak dotąd; nowe instalacje dostają `[Sternik Watchdog]`
  i nazwę instancji „Sternik Watchdog”. Wiadomość i karta testowa (także pole `message` testowego webhooka) podają teraz
  nazwę instancji, podgląd powiadomienia Teams na telefonie zaczyna się od niej, przycisk kart Teams nazywa się
  *Otwórz w przeglądarce*, a e-maile wskazują zdarzenie słowami „W programie Sternik AD: Narzędzia → Watchdog → …”.
- Nazwę instancji i przedrostek tematu zmienia się teraz w programie Sternik AD: zakładka Watchdog → *Kanały i SMTP* →
  karta *Nazwa w powiadomieniach* na początku podzakładki (rola Admin; dotąd tylko przez API). Przedrostek zmień dopiero
  wtedy, gdy reguły poczty i monitoring rozpoznają także nowy; wiadomości testowe używają zapisanych wartości.
  Instrukcja: [WATCHDOG.md, rozdział 5.9](https://github.com/DarienRahl/AD_MNG/blob/v{{VERSION}}/docs/WATCHDOG.md#59-nazwa-w-powiadomieniach).
- Nagłówek `User-Agent` wysyłek do Teams i webhooków zostaje `AdMng-Watchdog/<wersja>`, więc listy dozwolonych
  w proxy działają dalej.
- Bez migracji bazy; w *Historii zmian konfiguracji* automatyczne zmiany konfiguracji są teraz zapisywane na konto
  „Sternik Watchdog” (wpisy sprzed aktualizacji zachowują zapisane w nich konto „AdMng Watchdog”).

## Aktualizacja z {{PREVIOUS}}

- **Sternik AD:** rozpakuj archiwum w miejsce poprzedniego; ustawienia w `%APPDATA%\AdMng` zostają bez zmian.
- **Sternik Watchdog:** aktualizacja nie jest konieczna – zmieniają się opisy, wpisy dziennika i teksty powiadomień,
  nie działanie (rozdział wyżej); na serwerze, jako root (dla Debiana 12 w nazwie pakietu OpenWEC zamiast `deb13`
  wpisz `deb12`):
  `apt install ./admng-openwec_0.3.0.git20260908.86de07f-2-deb13_amd64.deb ./admng-watchdog_{{VERSION}}-1_amd64.deb`.
  Pakiet OpenWEC zmienia tylko opisy, więc można go też pominąć. Usługa działa dalej z dotychczasową konfiguracją
  i bazą.
- **Powrót do {{PREVIOUS}}:** możliwy; pakiet OpenWEC w rewizji 2 może przy tym zostać (zmienia tylko opisy).
  {{PREVIOUS}} nie zna ustawień *Szukaj także w* i *Pokazuj zdjęcia* – gdy zapisze swoje ustawienia, po ponownej
  aktualizacji wracają one do wartości domyślnych (brak dodatkowych atrybutów, zdjęcia włączone). Atrybut karty, którego
  {{PREVIOUS}} nie ma na swojej liście (np. atrybut z grupy *Nazwa wskazuje na kartę*, który wnosi tylko klasa
  pomocnicza części kont), {{PREVIOUS}} po cichu zastępuje atrybutem `serialNumber` – po powrocie sprawdź atrybut w
  *Przypisz karty…* → *Ustawienia…*, zanim przypiszesz pierwszą kartę. {{PREVIOUS}} nie zna też nowych ustawień tej
  wersji (m.in. *Po uruchomieniu*, *Powiadomienia*, *Po połączeniu otwórz*, limity czasu, *Wygasające w ciągu (dni)*,
  separatory i kodowanie CSV) – gdy zapisze swoje ustawienia, wracają one do wartości domyślnych.

## Znane ograniczenia

- Wszystkie ograniczenia z wersji {{PREVIOUS}} obowiązują nadal.
- *Znajdź właściciela karty…* szuka w jednej domenie, na jednym kontrolerze domeny (bez wykazu globalnego i bez obiektów
  usuniętych) i znajduje tylko wartości, które konto operatora może odczytać; karta zapisana przed chwilą na innym
  kontrolerze może nie być jeszcze zreplikowana. Skan, który trafi do innego okna programu, jest zatrzymywany, a nie
  wyszukiwany. Wyszukiwania nie sprawdzono jeszcze z prawdziwym czytnikiem w domenie właściciela – potwierdzą to
  scenariusze A18–A21 w PILOTAZ.md.
- **Okna ustawień nikt jeszcze nie oglądał na ekranie.** Testy interfejsu na Windows sprawdzają nazwy, układ, klawiaturę
  i strony; wygląd w motywie jasnym, ciemnym i wysokiego kontrastu, przy 1366 × 768 i skalowaniu 125 % oraz z czytnikiem
  ekranu sprawdzi scenariusz I9 w PILOTAZ.md. Rozdział instrukcji w nagłówku strony jest tekstem, nie łączem –
  instrukcje nie są dołączane do programu.
- **Atrybuty kart tylko tekstowe i cyfrowe.** Atrybut o składni liczbowej (*Liczba całkowita*, *Duża liczba całkowita*)
  albo binarnej (*Ciąg oktetów*) nie jest na listach atrybutów ani przeszukiwany. Jeśli `uLLegPracCSN` jest takim
  atrybutem, nie da się go jeszcze wskazać – jego składnię pokazuje *Edytor atrybutów* (KARTY.md, rozdział 12).
- **Nowych ustawień połączenia nie uruchamiano z prawdziwym kontrolerem domeny.** *Od razu połącz (ostatnie
  połączenie)*, *Po połączeniu otwórz* i limity czasu sprawdzały testy modeli widoku na fałszywym katalogu i testy
  interfejsu na Windows, bez domeny. Połączenia kontem Windows od razu po uruchomieniu programu, otwarcia wybranego
  kontenera w dużej domenie i limitów czasu przy wolnym kontrolerze domeny nikt jeszcze nie sprawdził na Windows Server
  AD, a lista kontrolna pilotażu nie ma dla nich osobnego scenariusza.
- **Pole *Host Name* zdarzenia 4103** (`Sternik AD PowerShell`) sprawdzają testy silnika PowerShell na Linuksie
  i Windows; w dzienniku zdarzeń komputera z rejestrowaniem modułów włączonym zasadą grupy nikt go jeszcze nie oglądał,
  a lista kontrolna pilotażu nie ma takiego scenariusza – zanim przestawisz reguły SIEM, sprawdź jedno zdarzenie.

## Co dalej

Najpierw **wersja ze sklepu Microsoft Store** – ten sam program jako pakiet MSIX, obok archiwum zip – w osobnym wydaniu
po wersji {{VERSION}}. Równolegle pilotaż według listy kontrolnej
[PILOTAZ.md](https://github.com/DarienRahl/AD_MNG/blob/v{{VERSION}}/docs/PILOTAZ.md), także scenariuszy A18–A21
wyszukiwania właściciela karty z prawdziwym czytnikiem i I9 okna ustawień. Dalej, w kolejności roadmapy: **szkielet
strony** (V3: nagłówek strony, karta paska narzędzi, pasek listy), **wystawianie certyfikatów** z szablonów urzędu (P2),
**powłoka** (V4: pasek tytułu z wyszukiwaniem, obszary, strona startowa) i **DNS i DHCP** (ścieżka N); na roadmapie
czeka też okno **Wyciągnij wartości…** (faza 4). Cele po wersji 1.0 – zakończony pilotaż, podpisane pakiety, instalator
MSI obok archiwum zip i pilotaż usługi Sternik Watchdog na kontrolerach domeny Windows Server – opisuje
[CELE.md](https://github.com/DarienRahl/AD_MNG/blob/v{{VERSION}}/docs/CELE.md#cele-po-wersji-10-propozycja).

## English summary

Sternik AD {{VERSION}} adds **finding the owner of a card**: *Tools → Find card owner…* (Ctrl+Shift+K) shows the person
a scanned or typed card belongs to – photo, name, logon name, department and account state – looking in the card
attribute and up to two more attributes (such as an access control system's own attribute) in every common notation of
the number ([CARDS.md, chapter
11](https://github.com/DarienRahl/AD_MNG/blob/v{{VERSION}}/docs/en/CARDS.md#11-finding-the-owner-of-a-card)). The
**settings window** is new: eleven categories with search, marks for changed values, resets to the defaults and **export
and import of the settings**, and new settings – connect at start with the last connection when it uses the Windows
account, the container to open after connecting, query and connect time limits, how long notices stay, *Expiring within
(days)*, the quick filter row, and the separator and encoding of every CSV export
([SETTINGS.md](https://github.com/DarienRahl/AD_MNG/blob/v{{VERSION}}/docs/en/SETTINGS.md)). The titles of the main
windows now end with the program's name, the About box names the edition (the zip archive), the PowerShell window
starts in the Documents folder, and the ADMX update skips a file of a ZIP package whose bytes do not match the archive's
checksum. Sternik Watchdog: its package, units and journal lines name the service Sternik Watchdog; a new installation
gets the instance name Sternik Watchdog and the subject prefix `[Sternik Watchdog]`, the instance name and the subject
prefix are edited in Sternik AD (Watchdog tab → *Channels and SMTP* → *Name in notifications*, [WATCHDOG.md,
5.9](https://github.com/DarienRahl/AD_MNG/blob/v{{VERSION}}/docs/en/WATCHDOG.md#59-name-in-notifications)), and the
OpenWEC package is rebuilt as revision 2 with new descriptions only. Released before the pilot and before code signing:
tested by unit, view-model and Windows UI tests, the smoke test, the Samba AD lab (also with custom card attributes) and
install tests on Debian 12 and 13, but not yet run on a real Windows Server domain – no real card reader yet, and nobody
has looked at the settings window on screen
([PILOT.md](https://github.com/DarienRahl/AD_MNG/blob/v{{VERSION}}/docs/en/PILOT.md), scenarios A18–A21 and I9). The
Microsoft Store edition follows in a release of its own. The program `AdMng.exe`, the settings folder `%APPDATA%\AdMng`,
the Debian packages and their configuration files, the service's API, and the e-mail subject prefix and instance name a
configured installation saved stay as they are (configuration-history entries written before the update keep their
account). Security teams: PowerShell event 4103 names the host `Sternik AD PowerShell`.
