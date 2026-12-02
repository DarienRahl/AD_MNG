[English](en/CARDS.md) · **Polski**

# Przypisywanie kart RFID w AD Managerze

AD Manager przypisuje karty zbliżeniowe – **MIFARE Classic 1K** – kontom użytkowników: zaznaczasz osoby na liście
obiektów, otwierasz **Przypisz karty…** i skanujesz kartę po karcie czytnikiem, który działa jak klawiatura (**Elatec
TWN4 MultiTech** w trybie emulacji klawiatury). Każdy skan wpisuje numer seryjny karty – jej **UID** – do atrybutu, który
wybierzesz, domyślnie `serialNumber`. W trakcie skanowania nic nie jest zapisywane: karty zapisują się razem, przez ten
sam plan zmian co każda edycja zbiorcza – podgląd „przed → po”, walidację, raport i cofnięcie.

Projekt dla programistów (po angielsku): [dev/phase3-card-assignment.md](dev/phase3-card-assignment.md).

> **Stan:** zbudowane i sprawdzone testami automatycznymi – na fałszywym katalogu, w laboratorium Samba i w testach
> interfejsu na Windows, które symulują klawisze czytnika. Nikt jeszcze nie użył tego z prawdziwym czytnikiem, prawdziwymi
> kartami ani w domenie Windows Server; potwierdzi to pilotaż (rozdział 10).

---

## 1. Gdzie to jest w programie

| Miejsce | Co daje |
|---|---|
| Menu *Akcja* i menu kontekstowe listy obiektów → *Przypisz karty…*, paleta `object.assignCards` | okno **Przypisywanie kart – 12 osób** dla zaznaczonych kont użytkowników (także `inetOrgPerson`) |

- Wystarczy jeden zaznaczony użytkownik – pojedyncza karta przechodzi przez to samo okno. Inne zaznaczone obiekty (grupy,
  komputery, kontakty) są pomijane, a okno mówi, ile ich było: *3 zaznaczone obiekty nie są użytkownikami*. Bez
  zaznaczonego użytkownika polecenie jest niedostępne: *Zaznacz co najmniej jedno konto użytkownika*.
- Osoby idą **w kolejności, w jakiej pokazuje je lista**. Zanim otworzysz okno, posortuj listę (według nazwiska,
  działu…) tak, żeby zgadzała się z kolejnością kart w stosie.
- Okno należy do swojego okna połączenia: czyta i zapisuje przez jego kontroler domeny i jego poświadczenia.
- To edytor zbiorczy z własnym pierwszym krokiem, **Skanowanie kart**, po którym są zwykłe kroki *Podgląd*, *Wykonanie* i
  *Wyniki*.

## 2. Czytnik

AD Manager czyta czytnik jak klawiaturę: TWN4 „wpisuje” numer karty i koniec wiersza do okna, które ma klawiaturę. Nie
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

Program zapamiętuje wyłącznie wybory – atrybut, *Także osoby, które mają już kartę*, wejście, wyjście, format wpisywanych
numerów, *Dźwięki*, odstęp skanu i potwierdzone wybory – nigdy numeru karty, skanu, nazwiska ani zdjęcia. Każde okno z
kartami pracuje na ustawieniach, z którymi zostało otwarte, i zmienia je tylko własnym *Zastosuj*, sprawdzeniem czytnika
i propozycjami; *Zastosuj* w drugim oknie z kartami nie zmienia kart pierwszego.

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
- **Inne okna programu – ochrona.** Dopóki okno z kartami jest otwarte, odczyt w dowolnym innym oknie AD Managera – w oknie
  głównym i jego liście, w innym oknie połączenia, w arkuszu właściwości, w oknie dialogowym – jest zatrzymywany: gdy
  Enter albo Tab przychodzi po ciągu co najmniej 6 znaków w tempie czytnika, Enter albo Tab nie dociera, więc *OK*
  arkusza właściwości nie zostaje naciśnięte, a lista niczego nie otwiera. Pole tekstowe dostaje z powrotem swój tekst, a
  lista rozwijana swój wybór; pole hasła nigdy nie jest odczytywane, a zaznaczenie listy nie jest przywracane – notatka to
  mówi. Okno z kartami wychodzi na wierzch z dźwiękiem uwagi i notatką *Karta została odczytana do okna „<tytuł okna>” i
  nie została użyta. Pole zostało przywrócone* (albo *Sprawdź tamto okno*). Zostaje za otwartym oknem modalnym.
- **Innych programów nie da się ochronić.** Odczyt, gdy klawiaturę ma inny program – Notatnik, przeglądarka, komunikator
  – trafia do tego programu, a AD Manager nie może go zobaczyć ani zatrzymać. Znak: **czytnik piszczy przy każdym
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
- **Nic na dysku.** Numery kart, osoby, ich zdjęcia i karty już przypisane istnieją tylko w pamięci okna i znikają z nim;
  ustawienia przechowują wyłącznie wybory (rozdział 5). Jedynym wyjątkiem jest lista, którą sam wyeksportujesz – zawiera
  numery kart, więc chroń ją jak dane systemu kontroli dostępu.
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
- **Nie w tej wersji:** karty dla komputerów albo kontaktów, wybór osób w samym oknie, zdejmowanie zgubionej karty przez
  jej zeskanowanie (służy do tego *Usuń wartości* edytora zbiorczego), znajdowanie właściciela karty przez jej
  zeskanowanie, wczytanie wyeksportowanej listy z powrotem.

**Nic nie zostało wypróbowane z prawdziwym czytnikiem.** Testy interfejsu na Windows symulują klawisze czytnika. Pilotaż
potwierdzi – scenariusze A12–A17 w [PILOTAZ.md, rozdział 3.1](PILOTAZ.md#31-codzienna-praca-fazy-13):

- wyjście TWN4 i tempo klawiszy w trybie klawiatury, także przez pulpit zdalny, oraz nazwy jego ustawień (rozdział 2);
- numery wydrukowane na prawdziwych kartach w porównaniu z tabelą z rozdziału 4;
- sprawdzenie czytnika i *Porównaj z zapisaną kartą* na prawdziwych kartach i prawdziwych zapisanych wartościach;
- `serialNumber` w Windows Server AD: kto może go odczytać, jego zestaw właściwości i to, czy porównanie równości
  uwzględnia wielkość liter (laboratorium Samba porównuje dokładnie; nic w programie od tego nie zależy);
- czas odczytu kart już przypisanych w dużej domenie.
