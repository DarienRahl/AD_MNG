[English](en/WIZARDS.md) · **Polski**

# Operacje z przewodnikiem w programie Sternik AD (faza 3)

Trzy operacje z przewodnikiem: **zmiana nazwiska** jednego użytkownika, **zmiana sufiksu UPN** wielu kont i
**kopiowanie członkostw** z jednego konta na inne. Każda działa w dwóch krokach – dane i wybór, potem plan zmian z
podglądem – i przed *Wykonaj* niczego nie zapisuje. Projekt techniczny: [docs/dev/p3-wizards.md](dev/p3-wizards.md).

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
- Do potwierdzenia w pilotażu na Windows Server AD (sprawdzono na fałszywym katalogu; testy interfejsu na Windows są
  napisane, ale jeszcze ich nie uruchomiono):
  przemianowanie ze zmianą atrybutów na koncie delegowanego helpdesku, odmowa kontrolera domeny przy powtórzonym UPN lub
  SPN, wyszukiwanie w wykazie globalnym w lesie z kilkoma domenami, zmiana sufiksu w dużej jednostce organizacyjnej
  oraz to, co z nowymi wartościami robią Exchange, Microsoft Entra Connect i logowanie kartą inteligentną.
