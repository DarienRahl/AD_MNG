[English](en/COMPARE.md) · **Polski**

# Porównywanie obiektów i jednostek organizacyjnych w programie Sternik AD

Dwa porównania w obrębie jednej domeny, tylko do odczytu: **dwa obiekty** (użytkownicy, grupy, komputery, kontakty) obok
siebie oraz **dwie jednostki organizacyjne** (które obiekty są tylko w jednej, które się różnią, a które są takie same).
Dane są odczytywane na bieżąco z kontrolera domeny okna i istnieją tylko w pamięci okna. Jedyna zmiana, jaką można stąd
rozpocząć, to istniejący kreator *Kopiuj członkostwa* z podglądem. Projekt techniczny:
[docs/dev/p4-compare.md](dev/p4-compare.md).

Porównanie obiektu z jego odpowiednikiem w innym połączeniu (innej domenie lub lesie) to osobne polecenie *Porównaj z
obiektem w innym połączeniu…*; otwiera to samo okno co porównanie dwóch obiektów.

## 1. Jak otworzyć porównania

| Porównanie | Gdzie |
|---|---|
| Dwa obiekty | Zaznacz dokładnie dwa obiekty i wybierz *Akcja → Porównaj…*, menu kontekstowe listy (także wyników szybkiego wyszukiwania) → *Porównaj…* albo paletę poleceń (Ctrl+K) → *Porównaj dwa obiekty…* |
| Dwa obiekty z okna *Znajdź* | Zaznacz dokładnie dwa wyniki w oknie *Znajdź*, menu kontekstowe → *Porównaj…* |
| Dwie jednostki organizacyjne | Menu kontekstowe jednostki organizacyjnej w drzewie → *Porównaj OU…* albo paleta poleceń → *Porównaj jednostki organizacyjne (OU)…* |

Porównać można dwóch użytkowników (także `inetOrgPerson`), grupy, komputery lub kontakty; rodzaje mogą się różnić. A to
pierwszy z dwóch obiektów w kolejności listy. Wyłączona pozycja menu mówi, dlaczego.

*Porównaj OU…* bierze jednostkę A z klikniętej jednostki; z palety poleceń – z zaznaczonego kontenera, a gdy go nie ma, z
wyświetlanego. Jednostkę B wybiera się w oknie.

## 2. Dwa obiekty

Okno pokazuje wartości obu obiektów obok siebie. Kolumny wartości noszą nazwy porównywanych obiektów (z kontenerami, gdy
obie nazwy są takie same). Różnice są oznaczone tłem **i** znakiem (`≠` różne, `◀` tylko w A, `▶` tylko w B) – nigdy samym
kolorem.

- **Atrybuty** – domyślnie tylko różnice. *Pokaż atrybuty zmienne i identyfikujące* dodaje pozostałe, *Porównuj adresy bez
  domeny* i pole filtra zawężają lub poszerzają listę; zaznaczony wiersz pokazuje wszystkie swoje wartości. Atrybuty
  poufne porównywane są tylko pod względem tego, czy są ustawione, i są maskowane.
- **Członkostwo** – grupy każdego obiektu: bezpośrednie, podstawowa i zagnieżdżone (*Pokaż zagnieżdżone*, domyślnie
  włączone).
- **Członkowie** – tylko gdy oba obiekty są grupami. Gdy grupą jest jeden, wartości jego `member` są w *Atrybutach*.

Grupy i członkowie są dopasowywani według nazwy wyróżniającej: dwa obiekty o tej samej nazwie w różnych kontenerach to
dwa wiersze. Grupy innych domen lasu i członkostwa przez obce podmioty zabezpieczeń nie są pokazane.

**Kopiuj** przenosi do schowka to, co pokazują karty (z filtrami), jako tekst rozdzielany tabulatorami; **Eksportuj CSV…**
zapisuje to do pliku, który wskażesz. **Odśwież** (F5) czyta oba obiekty ponownie. Wiersz stanu mówi, które obiekty
porównano albo który już nie istnieje, a jego *Zatrzymaj* kończy odczyt.

## 3. Dodanie grup jednego konta do drugiego

Gdy oba obiekty są użytkownikami, `inetOrgPerson` lub komputerami, na karcie *Członkostwo* są **Dodaj grupy A do B…** i
**Dodaj grupy B do A…**. Są włączone, gdy źródło jest bezpośrednim członkiem grupy, w której nie ma celu (Domain Users i
grupa podstawowa nie liczą się – kreator ich nie kopiuje).

Otwierają kreator *Kopiuj członkostwa* z jednym źródłem i jednym celem. Działa on jak zwykle: planuje tylko dodawanie,
pokazuje podgląd, grupy uprzywilejowane zostawia niezaznaczone i daje się cofnąć ([WIZARDS.md](WIZARDS.md)). Po jego
zamknięciu porównanie jest odczytywane ponownie.

## 4. Dwie jednostki organizacyjne

Wybierz **OU A** i **OU B** (*Wybierz…*), ustaw **Uwzględnij podrzędne OU** (domyślnie włączone) i wciśnij **Porównaj**.
Obie jednostki muszą należeć do domeny okna. Ta sama jednostka dwa razy jest odrzucana, a przy *Uwzględnij podrzędne OU*
również jednostka leżąca w drugiej – jej obiekty byłyby po obu stronach.

**Co jest porównywane:** użytkownicy, komputery, grupy, kontakty i jednostki organizacyjne pod każdą z jednostek (sama
jednostka – nie). Obiekt jest dopasowywany do obiektu o tej samej **ścieżce poniżej jednostki, nazwie i typie** (bez
rozróżniania wielkości liter). Każdy wiersz ma stan *tylko w A*, *tylko w B*, *różne* albo *takie same*.

**Porównywane atrybuty** (lista kontrolna, zapamiętywana):

| Grupa | Atrybuty | Domyślnie zaznaczone |
|---|---|---|
| Opcje kont i grup | `userAccountControl`, `accountExpires`, `userWorkstations`, `groupType` | tak |
| Członkostwo | `memberOf`, `primaryGroupID`, `member` | tak |
| Opis i organizacja | `description`, `displayName`, `title`, `department`, `company`, `physicalDeliveryOfficeName`, `manager`, `managedBy` | tak |
| Profil i skrypt logowania | `scriptPath`, `profilePath`, `homeDirectory`, `homeDrive` | nie |

Wartości wielokrotne są porównywane jako zbiory, daty jako chwile, „nigdy” jako jedna wartość, a tekst z uwzględnieniem
wielkości liter. Nazwy wyróżniające są porównywane dosłownie: kierownik z jednostki A i kierownik o tym samym nazwisku z
jednostki B to różne obiekty, tak samo jak dwie grupy o tej samej nazwie w obu jednostkach.

**Wynik:** wiersze pojawiają się w trakcie odczytu; wiersze *tylko w A* są na końcu, po porównaniu całej jednostki B.
Gotowa lista jest ułożona według ścieżki podrzędnych OU i nazwy. Cztery pola wyboru nad listą pokazują lub ukrywają stany
(z liczbami; *takie same* jest na początku wyłączone). Pod listą są różniące się atrybuty zaznaczonego wiersza *różne*.
Dwukrotne kliknięcie, Enter lub pozycja menu **Porównaj te dwa obiekty** otwiera okno porównania dwóch obiektów dla
dopasowanego wiersza.

**Kopiuj** i **Eksportuj CSV…** biorą wiersze widoczne na liście: stan, typ, nazwa, ścieżka w A, ścieżka w B, atrybut, nazwa
LDAP, wartość w A i wartość w B – po jednym wierszu na każdy różniący się atrybut, po jednym dla pozostałych wierszy.

**Zatrzymaj** w wierszu stanu albo **Anuluj** na przycisku zostawia znalezione wiersze i informuje, że porównanie jest **niepełne**:
obiektów występujących tylko w A nie ma na liście, a pole *Tylko w A* nie ma liczby. Tak samo po błędzie odczytu.
Kopiowanie i eksport są wyłączone do czasu pełnego porównania.

## 5. Prywatność i bezpieczeństwo

- Porównania tylko czytają. Jedyny zapis to kreator *Kopiuj członkostwa*, uruchamiany przez Ciebie, przez zwykły plan
  zmian.
- Wszystko jest czytane z jednego kontrolera domeny – tego, z którym łączy się okno.
- Dane katalogu zostają w pamięci okna. Na dysk trafiają tylko przez *Eksportuj CSV…*. Ustawienia przechowują przełączniki i
  nazwy zaznaczonych atrybutów, nigdy nazwę, nazwę wyróżniającą ani wartość.

## 6. Ograniczenia i pilotaż

- Sprawdzone tylko na symulowanym katalogu, jeszcze nie na domenie Windows Server: do sprawdzenia zostały szybkość i
  stronicowanie przy dużych OU, członkostwa i członkowie powyżej 1500 wartości oraz to, jak kontroler domeny zwraca
  `memberOf` i `userAccountControl`.
- Wartość, której Twoje konto nie może czytać, wygląda jak pusta.
- Obiekty w OU są dopasowywane po ścieżce, nazwie i typie; obiekt przemianowany lub przeniesiony liczy się jako tylko w A i
  tylko w B.
- Nie są porównywane: drukarki, foldery udostępnione i inne rodzaje obiektów, same jednostki A i B oraz ich łącza zasad
  grupy, jednostki z innego połączenia ani więcej niż dwa obiekty. Porównań się nie zapisuje.
