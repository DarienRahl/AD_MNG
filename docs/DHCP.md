[English](en/DHCP.md) · **Polski**

# Serwery DHCP

Sternik AD pokazuje serwery DHCP z autoryzacją w Active Directory i czyta z wybranego serwera zakresy IPv4, opcje,
dzierżawy i rezerwacje. **Niczego nie zmienia** – ani w AD, ani na serwerze. Autoryzowanie serwerów, zakresy,
rezerwacje i opcje nadal obsługujesz w konsoli *DHCP* (`dhcpmgmt.msc`) albo poleceniami `*-DhcpServer*`.

**Ta funkcja nie była próbowana z serwerem DHCP Windows.** Jest sprawdzona tylko na katalogu testowym i na udawanym
serwerze; nazwy klas i właściwości pochodzą z dokumentacji Microsoftu.

## 1. Gdzie i co jest potrzebne

- *Narzędzia → Serwery DHCP…* albo paleta poleceń (Ctrl+K). Polecenie jest aktywne w połączonym oknie i otwiera jedną
  kartę *Serwery DHCP* na okno połączenia (kolejne użycie ją wybiera).
- Do samej listy serwerów wystarcza odczyt partycji konfiguracji i obiektów komputerów, czyli zwykłe konto domeny.
- Do odczytu serwera potrzeba:
  - komputera z systemem Windows, na którym działa program, i nazwy DNS serwera (nie adresu IP – Kerberos wymaga nazwy);
  - włączonego WinRM na serwerze, jak przy zdalnych akcjach na komputerach (zob.
    [KOMPUTERY.md](KOMPUTERY.md)); limit czasu, port i HTTPS to te same ustawienia (*Ustawienia → Komputery*);
  - konta okna, które na serwerze należy do grupy *DHCP Users* (do odczytu) i może korzystać z WinRM i WMI. Program
    używa Kerberosa i nigdy NTLM; hasła nie zapisuje.
- Proste powiązanie LDAP nie ma konta dla WinRM – użyj konta Windows albo wpisanego konta domeny.

## 2. Lista serwerów

Lista pochodzi z obiektów `dHCPClass` kontenera `CN=NetServices` w partycji konfiguracji (obiekt `DhcpRoot` i obiekty
serwerów). **Otwarcie listy nie łączy się z żadnym serwerem.**

- Kolumny: serwer, adresy IP, komputer, *Wpisany w* (obiekty, w których serwer jest wymieniony), stan, liczba zakresów i
  liczba zakresów pełnych lub prawie pełnych (dwie ostatnie po sprawdzeniu serwera).
- Kolumna *Komputer*: komputer znaleziony, kontroler domeny, konto wyłączone, brak obiektu komputera albo nie sprawdzono.
  *Brak obiektu komputera* program mówi tylko wtedy, gdy wyszukiwanie mogło go znaleźć: w domenie okna albo przez wykaz
  globalny tego samego kontrolera domeny. W przeciwnym razie jest *Nie sprawdzono*.
- Wpis, który ma tylko adres, nie da się otworzyć – program mówi dlaczego.
- Nad listą są uwagi, gdy czegoś nie dało się ustalić: brak kontenera `CN=NetServices`, wpisy nie do odczytania,
  obiekty komputerów nieodczytane, niedostępny wykaz globalny.
- Pole *Filtruj* (Ctrl+F, Esc) zawęża listę po nazwie, adresie, komputerze i stanie.
- Serwer otwiera podwójne kliknięcie, Enter, przycisk *Otwórz* albo menu kontekstowe.

*Sprawdź serwery* łączy się z każdym serwerem, który można otworzyć, najwyżej z czterema naraz, i czyta zakresy z ich
wykorzystaniem. Przycisk zmienia się wtedy w *Anuluj*; po zatrzymaniu serwery niesprawdzone mają stan *Nie sprawdzono*.

## 3. Serwer: zakresy i opcje

Karta serwera pokazuje zakresy IPv4: adres, nazwę, stan, wykorzystanie, adresy w użyciu i wolne, uwagę, przedział
adresów, maskę, superzakres, czas dzierżawy, adresy zarezerwowane, oczekujące oferty i opis. Pole *Filtruj* działa po
adresie, nazwie, opisie i superzakresie.

- Obok listy są **opcje serwera**, a pod nimi **opcje wybranego zakresu** – to, co dostaje klient tego zakresu: wartości
  serwera zastąpione wartościami zakresu, z informacją, skąd każda pochodzi. Opcje 3, 6, 15 i 51 (router, serwery DNS,
  domena DNS, czas dzierżawy) są na górze.
- Obie listy pokazują też wartości klas dostawców, klas użytkowników i zasad; kolumna *Klasa lub zasada* podaje nazwę, a
  klient dostaje taką wartość tylko wtedy, gdy należy do klasy albo spełnia zasadę. Klasy dostawców mają własną numerację
  opcji, więc ich wartości są na końcu listy.
- *Pokaż dzierżawy* (albo podwójne kliknięcie, Enter, menu kontekstowe) otwiera dzierżawy zakresu.
- Pole *Nazwa hosta, adres IP lub adres MAC* z przyciskiem *Szukaj w dzierżawach* przeszukuje wszystkie zakresy (rozdział
  4).

## 4. Dzierżawy i rezerwacje

Karta zakresu i karta wyszukiwania pokazują po jednym wierszu na adres: dzierżawę, rezerwację albo obie. Kolumny:
zakres (tylko przy wyszukiwaniu), adres IP, adres MAC lub identyfikator klienta, nazwa hosta, rezerwacja, stan, data
wygaśnięcia, *Zarezerwowane* i opis.

- Domyślnie są czytane **aktywne dzierżawy i wszystkie rezerwacje**; *Wszystkie stany dzierżaw* czyta od nowa także
  oferowane, wygasłe i odrzucone.
- Wiersze przychodzą zakres po zakresie, w kolejności adresów; wiersz stanu liczy przeczytane zakresy, a *Anuluj*
  zatrzymuje odczyt.
- Wyszukiwanie dopasowuje: fragment nazwy hosta lub rezerwacji; pełny adres IPv4 (dokładnie) albo jego początek; adres
  MAC z dowolnymi separatorami (co najmniej cztery cyfry szesnastkowe). Same cyfry i kropki są początkiem adresu IP; gdy
  nie mogą nim być (grupa dłuższa niż trzy cyfry albo więcej niż cztery grupy, np. `001122334455`), są adresem MAC. Puste
  wyszukiwanie jest odrzucane, żeby nic nie czytało wszystkich dzierżaw przez przypadek.
- Zakres, którego nie da się odczytać podczas wyszukiwania (np. usunięty w międzyczasie), jest liczony w wierszu stanu;
  utrata połączenia albo brak uprawnień kończy odczyt błędem.

## 5. Uwagi

| Uwaga | Kiedy | Waga |
|---|---|---|
| Zakres pełny | aktywny zakres bez wolnych adresów (albo 100% w użyciu) | problem |
| Zakres prawie pełny | aktywny zakres z wykorzystaniem co najmniej 80% | ostrzeżenie |
| Zakres wyłączony | zakres nieaktywny | informacja |
| Serwer nie odpowiada | po poproszeniu o serwer: brak odpowiedzi, przekroczony limit czasu albo niedostępny WinRM | problem |
| Serwer bez obiektu komputera | autoryzacja jest, obiektu komputera nie ma | ostrzeżenie |

Odmowa dostępu, nieudany Kerberos i serwer bez dostawcy DHCP to stan serwera (z poradą, co sprawdzić), a nie
*nie odpowiada*.

## 6. Eksport, odświeżanie, zatrzymanie, zmiana połączenia

- *Eksportuj CSV…* zapisuje pokazane wiersze do pliku, który wybierzesz, z ochroną przed formułami w arkuszu (nazwy
  hostów wybierają same urządzenia).
- F5 i *Odśwież* czytają kartę od nowa; w czasie odczytu przycisk to *Anuluj*.
- Po zmianie kontrolera domeny albo połączenia okna lista serwerów czyta AD od nowa, a karty serwerów i dzierżaw czekają
  na *Odśwież* – program sam nie łączy się z serwerem po takiej zmianie. Po połączeniu z innym lasem taka karta z nikim
  się nie łączy: serwer trzeba otworzyć ponownie z listy serwerów tego lasu.
- Otwarta karta serwera trzyma połączenie z serwerem, dopóki pokazuje jego dane; zamknięcie karty je zamyka.

## 7. Dane i bezpieczeństwo

- Program tylko czyta. Nie ma tu planu zmian, bo nie ma żadnego zapisu.
- Serwery, zakresy, dzierżawy, nazwy hostów i adresy MAC są tylko w pamięci, dopóki karta je pokazuje; nie trafiają do
  ustawień ani do dzienników diagnostycznych. Jedyny plik to CSV, który sam zapiszesz.
- Adresy MAC i nazwy hostów wskazują urządzenia konkretnych osób. Program czyta je tylko na żądanie.

## 8. Czego ten etap nie obejmuje

Zakresy IPv6 i multiemisji, grupowanie superzakresów, wykluczenia, zasady, filtry MAC, praca awaryjna, ustawienia
dynamicznych aktualizacji DNS i inspekcji, poświadczenia DNS, definicje opcji, dzierżawy i rezerwacje na obiekcie
komputera, wyszukiwanie we wszystkich serwerach naraz, serwer wpisany ręcznie, MS-DHCPM jako drugi transport, DHCP na
kontrolerach domeny jako uwaga oraz jakiekolwiek zmiany (w tym autoryzacja serwerów). Zob. [ROADMAP.md](ROADMAP.md).

Do sprawdzenia na prawdziwej domenie z serwerem DHCP: co Windows zapisuje w `dhcpServers`, czy dostawca odpowiada przez
WinRM z kontem okna i jakich praw wymaga, kody błędów, format wartości i szybkość przy dużych zakresach.
