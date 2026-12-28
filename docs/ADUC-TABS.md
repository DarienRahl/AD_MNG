# Rzadsze karty właściwości: Telefonowanie, UNIX i replikacja haseł

Trzy karty, które mają *Użytkownicy i komputery usługi Active Directory* (ADUC), a których wcześniej brakowało w
programie Sternik AD. Wartości są czytane na żywo z kontrolera domeny okna, trzymane w pamięci tylko wtedy, gdy są
pokazane, i nigdy nie trafiają na dysk. Zmiany idą przez plan zmian, jak na pozostałych kartach: z walidacją, wpisem w
dzienniku sesji i w historii poleceń PowerShell. Projekt: [p6-aduc-tabs.md](dev/p6-aduc-tabs.md).

## 1. Gdzie i kiedy są te karty

Karty są w oknie właściwości obiektu (dwuklik, *Właściwości*, Alt+Enter albo paleta poleceń). Nie ma nowego polecenia
ani okna.

| Karta | Obiekty | Kiedy się pojawia |
|---|---|---|
| *Telefonowanie* | użytkownik, inetOrgPerson, komputer | schemat definiuje `msNPAllowDialin` |
| *Atrybuty systemu UNIX* | użytkownik, inetOrgPerson (wszystkie pola); grupa (tylko GID) | schemat definiuje `uidNumber` i `gidNumber` |
| *Zasady replikacji haseł* | komputer będący kontrolerem domeny tylko do odczytu (RODC) | schemat definiuje `msDS-RevealOnDemandGroup` |

Bez odczytanego schematu kart nie ma – atrybuty nadal widać w *Edytorze atrybutów*.

## 2. Telefonowanie

- ***Uprawnienie dostępu sieciowego*** (`msNPAllowDialin`): zezwalaj na dostęp, odmawiaj albo kontroluj za pomocą
  zasad sieciowych serwera NPS (wtedy atrybut jest usuwany).
- ***Opcje wywołania zwrotnego*** (`msRADIUSServiceType`, `msRADIUSCallbackNumber`): bez wywołania zwrotnego,
  ustawiane przez dzwoniącego albo zawsze pod numer. Przy ostatniej opcji numer jest wymagany.
- ***Statyczny adres IP*** (`msRADIUSFramedIPAddress`): adres IPv4 w postaci czterech liczb; skrócone zapisy są
  odrzucane.
- ***Trasy statyczne*** (`msRADIUSFramedRoute`): lista tras. Nową dodaje się z czterech pól: miejsce docelowe, długość
  prefiksu (0–32), brama (puste pole to 0.0.0.0) i metryka (puste pole to 1). *Usuń* (Delete) usuwa zaznaczoną.
  Wpis w nieznanej postaci jest pokazany jako tekst: można go usunąć, ale nie edytować.

Zapisywane są tylko te części, które zmieniono.

## 3. Atrybuty systemu UNIX

- ***Identyfikator użytkownika (UID)*** (`uidNumber`) i ***Identyfikator grupy podstawowej (GID)*** (`gidNumber`):
  liczby od 0 do 2147483647; puste pole czyści atrybut. Obok GID widać nazwę grupy, która go ma. *Wybierz grupę…*
  wpisuje GID wskazanej grupy; grupa bez GID jest odrzucana z komunikatem.
- ***Katalog domowy systemu UNIX*** i ***Powłoka logowania*** (`unixHomeDirectory`, `loginShell`): tekst w znakach
  ASCII.
- ***Grupy z identyfikatorem GID***: lista tylko do odczytu – bezpośrednie grupy konta, które mają GID, razem z grupą
  podstawową (oznaczoną). Dwuklik, Enter albo *Właściwości* otwiera grupę.

Grupa ma na tej karcie tylko swój GID.

Po *Zastosuj* program ostrzega, gdy `uidNumber` albo `gidNumber` grupy ma już inny obiekt w domenie (albo ta sama
liczba jest zapisywana na kilku obiektach naraz). To ostrzeżenie nie blokuje zapisu. `gidNumber` użytkownika może się
powtarzać. To samo sprawdzenie działa w edycji zbiorczej i przy imporcie CSV.

## 4. Zasady replikacji haseł

Karta kontrolera domeny tylko do odczytu ma dwie części.

***Zasady.*** Lista *Hasła mogą być przechowywane* (`msDS-RevealOnDemandGroup`) i lista *Hasła nigdy nie są
przechowywane* (`msDS-NeverRevealGroup`). Lista odmów ma pierwszeństwo, a członkowie grup zagnieżdżonych nie są tu
rozwijani. *Dodaj* wybiera użytkowników, grupy lub komputery, *Usuń* (Delete) usuwa, *Właściwości* (Enter, dwuklik)
otwiera wpis. Zmiany czekają z oznaczeniem do *OK* albo *Zastosuj* i są zapisywane jako dodania i usunięcia – nigdy
przez zastąpienie całej listy, więc zmiany zrobione w tym czasie przez inną osobę zostają.

Program pyta o potwierdzenie, gdy do listy dozwolonych ma trafić konto lub grupa uprzywilejowana albo bardzo szeroka
(np. *Domain Users*), a także gdy z listy odmów ma zniknąć domyślny wpis (np. *Administrators*). Rezygnacja nie
dodaje niczego z tego wyboru. Po *Zastosuj* to samo pojawia się jako ostrzeżenie planu zmian.

***Konta, których hasła są na tym kontrolerze.*** Lista tylko do odczytu (`msDS-RevealedList`), czytana dopiero po
otwarciu tej części; *Odśwież* czyta ją ponownie, a w trakcie odczytu ten sam przycisk go przerywa. *Kopiuj nazwę*
(Ctrl+C) kopiuje nazwy zaznaczonych kont.

## 5. Uprawnienia i zmiany

Pola bez prawa zapisu są tylko do odczytu, z kłódką i powodem, jak na innych kartach. Wszystkie zapisy przechodzą przez
plan zmian: walidacja, dziennik sesji i historia poleceń PowerShell. Jak inne zmiany z karty właściwości, nie da się ich
jeszcze cofnąć jednym poleceniem – dziennik sesji pokazuje wartości przed i po.

Zapis robią tylko *OK* i *Zastosuj*. Nic nie jest zapisywane przy samym oglądaniu kart.

## 6. Czego te karty nie robią

- Kart usług pulpitu zdalnego (*Środowisko*, *Sesje*, *Zdalne sterowanie*) i COM+ nie ma.
- *Telefonowanie* nie obsługuje identyfikatora dzwoniącego, atrybutów IPv6 ani zapamiętanych wartości `msRASSaved*`.
- *UNIX* nie obsługuje domeny NIS, członków grupy UNIX (`memberUid`), komputerów ani automatycznego wyboru wolnego
  numeru.
- *Zasady replikacji haseł* nie mają okna *Zaawansowane* (konta tylko uwierzytelniane, wynikowe zasady dla konta,
  wstępne wypełnianie haseł) ani eksportu do CSV. Atrybut `msDS-RevealedUsers` nie jest czytany.

## 7. Ograniczenia i pilotaż

Kart nie widziano jeszcze na domenie Windows Server. Testy działają na fałszywym katalogu, a testy interfejsu wymagają
Windows. Do potwierdzenia na prawdziwej domenie, z serwerem NPS i kontrolerem RODC:

- czy ADUC pokazuje to, co zapisał program Sternik AD, i odwrotnie (adres statyczny, trasy, tryb wywołania zwrotnego),
  i czy NPS to respektuje;
- czy klasy pomocnicze `posixAccount` i `posixGroup` pozwalają zapisać atrybuty UNIX i czy SSSD albo winbind czytają je
  zgodnie z oczekiwaniem;
- postać i zakresy `msDS-RevealedList` i kto może ją czytać oraz które delegowane konta mogą zapisywać każdą kartę.
