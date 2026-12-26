[English](en/EXTRACT-VALUES.md) · **Polski**

# Wyciąganie wartości z wielu obiektów w programie Sternik AD (faza 4)

Okno *Wyciągnij wartości* zbiera jedną lub kilka wartości z wielu obiektów naraz – na przykład adresy e-mail całej
jednostki organizacyjnej z podfolderami – i podaje je w formacie gotowym do wklejenia w Outlooku, Teams albo Excelu,
albo zapisuje do pliku. Niczego w katalogu nie zmienia. Projekt techniczny:
[docs/dev/p4-extract-values.md](dev/p4-extract-values.md).

## 1. Jak otworzyć okno

- w drzewie: menu kontekstowe jednostki organizacyjnej, kontenera, domeny albo zapisanego widoku – **Wyciągnij
  wartości...**;
- na liście: menu kontekstowe zaznaczenia albo *Akcja* – **Wyciągnij wartości...** (źródłem jest zaznaczenie; jeden
  zaznaczony kontener oznacza sam ten kontener);
- na grupie: menu kontekstowe albo *Akcja* – **Wyciągnij wartości członków...**;
- paleta poleceń (Ctrl+K): *Wyciągnij wartości...* i *Wyciągnij wartości członków grupy...*.

Bez zaznaczenia źródłem jest pokazywany zapisany widok, a w innym przypadku bieżący kontener (pokazywany na liście albo
zaznaczony w drzewie, inaczej domena). Każde wywołanie otwiera osobne okno; źródło można w nim zmienić. Zaznaczone na
liście wiersze, które jeszcze się wczytują (bardzo duży kontener), nie wchodzą do zaznaczenia – program o tym powie;
wtedy lepiej wybrać jako źródło cały kontener. Gdy zaznaczone są tylko takie wiersze, polecenie jest niedostępne.

## 2. Źródło, typy i warunki

**Skąd:**

- **Jednostka organizacyjna lub kontener** – tylko ten kontener albo ten kontener i wszystkie podkontenery; bez
  *Funkcji zaawansowanych* obiekty widoczne tylko w tym trybie są pomijane, jak na liście;
- **Zapisany widok** – jego baza, zakres, filtr, szybkie filtry i zapisane filtry;
- **Członkowie grupy** – domyślnie także z grup zagnieżdżonych, razem z kontami, dla których to grupa podstawowa;
  członkowie z innych domen lasu nie są uwzględniani;
- **Zaznaczone obiekty** – te, które były zaznaczone, gdy okno się otwierało, w kolejności listy.

**Jakie obiekty:** użytkownicy, komputery, grupy, kontakty – jeden lub kilka typów.

**Warunki:** *Tylko włączone konta* (domyślnie włączony; dla zaznaczenia wyłączony, bo obiekty wybrano świadomie),
szybkie filtry z list (np. nieaktywne) i zapisane filtry z kreatora filtrów.

## 3. Kolumny

Najczęstsze wartości dla wybranych typów są pod ręką jako przyciski (adres e-mail, UPN, nazwa logowania,
`DOMENA\nazwa logowania`, nazwa wyświetlana, telefony, numer pracownika, dział; dla komputerów nazwa DNS i system
operacyjny; DN i ścieżka). Dowolny inny atrybut ze schematu wpisuje się po nazwie LDAP albo wybiera z listy. Wartości
poufne (hasła, LAPS, klucze BitLocker, atrybuty oznaczone w schemacie jako poufne) i binarne (poza `objectGUID` i
`objectSid`) są niedostępne.

Kolejność kolumn zmieniają strzałki. Atrybut wielowartościowy trafia do jednej komórki (wartości rozdzielone `; `) albo
– po zaznaczeniu *Każda wartość w osobnym wierszu* – do osobnych wierszy (tylko w jednej kolumnie). Wiersze bez wartości
i powtórzone (bez względu na wielkość liter) są pomijane, a okno mówi, ile ich było.

**Odczytaj** czyta obiekty z kontrolera domeny okna. Postęp widać w wierszu stanu; *Anuluj* zatrzymuje odczyt i niczego
nie zostawia. Zmiana źródła, typów, warunków albo kolumn po odczycie wymaga ponownego odczytu – do tego czasu nie można
niczego skopiować ani zapisać.

## 4. Format i podgląd

Format i kolumnę klucza można zmieniać po odczycie; podgląd (początek tego, co trafiłoby do schowka) zmienia się od
razu.

| Format | Zastosowanie |
|---|---|
| Lista rozdzielana `; ` | pole „Do” w Outlooku i Teams |
| Po jednej w wierszu | zgłoszenia, skrypty |
| Lista rozdzielana przecinkami albo z własnym separatorem | inne programy |
| Tabela do Excela (tabulatory) | wklejenie do arkusza, z nazwami kolumn albo bez |
| CSV (przecinek, średnik albo tabulator) | plik albo import; można dodać kolumnę klucza (DN lub `sAMAccountName`) |

Listy wymagają dokładnie jednej kolumny i braku kolumny klucza. Gdy wartości zawierają separator, okno mówi, ile ich
jest – same wartości nie są zmieniane. Wartości zaczynające się od `=`, `+`, `-`, `@` dostają apostrof (ochrona przed
formułami; w listach i tabeli nie dotyczy to liczb i numerów telefonów).

**Wiersze w paczce** (np. pod limit odbiorców wiadomości): *Kopiuj* nadal daje wszystko naraz, a *Kopiuj część 1 z N*
kolejne paczki. W pliku z listą paczki rozdziela pusty wiersz; tabela i CSV nie są dzielone.

## 5. Kopiowanie i zapis do pliku

*Kopiuj* umieszcza wynik w schowku tak jak *Kopiuj jako* (schowek i jego historia w Windows mogą go zachować). *Zapisz
do pliku...* zapisuje `.txt` (UTF-8) albo `.csv` z kodowaniem z ustawień i separatorem wybranym w oknie (domyślnie tym z
ustawień); zatrzymany zapis usuwa niepełny plik. Dziennik sesji zapisuje tylko nazwy kolumn, liczbę obiektów i wartości oraz format – bez wartości, DN i nazwy
pliku.

## 6. Przepisy

Wybór (źródło, typy, warunki, kolumny, format) można zapisać jako przepis pod nazwą i przywrócić przyciskiem
*Zastosuj*. Przepis zawiera tylko nazwy atrybutów, DN kontenera lub grupy w postaci przenośnej i identyfikatory
widoków i filtrów – nigdy wartości z katalogu. Przepis z zaznaczenia działa na obiektach, z którymi otwarto okno. Gdy
zapisany widok albo filtr z przepisu już nie istnieje, przepis niczego nie odczytuje (wynik byłby szerszy, niż miał
być).

## 7. Prywatność

Wynik istnieje tylko w pamięci okna: znika po jego zamknięciu, rozłączeniu i nowym odczycie. Na dysk trafia wyłącznie
plik, o który prosisz, i przepisy (bez wartości).

## 8. Ograniczenia i pilotaż

- Jeszcze nie ma: otwierania wyniku jako listy obiektów, przekazania do edycji zbiorczej, użycia jako odbiorców
  wiadomości i korespondencji, eksportu przepisów, plików `.xlsx`, usuwania prefiksu `smtp:` z `proxyAddresses`.
- Sprawdzone testami na fałszywym katalogu, jeszcze nie na kontrolerze domeny Windows Server; testy interfejsu na
  Windows są napisane, ale jeszcze ich nie uruchomiono. Potwierdzić trzeba m.in. szybkość dla dużych i głęboko zagnieżdżonych grup, grupę *Domain Users* (grupa
  podstawowa), dziesiątki tysięcy obiektów i wklejanie do Outlooka i Excela.
