[English](en/EVENT-LOGS.md) · **Polski**

# Dzienniki zdarzeń w programie Sternik AD

Od ścieżki **E** Sternik AD czyta dzienniki zdarzeń kontrolerów domeny, serwerów i stacji oraz pliki `.evtx` – bez
Podglądu zdarzeń i bez instalowania czegokolwiek – i od razu je **analizuje**: **skąd blokada konta** (z przejściem
do komputera źródłowego), **nieudane logowania** (zgadywanie haseł, rozpylanie haseł, sprawdzanie istnienia kont,
sukces po serii niepowodzeń) oraz **historia konta i grup** (zmiany i logowania użytkownika, zmiany członków grupy).
To **osobna funkcja, niezależna od usługi Sternik Watchdog**: Watchdog stale zbiera
wybrane zdarzenia DC i przechowuje ich historię, a dzienniki zdarzeń w programie Sternik AD służą do doraźnego
dochodzenia – dowolny kanał, dowolny komputer, historia sięgająca tak daleko, jak sam dziennik.

Specyfikacja dla programistów (po angielsku): [dev/e-event-logs.md](dev/e-event-logs.md).

---

## 1. Gdzie to jest w programie

| Miejsce | Co daje |
|---|---|
| *Narzędzia → Dzienniki zdarzeń…*, paleta `events.open` | karta **Dzienniki zdarzeń** (czytnik, rozdział 3) |
| *Narzędzia → Nieudane logowania…*, paleta `events.failedLogons` | karta **Nieudane logowania** (rozdział 5) |
| Menu kontekstowe użytkownika, zakładka *Konto* we właściwościach, *Przegląd kont* (konta zablokowane), paleta `events.lockout` | **Skąd blokada konta…** – karta **Skąd blokada konta – <konto>** (rozdział 4) |
| *Akcja*, menu kontekstowe użytkownika lub grupy, paleta `events.history` | **Historia z dzienników DC…** – karta **Historia z dzienników DC – <nazwa>** (rozdział 6) |
| Menu kontekstowe komputera, strona *Stan* we właściwościach, paleta `events.computer` | **Dziennik zdarzeń tego komputera** – czytnik ustawiony na ten komputer (uruchamianie Podglądu zdarzeń zostaje) |

Każda karta należy do swojego okna połączenia i korzysta z jego poświadczeń.

## 2. Wymagania

- **Sternik AD uruchomiony w Windows** i okno połączone kontem Windows albo poświadczeniami domeny (logowanie Kerberos;
  okno połączone nazwą wyróżniającą – prostym powiązaniem – nie może czytać dzienników). Komputery podaje się **pełną
  nazwą DNS** (`waw-pc001.contoso.test`) – Kerberos nie działa z adresem IP ani krótką nazwą.
- Na czytanych komputerach (także DC):
  - reguły zapory z grupy **Zdalne zarządzanie dziennikiem zdarzeń** (*Remote Event Log Management*: RPC, mapowanie
    punktów końcowych RPC, nazwane potoki) – najlepiej tylko z podsieci stacji administratorów;
  - konto operatora w grupie **Czytelnicy dziennika zdarzeń** (*Event Log Readers*) – wystarcza do kanału
    *Zabezpieczenia*, uprawnienia administratora domeny nie są potrzebne. Na DC warto użyć osobnej grupy domenowej
    zagnieżdżonej w *Czytelnicy dziennika zdarzeń* i traktować ją jak Tier 0 (dzienniki DC pokazują działania
    administratorów).
- Gdy czegoś brakuje, karta mówi, czego: komputer nie odpowiada, brak połączenia RPC (zapora albo wyłączony komputer),
  odmowa dostępu (grupa, uprawnienia kanału), nie ma takiego kanału, komputer odrzucił zapytanie – zawsze z podpowiedzią,
  co zrobić.
- **Analizy potrzebują inspekcji na DC**: blokady 4740 – *Zarządzanie kontami użytkowników* (sukces); 4771 – *Usługa
  uwierzytelniania Kerberos* (niepowodzenie); 4776 – *Weryfikacja poświadczeń* (niepowodzenie); 4625 – *Logowanie*
  (niepowodzenie); 4624 – *Logowanie* (sukces). Karty pokazują, czy te zdarzenia w ogóle są rejestrowane (rozdział 4).
  Ustawienia inspekcji zmienia się w edytorze ustawień zabezpieczeń GPO
  ([ZASADY-GRUPY.md, rozdział 10](ZASADY-GRUPY.md#10-ustawienia-zabezpieczeń-grupy-lokalne-prawa-zasady-kont-inspekcja-usługi)).
  Historia konta i grup potrzebuje więcej podkategorii (rozdział 6).

## 3. Czytnik – karta „Dzienniki zdarzeń”

- **Źródła:** wszystkie kontrolery domeny (emulator PDC wyróżniony), komputery wpisane pełną nazwą DNS albo wybrane z
  AD (*Wybierz z AD…*) i pliki `.evtx` (*Otwórz plik .evtx…*; plik czytany jest od najstarszych zdarzeń).
- **Zapytanie:** kanał (lista typowych kanałów albo *Wczytaj kanały* komputera), czas (*Ostatnia godzina*, *Ostatnie 24
  godziny* – domyślnie, *Ostatnie 7 dni*, *Własny*), identyfikatory (`4625, 4740, 4768-4771`), poziomy, dostawcy,
  inspekcja sukcesów lub niepowodzeń, a dla kanału *Zabezpieczenia* także konto, SID, adres IP i stacja. Program buduje
  z tego zapytanie XPath i bezpiecznie wstawia wartości (nie da się nimi zmienić zapytania). **Tryb XPath (ekspert)**
  przyjmuje własne wyrażenie po kontroli składni; resztę sprawdza komputer docelowy (w tym trybie przedział czasu z
  listy nie obowiązuje).
- **Wyszukaj** czyta najwyżej cztery komputery naraz, z postępem dla każdego; wiersz stanu pod nagłówkiem mówi, ile źródeł
  jest gotowych i ile zdarzeń odczytano, a jego *Zatrzymaj* (albo sam *Wyszukaj*, który w trakcie odczytu jest jego
  przyciskiem *Anuluj*) zatrzymuje odczyt na komputerach docelowych. Źródło, którego nie udało się odczytać, wiersz nazywa;
  przyczyna jest w wierszu tego źródła w sekcji *Zasięg i dostęp*. Ten sam wiersz obsługuje badanie blokady konta i
  nieudane logowania. Wyniki: wspólna **oś czasu** wszystkich źródeł (od najnowszych), najwyżej 50 000 zdarzeń –
  przy większej liczbie karta mówi, ile pominięto, i prosi o zawężenie zapytania. *Ctrl+F* filtruje wczytane zdarzenia.
- **Szczegóły zdarzenia:** wszystkie pola po nazwach z objaśnieniami kodów po polsku (np. `0xC000006A` – złe hasło,
  Kerberos `0x18`, typy logowania, typy szyfrowania z oznaczeniem słabych RC4 i DES), konta i SID-y połączone z
  obiektami AD, **Pokaż komunikat** – pełny opis zdarzenia odczytany z komputera.
- **Zasięg i dostęp:** dla każdego źródła najstarsze zdarzenie, liczba zdarzeń, rozmiar, tryb dziennika (nadpisywanie,
  archiwizacja, bez nadpisywania) i ostrzeżenie *„DC01 sięga tylko 6 godz. wstecz”*, gdy przedział zaczyna się
  wcześniej niż dziennik; przy błędzie – przyczyna i podpowiedź.
- **Zapisane zapytania:** nazwa, kanał, identyfikatory, poziomy, dostawcy, warunki i XPath tak, jak je wpisano, oraz
  lista komputerów (bez ścieżek plików i bez wartości odczytanych z dzienników).
- **Eksport** do CSV albo HTML wyłącznie do pliku wskazanego przez operatora; plik zaczyna się uwagą, że zawiera dane
  osobowe (konta, adresy, nazwy komputerów).

## 4. Skąd blokada konta

**Sprawdź** robi w jednym kroku to, do czego zwykle potrzeba LockoutStatus i EventCombMT:

1. Odczytuje konto i zasady blokady (zasady domeny albo zasady haseł szczegółowych konta – PSO).
2. Na **każdym kontrolerze domeny** odczytuje stan konta: zablokowane czy nie, licznik złych haseł, czas ostatniego
   złego hasła i ostatniego logowania; wskazuje DC, na którym zapisano blokadę (metadane replikacji `lockoutTime`).
3. Czyta dzienniki *Zabezpieczenia* wszystkich DC (najpierw emulator PDC i DC, na którym zapisano blokadę): blokady
   4740, odblokowania 4767, nieudane próby 4771, 4776 i 4625 tego konta w przedziale (domyślnie 24 godziny przed
   ostatnią blokadą). Potem na każdym odczytanym DC sprawdza krótko (jedno zdarzenie dowolnego konta), czy wymagane
   zdarzenia, których nie było w odczycie, w ogóle są w dzienniku, i czyta nieudane próby wszystkich kont z kilku
   najczęstszych źródeł (rozpoznanie serwera pośredniczącego).
4. Pokazuje:
   - **Podsumowanie** – czy konto jest teraz zablokowane i na których DC, ostatnia blokada, próg i okno blokady.
   - **Źródła prób** w kolejności od najważniejszego: komputer wywołujący z 4740, adres IP z 4771, stacja z 4776 i
     4625 – z liczbą prób, złych haseł, prób przed blokadą, czasami, kontrolerami i objaśnionymi kodami. Wskazówki:
     *prawdopodobnie serwer pośredniczący* (Exchange, ADFS, NPS, brama usług pulpitu zdalnego – po nazwie albo po
     wielu kontach z tego samego źródła), *kontroler domeny – tylko przekazał próbę*.
   - **Oś czasu**, tabelę **kontrolerów domeny** (stan konta i zasięg dziennika) i **uwagi**: brak komputera
     wywołującego, luki w zasięgu dzienników, pełny dziennik bez nadpisywania, pominięte najstarsze zdarzenia (limit
     pamięci), próby mimo blokady (*najpewniej zapisane hasło – usługa, zadanie zaplanowane, zamapowany dysk,
     telefon*), różnica czasu, próg 0. Kopia niepowodzenia NTLM, które inny DC ponowił na emulatorze PDC, liczy się
     raz. *Teraz zablokowane* oznacza stan w chwili sprawdzenia, także dla przedziału własnego.
   - **Inspekcję na kontrolerach domeny**: dla każdego DC i wymaganego zdarzenia – *zarejestrowane*, *brak zdarzeń
     żadnego konta, choć dziennik obejmuje przedział – prawdopodobnie nie jest inspekcjonowane* (tylko po sprawdzeniu
     bez filtra konta) albo *nie wiadomo*; z przejściem do modelu zasad grupy DC (*Pokaż w modelu*) i do *Diagnostyki
     zasad grupy*.
5. **Sprawdź komputer źródłowy** (dla komputera albo adresu IP – nazwa ustalana przez DNS): przez zdalne akcje
   ([KOMPUTERY.md](KOMPUTERY.md)) pokazuje **sesje** tego konta, **usługi** i **zadania zaplanowane** działające jako to
   konto (z oznaczeniem zadań z zapisanym hasłem); *Otwórz zdalne akcje* otwiera okno komputera.

Konto zablokowane można odblokować zwykłym poleceniem (przez podgląd planu zmian). Gdy okno jest połączone z usługą
Sternik Watchdog, *Historia w Watchdogu* pokazuje dłuższą historię zmian i blokad konta.

## 5. Nieudane logowania

Dla wybranego przedziału (*Ostatnia godzina*, *Ostatnie 24 godziny*, *Ostatnie 7 dni*) karta czyta niepowodzenia
4625, 4771, 4776 i 4768 ze wszystkich DC, a potem udane logowania tylko kont, które mogły zostać odgadnięte. Ustalenia:

- **Zgadywanie hasła** – wiele złych haseł jednego konta z jednego źródła;
- **Rozpylanie haseł** – wiele kont z jednego źródła w krótkim czasie, po kilka prób na konto (mniej niż próg
  zgadywania hasła, więc także „próg blokady − 1”); jedno ustalenie na źródło i ciągły okres;
- **Sprawdzanie istnienia kont** – wiele nieistniejących nazw z jednego źródła; nazwy nieistniejących kont są ukryte,
  dopóki nie klikniesz *Pokaż* (bywają hasłami wpisanymi w pole nazwy);
- **Sukces po serii niepowodzeń** – udane logowanie z tego samego źródła po serii prób.

Każde ustalenie ma ważność, objaśnienie, konta, liczby, czasy, kody i listę zdarzeń; liczniki ważności filtrują listę,
są też filtry rodzaju i tekstu, *Najczęstsze konta*, *Najczęstsze źródła* i *Kody niepowodzeń*. **Progi** (rozwijane)
zmieniają czułość. Adresy kontrolerów domeny są liczone, ale nie są ustaleniami (DC tylko przekazują próby); kopia
niepowodzenia NTLM ponowionego na emulatorze PDC liczy się raz, a odmowa biletu dla konta wyłączonego, wygasłego albo
zablokowanego (4768 `0x12`) jest liczona, ale nie jest próbą hasła. Inspekcję udanych logowań sprawdza się osobno, bez
filtra konta (jedno zdarzenie na DC). Zastrzeżenia:
NAT, VPN i serwery pośredniczące łączą wielu użytkowników pod jednym adresem, a nazwę stacji w 4776 podaje klient.

## 6. Historia konta i grup

**Historia z dzienników DC…** odpowiada, co działo się z kontem i skąd się ono logowało oraz kto zmieniał członków
grupy – z dzienników *Zabezpieczenia* wszystkich kontrolerów domeny okna. Tylko czyta.

**Gdzie:** *Akcja → Historia z dzienników DC…*, menu kontekstowe użytkownika lub grupy na liście i paleta poleceń
(`events.history`). Bierze jednego zaznaczonego użytkownika albo grupę, a gdy ich brak, pozwala wybrać z AD. Jedna karta
na obiekt; czyta po otwarciu, a *Sprawdź* (albo F5) czyta od nowa.

**Przedział:** *Ostatnia godzina*, *Ostatnie 24 godziny* (domyślnie), *Ostatnie 7 dni* albo *Własny* (dzień *Do* czytany w
całości). *Uwzględnij bilety usług (4769)* jest domyślnie wyłączone: jest ich bardzo dużo i pokazują, z jakich serwerów
ktoś korzystał.

### Co jest na listach

| Obiekt | Listy |
|---|---|
| Użytkownik | **Zmiany**: utworzenie konta (4720), włączenie (4722), wyłączenie (4725), zmiana (4723) lub reset (4724) hasła – także nieudane próby –, blokada (4740), odblokowanie (4767), zmiana nazwy logowania (4781), usunięcie (4726, widoczne tylko dla przywróconego konta), dodanie do grupy i usunięcie z grupy. **Logowania**: na kontrolerze (4624, nieudane 4625), bilet Kerberos (4768), nieudane wstępne uwierzytelnianie Kerberos (4771), sprawdzenie NTLM (4776) i na życzenie bilet usługi (4769), ze zestawieniem **źródeł** |
| Grupa | Tylko **Zmiany**: dodanie i usunięcie członka, dla globalnych, lokalnych domeny i uniwersalnych grup zabezpieczeń i dystrybucyjnych (4728, 4729, 4732, 4733, 4746, 4747, 4751, 4752, 4756, 4757, 4761, 4762) |

- Zmiana pokazuje czas, DC, kto ją wykonał, członka, obiekt, szczegóły (stara i nowa nazwa logowania, komputer, z
  którego przyszła blokada), sukces lub niepowodzenie i identyfikator zdarzenia. *Właściwości grupy…* (w historii grupy
  *Właściwości członka…*) albo Enter otwiera drugi obiekt wiersza członkostwa.
- Logowanie pokazuje czas, DC, rodzaj, wynik i objaśniony kod, źródło, adres klienta z nazwą DNS (sprawdzaną teraz, dla
  najwyżej 64 adresów), stację, typ logowania i usługę. **Źródła** liczą udane i nieudane próby z każdego źródła, z
  pierwszą i ostatnią.
- Lista **Wynik** (*Wszystkie*, *Udane*, *Nieudane*) zawęża logowania i źródła; **Ctrl+F** zawęża wszystkie trzy listy.
- *Eksportuj zmiany do CSV…* i *Eksportuj logowania do CSV…* zapisują pokazane wiersze do wskazanego pliku; pierwszy wiersz
  mówi, że zawiera dane osobowe.

### Jak czyta

Najpierw czytane są zmiany ze wszystkich DC (pokazywane od razu), potem logowania na DC, które odpowiedziały, a na końcu
krótkie sprawdzenia tego, co DC rejestrują. *Zatrzymaj* zostawia to, co odczytano, i mówi, że to część. Karta
**Kontrolery domeny** pokazuje stan, zdarzenia, zasięg i błąd każdego DC. Każdy z dwóch odczytów trzyma najwyżej 50 000
zdarzeń; gdy było ich więcej, mówi o tym uwaga. Pusta lista nigdy nie znaczy, że nic się nie działo: mówi, ile DC
odczytano i czy odczyt jest pełny.

### Co musi być inspekcjonowane

Zaawansowane zasady inspekcji na DC (edytor ustawień zabezpieczeń GPO,
[ZASADY-GRUPY.md, rozdział 10](ZASADY-GRUPY.md#10-ustawienia-zabezpieczeń-grupy-lokalne-prawa-zasady-kont-inspekcja-usługi)):

| Zdarzenia | Podkategoria inspekcji |
|---|---|
| 4624, 4625 | Logowanie (sukces, niepowodzenie) |
| 4768, 4771 | Usługa uwierzytelniania Kerberos (sukces, niepowodzenie) |
| 4769 (na życzenie) | Operacje biletów usługi Kerberos (sukces) |
| 4776 | Weryfikacja poświadczeń (sukces, niepowodzenie) |
| 4720, 4722–4726, 4740, 4767, 4781 | Zarządzanie kontami użytkowników (sukces; niepowodzenie dla nieudanych zmian i resetów hasła) |
| 4728, 4729, 4732, 4733, 4756, 4757 | Zarządzanie grupami zabezpieczeń (sukces) |
| 4746, 4747, 4751, 4752, 4761, 4762 | Zarządzanie grupami dystrybucyjnymi (sukces) |

Karta mówi, co widziała. Dla zdarzeń logowania: *zarejestrowane*, *prawdopodobnie nie jest inspekcjonowane* (tylko po
sprawdzeniu bez filtra konta, gdy dziennik obejmuje przedział) albo *nie wiadomo*. Dla zmian: *odczytano zdarzenie z tej
podkategorii* albo *nie da się stwierdzić, czy jest inspekcjonowana* – zmiany są rzadkie, więc cichy DC niczego nie dowodzi.
*Pokaż w modelu* otwiera model zasad grupy tego DC.

### Jak daleko wstecz sięga DC

DC trzyma dziennik *Zabezpieczenia* tylko tak długo, jak pozwalają rozmiar i tryb dziennika; na zapracowanym DC może to być
kilka godzin. Najstarsze zdarzenie każdego DC jest w sekcji *Zasięg i dostęp*, a ostrzeżenie pojawia się, gdy przedział
zaczyna się wcześniej. Dłuższa historia wymaga większego dziennika (zasady grupy) albo kolektora: gdy okno jest połączone z
usługą Sternik Watchdog, *Historia w Watchdogu* pokazuje zmiany obiektu, które usługa zachowała.

### Co nie zostawia zdarzenia i czego nie ma

- Zmiana grupy podstawowej i członkostwa usunięte razem z kontem nie zostawiają zdarzeń; dla zmiany członkostwa
  rejestrowana jest tylko grupa bezpośrednia, bez tego, co wynika z zagnieżdżenia.
- Logowanie z danymi z pamięci podręcznej nie pyta żadnego DC. Logowanie na stacji albo serwerze widać na DC jako bilet
  Kerberos lub sprawdzenie NTLM; jego 4624 jest w dzienniku tamtego komputera (można go przeczytać czytnikiem, rozdział 3).
- Zmiana jest rejestrowana tylko na DC, na którym ją wykonano (blokada także na emulatorze PDC, więc może być dwa razy),
  dlatego DC, którego nie udało się odczytać, może ją ukrywać.
- Zdarzenia dopasowywane po nazwie logowania (sprawdzenia NTLM, 4625, nieudane żądania biletu i bilety usług) są szukane po
  obecnej nazwie: po zmianie nazwy logowania te pod starą nie są czytane. 4776 nie podaje domeny, więc może się pojawić
  konto z innej domeny o tej samej nazwie.
- Dziennik porównuje te nazwy z uwzględnieniem wielkości liter, dlatego szukane są tylko niektóre zapisy: nazwa logowania
  tak jak w katalogu, samymi małymi literami, samymi wielkimi i z wielką pierwszą literą każdej części (`Jan.Kowalski`),
  a nazwa UPN tak jak w katalogu, małymi literami i z wielką pierwszą literą części przed `@`. Zdarzenie z nazwą wpisaną
  inaczej, np. `Jan.kowalski`, nie zostanie odczytane, więc pusta lista nie znaczy, że nikt nie próbował się logować pod
  tą nazwą.
- Nie w tym etapie: konta komputerów i usług, kontakty, zmiany nazw i przeniesienia obiektów oraz zmiany innych atrybutów,
  konta usunięte i DC innych domen lasu.

## 7. Co Sternik AD zapisuje na dysku

Nic z dzienników zdarzeń (zasada 1): zdarzenia, zasięgi, wyniki analiz, nazwy DNS i komunikaty są tylko w pamięci karty,
dopóki jest otwarta; dziennik diagnostyczny programu nie zawiera treści zdarzeń. Zapisywane są tylko zapisane zapytania
(rozdział 3). Pliki powstają wyłącznie tam, gdzie wskaże je operator (eksport CSV i HTML). Hasło okna jest tylko w
pamięci (zasada 2).

## 8. Ograniczenia i pilotaż

- Sprawdzone testami na fałszywych dziennikach (polskie konta i komputery, scenariusze blokad, rozpylania i
  zgadywania haseł) i testach interfejsu na Windows; odczyt z prawdziwych komputerów przez RPC i z plików `.evtx` –
  pilotaż na Windows Server AD (porównanie z LockoutStatus, EventCombMT i Podglądem zdarzeń).
- Odczyt tylko przez RPC; WinRM (zestawienia liczone na komputerze docelowym) – później.
- Historia konta i grup (rozdział 6) jest sprawdzona testami na fałszywych dziennikach, jeszcze nie w domenie: pilotaż
  na Windows Server AD musi potwierdzić rejestrowane formaty (konto i obszar w 4769, SID w nieudanym 4768, wielkość liter
  w nazwach w 4776 i 4625), które podkategorie są włączone domyślnie, czas i rozmiar odczytu na zapracowanym DC oraz to,
  że wystarcza grupa *Czytelnicy dziennika zdarzeń*.
- Kolejne analizy ścieżki E (Kerberos i RC4, NTLM i NTLMv1, podpisywanie LDAP, zasady grupy na komputerze, zdrowie DC,
  integralność inspekcji) – w następnych etapach (README, *Ścieżka E*).
