# Helpdesk: historia zmian, LAPS, BitLocker i zasady haseł

Cztery widoki tylko do odczytu do codziennej obsługi użytkowników i jeden zapis (*Wygaś teraz*, przez plan zmian).
Wszystko jest czytane na żywo z kontrolera domeny okna połączenia, trzymane w pamięci, dopóki jest na ekranie, i nigdy
nie zapisywane na dysku. Projekt: [p5-helpdesk.md](dev/p5-helpdesk.md).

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

## 5. Hasła i prywatność

- Hasła LAPS i hasła odzyskiwania BitLocker są czytane tylko na Twoje żądanie, po jednym, i nie pojawiają się w
  dziennikach, wierszu stanu, powiadomieniach, dzienniku sesji, eksportach ani raportach o problemie.
- *Kopiuj hasło* używa chronionego schowka: wartość nie trafia do historii schowka ani do schowka w chmurze i jest
  usuwana po 60 sekundach.
- Pokazane wartości znikają przy *Odśwież*, przy nowym wyszukiwaniu, po zamknięciu okna albo właściwości, po usunięciu
  obiektu i po zakończeniu sesji.
- Odczyt hasła nie zostawia wpisu w dzienniku sesji programu (to, czy domena rejestruje takie odczyty, zależy od jej
  inspekcji).
- Obowiązują uprawnienia Twojego konta. Hasła LAPS i klucze BitLocker to atrybuty poufne: odczytasz to, co Ci delegowano.

## 6. Ograniczenia i pilotaż

W laboratorium testowym nie ma metadanych replikacji w formacie Windows ani schematu LAPS, więc dopiero domena Windows
potwierdzi:

- historię atrybutów i członków grup oraz odczyt wielu wartości połączonych,
- formaty Windows LAPS i starszego LAPS, to, co dostaje konto helpdesku bez uprawnienia, i to, że po *Wygaś teraz*
  komputer zmienia hasło,
- obiekty kluczy odzyskiwania BitLocker, szybkość wyszukiwania w dużej domenie i delegowanie odczytu hasła
  odzyskiwania,
- kto może czytać szczegółowe zasady haseł. Gdy kontroler domeny nie daje kontu bez tego prawa żadnej informacji, program
  nie ma skąd o tym wiedzieć i pokazuje zasady domeny: sprawdź to w pilotażu.
