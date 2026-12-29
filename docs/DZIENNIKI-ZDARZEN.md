[English](en/EVENT-LOGS.md) · **Polski**

# Dzienniki zdarzeń w programie Sternik AD

Od ścieżki **E** Sternik AD czyta dzienniki zdarzeń kontrolerów domeny, serwerów i stacji oraz pliki `.evtx` – bez
Podglądu zdarzeń i bez instalowania czegokolwiek – i od razu je **analizuje**: **skąd blokada konta** (z przejściem
do komputera źródłowego), **nieudane logowania** (zgadywanie haseł, rozpylanie haseł, sprawdzanie istnienia kont,
sukces po serii niepowodzeń), **historia konta i grup** (zmiany i logowania użytkownika, zmiany członków grupy),
**logowania na komputerze** (kto się na nim logował, kiedy, jak i skąd) oraz
**gotowość na utwardzenie** (kto przestanie działać bez RC4, NTLMv1 lub niepodpisanego LDAP).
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
| *Narzędzia → Gotowość na utwardzenie…*, paleta `events.hardening` | karta **Gotowość na utwardzenie** (rozdział 8) |
| Menu kontekstowe użytkownika, zakładka *Konto* we właściwościach, *Przegląd kont* (konta zablokowane), paleta `events.lockout` | **Skąd blokada konta…** – karta **Skąd blokada konta – <konto>** (rozdział 4) |
| *Akcja*, menu kontekstowe użytkownika lub grupy, paleta `events.history` | **Historia z dzienników DC…** – karta **Historia z dzienników DC – <nazwa>** (rozdział 6) |
| Menu kontekstowe komputera, strona *Stan* we właściwościach, paleta `events.computer` | **Dziennik zdarzeń tego komputera** – czytnik ustawiony na ten komputer (uruchamianie Podglądu zdarzeń zostaje) |
| *Akcja → Komputer*, menu kontekstowe komputera, menu kontekstowe w *Przeglądzie komputerów*, paleta `events.computerLogons` | **Logowania na tym komputerze…** – karta **Logowania na komputerze <nazwa>** (rozdział 7) |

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
  Historia konta i grup potrzebuje więcej podkategorii (rozdział 6), logowania na komputerze – inspekcji na tym
  komputerze (rozdział 7), a gotowość na utwardzenie – dodatkowej inspekcji i ustawienia diagnostycznego (rozdział 8).

## 3. Czytnik – karta „Dzienniki zdarzeń”

- **Źródła:** wszystkie kontrolery domeny (emulator PDC wyróżniony), komputery wpisane pełną nazwą DNS albo wybrane z
  AD (*Wybierz z AD…*) i pliki `.evtx` (*Otwórz plik .evtx…*; plik czytany jest od najstarszych zdarzeń). Gdy nie da się
  odczytać listy kontrolerów domeny z partycji konfiguracji, jako kontroler domeny na liście jest tylko kontroler okna
  (inne można dodać po pełnej nazwie DNS). Karta mówi o tym nad źródłami; gdy ten kontroler zostanie przeszukany, wiersz
  stanu i eksporty podają, co odczytano, i niczego nie twierdzą o innych kontrolerach domeny.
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

**Gdy nie da się odczytać listy kontrolerów domeny**, o stan konta zapytany zostaje tylko kontroler okna, a dzienniki
czytane są z niego i z kontrolera, na którym zapisano blokadę. Podsumowanie, uwagi i eksporty podają zapytane kontrolery i
nigdy nie mówią, że konto nie jest zablokowane albo nie ma źródeł prób gdzie indziej.

**Liczniki wielu kont naraz** są w *Przeglądzie kont* (*Narzędzia → Przegląd kont…*): na liście *Zablokowane teraz* przycisk
**Próby z błędnym hasłem (wszystkie DC)** odczytuje `badPwdCount` i `badPasswordTime` zaznaczonych kont (bez zaznaczenia –
całej listy) z każdego kontrolera domeny. Kolumna *Błędne hasła (na DC)* wymienia kontrolery z licznikiem
(`dc01…: 5; dc02…: 2`), a także te, które nie mają konta albo nie odpowiedziały; *Ostatnie błędne hasło* to najnowsza próba z
nazwą kontrolera. Liczników się nie sumuje, bo emulator PDC liczy też próby przekazane przez inne DC. Udane logowanie zeruje
licznik kontrolera, ale zostawia czas ostatniego błędnego hasła. Bez prawa odczytu tych atrybutów kontroler wygląda, jakby
nie liczył żadnej próby. Gdy nie da się odczytać listy kontrolerów domeny, zapytany zostaje tylko kontroler okna i obie
kolumny to mówią. Odczyt trwa tylko na żądanie, *Zatrzymaj* zostawia listę bez zmian, a odblokowanie konta usuwa jego
wartości. Konto, które zmieni się, zanim kontrolery odpowiedzą, nie dostaje wartości z tego odczytu; pasek stanu podaje, ile
takich kont jest, i można odczytać ponownie. Kolumny trafiają do eksportu CSV.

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
NAT, VPN i serwery pośredniczące łączą wielu użytkowników pod jednym adresem, a nazwę stacji w 4776 podaje klient. Gdy
nie da się odczytać listy kontrolerów domeny, czytany jest tylko kontroler okna: podsumowanie, uwagi i eksporty to mówią,
a pusta lista nie znaczy, że ataku nie było.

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
odczytano i czy odczyt jest pełny. Gdy nie da się odczytać listy kontrolerów domeny, czytany jest tylko kontroler okna:
karta podaje jego nazwę zamiast liczby i niczego nie twierdzi o pozostałych.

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

## 7. Logowania na komputerze

**Logowania na tym komputerze…** odpowiada, *kto się logował na tym komputerze, kiedy, jak i skąd*, z dzienników samego
komputera. Tylko czyta: nie ma planu zmian i nic w AD się nie zmienia. Te same logowania od strony kontrolerów domeny
pokazuje historia konta (rozdział 6).

**Gdzie:** *Akcja → Komputer → Logowania na tym komputerze…*, to samo miejsce w menu kontekstowym komputera na liście, menu
kontekstowe komputera w *Przeglądzie komputerów* i paleta poleceń (`events.computerLogons`). Bierze jeden zaznaczony
komputer, a gdy go brak, pozwala wybrać z AD. Jedna karta na komputer; czyta po otwarciu, a *Sprawdź* (albo F5) czyta od
nowa. Komputer musi mieć w AD pełną nazwę DNS; bez niej nic nie jest czytane i karta to mówi.

**Przedział:** *Ostatnia godzina*, *Ostatnie 24 godziny*, *Ostatnie 7 dni* (domyślnie – sesja często zaczyna się na kilka
dni przed pytaniem) albo *Własny* (dzień *Do* czytany w całości).

### Co jest na liście

Jeden wiersz to jedna **sesja**, od najnowszej:

| Kolumna | Co pokazuje |
|---|---|
| Konto | `DOMENA\nazwa`; przy koncie lokalnym domeną jest nazwa komputera |
| Rodzaj | przy komputerze, pulpit zdalny, poświadczenia z pamięci podręcznej, uruchom jako, logowanie przez program, nieznany |
| Początek, Koniec | czas lokalny. Początek, którego dzienniki nie mają, to *przed przedziałem albo niezapisany*; koniec ustalony przez ponowne uruchomienie albo ponownie użyty identyfikator to *najpóźniej …* |
| Stan | wylogowanie zapisane, zakończona przez ponowne uruchomienie, identyfikator użyty ponownie albo **brak zapisanego wylogowania**; także *ekran zablokowany* i *rozłączona* |
| Klient | adres klienta (i nazwa, gdy podało ją ponowne połączenie); *lokalnie* przy komputerze |
| Źródło | dziennik Zabezpieczenia, dziennik pulpitu zdalnego albo oba |
| Identyfikator logowania | tak jak w dzienniku (administrator z UAC ma dwa) |

- Sesja, której początku dzienniki nie mają, ma rodzaj *nieznany*, chyba że jej wylogowanie mówi o pulpicie zdalnym albo
  o poświadczeniach z pamięci podręcznej lub pokazuje ją dziennik pulpitu zdalnego: wylogowanie interaktywne zapisują
  także *uruchom jako* i logowanie przez program.
- *Brak zapisanego wylogowania* nie oznacza, że konto jest nadal zalogowane: dziennik może być niepełny albo komputer
  wyłączono. Kto jest zalogowany teraz, pokazują **Zdalne akcje**.
- *Tylko bez zapisanego wylogowania* i **Ctrl+F** zawężają listę. *Właściwości konta* (albo Enter) otwierają konto
  znalezione w AD po SID. Sesja widziana tylko w dzienniku pulpitu zdalnego nie ma SID i jest szukana po nazwie, tylko
  w domenie okna. Konta lokalnego nie da się znaleźć i karta to mówi.
- *Dziennik zdarzeń tego komputera* otwiera czytnik (rozdział 3) na tym komputerze. *Eksportuj do CSV…* zapisuje pokazane
  wiersze, z przedziałem i tym, czego nie odczytano, do wskazanego pliku; pierwszy wiersz mówi, że zawiera dane osobowe.

### Co jest czytane

| Przebieg | Dziennik | Zdarzenia |
|---|---|---|
| 1 | *Zabezpieczenia* | 4624 i 4634 z typami logowania 2, 10 i 11; 4647, 4778, 4779, 4800, 4801, 4608, 1100 |
| 2 | *Microsoft-Windows-TerminalServices-LocalSessionManager/Operational* | 21, 23, 24, 25 |

4608 (uruchamianie systemu) i 1100 (zatrzymanie usługi dziennika zdarzeń) nie są sesjami: kończą sesję, która była otwarta
przed ponownym uruchomieniem. Zdarzenia dopasowuje identyfikator logowania w dzienniku Zabezpieczenia i identyfikator
sesji w dzienniku pulpitu zdalnego, a sesja znaleziona w obu dziennikach to jeden wiersz, gdy zgadzają się konto i rodzaj,
a początki różnią się najwyżej o 30 sekund (bez początków porównywane są końce, a bez jednego i drugiego – ostatnie
rozłączenie albo ponowne połączenie). Konta samego systemu (SYSTEM, konta usług, menedżer okien i sterownik
czcionek) są pomijane.

Każdy dziennik ma w karcie *Zasięg i inspekcja* własny zasięg i błąd. Dziennik, którego nie da się odczytać, nie ukrywa
drugiego; gdy nie da się połączyć z komputerem, drugi nie jest czytany. *Zatrzymaj* zostawia to, co odczytano, i mówi, że
to część. Każdy z dzienników trzyma najwyżej 50 000 zdarzeń; gdy było ich więcej, mówi o tym uwaga. Pusta lista nigdy nie
znaczy, że nikt się nie logował: mówi, które dzienniki odczytano i czy odczyt jest pełny.

**Nie ma:** logowań sieciowych, wsadowych i usług (typy 3, 4, 5, 8, 9), odblokowań (7, 13), pulpitu zdalnego z
poświadczeń w pamięci podręcznej (12), nieudanych logowań (rozdział 5) ani wielu komputerów naraz. Nie ma też nazw DNS
adresów klientów, eksportu do HTML ani wejścia ze strony *Stan* komputera.

### Co komputer musi inspekcjonować

| Zdarzenia | Podkategoria inspekcji na tym komputerze |
|---|---|
| 4624 | Logowanie (sukces) |
| 4634, 4647 | Wylogowywanie (sukces) |
| 4778, 4779, 4800, 4801 | Inne zdarzenia logowania/wylogowywania (sukces) – **domyślnie wyłączona** |
| 4608 | Zmiany stanu zabezpieczeń (sukces) |
| 1100, dziennik pulpitu zdalnego | bez ustawień inspekcji |

Dla 4624 i 4634 karta mówi *zarejestrowane*, *prawdopodobnie nie jest inspekcjonowane* (tylko po sprawdzeniu bez filtra,
gdy dziennik obejmuje przedział) albo *nie wiadomo*. Zdarzenia blokady ekranu i ponownego połączenia są rzadkie, więc mówi
tylko, że któreś odczytano, albo że nie da się tego stwierdzić. *Pokaż w modelu* otwiera model zasad grupy komputera.
Zasady inspekcji ustawia się w edytorze ustawień zabezpieczeń GPO
([ZASADY-GRUPY.md, rozdział 10](ZASADY-GRUPY.md#10-ustawienia-zabezpieczeń-grupy-lokalne-prawa-zasady-kont-inspekcja-usługi)).

### Czego potrzebuje odczyt

Włączonego komputera; konta operatora w jego lokalnej grupie *Czytelnicy dziennika zdarzeń* albo *Administratorzy*; grupy
reguł zapory *Zdalne zarządzanie dziennikiem zdarzeń*, w systemach klienckich domyślnie wyłączonej (rozdział 2). Dziennik
sięga wstecz tak daleko, jak pozwala jego rozmiar: wiersze zasięgu pokazują najstarsze zdarzenie i ostrzegają, gdy
przedział zaczyna się wcześniej.

## 8. Gotowość na utwardzenie

**Gotowość na utwardzenie** odpowiada, *kto przestanie działać*, gdy wyłączysz RC4 i DES, NTLMv1 (albo NTLM) lub LDAP bez
podpisywania i z jawnym hasłem. Czyta dzienniki **wszystkich kontrolerów domeny** okna z wybranego przedziału oraz konta w
AD przez kontroler domeny okna. Niczego nie zmienia: proponowane poprawki to tylko tekst.

**Gdzie:** *Narzędzia → Gotowość na utwardzenie…*, paleta `events.hardening`. Jedna karta na okno i nie czyta sama:
wybierz przedział (*Ostatnia godzina*, *Ostatnie 24 godziny* – domyślnie, *Ostatnie 7 dni*, *Własny*) i co sprawdzić
(*Kerberos: DES i RC4*, *NTLM i NTLMv1*, *LDAP bez podpisywania*), potem naciśnij **Sprawdź**. Każdy krok pokazuje swój
wynik, gdy się skończy; *Zatrzymaj* zostawia to, co odczytano, i mówi, że to część. Odczyt 7 dni na zapracowanym DC może
trwać długo.

### Co pokazuje karta

| Zakładka | Tabela | Jeden wiersz to |
|---|---|---|
| Kerberos | **Bilety** | konto, usługa, adres źródłowy, TGT (4768) albo bilet usługi (4769), gdzie był słaby typ (bilet, klucz sesji, wstępne uwierzytelnianie, odmowa), typ |
| Kerberos | **Konta** | konto: rodzaj, powody, ustawione typy szyfrowania, data ustawienia hasła, ostatnie logowanie, czy wymieniają je bilety |
| NTLM | **NTLM** | konto, stacja, adres, wersja, zdarzenie (4624 albo 4776) |
| LDAP | **Klienci LDAP** | adres klienta, tożsamość, rodzaj powiązania (2889) |
| LDAP | **LDAP według kontrolerów domeny** | DC: podpisywanie niewymagane (2886), powiązania z ostatniego podsumowania (2887), odrzucone powiązania (2888), czy klienci są zapisywani |
| Kontrolery domeny | **Kontrolery domeny** | DC i dziennik: stan, odczytane zdarzenia, zasięg, ostrzeżenie, błąd; niżej: czy widać, że każdy DC rejestruje potrzebne zdarzenia (*zarejestrowane*, *prawdopodobnie nie jest inspekcjonowane*, *nie wiadomo*) |

- Zdarzenia są **zliczane** w miarę napływania i żadne nie jest przechowywane, więc zapracowany DC nie wypchnie jedynego
  zdarzenia jakiegoś konta. Tabela mieści najwyżej 20 000 wierszy; zdarzenia dalszych wierszy są zliczane i mówi o tym
  uwaga.
- **Konta** (odczytane z AD: włączeni użytkownicy i komputery oraz krbtgt): *tylko DES*, *AES niedozwolony* (atrybut
  `msDS-SupportedEncryptionTypes` wymienia DES lub RC4, a żadnego AES), *hasło starsze niż klucze AES* (ustawione przed
  utworzeniem grupy *Read-only Domain Controllers* – to reguła praktyczna, konto *prawdopodobnie* nie ma klucza AES).
  Nieustawiony atrybut **nie** jest powodem: co wtedy dopuszcza DC, zależy od jego aktualizacji i ustawień. Lista mieści
  najwyżej 5000 kont; do 200 dalszych kont wymienionych w biletach jest wyszukiwanych, aby pokazać ich ustawienia.
- **Proponowana poprawka** zaznaczonego wiersza widocznej tabeli: zmienić hasło, włączyć AES, znaleźć klienta ze starym
  plikiem keytab, odrzucać LM i NTLM, przełączyć aplikację na LDAPS albo podpisywanie SASL. Nic nie jest stosowane.
- *Właściwości konta* (a dla biletu także *Właściwości konta usługi*) albo Enter otwiera konto. *Pokaż w modelu* otwiera
  model zasad grupy DC obok kontrolera, który nie wymaga podpisywania albo prawdopodobnie nie inspekcjonuje zdarzenia.
- **Ctrl+F** zawęża pięć tabel wyników; **Eksportuj do CSV…** zapisuje widoczną tabelę (z wierszami przepuszczonymi przez
  wyszukiwanie) do wskazanego pliku, z uwagą, że zawiera dane osobowe.

### Co musi być rejestrowane

Na **każdym** kontrolerze domeny. Karta mówi, co widziała, czego nie da się stwierdzić i – tylko po sprawdzeniu bez filtra
w dzienniku obejmującym przedział – co *prawdopodobnie nie jest inspekcjonowane*. Niczego nie przestawia.

| Część | Zdarzenia | Czego trzeba |
|---|---|---|
| Kerberos | 4768, 4769 | *Usługa uwierzytelniania Kerberos* i *Operacje biletów usługi Kerberos*, sukces **i** niepowodzenie (odmowa z braku wspólnego typu to niepowodzenie) |
| NTLM | 4624 | *Logowanie*, sukces |
| NTLM | 4776 | *Weryfikacja poświadczeń*, sukces |
| Klienci LDAP | 2889 (*Usługa katalogowa*) | ustawienie diagnostyczne **`16 LDAP Interface Events` = 2** albo więcej (`HKLM\SYSTEM\CurrentControlSet\Services\NTDS\Diagnostics`) |
| Podsumowania LDAP | 2886, 2887, 2888 | DC zapisuje je sam, mniej więcej raz na dobę; czytane są co najmniej od 25 godzin przed końcem przedziału |

Zasady inspekcji ustawia się w edytorze ustawień zabezpieczeń GPO
([ZASADY-GRUPY.md, rozdział 10](ZASADY-GRUPY.md#10-ustawienia-zabezpieczeń-grupy-lokalne-prawa-zasady-kont-inspekcja-usługi)).
Sternik AD nie podnosi poziomu diagnostyki na DC: ustaw go samodzielnie na pewien czas, sprawdź, a potem przywróć
poprzedni (dziennik *Usługa katalogowa* szybko wtedy rośnie).

### Jak czytać wynik

- **Kerberos.** Typ *biletu* zależy od kluczy usługi (dla TGT: krbtgt), typ *wstępnego uwierzytelniania* od kluczy
  logującego się konta, a typ *klucza sesji* może wynikać z klienta lub z usługi. Typy klucza sesji i wstępnego
  uwierzytelniania widać tylko tam, gdzie DC je zapisuje (nowsza postać 4768 i 4769). Wiersz z *odmową* (status `0xE`) już
  teraz nie działa.
- **NTLM.** 4624 na DC to logowanie **na tym DC** i tylko w nim jest wersja NTLM. 4776 obejmuje sprawdzenia NTLM kont
  domeny dla dowolnego serwera, ale **nie ma w nim wersji**. Pusta lista NTLMv1 **nie** oznacza więc, że nikt nie używa
  NTLMv1. `ANONYMOUS LOGON` często pojawia się jako NTLM V1, choć nie jest używane hasło NTLMv1; jest liczone osobno i nie
  trafia na listę.
- **LDAP.** 2889 jest zapisywane tylko przy `16 LDAP Interface Events` równym co najmniej 2. 2887 liczy 24 godziny przed
  sobą: z liczbą większą od zera i bez 2889, choć odczyt obejmuje te godziny w całości, oznacza, że powiązania występują,
  ale ich klienci nie są zapisywani. Gdy przedział ich nie obejmuje (tak jest przy *Ostatniej godzinie* i zwykle przy
  domyślnych 24 godzinach), karta mówi tylko, że w przedziale nie ma 2889 – wybierz wtedy *Ostatnie 7 dni*. Brak
  jakiegokolwiek zdarzenia oznacza, że nie da się tego stwierdzić.
- **Pusta tabela nigdy nie znaczy, że nic nie jest używane.** Gdy nie odczytano żadnego DC, mówi, że nic nie można
  stwierdzić; gdy brakuje DC, dziennik nie obejmuje przedziału, odczyt zatrzymano, pominięto wiersze albo nie ma dowodu, że
  inspekcja działa, mówi, że odczyt jest niepełny.
- **Lista kontrolerów domeny.** Gdy nie da się jej odczytać z partycji konfiguracji, sprawdzany jest tylko kontroler domeny
  okna; karta mówi to w uwadze i w wierszu stanu i niczego nie twierdzi o pozostałych.

### Czego nie czyta

Dzienników serwerów członkowskich i stacji roboczych (logowania NTLM na nich widać tylko tam), dziennika
*NTLM/Operational* (8001–8004 i nowsza inspekcja NTLM), zdarzeń KDC z dziennika *System* dodanych przez aktualizacje
wycofujące RC4, powiązania kanału LDAP (3039–3041, 3074, 3075), kont zaufań ani innych domen lasu. Zdarzenia stojące za
wierszem, zapisane wyniki, eksport HTML, sprawdzenie zasad inspekcji DC z modelu zasad grupy przed odczytem i stosowanie
poprawki – później.

## 9. Co Sternik AD zapisuje na dysku

Nic z dzienników zdarzeń (zasada 1): zdarzenia, zasięgi, wyniki analiz, nazwy DNS i komunikaty są tylko w pamięci karty,
dopóki jest otwarta; dziennik diagnostyczny programu nie zawiera treści zdarzeń. Zapisywane są tylko zapisane zapytania
(rozdział 3). Pliki powstają wyłącznie tam, gdzie wskaże je operator (eksport CSV i HTML). Hasło okna jest tylko w
pamięci (zasada 2).

## 10. Ograniczenia i pilotaż

- Sprawdzone testami na fałszywych dziennikach (polskie konta i komputery, scenariusze blokad, rozpylania i
  zgadywania haseł) i testach interfejsu na Windows; odczyt z prawdziwych komputerów przez RPC i z plików `.evtx` –
  pilotaż na Windows Server AD (porównanie z LockoutStatus, EventCombMT i Podglądem zdarzeń).
- Odczyt tylko przez RPC; WinRM (zestawienia liczone na komputerze docelowym) – później.
- Historia konta i grup (rozdział 6) jest sprawdzona testami na fałszywych dziennikach, jeszcze nie w domenie: pilotaż
  na Windows Server AD musi potwierdzić rejestrowane formaty (konto i obszar w 4769, SID w nieudanym 4768, wielkość liter
  w nazwach w 4776 i 4625), które podkategorie są włączone domyślnie, czas i rozmiar odczytu na zapracowanym DC oraz to,
  że wystarcza grupa *Czytelnicy dziennika zdarzeń*.
- Logowania na komputerze (rozdział 7) są sprawdzone tylko testami na fałszywych dziennikach i fałszywym katalogu:
  **żaden komputer z Windows nie został odczytany**. Pilotaż musi potwierdzić nazwy i wartości pól 4624, 4634, 4647, 4778,
  4779, 4800 i 4801 oraz dziennika pulpitu zdalnego, kolejność dwóch wylogowań administratora z UAC, co zapisuje ponowne
  połączenie pulpitu zdalnego, czy 30 sekund wystarcza do połączenia dwóch dzienników, czy *Czytelnicy dziennika zdarzeń*
  mogą czytać dziennik pulpitu zdalnego i ile trwa odczyt tygodnia z zapracowanego komputera.
- Gotowość na utwardzenie (rozdział 8) jest sprawdzona testami na fałszywych dziennikach i fałszywym katalogu, jeszcze nie
  w domenie: pilotaż na Windows Server AD musi potwierdzić nazwy i wartości nowszych pól klucza sesji i wstępnego
  uwierzytelniania w 4768 i 4769, kolejność wartości w 2886–2889, które podkategorie inspekcji są włączone domyślnie, czy
  *Czytelnicy dziennika zdarzeń* mogą czytać dziennik *Usługa katalogowa*, czas odczytu na zapracowanym DC oraz to, że data
  utworzenia grupy *Read-only Domain Controllers* wyznacza początek kluczy AES.
- Kolejne analizy ścieżki E (powiązanie kanału LDAP, zasady grupy na komputerze, zdrowie DC, integralność inspekcji) – w
  następnych etapach (README, *Ścieżka E*).
