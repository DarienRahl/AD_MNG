[English](en/GROUP-SYNC.md) · **Polski**

# Synchronizacja członków grupy w programie Sternik AD (faza 3)

Okno *Synchronizacja członków grupy* porównuje członków jednej grupy z listą albo z zapytaniem i zmienia tylko różnicę:
członków dodaje, a – tylko na wyraźne życzenie – usuwa. Atrybutu `member` grupy nigdy nie zastępuje w całości: każdy
członek to osobny krok planu zmian z podglądem i *Cofnij*. Projekt techniczny:
[docs/dev/p3-group-sync.md](dev/p3-group-sync.md).

## 1. Jak otworzyć

- Po zaznaczeniu jednej grupy: menu kontekstowe albo menu *Akcja*, **Synchronizuj członków…**; także paleta poleceń
  (Ctrl+K). Okno zaczyna od tej grupy.
- **Narzędzia → Synchronizacja członków grupy…** (także w palecie) otwiera okno bez grupy: wybiera się ją przyciskiem
  **Wybierz grupę…**. Można użyć tylko grupy z domeny tego okna.

## 2. Grupa i źródło

Okno odczytuje grupę i pokazuje, gdzie leży. Przy grupie uprzywilejowanej albo należącej do takiej ostrzega od razu
(rozdział 4).

Wybiera się, **kto ma być członkiem**:

- **Wklejona lista lub plik** – lista z okna *Wklej listę* ([instrukcja](PASTE-LIST.md)): wkleja się ją albo wczytuje,
  wybiera kolumnę tabeli i naciska **Znajdź**. Wpis z kilkoma pasującymi obiektami liczy się tylko dla tych, które
  zostaną zaznaczone.
- **Zapytanie: kontener lub jednostka organizacyjna** – sam ten poziom albo ze wszystkimi podrzędnymi OU, opcjonalnie z
  filtrem LDAP lub zapisanymi filtrami. Obiekty ukryte w widoku zaawansowanym też są brane pod uwagę.
- **Zapytanie: zapisany widok** – jego kontener, filtr i filtry szybkie.

**Typy obiektów** (domyślnie użytkownicy; komputery, grupy, kontakty) dotyczą każdego źródła i ograniczają też to, co
można usunąć: członek innego typu zostaje bez zmian. **Tylko włączone konta** jest domyślnie wyłączone, żeby wyłączony
członek ze źródła nie wyglądał na zbędnego. Zapytanie, które odczytywałoby atrybut tajny lub poufny, albo baza spoza
domeny są odrzucane.

Potem **Porównaj**. *Zatrzymaj* w wierszu stanu albo *Anuluj* w przycisku przerywa; po przerwanym lub nieudanym odczycie
nie ma żadnego wyniku, nigdy połowy.

## 3. Porównanie

| Wynik | Znaczenie |
|---|---|
| *Do dodania* | jest w źródle, a nie jest członkiem |
| *Spoza źródła* | bezpośredni członek, którego nie ma w źródle i którego można usunąć |
| *Zostaje* | jest w źródle i jest członkiem (bezpośrednio albo przez grupę podstawową) |
| *Pozostawiany bez zmian* | członek spoza źródła, który nigdy nie jest usuwany, z podaniem powodu |
| *Nierozpoznany* | wpis listy bez obiektu: nie znaleziono, kilka pasujących i żaden nie wybrany, nieprawidłowy, inna domena albo niesprawdzony |

Członek zostaje bez zmian, gdy jest w grupie przez grupę podstawową, należy do innej domeny, jest obcym podmiotem
zabezpieczeń, nie można go odczytać, ma typ, którego nie wybrano, jest kontem chronionym (krytyczne obiekty systemowe,
wbudowany Administrator i `krbtgt`, konta kontrolerów domeny, konto, którym się zalogowano) albo pasuje do wpisu listy z
kilkoma pasującymi, który nie został rozstrzygnięty. Pole **Pokaż** zawęża wiersze do jednego wyniku; pominięte części
źródła (odrzucone lub ukryte wiersze, inne arkusze, wartości błędu) są wypisane nad wierszami.

## 4. Usuwanie i grupy uprzywilejowane

Usuwanie jest wyłączone: opcję **Usuń członków spoza źródła** zaznacza się przy każdym porównaniu od nowa.

- Jest **zablokowane**, gdy lista nie została wyszukana do końca, źródło nie dało żadnego obiektu albo wpis pasuje do
  większej liczby obiektów, niż jest na liście. Dodawanie działa nadal.
- Przy nierozpoznanych wpisach lub pominiętych częściach źródła wymaga **potwierdzenia**: członkowie, których dotyczą,
  zostaliby usunięci.
- Okno ostrzega, gdy z grupy zniknęliby wszyscy członkowie wybranych typów.

Przy grupie dającej uprawnienia administracyjne (poziom Tier 0 lub *Wysoki* z przeglądu uprawnień, albo `adminCount = 1`)
okno ostrzega, a przed **Wykonaj** wpisuje się jej nazwę. Grupa o niższym poziomie (*Podwyższony*, *Drobny*) dostaje tylko
ostrzeżenie. O tę samą nazwę okno prosi też, gdy usuwani są wszyscy członkowie wybranych typów albo gdy plan zmienia
więcej obiektów niż próg potwierdzenia (Ustawienia, domyślnie 25).

## 5. Podgląd, wykonanie i cofnięcie

**Dalej** odczytuje każdy cel od nowa i pokazuje plan zmian: po jednym kroku na każdego dodawanego lub usuwanego członka
(najpierw dodawania), razem z odpowiednikiem w PowerShellu. **Wykonaj** nigdy nie jest przyciskiem uruchamianym klawiszem
Enter. Po wykonaniu porównanie jest nieaktualne: **Wstecz** prowadzi do pierwszego kroku, a **Cofnij** odwraca to, co
zrobiono.

Członek dodany do grupy po porównaniu nie jest w planie i zostaje. To, co jest już zrobione, nie jest zmianą.

## 6. Prywatność

Lista, zapytanie, członkowie, porównanie i plan istnieją tylko w pamięci okna. Nic nie trafia na dysk ani do dziennika,
wczytany plik jest czytany, nigdy kopiowany, a żadne hasło nie jest odczytywane. W dzienniku sesji pojawiają się zwykłe
wpisy o członkostwie.

## 7. Ograniczenia i pilotaż

- Tylko bezpośredni członkowie jednej grupy z domeny tego okna: bez członkostwa zagnieżdżonego i wykazu globalnego;
  obcych podmiotów zabezpieczeń program nie dodaje.
- To, czego nie dopuszczają reguły zakresów grup, odrzuca kontroler domeny; okno nie sprawdza tego zawczasu.
- Osoba z delegowanymi uprawnieniami, która nie może odczytać części obiektów lub atrybutów filtra, dostaje mniejszy wynik
  zapytania bez błędu; porównanie pokazuje ich wtedy jako *Spoza źródła*. Dlatego usuwanie jest wyłączone i widoczne przed
  zaplanowaniem.
- Sprawdzone testami na fałszywym katalogu, jeszcze nie na kontrolerze domeny Windows Server. Do sprawdzenia w pilotażu:
  grupy powyżej 1500 członków i czas planowania tysięcy zmian, członkowie z zaufanych domen oraz wiele równoległych zmian
  jednej grupy.
