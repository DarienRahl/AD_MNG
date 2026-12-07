<!-- DRAFT of the next release notes (docs/dev/releasing.md). Every user-visible change adds its paragraph here while it
     is being developed. `tools/release/release.sh` turns this file into docs/releases/v<version>.md: it drops this
     comment, fills {{VERSION}}, {{PREVIOUS}} and {{DOWNLOADS}}, and refuses to release while a TODO comment or an
     empty section is left. Sections "Nowe: ...", "Inne zmiany" and "Co dalej" may be removed or repeated; the others
     are required. Notes are in Polish with an English summary at the end. -->
<!-- TODO: wstęp – jeden akapit: która to wersja zapoznawcza i co w niej najważniejsze (pogrubione nazwy funkcji) -->

> **Wersja zapoznawcza ({{VERSION}}).** <!-- TODO: czym zostało sprawdzone i czego nie uruchomiono na prawdziwej domenie Windows Server -->
> Lista kontrolna pilotażu: [PILOTAZ.md](https://github.com/DarienRahl/AD_MNG/blob/v{{VERSION}}/docs/PILOTAZ.md).

## Pobieranie

{{DOWNLOADS}}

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
  *Zasady grupy i certyfikaty*, *Watchdog*; *Zapisane dane*), po prawej strona wybranej kategorii: każde ustawienie na
  własnej karcie z jednym zdaniem, co robi, a dłuższe działy (np. *Bezpośrednio przez SMTP*, *Zdalne akcje*) w
  rozwijanych kartach. Okno można powiększać; przy najmniejszym rozmiarze mieści się na ekranie 1366 × 768 przy
  skalowaniu 125 %, a lista kategorii nie musi się przewijać. Jasny, ciemny i duży kontrast.
- Preferencja, która różni się od domyślnej, ma znacznik *Własne* (podpowiedź: wartość domyślna), a pusta wartość
  konfiguracji (np. nadawca, serwer SMTP, reguły umieszczania komputerów, adres usługi Watchdog) – napis *Nie ustawiono*.
  Ustawienie zmieniane w oknie, które różni się od domyślnego, ma przycisk przywracający wartość domyślną (karty tylko do
  odczytu go nie mają); na dole strony *Przywróć domyślne w tej kategorii*, a w *Zapisanych danych*
  *Przywróć wszystkie domyślne…* (konfiguracja – m.in. nadawca i serwer SMTP, WinRM – tylko po zaznaczeniu pola). Nic
  nie zmienia się przed kliknięciem *Zapisz*.
- Liczba niezapisanych zmian jest na dole okna, a kategoria ze zmianami ma kropkę na liście; kategoria z niepoprawną
  wartością ma znak błędu, a przycisk *Pokaż* przy komunikacie o błędzie przechodzi do niej, otwiera kartę tej wartości
  (także zwiniętą, np. *Zwroty grzecznościowe*) i ustawia w niej kursor. Zamknięcie okna z
  niezapisanymi zmianami (*Anuluj*, Esc albo przycisk zamykania okna) pyta *Odrzucić niezapisane zmiany (N)?* – Enter i
  Esc odpowiadają „nie” i okno zostaje. *Zapisz* zapisuje tylko wartości zmienione w oknie; bez żadnej zmiany niczego nie
  zapisuje (plik ustawień zostaje bez zmian).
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
- Zapisane ustawienia od razu obowiązują we wszystkich otwartych oknach: drzewo (zasady grupy, usługi kluczy
  publicznych), podgląd sformatowany w otwartym oknie wiadomości, wzorzec pliku z Pobranych w otwartej Korespondencji
  (przy następnym kliknięciu *Wczytaj CSV z Pobranych*), strefa czasowa dat (przy następnym planowaniu albo odczycie z
  katalogu); czas przechowywania dziennika „już wysłane” – przy następnym wczytaniu dziennika.

## Inne zmiany

<!-- TODO: lista mniejszych zmian widocznych dla użytkownika (albo usuń ten rozdział) -->
- Lista atrybutów kart ma grupę *Nazwa wskazuje na kartę*; gdy zapamiętanego atrybutu nie można użyć, okno mówi dlaczego,
  zamiast po cichu przejść na `serialNumber`. Atrybut, który wnosi tylko klasa pomocnicza części kont, ma dopisek *tylko na
  kontach, których klasy go dopuszczają*, a osoby, których klasy go nie dopuszczają, są pomijane z podaniem powodu; atrybut
  przyjmujący tylko cyfry jest na liście zawsze, a jego wybór ustawia zapis dziesiętny. Instrukcja:
  [KARTY.md](https://github.com/DarienRahl/AD_MNG/blob/v{{VERSION}}/docs/KARTY.md).

## AdMng Watchdog {{VERSION}}

- Bez zmian w działaniu usługi i bez migracji bazy.

## Aktualizacja z {{PREVIOUS}}

- **AD Manager:** rozpakuj archiwum w miejsce poprzedniego; ustawienia w `%APPDATA%\AdMng` zostają bez zmian.
- **AdMng Watchdog:** aktualizacja nie jest potrzebna (bez zmian w działaniu); pakiet {{VERSION}} można zainstalować
  `apt install ./admng-watchdog_{{VERSION}}-1_amd64.deb`.
- **Powrót do {{PREVIOUS}}:** możliwy. {{PREVIOUS}} nie zna ustawień *Szukaj także w* i *Pokazuj zdjęcia* – gdy zapisze
  swoje ustawienia, po ponownej aktualizacji wracają one do wartości domyślnych (brak dodatkowych atrybutów, zdjęcia
  włączone). Atrybut karty, którego {{PREVIOUS}} nie ma na swojej liście (np. atrybut z grupy *Nazwa wskazuje na kartę*,
  który wnosi tylko klasa pomocnicza części kont), {{PREVIOUS}} po cichu zastępuje atrybutem `serialNumber` – po
  powrocie sprawdź atrybut w *Przypisz karty…* → *Ustawienia…*, zanim przypiszesz pierwszą kartę.
  {{PREVIOUS}} nie zna też nowych ustawień tej wersji (m.in. *Po uruchomieniu*, *Powiadomienia*, *Po połączeniu otwórz*,
  limity czasu, *Wygasające w ciągu (dni)*, separatory i kodowanie CSV) – gdy zapisze swoje ustawienia, wracają one do
  wartości domyślnych.

## Znane ograniczenia

<!-- TODO: ograniczenia nowych funkcji i to, czego nie sprawdzono na prawdziwej domenie -->
- Wszystkie ograniczenia z wersji {{PREVIOUS}} obowiązują nadal.
- *Znajdź właściciela karty…* szuka w jednej domenie, na jednym kontrolerze domeny (bez wykazu globalnego i bez obiektów
  usuniętych) i znajduje tylko wartości, które konto operatora może odczytać; karta zapisana przed chwilą na innym
  kontrolerze może nie być jeszcze zreplikowana. Skan, który trafi do innego okna programu, jest zatrzymywany, a nie
  wyszukiwany. Wyszukiwania nie sprawdzono jeszcze z prawdziwym czytnikiem w domenie właściciela – potwierdzą to
  scenariusze A18–A21 w PILOTAZ.md.
- **Atrybuty kart tylko tekstowe i cyfrowe.** Atrybut o składni liczbowej (*Liczba całkowita*, *Duża liczba całkowita*)
  albo binarnej (*Ciąg oktetów*) nie jest na listach atrybutów ani przeszukiwany. Jeśli `uLLegPracCSN` jest takim
  atrybutem, nie da się go jeszcze wskazać – jego składnię pokazuje *Edytor atrybutów* (KARTY.md, rozdział 12).

## Co dalej

<!-- TODO: następne kroki z ROADMAP.md (albo usuń ten rozdział) -->

## English summary

<!-- TODO: one paragraph in English: "AD Manager {{VERSION}} (preview) adds ...", links to docs/en with the tag v{{VERSION}} -->
