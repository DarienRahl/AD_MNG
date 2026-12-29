# Helpdesk: historia zmian, LAPS, BitLocker, zasady haseł, opcje uprawnień i karta Zabezpieczenia

Pięć widoków tylko do odczytu do codziennej obsługi użytkowników (wśród nich karta *Zabezpieczenia* z rozdziału 6),
jeden zapis (*Wygaś teraz*, przez plan zmian) oraz opcje uprawnień kont, grup i obiektów (rozdział 5, także przez plan
zmian). Wszystko jest czytane na żywo z kontrolera domeny okna połączenia, trzymane w pamięci, dopóki jest na ekranie, i
nigdy nie zapisywane na dysku (poza plikiem CSV, o który poprosisz na karcie *Zabezpieczenia*). Projekt:
[p5-helpdesk.md](dev/p5-helpdesk.md), [p5-acl.md](dev/p5-acl.md) i [p5-security-view.md](dev/p5-security-view.md).

## 1. Historia obiektu

**Gdzie:** karta *Historia* we właściwościach dowolnego obiektu.

- **Atrybuty**: kiedy każdy atrybut był ostatnio zmieniony, na którym kontrolerze domeny (z lokacją) i w której wersji.
- **Wartości połączone**: członkowie, kierownik i inne wartości połączone z obiektem, na który wskazują, ich stan
  (*Obecna* albo *Usunięta*), kiedy zostały dodane, usunięte i ostatnio zmienione oraz na którym kontrolerze. Usunięty
  obiekt ma nazwę, którą miał, i dopisek, że jest usunięty.
- Active Directory **nie przechowuje w tych metadanych poprzednich wartości ani autora** – karta to mówi. Kto, co i skąd
  zmienił, pokazuje [Sternik Watchdog](WATCHDOG.md) albo dzienniki zdarzeń ([DZIENNIKI-ZDARZEN.md](DZIENNIKI-ZDARZEN.md)).
- Odczytywanych jest najwyżej 10 000 wartości połączonych; karta mówi, gdy jest ich więcej i gdy części wartości nie
  dało się odczytać.
- Kontroler domeny, który nie zwraca metadanych (Samba w laboratorium albo brak uprawnienia), dostaje o tym zdanie, a nie
  pustą historię.

Karta czyta dane przy pierwszym otwarciu; przycisk *Odśwież* czyta je ponownie.

## 2. LAPS

**Gdzie:** karta *LAPS* we właściwościach komputera.

Po jednym panelu dla każdego LAPS, który ma schemat: **Windows LAPS** i **Microsoft LAPS (starsze rozwiązanie)**, każdy z
czasem wygaśnięcia (wyróżnionym, gdy minął).

- Hasło jest czytane **dopiero po naciśnięciu *Pokaż* albo *Kopiuj hasło***. Do tej chwili jest zakryte; *Ukryj*
  zakrywa je z powrotem. Po odczycie panel pokazuje też zarządzane konto i czas ustawienia hasła.
- Hasła może nie być: program mówi, czy nie ma prawa go odczytać, czy nie zostało zapisane, ma nieznany format, czy jest
  **zaszyfrowane** (Windows LAPS z szyfrowaniem haseł). Sternik AD nie odszyfrowuje jeszcze takich haseł – odczytasz je
  narzędziami Windows (`Get-LapsADPassword`).
- ***Wygaś teraz*** ustawia czas wygaśnięcia na bieżącą chwilę, więc komputer zmieni hasło przy następnym przetwarzaniu
  zasad (około godziny). Najpierw pyta, zapisuje tylko te atrybuty wygaśnięcia, które Twoje konto może zapisać (i mówi,
  który LAPS pomija), i idzie przez plan zmian: trafia do dziennika sesji i historii poleceń PowerShell. Przycisk jest
  nieaktywny, gdy nie ma czasu wygaśnięcia albo nie masz prawa go zmienić, a karta mówi dlaczego.

Karta *Stan* komputera mówi nadal tylko, czy komputer ma LAPS, i nie czyta hasła
([KOMPUTERY.md, rozdział 2](KOMPUTERY.md#2-właściwości-komputera)).

## 3. Klucze odzyskiwania BitLocker

### Klucze komputera

**Gdzie:** karta *BitLocker* we właściwościach komputera.

Po jednym panelu dla każdego klucza odzyskiwania zapisanego pod komputerem, od najnowszego: **identyfikator klucza**
(z przyciskiem kopiowania), czas zapisu, identyfikator woluminu i **hasło odzyskiwania**, czytane dopiero po *Pokaż* albo
*Kopiuj hasło*. Komputer bez kluczy i konto, które nie ma prawa ich zobaczyć, dostają to samo zdanie: kontroler domeny
tego nie rozróżnia.

### Wyszukiwanie po identyfikatorze klucza

**Gdzie:** *Narzędzia → Znajdź klucz odzyskiwania BitLocker…*, paleta poleceń (Ctrl+K) albo menu kontekstowe węzła domeny
w drzewie.

Wpisz **pierwsze 8 znaków** identyfikatora klucza z ekranu odzyskiwania albo cały identyfikator i naciśnij *Szukaj*
(albo Enter). Program przeszukuje całą domenę i nie czyta żadnego hasła. Każdy wynik pokazuje swój komputer – otwiera go
*Właściwości komputera* – i taki sam panel jak karta komputera. Pokazywanych jest najwyżej 100 wyników; wpisz cały
identyfikator, aby zawęzić wyszukiwanie.

## 4. Zasady haseł

### Zasady użytkownika

**Gdzie:** karta *Zasady haseł* we właściwościach użytkownika (albo `inetOrgPerson`).

Zasady, które obowiązują to konto: **zasady domeny** albo **szczegółowe zasady haseł** z nazwą i pierwszeństwem, razem z
ustawieniami (długość, historia, złożoność, okres ważności, próg, czas trwania blokady i zerowanie licznika). Gdy
obowiązują szczegółowe zasady, których Twoje konto nie może odczytać, karta mówi, że zasady są nieznane, i **nie
pokazuje** ustawień domeny tak, jakby obowiązywały.

### Zasady domeny

**Gdzie:** *Narzędzia → Zasady haseł…*, paleta poleceń albo menu kontekstowe węzła domeny.

Zasady haseł i blokady domeny oraz szczegółowe zasady haseł według pierwszeństwa, z ustawieniami oraz użytkownikami i
grupami, których dotyczą. Domyślnie szczegółowe zasady mogą czytać tylko Administratorzy domeny; inni widzą zdanie, że
takich zasad nie ma albo że nie mają prawa ich odczytać. F5 (albo *Odśwież*) czyta ponownie.

## 5. Opcje uprawnień

Trzy opcje z ADUC, które nie są atrybutami, tylko wpisami w uprawnieniach obiektu.

| Opcja | Gdzie we właściwościach | Obiekty |
|---|---|---|
| *Chroń obiekt przed przypadkowym usunięciem* | karta *Obiekt* | każdy obiekt poza samą domeną |
| *Użytkownik nie może zmienić hasła* | karta *Konto*, wśród opcji konta | użytkownicy i `inetOrgPerson` |
| *Menedżer może aktualizować listę członków* | karta *Zarządzany przez* grupy, pod menedżerem | grupy z menedżerem |

- Każde pole wyboru jest czytane z uprawnień przy otwarciu właściwości. Opcja ustawiona tylko częściowo ma pole
  o trzech stanach ze znakiem stanu nieokreślonego (to nie jest pole odznaczone) i z powodem pod nim (np. odmówiono
  tylko jednego z dwóch praw albo w kontenerze nadrzędnym brakuje wpisu); kliknięcia prowadzą przez wyłączone i włączone
  z powrotem do stanu odczytanego. Gdy opcja nie dotyczy obiektu albo konto nie ma prawa zmieniać uprawnień, pole jest
  zablokowane i mówi dlaczego. Zablokowane pole ze znakiem stanu nieokreślonego to opcja, której stanu nie udało się
  odczytać (albo który jest jeszcze czytany).
- *Zastosuj* przechodzi przez plan zmian: zmiana jest najpierw sprawdzana, a dziennik sesji zapisuje ją wraz z
  odpowiednikiem w PowerShell.
- Ochrona obiektu zmienia też kontener nadrzędny: dostaje wpis odmawiający usuwania obiektów podrzędnych. Wyłączenie
  ochrony zostawia ten wpis, tak jak ADUC.
- Zmiana albo usunięcie menedżera grupy przenosi uprawnienie: nowy menedżer je dostaje, a poprzedni traci.
- Opcji *Użytkownik nie może zmienić hasła* nie można łączyć z *Użytkownik musi zmienić hasło przy następnym
  logowaniu*.
- **Ochrona nie obejmuje usunięcia całego poddrzewa.** Opcja *Usuń również całą zawartość kontenerów (usuwanie
  drzewa)* usuwa też chronione obiekty w kontenerze.
- Plan zmian ostrzega, gdy usuwany lub przenoszony obiekt jest chroniony, gdy chronione są obiekty w usuwanej
  zawartości (liczba i do pięciu nazw) i gdy nie da się odczytać uprawnień obiektu lub obiektów w jego zawartości.
  Ostrzeżenie widać w podglądzie, w edycji zbiorczej i w planie okna PowerShell. Przy usunięciu lub przeniesieniu
  wprost z listy pojawia się jako powiadomienie już po potwierdzeniu i **nie zatrzymuje** operacji.
- Jednostka organizacyjna utworzona w oknie *Nowy obiekt* nie jest chroniona automatycznie (ADUC zaznacza to pole w
  swoim oknie): zaznacz je potem we właściwościach. Polecenie `New-AdmOrganizationalUnit` w oknie PowerShell chroni
  nową jednostkę domyślnie, jak RSAT ([POWERSHELL.md](POWERSHELL.md)).

### Kilka obiektów

**Gdzie:** *Opcje uprawnień…* w menu kontekstowym listy, w menu *Akcja* albo w palecie poleceń (Ctrl+K), dla
zaznaczonych obiektów. W edycji zbiorczej to samo robi operacja *Opcja uprawnień* (*Dodaj operację*).

Okno czyta zaznaczone obiekty i dla każdej z trzech opcji pokazuje, ile z nich ma ją włączoną, wyłączoną albo
ustawioną częściowo, ile nie da się odczytać i których nie dotyczy (z powodami). Dla każdej wybierz *Bez zmian*,
*Włącz* albo *Wyłącz* i naciśnij *Zastosuj*. Przy kilku obiektach otwiera się edycja zbiorcza z podglądem planu zmian –
każdy wpis, który zostanie dodany albo usunięty, także wpis w kontenerze nadrzędnym – i wykonuje go z wynikami,
ponowieniem i cofnięciem, jak każdą zmianę zbiorczą. Jeden obiekt jest zapisywany od razu. Opcja, która nie może
dotyczyć któregoś z obiektów, jest zgłaszana w podglądzie.

## 6. Karta Zabezpieczenia

**Gdzie:** karta *Zabezpieczenia* we właściwościach dowolnego obiektu, zaraz po karcie *Obiekt*. Jest zawsze widoczna
(bez przełącznika funkcji zaawansowanych): tylko czyta i niczego nie zmienia.

### Co pokazuje

- **Właściciel i dziedziczenie:** właściciel po nazwie (SID w podpowiedzi), z uwagą, gdy jest nim grupa, do której
  należy prawie każdy, oraz czy dziedziczenie z obiektu nadrzędnego jest wyłączone.
- **Opcje uprawnień tego obiektu:** stan opcji z rozdziału 5, które go dotyczą, tak jak pokazują go ich pola wyboru
  (włączona, wyłączona, częściowo – z powodem – albo nie do odczytania).
- **Każdy wpis listy dostępu**, w jej kolejności: podmiot, *Zezwalaj* albo *Odmawiaj* (wpis z warunkiem jest oznaczony
  jako warunkowy), oznaczenie ryzyka, uprawnienia słowami (typy obiektów po nazwie), czego dotyczy, czy jest
  dziedziczony i z jakiego obiektu oraz opcja uprawnień, do której należy. *Nie ustalono źródła* znaczy, że obiektu,
  z którego wpis pochodzi, nie da się wskazać dokładnie (np. gdy *CREATOR OWNER* zastąpiono twórcą).
- **Oznaczenia ryzyka** (słowo i obrazek, nigdy sam kolor) są tylko na wpisach *zezwalających* podmiotom szerokim:
  *Wszyscy*, *LOGOWANIE ANONIMOWE*, *SIEĆ*, *Użytkownicy uwierzytelnieni*, *Użytkownicy*, *Goście*, *Pre-Windows 2000
  Compatible Access*, *Domain Users*, *Domain Computers* i *Domain Guests*. *Wysokie*: pełna kontrola, zmiana uprawnień
  albo właściciela, usuwanie, tworzenie i usuwanie obiektów podrzędnych, zapis wszystkich właściwości, wszystkie prawa
  rozszerzone, resetowanie haseł, replikacja katalogu oraz zapis wrażliwych atrybutów, takich jak `member`,
  `userAccountControl` albo `servicePrincipalName`. *Ostrzeżenie*: zapis dowolnej innej właściwości i dowolny sprawdzony
  zapis. Oznaczenie dotyczy **pojedynczego wpisu**: nie mówi, co dana osoba może ostatecznie zrobić (program nie liczy
  dostępu skutecznego).

### Filtrowanie i grupowanie

- Pole filtra szuka w podmiocie (także w jego pełnej nazwie i SID) i w uprawnieniach; wielkość liter i polskie znaki nie
  mają znaczenia. Enter przechodzi na listę.
- Obok: *Zezwalaj i odmawiaj*, *Tylko zezwolenia* albo *Tylko odmowy*; jeden podmiot; *Pokaż wpisy dziedziczone*;
  *Tylko ryzykowne wpisy*; *Grupuj według podmiotu* (każdy podmiot z liczbą wpisów zezwalających i odmawiających oraz z
  najwyższym oznaczeniem).
- Gdy filtry ukrywają wszystkie wpisy, lista to mówi i proponuje *Wyczyść filtry*.

### Odczyt i eksport

- Karta czyta dane przy pierwszym otwarciu. Najpierw przychodzą wpisy, potem nazwy (z kontrolera domeny okna; podmioty
  z innych domen lasu z wykazu globalnego tego samego kontrolera), a na końcu obiekty, z których pochodzą wpisy
  dziedziczone. Wiersz stanu mówi, który krok trwa, i ma *Zatrzymaj*; po zatrzymaniu lista zostaje, z uwagą, że może
  brakować nazw i źródeł. *Odśwież* czyta od nowa.
- Konto bez prawa odczytu uprawnień, obiekt, którego już nie ma, i obiekt bez listy dostępu dostają zdanie zamiast
  pustej listy.
- **Eksportuj uprawnienia do pliku CSV** zapisuje pokazane wiersze (z filtrami, a przy grupowaniu w kolejności grup) do
  wskazanego pliku, z DN obiektu, właścicielem i jego SID, informacją o wyłączonym dziedziczeniu, podmiotem, SID,
  zezwoleniem albo odmową, uprawnieniami, maską dostępu, GUID typu obiektu, zakresem, dziedziczeniem i źródłem,
  ryzykiem i ustawieniem, z ochroną przed wstrzyknięciem formuł.

Nie obejmuje: edycji uprawnień, dostępu skutecznego, wpisów inspekcji (SACL), nazw dla SID z zaufanych lasów ani dla
wartości `sIDHistory`.

## 7. Hasła i prywatność

- Hasła LAPS i hasła odzyskiwania BitLocker są czytane tylko na Twoje żądanie, po jednym, i nie pojawiają się w
  dziennikach, wierszu stanu, powiadomieniach, dzienniku sesji, eksportach ani raportach o problemie.
- *Kopiuj hasło* używa chronionego schowka: wartość nie trafia do historii schowka ani do schowka w chmurze i jest
  usuwana po 60 sekundach.
- Pokazane wartości znikają przy *Odśwież*, przy nowym wyszukiwaniu, po zamknięciu okna albo właściwości, po usunięciu
  obiektu i po zakończeniu sesji.
- Odczyt hasła nie zostawia wpisu w dzienniku sesji programu (to, czy domena rejestruje takie odczyty, zależy od jej
  inspekcji).
- Obowiązują uprawnienia Twojego konta. Hasła LAPS i klucze BitLocker to atrybuty poufne: odczytasz to, co Ci delegowano.
- To, co czyta karta *Zabezpieczenia* (nazwy, SID, listy dostępu), zostaje w pamięci, na karcie, która to pokazuje;
  jedynym plikiem jest CSV, o który poprosisz.

## 8. Ograniczenia i pilotaż

W laboratorium testowym nie ma metadanych replikacji w formacie Windows ani schematu LAPS, więc dopiero domena Windows
potwierdzi:

- historię atrybutów i członków grup oraz odczyt wielu wartości połączonych,
- formaty Windows LAPS i starszego LAPS, to, co dostaje konto helpdesku bez uprawnienia, i to, że po *Wygaś teraz*
  komputer zmienia hasło,
- obiekty kluczy odzyskiwania BitLocker, szybkość wyszukiwania w dużej domenie i delegowanie odczytu hasła
  odzyskiwania,
- kto może czytać szczegółowe zasady haseł. Gdy kontroler domeny nie daje kontu bez tego prawa żadnej informacji, program
  nie ma skąd o tym wiedzieć i pokazuje zasady domeny: sprawdź to w pilotażu.
- opcje uprawnień: czy ADUC pokazuje te same pola dla tego, co zapisuje program, także dla wpisów scalonych przez
  Windows i opcji ustawionych częściowo, czy użytkownik, który nie może zmienić hasła, jest zatrzymany na ekranie
  logowania Windows, co może zmienić konto z delegowanymi uprawnieniami, oraz wyeksportowany skrypt `Set-Acl`.
- karta *Zabezpieczenia*: czy wpisy, zakresy i źródła zgadzają się z *Zaawansowanymi ustawieniami zabezpieczeń* w ADUC
  (ADUC łączy niektóre wiersze), wyszukiwanie w wykazie globalnym w lesie z dwiema domenami, co dostaje konto bez prawa
  odczytu uprawnień, nazwy praw rozszerzonych i zestawów właściwości oraz wpisy z warunkami.
