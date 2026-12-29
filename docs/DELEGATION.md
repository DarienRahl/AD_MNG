[English](en/DELEGATION.md) · **Polski**

# Delegowanie kontroli w programie Sternik AD (etap 6)

Dwa narzędzia, które odpowiadają na pytanie, kto co może w jednostce organizacyjnej lub w domenie, i pozwalają to
zmienić: **Deleguj kontrolę** (kreator *Delegate Control…* z ADUC) nadaje użytkownikom i grupom typowe zadania, a
**przegląd delegacji** wypisuje wpisy dostępu, które nie są domyślne, i usuwa te, które wskażesz. Oba czytają na żywo z
kontrolera domeny okna, to, co odczytały, trzymają tylko w pamięci okna, a zapisują wyłącznie przez plan zmian z
podglądem, kontrolą konfliktu i cofaniem. Projekt techniczny: [docs/dev/p6-delegation.md](dev/p6-delegation.md).

## 1. Jak otworzyć okna

- menu kontekstowe domeny lub jednostki organizacyjnej w drzewie: *Deleguj kontrolę…* i *Przegląd delegacji…*;
- menu *Akcja* i paleta poleceń (Ctrl+K): te same dwa polecenia. Dotyczą zaznaczonego na liście wiersza jednostki
  organizacyjnej lub domeny, w przeciwnym razie kontenera bieżącej listy, w przeciwnym razie zaznaczonego węzła drzewa;
  są nieaktywne, gdy żaden z nich nie jest jednostką organizacyjną ani domeną.

*Deleguj kontrolę* to okno modalne. Przegląd delegacji jest jeden na okno połączenia: ponowne polecenie przywołuje go i
ustawia nowy zakres (ale nie w trakcie odczytu). Po rozłączeniu lub nowym połączeniu okna przestają czytać; otwórz je od
nowa.

## 2. Deleguj kontrolę

Po lewej jest jednostka organizacyjna lub domena, **użytkownicy, grupy i komputery**, którzy otrzymają prawa (*Dodaj…*
otwiera wybór obiektów; *Usuń* lub klawisz Delete usuwa z listy), oraz **zadania**. Po prawej widać dokładną listę wpisów,
które wybór zapisałby, aktualizowaną przy każdej zmianie.

| Zadanie | Co zapisuje (wpisy zezwalające) |
|---|---|
| Tworzenie, usuwanie i zarządzanie kontami użytkowników | tworzenie i usuwanie obiektów `user` w kontenerze i poniżej; pełna kontrola nad obiektami `user` poniżej |
| Resetowanie haseł użytkowników i wymuszanie zmiany przy następnym logowaniu | prawo *Reset Password* oraz odczyt i zapis `pwdLastSet` na obiektach `user` |
| Odczyt wszystkich informacji o użytkownikach | odczyt wszystkich właściwości obiektów `user` |
| Tworzenie, usuwanie i zarządzanie grupami | tworzenie i usuwanie obiektów `group` w kontenerze i poniżej; pełna kontrola nad obiektami `group` poniżej |
| Zmiana członkostwa grupy | odczyt i zapis `member` na obiektach `group` |
| Dołączanie komputerów (tworzenie obiektów komputerów) | tworzenie obiektów `computer` w kontenerze i poniżej |
| Zarządzanie łączami zasad grupy | odczyt i zapis `gPLink` i `gPOptions` w kontenerze i poniżej |

Wpisy odpowiadają opublikowanym szablonom kreatora ADUC; nie zostały porównane z prawdziwym ADUC.

**Dalej** odczytuje uprawnienia kontenera jeszcze raz i pokazuje plan zmian. Wpis, który obiekt już ma lub który obejmuje
inny wybrany wpis, nie jest zapisywany ponownie, więc podgląd może pokazać mniej wpisów niż lista; gdy niczego nie brakuje,
nie ma czego zmieniać. Podgląd mówi też, że obiekty z wyłączonym dziedziczeniem (w tym konta chronione) nie otrzymają tych
wpisów. **Wykonaj** dodaje brakujące wpisy wyłącznie do uprawnień (DACL) jednostki organizacyjnej lub domeny: właściciel,
wpisy odziedziczone, inspekcja i ustawienie dziedziczenia pozostają bez zmian, a kontroler domeny przekazuje nowe wpisy
obiektom poniżej. *Cofnij* w tym samym oknie usuwa to, co zostało dodane.

Potrzebne jest prawo zmiany uprawnień kontenera; bez niego podgląd to powie.

**Ostrzeżenia.** Podmiot, który jest pojedynczym kontem, a nie grupą (deleguj grupie, żeby uprawnienia zależały od jej
członków), dostaje ostrzeżenie; grupa dystrybucyjna ani kontakt nie mogą mieć praw i zatrzymują plan. Przed wykonaniem
planu, a potem przed jego cofnięciem, trzeba wpisać nazwę DNS domeny, gdy:

- kontener jest warstwy 0 (Tier 0) albo zawiera takie obiekty (kontrolery domeny, konta z `adminCount = 1`, grupy
  warstwy 0 i ich członków) – sama domena liczy się zawsze;
- podmiot należy do warstwy 0 albo jest członkiem grupy warstwy 0;
- podmiot to grupa, w której są prawie wszyscy (Domain Users, Domain Computers, Domain Guests, *Users*…);
- tych kontroli nie dało się przeprowadzić.

## 3. Przegląd delegacji

**Zakres** to cała domena (*Cała domena*) albo jednostka organizacyjna (*Wybierz…*). Nic nie jest czytane, dopóki nie
naciśniesz **Przejrzyj** (F5). Dwie opcje zmieniają to, co jest czytane:

| Opcja | Wyłączona (domyślnie) | Włączona |
|---|---|---|
| *Wszystkie obiekty, nie tylko domena, jednostki organizacyjne i kontenery* | domena, jednostki organizacyjne i kontenery | każdy obiekt poniżej zakresu |
| *Także wpisy domyślne i obsługiwane przez program* | tylko delegacje | każdy jawny wpis ze swoim rodzajem |

Wiersze pojawiają się w trakcie odczytu; wiersz stanu liczy obiekty i wpisy. W trakcie odczytu przycisk *Przejrzyj*
to **Anuluj**: zostawia to, co odczytano, i informuje, że lista nie jest pełna. Przegląd kończy się na 50 000 wpisów i prosi o mniejszy zakres. Obiekty, których
uprawnień nie udało się odczytać, są liczone.

**Co jest delegacją:** jawny wpis, który nie należy do domyślnego deskryptora zabezpieczeń klasy obiektu, nie pochodzi z
konfiguracji domeny (Account Operators i Print Operators na `CN=Users` i `CN=Computers`, Group Policy Creator Owners na
`CN=Policies`), nie dotyczy wbudowanego podmiotu (SYSTEM, SELF, tożsamości twórcy i właściciela, Administrators,
Domain Admins, Enterprise Admins, Schema Admins, Key Admins, kontrolery domeny, sam obiekt) i nie jest ustawieniem
obsługiwanym przez program (ochrona przed przypadkowym usunięciem, *użytkownik nie może zmienić hasła*, *Menedżer może
aktualizować listę członków* – zob. [HELPDESK.md](HELPDESK.md#5-opcje-uprawnień)). Na liście są też wpisy, które zakres
dziedziczy z góry, z ich źródłem, oraz właściciel spoza wbudowanych podmiotów. Prawdziwy nagłówek domeny i `AdminSDHolder`
mają wpisy dodane przez instalator systemu Windows lub produkt taki jak Exchange: widać je jako delegacje, a podmiot,
który nie jest obiektem domeny, ma uwagę *Mógł zostać ustawiony przez instalator systemu Windows lub inny produkt*.

**Kolumny:** obiekt, podmiot, zezwalaj lub odmawiaj, prawa słownie, czego dotyczą, rodzaj wpisu, skąd pochodzi wpis
odziedziczony, *Warstwa 0* dla obiektu warstwy 0, uwaga. Wiersze są ułożone jak w drzewie.

**Filtry** działają na odczytanych wierszach, bez nowego odczytu: tekst (obiekt, podmiot lub prawa; bez względu na
wielkość liter i znaki diakrytyczne), zezwalaj lub odmawiaj, jeden podmiot, tylko obiekty warstwy 0. **Grupuj według
podmiotu** układa wiersze pod jednym nagłówkiem na podmiot (podczas odczytu wiersze są jeszcze bez nagłówków). **Eksportuj
do CSV** zapisuje pokazane wiersze do wskazanego pliku, oprócz kolumn listy z nazwą wyróżniającą obiektu, SID, maską
dostępu i identyfikatorem typu obiektu, z ochroną przed formułami arkusza; gdy przegląd nie był pełny, program to powie.

## 4. Usuwanie wpisów

Zaznacz wiersze do usunięcia (spacja na wierszu), a potem **Usuń zaznaczone…**. Zaznaczyć można tylko jawne wpisy będące
delegacjami: wpisu odziedziczonego, właściciela, wpisu domyślnego, z konfiguracji domeny, wbudowanego podmiotu lub
obsługiwanego przez program ani wpisu z warunkiem lub flagami, których program nie potrafi wyrazić, zaznaczyć się nie da –
pole takiego wiersza mówi dlaczego. Wiersze ukryte filtrem nie są usuwane.

Nie da się też zaznaczyć wpisu na **obiekcie zasad grupy**. Uprawnienia takiego obiektu są też ustawione na jego folderze
w SYSVOL, a przegląd zmienia tylko katalog: członkowie usuniętej grupy zachowaliby prawo zapisu w tym folderze. Zmień je
na karcie **Delegowanie** lub **Zakres** obiektu GPO (zob. [ZASADY-GRUPY.md](ZASADY-GRUPY.md)), która zmienia jedno i drugie.

Podgląd odczytuje uprawnienia ponownie. Wpisu, którego już nie ma, plan nie obejmuje, a usunięcie jednego wpisu usuwa
wszystkie identyczne jawne wpisy obiektu. Jeśli jawne wpisy obiektu zmieniły się między podglądem a wykonaniem, obiekt nie
jest zapisywany: odczytaj ponownie. Nazwę DNS domeny trzeba wpisać dla obiektu warstwy 0, dla podmiotu, który nie jest
obiektem domeny (np. *Everyone*), oraz przy większej liczbie obiektów niż próg potwierdzenia w ustawieniach; obiekt z
`adminCount = 1` dostaje też ostrzeżenie, że AdminSDHolder przywróci jego uprawnienia w ciągu godziny. **Cofnij** przywraca
to, co krok usunął, i zachowuje to, co od tego czasu zmienili inni. Po zamknięciu podglądu zmienione obiekty są czytane
ponownie.

## 5. Co jest zapisywane i co pozostaje prywatne

Zapisywana jest tylko lista DACL wybranych obiektów i tylko przez plan zmian. Nazwy, identyfikatory SID i nazwy
wyróżniające zostają w pamięci, a do pliku trafiają wyłącznie z Twoim eksportem CSV. Program nie zapisuje niczego z
przeglądu w ustawieniach, a w dziennikach są tylko liczby i nazwy komunikatów. Nie ma nowych połączeń sieciowych:
kontroler domeny okna i jego port katalogu globalnego dla nazw z innych domen lasu.

## 6. Ograniczenia i pilotaż

- Deleguj kontrolę działa tylko na jednostkach organizacyjnych i domenie, nie na `CN=Users`, innych kontenerach, lokacjach
  ani pojedynczych obiektach (przegląd wypisuje je wszystkie).
- Podmiotami są użytkownicy, grupy i komputery domeny: *Authenticated Users*, *SELF* ani podmiotów z innych domen lasu nie
  da się wybrać.
- Nie ma edytora dowolnych wpisów, uprawnień efektywnych, pliku własnych zadań ani inspekcji (SACL).
- Jeszcze niesprawdzone w domenie Windows Server: czy każde zadanie zapisuje to samo co ADUC i pozwala delegatowi je
  wykonać, ile wpisów świeżej domeny lub Exchange pokaże się jako delegacje, czy AdminSDHolder zachowuje się jak w
  ostrzeżeniu, `tokenGroups` i prawo zapisu konta z delegacją oraz czas i pamięć w dużej domenie. Sprawdzone tylko w
  laboratorium testowym Samba i na wbudowanym katalogu testowym.
- Okien nie widział jeszcze nikt na ekranie, a ich testy interfejsu Windows nie zostały uruchomione.
