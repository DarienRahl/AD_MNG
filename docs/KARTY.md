[English](en/CARDS.md) · **Polski**

# Przypisywanie kart RFID w programie Sternik AD

Sternik AD przypisuje karty zbliżeniowe – **MIFARE Classic 1K** – kontom użytkowników: zaznaczasz osoby na liście
obiektów, otwierasz **Przypisz karty…** i skanujesz kartę po karcie czytnikiem, który działa jak klawiatura (**Elatec
TWN4 MultiTech** w trybie emulacji klawiatury). Każdy skan wpisuje numer seryjny karty – jej **UID** – do atrybutu, który
wybierzesz, domyślnie `serialNumber`. W trakcie skanowania nic nie jest zapisywane: karty zapisują się razem, przez ten
sam plan zmian co każda edycja zbiorcza – podgląd „przed → po”, walidację, raport i cofnięcie.

**Znajdź właściciela karty…** odpowiada na pytanie odwrotne – czyja to karta? – dla zeskanowanej karty albo wydrukowanego
na niej numeru (rozdział 11). Rozdział 12 mówi, które atrybuty mogą przechowywać numery kart i jak poznać format, w którym
zapisuje je system kontroli dostępu.

Projekty dla programistów (po angielsku): [dev/phase3-card-assignment.md](dev/phase3-card-assignment.md) (przypisywanie)
i [dev/phase3-card-lookup.md](dev/phase3-card-lookup.md) (wyszukiwanie właściciela, atrybuty kart).

> **Stan:** zbudowane i sprawdzone testami automatycznymi – na fałszywym katalogu, w laboratorium Samba i w testach
> interfejsu na Windows, które symulują klawisze czytnika. Nikt jeszcze nie użył tego z prawdziwym czytnikiem, prawdziwymi
> kartami ani w domenie Windows Server; potwierdzi to pilotaż (rozdział 10).

---

## 1. Gdzie to jest w programie

| Miejsce | Co daje |
|---|---|
| Menu *Akcja* i menu kontekstowe listy obiektów → *Przypisz karty…*, paleta `object.assignCards` | okno **Przypisywanie kart – 12 osób** dla zaznaczonych kont użytkowników (także `inetOrgPerson`) |
| *Narzędzia → Znajdź właściciela karty…* (Ctrl+Shift+K), paleta `tools.cardOwner` | okno **Wyszukiwanie właściciela karty**: zeskanuj kartę albo wpisz jej numer i zobacz, czyja jest (rozdział 11) |

- Wystarczy jeden zaznaczony użytkownik – pojedyncza karta przechodzi przez to samo okno. Inne zaznaczone obiekty (grupy,
  komputery, kontakty) są pomijane, a okno mówi, ile ich było: *3 zaznaczone obiekty nie są użytkownikami*. Bez
  zaznaczonego użytkownika polecenie jest niedostępne: *Zaznacz co najmniej jedno konto użytkownika*.
- Osoby idą **w kolejności, w jakiej pokazuje je lista**. Zanim otworzysz okno, posortuj listę (według nazwiska,
  działu…) tak, żeby zgadzała się z kolejnością kart w stosie.
- Okno należy do swojego okna połączenia: czyta i zapisuje przez jego kontroler domeny i jego poświadczenia.
- To edytor zbiorczy z własnym pierwszym krokiem, **Skanowanie kart**, po którym są zwykłe kroki *Podgląd*, *Wykonanie* i
  *Wyniki*.

## 2. Czytnik

Sternik AD czyta czytnik jak klawiaturę: TWN4 „wpisuje” numer karty i koniec wiersza do okna, które ma klawiaturę. Nie
trzeba niczego instalować. Czytników działających przez PC/SC (CCID) albo wirtualny port COM ta wersja nie czyta.

### Ustawienia TWN4

Zalecane: **oprogramowanie klawiatury** (emulacja klawiatury USB – domyślne ustawienie czytnika), **koniec wiersza**
(Enter) po każdym numerze, **zapis szesnastkowy**, **kolejność bajtów karty** (nie odwrócona), **bez przedrostka i
przyrostka** oraz **cały UID** zamiast stałej liczby bitów – stałe 32 bity obcinają 7-bajtowe UID.

Ustawia się to w narzędziu konfiguracyjnym firmy Elatec. Nazwy ustawień zależą w nim od wersji i nie zostały sprawdzone z
dokumentacją Elateca; potwierdzi je pilotaż (rozdział 10). Co każde ustawienie czytnika oznacza dla programu
(*Ustawienia…*, rozdział 5):

| Co wysyła TWN4 | Ustawienie w programie | Uwaga |
|---|---|---|
| Emulacja klawiatury USB | – | jedyny rodzaj czytnika, który czyta ta wersja |
| Zapis szesnastkowy (zalecany) | *Wejście – co wysyła czytnik* → *Czytnik wysyła*: *Szesnastkowo* (domyślnie) | wielkość liter nie ma znaczenia; separatory spacja, `:` i `-` są pomijane |
| Zapis dziesiętny | *Czytnik wysyła*: *Dziesiętnie* | program bierze najmniejszą z długości 4, 7 albo 10 bajtów, w której mieści się liczba |
| Kolejność bajtów karty (zalecana) | *Wyjście – co zostanie zapisane* → *Kolejność bajtów*: *Tak jak odczytano* (domyślnie) | program bierze bajty w kolejności, w jakiej wysyła je czytnik |
| Odwrócona kolejność bajtów | *Kolejność bajtów*: *Odwrócona* zapisuje z powrotem kolejność karty; *Tak jak odczytano* zapisuje odwrócony numer | sprawdzanie duplikatów znajduje kartę w obu kolejnościach (rozdział 8) |
| Cały UID (zalecany) | – | długości 4, 7 i 10 bajtów są przyjmowane; inne są odrzucane (*Liczba bajtów: 5 – to nie jest długość UID karty MIFARE; sprawdź ustawienia wyjścia czytnika*), chyba że włączysz *Akceptuj inne długości* |
| Stałe 32 bity | – | obcinają 7-bajtowe UID; okno ostrzega, gdy w jednym przejściu są karty 4- i 7-bajtowe |
| Zapis szesnastkowy bez zer wiodących | – | jedna brakująca cyfra zero jest uzupełniana (`4A1B2C3` jest czytane jako `04A1B2C3`), ale UID, który zaczyna się bajtem `00`, przychodzi za krótki (4-bajtowy jako 3 bajty) i jest odrzucany – chyba że włączysz *Akceptuj inne długości*, wtedy zostaje zapisany za krótki, a wiersz dostaje znacznik *Nietypowa długość*; zostaw zera wiodące |
| Przedrostek albo przyrostek (np. `ID:`) | *Przedrostek do usunięcia*, *Przyrostek do usunięcia* | dokładny tekst, najwyżej 16 znaków; wiersz bez niego jest odrzucany. Lepiej: bez przedrostka w czytniku |
| Enter (zalecany) albo Tab po numerze | – | Enter albo Tab, który przychodzi w ciągu 150 ms (przyrostek w rodzaju Enter+Tab), jest pomijany |
| Bez końca wiersza | *Kończ wiersz po przerwie* | 300 ms ciszy kończy wiersz; bez tego okno mówi *Czytnik nie wysyła końca wiersza* |
| Piknięcie przy każdym odczycie | *Dźwięki* (domyślnie włączone) | program ma własne dźwięki (rozdział 7) |

### Układ klawiatury

Czytnik wysyła klawisze, które Windows zamienia na znaki według układu klawiatury. Zapis szesnastkowy jest czytany bez
względu na wielkość liter, więc Caps Lock nie szkodzi, a polskie układy wpisują cyfry i A–F bez zmian. Układy **AZERTY**
(francuski, belgijski) zamieniają cyfry na inne znaki – na czas skanowania użyj innego układu.

## 3. Przejście

### Sprawdzenie czytnika

Za pierwszym razem i zawsze, gdy ustawienia wejścia albo wyjścia zmieniły się od ostatniego potwierdzenia, okno zaczyna
od **Sprawdzenia czytnika**: *Zeskanuj dowolną kartę dwa razy. Nic nie zostanie przypisane.* *Sprawdź czytnik…* na pasku
kroku uruchamia je zawsze, gdy nie jest otwarte pytanie, panel ustawień ani pole wpisywania.

1. **Pierwszy odczyt** pokazuje surowy tekst (spacje jako `·`), liczbę bajtów, największy odstęp między dwoma znakami i
   *Możliwe odczytania*: wejście szesnastkowe i dziesiętne, każde w kolejności odczytu i odwróconej, dziesiętnie z zerami
   wiodącymi i bez nich.
2. **Drugi odczyt** musi dać ten sam tekst. Jeśli nie daje, okno mówi *Ta karta przy każdym odczycie podaje inny numer
   (losowy identyfikator – telefony, niektóre karty DESFire) – nie można jej użyć* albo *Oba odczyty się różnią – czytnik
   może działać niestabilnie; zeskanuj ponownie*, a sprawdzenie zaczyna się od nowa.
3. Stały przedrostek albo przyrostek, który sprawdzenie znajdzie, jest nazwany (*Usuń przedrostek „ID:”*); wybór
   odczytania przenosi go do ustawień wejścia.
4. **Wybierz:** *Użyj tego formatu* przy odczytaniu zgodnym z numerem wydrukowanym na karcie (rozdział 4), ustawienie
   znalezione przez *Porównaj z zapisaną kartą* (rozdział 4) albo *Zachowaj moje ustawienia*.
5. **Potwierdź i zacznij** zapisuje format, kopię potwierdzonych wyborów i odstęp skanu, którego nauczyło się
   sprawdzenie (rozdział 7) – nigdy numeru karty – i przejście się zaczyna. Kolejne okno nie pyta ponownie, dopóki
   ustawienia wejścia albo wyjścia się nie zmienią.

### Skanowanie

Po lewej okno pokazuje duże **bieżącą osobę** – nazwisko, nazwę logowania, dział, stanowisko i zdjęcie (`thumbnailPhoto`,
gdy jest) – pod nią pole skanowania (*Numer karty*), notatkę *Gotowy – zeskanuj kartę: Jan Kowalski* i wiersz
**Ostatnia: 04A1B2C3 → Jan Kowalski (3 z 12)** z poleceniem *Cofnij*. Po prawej jest lista *Osoby* (*Lp.*, *Stan*,
*Osoba*, *Nazwa logowania*, *Dział*, *Karta*, *Uwagi*), a pod nią szczegóły zaznaczonego wiersza. Wiersz stanu mówi
*12 osób: 7 zeskanowanych kart, 1 wymaga uwagi, 4 pozostały*.

- **Na początku** okno odczytuje osoby (*Odczytywanie osób: …*, z *Zatrzymaj* i *Ponów*); skan w tym czasie jest
  odrzucany: *Poczekaj – osoby są jeszcze odczytywane*. Potem w tle są odczytywane karty już przypisane w domenie
  (*Odczytywanie kart już przypisanych (serialNumber) – odczytano 3 200*); skanowanie na nie nie czeka.
- **Dobry skan** przypisuje kartę bieżącej osobie, odtwarza dźwięk przyjęcia z błyskiem i przechodzi do następnej osoby,
  która czeka – za bieżącą w kolejności listy, a jeśli takiej nie ma, do pierwszej od góry. Wiersz, który nazywa wiersz
  *Ostatnia*, jest przez chwilę wyróżniony.
- **Odrzucony skan** nie przechodzi dalej: notatka pod polem skanowania mówi dlaczego (*Liczba bajtów: 5 – to nie jest
  długość UID karty MIFARE…*, *Liczba cyfr: 10 – to wygląda na liczbę dziesiętną* z *Czytaj wejście jako dziesiętne*,
  *Liczba znaków: 17 – atrybut employeeID przyjmuje najwyżej 16; wybierz zapis szesnastkowy albo inny atrybut*), z niskim
  dźwiękiem i błyskiem w kolorze błędu.
- **Gdy nikt nie czeka, nie ma bieżącej osoby**, a skan jest odrzucany: *Nikt nie czeka – naciśnij Podgląd albo ustaw
  bieżącą osobę*.
- **Stany wiersza:** *Czeka*, *Ma kartę* (atrybut ma już wartość), *Zeskanowano*, *Sprawdzanie…* (karty już przypisane są
  jeszcze odczytywane), *W użyciu* (karta jest na innym obiekcie), *Już ma* (zeskanowana karta jest własną kartą tej
  osoby, w dowolnym formacie), *Nie sprawdzono* (nie udało się odczytać kart już przypisanych), *Pominięto*; *Nie
  znaleziono* przy osobie, której nie udało się odczytać.
- **Uwagi wiersza:** *Wpisano ręcznie*, *Zastąpiono* (skan z tego przejścia został zastąpiony), *Zastępuje 0A0B0C0D*,
  *2 karty*, *Przeniesiono od: Anna Nowak*, *Same cyfry*, *Nietypowa długość*. Wracają w podglądzie (rozdział 3,
  *Podgląd, wykonanie i cofnięcie*).
- **Kliknięcie tylko pokazuje.** Zaznacza wiersz i pokazuje jego szczegóły (bieżące wartości; przy *W użyciu* –
  właściciela). Bieżącą osobę ustawia się świadomie: dwukrotnym kliknięciem, Enterem na wierszu albo *Ustaw jako bieżącą*
  (Alt+C). *Poprzednia osoba* (Alt+P) ustawia jako bieżący wiersz przed bieżącym, *Pomiń* (Alt+S) oznacza bieżący wiersz
  jako *Pominięto* i przechodzi dalej, a *Usuń kartę* w szczegółach zdejmuje z wiersza kartę z tego przejścia.
- Żaden przycisk okna nie jest domyślny, a każdy skrót, który może zadziałać podczas skanowania, ma Ctrl albo Alt: czytnik
  w trybie klawiatury nie wysyła modyfikatorów, więc skan niczego nie naciśnie.

### Poprawki

- **Cofnij ostatni skan** (Ctrl+Z albo *Cofnij* w wierszu *Ostatnia*) zdejmuje ostatnio przypisaną kartę i przywraca
  wiersz do poprzedniego stanu, razem z kartą, którą ten skan zastąpił; ta osoba znów jest bieżąca. Można cofać wiele razy:
  okno trzyma skany jak stos.
- **Powtórzony odczyt** – ta sama karta co ostatnio przyjęta, zanim przyszła inna – jest pomijany z cichą notatką *Ta
  sama karta ponownie – pominięto*, bez dźwięku: czytniki wysyłają kartę ponownie, dopóki leży przy czytniku. Po *Cofnij
  ostatni skan* tę samą kartę można zeskanować dla właściwej osoby.
- **Ta sama karta dla drugiej osoby** jest odrzucana: *Już zeskanowana dla: Anna Nowak*. Notatka ma *Przenieś tutaj*
  (Alt+M): karta schodzi z Anny (jej wiersz znów czeka) i trafia do bieżącej osoby z uwagą *Przeniesiono od: Anna Nowak*.
- **Nowa karta dla osoby, która ma już kartę z tego przejścia,** czeka na odpowiedź na pytanie *Jan Kowalski ma już
  kartę 04A1B2C3 z tego przejścia – zastąpić ją kartą 0BB2C3D4?* – *Zastąp* (Alt+R) albo *Zostaw* (Alt+K). Do odpowiedzi
  inne skany są odrzucane (*Najpierw odpowiedz na pytanie*).
- **Same cyfry.** W trybie szesnastkowym wiersz złożony z samych cyfr i o długości UID jest przyjmowany z uwagą *Same
  cyfry*. Drugi taki wiersz z rzędu zatrzymuje przejście pytaniem *Wszystkie dotychczasowe skany to same cyfry – czy
  czytnik wysyła liczby dziesiętne?* – *Wysyła dziesiętnie* (karty z samych cyfr są odczytywane ponownie jako dziesiętne;
  karta, która przestała pasować, jest usuwana i nazwana) albo *Wysyła szesnastkowo*. Pytania nie ma, gdy sprawdzenie
  czytnika w tym oknie potwierdziło zapis szesnastkowy.
- **Inne ustalenia z kolejnych skanów:** karty 4- i 7-bajtowe w jednym przejściu (*Karty o długości 4 i 7 bajtów w jednym
  przejściu – sprawdź ustawienia wyjścia czytnika (stałe 32 bity obcinają 7-bajtowe UID)*), ten sam obcy przedrostek w
  dwóch odrzuconych wierszach (*Każdy skan zaczyna się od „x” – usuń to w ustawieniach czytnika albo ustaw usuwanie
  przedrostka*, z *Usuń przedrostek „x”*) i wiersz o długości 8 albo 14 bajtów (*To wygląda na dwie połączone karty – czy
  czytnik wysyła koniec wiersza?*).

### Karty już przypisane w domenie

Okno raz odczytuje do pamięci wartości wybranego atrybutu wszystkich osób w domenie i od razu sprawdza z nimi każdy skan –
w dowolnym formacie (rozdział 8):

- **W użyciu:** karta jest na innym obiekcie. Notatka podaje właściciela, zapisaną wartość i sposób dopasowania: *Ta karta
  jest przypisana do: Anna Nowak (serialNumber, zapisana jako 3283263748 – dziesiętnie, odwrócona kolejność bajtów)*.
  Szczegóły wiersza podają nazwę i nazwę wyróżniającą właściciela, *Zapisana jako*, *Dopasowana jako* oraz **Otwórz
  właściciela**, które otwiera właściwości właściciela (przejście pokazuje wtedy *Wstrzymano*, a skan w tamtym oknie jest
  zatrzymywany – rozdział 7). Wiersz *W użyciu* trafia do podglądu, który sprawdza jeszcze raz: dopóki karta jest u
  właściciela, wiersz jest tam błędem i nie zostanie zapisany. Żeby przenieść kartę, najpierw zdejmij ją właścicielowi
  (w jego właściwościach albo poleceniem edytora zbiorczego *Usuń wartości*).
- **Późny konflikt:** karta zeskanowana, gdy karty już przypisane były jeszcze odczytywane, może okazać się zajęta, gdy
  odczyt się skończy. Okno odtwarza dźwięk uwagi i zostawia notatkę *Karta osoby Jan Kowalski (wiersz 5) jest już
  przypisana do: Anna Nowak* z *Przejdź do wiersza* i *Ukryj*.
- **Nie sprawdzono:** gdy odczyt kart już przypisanych się nie uda albo zostanie zatrzymany, zeskanowane wiersze mają stan
  *Nie sprawdzono*, a wiersz stanu proponuje *Ponów*. Podgląd i tak sprawdza jeszcze raz.

### Osoby, które mają już kartę

Domyślnie są **pomijane**: ich wiersze mają stan *Ma kartę* i przejście samo do nich nie przechodzi. *Ustaw jako
bieżącą*, dwukrotne kliknięcie, Enter na wierszu albo *Poprzednia osoba* mogą jednak ustawić taką osobę jako bieżącą,
a skan zastępuje wtedy jej kartę jak w tabeli poniżej, tak jak przy włączonej opcji. Z *Także osoby, które mają już
kartę* (*Ustawienia…*) czekają jak inni. Skan daje, zależnie od tego, co osoba ma:

| Osoba ma | Atrybut jednowartościowy | Atrybut wielowartościowy (`serialNumber`) |
|---|---|---|
| nic | kartę | kartę |
| inne wartości | karta je zastępuje (*bieżąca → nowa*) | karta je **zastępuje** (*Zastępuje 0A0B0C0D*) – albo, z *Zachowaj też starą kartę* w szczegółach wiersza, zostaje dodana obok nich (*2 karty*) |
| tę samą kartę, w dowolnym formacie | nic się nie zmienia (*Już ma*); *Zapisz w wybranym formacie* przepisuje tę jedną wartość | tak samo |

Zastępowanie jest domyślne, bo nowa karta zwykle zastępuje zgubioną, a zgubiona karta musi przestać działać – system
kontroli dostępu, który bierze karty z AD, nadal by ją wpuszczał.

### Podgląd, wykonanie i cofnięcie

- **Podgląd** jest dostępny, gdy co najmniej jeden wiersz ma stan *Zeskanowano*, *Sprawdzanie…*, *Nie sprawdzono* albo
  *W użyciu*. Buduje jeden plan zmian i sprawdza wszystko jeszcze raz: każda osoba jest znajdowana po `objectGUID` (zmiana
  nazwy albo przeniesienie w międzyczasie nie przeszkadza), reguły wartości atrybutu, Twoje prawo do jego zapisu i karty
  już przypisane, odczytane ponownie. Wiersze *Już ma* nie są zmianą, wiersze *W użyciu* są błędami z właścicielem i
  zapisaną wartością. Uwagi wierszy są w filtrze *Ostrzeżenia* (*Wpisano ręcznie – sprawdź numer.*, *Same cyfry – sprawdź,
  czy czytnik wysyła zapis szesnastkowy.* i pozostałe; *2 karty* to ostrzeżenie, że atrybut zachowuje pozostałe wartości;
  *Zastępuje* widać jako „przed → po”).
- **Wykonaj.** Powyżej progu potwierdzenia z ustawień (*Pytaj o potwierdzenie powyżej (obiektów)*, domyślnie 25)
  potwierdzasz wpisaniem. Zapis u każdej osoby to porównanie i zamiana wartości odczytanych przez plan: jeśli któraś z
  nich została w międzyczasie zmieniona albo usunięta albo ktoś w międzyczasie dodał tę samą kartę w tej samej postaci,
  zapis kończy się konfliktem i niczego nie nadpisuje, a **Ponów nieudane** planuje go ponownie. Inna wartość, którą
  ktoś w międzyczasie dodał do atrybutu wielowartościowego (`serialNumber`), nie jest usuwana – zostaje obok karty, a
  zapis się udaje; w atrybucie jednowartościowym taka wartość kończy zapis konfliktem.
- **Cofnij** w wynikach zdejmuje karty pod tym samym warunkiem: woli się nie udać, niż usunąć wartość, którą ktoś zapisał
  później; wartości dodane przez innych zostają.
- **Wstecz** z wyników wraca do przejścia, które ponownie odczytuje bieżące wartości i karty już przypisane: zapisane
  karty mają teraz stan *Ma kartę*.

### Zamknięcie, eksport i koniec sesji

- **Zamknięcie** z kartami, które nie zostały zapisane, pyta *Odrzucić 7 zeskanowanych kart, które nie zostały zapisane?*
  z trzecią odpowiedzią **Najpierw wyeksportuj listę**. W trakcie wykonania najpierw pada pytanie edytora zbiorczego z
  trzema odpowiedziami (*Zatrzymaj i zamknij*, *Zamknij i kontynuuj w tle*, *Nie zamykaj*).
- **Eksportuj listę…** (po lewej w stopce okna, na każdym kroku, dopóki jakieś karty nie są zapisane) zapisuje plik CSV
  `cards-yyyyMMdd-HHmm.csv` z kolumnami *Osoba*, *Nazwa logowania* i *Karta (serialNumber)* – wartością taką, jaka
  zostałaby zapisana. Plik zawiera numery kart; powiadomienie po zapisie mówi *Plik zawiera wartości kart. Przechowuj go
  tak bezpiecznie jak dane systemu kontroli dostępu.*
- **Gdy sesja okna się skończy,** wiersze zostają widoczne, skanowanie się zatrzymuje (*Sesja tego okna została
  zakończona – skanowanie zatrzymano. Wyeksportuj listę, aby zachować zeskanowane karty.*), a ochrona z rozdziału 7
  działa dalej.

## 4. Numer wydrukowany na karcie

Na wielu kartach jest wydrukowany numer, a systemy kontroli dostępu pokazują własny. Rzadko jest on równy temu, co wysyła
czytnik: często to wartość dziesiętna bajtów w odwróconej kolejności. Ta sama karta w formatach programu (czytnik wysyła
zapis szesnastkowy w kolejności karty):

| Ustawienie | UID `04 A1 B2 C3` (4-bajtowy NUID) | UID `04 52 6F 1A 2B 3C 80` (7-bajtowy) |
|---|---|---|
| Szesnastkowo, wielkie litery, tak jak odczytano (domyślnie) | `04A1B2C3` | `04526F1A2B3C80` |
| Szesnastkowo, małe litery | `04a1b2c3` | `04526f1a2b3c80` |
| Szesnastkowo, wielkie litery, separator `:` | `04:A1:B2:C3` | `04:52:6F:1A:2B:3C:80` |
| Szesnastkowo, wielkie litery, odwrócona | `C3B2A104` | `803C2B1A6F5204` |
| Dziesiętnie, tak jak odczytano | `77705923` | `1216537040731264` |
| Dziesiętnie, tak jak odczytano, pełna szerokość | `0077705923` | `01216537040731264` |
| Dziesiętnie, odwrócona (numer, który wiele systemów kontroli dostępu drukuje na karcie) | `3283263748` | `36094952843727364` |

**Ze sprawdzeniem czytnika:** zeskanuj kartę dwa razy i poszukaj jej wydrukowanego numeru wśród *Możliwych odczytań*;
naciśnij *Użyj tego formatu* przy odczytaniu, które jest mu równe, a potem *Potwierdź i zacznij*. Jeśli żadne nie jest
równe, wydrukowany numer nie jest UID (np. to numer systemu kontroli dostępu) – użyj *Porównaj z zapisaną kartą* albo
zapytaj dostawcę systemu, co przechowuje.

### Porównaj z zapisaną kartą

To najszybszy sposób, żeby zapisywać karty dokładnie tak, jak przechowuje je już system kontroli dostępu. Potrzebna jest
osoba z tego przejścia, której wiersz ma stan *Ma kartę* – zaznacz jedną taką osobę, zanim otworzysz okno.

1. W sprawdzeniu czytnika, pod *Porównaj z zapisaną kartą*, wybierz tę osobę z listy (*Wybierz osobę ze stanem „Ma
   kartę”, a potem zeskanuj jej kartę*) i naciśnij **Porównaj z zapisaną kartą**.
2. Zeskanuj kartę tej osoby.
3. Okno wymienia każde ustawienie, które dokładnie odtwarza jedną z jej zapisanych wartości: szesnastkowo w obu
   wielkościach liter, w obu kolejnościach bajtów i z każdym separatorem, dziesiętnie w obu kolejnościach z zerami
   wiodącymi i bez nich oraz w szerokości samej zapisanej wartości – każde dla wejścia szesnastkowego i dziesiętnego – a
   także *Tak jak wysłano* (*Te ustawienia odtwarzają zapisaną wartość osoby Jan Kowalski:*). Naciśnij *Użyj tego
   formatu* przy jednym z nich, a potem *Potwierdź i zacznij*.
4. *Żadne ustawienie nie odtwarza zapisanej wartości osoby Jan Kowalski – sprawdź, czy to jej karta, albo użyj zapisu
   „Tak jak wysłano”* oznacza, że zapisana wartość nie jest tą kartą w żadnym formacie programu.

### Wpisz numer…

Dla karty, której czytnik nie odczyta, albo numeru z listy: **Wpisz numer…** (Alt+T) otwiera w miejscu pola skanowania
*Wpisz numer wydrukowany na karcie* z własnym *Formatem wpisanego numeru* – domyślnie *Dziesiętnie* – i kolejnością bajtów
(*Odwrócona*, gdy wydrukowany numer jest odwrócony). *Przypisz* przypisuje go bieżącej osobie, *Zamknij* (albo Esc)
zamyka pole. Karta ma uwagę *Wpisano ręcznie*, a podgląd ostrzega *Wpisano ręcznie – sprawdź numer.* Wiersz, który
wpada do tego pola z prędkością czytnika, jest odrzucany: *To przyszło z czytnika – zamknij pole wpisywania, aby
skanować*.

## 5. Ustawienia

**Ustawienia…** (Alt+O) otwierają panel *Ustawienia kart* nad krokiem; przejście jest w tym czasie wstrzymane
(*Wstrzymano – zamknij ustawienia, aby skanować*). Wybory są wersją roboczą: **Zastosuj** mówi, co zrobi – *Zastosuj – 30
zeskanowanych kart zostanie pokazanych w nowym formacie* albo, dla innego atrybutu, *Zastosuj – bieżące wartości zostaną
odczytane ponownie, a 30 zeskanowanych kart sprawdzonych ponownie* – a **Anuluj** (albo Esc) je odrzuca. Gdy któraś
zeskanowana karta nie pasuje do wersji roboczej (za mała stała szerokość, wartość za długa dla atrybutu, brak przedrostka
przy *Tak jak wysłano*), panel mówi dlaczego, a *Zastosuj* pozostaje niedostępne: Zastosuj nigdy nie gubi karty.

- **Atrybut.** Każda pozycja pokazuje nazwę wyświetlaną atrybutu i jego nazwę LDAP (samą nazwę LDAP, gdy schemat nie ma
  nazwy wyświetlanej), rodzaj (*tekst* albo *cyfry*), czy jest jedno- czy wielowartościowy i limit długości. Najpierw
  *Sugerowane*: `serialNumber`, `employeeNumber`, `employeeID`, `extensionAttribute1`–`15` i
  `msDS-cloudExtensionAttribute1`–`20`, jeśli schemat je ma; potem *Nazwa wskazuje na kartę* – atrybuty z całego
  schematu, których nazwa LDAP zawiera `csn`, `card`, `kart`, `rfid`, `badge`, `mifare` albo `legit` (np. własny
  `uLLegPracCSN`); potem *Inne atrybuty* (atrybuty tekstowe i cyfrowe dozwolone zarówno u użytkowników, jak i u
  `inetOrgPerson`, oraz atrybut użyty ostatnio, gdy dopuszczają go klasy tylko części kont). Atrybut, który wnosi tylko
  klasa pomocnicza części kont, ma dopisek *tylko na kontach, których klasy go dopuszczają*: przejście odczytuje go z
  osobami, a osoba, której klasy go nie dopuszczają, ma stan *Pominięto* z powodem *Klasy tego konta nie dopuszczają
  atrybutu …* – karta już zeskanowana dla takiej osoby zostaje i czeka, aż zostanie zastosowany atrybut, który jej klasy
  dopuszczają. Atrybut przyjmujący tylko cyfry (Numeric String) jest na liście zawsze; jego wybór ustawia zapis
  *Dziesiętnie*, a zapisu szesnastkowego panel dla niego nie przyjmuje. Nie są oferowane: tożsamości (`sAMAccountName`,
  `userPrincipalName`, `mail`, `proxyAddresses`, `displayName`), `description` (u użytkowników jedna wartość), atrybuty
  tajne i poufne oraz atrybuty tylko do odczytu, binarne, powiązane i z nazwą wyróżniającą. Pod listą: dla `employeeID`
  i `employeeNumber` *Używany też jako numer kadrowy: klucz importu CSV, atrybut dopasowania kreatora zakładania wielu
  kont; Watchdog zgłasza jego zmiany* oraz *Twoje konto może nie mieć prawa zapisu tego atrybutu u osoby Jan Kowalski –
  podgląd sprawdzi wszystkich*, gdy skuteczne uprawnienia pierwszej osoby go nie obejmują (dla atrybutu, który
  dopuszczają klasy tylko części kont – tylko gdy dopuszczają go klasy tej osoby). Domyślny jest atrybut użyty ostatnio.
  Gdy nie można go użyć (nie ma go w schemacie domeny, przechowuje dane binarne, jest tajny lub poufny albo nie można w
  nim zapisać numeru karty), przejście mówi to w uwadze na górze kroku i używa `serialNumber` (potem `employeeNumber`) –
  ustawienie zmienia się dopiero po *Zastosuj*. Tam, gdzie las nie ma nazwy wyświetlanej dla `serialNumber`, program
  nazywa go *Numer seryjny* – także w kolumnach listy.
- **Także osoby, które mają już kartę** (domyślnie wyłączone – rozdział 3).
- **Wejście – co wysyła czytnik:** *Czytnik wysyła* (*Szesnastkowo* albo *Dziesiętnie*), *Przedrostek do usunięcia*,
  *Przyrostek do usunięcia*, *Akceptuj inne długości* (wiersze o innej długości mają uwagę *Nietypowa długość*), *Kończ
  wiersz po przerwie*.
- **Wyjście – co zostanie zapisane:** *Zapis* (*Szesnastkowo, wielkie litery* – domyślnie, *Szesnastkowo, małe litery*,
  *Dziesiętnie*, *Tak jak wysłano*), *Kolejność bajtów* (*Tak jak odczytano*, *Odwrócona*), *Separator szesnastkowy*
  (*Brak*, *Dwukropek (:)*, *Spacja*, *Myślnik (-)*), *Zera wiodące (dziesiętnie)* (*Bez zer wiodących*, *Pełna szerokość*
  – 10 cyfr dla 4 bajtów, 17 dla 7, 25 dla 10 – albo *Stała szerokość* z polem *Szerokość*, 1–64: dłuższa wartość jest
  odrzucana, nigdy obcinana) i *Przykład*. **Tak jak wysłano** zapisuje wiersz dokładnie tak, jak wysłał go czytnik, po
  usunięciu przedrostka i przyrostka, bez czytania go jako liczby – dla czytnika ustawionego już dokładnie tak, jak
  oczekuje system kontroli dostępu, albo dla formatów, których program nie czyta (Wiegand).
- **Wpisywane numery:** format *Wpisz numer…*.
- **Dźwięki** (domyślnie włączone): *Czytnik piszczy przy każdym odczycie – piknięcie bez dźwięku programu oznacza, że skan
  trafił gdzie indziej*.
- **Ostatni skan:** surowy tekst ostatniego wiersza, jego bajty, największy odstęp, *Wartość do zapisania* w formacie
  wersji roboczej i *Inne formaty* – żeby dopasować wydrukowany numer w trakcie zmiany ustawień. Tylko w pamięci.
- **Wyszukiwanie właściciela karty:** *Szukaj także w* – najwyżej dwa kolejne atrybuty, które przeszukuje wyszukiwanie –
  i *Pokazuj zdjęcia* (rozdział 11).

Program zapamiętuje wyłącznie wybory – atrybut, *Także osoby, które mają już kartę*, wejście, wyjście, format wpisywanych
numerów, *Dźwięki*, odstęp skanu, potwierdzone wybory, *Szukaj także w* i *Pokazuj zdjęcia* – nigdy numeru karty, skanu,
nazwiska ani zdjęcia. *Przypisz karty* pracuje na ustawieniach, z którymi zostało otwarte, i zmienia je tylko własnym
*Zastosuj*, sprawdzeniem czytnika i propozycjami; *Zastosuj* w drugim oknie z kartami nie zmienia kart pierwszego.
*Znajdź właściciela karty* odczytuje je od nowa przy każdej karcie (rozdział 11).

Te same ustawienia kart są też w oknie ustawień programu: **Narzędzia → Ustawienia → Karty** ([USTAWIENIA.md, rozdział
7](USTAWIENIA.md#7-karty)). Tam wybiera się **atrybut karty** i **Szukaj także w** – z tych samych list, ze schematu
domeny okna (bez połączenia listy są nieaktywne) – oraz przełączniki **Pokazuj zdjęcia** i **Dźwięki**. Strona pokazuje
składnię wybranego atrybutu i domenę, której schemat odczytała, co wysyła czytnik, jak numer jest zapisywany i czy
format potwierdził skan kontrolny. **Format czytnika** zmienia się tylko tam, gdzie jest czytnik: tutaj (*Ustawienia…*)
albo ⚙ w wyszukiwaniu właściciela karty. Inny atrybut wybrany w oknie ustawień – także przywrócony do domyślnego albo
zaimportowany z pliku ustawień – działa jak zmiana atrybutu tutaj: następne przejście zaczyna się od sprawdzenia
czytnika. Zmiany z okna ustawień obowiązują po kliknięciu *Zapisz*; otwarte *Przypisz karty* pracuje dalej na
ustawieniach, z którymi zostało otwarte.

## 6. Stos kart z dala od czytnika

TWN4 czyta kartę przez kilka centymetrów. Trzymaj stos kart z dala od czytnika, przykładaj jedną kartę naraz i zabierz ją,
zanim weźmiesz następną. Jeśli następna karta ze stosu zostanie odczytana razem z nią, trafi do niewłaściwej osoby – a okno
dowie się o tym dopiero wtedy, gdy ta karta zostanie zeskanowana ponownie (*Już zeskanowana dla: Anna Nowak*: wtedy
*Cofnij ostatni skan* albo *Przenieś tutaj*). Po każdym skanie zerknij na wiersz **Ostatnia**: nazywa kartę i osobę.

## 7. Klawiatura i ochrona przed odczytem w innym oknie

- **Okno z kartami musi mieć klawiaturę.** Notatka pod polem skanowania mówi *Gotowy – zeskanuj kartę: Jan Kowalski*
  tylko wtedy, gdy okno może przyjąć skan; w przeciwnym razie *Wstrzymano – to okno nie ma klawiatury* (albo *Wstrzymano –
  zamknij ustawienia, aby skanować*, *Wstrzymano – odpowiedz na pytanie, aby skanować*, *Wstrzymano – zamknij pole
  wpisywania, aby skanować*, *Wstrzymano – trwa odczyt osób*, *Wstrzymano – wróć, aby przypisać więcej kart*). Kliknij
  okno: pole skanowania dostanie klawiaturę.
- **W oknie z kartami skan zawsze trafia do pola skanowania.** Gdziekolwiek jest fokus – na przycisku, na liście osób, na
  *Zamknij* albo *Podgląd* w stopce, w otwartym menu kontekstowym – znaki trafiają do pola skanowania, więc spacja ani
  Enter skanu niczego nie naciskają. Enter albo Tab, który czytnik wysyła w ciągu 150 ms po końcu wiersza, jest pomijany.
  Spacja albo Tab naciśnięte przez Ciebie działają jak zwykle. Ctrl+Z to *Cofnij ostatni skan*, gdziekolwiek jest fokus.
- **Skan czy wpisany numer.** Wiersz z co najmniej 4 znaków, w którym największy odstęp między dwoma znakami nie
  przekracza **odstępu skanu**, jest skanem; każdy inny wiersz został wpisany i ma uwagę *Wpisano ręcznie*. Odstęp skanu
  to 50 ms; sprawdzenie czytnika ustawia go na 1,5 raza największego zmierzonego odstępu, od 30 do 100 ms.
- **Nie na innych krokach.** Na krokach *Podgląd*, *Wykonanie* i *Wyniki* oraz przy otwartym panelu ustawień albo polu
  wpisywania odczyt nie jest używany: nic nie zostaje naciśnięte – także *Wykonaj* – pole, do którego wpadł, wraca do
  poprzedniej treści, a okno mówi *Karta została odczytana, gdy okno nie było gotowe – nie została użyta* (na innych
  krokach: *… Wróć, aby przypisać więcej kart*). Odczyt, który trafi do samego pola wpisywania, jest odrzucany tam: *To
  przyszło z czytnika – zamknij pole wpisywania, aby skanować*.
- **Inne okna programu – ochrona.** Dopóki okno z kartami – *Przypisz karty* albo *Znajdź właściciela karty* – jest
  otwarte, odczyt w dowolnym innym oknie Sternika AD – w oknie głównym i jego liście, w innym oknie połączenia, w
  arkuszu właściwości, w oknie dialogowym – jest zatrzymywany: gdy Enter albo Tab przychodzi po ciągu co najmniej 6
  znaków w tempie czytnika, Enter albo Tab nie dociera, więc *OK* arkusza właściwości nie zostaje naciśnięte, a lista
  niczego nie otwiera. Pole tekstowe dostaje z powrotem swój tekst, a lista rozwijana swój wybór; pole hasła nigdy nie
  jest odczytywane, a zaznaczenie listy nie jest przywracane – notatka to mówi. Okno z kartami wychodzi na wierzch z
  dźwiękiem uwagi i notatką *Karta została odczytana do okna „<tytuł okna>” i nie została użyta. Pole zostało
  przywrócone* (albo *Sprawdź tamto okno*). Zostaje za otwartym oknem modalnym.
- **Innych programów nie da się ochronić.** Odczyt, gdy klawiaturę ma inny program – Notatnik, przeglądarka, komunikator
  – trafia do tego programu, a Sternik AD nie może go zobaczyć ani zatrzymać. Znak: **czytnik piszczy przy każdym
  odczycie; piknięcie bez dźwięku programu oznacza, że odczyt trafił gdzie indziej**.
- **Dźwięki.** Przypisana karta – krótki wysoki dźwięk; odrzucony odczyt – niski; coś do sprawdzenia – dwa dźwięki.
  Każdemu towarzyszy krótki błysk pola skanowania i panelu osoby bieżącej (także przy wyłączonych dźwiękach i na pulpicie
  zdalnym bez dźwięku). Dźwięki tworzy program i nie zależą od schematu dźwięków Windows.
- **Pulpit zdalny.** Przez pulpit zdalny odstępy między klawiszami są niepewne: znaki skanu mogą przychodzić z większymi
  przerwami i wiersz dostaje wtedy uwagę *Wpisano ręcznie*. Uruchom *Sprawdź czytnik…* w sesji zdalnej (uczy się odstępu do
  100 ms); jeśli skany nadal są oznaczane jako wpisane, skanuj na stacji lokalnej. Czytnik działający przez PC/SC – pulpit
  zdalny przekierowuje czytniki kart inteligentnych – jest planowany w późniejszej wersji.

## 8. Co obejmuje sprawdzanie duplikatów

Okno i podgląd porównują kartę z wartościami **wybranego atrybutu** **wszystkich osób** (użytkowników, `inetOrgPerson` i
kontaktów) **domeny okna**, w dowolnym formacie: szesnastkowo w obu wielkościach liter, z dowolnym separatorem (spacja,
`:`, `-`, `.`) albo bez zer wiodących, dziesiętnie i w obu kolejnościach bajtów. **Nie** obejmuje:

- **innych atrybutów** – karta zapisana w `employeeID` nie zostanie znaleziona, gdy przypisujesz `serialNumber`;
- **komputerów i innych obiektów** – `serialNumber` komputera często zawiera numer seryjny sprzętu;
- **innych domen lasu** – sprawdzanie czyta jedną domenę przez kontroler domeny okna (w laboratorium Samba
  `serialNumber` nie ma w wykazie globalnym);
- **wartości, których Twoje konto nie może odczytać** – ich właściciel wygląda na wolnego;
- **replikacji** – karty zapisanej przed chwilą na innym kontrolerze domeny może jeszcze nie być;
- **dwóch okien z kartami jednocześnie** – nie widzą swoich skanów, a dwa plany zrobione, zanim którykolwiek został
  zapisany, oba przechodzą;
- **karty przeniesionej w obrębie jednej partii** – gdy A dostaje nową kartę, a stara karta A jest skanowana dla B,
  sprawdzanie widzi katalog sprzed partii, więc wiersz B ma stan *W użyciu*. Okno to mówi (*Anna Nowak to osoba z tego
  przejścia, której karta jest właśnie zastępowana – zapisz tę partię, a potem przypisz kartę ponownie*): zapisz tę
  partię, a potem przypisz kartę B w nowym przejściu.

**Wartości złożone z samych cyfr mogą pasować w dwóch odczytaniach.** Zapisana wartość z samych cyfr ma odczytanie
szesnastkowe i dziesiętne, a każdy UID odwrócony jest też poprawnym UID, więc może pasować inna karta. Przykład: UID
`77 70 59 23` zapisany szesnastkowo jako `77705923` jest równy odczytaniu dziesiętnemu `04 A1 B2 C3`. Przy losowych UID
zdarza się to rzadko – znacznie rzadziej niż raz na 100 000 skanów przy 10 000 zapisanych kart 4-bajtowych. Notatka
pokazuje zapisaną wartość i odczytanie, które pasowało, więc można to rozpoznać. Ta wersja nie pozwala tego obejść: okno i
podgląd odrzucają taką kartę.

## 9. Bezpieczeństwo

- **UID nie jest tajemnicą.** UID karty MIFARE Classic można skopiować na „magiczne” karty, w których UID da się zapisać,
  więc system kontroli dostępu nie powinien ufać samemu UID.
- **Kto może go odczytać:** w domyślnej domenie każdy uwierzytelniony użytkownik może odczytać `serialNumber` dzięki
  dziedziczonym uprawnieniom odczytu (na przykład grupy Pre-Windows 2000 Compatible Access). W laboratorium Samba
  `serialNumber` nie należy do żadnego zestawu właściwości (nie ma `attributeSecurityGUID`), nie jest indeksowany i nie ma
  go w wykazie globalnym; w Windows Server AD nie zostało to jeszcze potwierdzone – sprawdzi to pilotaż.
- **Watchdog** zgłasza zmiany `employeeID` i `employeeNumber`, a nie `serialNumber`.
- **Nic na dysku.** Numery kart, osoby, ich zdjęcia, karty już przypisane oraz odpowiedzi i historia *Znajdź właściciela
  karty* istnieją tylko w pamięci okna i znikają z nim; ustawienia przechowują wyłącznie wybory (rozdział 5). Jedynym
  wyjątkiem jest lista, którą sam wyeksportujesz – zawiera numery kart, więc chroń ją jak dane systemu kontroli dostępu.
- Każdy zapis idzie przez plan zmian: podgląd, walidacja, dziennik sesji i cofnięcie.

## 10. Ograniczenia i pilotaż

Ograniczenia tej wersji:

- **Tylko emulacja klawiatury.** Czytniki PC/SC (CCID) i na porcie COM nie są czytane.
- **Okno z kartami musi być na wierzchu**, a odczytów trafiających do innych programów nie da się zatrzymać (rozdział 7).
- **Sprawdzanie duplikatów** obejmuje jeden atrybut, osoby i jedną domenę i nie widzi trwającej replikacji ani innego
  okna z kartami (rozdział 8).
- **Wartości z samych cyfr mogą pasować w dwóch odczytaniach**, bez możliwości obejścia (rozdział 8).
- **Brak formatów Wiegand i kodu obiektu (facility code)** – *Tak jak wysłano* zapisuje taki wiersz bez zmian.
- **Losowe identyfikatory** (telefony, niektóre karty DESFire) wykrywa tylko sprawdzenie czytnika, a nie samo przejście.
- **Układy AZERTY** psują cyfry.
- **Znajdź właściciela karty** przeszukuje jedną domenę przez kontroler domeny okna – bez wykazu globalnego, innych
  domen i obiektów usuniętych – i znajduje tylko wartości, które Twoje konto może odczytać; karty zapisanej przed chwilą
  na innym kontrolerze domeny może jeszcze nie być. Skan, który trafi do innego okna programu, jest zatrzymywany, a nie
  wyszukiwany, a gdy okno wyszukiwania jest otwarte, zatrzymywane jest też szybkie wpisywanie zakończone klawiszem Enter
  w innych oknach programu (automatyczne wpisanie hasła przez menedżer haseł) – rozdział 11.
- **Tylko tekstowe i cyfrowe atrybuty kart** – atrybutów *Liczba całkowita*, *Duża liczba całkowita* i *Ciąg oktetów*
  nie da się ani przypisywać, ani przeszukiwać; jeden atrybut karty dla wszystkich domen (rozdział 12).
- **Nie w tej wersji:** przypisywanie kart komputerom albo kontaktom, wybór osób w samym oknie, zdejmowanie zgubionej
  karty przez jej zeskanowanie (służą do tego *Przypisz nową kartę…* z rozdziału 11, właściwości albo *Usuń wartości*
  edytora zbiorczego), tryb kiosku przy biurku, wczytanie wyeksportowanej listy z powrotem.

**Nic nie zostało wypróbowane z prawdziwym czytnikiem.** Testy interfejsu na Windows symulują klawisze czytnika. Pilotaż
potwierdzi – scenariusze A12–A21 w [PILOTAZ.md, rozdział 3.1](PILOTAZ.md#31-codzienna-praca-fazy-13):

- wyjście TWN4 i tempo klawiszy w trybie klawiatury, także przez pulpit zdalny, oraz nazwy jego ustawień (rozdział 2);
- numery wydrukowane na prawdziwych kartach w porównaniu z tabelą z rozdziału 4;
- sprawdzenie czytnika i *Porównaj z zapisaną kartą* na prawdziwych kartach i prawdziwych zapisanych wartościach;
- `serialNumber` w Windows Server AD: kto może go odczytać, jego zestaw właściwości i to, czy porównanie równości
  uwzględnia wielkość liter (laboratorium Samba porównuje dokładnie; nic w programie od tego nie zależy);
- czas odczytu kart już przypisanych w dużej domenie;
- *Znajdź właściciela karty* z TWN4 w testowym AD właściciela: składnia i wartości `uLLegPracCSN` oraz to, że jego karty
  są znajdowane (A18);
- *Użyj tego formatu przy przypisywaniu kart* z karty zapisanej przez system kontroli dostępu i karta przypisana w ten
  sposób, znaleziona ponownie (A19);
- czas wyszukiwania w największej domenie, z indeksem atrybutu karty i bez niego (A20);
- praca przy biurku: skan zatrzymany przez ochronę przy otwartym arkuszu właściwości i automatyczne wpisanie hasła przez
  menedżer haseł przy otwartym oknie wyszukiwania (A21).

## 11. Wyszukiwanie właściciela karty

**Znajdź właściciela karty…** odpowiada na pytanie odwrotne do *Przypisz karty…*: czyja to karta? Zeskanuj kartę
czytnikiem (emulacja klawiatury, rozdział 2) albo wpisz wydrukowany na niej numer, a okno pokaże osobę, do której karta
jest przypisana. Okno tylko czyta – wystarczy konto z prawem odczytu, np. w recepcji albo w ochronie – i samo niczego nie
zapisuje: *Przypisz nową kartę…* prowadzi do przejścia z rozdziału 3 z jego podglądem, a *Użyj tego formatu przy
przypisywaniu kart* zmienia ustawienie (rozdział 12).

### Gdzie to jest

| Miejsce | Co daje |
|---|---|
| *Narzędzia → Znajdź właściciela karty…* (Ctrl+Shift+K), paleta `tools.cardOwner` (wpisz „kart”) | okno **Wyszukiwanie właściciela karty** okna połączenia |

- Polecenie jest dostępne, gdy okno jest połączone. Okno połączenia ma jedno okno wyszukiwania: polecenie wyciąga
  otwarte na wierzch. Należy ono do swojego okna połączenia i zostaje przed nim.
- Od góry: wiersz stanu (*Karty są wyszukiwane w atrybutach: serialNumber, uLLegPracCSN (domena contoso.test)*), pole
  **Numer karty** z przyciskiem **Szukaj**, notatka *Gotowy – zeskanuj kartę*, *Przeszukiwane atrybuty: …* i ⚙
  (*Ustawienia kart*, Alt+O); pod nimi odpowiedź, a na dole *Ostatnie wyszukiwania (tylko w tym oknie)* z *Wyczyść*.

### Skanowanie karty albo wpisanie numeru

- **Skan** – czytnik wpisuje numer i koniec wiersza – jest wyszukiwany od razu. **Wpisany numer** jest wyszukiwany po
  naciśnięciu Enter albo **Szukaj**; *Ostatnie wyszukiwania* oznaczają go *Wpisano ręcznie*. Tak jak w *Przypisz karty*
  (rozdział 7) to, co zostanie wpisane w dowolnym miejscu okna, trafia do pola, Enter albo Tab kończy wiersz
  gdziekolwiek jest fokus, a drugi koniec wiersza, który czytnik wysyła w ciągu 150 ms, jest pomijany, więc skan nie
  naciska żadnego przycisku; spacja naciśnięta przez Ciebie nadal działa. Czytnik, który nie wysyła końca wiersza,
  dostaje notatkę *Czytnik nie wysyła końca wiersza* z *Kończ wiersz po przerwie*.
- **Co jest numerem karty:** cyfry szesnastkowe w dowolnej wielkości liter, z separatorami spacja, `:`, `-` i `.` albo
  bez nich, najwyżej 10 bajtów. Przedrostek i przyrostek czytnika (rozdział 5) są usuwane, jeśli są – wpisany numer ich
  nie ma. Numer z samych cyfr jest szukany **zarówno** szesnastkowo, jak i dziesiętnie, bez względu na *Czytnik wysyła*:
  `77705923` jest szukany jako szesnastkowe `77 70 59 23` i jako liczba dziesiętna karty `04 A1 B2 C3`. Kolejność bajtów
  nie ma znaczenia – każdy numer jest szukany w obu kolejnościach – a zasada przejścia o 4, 7 albo 10 bajtach nie
  obowiązuje. Wiersz z innymi znakami dostaje *To nie jest numer karty – zawiera znaki inne niż cyfry, A–F i
  separatory*, dłuższy *To nie jest numer karty – jest dłuższy niż numer jakiejkolwiek karty (10 bajtów)*, oba z niskim
  dźwiękiem.
- **Wygrywa ostatni wiersz.** Nowy wiersz zatrzymuje trwające wyszukiwanie i czyści pokazaną odpowiedź. Ten sam wiersz
  ponownie, gdy jest wyszukiwany albo w ciągu 1,5 s po nim, jest pomijany po cichu – czytnik wysyła kartę ponownie,
  dopóki leży w jego polu, więc zabierz kartę. *Wyszukaj ponownie* zawsze wyszukuje od nowa.
- **Ustawienia z tej chwili.** Atrybuty, wejście czytnika i format zapisu są odczytywane przy każdej karcie, więc
  *Zastosuj* w innym oknie z kartami działa od następnej karty.

### Co jest przeszukiwane

- **Atrybuty:** atrybut karty z *Przypisz karty…* (rozdział 5, domyślnie `serialNumber`) i najwyżej dwa atrybuty z
  **Szukaj także w** (*Ustawienia* niżej). Wymieniają je wiersz stanu i *Przeszukiwane atrybuty*.
- **Obiekty:** użytkownicy, `inetOrgPerson` i kontakty domeny okna, przez kontroler domeny okna – nie komputery (ich
  `serialNumber` często zawiera numer seryjny sprzętu), nie inne domeny lasu (bez wykazu globalnego), nie obiekty
  usunięte. Pasować mogą tylko wartości, które Twoje konto może odczytać: kontroler domeny traktuje atrybut, którego nie
  możesz odczytać, jak pusty.
- **Jedno wyszukiwanie na kartę.** Kontroler domeny jest pytany raz o kartę w każdym typowym zapisie: szesnastkowo
  wielkimi i małymi literami, bez separatora i z `:`, spacją, `-` albo `.`, a także bez zer wiodących; dziesiętnie bez
  zer wiodących, w pełnej szerokości (10, 17 albo 25 cyfr) i – gdy ustawienia kart zapisują *Dziesiętnie* w *Stałej
  szerokości* – w tej szerokości; każdy w obu kolejnościach bajtów. Każdy atrybut jest pytany tylko o formy, które może
  przechowywać (o cyfry atrybut przyjmujący tylko cyfry, o nic dłuższego, niż przyjmuje atrybut). Wraca najwyżej 20 osób.
  To, co wraca, jest sprawdzane w pamięci odczytaniami ze sprawdzania duplikatów (rozdział 8), więc wyszukiwanie i
  *Przypisz karty* zgadzają się co do tego, co pasuje, a odpowiedź mówi, które odczytanie pasowało.
- **Szybkość.** Wyszukiwanie zwraca tylko właścicieli, ale przy atrybucie bez indeksu kontroler domeny i tak przechodzi
  przez wszystkie osoby domeny. W laboratorium Samba z około 20 000 osób i trzema atrybutami bez indeksu odpowiedź
  trwała około 0,7 s. W dużej domenie poproś administratora schematu o zaindeksowanie atrybutu karty (bit 0
  `searchFlags`, rozdział 12); Sternik AD nigdy nie zmienia schematu. Czas w Windows Server AD zmierzy pilotaż (A20).

### Odpowiedź

- **Jeden właściciel** (*Znaleziono właściciela*): karta wyniku ze zdjęciem (`thumbnailPhoto`, przy *Pokazuj zdjęcia*;
  inaczej obrazek rodzaju i stanu konta), nazwiskiem i stanem konta jako plakietkami – *Włączone* albo *Wyłączone*,
  *Zablokowane*, *Wygasłe* oraz *Konto wygasa* z datą, gdy wygasa w ciągu tylu dni, ile ustawiono w *Ustawienia → Listy
  i eksport → Wygasające w ciągu (dni)* (domyślnie 30); *Kontakt – bez konta* przy kontakcie, *Stan nieznany*, gdy stanu
  nie da się odczytać – a dalej nazwą logowania i UPN, działem · stanowiskiem · firmą · biurem, identyfikatorem
  pracownika, folderem w domenie (`contoso.test/Firma/Pracownicy/Kadry`), wierszem karty
  **`uLLegPracCSN = 3283263748 (dziesiętnie, odwrócona kolejność bajtów)`** – atrybut, wartość tak, jak jest zapisana, i
  odczytanie, które pasowało – oraz *Zapisano jako Dziesiętnie, Odwrócona, bez zer wiodących*, czyli ustawieniem zapisu,
  które zapisuje taką wartość.
- **Kilku właścicieli** (*Liczba znalezionych właścicieli: 2*): karta wyniku dla każdego, w kolejności nazwisk, pod
  uwagą *Ta karta jest przypisana do kilku osób (liczba: 2) – karta powinna mieć jednego właściciela. Sprawdź, kto ją ma*.
  Program niczego sam nie poprawia: zdejmij kartę niewłaściwej osobie w jej właściwościach albo poleceniem edytora
  zbiorczego *Usuń wartości*.
- **20 osób**, najwięcej, ile zwraca wyszukiwanie: *Tę wartość ma co najmniej 20 osób – sprawdź, czy atrybut uLLegPracCSN
  zawiera numery kart*.
- ***Pasuje tylko, jeśli numer jest odczytany dziesiętnie – sprawdź ustawienia czytnika*** pod wynikiem: karta została
  znaleziona tylko przez drugie odczytanie zeskanowanego numeru z samych cyfr (czytnik jest ustawiony na zapis
  szesnastkowy). Nie ufaj takiej odpowiedzi, dopóki ustawienia czytnika nie są właściwe (rozdziały 2 i 5).
- **Brak właściciela** (*Brak właściciela*): *Nikt w domenie contoso.test nie ma tej karty w atrybutach: serialNumber,
  uLLegPracCSN* z **Przeszukaj wszystkie zapisane wartości** i rozwijaną sekcją *Co zostało sprawdzone* – numery (*77 70
  59 23 odczytany szesnastkowo, 04 A1 B2 C3 odczytany dziesiętnie*), atrybuty i liczba form zapisu. *Przeszukaj
  wszystkie zapisane wartości* raz odczytuje wszystkie wartości przeszukiwanych atrybutów, tak jak sprawdzanie duplikatów
  w przejściu (*Odczytywanie zapisanych kart (uLLegPracCSN) – odczytano 3 200*, z *Zatrzymaj*), szuka karty w każdym
  formacie, który czyta program – np. w szerokości, której szybkie wyszukiwanie nie sprawdza – i od razu odrzuca to, co
  odczytało. Karta znaleziona w ten sposób ma uwagę *Karta została znaleziona w formacie, którego szybkie wyszukiwanie
  nie sprawdza – zapisano ją jako …*.
- **Atrybut, którego nie da się przeszukać,** jest nazwany i nigdy nie zostaje zastąpiony innym: *Atrybutu uLLegPracCSN
  nie ma w schemacie domeny contoso.test – wybierz atrybut karty w ustawieniach* (jedno ustawienie dla wszystkich domen,
  rozdział 12) albo *W atrybucie uLLegPracCSN nie można wyszukiwać numerów kart – wybierz inny atrybut w ustawieniach*
  (atrybut ani tekstowy, ani cyfrowy, rozdział 12). Pozostałe atrybuty są przeszukiwane.
- **Niepowodzenie:** *Nie udało się wyszukać karty*, przyczyna i *Ponów*, które wyszukuje ten wiersz jeszcze raz.
- **Dźwięki** (rozdział 7; błysk także przy wyłączonych dźwiękach): krótki wysoki dźwięk tylko przy jednym właścicielu,
  którego konta można teraz używać, znalezionym po numerze takim, jaki wysyła czytnik, albo po wpisanym numerze; dwa
  dźwięki przy kilku właścicielach, koncie wyłączonym, zablokowanym albo wygasłym, koncie o nieznanym stanie, kontakcie,
  karcie znalezionej tylko przez drugie odczytanie albo wartości, którą dopasował kontroler domeny, ale której nie
  potwierdza żadne odczytanie (*dokładnie* w wierszu karty); niski dźwięk przy braku właściciela, wierszu, który nie
  jest numerem karty, i niepowodzeniu. Czytnik ekranu odczytuje podsumowanie w jednym zdaniu – *Łucja Żółkiewska –
  Włączone, Zablokowane*.

### Co można zrobić z wynikiem

Przyciski karty wyniku działają na tę kartę; Alt+Enter działa na zaznaczoną kartę – pierwszą po każdym wyszukiwaniu;
strzałki w górę i w dół przesuwają zaznaczenie, także z pola skanowania.

- **Otwórz właściwości** (Alt+Enter) – arkusz właściwości osoby.
- **Pokaż w drzewie** – okno główne połączenia wychodzi na wierzch i zaznacza osobę; okno wyszukiwania zostaje przed
  nim.
- **Kopiuj** ▾ – *Nazwa*, *Nazwa logowania (sAMAccountName)*, *Nazwa wyróżniająca (DN)*, *Kopiuj wartość karty* (wartość
  tak, jak jest zapisana).
- **Przypisz nową kartę…** – przy zgubionej karcie: *Przypisz karty* dla tej osoby z włączonym dla tego okna *Także
  osoby, które mają już kartę*; karta zeskanowana tam zastępuje starą (rozdział 3, *Osoby, które mają już kartę*) przez
  podgląd. Podpowiedź przycisku mówi, dlaczego jest niedostępny: *Karty przypisuje się tylko kontom użytkowników* przy
  kontakcie i *Karta została znaleziona w atrybucie uLLegPracCSN; przypisywanie kart zapisuje atrybut serialNumber –
  stara karta zostałaby w uLLegPracCSN* przy karcie znalezionej w atrybucie, którego *Przypisz karty* nie zapisuje – nowa
  karta w `serialNumber` zostawiłaby zgubioną ważną.
- **Użyj tego formatu przy przypisywaniu kart** – rozdział 12.
- **Wyszukaj ponownie** – ten sam wiersz, wyszukany od nowa.

*Otwórz właściwości*, *Pokaż w drzewie*, *Przypisz nową kartę…* i *Przeszukaj wszystkie zapisane wartości* potrzebują
połączenia, w którym znaleziono odpowiedź. Gdy połączenie się od tego czasu zmieniło, wynik zostaje czytelny, a
*Wyszukaj ponownie* czyta od nowa.

### Ostatnie wyszukiwania

Najnowsze na górze, najwyżej 20: godzina, numer tak, jak został odczytany (bez przedrostka i przyrostka czytnika),
*Wpisano ręcznie*, gdy był wpisany, i wynik – nazwisko, *Właściciele: 2*, *Brak właściciela*, *To nie numer karty* albo
*Niepowodzenie*. Dwukrotne kliknięcie albo Enter na wierszu wyszukuje go ponownie – od nowa, nigdy nie podaje
zapamiętanej odpowiedzi. *Wyczyść* opróżnia listę. Lista istnieje tylko w pamięci okna: nigdy nie jest zapisywana,
rejestrowana w dzienniku ani eksportowana i znika po zamknięciu okna.

### Ustawienia

⚙ (Alt+O) otwiera nad oknem panel **Ustawienia kart** z *Przypisz karty* (rozdział 5) – oba okna mają jeden wspólny
zestaw ustawień kart, który pokazuje też *Narzędzia → Ustawienia → Karty* (rozdział 5). Gdy panel jest otwarty, okno nie
przyjmuje kart (*Wstrzymano – zamknij ustawienia, aby skanować*). Jego sekcja **Wyszukiwanie właściciela karty** –
*Atrybut karty powyżej jest przeszukiwany zawsze; można dodać jeszcze dwa*:

- **Szukaj także w** – dwie listy, każda z *Brak* albo atrybutem. Zawierają to, co lista atrybutu karty (rozdział 5), a
  także atrybuty, które mają tylko `inetOrgPerson` albo kontakty, i atrybuty tylko do odczytu – wyszukiwanie nigdy ich
  nie zapisuje – ale nie atrybuty tajne ani poufne (rozdział 12).
- **Pokazuj zdjęcia** (domyślnie włączone) – zdjęcia pierwszych pięciu właścicieli, odczytywane po wyszukiwaniu. Przy
  wyłączonym żadne zdjęcie nie jest odczytywane.

**Zastosuj** zapisuje **wszystkie pola panelu**, tak jak w przejściu: format, który inne okno z kartami potwierdziło
sprawdzeniem czytnika, gdy panel był otwarty, zostaje zastąpiony formatem z panelu, a zmieniony format sprawia, że
następne przejście zaczyna się od sprawdzenia czytnika. **Anuluj** (albo Esc) odrzuca wersję roboczą. Bez połączenia ⚙
jest niedostępne.

### Przy biurku

- **Wystarczy konto tylko do odczytu** – nic w wyszukiwaniu nie wymaga prawa zapisu. Nie ma trybu kiosku: okno należy do
  okna połączenia pełnego programu.
- **Gdy okno jest otwarte, działa ochrona.** *Znajdź właściciela karty* to okno z kartami tak jak *Przypisz karty*
  (rozdział 7): **gdy to okno jest otwarte, bardzo szybkie wpisywanie zakończone klawiszem Enter w innych oknach programu
  jest zatrzymywane** – mówi to podpowiedź notatki *Gotowy – zeskanuj kartę*. Skan do arkusza właściwości otwartego z
  wyniku nie naciska jego *OK* (arkusz właściwości zapisuje bez podglądu); okno wyszukiwania wychodzi na wierzch z
  dźwiękiem uwagi i *Karta została odczytana do okna „…” i nie została użyta* – ta karta **nie** jest wyszukiwana:
  zeskanuj ją ponownie. Ochrona zatrzymuje też automatyczne wpisanie hasła przez menedżer haseł w oknie połączenia albo w
  *Resetuj hasło…* (co najmniej 6 znaków w tempie czytnika, potem Enter): Enter nie dociera, a pole hasła nie zostaje
  przywrócone (*Sprawdź tamto okno – pole hasła nigdy nie jest odczytywane, więc nie zostało przywrócone*) – wpisz hasło
  sam albo najpierw zamknij okno wyszukiwania. Wpisywanie ręczne działa jak zwykle. Gdy otwarte są oba okna, *Przypisz
  karty* i *Znajdź właściciela karty*, każde przyjmuje swoje skany, a skan do trzeciego okna jest zatrzymywany i
  zgłaszany w tym, którego użyto ostatnio.
- **Wstrzymano.** *Wstrzymano – to okno nie ma klawiatury*: kliknij okno. *Wstrzymano – sesja tego okna została
  zakończona*: okno połączenia zostało rozłączone; wyniki zostają czytelne, a żadna karta nie jest wyszukiwana, dopóki
  nie zostanie połączone ponownie.
- **Atrybut karty należący do innego systemu.** Gdy atrybutem karty w *Przypisz karty* jest atrybut, który zapisuje
  system kontroli dostępu – np. `uLLegPracCSN` wybrany jako atrybut karty – *Przypisz nową kartę…* działa z okna
  wyszukiwania, ale ten system może nadpisać albo cofnąć zastąpienie, a zgubiona karta może znów stać się ważna. Po
  zastąpieniu karty sprawdź ją w systemie kontroli dostępu. Żeby tylko wyszukiwać tam karty, zostaw taki atrybut w
  *Szukaj także w*.
- **Replikacja.** Karty przypisanej przed chwilą na innym kontrolerze domeny może jeszcze nie być.
- **Duża domena.** Poproś o zaindeksowanie atrybutu karty (*Co jest przeszukiwane*, *Szybkość*).

## 12. Atrybuty kart i ich formaty

### Atrybut karty i atrybuty przeszukiwane dodatkowo

- **Atrybut karty** (*Atrybut* w ustawieniach kart, rozdział 5) to jedyny atrybut, który zapisuje *Przypisz karty* –
  domyślnie `serialNumber` albo dowolny atrybut z listy, także własny, np. `uLLegPracCSN`. *Znajdź właściciela karty*
  przeszukuje go zawsze.
- **Szukaj także w** – najwyżej dwa kolejne atrybuty, które przeszukuje *Znajdź właściciela karty*. Program nigdy ich
  nie zapisuje, więc atrybut systemu kontroli dostępu można przeszukiwać bez zapisywania go przez Sternika AD; przy
  karcie znalezionej w takim atrybucie *Przypisz nową kartę…* jest niedostępne (rozdział 11).
- **Jedno ustawienie dla wszystkich domen.** Ustawienia kart należą do Twojego konta na tym komputerze, a nie do domeny.
  Gdy inna domena przechowuje karty w innym atrybucie, zmień ustawienie przy przejściu do niej. Zapamiętany atrybut,
  którego domena nie ma, jest nazwany, a nigdy po cichu zastąpiony: przejście mówi *Nie można tu użyć atrybutu
  uLLegPracCSN: nie ma go w schemacie domeny contoso.test. Zamiast niego używany jest atrybut serialNumber – wybierz inny
  atrybut w ustawieniach*, wyszukiwanie *Atrybutu uLLegPracCSN nie ma w schemacie domeny contoso.test – wybierz atrybut
  karty w ustawieniach*, a ustawienie zachowuje tę nazwę, dopóki nie wybierzesz innego atrybutu.

### Które atrybuty mogą przechowywać numery kart

To, co atrybut może przechowywać, zależy od jego składni. Pokazuje ją kolumna *Składnia* na karcie *Edytor atrybutów*
we właściwościach osoby w programie Sternik AD (w interfejsie angielskim *Syntax*, z nazwami w nawiasach poniżej); dla
dowolnego atrybutu podaje ją (`attributeSyntax`) polecenie PowerShell niżej:

| Składnia | `attributeSyntax` | W tej wersji |
|---|---|---|
| Ciąg Unicode (Unicode String) | 2.5.5.12 | *tekst* – każdy format zapisu |
| Ciąg bez uwzględniania wielkości liter, Ciąg z uwzględnieniem wielkości liter (Case Insensitive String, Case Sensitive String) | 2.5.5.4, 2.5.5.3 | *tekst* |
| Ciąg drukowalny, Ciąg IA5 (Printable String, IA5-String) | 2.5.5.5 | *tekst* |
| Ciąg numeryczny (Numerical String) | 2.5.5.6 | *cyfry* – tylko zapis dziesiętny |
| Liczba całkowita, Duża liczba całkowita/interwał (Integer, Large Integer/Interval) | 2.5.5.9, 2.5.5.16 | nie ma na listach, nie jest przeszukiwany |
| Ciąg oktetów – dane binarne (Octet String) | 2.5.5.10 | nie ma na listach, nie jest przeszukiwany |

Pozycja listy podaje rodzaj (*tekst*, *cyfry*). Atrybutu o innej składni nie ma na żadnej liście; jako zapamiętany
atrybut karty przejście mówi o nim *nie można w nim zapisać numeru karty* albo *przechowuje dane binarne*, a
wyszukiwanie *W atrybucie … nie można wyszukiwać numerów kart – wybierz inny atrybut w ustawieniach*. Atrybuty kart
liczbowe i binarne przyjdą w późniejszej wersji, gdy będzie wiadomo, którego z nich używa domena właściciela. Nie są
też oferowane atrybuty tajne i poufne (`searchFlags` 128). Atrybut, który pokazuje *Edytor atrybutów*, a którego nie ma
na listach, jest więc poufny, ma składnię, której ta wersja nie przyjmuje, jest tylko do odczytu (dotyczy to tylko
atrybutu karty), należy do atrybutów, których według rozdziału 5 lista nie oferuje, albo wnosi go tylko klasa pomocnicza
części kont (przy atrybucie karty także: mają go tylko `inetOrgPerson` albo kontakty), a jego nazwa nie zawiera słowa
wskazującego na kartę (rozdział 5) i ustawienia go nie pamiętają.

Wszystko o atrybucie w jednym poleceniu PowerShell (moduł `ActiveDirectory`):

```powershell
Get-ADObject -SearchBase (Get-ADRootDSE).schemaNamingContext -LDAPFilter '(lDAPDisplayName=uLLegPracCSN)' `
    -Properties attributeSyntax, oMSyntax, isSingleValued, rangeLower, rangeUpper, searchFlags
```

`isSingleValued` mówi, czy atrybut ma jedną wartość; `rangeUpper` to najdłuższa wartość (tekstu); `searchFlags` z
bitem 0 (1) oznacza atrybut indeksowany, ze 128 – poufny. Zanim wybierzesz atrybut karty, porównaj zapisaną wartość z
tym, co dla tej samej karty wysyła czytnik do Notatnika: to samo, to samo w odwróconej kolejności, zapis dziesiętny czy
coś innego.

### Format zapisanych wartości

To, jak karta jest zapisywana, określa wyjście ustawień kart (rozdział 5); to, jak zapisana wartość jest znajdowana, od
niego nie zależy – sprawdzanie duplikatów (rozdział 8) i wyszukiwanie znajdują kartę w każdym typowym formacie. Żeby
zapisywać karty dokładnie tak jak system kontroli dostępu, poznaj jego format z karty, którą zapisał:

1. **Porównaj z zapisaną kartą** w sprawdzeniu czytnika w *Przypisz karty* (rozdział 4), dla osoby z przejścia, której
   wiersz ma stan *Ma kartę*.
2. **Użyj tego formatu przy przypisywaniu kart** w *Znajdź właściciela karty*: zeskanuj kartę osoby, której kartę zapisał
   system kontroli dostępu. Wynik mówi, jak jest zapisana (*Zapisano jako Dziesiętnie, Odwrócona, bez zer wiodących*).
   Przycisk jest dostępny, gdy karta została znaleziona w atrybucie karty z *Przypisz karty*, jej numer przyszedł tak,
   jak wysyła go czytnik (albo został wpisany), a ustawienia zapisałyby tę kartę inaczej. Zapisuje wyjście: zapis,
   kolejność bajtów, separator i zera wiodące, razem z polem *Szerokość* przy *Stałej szerokości*.

Co jeszcze zapisuje, zależy od tego, jak przyszedł numer:

- **Zeskanowany:** odczyt potwierdza też ustawienia czytnika, więc następne przejście zaczyna się bez sprawdzenia
  czytnika.
- **Wpisany:** *Ten numer został wpisany ręcznie – następne przypisywanie kart zacznie się od skanu kontrolnego, który
  potwierdzi czytnik.* Wydrukowany numer nic nie mówi o tym, co wysyła czytnik. Przykład: wpisujesz `3283263748`,
  wydrukowany na karcie – to odwrócona liczba dziesiętna karty `04 A1 B2 C3`; czytnik ustawiony na zapis szesnastkowy
  wysyła `04A1B2C3`, a dopiero sprawdzenie czytnika mówi przejściu, które z nich dostaje.
- **Ustawienia czytnika zmieniły się w międzyczasie** w innym oknie: *Ustawienia czytnika zmieniły się po tym
  wyszukiwaniu – następne przypisywanie kart zacznie się od skanu kontrolnego, który potwierdzi czytnik*.

Przycisku nie ma przy karcie znalezionej w atrybucie z *Szukaj także w* (jej format nic nie mówi o atrybucie karty),
przy karcie znalezionej tylko przez drugie odczytanie (*Pasuje tylko, jeśli numer jest odczytany …*, rozdział 11) ani
wtedy, gdy ustawienia już zapisują tę wartość – `3283263748` wygląda tak samo bez zer wiodących i w pełnej szerokości,
więc ustawienia z pełną szerokością zostają bez zmian.
