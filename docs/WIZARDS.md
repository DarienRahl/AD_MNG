[English](en/WIZARDS.md) · **Polski**

# Operacje z przewodnikiem w programie Sternik AD (faza 3)

Operacje z przewodnikiem: **zmiana nazwiska** jednego użytkownika, **zmiana sufiksu UPN** wielu kont, **kopiowanie
członkostw** z jednego konta na inne oraz **nieaktywne konta i komputery** (wyłącz, opisz, przenieś, a później usuń).
Każda działa w dwóch krokach – dane i wybór, potem plan zmian z podglądem – i przed *Wykonaj* niczego nie zapisuje.
Projekt techniczny: [docs/dev/p3-wizards.md](dev/p3-wizards.md) (rozdziały 1–3),
[docs/dev/p3-inactive-wizard.md](dev/p3-inactive-wizard.md) (rozdział 5) i
[docs/dev/p3-inactive-delete.md](dev/p3-inactive-delete.md) (rozdział 5.7).

## 1. Zmiana nazwiska

### 1.1 Jak otworzyć okno

Zaznaczcie **jedno** konto użytkownika (`user` albo `inetOrgPerson`) i wybierzcie:

- menu kontekstowe listy obiektów: **Zmień nazwisko…**;
- *Akcja → Zmień nazwisko…*;
- paletę poleceń (Ctrl+K): **Zmień nazwisko…** (polecenie `object.changeSurname`).

Polecenie jest niedostępne przy kilku zaznaczonych obiektach i przy komputerach, kontaktach, grupach i kontach usług.

### 1.2 Nowe imię i nazwisko

Po lewej stronie okna:

- **Nowe nazwisko** i **Nowe imię** – puste pole pozostawia obecne.
- **Sposób proponowania wartości**:
  - *Zachowaj format konta* (domyślnie) – stare imię i nazwisko są zastępowane w obecnych wartościach: `Kowalska Anna`
    staje się `Nowak Anna`, `a.kowalska` – `a.nowak`. W nazwach logowania i adresach polskie znaki są zamieniane na
    łacińskie. Wartość, w której nie ma starego imienia ani nazwiska, zostaje, jaka jest.
  - *Reguły nazw* – wartości z profilu nazewnictwa kontenera konta, inaczej ostatnio użytego, inaczej *Standardowy*
    ([rozdział 5.1 instrukcji zakładania kont](ZAKLADANIE-KONT.md#51-profil-nazewnictwa)); okno podaje jego nazwę. Reguły
    z licznikiem albo z kolumną arkusza nie są używane; pole bez użytecznej reguły proponowane jest jak w pierwszym
    trybie.
- **Zachowaj stary adres jako alias** (zaznaczone) – dotychczasowy adres główny zostaje jako `smtp:`. Pole jest
  widoczne, gdy konto ma adres e-mail.

Pod nimi okno mówi, jak daleko sprawdzana będzie unikalność nowych nazw logowania i adresów: w całym lesie (przy kilku
domenach przez wykaz globalny kontrolera domeny okna) albo tylko w tej domenie.

### 1.3 Wartości konta

Po prawej stronie jest po jednym wierszu dla: nazwiska, imienia, nazwy wyświetlanej, nazwy pospolitej (nazwa obiektu w
katalogu – konto jest przemianowywane), nazwy logowania użytkownika (UPN – sufiks zostaje), adresu e-mail (atrybut `mail`
i adres główny – domena zostaje) i nazwy logowania sprzed systemu Windows 2000.

W każdym wierszu: pole **Zapisz**, obecna wartość, **Nowa wartość** (zaproponowana, można ją zmienić) i uwaga. Wartość
wpisana ręcznie zostaje, gdy zmieni się nazwisko; wyczyszczone pole przy następnej zmianie znów dostaje propozycję. Pola
*Zapisz* nie można zaznaczyć, gdy wartość niczego by nie zmieniała.

**Nazwa logowania sprzed systemu Windows 2000 jest domyślnie odznaczona** – po zaznaczeniu okno ostrzega: użytkownik
loguje się nową nazwą, a to, co używa starej (foldery, skrypty, aplikacje, buforowane logowanie), przestaje działać jak
dotąd.

Nazwa logowania (UPN) musi mieć postać `nazwa@sufiks`; bez sufiksu *Dalej* to powie.

### 1.4 Podgląd, wykonanie, cofnięcie

*Dalej* czyta konto jeszcze raz. Jeśli zmieniło się od otwarcia okna, propozycje są odnawiane i trzeba je sprawdzić, a
potem ponownie nacisnąć *Dalej* – nic nie jest planowane ze starych wartości.

Plan zmian pokazany w tym samym oknie zawiera wiersze zmian, uwagi, odpowiednik PowerShell i *Wykonaj* (Enter go nie
naciska). Sprawdzane są: unikalność UPN i adresów `SMTP:`, nazwy obiektu w kontenerze oraz nazwy sprzed systemu Windows
2000 w domenie. Ostrzeżenia mówią o zmianie nazwy sprzed systemu Windows 2000, o wymaganej karcie inteligentnej i nazwach
głównych usługi (SPN) przy zmianie UPN oraz o ścieżce folderu macierzystego, profilu lub skryptu, która nadal zawiera
starą nazwę (folderów ani skryptów program nie przemianowuje). Po wykonaniu są wyniki i *Cofnij*. *Wstecz* wraca do pól,
dopóki plan się nie wykonuje i nie zostało nic, czego nie cofnięto.

## 2. Zmiana sufiksu UPN

### 2.1 Jak otworzyć okno

Okno zmienia część nazwy logowania (UPN) po ostatnim znaku `@` dla wielu kont naraz. To, skąd biorą się konta, zależy od
miejsca otwarcia:

- menu kontekstowe listy obiektów, *Akcja* albo paleta poleceń (Ctrl+K), **Zmień sufiks UPN…** (polecenie
  `object.changeUpnSuffix`): zaznaczenie z co najmniej jednym użytkownikiem daje zaznaczone obiekty (inne rodzaje są
  pomijane i policzone), jeden zaznaczony kontener – jego konta wraz z jednostkami podrzędnymi, a gdy nic nie jest
  zaznaczone – kontener widoczny na karcie;
- menu kontekstowe kontenera w drzewie, **Zmień sufiks UPN…**: ten kontener wraz z jednostkami podrzędnymi;
- przy jednej zaznaczonej grupie **Zmień sufiks UPN członków…** (w palecie *Zmień sufiks UPN członków grupy…*, polecenie
  `object.changeMemberUpnSuffix`): członkowie grupy, także przez grupy zagnieżdżone; członków z innych domen okno nie
  znajdzie.

Zapisany widok i wyniki wyszukiwania nie są same w sobie źródłem (filtr widoku by przepadł): zaznaczcie ich wiersze. W
bardzo dużym kontenerze zaznaczone wiersze, które jeszcze się wczytują, są pomijane i program o tym informuje.

### 2.2 Konta i nowy sufiks

Odczytywane są tylko konta użytkowników i `inetOrgPerson`; wyłączone też, oznaczone. Po lewej, pod opisem źródła:

- **Nowy sufiks UPN** – wpisany albo wybrany z listy: nazwy DNS wszystkich domen lasu i jego dodatkowe sufiksy UPN, każdy
  z liczbą kont z listy, które go mają. Znak `@` na początku nie przeszkadza.
- **Zmieniaj tylko sufiks** – *Dowolny sufiks* (domyślnie) albo jeden z obecnych sufiksów kont; konta z innym sufiksem są
  pomijane.

Niżej okno mówi, jak daleko sprawdzana będzie unikalność nowych nazw logowania i co może zależeć od starej (logowanie do
Microsoft 365, certyfikaty zawierające nazwę logowania, pliki keytab).

W każdym wierszu po prawej: pole wyboru, obecna i nowa nazwa logowania, to, co się stanie, oraz uwagi (konto wyłączone,
wymagana karta inteligentna, nazwy główne usługi):

| Co się stanie | Pole wyboru |
|---|---|
| Do zmiany | zaznaczone |
| Konto chronione (wbudowane konto Administrator albo `adminCount = 1`) | odznaczone – zaznaczcie, aby zmienić |
| Konflikt: dwa konta z listy otrzymałyby tę samą nazwę logowania albo jedno z nich już ją ma | odznaczone |
| Pominięte: brak nazwy logowania z sufiksem; inny sufiks niż w filtrze; ma już nowy sufiks; nazwa główna usługi jako nazwa logowania (`/` przed `@`); `krbtgt` | brak |

Ręcznie ustawione pole wyboru zostaje, dopóki stan konta się nie zmienia. Liczby podaje wiersz stanu. **F5** czyta konta
od nowa; odczyt przerwany albo nieudany nie zostawia listy, więc z części danych nic nie jest planowane.

### 2.3 Podgląd, wykonanie, cofnięcie

*Dalej* układa plan dla zaznaczonych kont. Program czyta obecną nazwę logowania każdego konta jeszcze raz i sprawdza, czy
nowa jest wolna: w całym lesie – w lesie z kilkoma domenami przez wykaz globalny kontrolera domeny okna. Konto, którego
nowa nazwa jest zajęta, dostaje błąd i pozostaje bez zmian, a pozostałe są zmieniane dalej. Wymagana karta inteligentna i
nazwy główne usługi dają ostrzeżenie; bez wykazu globalnego plan mówi, że nazwę sprawdzono tylko w tej domenie. Plan
zmienia wyłącznie `userPrincipalName` – ani `mail`, ani adresów (do nich służy [okno *Adresy e-mail*](E-MAIL.md)).
*Wykonaj* (bez Entera), wyniki i *Cofnij* działają jak w każdym planie; *Wstecz* wraca do pól, dopóki plan się nie
wykonuje i nie zostało nic, czego nie cofnięto. Od tej chwili konta logują się nową nazwą.

## 3. Kopiowanie członkostw

### 3.1 Jak otworzyć okno

Zaznaczcie **jedno** konto źródłowe – użytkownika (`user` albo `inetOrgPerson`) lub komputer – i wybierzcie:

- menu kontekstowe listy obiektów: **Kopiuj członkostwa…**;
- *Akcja → Kopiuj członkostwa…*;
- paletę poleceń (Ctrl+K): **Kopiuj członkostwa…** (polecenie `object.copyMemberships`).

### 3.2 Grupy i konta

Po lewej: konto źródłowe i **Konta do dodania**. *Dodaj konta…* otwiera wybór obiektów (użytkownicy, `inetOrgPerson`,
komputery; można zaznaczyć kilka). Konto źródłowe nie może być kontem docelowym. Konto z listy usuwa *Usuń* albo klawisz
Delete. Konto, które nie może dostać członkostw (np. konto, którego już nie ma), pokazuje powód i nie jest brane pod uwagę.

Po prawej: **Grupy konta źródłowego** z polem wyboru, liczbą kont docelowych, które już w nich są (*Należy już: 1 z 3*),
i uwagą. Grupy uprzywilejowane są domyślnie odznaczone. Pod listą: **Nie są kopiowane** – grupa podstawowa i *Domain
Users*. Grup z innych domen okno nie odczyta; liczbę takich grup podaje ostrzeżenie.

### 3.3 Plan zmian

*Dalej* pokazuje plan, który **tylko dodaje** konta do zaznaczonych grup: istniejące członkostwa zostają bez zmian, z
żadnej grupy nic nie jest usuwane. Grupy uprzywilejowane, które zaznaczono, dostają w planie ostrzeżenie. *Wykonaj* (bez
Entera), wyniki i *Cofnij* działają jak w każdym planie; cofnięcie usuwa tylko to, co zostało dodane.

## 4. Dane, uprawnienia i ograniczenia

- Dane kont i grup istnieją tylko w pamięci okna; na dysk nic nie trafia (ani użyty profil nazewnictwa). Po zamknięciu okna
  znikają.
- Zapisy idą z uprawnieniami konta, którym okno jest połączone; bez uprawnień obiekt dostaje błąd w wynikach.
- Zmiana sufiksu UPN dotyczy użytkowników i kont `inetOrgPerson`: nie podpowiada sufiksów UPN ustawionych na
  pojedynczych jednostkach organizacyjnych, nie sprawdza kolizji z niejawnymi nazwami logowania (`sAMAccountName@domena`)
  ani z obiektami w Koszu, nie zmienia `mail` ani adresów, nie nadaje nazwy logowania kontu, które jej nie ma, a zapisany
  widok nie jest źródłem.
- Zmiana nazwiska dotyczy jednej osoby naraz i nie obejmuje: kontaktów, `mailNickname`, adresów SIP i X.500,
  `targetAddress` ani nazw folderów macierzystych i profili.
- Kopiowanie członkostw nie usuwa członkostw, nie zmienia grupy podstawowej i nie widzi grup z innych domen.
- Do potwierdzenia w pilotażu na Windows Server AD (sprawdzono na fałszywym katalogu; testy interfejsu przechodzą na Windows):
  przemianowanie ze zmianą atrybutów na koncie delegowanego helpdesku, odmowa kontrolera domeny przy powtórzonym UPN lub
  SPN, wyszukiwanie w wykazie globalnym w lesie z kilkoma domenami, zmiana sufiksu w dużej jednostce organizacyjnej
  oraz to, co z nowymi wartościami robią Exchange, Microsoft Entra Connect i logowanie kartą inteligentną.

## 5. Nieaktywne konta i komputery

Okno wyszukuje nieaktywne konta użytkowników i komputerów, a zaznaczone **wyłącza**, **dopisuje im datowaną notatkę** w
opisie i **przenosi** je do wybranej jednostki organizacyjnej kwarantanny. To okno niczego nie usuwa – to, co zostało
w kwarantannie, usuwa się później, ręcznie, w osobnym oknie ([5.7](#57-usuwanie-po-kwarantannie)).

### 5.1 Jak otworzyć okno

- *Narzędzia → Nieaktywne konta…* albo paleta poleceń (Ctrl+K): **Nieaktywne konta…** (polecenie
  `tools.inactiveAccounts`) – przeszukiwana jest cała domena;
- menu kontekstowe domeny, jednostki organizacyjnej lub kontenera w drzewie, **Nieaktywne konta…** – przeszukiwany jest
  ten kontener;
- *Przegląd kont*, listy *Nieaktywne*, *Nigdy nie logowane* i *Wyłączone*: przycisk **Kreator nieaktywnych kont…** bierze
  zaznaczone konta (bez zaznaczenia – całą listę). Okno mówi wtedy nad polami, ile kont dostało; **Znajdź** czyta je od nowa
  własnym wyszukiwaniem i stosuje własne reguły, więc na liście są tylko te, które kreator sam by znalazł (nieaktywne
  według jego liczby dni, włączone – chyba że wybrano też wyłączone – i nie z tych, których nigdy nie proponuje). Komunikat
  podaje, ilu kont nie ma na liście. O zaznaczeniu decydują te same reguły, co zwykle, a nie to, że konto przekazano. Z listy
  *Wyłączone* opcja *Również konta już wyłączone* jest od razu włączona. Przeszukiwana jest cała domena i tylko użytkownicy.
  **Szukaj wszystkich kont** usuwa ograniczenie do przekazanych kont i listę. Pola zostają bez zmian, więc **Komputery**
  pozostają odznaczone, dopóki ich nie zaznaczycie.

### 5.2 Wyszukiwanie

Po lewej: **Przeszukaj** (*Wybierz kontener…* albo *Cała domena*; przy kontenerze pole *Wraz z kontenerami podrzędnymi*),
**Użytkownicy** (także `inetOrgPerson`) i **Komputery**, **Również konta już wyłączone** oraz **Nieaktywne od (dni)** –
domyślnie liczba z ustawień programu, od 30 do 3650. Okno niczego nie czyta, dopóki nie naciśniecie **Znajdź** (F5).
Znalezione konta pojawiają się w miarę odczytu; *Zatrzymaj* nie zostawia listy.

Nieaktywność to `lastLogonTimestamp` starszy niż podana liczba dni albo brak logowania przy koncie utworzonym co najmniej
tyle dni temu. Ten atrybut jest replikowany dopiero, gdy ma 9–14 dni (stąd najmniej 30), a logowanie do Microsoft 365
go nie aktualizuje. **Sprawdź wszystkie kontrolery domeny** odczytuje dokładne `lastLogon` z każdego kontrolera: konto,
które jednak logowało się niedawno, zostaje odznaczone. Kontroler, z którego nie da się czytać, jest wymieniony, a wartości
są wtedy tylko dolnym oszacowaniem; tak samo, gdy nie da się odczytać samej listy kontrolerów (zapytany zostaje wtedy tylko
kontroler okna, a kolumna *Dokładne ostatnie logowanie* dopisuje *innych DC nie zapytano*). Logowanie zobaczone przy wcześniejszym sprawdzeniu zostaje także po ponownym.

Zmiana tego, co jest przeszukiwane (kontener, rodzaje, wyłączone, liczba dni), usuwa listę – trzeba ją wyszukać od nowa.

### 5.3 Które konta są zaznaczane

**Nigdy nie są na liście:** konto, którym okno jest połączone, krytyczne obiekty systemowe, wbudowane konta Administrator
i Gość, `krbtgt` i `krbtgt_*`, kontrolery domeny, konta zaufania i zarządzane konta usług, konto komputera logowania
jednokrotnego Microsoft Entra (`AZUREADSSOACC` – wygląda na nieaktywne, ale jego wyłączenie psuje logowanie jednokrotne)
oraz obiekty, które są już w jednostce kwarantanny.

**Są na liście, ale niezaznaczone,** z powodem w kolumnie *Dlaczego niezaznaczone*:

| Powód | Kiedy można zaznaczyć |
|---|---|
| Konto uprzywilejowane (`adminCount = 1` lub członek grupy chronionej) | tylko ręcznie |
| Chronione przed przypadkowym usunięciem (nie zostałoby przeniesione) albo ochrony nie da się odczytać | tylko ręcznie |
| Niedawne logowanie (widział je kontroler domeny albo *Dalej* znalazło nowsze) | tylko ręcznie |
| Ma już notatkę kwarantanny | tylko ręcznie |
| Konto usługi: użytkownik z nazwą główną usługi (SPN) albo z hasłem, które nigdy nie wygasa; obiekt klastra pracy awaryjnej | ręcznie albo po wyłączeniu *Nie zaznaczaj → Kont usług* |
| Utworzone niedawno (domyślnie w ciągu 180 dni) | ręcznie albo po wyłączeniu przełącznika |
| Hasło zmienione w okresie nieaktywności (konto jest pewnie używane) | ręcznie albo po wyłączeniu przełącznika |

Przełączniki w części *Nie zaznaczaj* zmieniają tylko pola wyboru, nie listę, i nie są zapamiętywane. **Zaznacz
sugerowane** zaznacza wiersze bez powodu, który się liczy (nigdy uprzywilejowanych ani chronionych), **Wyczyść** odznacza
wszystkie. Wiersz stanu podaje liczby: na liście, zaznaczone, uprzywilejowane, chronione i już wyłączone. Kliknięcie
nagłówka kolumny sortuje wiersze, a dwukrotne kliknięcie wiersza (albo Enter) otwiera właściwości.

### 5.4 Kwarantanna i notatka

- **Jednostka organizacyjna kwarantanny** (*Wybierz jednostkę…*) – jednostka lub kontener tej domeny, inny niż sama domena
  i spoza *Domain Controllers* (`Builtin` i `LostAndFound` też są odrzucane). *Dalej* sprawdza ją jeszcze raz. Wybraną
  pamiętają ustawienia programu. Nową jednostkę utwórzcie wcześniej (*Nowy*).
- **Notatka dopisywana do opisu** – jeden wiersz do 200 znaków (domyślnie „Wyłączone: konto nieaktywne”). Opis nigdy nie
  jest nadpisywany ani skracany; dostaje dopisek:
  `dotychczasowy opis | notatka [Sternik AD quarantine 2026-12-28; from OU=Biuro,OU=Firma]`. Znacznik
  `[Sternik AD quarantine …]` jest zawsze taki sam, także przy polskim interfejsie, i nie wolno go wpisywać w notatce.
- **Zapisz, gdzie był obiekt** (domyślnie) – dopisuje `from …`, czyli kontener, z którego obiekt przeniesiono.

### 5.5 Podgląd, wykonanie, cofnięcie

*Dalej* czyta zaznaczone konta jeszcze raz. Jeśli któreś zniknęło, zostało przeniesione, logowało się później albo ma nowy
powód, wiersz pokazuje nowy stan, pole zostaje odznaczone i nic nie jest planowane – sprawdźcie listę i naciśnijcie
*Dalej* ponownie.

Plan ma dla każdego konta wyłączenie i notatkę (jedna operacja), a potem przeniesienie; gdy pierwsza się nie uda, obiekt
zostaje na miejscu. Obiekt **chroniony przed usunięciem**, który zaznaczono ręcznie, jest wyłączany i opisywany, ale nie
przenoszony (program nie zdejmuje ochrony). Ostrzeżenie dostaje też zaznaczone konto uprzywilejowane. Jeśli w jednostce
kwarantanny jest już obiekt o tej samej nazwie albo dwa przenoszone obiekty mają tę samą nazwę, te obiekty dostają błąd
i nie są zmieniane wcale. Nie zmienia się też opis, który nie zmieściłby się w atrybucie albo ma kilka wartości.

*Wykonaj* (Enter go nie naciska) prosi o wpisanie liczby obiektów, bo obiekty są przenoszone. Po wykonaniu są wyniki i
*Cofnij*, który przenosi obiekty z powrotem, przywraca opisy i włącza konta – dopóki okno jest otwarte. Później wystarcza
notatka w opisie: data i kontener, z którego obiekt przyszedł.

### 5.6 Dane i ograniczenia

- Wyniki wyszukiwania istnieją tylko w pamięci okna; na dysk trafiają wyłącznie wybrana jednostka kwarantanny (zapisana
  względem domeny), treść notatki i liczby dni.
- Potrzebne są uprawnienia do wyłączania kont, zapisu opisu i przenoszenia obiektów; bez nich obiekt dostaje błąd w
  wynikach.
- Nie ma jeszcze usuwania członkostw w grupach, kontaktów i grup, przekazania z *Przeglądu komputerów* ani eksportu listy.
- W domenie podrzędnej okno nie widzi członkostwa w grupach domeny głównej lasu (`adminCount` nadal się liczy).
- Nie sprawdzono w domenie Windows Server: zachowania `lastLogonTimestamp`, zapytań o członkostwo zagnieżdżone i odczytu
  uprawnień przy dużej liczbie obiektów, uprawnień delegowanych, odmowy kontrolera domeny dla obiektów chronionych ani
  skutków przeniesienia dla zasad grupy. Testy interfejsu przechodzą na Windows.

### 5.7 Usuwanie po kwarantannie

*Narzędzia → Usuń konta z kwarantanny…* albo paleta poleceń (Ctrl+K): **Usuń konta z kwarantanny…** (polecenie
`tools.quarantineDelete`; w drzewie nie ma takiej pozycji). Okno pokazuje konta, które od dawna są w jednostce
kwarantanny, i usuwa zaznaczone. Samo niczego nie usuwa i nie ma żadnego harmonogramu.

**Lista.** Wybierzcie **jednostkę organizacyjną kwarantanny** (*Wybierz jednostkę…*; zapamiętywana razem z jednostką
kreatora) i wartość **W kwarantannie dłużej niż (dni)** (domyślnie 90, od 30 do 3650), a potem **Znajdź** (F5). Na liście
są wyłączeni użytkownicy i komputery z jednostki i z jednostek pod nią, których opis zawiera notatkę kreatora (5.4)
starszą niż ta liczba dni; liczy się data najnowszej notatki. Konta, które nigdy nie trafiają na listę (5.3), nie trafiają
i tutaj. Wiersz stanu podaje, ile kont ma zbyt świeżą notatkę.

**Które mają pole wyboru.** Po *Znajdź* nic nie jest zaznaczone. Te konta są na liście **bez pola**, z powodem w kolumnie
*Dlaczego nie*:

- konto uprzywilejowane (`adminCount = 1` lub członek grupy chronionej);
- chronione przed przypadkowym usunięciem albo ochrony nie da się odczytać (żeby je usunąć, najpierw wyłączcie we
  właściwościach *Chroń obiekt przed przypadkowym usunięciem*);
- obiekt podrzędny jest chroniony, jego ochrony nie da się odczytać albo jest to użytkownik, komputer, grupa lub
  zarządzane konto usługi;
- logowanie w dniu notatki lub później (`lastLogonTimestamp`; po *Dalej* także dokładne `lastLogon`);
- hasło ustawione w dniu notatki lub później;
- konto utworzone po dacie notatki (notatka nie może być jego).

**Zaznacz wszystkie kwalifikujące się** zaznacza wiersze bez uwag. Dwa rodzaje wymagają ręcznego zaznaczenia: **konta
usług** (nazwa główna usługi, hasło, które nigdy nie wygasa, obiekt klastra pracy awaryjnej) i **konta z obiektami
podrzędnymi**. Kolumna *Obiekty podrzędne* pokazuje ich liczbę i rodzaje, na przykład informacje odzyskiwania funkcji
BitLocker pod komputerem. Takie pole jest niedostępne, dopóki nie włączycie **Usuń też obiekty podrzędne** (po każdym
otwarciu okna wyłączone); usunięcie komputera usuwa wtedy jego klucze odzyskiwania. Program nigdy nie czyta hasła
odzyskiwania. **Wyczyść** odznacza wszystko.

**Dalej i Wykonaj.** *Dalej* czyta jeszcze raz jednostkę i zaznaczone konta (ten sam obiekt w tym samym miejscu, nadal
wyłączony, ten sam opis, te same obiekty podrzędne, brak nowego powodu) oraz ostatnie logowanie ze wszystkich kontrolerów
domeny. Jeśli coś się różni, wiersze to pokazują, ich pola są odznaczane i nic nie jest planowane. Kontroler domeny, który
nie odpowiada, nie blokuje; podgląd podaje, ile odpowiedziało, albo że nie dało się odczytać listy kontrolerów domeny i
zapytany został tylko kontroler okna (kolumna dopisuje wtedy *innych DC nie zapytano*). *Wykonaj* (Enter go nie naciska)
zawsze prosi o wpisanie liczby obiektów. Bez Kosza usługi Active Directory pyta potem jeszcze raz (Enter odpowiada *Nie*).
Następnie konta są czytane ostatni raz: przy zmianie nic nie jest usuwane (wróćcie przyciskiem *Wstecz* do listy, która ją
pokazuje), a gdy odczyt się nie uda albo zostanie zatrzymany, też nic nie jest usuwane i *Wykonaj* można nacisnąć ponownie.
Nic nie jest usuwane także wtedy, gdy przy tym ostatnim odczycie da się zapytać mniej kontrolerów domeny niż przy *Dalej*
(listy nie da się już odczytać albo kontroler, który odpowiadał, już nie odpowiada): wróćcie przyciskiem *Wstecz* i
naciśnijcie *Dalej* jeszcze raz, a podgląd poda, co da się odczytać.

**Nie ma cofania.** Program nie może cofnąć usunięcia i w oknie nie ma przycisku *Cofnij*. Obiekty przywróci tylko **Kosz
usługi Active Directory** (*Narzędzia → Kosz Active Directory…*, Ctrl+Shift+R), dopóki je przechowuje (podgląd podaje liczbę dni,
gdy da się ją odczytać), a obiekty podrzędne razem z obiektem nadrzędnym. **Gdy Kosz jest wyłączony** (albo nie da się
odczytać jego stanu), okno pokazuje pasek z ostrzeżeniem: usuniętego obiektu nie da się w pełni przywrócić – przepadają
członkostwa w grupach, większość atrybutów i hasło. Tak samo ostrzegają wszystkie inne potwierdzenia usunięcia w
programie.

**Dane i ograniczenia.**

- Lista istnieje tylko w pamięci okna; na dysk trafiają wyłącznie jednostka kwarantanny (zapisana względem domeny) i liczba
  dni.
- Potrzebne jest uprawnienie do usuwania obiektów (i ich obiektów podrzędnych); bez niego obiekt dostaje błąd w wynikach.
- Mechanizm zmian nie porównuje wartości przed usunięciem. Opisane odczyty są ostatnimi sprawdzeniami: zmiana albo
  logowanie w chwili między ostatnim odczytem a usunięciem nie jest widziane. Obiekt podrzędny dodany w tej chwili do
  konta usuwanego razem z obiektami podrzędnymi znika razem z nim.
- Nie ma jeszcze usuwania według harmonogramu ani automatycznego, wcześniejszego usuwania członkostw w grupach, kontaktów i
  grup, rekordów DNS i dzierżaw DHCP usuniętych komputerów ani eksportu listy.
- Nie sprawdzono w domenie Windows Server: jak wygląda ostatnie logowanie po miesiącach w kwarantannie, czy delegowani
  operatorzy mogą odczytać ochronę obiektów odzyskiwania BitLocker (jeśli nie, komputer nie ma pola), uprawnień do
  usuwania obiektu z obiektami podrzędnymi, odczytu czasu przechowywania w Koszu ani przywrócenia usuniętego komputera z
  obiektami podrzędnymi. Testy interfejsu tego okna przechodzą na Windows w CI.
