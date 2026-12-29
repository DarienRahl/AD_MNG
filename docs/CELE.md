[English](en/GOALS.md) · **Polski**

# Sternik AD – cele

Do czego służy projekt, po czym poznamy, że działa, i dokąd zmierza. To, co oznaczono jako **propozycję**, czeka na
decyzję właściciela; reszta powtarza to, co już mówią [README](../README.pl.md), opisy wydań i
[lista kontrolna pilotażu](PILOTAZ.md).

## Do czego służy i dla kogo

Sternik AD to konsola Windows do Active Directory: szybki, nowoczesny następca przystawki `dsa.msc` z edycją zbiorczą,
Koszem AD i monitorem zmian w katalogu. Jest dla osób, które na co dzień opiekują się domeną ze stacji roboczej
przyłączonej do domeny – administratorów, helpdesku i wszystkich, którzy muszą odpowiedzieć na pytania „kto ma jakie
uprawnienia” i „kto to zmienił”. Wszystko czyta na żywo z kontrolera domeny i nie wymaga instalatora, .NET ani RSAT.

## Cele produktu

| # | Cel | Znak, po którym to poznamy |
|---|---|---|
| 1 | Codzienna praca bez `dsa.msc` | scenariusze codziennej pracy z pilotażu (PILOTAZ.md, 3.1) dają ten sam wynik co narzędzie Microsoftu, a administratorzy z pilotażu przez tydzień nie otwierają przystawki |
| 2 | Wiele obiektów naraz, bez obaw | każda zmiana ma podgląd, walidację, zapis w audycie i cofnięcie; nie istnieje ścieżka zapisu poza planem zmian |
| 3 | Szybko przy dużym katalogu, bez blokowania | listy dziesiątek tysięcy obiektów działają płynnie, a każdy długi odczyt da się anulować; budżety mierzymy w CI ([odnowa interfejsu, rozdział 7](dev/v-interface-renewal.md#7-accessibility-keyboard-and-performance-budgets)) |
| 4 | Pokazać to, czego przystawka nie pokazuje | stan kont, uprawnienia, komputery, zasady grupy, AD CS i dzienniki zdarzeń odpowiadają na swoje pytania z danych na żywo; części 3.2–3.5 pilotażu zgadzają się z narzędziami Microsoftu |
| 5 | Wiedzieć, kto co zmienił | w pilotażu na kontrolerach domeny Windows Server Sternik Watchdog wskazuje, kto i skąd wprowadził zmianę, a powiadomienie dociera |
| 6 | Łatwa obsługa i nauka (ścieżka V) | każdą funkcję da się znaleźć po nazwie, każda strona sama się objaśnia, wynik działania widać zawsze w tym samym miejscu – miary G1–G7 [odnowy interfejsu](dev/v-interface-renewal.md#1-goals-and-measures) |
| 7 | Bezpieczne wdrożenie | nic z katalogu nie zostaje na stacji roboczej, żadne hasło nie jest zapisywane, kod jest otwarty (Apache-2.0), wydania są podpisane i mają sumy kontrolne |

## Zasady, od których nie ma wyjątków

1. **Nic z katalogu nie zostaje na stacji roboczej.** To, co widać, zostało przed chwilą odczytane z kontrolera domeny
   i żyje tylko w pamięci. Na dysku są ustawienia, diagnostyka bez wartości z katalogu i pliki, które operator sam
   eksportuje. (Usługa Watchdog przechowuje to, co monitoruje – na własnym serwerze, według własnych zasad.)
2. **Hasła nigdy nie są zapisywane ani logowane.**
3. **Wszystko, co wpisano, jest escapowane**, zanim trafi do filtra LDAP albo nazwy wyróżniającej.
4. **Jedno okno rozmawia z jednym kontrolerem domeny** – przy odczycie i przy zapisie.
5. **Każda zmiana przechodzi przez plan zmian** – podgląd, walidacja, audyt, cofnięcie – pojedyncza edycja także.
6. **Okno nigdy się nie zawiesza.** Każde wywołanie katalogu działa w tle i da się je anulować.

Dokładne brzmienie, z nielicznymi wyjątkami, jest w [notatkach dla deweloperów](../CLAUDE.md) (po angielsku).

## Czym nie jest

- Nie jest kopią, pamięcią podręczną ani archiwum katalogu i nie działa offline.
- Nie jest usługą ani harmonogramem: zamknięty program nic nie robi. Stałe monitorowanie to osobna usługa
  Sternik Watchdog.
- Nie jest aplikacją webową ani składnikiem serwerowym w domenie.
- Nie zmienia AD po cichu: nie ma zapisu bez podglądu.
- Nie jest kolektorem logów: analizy dzienników zdarzeń czytają na żądanie i niczego nie przechowują.
- Nie jest produktem Microsoftu i **nie przeszedł jeszcze pilotażu na produkcyjnym Windows AD**.

## Gdzie jesteśmy

Wersja **1.4.0**, dwudzieste czwarte wydanie. Po kolei: konsola (0.1.0), Sternik Watchdog (0.2.0) i jego usługa dla Linuksa
z pakietami Debiana (0.3.0), przegląd kont i wiadomości e-mail do użytkowników (0.4.0), uprawnienia kont i kilka domen
w osobnych oknach (0.5.0), komputery i zasady grupy w drzewie (0.6.0), Korespondencja przez Outlooka (0.7.0, 0.9.1),
edytor szablonów administracyjnych (0.8.0), „co dostanie komputer” (0.9.0), ustawienia zabezpieczeń GPO (0.10.0),
czytelność i diagnostyka GPO (0.11.0), dzienniki zdarzeń (0.12.0), stabilizacja i gotowość do pilotażu (0.13.0),
wyszukiwanie, kopiowanie i porządki w GPO (0.14.0), zakładanie wielu kont z Excela i przegląd AD CS tylko do odczytu
(0.15.0), odnowa interfejsu (etapy V1 i V2) i okno PowerShell z poleceniami odczytu (0.16.0), wydanie poprawkowe bez
nowych funkcji (0.16.1), przypisywanie kart RFID użytkownikom (0.17.0), a w wersji 1.0.0 tytuły okien z nazwą programu
zamiast nazwy przystawki Microsoftu, wyszukiwanie właściciela zeskanowanej karty (faza 3) i nowe okno ustawień (etap V5a
odnowy interfejsu, [USTAWIENIA.md](USTAWIENIA.md)). Wersja 1.0.0 wychodzi przed pilotażem i przed podpisywaniem kodu –
tak zdecydował właściciel 8 grudnia 2026; jedno i drugie to cele po wersji 1.0 (niżej). Wersja ze sklepu Microsoft Store
pojawi się po wersji 1.0.0, w osobnym wydaniu. Potem: 1.1.0 z oknem *Certyfikaty* (certyfikaty do podpisu dla wielu
osób i praca z urzędem certyfikacji) i 1.2.0 ze strefami i rekordami DNS, kolejnymi kreatorami i narzędziami do wielu
obiektów, raportami, historią z dzienników DC, naprawą szablonów certyfikatów i rzadszymi kartami właściwości, a
1.3.0 z atrybutami Exchange, usuwaniem kont po kwarantannie, analizą gotowości na utwardzenie, serwerami DHCP,
porównywaniem obiektów i jednostek organizacyjnych, delegowaniem kontroli, certyfikatami z pliku żądania i dla serwerów
oraz tworzeniem obiektów i resetem haseł w oknie PowerShell, i 1.4.0 z listą logowań na komputerze, licznikami
błędnych haseł z każdego kontrolera domeny, przekazywaniem kont z przeglądu do kreatora nieaktywnych kont, kolumną
właściciela w przeglądzie komputerów i ochroną nowych jednostek organizacyjnych przed przypadkowym usunięciem.

Na [roadmapie](../README.pl.md#-roadmapa) faza 0 jest zrobiona. Oznaczone 🟡 – zaimplementowane, czekają na pilotaż na
Windows Server AD – są fazy 1 i 2, zakładanie wielu kont, przypisywanie kart RFID i wyszukiwanie właściciela karty z
fazy 3, Kosz AD z fazy 4, delegowanie kontroli z fazy 6, ścieżki W, U, K i E, etapy P1, P2a + P4a i R1 oraz pierwsze
części P2b, P3 i R2, pierwsze części ścieżki N (DNS i DHCP), etapy V1, V2 i V5a odnowy interfejsu oraz etap S
(stabilizacja i gotowość do pilotażu). Wydania nie są jeszcze podpisane.

## Cele najbliższych wydań (propozycja)

Uzgodniona kolejność funkcji to **R1** (okno PowerShell, odczyty – wydane w 0.16.0) → **P2a + P4a** (okno Certyfikaty:
certyfikaty do podpisu dla wielu osób i praca z urzędem certyfikacji) → **N** (DNS i DHCP). Propozycja: wpleść między
nie etapy odnowy interfejsu ([ścieżka V](dev/v-interface-renewal.md#8-stages)), tak żeby każde nowe okno powstawało już
w nowym stylu i niczego nie trzeba było przerabiać dwa razy; wyjątkiem jest okno Certyfikaty, które decyzją właściciela
powstaje przed V3 (niżej):

| Kolejność | Funkcja | Odnowa interfejsu |
|---|---|---|
| 1 (wydane w 0.16.0) | – | V1 – wygląd: tokeny, nowe ikony, pierwsze animacje |
| 2 (wydane w 0.16.0) | R1 – okno PowerShell | V2 – wiersz stanu, przycisk akcji z anulowaniem |
| 3 (wydane w 1.1.0) | P2a + P4a – okno Certyfikaty, certyfikaty do podpisu dla wielu osób (pliki .pfx; .sig później) i praca z urzędem | – |
| 4 | – | V3 – szkielet strony: nagłówek, karta paska narzędzi, pasek listy |
| 5 | – | V4 – powłoka: pasek tytułu z wyszukiwaniem, obszary, strona startowa |
| 6 | N – DNS i DHCP, pierwszy etap | V5 – ustawienia jako karty, jeden styl okien dialogowych |
| 7 | – | V6 – duże okna (także okno Certyfikaty); V7 – audyt dostępności i wydajności |

Właściciel zdecydował 10 listopada 2026: aplikację WPF rozwijamy w miejscu (bez powłoki w WinUI 3 – zob. [decyzję
technologiczną](dev/v-interface-renewal.md#3-technology-decision-the-owners-decision)), drzewo zostaje główną nawigacją
z wąskim paskiem obszarów obok, a etap V1 idzie przed R1. Etapy V1, V2 i R1 weszły do wersji 0.16.0, a ich poprawki – do
0.16.1. Nikt ich jeszcze nie obejrzał na ekranie; sprawdzą je scenariusze I1–I8 i PW1–PW12 pilotażu. Właściciel
zdecydował 15 grudnia 2026, że najpierw powstanie osobne okno *Certyfikaty* z certyfikatami do podpisu dla wielu osób
(pliki .pfx i .sig) i pełną obsługą urzędu certyfikacji – etap P2a + P4a, w następnym większym wydaniu, przed V3. 25
grudnia 2026 zdecydował, że pierwsze wydanie tego okna wystawia tylko pliki `.pfx`, a pliki `.sig` przyjdą później, gdy
przekaże program, który je czyta, i opisze, jak działa
([projekt](dev/p-certificate-services.md#3-p2a--p4a--the-certificates-window-signing-certificates-for-many-people-and-work-with-the-ca-design));
okno powstanie w dzisiejszym stylu, a nowy wygląd dostanie w etapie V6 razem z innymi dużymi oknami. Etap P2a + P4a
wszedł do wersji 1.1.0; dalsza kolejność w tabeli pozostaje propozycją. Poza tą kolejnością przypisywanie kart RFID
użytkownikom (faza 3, [KARTY.md](KARTY.md)) weszło do wersji 0.17.0, a wyszukiwanie właściciela zeskanowanej karty
([KARTY.md, rozdział 11](KARTY.md#11-wyszukiwanie-właściciela-karty)) – do wersji 1.0.0. Z etapu V5 wysunięto przed V3 i
V4 część ustawień – V5a, okno ustawień jako karty z nowymi ustawieniami ([dev/v5-settings.md](dev/v5-settings.md));
weszła do wersji 1.0.0, a scenariusz I9 pilotażu sprawdzi ją na ekranie. Również poza tą kolejnością wersja ze sklepu
Microsoft Store – ten sam program jako pakiet MSIX, obok archiwum zip ([dev/microsoft-store.md](dev/microsoft-store.md))
– pojawi się po wersji 1.0.0, w osobnym wydaniu.

## Cele po wersji 1.0 (propozycja)

Do 8 grudnia 2026 tych pięć punktów stanowiło proponowaną drogę do wersji 1.0. Właściciel zdecydował tego dnia, że
wersja 1.0.0 na nie nie czeka, także na podpisywanie kodu; są proponowanymi celami wydań po niej:

1. **Pilotaż jest zakończony** na Windows Server AD według [PILOTAZ.md](PILOTAZ.md): tabela wyników jest wypełniona,
   nie ma otwartej blokującej różnicy względem narzędzi Microsoftu, a fazy 1 i 2 zmieniają status z 🟡 na ✅.
2. **Pakiety są podpisane.** Podpisywanie kodu przez SignPath Foundation jest w przygotowaniu
   ([Code signing policy](../README.pl.md#-code-signing-policy)); dotychczasowe wydania, także 1.0.0, nie są podpisane.
3. **Jest instalator** obok archiwum zip – podpisany MSI z
   [fazy 7](../README.pl.md#faza-7--wdrożenie-i-dodatki-).
4. **Sternik Watchdog przeszedł swój pilotaż** na kontrolerach domeny Windows Server
   ([WATCHDOG-LINUX.md](WATCHDOG-LINUX.md)).
5. **Odnowa interfejsu doszła do powłoki** (V4): pasek tytułu z wyszukiwaniem, obszary programu i strona startowa
   ([ścieżka V](dev/v-interface-renewal.md#8-stages)).
