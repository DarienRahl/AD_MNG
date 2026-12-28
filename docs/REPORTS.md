[English](en/REPORTS.md) · **Polski**

# Raporty w programie Sternik AD (etap 4)

Trzy raporty tylko do odczytu: **Duże grupy** (grupy domeny według liczby członków), **Liczba obiektów w OU**
(użytkownicy, komputery, grupy i kontakty w każdej jednostce organizacyjnej) i **Członkostwo wielu użytkowników** (grupy
wskazanych kont, bezpośrednie i przez zagnieżdżenie). Czytają na żywo z kontrolera domeny okna, niczego w katalogu nie
zmieniają, a wyniki trzymają tylko w pamięci okna. Projekt techniczny:
[docs/dev/p4-reports.md](dev/p4-reports.md).

## 1. Jak otworzyć okna

- *Narzędzia → Duże grupy…*, *Narzędzia → Liczba obiektów…* oraz *Narzędzia → Członkostwo wielu użytkowników…*;
- paleta poleceń (Ctrl+K): *Duże grupy…*, *Liczba obiektów…*, *Członkostwo wielu użytkowników…*;
- tylko dla liczby obiektów: menu kontekstowe jednostki organizacyjnej, kontenera i domeny w drzewie, a na liście – menu
  kontekstowe jednego zaznaczonego kontenera i menu *Akcja* (*Liczba obiektów…*, w palecie
  *Liczba obiektów w zaznaczonym kontenerze…*). Wybrany kontener jest wtedy zakresem w oknie;
- raport członkostwa zaznaczonych użytkowników: menu kontekstowe listy i menu *Akcja* (*Raport członkostwa…*, w palecie
  *Raport członkostwa zaznaczonych użytkowników…*).

Każde okno jest jedno na okno połączenia – ponowne polecenie je przywołuje. Po rozłączeniu lub nowym połączeniu okno
przestaje czytać; otwórz je od nowa.

## 2. Duże grupy

**Zakres** to cała domena albo wybrany kontener (*Wybierz kontener…*, *Cała domena*). **Odczytaj** najpierw liczy konta
domeny według grupy podstawowej, a potem czyta grupy – wiersze pojawiają się w trakcie i po zakończeniu układają się od
największej. *Anuluj* zatrzymuje odczyt: odczytane wiersze zostają (lista jest niepełna i nie można jej
wyeksportować).

**Członkowie bezpośredni** to wartości atrybutu `member` (także przy bardzo dużych grupach) plus konta, dla których grupa
jest **grupą podstawową** – tak jak na karcie *Członkowie* w ADUC. Obie części są w osobnych kolumnach.

**Filtry** działają na odczytanych wierszach, bez nowego odczytu: minimalna liczba członków bezpośrednich (puste pole –
dowolnie), rodzaj grup (wszystkie, zabezpieczeń, dystrybucyjne) i fragment nazwy lub nazwy logowania (bez względu na
wielkość liter i znaki diakrytyczne).

**Policz członków zagnieżdżonych** – dla zaznaczonych grup: użytkownicy, komputery, grupy, kontakty i inne obiekty przez
grupy zagnieżdżone i grupy podstawowe. Sama grupa nie jest liczona. Obiektów z innych domen lasu program nie znajduje,
więc liczba zagnieżdżona może być mniejsza niż bezpośrednia. *Anuluj* zostawia policzone grupy.

**Co dalej z grupami:** *Właściwości* (Enter lub podwójne kliknięcie), *Pokaż w drzewie* (kontener grupy w głównym oknie),
*Edycja zbiorcza...* i *Dodaj do koszyka* – dla zaznaczonych grup, a bez zaznaczenia dla wszystkich pokazanych.
Zmiany, jak zawsze, przechodzą przez plan zmian z podglądem.

## 3. Liczba obiektów w OU

**Odczytaj** liczy użytkowników (także wyłączonych), komputery, grupy i kontakty w domenie lub w wybranym kontenerze.
Wiersze to zakres, każda jednostka organizacyjna (także pusta) i każdy inny kontener, w którym coś jest, ułożone jak w
drzewie i wcięte według poziomu. Każdy wiersz pokazuje liczby **bezpośrednio w kontenerze** i **z podkontenerami**.
*Ukryj puste kontenery* chowa wiersze bez żadnego obiektu. *Anuluj* nie zostawia żadnych liczb: niepełne byłyby błędne.

**Z wiersza:** *Pokaż w drzewie* (Enter lub podwójne kliknięcie; nie dla samej domeny) i *Wyciągnij wartości...* dla
obiektów tego kontenera ([EXTRACT-VALUES.md](EXTRACT-VALUES.md)).

## 4. Członkostwo wielu użytkowników

Raport odpowiada na pytanie, do jakich grup należą wskazane konta i którędy. **Lista użytkowników** po lewej (najwyżej
200, każdy raz) powstaje:

- z **zaznaczenia** na liście (*Raport członkostwa…*) – biorą się z niego użytkownicy i obiekty `inetOrgPerson`, resztę
  okno liczy jako pominięte; otwarte okno dopisuje użytkowników z kolejnego zaznaczenia;
- z **koszyka** (*Dodaj z koszyka*; koszyk jest czytany od nowa);
- z **wklejonej listy** (*Dodaj z listy*): nazwy logowania, UPN, adresy e-mail, identyfikatory pracowników, nazwy lub DN,
  po jednym w wierszu albo tabela skopiowana z arkusza (program wybiera kolumnę z nazwami, kolumny z nagłówkiem hasła nie
  są czytane). Wpisy niejednoznaczne, nieznalezione i nieprawidłowe są wymienione pod listą; spośród kilku pasujących
  wybiera się w oknie *Wklej listę* ([PASTE-LIST.md](PASTE-LIST.md)) i dodaje z koszyka.

*Usuń* (klawisz Delete) i *Wyczyść* zmieniają listę. **Odczytaj** (F5) czyta konta, ich grupy i grupy tych grup, a
*Anuluj* nie zostawia żadnego raportu – niepełny byłby błędny. Grupy, których kontroler domeny nie zwrócił (inna domena,
brak uprawnień), raport liczy i o tym mówi. Grup *Wszyscy* i *Użytkownicy uwierzytelnieni* nie pokazuje.

**Dwa widoki:**

- **Macierz** – wiersz na grupę, kolumna na użytkownika: *bezpośrednio*, *grupa podstawowa*, *przez zagnieżdżenie* albo
  puste pole. Kolumna grupy zostaje na miejscu przy przewijaniu w bok.
- **Lista ze ścieżkami** – wiersz na parę użytkownik–grupa z najkrótszą ścieżką, np.
  `Jan Kowalski → GG_IT → DL_Wszyscy`.

**Filtry** działają bez nowego odczytu: *Wszystkie grupy*, *Wspólne dla wszystkich* lub *Różnice* oraz *Tylko grupy
zabezpieczeń*.

**Co dalej:** *Właściwości* (Enter lub podwójne kliknięcie użytkownika na liście po lewej albo wiersza grupy), *Edycja
zbiorcza użytkowników…* i *Edycja zbiorcza grup…* oraz *Dodaj użytkowników do koszyka* i *Dodaj grupy do koszyka* – dla
zaznaczonych pozycji, a bez zaznaczenia dla wszystkich. Po zmianie listy użytkowników wynik zostaje na ekranie jako
nieaktualny: do następnego odczytu nie można go eksportować ani przekazywać dalej.

## 5. Eksport i prywatność

*Eksportuj CSV…* zapisuje do wskazanego pliku to, co widać (po filtrach, w pokazanej kolejności), z nagłówkami w języku
programu i z ochroną przed formułami. Raport członkostwa ma dwa eksporty: *Eksportuj macierz (CSV)…* (grupa, typ, DN i
kolumna na użytkownika) i *Eksportuj listę (CSV)…* (konto, grupa, typ, sposób, ścieżka, DN grupy). Nazwy i DN trafiają
wyłącznie do tego pliku – program nie zapisuje ich na dysku, w ustawieniach ani w dziennikach; wklejony tekst też nie jest
zapisywany. Klawisz F5 czyta od nowa.

## 6. Ograniczenia i pilotaż

- Raporty nie obejmują grup i obiektów z innych domen lasu.
- Raport członkostwa dotyczy kont użytkowników (nie komputerów), najwyżej 200 naraz, i pokazuje tylko najkrótszą ścieżkę
  do każdej grupy.
- Konto z ograniczonymi prawami, które nie może czytać atrybutu `member` grupy, zobaczy ją jako pustą – kontroler domeny
  nie zgłasza błędu.
- Nie sprawdzono jeszcze na domenie Windows Server: czasu odczytu grup o wielu tysiącach członków i przeglądu grup
  podstawowych w dużej domenie, czasu liczenia członków zagnieżdżonych w grupach wielkości *Użytkownicy domeny* oraz
  zgodności liczb z ADUC i PowerShell. Okien nie oglądano jeszcze na ekranie, a ich testów interfejsu na Windows nie
  uruchomiono.
- W raporcie członkostwa do potwierdzenia zostaje też, jak kontroler domeny zwraca `memberOf` grup uniwersalnych i
  lokalnych domeny w lesie z kilkoma domenami.
