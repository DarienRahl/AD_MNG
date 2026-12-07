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

## Inne zmiany

<!-- TODO: lista mniejszych zmian widocznych dla użytkownika (albo usuń ten rozdział) -->
- Lista atrybutów kart ma grupę *Nazwa wskazuje na kartę*; gdy zapamiętanego atrybutu nie można użyć, okno mówi dlaczego,
  zamiast po cichu przejść na `serialNumber`. Atrybut, który wnosi tylko klasa pomocnicza części kont, ma dopisek *tylko na
  kontach, których klasy go dopuszczają*, a osoby, których klasy go nie dopuszczają, są pomijane z podaniem powodu; atrybut
  przyjmujący tylko cyfry jest na liście zawsze, a jego wybór ustawia zapis dziesiętny. Instrukcja:
  [KARTY.md](https://github.com/DarienRahl/AD_MNG/blob/v{{VERSION}}/docs/KARTY.md).
- **Ustawienia:** zamknięcie okna ustawień z niezapisanymi zmianami (*Anuluj*, Esc albo przycisk zamykania okna) pyta
  *Odrzucić niezapisane zmiany (N)?* – Enter i Esc odpowiadają „nie” i okno zostaje. *Zapisz* zapisuje tylko to, co
  zmieniono w oknie, więc nie nadpisuje wartości, którą w tym czasie zapisało inne okno programu (np. folderu ostatniej
  kopii zasad grupy po kopii zakończonej w tle); bez żadnej zmiany niczego nie zapisuje.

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
