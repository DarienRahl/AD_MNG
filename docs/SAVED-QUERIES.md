[English](en/SAVED-QUERIES.md) · **Polski**

# Zapisane zapytania w programie Sternik AD (faza 4)

Węzeł drzewa **Zapisane zapytania** porządkuje zapytania LDAP w folderach, podobnie jak *Saved Queries* w ADUC.
Zapisane zapytanie to **zapisany widok** (nazwa, miejsce wyszukiwania, zakres, filtr LDAP, a także kolumny i
sortowanie) umieszczony w tym węźle; program nie ma osobnego magazynu zapytań. Otwarcie zapytania pokazuje zwykłą
listę, a samo zapytanie niczego w katalogu nie zapisuje. Projekt techniczny:
[docs/dev/p4-saved-queries.md](dev/p4-saved-queries.md).

> **Format XML nie został sprawdzony z `dsa.msc`.** Import i eksport XML (rozdziały 4 i 5) opierają się na założonym
> układzie pliku – żaden plik zapisany przez `dsa.msc` nie był jeszcze czytany, a opisu formatu Microsoft nie znaleziono.

## 1. Węzeł w drzewie i foldery

- Węzeł *Zapisane zapytania* leży między *Widokami* a domeną, także bez połączenia. Foldery są przed zapytaniami,
  alfabetycznie; zapytania w kolejności zapisywania (można ją zmienić: *Przenieś w górę*, *Przenieś w dół*).
- Menu kontekstowe węzła i folderu: **Nowe zapytanie…**, **Nowy folder…**, **Importuj z XML…**, **Eksportuj do XML…**;
  w folderze także **Zmień nazwę…**, **Przenieś do** i **Usuń folder…**; na samym węźle także eksport i import
  wszystkich widoków (JSON). *Nowe zapytanie* i *Nowy folder* z palety poleceń (Ctrl+K) trafiają do folderu zaznaczonego
  w drzewie, inaczej wprost do węzła.
- W jednym folderze nie może być dwóch folderów o tej samej nazwie (wielkość liter nie ma znaczenia); nazwy zapytań mogą
  się powtarzać. Folderów może być najwyżej 500, zagnieżdżonych najwyżej na 8 poziomach, a nazwa ma do 128 znaków.
- **Usuń folder…** usuwa też zapytania i podfoldery. Przed tym program pokazuje, ile ich jest. Tego usunięcia nie da się
  cofnąć, więc ważny folder warto najpierw wyeksportować (rozdział 4).

## 2. Zapytania

- **Nowe zapytanie…** otwiera ten sam edytor co widok: nazwa, *Szukaj w*, zakres, **filtr LDAP** sprawdzany w trakcie
  pisania i przycisk *Testuj*, który liczy pasujące obiekty na kontrolerze domeny okna (można go przerwać). Zapytania
  z niepoprawnym filtrem nie da się zapisać.
- Kliknięcie zapytania otwiera je w bieżącej karcie: wyniki przychodzą stopniowo i można je zatrzymać, a lista ma to samo
  co inne listy – filtry, sortowanie, kolumny, eksport, menu z akcjami. Zmiany robione z listy idą przez plan zmian, jak
  wszędzie. Zaznaczenie samego folderu nic nie pokazuje.
- *Zapisz jako widok…* na liście zapytania zapisuje kopię w tym samym folderze.
- Menu zapytania: *Wyciągnij wartości…*, **Edytuj zapytanie…**, **Usuń zapytanie**, *Przenieś w górę* / *w dół*, **Zmień
  nazwę…**, **Przenieś do** (folder albo z powrotem do *Widoków*) i **Eksportuj do XML…**. Zapisany widok z *Widoków* ma
  w tym samym menu *Zmień nazwę…*, *Przenieś do* (czyli także do *Zapisanych zapytań*) i *Eksportuj do XML…*.
- Zapytanie z opisem (przychodzi z importu) pokazuje go w dymku; edytor opisu nie zmienia.

## 3. Pliki JSON (widoki)

*Plik → Eksportuj widoki…* i *Importuj widoki…* przenoszą wszystkie widoki razem z ich folderami, filtrami szybkimi,
kolumnami i sortowaniem – to najpełniejsza kopia zapytań między komputerami z programem Sternik AD. Definicje zapisanych
filtrów, do których widok się odwołuje, przenosi osobno eksport z kreatora filtrów. Plik ma najwyżej 4 MB i najwyżej 500 folderów.

## 4. Import i eksport XML

Import i eksport XML wymagają połączenia: program zamienia w plikach domenę okna na `{domain}` i odwrotnie.

### 4.1 Import

**Plik → Importuj zapytania (XML)…** (także w menu folderu i w palecie) pyta o plik i **pokazuje, co doda**: folder
docelowy (ten, który jest zaznaczony, albo węzeł główny), liczbę zapytań i nowych folderów, do 15 zapytań z filtrami i do
10 pozycji, których nie da się użyć, z powodem. Dopiero *Tak* coś dodaje.

- **Nic nie jest nadpisywane.** Folder o tej samej nazwie jest używany ponownie, a zapytanie identyczne (ta sama nazwa,
  miejsce, zakres i filtr) w tym samym folderze jest pomijane.
- Miejsce wyszukiwania z domeny okna jest zapisywane jako `{domain}`; z innej domeny zostaje bez zmian i jest liczone w
  podglądzie. Napisów wewnątrz filtrów program nie zmienia.
- Foldery zagnieżdżone głębiej, niż program pozwala, są łączone z ostatnim dozwolonym poziomem.
- Import niczego nie uruchamia: filtr działa dopiero, gdy ktoś otworzy albo przetestuje zapytanie.

### 4.2 Eksport

**Eksportuj do XML…** zapisuje jedno zapytanie (menu zapytania), folder z zawartością (menu folderu; *Plik → Eksportuj
zapytania (XML)…* bierze folder zaznaczony w drzewie) albo wszystkie zapytania. `{domain}` zastępuje domena okna.
Format mieści nazwę, opis, miejsce, zakres i **jeden** filtr LDAP: kolumny, sortowanie oraz filtry szybkie i zapisane do
pliku nie trafiają (program mówi, ile zapytań straciło filtry). Do zapytań z filtrami lepszy jest plik JSON
(rozdział 3).

## 5. Format pliku XML

Układ, w jakim program **zapisuje** (nie sprawdzony z `dsa.msc`):

```xml
<?xml version="1.0" encoding="utf-8"?>
<FOLDER>
  <NAME>Konta</NAME>
  <QUERY>
    <NAME>Wyłączone konta</NAME>
    <DESCRIPTION>Konta do przeglądu</DESCRIPTION>
    <DN>OU=Firma,DC=contoso,DC=test</DN>
    <SCOPE>subtree</SCOPE>
    <LDAPQUERY>(&amp;(objectCategory=person)(userAccountControl:1.2.840.113556.1.4.803:=2))</LDAPQUERY>
  </QUERY>
</FOLDER>
```

Pojedyncze zapytanie bez folderu to sam element `QUERY`. Zakres to `subtree` albo `onelevel`.

Program **czyta** szerzej niż zapisuje:

- nazwy elementów bez rozróżniania wielkości liter, z dowolnym elementem głównym; `QUERY` z zawartością albo element z
  filtrem w środku to zapytanie, element z nazwą i zapytaniami (albo `FOLDER`) to folder, reszta jest pomijana;
- filtr z `LDAPQUERY`, `LDAPFILTER`, `FILTER` albo `QUERYSTRING`; w elemencie `QUERY` także pierwszy tekst zaczynający
  się od `(`, który jest poprawnym filtrem;
- miejsce z `DN`, `DNBASE`, `BASEDN` albo `ROOT` (w `QUERY` także pierwszy tekst będący DN z `DC=`), bez niego cała
  domena;
- zakres jednego poziomu z `SCOPE` = `onelevel`, `one` lub `1` albo `SUBCONTAINERS` = `false` lub `0`;
- nazwę i opis z elementów `NAME` i `DESCRIPTION` albo atrybutów o tych nazwach.

**Ograniczenia pliku** (plik traktuje się jako niezaufany): do 4 MB, do 1000 zapytań, filtr do 16 384 znaków, miejsce do
4096 znaków, dłuższy opis jest przycinany do 1024. DTD i encje zewnętrzne są odrzucane, zagnieżdżenie jest ograniczone.
Pozycja bez filtra, z niepoprawnym filtrem, zbyt długim filtrem albo niepoprawnym miejscem wyszukiwania jest wymieniona
w podglądzie jako nie do użycia i nie jest dodawana.

## 6. Prywatność

W ustawieniach (`%APPDATA%\AdMng`) zostają tylko to, co wpisał operator lub zawierał zaimportowany plik: nazwy folderów
i zapytań, opisy, miejsca (DN) i filtry LDAP. Wyników zapytań ani innych danych z katalogu program nie zapisuje. Pliki
JSON i XML powstają tylko na polecenie operatora; zawierają te same informacje, więc przed przekazaniem warto je
przejrzeć. Do dzienników diagnostycznych nie trafiają nazwy, DN-y ani filtry.

## 7. Ograniczenia i pilotaż

- **Zgodność z `dsa.msc` nie jest sprawdzona.** Przed użyciem na produkcji warto w domenie testowej zapisać w `dsa.msc`
  jedno zapytanie w folderze (z wymyślonymi nazwami), wyeksportować je i zaimportować do programu, a potem wczytać w
  `dsa.msc` plik wyeksportowany przez program. Filtry z kreatora ADUC mogą mieć postać, której nie przewidziano.
- Nie ma przeciągania i upuszczania w drzewie ani klawiszy F2 i Delete na folderach; opisu zapytania nie można edytować.
- Listy zapisanych widoków w oknach *Wyciągnij wartości*, przeglądu kont, przeglądu komputerów i synchronizacji grupy
  pokazują zapytania bez ścieżki folderu.
- Kolumn ADUC i plików konsoli MMC (`.msc`) program nie czyta. Zapytań wspólnych dla zespołu jeszcze nie ma.
- Starsza wersja programu nie zna folderów: gdy zapisze swoje ustawienia, foldery przepadają, a zapytania zostają jako
  zwykłe widoki.
- Sprawdzone testami na fałszywym katalogu; testy interfejsu na Windows są napisane, ale jeszcze ich nie uruchomiono. Na
  domenie Windows Server nikt jeszcze tego nie uruchamiał.
