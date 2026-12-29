<div align="center">

[English](README.md) · **Polski**

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="docs/assets/banner-dark.svg">
  <source media="(prefers-color-scheme: light)" srcset="docs/assets/banner-light.svg">
  <img alt="Sternik AD – nowoczesna konsola Active Directory" src="docs/assets/banner-light.svg" width="100%">
</picture>

**Sternik AD** – szybki, nowoczesny następca przystawki `dsa.msc`, z edycją zbiorczą, Koszem AD i monitorem zmian w katalogu

[![CI](https://github.com/DarienRahl/AD_MNG/actions/workflows/ci.yml/badge.svg)](https://github.com/DarienRahl/AD_MNG/actions/workflows/ci.yml)
[![Wersja](https://img.shields.io/badge/wersja-1.3.0-2ea44f)](https://github.com/DarienRahl/AD_MNG/releases)
[![Pobrania](https://img.shields.io/github/downloads/DarienRahl/AD_MNG/total?label=pobrania&color=2ea44f)](https://github.com/DarienRahl/AD_MNG/releases)
![.NET 10](https://img.shields.io/badge/.NET-10-512BD4?logo=dotnet&logoColor=white)
![WPF Fluent](https://img.shields.io/badge/WPF-Fluent-0078D4)
![Windows](https://img.shields.io/badge/Windows-10%20%7C%2011%20%7C%20Server%202019%2B-0078D4)
![LDAP](https://img.shields.io/badge/LDAP-S.DS.Protocols-57606a)
![Interfejs](https://img.shields.io/badge/interfejs-PL%20%7C%20EN-dc143c)
[![Licencja](https://img.shields.io/badge/licencja-Apache--2.0-blue)](LICENSE)

**[Funkcje](#-funkcje)** · **[Zrzuty ekranu](#-zrzuty-ekranu)** · **[Roadmapa](#-roadmapa)** ·
**[Pobierz](#-pobierz-i-uruchom)** · **[Budowanie](#-budowanie-i-testy)** · **[Dokumentacja](#-dokumentacja)** ·
**[Licencja](#-licencja)** · **[Code signing policy](#-code-signing-policy)**

</div>

> [!WARNING]
> **Przed pilotażem.** Fazy 1 (codzienna praca zamiast ADUC) i 2 (edycja zbiorcza) z [roadmapy](#-roadmapa) są
> zaimplementowane, podobnie jak zakładanie wielu kont, przypisywanie kart RFID i wyszukiwanie właściciela karty
> z fazy 3, Kosz AD z fazy 4, pierwsze etapy ścieżek równoległych – przegląd kont i wiadomości (U), komputery i zasady
> grupy (K), dzienniki zdarzeń (E), przegląd AD CS (P1), okno PowerShell (R1) i odnowa interfejsu (V1–V2 oraz okno
> ustawień, V5a) – oraz usługa Sternik Watchdog. Aplikacja jest testowana automatycznie (testy jednostkowe, testy UI na
> Windows, testy integracyjne na kontrolerze Samba AD), ale **nie przeszła jeszcze pilotażu na produkcyjnym Windows
> AD** – zacznijcie od domeny testowej lub konta z ograniczonymi uprawnieniami.

## ✨ Funkcje

Sternik AD to konsola Windows dla administratorów lokalnej usługi Active Directory. Zastępuje przystawkę **Użytkownicy
i komputery usługi Active Directory** (`dsa.msc`) szybką, nowoczesną aplikacją – i łączy w niej zadania, do których dziś
potrzeba kilku osobnych narzędzi: zmiany wielu obiektów naraz, zakładanie kont z arkusza, przywracanie usuniętych
obiektów, przegląd kont i uprawnień, zasady grupy, usługi certyfikatów (AD CS), dzienniki zdarzeń, PowerShell
i wiadomości do użytkowników. Osobna usługa, **Sternik Watchdog**, całą dobę zapisuje każdą zmianę w katalogu.

<table>
  <tr>
    <td width="33%" valign="top"><b>🗂 Codzienna administracja</b><br>Drzewo domeny, szybkie listy bez limitu 2000 obiektów, wyszukiwanie w trakcie pisania, znajome karty właściwości i akcje helpdesku.</td>
    <td width="33%" valign="top"><b>🧰 Edycja zbiorcza</b><br>Zmiana setek użytkowników, komputerów, grup lub kontaktów naraz – z podglądem przed → po, walidacją, raportem i cofaniem.</td>
    <td width="33%" valign="top"><b>♻ Kosz AD</b><br>Przeglądanie i przywracanie usuniętych obiektów – pojedynczych albo całych poddrzew OU – bez ADAC i PowerShella.</td>
  </tr>
  <tr>
    <td width="33%" valign="top"><b>🔐 Przegląd kont i uprawnień</b><br>Konta zablokowane, z wygasającym hasłem i nieaktywne w jednym przebiegu; każde konto z większymi prawami niż zwykły użytkownik i skąd te prawa pochodzą.</td>
    <td width="33%" valign="top"><b>🖥 Komputery i zasady grupy</b><br>Inwentaryzacja komputerów i zdalne akcje; tworzenie i łączenie GPO, ustawienia z najnowszych szablonów ADMX, wyszukiwanie ustawienia we wszystkich GPO, podgląd „co dostanie komputer”.</td>
    <td width="33%" valign="top"><b>📋 Dzienniki zdarzeń</b><br>Kto blokuje konto i skąd, nieudane logowania i rozpylanie haseł oraz co działo się z kontem lub grupą – ze wszystkich kontrolerów domeny naraz.</td>
  </tr>
  <tr>
    <td width="33%" valign="top"><b>✉ Wiadomości do użytkowników</b><br>E-maile z szablonów z danymi konta („hasło wygasa …”) przez SMTP, usługę Watchdog albo klasycznego Outlooka.</td>
    <td width="33%" valign="top"><b>🛡 Sternik Watchdog</b><br>Całodobowy monitor zmian na Linuksie: co się zmieniło (stara → nowa wartość), kto i z którego komputera – z powiadomieniami e-mail, w Teams lub webhookiem.</td>
    <td width="33%" valign="top"><b>🔒 Bezpieczeństwo od podstaw</b><br>Kerberos z podpisywaniem i szyfrowaniem, jeden DC na sesję, zero danych katalogu na dysku, bez telemetrii, każda zmiana przez plan do przejrzenia.</td>
  </tr>
  <tr>
    <td width="33%" valign="top"><b>👥 Konta z Excela</b><br>Arkusz z kadr wklejony do kreatora: użytkownicy, kontakty, grupy lub komputery z nazwami z reguł i licznikiem (kd201…), każdy wiersz sprawdzony przed zapisem, najpierw jedno konto na próbę, cofnięcie.</td>
    <td width="33%" valign="top"><b>🏛 Usługi certyfikatów</b><br>PKI lasu tylko do odczytu: urzędy, szablony i to, kto naprawdę może się zarejestrować, zdrowie jak w pkiview.msc, przegląd bezpieczeństwa ESC z naprawą uwag o szablonach przez plan zmian, gotowość na silne mapowanie.</td>
    <td width="33%" valign="top"><b>⌨ Okno PowerShell</b><br>PowerShell 7 przy oknie połączenia: polecenia odczytu na tym samym DC i koncie, zmiany, nowe obiekty i resety haseł zbierane w planie do podglądu, bez historii na dysku.</td>
  </tr>
</table>

### Jak to działa

```mermaid
flowchart LR
    subgraph WS["Stacja administratora (Windows)"]
        APP["Sternik AD<br/>WPF · .NET 10"]
    end
    subgraph AD["Active Directory"]
        DC["Kontrolery domeny"]
        PC["Serwery i stacje robocze"]
    end
    subgraph SRV["Serwer Debian (opcjonalnie)"]
        WEC["OpenWEC<br/>odbiornik zdarzeń"]
        WD["Sternik Watchdog<br/>monitor zmian"]
    end
    APP -->|"LDAP · Kerberos, podpisane i szyfrowane"| DC
    APP -.->|"WinRM, dzienniki zdarzeń – na żądanie"| PC
    DC -->|"Windows Event Forwarding"| WEC
    WEC --> WD
    WD -->|"LDAP, tylko odczyt"| DC
    APP -->|"HTTPS · Kerberos"| WD
    WD -->|"e-mail · Teams · webhook"| ALERT["Alerty i raporty"]
```

- **Sternik AD** pracuje tylko na danych na żywo: każde okno rozmawia z jednym kontrolerem domeny z Twoimi
  poświadczeniami i trzyma dane katalogu w pamięci tylko wtedy, gdy są wyświetlane. Każda zmiana przechodzi przez plan
  zmian, który widzisz przed wykonaniem.
- **Sternik Watchdog** jest opcjonalny. Jako jedyny element przechowuje dane – historię zmian – we własnym, chronionym
  folderze na serwerze.

### 🗂 Codzienna administracja

- ⚡ **Płynność zamiast przystawki MMC** – zapytania LDAP asynchroniczne i strumieniowane stronami, pobierane są tylko
  potrzebne atrybuty, brak limitu 2000 obiektów w folderze, wirtualizowane listy, karty (Ctrl+T), paleta poleceń
  (Ctrl+K), listy odświeżane na żywo przez powiadomienia LDAP – zmienione obiekty, a nie cały folder. Kontenery
  powyżej 5000 obiektów przechodzą w **listę wirtualną (VLV)**: kontroler sortuje, strony są czytane w trakcie
  przewijania, a pamięć nie rośnie z liczbą obiektów.
- 🪪 **Znajome karty właściwości** – użytkownik, komputer, grupa, kontakt, OU: Ogólne, Adres, Konto (z **godzinami
  logowania** – siatka tygodnia jak w ADUC), Profil, Telefony, Organizacja, Członek grup (bezpośrednio i w pełni, z
  zagnieżdżeniem), Członkowie, Zarządzany przez, Obiekt, Edytor atrybutów; a tam, gdzie pozwalają na to schemat i
  obiekt, także *Telefonowanie*, *Atrybuty systemu UNIX* i *Zasady replikacji haseł* kontrolera domeny tylko do
  odczytu (instrukcja: [docs/ADUC-TABS.md](docs/ADUC-TABS.md)); akcje helpdesk (reset hasła, odblokowanie,
  włącz/wyłącz, dodaj do grupy), tworzenie, przenoszenie (także przeciągnij-upuść), zmiana nazwy (F2), usuwanie. Kontenery
  dobrze znane (`Users`, `Computers` – także przekierowane) są rozpoznawane po WKGUID: drzewo je oznacza, a nowe konta
  bez wskazanego kontenera trafiają tam, gdzie wskazuje domena.
- 📋 **Szybkie kopiowanie** – przycisk „Kopiuj” przy adresie e-mail, UPN, loginie (także `DOMENA\login`), telefonach i
  innych wartościach w panelu szczegółów i na kartach właściwości; Ctrl+C kopiuje zaznaczone wiersze listy (do Excela,
  Teams, zgłoszeń); „Kopiuj jako…” dla wielu obiektów naraz – np. adresy e-mail jako lista gotowa do pola „Do” w
  Outlooku (Ctrl+Shift+M). Wartości poufne nie trafiają do schowka bez jawnego odsłonięcia.
- 🗂 **Widoki dopasowane do Waszego AD** – przypinanie OU (np. *Pracownicy*, *Komputery*), zapisane zapytania LDAP z
  kolumnami, gotowe szybkie filtry (zablokowane, wyłączone, nieaktywne > N dni, hasło nigdy nie wygasa…), eksport/import
  widoków dla zespołu.
- 🗃 **Zapisane zapytania** – węzeł drzewa *Zapisane zapytania* trzyma zapytania LDAP w folderach, otwiera je jako listy
  oraz importuje i eksportuje pliki XML zapisanych zapytań (tego formatu nie sprawdzono jeszcze z `dsa.msc`) – zob.
  [docs/SAVED-QUERIES.md](docs/SAVED-QUERIES.md).
- 📧 **Poczta (Exchange)** – karta *Adresy e-mail* użytkowników, kontaktów i grup: `proxyAddresses` z dokładnie jednym
  głównym adresem SMTP, `mail`, alias (`mailNickname`), adres docelowy, ukrycie w książce adresowej i
  `extensionAttribute1–15`, z odmową dla aliasu lub adresu, który ma już inny obiekt; atrybuty poczty edytowalne też
  zbiorczo, a *Adresy e-mail…* zmienia adresy wielu użytkowników, grup i kontaktów naraz (dodanie aliasu, adres główny, usunięcie aliasów
  domeny, ukrycie), ze sprawdzeniem unikalności w lesie i przez plan zmian – zob. [docs/E-MAIL.md](docs/E-MAIL.md).
- 🛠 **Widoki helpdesku** – *Historia* obiektu, karty *LAPS*, *BitLocker* i *Zasady haseł*, wyszukiwanie klucza
  odzyskiwania BitLocker po identyfikatorze klucza, pola wyboru uprawnień z ADUC (ochrona przed przypadkowym
  usunięciem, użytkownik nie może zmienić hasła, menedżer może aktualizować listę członków), także dla wielu obiektów
  naraz, oraz karta *Zabezpieczenia* tylko do odczytu z właścicielem i każdym wpisem dostępu słowami, oznaczeniami ryzyka
  i eksportem CSV – zob. [docs/HELPDESK.md](docs/HELPDESK.md).
- 🗝 **Delegowanie kontroli** – *Deleguj kontrolę…* na jednostce organizacyjnej lub domenie nadaje typowe zadania z ADUC
  (zarządzanie użytkownikami lub grupami, resetowanie haseł, dołączanie komputerów, łącza zasad grupy…), najpierw
  pokazując dokładne wpisy, a *przegląd delegacji* wypisuje wpisy dostępu, które nie są domyślne, z filtrami i eksportem
  CSV, i usuwa wskazane; oba zapisują wyłącznie przez plan zmian z podglądem, kontrolą konfliktu i cofaniem, a dla
  warstwy 0 proszą o nazwę domeny – zob. [docs/DELEGATION.md](docs/DELEGATION.md).
- 🌐 **Strefy DNS** – *Narzędzia → Strefy DNS…* czyta strefy zintegrowane z AD i ich rekordy (z wyszukiwaniem we
  wszystkich strefach i eksportem CSV) oraz dodaje, zmienia i usuwa rekordy A, AAAA, CNAME, PTR, TXT, MX i SRV stref
  podstawowych przez plan zmian; *Narzędzia → Przegląd bezpieczeństwa DNS…* mówi, kto może zmieniać rekordy i co jeszcze
  jest nie tak – zob. [docs/DNS.md](docs/DNS.md).
- 🔌 **Serwery DHCP (tylko odczyt)** – *Narzędzia → Serwery DHCP…* pokazuje serwery z autoryzacją w AD i czyta wybrany
  serwer przez WinRM: zakresy IPv4 z wykorzystaniem, opcje, dzierżawy i rezerwacje, wyszukiwanie po nazwie hosta, adresie
  IP lub MAC oraz uwagi (zakresy pełne lub prawie pełne, serwery, które nie odpowiadają). Niczego nie zmienia. Nie
  próbowano na serwerze DHCP Windows – zob. [docs/DHCP.md](docs/DHCP.md).
- 💳 **Przypisywanie kart RFID** – *Przypisz karty…* (menu *Akcja*, menu kontekstowe listy) dla zaznaczonych
  użytkowników: skanujesz kartę MIFARE Classic 1K po karcie czytnikiem w trybie klawiatury (np. Elatec TWN4), a każdy
  skan wpisuje numer seryjny karty (UID) do wybranego atrybutu – domyślnie `serialNumber` – w formacie, którego oczekuje
  system kontroli dostępu (szesnastkowo albo dziesiętnie, kolejność bajtów, separatory; do znalezienia przez
  zeskanowanie karty już zapisanej). Karty już przypisane w domenie są znajdowane w dowolnym formacie, odczyt w innym
  oknie programu jest zatrzymywany, a karty zapisują się przez plan zmian z podglądem i cofnięciem. **Wyszukiwanie
  właściciela karty** – *Narzędzia → Znajdź właściciela karty…* (Ctrl+Shift+K): zeskanuj kartę
  albo wpisz wydrukowany na niej numer, a okno pokaże osobę, do której karta należy – zdjęcie, nazwisko, nazwę
  logowania, dział, stan konta – szukając karty w jej atrybucie i w najwyżej dwóch kolejnych (np. we własnym
  `uLLegPracCSN`) w każdym typowym zapisie; wystarczy prawo odczytu. Jeszcze nie wypróbowane z prawdziwym czytnikiem.
  Instrukcja: [docs/KARTY.md](docs/KARTY.md) (wyszukiwanie:
  [rozdział 11](docs/KARTY.md#11-wyszukiwanie-właściciela-karty)).
- 🪟 **Wiele połączeń jednocześnie** – *Plik → Nowe połączenie w nowym oknie…* (Ctrl+Shift+N) otwiera kolejne okno
  główne z własnym połączeniem: inna domena albo ta sama domena z innym kontem, każde okno z osobnym hasłem (tylko w
  pamięci), drzewem, kartami, oknami właściwości, narzędziami, operacjami w tle i dziennikiem sesji. Okna łatwo
  odróżnić: domena i konto na początku tytułu, kolorowy pasek i plakietka połączenia (kolor z profilu albo z nazwy
  domeny), nagłówek „Domena: …” w każdym oknie dialogowym, a potwierdzenia operacji niszczących nazywają domenę.
  Zamknięcie okna rozłącza tylko jego połączenie; ustawienia, profile, widoki i zapisane filtry są wspólne.
- 🔍 **Porównanie obiektów między połączeniami** – *Porównaj z obiektem w innym połączeniu…* (menu kontekstowe listy,
  menu *Akcja*, panel szczegółów, karta właściwości, paleta poleceń) dla użytkownika, grupy, komputera lub kontaktu:
  wybierasz drugie otwarte okno, program znajduje odpowiadający obiekt (automatycznie albo według sAMAccountName,
  prefiksu UPN, adresu e-mail, nazwy lub wskazanego DN / wyszukiwania; przy kilku trafieniach pokazuje listę do wyboru)
  i zestawia obie strony obok siebie: atrybuty (różnice wyróżnione tłem i znakiem, DN porównywane bez sufiksu domeny,
  adresy opcjonalnie bez domeny, atrybuty zmienne i identyfikujące – GUID, SID, daty zmian, liczniki logowań, metadane
  replikacji – ukryte, ale dostępne, sekrety tylko jako „ustawiony / brak”), członkostwo w grupach według nazwy
  (bezpośrednie, podstawowe i zagnieżdżone; grupy wbudowane według RID lub SID, więc *Domain Users* = *Użytkownicy
  domeny*) i – dla grup – członków. Tylko do odczytu: każda strona czyta przez sesję swojego okna (z jej kontrolerem,
  kontem i formatowaniem), nic nie jest kopiowane ani zapisywane; CSV powstaje tylko na żądanie.
- ⚖ **Porównanie dwóch obiektów i dwóch jednostek organizacyjnych** – *Porównaj…* na dwóch zaznaczonych użytkownikach,
  grupach, komputerach lub kontaktach jednej domeny (atrybuty, członkostwo i – dla dwóch grup – członkowie obok siebie,
  kopiowanie i CSV; dla dwóch kont kreator *Kopiuj członkostwa* może dodać grupy jednego do drugiego) oraz *Porównaj OU…*
  (menu kontekstowe OU: dwie jednostki organizacyjne, na jednym poziomie albo z całym poddrzewem, obiekty dopasowane po
  ścieżce, nazwie i typie – tylko w jednej, różniące się wybranymi atrybutami albo takie same, z licznikami i eksportem
  CSV). Tylko do odczytu poza tym kreatorem; sprawdzone na symulowanym katalogu, jeszcze nie na domenie Windows
  ([docs/COMPARE.md](docs/COMPARE.md)).
- 🔎 **Przejrzystość** – dziennik sesji, historia równoważnych poleceń PowerShell, centrum aktywności z postępem i
  anulowaniem, komunikaty błędów AD zrozumiałym językiem (po polsku lub po angielsku).
- 🎨 **Odnowiony interfejs** – kolorowe ikony każdego rodzaju obiektu (konta wyłączone i zablokowane mają własne; do
  wyboru także ikony jednobarwne), okno główne jako zaokrąglone panele na tle okna (Mica w Windows 11), krótkie
  animacje zgodne z ustawieniem Windows; każda strona i każde okno mówi w jednym wierszu stanu, co robi i co się stało,
  z postępem i poleceniem *Zatrzymaj*; przycisk, który rozpoczyna operację, staje się jej przyciskiem *Anuluj*; puste
  listy mówią, dlaczego są puste; postęp widać na przycisku okna na pasku zadań, a zamknięcie okna w trakcie zapisu
  najpierw pyta. *Ustawienia → Ogólne → Wygląd*.
- ⚙ **Ustawienia w jednym oknie** – *Narzędzia → Ustawienia* (Ctrl+,): jedenaście kategorii z
  wyszukiwaniem (także bez polskich znaków, a w polskim interfejsie po angielskich nazwach technicznych), każde
  ustawienie na karcie z jednym zdaniem, co robi, znacznik *Własne* przy preferencjach innych niż domyślne i *Nie
  ustawiono* przy pustej konfiguracji, liczba niezapisanych zmian, *Zapisz*, które zapisuje tylko to, co zmieniono, i
  *Anuluj*, które najpierw pyta; przywracanie wartości domyślnej jednej karty, preferencji kategorii albo wszystkich
  ustawień (konfigurację – nadawcę i serwer SMTP, atrybut kart, WinRM – przywraca tylko jej własna karta albo
  zaznaczone pole); eksport i import preferencji i konfiguracji w pliku JSON (nigdy haseł, zaufanych certyfikatów ani
  danych katalogu); każda kategoria także w palecie poleceń. Nowe ustawienia: połączenie od razu po uruchomieniu
  ostatnim połączeniem na koncie Windows (Shift je pomija), czas wyświetlania komunikatów, kontener otwierany po
  połączeniu, limity czasu kontrolera domeny, liczba dni „wygasających”, separator i kodowanie CSV, separator adresów
  e-mail oraz ustawienia, które dotąd były tylko w pliku albo w menu. Instrukcja:
  [docs/USTAWIENIA.md](docs/USTAWIENIA.md).
- 🩺 **Gotowość środowiska i zgłaszanie problemów** – *Narzędzia → Sprawdź gotowość środowiska…* sprawdza tylko
  odczytem, czy domena i ten komputer są gotowe na funkcje programu (połączenie, katalog, SYSVOL i zasady grupy, zdalne
  akcje, dzienniki zdarzeń, Watchdog, Outlook, ten komputer) – każdy punkt z objaśnieniem, podpowiedzią i rozdziałem
  instrukcji; *Pomoc → Zgłoś problem…* składa opis do zgłoszenia bez danych katalogu (wersje, sposób połączenia, kody
  wyników sprawdzenia, szablony ostatnich komunikatów diagnostycznych). Pilotaż: [docs/PILOTAZ.md](docs/PILOTAZ.md).

### 🧰 Edycja zbiorcza i Kosz AD

- 🧰 **Edycja zbiorcza** użytkowników, komputerów, grup i kontaktów: ustawianie/czyszczenie atrybutów, szablony
  (`{givenName|nodiacritics|lower}.{sn|nodiacritics|lower}`), znajdź i zamień, włącz/wyłącz, odblokuj, reset haseł,
  przenoszenie, zmiana nazwy, członkostwo w grupach, usuwanie, import CSV (także `;` i cp1250 z polskiego Excela) –
  zawsze z podglądem różnic, walidacją, ochroną przed nadpisaniem cudzych zmian, raportem, eksportem do CSV/PowerShell i
  możliwością cofnięcia.
- 👥 **Zakładanie wielu kont z Excela** – kreator *Wiele kont…* (paleta, *Nowy* w menu i w drzewie, *Wiele naraz…* w
  oknie nowego obiektu): wklejony zakres z Excela, Calca lub Arkuszy Google, plik CSV albo `.xlsx`, kolumny rozpoznane po
  polskich i angielskich nagłówkach, nazwy z reguł z transliteracją polskich znaków i licznikiem (`kd{$nr:201}` →
  kd201, kd202… z UPN `kd201@contoso.com`), profile nazewnictwa domyślne dla kontenera, sprawdzenie każdego wiersza
  przed zapisem (zajęte nazwy, możliwe istniejące konta tej osoby), hasła początkowe tylko w pamięci, najpierw jedno
  konto na próbę i cofnięcie wszystkiego, co utworzyło okno. Użytkownicy, kontakty, grupy i komputery – zob.
  [docs/ZAKLADANIE-KONT.md](docs/ZAKLADANIE-KONT.md).
- 👤 **Kopiowanie użytkownika** – *Kopiuj…* na jednym koncie, jak w ADUC: nowe konto na wzór istniejącego (atrybuty
  oznaczone w schemacie jako kopiowane, opcje konta, członkostwa w grupach, nazwy z reguł nazewnictwa), z podglądem,
  wykonaniem i cofnięciem jako plan zmian – zob.
  [docs/ZAKLADANIE-KONT.md, rozdział 13](docs/ZAKLADANIE-KONT.md#13-kopiowanie-istniejącego-konta-kopiuj).
- 📤 **Wyciąganie wartości** – *Wyciągnij wartości…* na OU, zapisanym widoku, grupie albo zaznaczeniu: wartości wielu
  obiektów (adresy e-mail, nazwy logowania, dowolny atrybut) jako lista dla Outlooka i Teams, tabela do Excela albo CSV,
  bez pisania poleceń – zob. [docs/EXTRACT-VALUES.md](docs/EXTRACT-VALUES.md).
- 🧺 **Wklejona lista i koszyk** – *Narzędzia → Wklej listę…* wyszukuje wklejone albo wczytane z pliku nazwy logowania,
  adresy e-mail, identyfikatory pracowników i inne; koszyk zbiera obiekty z różnych miejsc i przekazuje je do edycji
  zbiorczej, wyciągania wartości, wiadomości albo schowka – zob. [docs/PASTE-LIST.md](docs/PASTE-LIST.md).
- 🪄 **Operacje z przewodnikiem** – *Zmień nazwisko…*, *Zmień sufiks UPN…*, *Kopiuj członkostwa…* i *Nieaktywne konta…*
  (znajdź nieaktywnych użytkowników i komputery, wyłącz, dopisz notatkę w opisie i przenieś do kwarantanny), każda z
  podglądem i cofnięciem; *Usuń konta z kwarantanny…* usuwa później to, co w niej zostało, z podglądem, wpisaniem liczby
  obiektów i bez cofania – zob. [docs/WIZARDS.md](docs/WIZARDS.md).
- 🔁 **Synchronizacja członków grupy** – *Synchronizuj członków…* porównuje grupę z wklejoną listą, plikiem albo
  zapytaniem i przez plan zmian dodaje (a tylko na życzenie usuwa) różnicę – zob.
  [docs/GROUP-SYNC.md](docs/GROUP-SYNC.md).
- 📋 **Edytor arkuszowy** – *Edytuj w arkuszu…* pokazuje zaznaczone obiekty jako wiersze, a wybrane atrybuty jako
  kolumny: wpisywanie, wklejanie z Excela, wypełnianie w dół i cofanie, a zapis tylko przez plan zmian z podglądem – zob.
  [docs/SHEET.md](docs/SHEET.md).
- ♻ **Kosz AD** – okno *Kosz Active Directory* (Ctrl+Shift+R): usunięte obiekty czytane na żywo, filtry, przywracanie do
  pierwotnego lub wskazanego miejsca, całe poddrzewo OU jednym planem w kolejności rodzic → dzieci.

### 🔐 Przegląd kont i uprawnień

- 📊 **Przegląd kont** – *Narzędzia → Przegląd kont…* sprawdza w jednym przebiegu całą domenę, OU albo zapisany widok:
  konta zablokowane (także stan na wszystkich DC), wygasłe i wygasające hasła i konta, konta nieaktywne i nigdy
  nieużywane, higienę haseł – jako kafelki z licznikami. Z każdej listy można przejść do właściwości, edycji zbiorczej,
  eksportu CSV albo wiadomości do użytkowników.
- 🔐 **Uprawnienia** – zakładka *Uprawnienia* pokazuje każde konto z jakimikolwiek prawami ponad zwykłego użytkownika
  domeny: z grup (także zagnieżdżonych), ryzykownych ustawień konta, delegowań w ACL i praw lokalnych nadanych przez GPO –
  z poziomem (Tier 0 / wysoki / podwyższony / drobny) i ścieżką, skąd uprawnienie pochodzi (konto → grupa A → grupa B →
  Operatorzy kont).

Szczegóły: [ścieżka U](#ścieżka-u--przegląd-kont-i-wiadomości-do-użytkowników--u1a-u1b-u1c-u1d-u2-u4-i-u5-).

### 🖥 Komputery i zasady grupy

- 🖥 **Komputery** – *Przegląd komputerów…*: system i kompilacja, ostatnie logowanie (także dokładne ze wszystkich DC),
  lokacja, właściciel i kto dołączył komputer; gotowe raporty (systemy po końcu wsparcia, komputery nieaktywne, serwery
  bez właściciela, komputery w niewłaściwych OU); przygotowanie, reset, przenoszenie, wyłączanie i usuwanie kont
  komputerów; zdalne akcje przez WinRM z poświadczeniami okna – kto jest zalogowany, `gpupdate /force`, restart, usługi –
  oraz Pulpit zdalny, *Zarządzanie komputerem* i *Podgląd zdarzeń* dla zaznaczonego komputera.
- 📜 **Zasady grupy** – GPO w drzewie domeny i karta *Zasady grupy* na domenie, OU i lokacjach (połączenia, kolejność,
  wymuszanie, dziedziczenie); tworzenie, kopiowanie i łączenie GPO, filtrowanie zabezpieczeń i WMI, delegowanie, kopie
  zapasowe i przywracanie, porównanie dwóch GPO; wyszukiwanie ustawienia we wszystkich GPO domeny, kopiowanie i scalanie
  ustawień między GPO, usuwanie ustawień oraz *Porządki w GPO* (puste, nieużywane i wyłączone GPO, powtórzone
  ustawienia, GPO do scalenia); edytor szablonów administracyjnych z najnowszych plików ADMX (Windows,
  Edge, Microsoft 365 Apps, Chrome, Firefox …) z aktualizacją magazynu centralnego; ustawienia zabezpieczeń; raport „co
  dostanie komputer” i diagnostyka zasad grupy. Każda zmiana w AD i SYSVOL przechodzi przez plan zmian, z cofaniem.

Szczegóły: [ścieżka K](#ścieżka-k--komputery-i-zasady-grupy-gpo--k1k7-), [docs/KOMPUTERY.md](docs/KOMPUTERY.md) i
[docs/ZASADY-GRUPY.md](docs/ZASADY-GRUPY.md).

### 🏛 Usługi certyfikatów (AD CS)

- 🏛 **Przegląd PKI lasu tylko do odczytu** – strony okna *Certyfikaty*, które otwierają węzeł *Usługi kluczy
  publicznych* w drzewie, menu *Narzędzia → Usługi certyfikatów (AD CS)* i paleta poleceń: urzędy przedsiębiorstwa,
  zaufane urzędy i NTAuth, listy CRL i zdrowie w stylu `pkiview.msc`, certyfikaty LDAPS kontrolerów domeny; szablony
  certyfikatów z odczytanymi flagami i tym, kto naprawdę może się zarejestrować (z liczbą kont); przegląd
  bezpieczeństwa ESC1–5, 9, 13–15 i 17 z odpowiednikami w Certipy i Locksmith; raport gotowości na silne mapowanie
  certyfikatów (KB5014754) i NTAuth; karty *Opublikowane certyfikaty*, *Mapowania nazw* i *Poświadczenia kluczy* na
  kontach. Wszystko z LDAP przez kontroler okna – poza samym uzgodnieniem TLS (bez logowania i bez danych) z portami
  LDAPS każdego kontrolera domeny i sprawdzeniem adresów HTTP na żądanie. Te strony nie łączą się z urzędem
  certyfikacji i niczego nie zapisują na dysku, poza *Napraw…* niczego nie zmieniają, a materiału klucza (`userPKCS12` …)
  program nie pokazuje nigdzie.
- 🏛 **Naprawa uwag o szablonach** – *Napraw…* w przeglądzie bezpieczeństwa zmienia jeden szablon certyfikatu przez plan
  zmian: wymaga zatwierdzenia menedżera certyfikatów albo podpisu agenta rejestracji, buduje podmiot z Active Directory,
  ponownie dodaje rozszerzenie z SID albo odbiera zaznaczonym kontom i grupom prawo rejestrowania lub zmiany szablonu;
  plan liczy konta, które mogą się rejestrować przed i po, prosi o nazwę szablonu i daje się cofnąć. Zmieniane są tylko
  obiekty szablonów w AD, nigdy ustawienia urzędu certyfikacji.
- 🏛 **Jeden certyfikat z pliku żądania albo dla serwera** – *Wystaw certyfikat…* w oknie *Certyfikaty* przyjmuje
  żądanie PKCS#10 utworzone w dowolnym systemie, pokazuje, co w nim jest i które szablony urzędu je przyjmą, albo tworzy
  nowy klucz dla serwera WWW lub komputera i zapisuje do wskazanego pliku tylko chroniony hasłem `.pfx`. Wysłanie to krok
  planu zmian z podglądem i dziennikiem; szablony, które mogłyby zalogować się do domeny, i nazwy kontrolerów domeny są
  odrzucane.

Szczegóły: [ścieżka P](#ścieżka-p--urząd-certyfikacji-ad-cs-i-certyfikaty--p1-),
[docs/CERTYFIKATY.md](docs/CERTYFIKATY.md).

### 📋 Dzienniki zdarzeń i diagnostyka

- 📋 **Czytnik dzienników zdarzeń** – dzienniki kontrolerów domeny, serwerów, stacji i pliki `.evtx` prosto
  ze Sternika AD: dowolny kanał, wspólna oś czasu z wielu komputerów, pola i kody objaśnione po ludzku, SID-y
  i komputery połączone z obiektami AD; nic nie jest zapisywane na dysku.
- 🔓 **Źródło blokady konta i nieudane logowania** – *Skąd blokada konta…* pokazuje stan na wszystkich DC i ich
  dzienniki naraz, skąd przyszły złe hasła (z objaśnionymi kodami) i sprawdza komputer źródłowy (sesje, usługi, zadania
  zaplanowane); osobna analiza znajduje nieudane logowania i rozpylanie haseł. W planach: zdrowie DC.
- 🛡 **Gotowość na utwardzenie** – *kto przestanie działać* bez RC4, NTLMv1 lub niepodpisanego LDAP: z dzienników
  wszystkich kontrolerów domeny i kont w AD powstaje lista kont, usług, stacji i klientów LDAP, z uczciwie opisanym
  zasięgiem i brakami inspekcji, propozycjami poprawek jako tekst i eksportem CSV. Tylko odczyt; jeszcze nie sprawdzone
  na domenie Windows.
- 🕓 **Historia konta i grup** – *Historia z dzienników DC…* dla użytkownika lub grupy: logowania konta (z komputerem
  źródłowym i adresem IP) oraz zmiany konta i członkostwa w grupach – kto, kiedy i na którym DC – z dzienników
  *Zabezpieczenia* wszystkich DC; na dysk nie trafia nic poza eksportem CSV.
- 🖥 **Logowania na komputerze** – *Logowania na tym komputerze…*: kto się logował na jednym komputerze, kiedy, przy
  komputerze czy przez pulpit zdalny, z jakiego adresu i czy zapisano wylogowanie – z jego dzienników *Zabezpieczenia* i
  pulpitu zdalnego; to, czego nie odczytano, jest opisane, a na dysk trafia tylko eksport CSV. Nie odczytano nim jeszcze
  żadnego komputera z Windows.

Szczegóły: [ścieżka E](#ścieżka-e--dzienniki-zdarzeń-czytnik-i-analiza--e1-e2-i-część-e3-),
[docs/DZIENNIKI-ZDARZEN.md](docs/DZIENNIKI-ZDARZEN.md).

### ⌨ Okno PowerShell

- ⌨ **Okno PowerShell** – *Narzędzia → PowerShell…* (Ctrl+Shift+P): wiersz poleceń PowerShell 7 wbudowany w program, przy
  oknie połączenia, z własnymi poleceniami odczytu Sternika AD (`Get-AdmUser`, `Get-AdmGroup`, `Get-AdmComputer`,
  `Get-AdmGroupMember -Recursive`, `Search-AdmObject` …), które korzystają z sesji okna – ten sam kontroler domeny i to samo
  konto, każda wartość zabezpieczona, wyniki jako zwykłe obiekty otwierane w siatce i połączone z obiektem. Polecenia
  zmieniające obiekty (`Set-AdmObject`, `Disable-AdmAccount`, członkowie grup, przeniesienie, zmiana nazwy, usunięcie) albo
  je tworzące (`New-AdmUser`, `New-AdmGroup`, `New-AdmOrganizationalUnit`, `New-AdmContact`) i resetujące hasła
  (`Set-AdmAccountPassword`) tylko dodają do oczekującego planu zmian, który podgląda się i wykonuje z jego panelu; hasło
  przyjmowane jest tylko jako SecureString albo generuje je plan, a wygenerowane hasła podaje okno podglądu po wykonaniu.
  Okno działa domyślnie w trybie
  ConstrainedLanguage (tryb zaufany na życzenie) i ma zamkniętą listę poleceń: bez zadań w tle i bez poleceń zapisujących
  pliki poza eksportem, o który prosi operator (`Export-AdmList`, `Start-Transcript -Path`). Nie wczytuje profili, nie
  zapisuje historii na dysku i wyraźnie mówi, gdy zasady grupy rejestrują PowerShell. Reszta R2
  i moduły RSAT to następne etapy.

Szczegóły: [ścieżka R](#ścieżka-r--okno-powershell--r1-część-r2-), [docs/POWERSHELL.md](docs/POWERSHELL.md).

### ✉ Wiadomości do użytkowników

- ✉ **Wiadomości e-mail do użytkowników** – z szablonów z danymi konta (np. „hasło wygasa …”), do jednej osoby z okna
  właściwości albo do setek z zaznaczenia lub wyniku przeglądu; wysyłane bezpośrednio przez SMTP, przez klasycznego
  Outlooka albo przez usługę Watchdog, z podglądem, wiadomością testową do siebie i raportem; sformatowane wiadomości
  wklejone z Outlooka razem z obrazami, zwroty grzecznościowe z tytułem i płcią.
- 📨 **Korespondencja (Outlook)** – korespondencja seryjna przez klasycznego Outlooka: odbiorcy z plików albo prosto
  z AD, pola, podpis, załączniki, dziennik „już wysłane” – oraz zapytania do właścicieli skrzynek współdzielonych, czy
  skrzynka jest jeszcze potrzebna.

Szczegóły: [ścieżka U](#ścieżka-u--przegląd-kont-i-wiadomości-do-użytkowników--u1a-u1b-u1c-u1d-u2-u4-i-u5-),
[docs/KORESPONDENCJA.md](docs/KORESPONDENCJA.md).

### 🛡 Sternik Watchdog – monitorowanie zmian

- 🛡 **Sternik Watchdog – monitor zmian w AD** – osobna usługa (24/7) na serwerze **Debian 12/13** poza domeną (od 0.3.0;
  pakiety `.deb`, systemd, konto komputera tylko do odczytu z keytabem i hasłem zmienianym co 30 dni) wykrywa nowe i
  usunięte obiekty, zmiany atrybutów (stara → nowa wartość), blokady, wygasające konta, zmiany członkostwa i
  **uprzywilejowanego dostępu** (także przez grupy zagnieżdżone), zmiany Tier 0 i **treści GPO** („ustawienie: było →
  jest”); ustala **kto i skąd** z dzienników zabezpieczeń kontrolerów przekazywanych przez Windows Event Forwarding
  (OpenWEC, bez agentów na DC), przechowuje historię 3 lata i powiadamia e-mailem (od razu i raportem dziennym),
  w Microsoft Teams (Workflows) i podpisanym webhookiem (SIEM). W programie Sternik AD zakładka **Watchdog**
  (Narzędzia → Watchdog) pokazuje zdarzenia, reguły, kanały i stan usługi. Usługa jako jedyna część rozwiązania
  przechowuje dane – we własnym, chronionym folderze ([ADR-0008](docs/adr/0008-watchdog-dane-w-osobnym-folderze.md),
  [ADR-0009](docs/adr/0009-watchdog-na-linuksie.md)). Funkcje: [docs/WATCHDOG.md](docs/WATCHDOG.md), wdrożenie:
  [docs/WATCHDOG-LINUX.md](docs/WATCHDOG-LINUX.md).

### 🔒 Bezpieczeństwo i prywatność

- 🔒 **Zero lokalnych danych** – nic z katalogu nie jest zapisywane na dysku (brak bazy, cache, snapshotów); każde
  odświeżenie pyta kontroler domeny na żywo. Na dysku (`%APPDATA%\AdMng`) są tylko ustawienia – m.in. układ interfejsu,
  profile połączeń bez haseł, definicje widoków i szablony wiadomości z dodanymi obrazkami – oraz dziennik „już wysłane”
  *Korespondencji* (skróty adresów odbiorców liczone z kluczem, czasy wysyłki i tematy; bez adresów i nazwisk). Hasła
  nigdy nie trafiają do dzienników; do pliku – tylko w eksporcie wyników resetu haseł albo zakładania kont, o który
  operator wyraźnie poprosi. Okna z kartami – *Przypisywanie kart* i *Wyszukiwanie właściciela karty* – trzymają numery
  kart, zdjęcia, odpowiedzi i ich historię tylko w pamięci, ich ustawienia zapamiętują wyłącznie wybory, a numery kart
  trafiają do pliku tylko wtedy, gdy sam wyeksportujesz listę (*Eksportuj listę…*). Eksport ustawień zawiera tylko Twoje
  wybory – nigdy hasła, zaufanego certyfikatu ani danych katalogu. Okno *Certyfikaty* zapisuje pliki kluczy `.pfx` osób,
  którym wystawia certyfikaty, tylko w folderze, który wskażesz (nazwy folderów i plików z konta,
  wcześniejsze pliki jako kopie `.bak`) – bez dziennika wystawień, spisu i znacznika właściciela; historię czyta na żywo
  z bazy urzędu. Klucze tych osób istnieją tylko w pamięci, dopóki nie zostaną zaszyfrowane w plikach, i nie trafiają do
  magazynu certyfikatów Windows; hasła są tylko na ekranie (zakryte, *Pokaż*, *Kopiuj* bezpiecznym schowkiem, kod QR do
  SMS rysowany w pamięci) – nigdy w pliku, e-mailu, raporcie ani dzienniku.
- 🔑 **Różne poświadczenia** – logowanie bieżącym kontem Windows albo innym (helpdesk, administrator); Kerberos z
  podpisywaniem i szyfrowaniem, LDAPS lub StartTLS; cała sesja pracuje z jednym kontrolerem domeny, który można zmienić
  w trakcie pracy (**„Zmień kontroler domeny…”** – lista DC z lokacją, GC i RODC, bez ponownego wpisywania hasła, otwarte
  karty zostają). Interfejs pokazuje, co dane konto może zmienić, a czego nie (`allowedAttributesEffective`), i wyróżnia
  konta uprzywilejowane. Okno *Certyfikaty* łączy się też z urzędem certyfikacji, który wybierzesz (DCOM/RPC z
  szyfrowaniem pakietów, w tej wersji kontem Windows) – nigdy z zasadami rejestracji CertEnroll ani z adresami AIA, CDP
  i OCSP.
- 🕵 **Bez telemetrii i automatycznych aktualizacji** – jedyne połączenia z internetem to pobranie szablonów ADMX
  przeglądarek i – w przeglądzie PKI, gdy certyfikaty lasu wskazują takie adresy – sprawdzenie adresów AIA, CDP i OCSP,
  oba tylko wtedy, gdy sam o to poprosisz; zob. [politykę prywatności](#privacy-policy).

Czego jeszcze brakuje (m.in. edytor ACL): zob. [znane ograniczenia](#znane-ograniczenia).

### Sternik AD a ADUC

| | ADUC (`dsa.msc`) | Sternik AD |
|---|---|---|
| **Duże OU** | „Not Responding”, limit 2000 obiektów | wyniki strumieniowane stronami, bez limitu, z anulowaniem; kontenery > 5000 obiektów jako lista wirtualna VLV (sortowanie i wyszukiwanie po wpisaniu na serwerze, stała ilość pamięci) |
| **Wyszukiwanie** | Znajdź w osobnym oknie | ANR w trakcie pisania (Ctrl+E), paleta poleceń (Ctrl+K) |
| **Kopiowanie** | zaznaczenie tekstu w polu karty właściwości | przycisk „Kopiuj” przy wartości, Ctrl+C wierszy listy, „Kopiuj jako…” dla wielu obiektów (adresy e-mail dla Outlooka) |
| **Wiele obiektów naraz** | stały podzbiór pól, bez podglądu i raportu | dowolne atrybuty, podgląd przed → po, raport, PowerShell, cofanie |
| **Kosz AD** | tylko w ADAC | przeglądanie i przywracanie, także całych poddrzew OU |
| **Odświeżanie** | ręczne F5 | listy odświeżane na żywo (powiadomienia LDAP) |
| **Poświadczenia** | `runas /netonly`, osobna konsola | bieżące konto Windows albo inne, profile połączeń bez haseł |
| **Wygląd** | rozmyty na wysokim DPI, bez trybu ciemnego | Fluent, motyw jasny i ciemny, kolorowe ikony obiektów, jeden wiersz stanu z poleceniem Zatrzymaj w każdym oknie, PL / EN bez restartu |
| **Instalacja** | RSAT | jeden folder z archiwum zip (`AdMng.exe` z bibliotekami) – bez instalacji, .NET i RSAT |
| **Kto co zmienił** | brak | Sternik Watchdog: wykonawca, stara → nowa wartość, powiadomienia |
| **Blokady kont** | LockoutStatus i EventCombMT osobno, Podgląd zdarzeń komputer po komputerze | *Skąd blokada konta*: stan na wszystkich DC i ich dzienniki naraz, źródła prób z objaśnieniem kodów, sprawdzenie komputera źródłowego (sesje, usługi, zadania zaplanowane) |

## 📸 Zrzuty ekranu

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="docs/assets/screenshots/02-main-window-dark.png">
  <source media="(prefers-color-scheme: light)" srcset="docs/assets/screenshots/01-main-window.png">
  <img alt="Okno główne – jednostka organizacyjna IT, szczegóły zaznaczonego użytkownika" src="docs/assets/screenshots/01-main-window.png">
</picture>

<p align="center"><sub>Okno główne – jednostka organizacyjna IT ze szczegółami zaznaczonego użytkownika (motyw jasny lub ciemny, jak Twój GitHub)</sub></p>

<table>
  <tr>
    <td width="50%" valign="top">
      <img alt="Edytor zbiorczy – podgląd zmian przed wykonaniem" src="docs/assets/screenshots/05-batch-editor-preview.png">
      <br><sub><b>Edytor zbiorczy</b> – podgląd zmian (przed → po) przed wykonaniem</sub>
    </td>
    <td width="50%" valign="top">
      <img alt="Kosz AD – usunięte obiekty do przywrócenia" src="docs/assets/screenshots/06-recycle-bin.png">
      <br><sub><b>Kosz AD</b> – usunięte obiekty do przywrócenia</sub>
    </td>
  </tr>
  <tr>
    <td width="50%" valign="top">
      <img alt="Przegląd kont – kafelki sprawdzeń i konta z wygasającym hasłem" src="docs/assets/screenshots/17-account-review.png">
      <br><sub><b>Przegląd kont</b> – kafelki sprawdzeń i konta, którym wkrótce wygaśnie hasło</sub>
    </td>
    <td width="50%" valign="top">
      <img alt="Uprawnienia – konta z prawami ponad zwykłego użytkownika" src="docs/assets/screenshots/19-privileged-access.png">
      <br><sub><b>Uprawnienia</b> – konta z prawami ponad zwykłego użytkownika, poziomy i ścieżka uprawnienia</sub>
    </td>
  </tr>
  <tr>
    <td width="50%" valign="top">
      <img alt="Przegląd komputerów – systemy po końcu wsparcia" src="docs/assets/screenshots/22-computers.png">
      <br><sub><b>Przegląd komputerów</b> – systemy po końcu wsparcia, kafelki wersji i porządku</sub>
    </td>
    <td width="50%" valign="top">
      <img alt="Zasady grupy jednostki organizacyjnej" src="docs/assets/screenshots/23-group-policy.png">
      <br><sub><b>Zasady grupy</b> OU – połączone GPO, dziedziczenie, obiekty zasad grupy w drzewie</sub>
    </td>
  </tr>
  <tr>
    <td width="50%" valign="top">
      <img alt="Edytor szablonów administracyjnych GPO" src="docs/assets/screenshots/29-administrative-templates.png">
      <br><sub><b>Szablony administracyjne</b> – ustawienie z magazynu centralnego z opcjami i pomocą</sub>
    </td>
    <td width="50%" valign="top">
      <img alt="Skąd blokada konta – stan na DC i źródła złych haseł" src="docs/assets/screenshots/32-lockout-source.png">
      <br><sub><b>Skąd blokada konta</b> – stan na DC, źródła złych haseł, sprawdzony komputer źródłowy</sub>
    </td>
  </tr>
  <tr>
    <td width="50%" valign="top">
      <img alt="Wyszukiwanie – użytkownicy z Warszawy" src="docs/assets/screenshots/07-find.png">
      <br><sub><b>Wyszukiwanie</b> – warunki zaawansowane i gotowy filtr LDAP</sub>
    </td>
    <td width="50%" valign="top">
      <img alt="Sternik Watchdog – szczegóły zdarzenia" src="docs/assets/screenshots/10-watchdog-event-details.png">
      <br><sub><b>Sternik Watchdog</b> – co się zmieniło, kto i skąd</sub>
    </td>
  </tr>
  <tr>
    <td width="50%" valign="top">
      <img alt="Usługi kluczy publicznych – zdrowie PKI lasu" src="docs/assets/screenshots/36-pki-overview.png">
      <br><sub><b>Usługi certyfikatów (AD CS)</b> – certyfikaty urzędów, lokalizacje AIA i CDP oraz listy CRL z terminami, tylko do odczytu</sub>
    </td>
    <td width="50%" valign="top">
      <img alt="Okno PowerShell – polecenia odczytu Sternika AD" src="docs/assets/screenshots/44-powershell.png">
      <br><sub><b>Okno PowerShell</b> – polecenia odczytu Sternika AD w sesji okna, wyniki z łączami do obiektów</sub>
    </td>
  </tr>
  <tr>
    <td width="50%" valign="top">
      <img alt="Ustawienia – kategoria Listy i eksport" src="docs/assets/screenshots/45-settings.png">
      <br><sub><b>Ustawienia</b> – jedenaście kategorii z wyszukiwaniem, każde ustawienie na własnej karcie z jednym zdaniem, co robi</sub>
    </td>
    <td width="50%" valign="top"></td>
  </tr>
</table>

<sub>Interfejs w wersji angielskiej na przykładowej firmie z testów (polskie nazwiska i dane). Więcej zrzutów – karty
właściwości, godziny logowania, zakładki Watchdoga, korespondencja, gotowość środowiska i inne – powstaje przy dużych
wydaniach i na żądanie, zob. [Zrzuty ekranu z CI](#zrzuty-ekranu-z-ci).</sub>

## 🧭 Roadmapa

Plan prac podzielony na fazy. Każda faza kończy się wersją, której da się realnie używać, i ma mierzalne kryteria
ukończenia. Kolejność wynika z ustaleń z zespołem:

- **technologia:** WPF .NET 10 + Fluent ([ADR-0001](docs/adr/0001-wpf-net10-fluent.md));
- **interfejs:** PL + EN przełączany w locie;
- **priorytety spoza `dsa.msc`:** Kosz AD (przywracanie) oraz atrybuty poczty/Exchange;
- **podziały AD** (pracownicy, komputery, …) obsługiwane przez **konfigurowalne widoki**, a nie zaszyte na sztywno;
- **edycja zbiorcza** jest kluczowa, dlatego silnik zmian powstaje już w fazie 1, a pełne UI w fazie 2.

Szczegóły techniczne i uzasadnienia: [ARCHITECTURE.md](docs/ARCHITECTURE.md), [RESEARCH.md](docs/RESEARCH.md).
Do czego służy projekt, jego cele i proponowane cele najbliższych wydań: [CELE.md](docs/CELE.md).

Legenda statusu: ✅ zrobione · 🟡 pierwsza wersja gotowa, wymaga dopracowania/weryfikacji na Windows AD · ⬜ planowane

```mermaid
flowchart TB
    subgraph A["Ścieżka główna · fazy 0–3"]
        direction LR
        F0["✅ 0 · Fundamenty"] --> F1["🟡 1 · MVP zamiast ADUC"] --> F2["🟡 2 · Edycja zbiorcza v1"] --> F3["⬜ 3 · Edycja zbiorcza v2<br/>i zakładanie kont<br/>(wiele kont: 🟡,<br/>karty RFID: 🟡,<br/>właściciel karty: 🟡,<br/>kopiowanie, kreatory, koszyk,<br/>adresy, synchronizacja grup: 🟡)"]
    end
    subgraph B["Ścieżka główna · fazy 4–7"]
        direction LR
        F4["⬜ 4 · Kosz AD, widoki<br/>i raporty<br/>(Kosz AD: 🟡,<br/>wyciąganie wartości: 🟡)"] --> F5["⬜ 5 · Helpdesk+<br/>i bezpieczeństwo"] --> F6["⬜ 6 · Delegacja<br/>i zarządzanie"] --> F7["⬜ 7 · Wdrożenie<br/>i dodatki"]
    end
    subgraph C["Ścieżki równoległe"]
        direction LR
        W["🟡 W · Sternik Watchdog<br/>monitor zmian w AD"] ~~~ U["🟡 U · Przegląd kont, uprawnienia,<br/>wiadomości e-mail i korespondencja<br/>przez Outlooka<br/>(U1a–U1d, U2, U4, U5: 🟡)"] ~~~ M365["⬜ C · Microsoft 365<br/>Entra ID, Exchange Online,<br/>Teams, SharePoint"] ~~~ TEAM["⬜ T · Współpraca zespołu<br/>wspólne przypięcia<br/>i notatki do obiektów"] ~~~ K["🟡 K · Komputery<br/>i zasady grupy (GPO)<br/>(K1–K7: 🟡)"] ~~~ EVT["🟡 E · Dzienniki zdarzeń<br/>czytnik i analiza<br/>(E1, E2: 🟡,<br/>część E3: 🟡)"] ~~~ PKI["🟡 P · Urząd certyfikacji<br/>(AD CS) i certyfikaty<br/>(P1, P2a, P4a: 🟡,<br/>część P2b i P3: 🟡)"] ~~~ NET["🟡 N · DNS i DHCP<br/>strefy, rekordy, zakresy<br/>(część N1, N2 i N4: 🟡)"] ~~~ PWSH["🟡 R · Okno PowerShell<br/>zapytania i skrypty,<br/>zapis przez plan zmian<br/>(R1, część R2: 🟡)"] ~~~ UIX["🟡 V · Odnowa interfejsu<br/>wygląd, animacje, ikony<br/>(V1, V2: 🟡)"]
    end
    A --> B
    B ~~~ C
    classDef done fill:#dafbe1,stroke:#1a7f37,color:#0d3a1a
    classDef wip fill:#fff8c5,stroke:#9a6700,color:#3b2300
    classDef todo fill:#f6f8fa,stroke:#8c959f,color:#1f2328
    class F0 done
    class F1,F2,W,U,K,EVT,PKI,NET,PWSH,UIX wip
    class F3,F4,F5,F6,F7,M365,TEAM todo
    style A fill:transparent,stroke:#8c959f,stroke-dasharray:4 4
    style B fill:transparent,stroke:#8c959f,stroke-dasharray:4 4
    style C fill:transparent,stroke:#8c959f,stroke-dasharray:4 4
```

| Faza | Cel | Najważniejsze rezultaty | Status |
|---|---|---|---|
| 0 | Fundamenty | Rozwiązanie, CI, laboratorium Samba AD, rdzeń LDAP, kontrakty, prototyp wydajności | ✅ |
| 1 | MVP – codzienna praca zamiast ADUC | Logowanie (różne poświadczenia), drzewo, szybkie listy, wyszukiwanie, właściwości, akcje helpdesk, tworzenie/przenoszenie/usuwanie | 🟡 cały zakres zaimplementowany (także kopiowanie wartości, „Zmień kontroler domeny”, godziny logowania, WKGUID i VLV: ✅), czeka na pilotaż na Windows AD |
| 2 | Edycja zbiorcza v1 (kluczowa) | Operacje zbiorcze z podglądem różnic, walidacją, raportem, eksportem PowerShell, cofaniem; import CSV (aktualizacja) | 🟡 zaimplementowane, czeka na testy obciążeniowe |
| 3 | Edycja zbiorcza v2 i zakładanie kont | Import CSV (tworzenie), szablony per OU, edytor arkuszowy, koszyk, kreatory (nieaktywne konta, zmiana nazwiska), przypisywanie kart RFID użytkownikom, pełna obsługa poczty | ⬜ (zakładanie wielu kont – kreator z wklejaniem z Excela, CSV i `.xlsx`, regułami nazw, licznikami i profilami dla OU: 🟡 zaimplementowane, czeka na pilotaż na Windows Server AD; przypisywanie kart RFID czytnikiem w trybie klawiatury: 🟡 w 0.17.0, jeszcze nie wypróbowane z prawdziwym czytnikiem; wyszukiwanie właściciela karty: 🟡 w 1.0.0, jeszcze nie wypróbowane z prawdziwym czytnikiem (instrukcja: [KARTY.md](docs/KARTY.md)); kopiowanie konta (*Kopiuj…*): 🟡, jeszcze nie na kontrolerze domeny Windows Server; zmiana nazwiska, zmiana sufiksu UPN i kopiowanie członkostw: 🟡, jeszcze nie na kontrolerze domeny Windows Server (instrukcja: [WIZARDS.md](docs/WIZARDS.md)); nieaktywne konta i komputery – wyłączenie, notatka, przeniesienie do kwarantanny (*Nieaktywne konta…*) i późniejsze usunięcie (*Usuń konta z kwarantanny…*): 🟡, jeszcze nie na kontrolerze domeny Windows Server (instrukcja: [WIZARDS.md, rozdział 5](docs/WIZARDS.md#5-nieaktywne-konta-i-komputery)); wklejona lista i koszyk obiektów: 🟡, jeszcze nie na kontrolerze domeny Windows Server (instrukcja: [PASTE-LIST.md](docs/PASTE-LIST.md)); zmiana adresów wielu odbiorców (*Adresy e-mail…*): 🟡, jeszcze nie w domenie Windows Server z Exchange (instrukcja: [E-MAIL.md](docs/E-MAIL.md)); synchronizacja członków grupy: 🟡, jeszcze nie na kontrolerze domeny Windows Server (instrukcja: [GROUP-SYNC.md](docs/GROUP-SYNC.md)); edytor arkuszowy (*Edytuj w arkuszu…*): 🟡, jeszcze nie na kontrolerze domeny Windows Server (instrukcja: [SHEET.md](docs/SHEET.md)); karta Adresy e-mail: ✅; jej alias, adres docelowy i atrybuty niestandardowe wraz ze sprawdzaniem unikalności: 🟡, jeszcze nie w domenie Windows Server z Exchange (instrukcja: [E-MAIL.md, rozdział 7](docs/E-MAIL.md#7-karta-adresy-e-mail-alias-adres-docelowy-i-atrybuty-niestandardowe))) |
| 4 | Kosz AD, widoki i raporty | Przeglądanie i przywracanie usuniętych obiektów, kreator zapytań, przestrzenie robocze dla działów, raporty, wyciąganie wartości z całego OU (z podfolderami) do schowka – np. dla Outlooka i Teams – albo do CSV, wiele domen | ⬜ (Kosz AD: 🟡; wyciąganie wartości z wielu obiektów: 🟡, jeszcze nie na kontrolerze domeny Windows Server; zapisane zapytania w drzewie z plikami XML: 🟡, jeszcze nie sprawdzone z `dsa.msc` (instrukcja: [SAVED-QUERIES.md](docs/SAVED-QUERIES.md)); członkostwo zagnieżdżone, eksport widoków, wiele domen w osobnych oknach i porównanie obiektów między nimi: ✅; porównanie dwóch obiektów i dwóch OU jednej domeny: 🟡, jeszcze nie na kontrolerze domeny Windows Server) |
| 5 | Helpdesk+ i bezpieczeństwo | Poświadczenia bez hasła w pamięci, ochrona przed usunięciem, karta Zabezpieczenia, stan blokady na wszystkich DC, historia zmian, LAPS, BitLocker, odświeżanie na żywo | ⬜ (odświeżanie list na żywo: ✅; ostatnie logowanie i stan blokady na wszystkich DC: 🟡 – U2, E2; widoki historii zmian, LAPS, BitLocker i zasad haseł, opcje uprawnień oraz karta Zabezpieczenia tylko do odczytu: 🟡) |
| 6 | Delegacja i zarządzanie | Edytor ACL, kreator delegowania i przegląd delegacji, polityki ADMX, dziennik zdarzeń operatora, rzadkie karty ADUC | ⬜ (kreator *Deleguj kontrolę* i przegląd delegacji: 🟡, jeszcze nie na kontrolerze domeny Windows Server (instrukcja: [DELEGATION.md](docs/DELEGATION.md)); rzadkie karty Telefonowanie, Atrybuty systemu UNIX i replikacja haseł RODC: 🟡) |
| 7 | Wdrożenie i dodatki | Podpisany MSI, WDAC/AppLocker, zatwierdzanie „cztery oczy”, członkostwo czasowe (PAM) | ⬜ |
| W | Sternik Watchdog – monitor zmian (ścieżka równoległa) | Usługa na Linuksie (Debian, systemd) wykrywająca zmiany w AD z ustaleniem wykonawcy i źródła (WEF), treść GPO, historia 3 lata, powiadomienia e-mail / raport dzienny / Teams / webhook, zakładka Watchdog w programie Sternik AD | 🟡 wersja zapoznawcza (pakiety Debian od 0.3.0), czeka na pilotaż na kontrolerach Windows Server |
| U | Przegląd kont i wiadomości do użytkowników (ścieżka równoległa) | Wiadomości e-mail (SMTP) z szablonów z danymi konta (np. „hasło wygasa dnia …”) do jednego użytkownika z okna właściwości lub do wielu naraz, przegląd wszystkich kont (zablokowane, wygasłe i wygasające hasła i konta, nieaktywne, higiena haseł), uprawnienia kont (każde konto z prawami ponad zwykłego użytkownika domeny, z poziomem i ścieżką), kreator filtrów, automatyczne przypomnienia w usłudze Watchdog, korespondencja seryjna przez klasycznego Outlooka (pliki z adresami, odbiorcy z AD, pola, podgląd, test, dziennik „już wysłane”) i zapytania do właścicieli skrzynek współdzielonych | 🟡 (U1a – wiadomości ze Sternika AD z bezpośrednim SMTP, U1b – wysyłka przez usługę Watchdog, U1c – wiadomości sformatowane wklejone z Outlooka z obrazami osadzonymi, U1d – zwroty grzecznościowe z tytułem i płcią, U2 – przegląd stanu kont, U4 – uprawnienia kont: U4a z grup i ustawień kont z kreatorem filtrów, U4b z delegowań w ACL i U4c z uprawnień lokalnych z GPO: 🟡 zaimplementowane, czekają na pilotaż na Windows Server AD; U5 – Korespondencja (Outlook) i zapytania do właścicieli skrzynek: 🟡 zaimplementowane, czekają na pilotaż z klasycznym Outlookiem i Exchange; U3: ⬜) |
| C | Microsoft 365: Entra ID, Exchange Online, Teams i SharePoint (ścieżka równoległa) | Logowanie kontem administratora lub Czytelnika globalnego z automatycznym wykrywaniem ról (także kwalifikujących się w PIM) i dopasowaniem dostępnych funkcji; użytkownicy, grupy, licencje, MFA i logowania w Entra ID, skrzynki i uprawnienia w Exchange Online, Teams, SharePoint i OneDrive, powiązanie konta AD z kontem w Entra ID; Microsoft Graph i moduły PowerShell | ⬜ zaplanowane |
| T | Współpraca zespołu (ścieżka równoległa) | Kilku administratorów na różnych komputerach pracuje razem przez usługę Sternik Watchdog: panel „Wspólne” z obiektami przypiętymi dla zespołu (z notatką, autorem, „Przekaż do…”) i notatki do obiektów widoczne dla wszystkich przy koncie, grupie czy komputerze, odświeżane na żywo | ⬜ zaplanowane |
| K | Komputery i zasady grupy (GPO) (ścieżka równoległa) | Inwentarz i raporty komputerów, cykl życia kont komputerów, zdalne akcje przez WinRM; GPO w drzewie (tworzenie, łączenie z OU, kolejność, filtrowanie), edytor szablonów administracyjnych z najnowszych ADMX (Windows, Edge, Microsoft 365 Apps, Chrome, Firefox i inne) z aktualizacją magazynu centralnego, ustawienia zabezpieczeń, raport „co dostanie komputer”, czytelne ustawienia i diagnostyka zasad grupy, wyszukiwanie ustawień we wszystkich GPO, kopiowanie ustawień i porządki w GPO | 🟡 (K1 – komputery, K2 – GPO w drzewie, K3 – edytor ADMX z aktualizacją magazynu centralnego, K4 – ustawienia zabezpieczeń, K5 – raport „co dostanie komputer”, K6 – czytelność, wygoda edycji i diagnostyka i K7 – wyszukiwanie, kopiowanie ustawień i porządki w GPO: zaimplementowane, czekają na pilotaż na Windows Server AD) |
| E | Dzienniki zdarzeń: czytnik i analiza (ścieżka równoległa) | Czytanie dzienników zdarzeń DC, serwerów, stacji i plików `.evtx` z poziomu programu (dowolny kanał, wspólna oś czasu wielu komputerów, objaśnione pola i obiekty AD) oraz analizy: źródło blokady konta, rozpylanie haseł, Kerberos/RC4, NTLMv1, podpisywanie LDAP („kto przestanie działać”), historia logowań, zmiany kont i grup, GPO na komputerze, zdrowie DC, integralność inspekcji; osobno od Watchdoga, bez zapisu na dysku | 🟡 (E1 – czytnik –, E2 – źródło blokady konta, nieudane logowania, historia konta i grup oraz logowania na komputerze – i pierwszy etap E3 – gotowość na utwardzenie dla RC4, NTLM i podpisywania LDAP –: zaimplementowane, czekają na pilotaż na Windows Server AD) |
| P | Urząd certyfikacji (AD CS) i certyfikaty (ścieżka równoległa) | Przegląd PKI lasu na żywo z LDAP (urzędy, szablony z odczytanymi flagami i tym, kto może się zarejestrować, NTAuth, AIA, listy CRL, OID) ze zdrowiem w stylu `pkiview.msc`; przegląd bezpieczeństwa ESC1–ESC17 z naprawą w AD przez plan zmian z cofnięciem; karty *Opublikowane certyfikaty*, *Mapowania nazw* (silne mapowanie, KB5014754) i *Poświadczenia kluczy*, certyfikaty LDAPS/KDC na DC; osobne okno *Certyfikaty* z certyfikatami w katalogu, w folderze i w bazie urzędu; certyfikaty do podpisu dokumentów dla wielu osób naraz – w imieniu każdej z nich przez agenta rejestracji, z kluczem tylko w pamięci, z plikami `.pfx` i z hasłem dla każdej osoby – zamiast skryptów (pliki `.sig` w późniejszym wydaniu); wystawianie certyfikatów z szablonów urzędu, z objaśnieniem wymagań szablonu (dla użytkowników, komputerów, serwerów WWW z SAN i DC, z wniosków PKCS#10 z dowolnego systemu, w imieniu innych przez agenta rejestracji; odnowienie, żądania oczekujące) – także certyfikat HTTPS usługi Watchdog z wniosku hosta i certyfikat podpisywania kodu dla Sternika AD – jako akcja planu zmian z podglądem i audytem; praca z urzędem przez DCOM z kontem okna (wystawione, oczekujące, odwołane, zatwierdzanie, odwołanie, publikacja CRL); powiązania z Watchdogiem, dziennikami zdarzeń, GPO i powiadomieniami | 🟡 (P1 – przegląd PKI tylko do odczytu z LDAP: urzędy, NTAuth, listy CRL, zdrowie, certyfikaty LDAPS DC, szablony z uprawnieniami do rejestracji, przegląd bezpieczeństwa ESC, raport gotowości na silne mapowanie i NTAuth, karty certyfikatów na kontach: zaimplementowane, czeka na pilotaż na Windows Server AD z AD CS; P2a + P4a – okno Certyfikaty, certyfikaty do podpisu dla wielu osób (pliki .pfx; .sig później) i praca z urzędem: 🟡 wydane w 1.1.0, jeszcze nie uruchamiane na urzędzie przedsiębiorstwa; P3 – pierwsza część (naprawa uwag o szablonach certyfikatów przez plan zmian): zaimplementowana, czeka na pilotaż; P2b – pierwsza część (jeden certyfikat z pliku żądania albo dla serwera): zaimplementowana, czeka na pilotaż; reszta P2b i P3, P4b, P5: ⬜) |
| N | DNS i DHCP (ścieżka równoległa) | Strefy i rekordy DNS na żywo z AD (wszystkie partycje, rekordy zdekodowane z `dnsRecord`, starzenie i rekordy nieaktualne, warunkowe usługi przesyłania dalej, rekordy lokalizatora DC), przejście od komputera do jego rekordów, dzierżawy i rezerwacji; ustawienia serwerów DNS oraz zakresy, dzierżawy, rezerwacje, opcje, zasady i praca awaryjna DHCP przez WinRM/CIM albo RPC z kontem okna; przegląd bezpieczeństwa i zdrowia (kto może tworzyć rekordy, DnsAdmins, DnsUpdateProxy, niezabezpieczone aktualizacje dynamiczne, DHCP na DC, poświadczenia DNS, ochrona nazw, zakresy bliskie wyczerpania) z naprawą w AD przez plan zmian z cofnięciem; powiązania z komputerami, lokacjami i podsieciami, Koszem AD, dziennikami zdarzeń i Watchdogiem | 🟡 (pierwsza część N1 – strefy i rekordy DNS z AD, z wyszukiwaniem i eksportem CSV, oraz przegląd bezpieczeństwa DNS (*Narzędzia → Przegląd bezpieczeństwa DNS…*) – i pierwsza część N2 – zmiany rekordów w strefach AD przez plan zmian: zbudowane, nikt jeszcze nie widział ich na ekranie, nie próbowano z serwerem DNS Windows; instrukcja: [DNS.md](docs/DNS.md); pierwsza część N4 – DHCP tylko do odczytu: serwery z autoryzacją z AD, zakresy, opcje, dzierżawy i rezerwacje przez WinRM (*Narzędzia → Serwery DHCP…*) – zbudowana, nikt jeszcze nie widział jej na ekranie, nie próbowano na serwerze DHCP Windows; instrukcja: [DHCP.md](docs/DHCP.md); reszta N1, N2 i N4, N3 i N5: ⬜) |
| R | Okno PowerShell (ścieżka równoległa) | Konsola PowerShell 7 przy każdym oknie połączenia do doraźnych zapytań, zrzutów danych z AD i skryptów: wbudowane polecenia odczytu w sesji okna (ten sam DC, poświadczenia tylko w pamięci, bez RSAT) z bezpiecznie budowanymi filtrami LDAP, wyniki jako obiekty PowerShell do otwarcia w siatce programu, z przejściem do obiektu, eksport tylko do pliku wskazanego przez operatora; zapisy nigdy wprost do AD – polecenia Sternika AD i przetłumaczone polecenia RSAT trafiają do oczekującego planu zmian z podglądem, audytem i cofnięciem, pozostałe zapisy RSAT są odrzucane; zainstalowane moduły RSAT `ActiveDirectory` i `GroupPolicy` domyślnie skierowane na DC okna (`ActiveDirectory` także z poświadczeniami okna); bez historii poleceń i transkrypcji na dysku | 🟡 (R1 – okno i polecenia odczytu oraz większość R2 – zmiany istniejących obiektów, nowi użytkownicy, grupy, jednostki organizacyjne i kontakty oraz resety haseł przez oczekujący plan: zbudowane, nikt jeszcze nie widział ich na ekranie; instrukcja: [POWERSHELL.md](docs/POWERSHELL.md); reszta R2, R3: ⬜) |
| V | Odnowa interfejsu: wygląd, animacje, ikony (ścieżka równoległa) | Ten sam szkielet strony wszędzie (nagłówek strony z opisem i odnośnikiem do instrukcji, jeden wiersz stanu, karta paska narzędzi, treść), przycisk akcji z anulowaniem, wyszukiwanie w pasku tytułu – polecenia, strony, ustawienia i obiekty (Ctrl+K), obszary programu na widoku i strona startowa po połączeniu, jeden pasek listy, ustawienia jako karty, jeden styl okien dialogowych; tokeny projektowe (jasny, ciemny, wysoki kontrast, Mica tam, gdzie Windows ją daje, zwarta gęstość), katalog krótkich animacji z ustawieniem ograniczenia ruchu i nowy zestaw kolorowych ikon narysowanych dla projektu; wzorem łatwości obsługi są *Harden System Security* i *AppControl Manager*, bez kopiowania ich grafiki | 🟡 etapy V1 i V2 zbudowane: kolorowe ikony, tokeny projektowe i panele okna głównego, pierwsze animacje, ustawienia *Ikony*, *Tło* i *Animacje*; wiersz stanu, przycisk akcji z anulowaniem, plakietki stanu, puste listy i wiersze zastępcze na każdej stronie i w każdym oknie, a postęp na przycisku paska zadań w każdym oknie, które go ma – 18 z 41; okno dialogowe bez własnego przycisku pokazuje swój postęp tylko w wierszu stanu (V2 nie był jeszcze oglądany na ekranie); etap V5a – ustawienia jako karty, okno ustawień z wyszukiwaniem, eksportem i importem oraz nowymi ustawieniami – w 1.0.0, jeszcze nie oglądany na ekranie (notatka projektowa: [v5-settings.md](docs/dev/v5-settings.md)); V3–V7 zaplanowane (notatka projektowa: [v-interface-renewal.md](docs/dev/v-interface-renewal.md)) |
| S | Stabilizacja i gotowość do pilotażu (etap) | Wiarygodne testy, sprawdzenie gotowości środowiska, zgłaszanie problemów bez danych katalogu, jedna lista kontrolna pilotażu na Windows Server AD | 🟡 (lista kontrolna: [PILOTAZ.md](docs/PILOTAZ.md)) |

Szczegóły każdej fazy są poniżej – kliknij, aby rozwinąć.

### Faza 0 – Fundamenty ✅

**Cel:** podjąć decyzje technologiczne, zweryfikować ryzyka LDAP i przygotować bazę inżynierską.

<details>
<summary><b>Szczegóły fazy 0</b> – rozwiązanie, laboratorium, rdzeń LDAP, CI</summary>

- ✅ Rozwiązanie `.slnx`: `AdMng.Core`, `AdMng.Directory`, `AdMng.Presentation` (ViewModele bez WPF), `AdMng.App` (WPF),
  projekty testów; centralne wersje pakietów; ostrzeżenia traktowane jak błędy.
- ✅ Rdzeń: DN (RFC 4514, polskie znaki), filtry LDAP z escapingiem (RFC 4515) i regułami AD (bit AND/OR, IN_CHAIN, ANR),
  flagi `userAccountControl`/`groupType`, konwersje FILETIME/GeneralizedTime/SID/GUID, model obiektu i schematu, mapowanie
  błędów AD (`0000052D`, `data 775`…).
- ✅ Kontrakty: sesja katalogu przypięta do DC, silnik zmian (plan → wykonanie → rollback), szablony, CSV, dziennik sesji.
- ✅ Laboratorium Samba AD DC z danymi „polskiej firmy” (OU wg działów i lokalizacji, konta zablokowane, delegacja helpdesk),
  uruchamiane lokalnie i w CI.
- ✅ Prototyp wydajności S.DS.P: bind 16 ms, pierwsza strona 100 obiektów 65 ms, VLV/ASQ/`allowedAttributesEffective` działają.
- ✅ CI (GitHub Actions): build i testy na Windows, publikacja `AdMng.exe`, testy integracyjne na Ubuntu z Samba DC.
- ✅ Dokumentacja: architektura, ADR, research.

**Kryteria ukończenia:** build bez ostrzeżeń na Windows i Linux; testy jednostkowe i integracyjne zielone w CI. ✅

**Do zrobienia na laboratorium Windows Server 2025** (przeniesione do fazy 1): pomiar listy 100 000 obiektów (paging vs VLV),
logowanie Kerberos z wymuszonym podpisywaniem i channel binding, test „żadnych danych na dysku” (skan profilu po sesji).

</details>

### Faza 1 – MVP: codzienna praca zamiast ADUC 🟡

**Cel:** helpdesk i administratorzy mogą wykonywać codzienne czynności szybciej niż w `dsa.msc`.

<details>
<summary><b>Szczegóły fazy 1</b> – stan realizacji, połączenie, listy, wyszukiwanie, właściwości, akcje</summary>

#### Stan realizacji

- ✅ **Połączenie:** bieżące konto Windows lub inne poświadczenia, Kerberos z podpisywaniem i szyfrowaniem, LDAPS,
  StartTLS; wykrywanie domeny i kontrolerów (DsGetDcName, lokacja), wybór DC przy łączeniu, profile połączeń bez haseł,
  pasek tożsamości z ostrzeżeniem dla kont uprzywilejowanych, komunikaty błędów AD po polsku i angielsku,
  **„Zmień kontroler domeny…”** w trakcie sesji (lista DC z lokacją, GC, RODC i emulatorem PDC, „dowolny zapisywalny
  DC w mojej lokacji”, bez ponownego wpisywania hasła; otwarte karty przeładowują się z nowego DC).
- ✅ **Nawigacja i listy:** drzewo ładowane leniwie, „Funkcje zaawansowane”, listy bez limitu 2000 (strony
  strumieniowane, wirtualizacja), sortowanie, wybór kolumn z atrybutów schematu, nazwy z display specifiers (`CN=415`),
  znaczniki stanu, pasek adresu (DN lub ścieżka), Wstecz/Dalej/W górę, karty (Ctrl+T, Ctrl+Enter), panel szczegółów,
  „stan na godz.”, szybkie filtry po stronie serwera, **odświeżanie list na żywo** (powiadomienia LDAP o zmianach),
  **kontenery dobrze znane rozpoznawane po WKGUID** (`wellKnownObjects`: znacznik w drzewie, domyślny kontener nowych
  użytkowników, grup i komputerów – także po `redirusr`/`redircmp`), **lista wirtualna VLV** dla kontenerów powyżej
  5000 obiektów (strony czytane w trakcie przewijania, sortowanie, szybki filtr i wyszukiwanie po wpisaniu na serwerze).
- ✅ **Wyszukiwanie:** ANR w trakcie pisania (Ctrl+E), Znajdź (Ctrl+F) z kategoriami i własnym filtrem LDAP, okno wyboru
  obiektów, paleta poleceń (Ctrl+K).
- ✅ **Właściwości:** wszystkie karty z tabeli poniżej, okna niemodalne, pola niedozwolone dla operatora tylko do odczytu
  (`allowedAttributesEffective`), członkostwo bezpośrednie **i pełne (zagnieżdżone)**, grupy z > 1500 członkami,
  **„Godziny logowania…”** (siatka tygodnia w czasie lokalnym jak w ADUC; także zbiorczo w edytorze).
- ✅ **Akcje:** wszystkie z listy poniżej, a także nowy `inetOrgPerson`, historia poleceń PowerShell i dziennik sesji.
  Pojedyncze zmiany przechodzą przez ten sam silnik zmian (walidacja, dziennik, PowerShell), ale **pojedynczej zmiany
  z karty właściwości lub z menu nie da się jeszcze cofnąć** – cofanie z dziennika sesji jest w planach; *Cofnij* mają
  edytor zbiorczy, kreator zakładania wielu kont i podgląd planu zmian zasad grupy.
- ✅ **Jakość:** PL/EN bez restartu, motyw jasny/ciemny/systemowy (Fluent), skróty jak w ADUC, testy UI (UI Automation)
  i test dymny opublikowanego `AdMng.exe` w CI.
- ✅ **Szybkie kopiowanie:** przycisk „Kopiuj” przy adresie e-mail, UPN, loginie, telefonach i innych wartościach w
  panelu szczegółów i na kartach właściwości, Ctrl+C na liście obiektów (widoczne kolumny, tabulatory), „Kopiuj jako…”
  dla wielu obiektów naraz (adresy e-mail jako lista dla Outlooka, Ctrl+Shift+M) – szczegóły w sekcji
  [Kopiowanie wartości](#kopiowanie-wartości-) poniżej.
- ✅ **Zakres funkcjonalny fazy 1 jest kompletny** – ostatnie braki (kopiowanie wartości, „Zmień kontroler domeny” w
  trakcie sesji, „Godziny logowania”, kontenery dobrze znane po WKGUID, VLV na listach bardzo dużych OU) są gotowe;
  projekty: [kopiowanie](docs/dev/phase1-copy.md), [zmiana DC](docs/dev/phase1-changedc.md),
  [godziny logowania](docs/dev/phase1-logonhours.md), [WKGUID i VLV](docs/dev/phase1-navigation.md).
- ➡ **Przeniesione do kolejnych faz:** „Kopiuj użytkownika” (faza 3, tam już zaimplementowane), edycja pól opartych
  o ACL (faza 5; już zbudowana, zob. niżej).
- 🟡 **Do weryfikacji na Windows Server:** pilotaż, pomiar 100 000 obiektów, Kerberos z wymuszonym channel binding,
  test „żadnych danych na dysku”, wysoki kontrast i czytnik ekranu.

#### Połączenie i sesja
- Logowanie bieżącym kontem Windows lub innymi poświadczeniami; Kerberos z podpisywaniem i szyfrowaniem, LDAPS, StartTLS.
- Wykrywanie domeny komputera i kontrolerów (DsGetDcName, lokacja), wybór DC przy łączeniu.
- „Zmień kontroler domeny…” w trakcie sesji (menu *Plik*, menu kontekstowe domeny w drzewie, paleta poleceń): lista DC
  domeny z lokacją, „Twoja lokacja”, GC, RODC i emulatorem PDC, wpisanie nazwy ręcznie albo „dowolny zapisywalny DC w
  mojej lokacji”; nowa sesja powstaje z poświadczeniem bieżącej (bez ponownego wpisywania hasła) i zastępuje ją dopiero
  po sprawdzeniu (ta sama domena, inny DC) – błąd lub anulowanie zostawia bieżącą. Opcjonalnie zapis wybranego DC w
  profilu połączenia; zmiana trafia do dziennika sesji.
- Profile połączeń (bez haseł), pasek tożsamości z wyróżnieniem kont uprzywilejowanych, zrozumiałe komunikaty błędów PL/EN.
- ✅ **Wiele połączeń jednocześnie** – okno główne na połączenie (osobny zakres DI, sesja, hasło tylko w pamięci, zadania w
  tle, dziennik sesji): *Plik → Nowe połączenie w nowym oknie…* (Ctrl+Shift+N, paleta poleceń, plakietka połączenia),
  przełącznik okien w plakietce i palecie („Przejdź do okna: …”), kolor okna w profilu połączenia, domena w tytule, w
  nagłówkach okien dialogowych i w treści potwierdzeń, *Zamknij okno* / *Zakończ program*
  ([dev/multi-window.md](docs/dev/multi-window.md)).
- ✅ **Porównanie obiektu z obiektem w innym połączeniu** – okno *Porównanie* (niemodalne, jedno na wywołanie):
  wybór drugiego połączenia i reguły dopasowania (automatycznie, sAMAccountName, prefiks UPN, e-mail, nazwa, wskazany
  obiekt), lista kandydatów przy niejednoznacznym wyniku, nagłówki obu stron w kolorach ich połączeń, zakładki
  *Atrybuty* (tylko różnice, atrybuty zmienne i identyfikujące, adresy bez domeny, filtr, wartości zaznaczonego wiersza
  z oznaczeniem *tylko A / tylko B / wspólne*, Ctrl+C), *Członkostwo* i *Członkowie* (zagnieżdżone odczytywane w tle),
  baner „ten sam obiekt widziany przez dwa konta”, *Odśwież* po zmianie kontrolera drugiego okna, eksport CSV na żądanie.
  Odczyt każdej strony przez jej własną, przypiętą sesję (najwyżej 2 jednoczesne żądania do drugiego okna), bez
  żadnej ścieżki zapisu ([dev/multi-window.md, rozdział 8](docs/dev/multi-window.md#8-comparison-of-objects-between-two-connections)).

#### Nawigacja i listy
- Drzewo domeny/OU ładowane leniwie, przełącznik „Funkcje zaawansowane”; kontenery dobrze znane rozpoznawane po WKGUID
  (`wellKnownObjects`/`otherWellKnownObjects` głowy domeny – znacznik i opis roli w drzewie, także po przekierowaniu
  `redirusr`/`redircmp`); „Nowy użytkownik/grupa/kontakt/komputer” z karty domeny, wyników wyszukiwania lub widoku
  tworzy obiekt w domyślnym kontenerze Users/Computers.
- Listy bez limitu 2000: wyniki strumieniowane stronami, wirtualizacja, sortowanie, wybór kolumn z atrybutów schematu,
  nazwy kolumn z polskich display specifiers (jak w polskim ADUC), znaczniki stanu (wyłączone, zablokowane, chronione).
- Bardzo duże kontenery (powyżej 5000 obiektów) jako lista wirtualna VLV: kontroler sortuje i zwraca tylko oglądane
  strony (200 wierszy, w pamięci najwyżej 12 stron), wyszukiwanie po wpisaniu przez `seek` VLV, szybki filtr po stronie
  serwera, odświeżanie na żywo widocznych stron; znacznik „Lista wirtualna (VLV)” na pasku stanu.
- Pasek adresu (DN lub ścieżka), historia Wstecz/Dalej, karty, panel szczegółów z szybkimi akcjami, „stan na godz.”.
- Szybkie filtry (chipy) wykonywane po stronie serwera: wyłączone, zablokowane, nieaktywne > N dni, hasło nigdy nie wygasa,
  wymagana zmiana hasła, wygasłe/wygasające konta, puste grupy.

#### Wyszukiwanie
- Globalne wyszukiwanie w trakcie pisania (ANR, Ctrl+E), Znajdź (Ctrl+F) z kategoriami jak w ADUC i własnym filtrem LDAP,
  okno wyboru obiektów (zamiennik „Wybierz użytkowników, komputery lub grupy”).

#### Właściwości (okna niemodalne, pola niedozwolone dla operatora tylko do odczytu)

| Typ obiektu | Karty |
|---|---|
| Użytkownik | Ogólne, Adres (c + co + countryCode), Konto (flagi, wygasanie „koniec dnia”, UPN z sufiksami, godziny logowania), Profil, Telefony, Organizacja, Członek grup (z grupą podstawową), Telefonowanie i Atrybuty systemu UNIX (faza 6, gdy ma je schemat), Adresy e-mail, Obiekt, Edytor atrybutów |
| Komputer | Ogólne (rola), System operacyjny, Członek grup, Delegowanie (podgląd), Zasady replikacji haseł (kontrolery domeny tylko do odczytu, faza 6), Lokalizacja, Zarządzany przez, Telefonowanie (faza 6), Obiekt, Edytor atrybutów |
| Grupa | Ogólne (zakres/typ z regułami konwersji), Członkowie (> 1500 przez ranged retrieval), Członek grup, Zarządzany przez, Atrybuty systemu UNIX (GID, faza 6), Adresy e-mail, Obiekt, Edytor atrybutów |
| Kontakt | Ogólne, Adres, Telefony, Organizacja, Członek grup, Adresy e-mail, Obiekt, Edytor atrybutów |
| Jednostka organizacyjna | Ogólne, Zarządzany przez, Obiekt, Edytor atrybutów |

#### Akcje
- Reset hasła (wpisane lub wygenerowane, wymuszenie zmiany, odblokowanie), włącz/wyłącz, odblokuj, dodaj do grupy,
  przenieś (okno i przeciągnij-upuść), zmień nazwę (F2), usuń (ostrzeżenia, usuwanie poddrzewa za potwierdzeniem),
  nowy użytkownik/grupa/OU/komputer/kontakt, eksport listy do CSV, kopiowanie wartości (Ctrl+C, „Kopiuj jako…”).
- Każda zmiana (także pojedyncza) przechodzi przez silnik zmian: walidacja, dziennik sesji, historia PowerShell (cofanie
  – zob. wyżej).

#### Kopiowanie wartości ✅

Wartość kopiuje się jednym kliknięciem albo skrótem – bez zaznaczania tekstu w polu i bez dodatkowych okien. Projekt:
[docs/dev/phase1-copy.md](docs/dev/phase1-copy.md).

- **Przycisk kopiowania jednym kliknięciem** przy wartościach w **panelu szczegółów** (adres e-mail, UPN, nazwa
  logowania `sAMAccountName` i `DOMENA\login`, nazwa wyświetlana, telefon i komórka, numer/identyfikator pracownika,
  stanowisko, dział, firma, menedżer, nazwa, ścieżka i DN) i na kartach właściwości (e-mail, nazwa wyświetlana, nazwa
  logowania z przyciskiem `DOMENA\`, telefony, stanowisko, dział, firma, biuro, UPN, menedżer, pola karty *Obiekt*).
  Potwierdzenie to krótki komunikat „Skopiowano: …” (bez okna, czytany przez czytnik ekranu) i znacznik ✓ na przycisku;
  gdy schowek jest zajęty przez inny program, zamiast potwierdzenia pojawia się ostrzeżenie. Wartości w panelu
  szczegółów dają się też zaznaczyć myszą.
- **Ctrl+C na liście obiektów:** zaznaczone wiersze (w kolejności listy) z widocznymi kolumnami jako tekst rozdzielany
  tabulatorami – do Excela, Teams czy zgłoszenia w helpdesku; „Kopiuj wiersze z nagłówkami” dodaje nagłówki kolumn.
  Wartości zaczynające się od `=`, `+`, `-`, `@` dostają apostrof (ochrona przed formułami jak w eksporcie CSV), z
  wyjątkiem liczb i numerów telefonów. DN zaznaczonych obiektów kopiuje Ctrl+Shift+C.
- **„Kopiuj jako…”** w menu kontekstowym, w menu *Akcja*, na pasku narzędzi i w palecie poleceń (Ctrl+K, kategoria
  „Kopiuj jako”): adres e-mail, UPN, nazwa logowania, `DOMENA\login`, nazwa, nazwa wyświetlana, DN, ścieżka kanoniczna,
  GUID, SID – dla jednego lub wielu obiektów (wartości czytane na żywo z kontrolera sesji, po jednej w wierszu). Adresy
  e-mail (Ctrl+Shift+M) trafiają do schowka jako lista rozdzielana `; `, gotowa do pola „Do” w Outlooku; obiekty bez
  adresu są pomijane, a komunikat mówi, ile ich było.
- **Kopiowanie z list na kartach:** pojedynczy adres z karty *Adresy e-mail* bez prefiksu `smtp:` (przycisk, menu,
  Ctrl+C), nazwa (Ctrl+C), DN (Ctrl+Shift+C) i adres e-mail z *Członek grup* i *Członkowie*, adresy e-mail wszystkich
  członków grupy dla Outlooka, wpis dziennika sesji (Ctrl+C), szczegóły zdarzenia Watchdoga.
- **Bezpieczeństwo:** wartości poufne (hasła, LAPS, BitLocker, atrybuty oznaczone w schemacie jako poufne) nie są
  kopiowane tymi poleceniami – kolumny z nimi są pomijane przy Ctrl+C (komunikat mówi które); skopiować je można tylko
  po jawnym odsłonięciu w Edytorze atrybutów, z wykluczeniem z historii schowka i wyczyszczeniem po 60 s. Kopiowanie
  niczego nie zapisuje na dysku (zasada „zero lokalnych danych”).
- Teksty przycisków i potwierdzeń po polsku i angielsku, obsługa z klawiatury (przyciski kopiowania są w kolejności Tab,
  z nazwą „Kopiuj: …” dla czytnika ekranu), testy jednostkowe i testy UI (CI Windows).

#### Jakość
- PL/EN bez restartu, motyw jasny/ciemny, skróty jak w ADUC (F5, Del, F2, Alt+Enter, Ctrl+F) + Ctrl+K, dostępność
  (UI Automation, klawiatura, wysoki kontrast).

**Kryteria ukończenia**
- Pilotaż: ~5 osób z helpdesku pracuje równolegle z ADUC przez 2 tygodnie.
- Wartości wyświetlane identycznie jak w ADUC na laboratorium Windows (kraj, godziny logowania, wygasanie konta, zakres grupy).
- Konto helpdesk widzi poprawnie zablokowane pola i dostaje zrozumiałe komunikaty (odmowa dostępu, polityka haseł).
- Pierwsza strona dużego OU < 300 ms w sieci LAN, brak „zamrożeń” UI.
- Test „żadnych danych katalogu na dysku” zaliczony.

</details>

### Faza 2 – Edycja zbiorcza v1 (kluczowa) 🟡

**Cel:** bezpieczne, przewidywalne i odwracalne zmiany na setkach i tysiącach obiektów.

<details>
<summary><b>Szczegóły fazy 2</b> – operacje, potok zmian, import CSV, kryteria ukończenia</summary>

#### Stan realizacji

- ✅ Edytor zbiorczy (Ctrl+Shift+B) ze wszystkimi operacjami z tabeli poniżej, cały potok 1–6, „ponów nieudane”,
  cofanie, eksport podglądu i raportu do CSV, skrypt PowerShell, import CSV aktualizujący obiekty (z wykrywaniem
  separatora i kodowania, także cp1250 z polskiego Excela, i ochroną przed formułami w eksporcie).
- ✅ Wykonanie z ograniczoną równoległością, ponawianiem błędów przejściowych i współbieżnością optymistyczną (atomowe
  „usuń starą wartość + dodaj nową” – zmiana wprowadzona przez kogoś innego po podglądzie kończy się konfliktem, a nie
  nadpisaniem). Paczki ponad próg z ustawień albo z usuwaniem, przenoszeniem lub resetem haseł wymagają wpisania liczby
  obiektów.
- ✅ Hasła wygenerowane przy resecie istnieją tylko w pamięci; eksport wyników z hasłami wyłącznie na wyraźne polecenie,
  z ostrzeżeniem przed nadpisaniem niezapisanych haseł.
- 🟡 Kryteria ukończenia: konflikty, cofanie i plan PowerShell są pokryte testami automatycznymi (także na laboratorium
  Samba); paczka 5000 obiektów i porównanie z `-WhatIf` na Windows Server – do zrobienia.

#### Źródła zaznaczenia
- Zaznaczenie wielu obiektów na liście, wynik wyszukiwania, szybki filtr lub zapisany widok, plik CSV.

#### Operacje (użytkownicy, komputery, grupy, kontakty)

| Operacja | Szczegóły |
|---|---|
| Ustaw atrybut | Wartość stała lub szablon: `{givenName\|nodiacritics\|lower}.{sn\|nodiacritics\|lower}@firma.pl` |
| Wyczyść atrybut | Z kontrolą atrybutów obowiązkowych |
| Dodaj / usuń wartości | Atrybuty wielowartościowe (np. `proxyAddresses`, `otherTelephone`) – idempotentnie |
| Znajdź i zamień | Tekst lub wyrażenie regularne |
| Konto | Włącz/wyłącz, odblokuj, flagi (hasło nigdy nie wygasa, karta inteligentna…), wymuszenie zmiany hasła, data wygaśnięcia, godziny logowania (ta sama siatka co na karcie Konto) |
| Reset haseł | Unikalne hasła generowane kryptograficznie lub jedno hasło; eksport wyników tylko za wyraźną zgodą |
| Przenieś / zmień nazwę | Do wskazanego OU; nowa nazwa z szablonu |
| Grupy | Dodaj do grup / usuń z grup (wiele-do-wielu) |
| Usuń | Osobno, z potwierdzeniem przez wpisanie liczby obiektów |

#### Potok
1. **Plan** – świeży odczyt bieżących wartości z przypiętego DC, renderowanie szablonów, pominięcie zmian bez efektu.
2. **Walidacja** – schemat (typ, jedno-/wielowartościowość, długość), uprawnienia operatora (`allowedAttributesEffective`),
   unikalność (`sAMAccountName`, UPN, mail – w AD i w obrębie paczki), obiekty chronione (adminCount=1, krytyczne systemowe,
   konta wbudowane).
3. **Podgląd różnic** – „przed → po” dla każdego obiektu i atrybutu, filtry (zmiany / ostrzeżenia / błędy / bez zmian),
   wykluczanie pojedynczych obiektów, eksport podglądu do CSV, **równoważny skrypt PowerShell**.
4. **Wykonanie** – w tle, z postępem i anulowaniem; ograniczona równoległość; ponawianie błędów przejściowych;
   **współbieżność optymistyczna** (zmiana wprowadzona przez kogoś innego po podglądzie nie zostanie nadpisana);
   zamknięcie okna w trakcie wykonania pyta: zatrzymać i zamknąć, zamknąć i kontynuować w tle czy nie zamykać.
5. **Raport** – status każdego obiektu, kody błędów AD po polsku, „ponów nieudane”, eksport CSV.
6. **Cofnięcie** – plan odwrotny z zapamiętanych (w pamięci) starych wartości, przez ten sam podgląd.

#### Import CSV (aktualizacja istniejących obiektów)
- Automatyczne wykrycie separatora (`;` z polskiego Excela, `,`, tab), UTF-8/BOM, klucz: `sAMAccountName`, UPN, mail,
  `employeeID`, DN lub `objectGUID`; mapowanie kolumn na atrybuty (automatyczne po nazwie LDAP lub polskiej etykiecie);
  puste komórki: pomiń lub wyczyść; wiersze nieznalezione/niejednoznaczne jako błędy w podglądzie.

**Kryteria ukończenia**
- Paczka 5000 obiektów na laboratorium bez przeciążenia DC (limit współbieżności, brak alarmów opóźnień LDAP).
- Wstrzyknięte równoległe zmiany wykrywane jako konflikty.
- Cofnięcie przywraca 100% odwracalnych zmian (testy automatyczne).
- Wygenerowany PowerShell z `-WhatIf` daje te same zmiany co plan.

</details>

### Faza 3 – Edycja zbiorcza v2 i zakładanie kont ⬜ (zakładanie wielu kont: 🟡)

**Cel:** zakładanie kont z CSV i szablonów przypisanych do OU, przypisywanie kart RFID użytkownikom, edytor arkuszowy,
koszyk obiektów, kreatory (nieaktywne konta, zmiana nazwiska) i pełna obsługa poczty. Pierwsza część – kreator
**Zakładanie wielu kont** (F3) – ma pierwszą wersję; **przypisywanie kart RFID** weszło do 0.17.0, a **wyszukiwanie
właściciela karty** – do 1.0.0. Pierwsze wersje mają też kopiowanie konta, operacje z przewodnikiem, wklejona lista
i koszyk, adresy e-mail wielu odbiorców oraz synchronizacja członków grupy.

<details>
<summary><b>Szczegóły fazy 3</b> – zakładanie wielu kont, karty RFID, szablony per OU, edytor arkuszowy, kreatory, poczta</summary>

#### Stan realizacji

- 🟡 **F3 – Zakładanie wielu kont** (paleta `new.bulkCreate` *Wiele kont…*, *Akcja → Nowy*, *Nowy* w menu drzewa i
  listy, *Wiele naraz…* w oknie nowego obiektu). Kreator w edytorze zbiorczym, w czterech krokach: **Dane** – wklejanie
  z Excela, LibreOffice Calc i Arkuszy Google (tekst schowka, tabela HTML tylko w razie potrzeby), pliki CSV (także
  cp1250 i UTF-16) i `.xlsx`, wpisywanie w tabeli, nagłówki wykrywane także pod tytułem arkusza, obsługa pułapek Excela
  (wartości błędów, zapis naukowy, Alt+Enter, scalone komórki); **Kolumny** – przypisanie do dowolnego atrybutu ze
  schematu (także `extensionAttribute1–15`) po polskich i angielskich nagłówkach i po zawartości, *Imię i nazwisko*,
  menedżer, grupy, kraj, data wygaśnięcia, kolumny tylko do wzorców, kolumny z hasłami nigdy nieużywane; **Nazwy i
  opcje** – wzorce z transliteracją polskich znaków i licznikiem `{$nr:start[:cyfry[:krok]]}` (*Konta numerowane
  (kd201…)*: kolejny numer po najwyższym w domenie, bez numerów z Kosza AD), sufiks UPN, kolizje (`jan.kowalski2`,
  *Jan Kowalski (2)*), hasła generowane albo jedno dla wszystkich, wymuszona zmiana hasła, grupy, opcje Microsoft 365 /
  Exchange (główny adres SMTP, UPN = adres e-mail – domyślnie wyłączone), profile nazewnictwa domyślne dla kontenera
  (bez danych i haseł); **Sprawdzenie** – każdy wiersz z wyliczonymi wartościami, stanem i uwagami (zajęte w AD i w
  arkuszu, możliwe istniejące konto tej osoby, menedżer niejednoznaczny), poprawianie komórek, wykluczanie wierszy,
  filtry, unikalność UPN i adresów w całym lesie (wykaz globalny tego samego DC). Dalej zwykły potok: plan zmian z
  podglądem i PowerShell (`New-ADUser … Read-Host -AsSecureString`), wykonanie zaczynające się od jednego konta na próbę,
  wyniki z hasłami tylko w pamięci (bezpieczne kopiowanie, eksport tylko na żądanie), *Ponów nieudane* i *Cofnij*
  wszystkiego, co utworzyło okno. Także kontakty, grupy (zakres i typ) i komputery (losowe hasło konta, prawo
  dołączenia). Sprawdzone testami na fałszywym katalogu z polskimi danymi (5 000 wierszy), na laboratorium Samba i
  testami UI (zrzuty 40–43 – tylko CI na Windows); las z wieloma domenami i reguły kont komputerów Windows – pilotaż.
  Opis: [docs/ZAKLADANIE-KONT.md](docs/ZAKLADANIE-KONT.md), projekt:
  [docs/dev/phase3-bulk-create.md](docs/dev/phase3-bulk-create.md).
- 🟡 **Przypisywanie kart RFID** (0.17.0; menu *Akcja* i menu kontekstowe listy → *Przypisz karty…*, dla zaznaczonych
  użytkowników). Edytor zbiorczy z własnym pierwszym krokiem, *Skanowanie kart*: karty MIFARE Classic 1K
  skanuje się jedną po drugiej czytnikiem w trybie klawiatury (np. Elatec TWN4), a każdy skan wpisuje UID karty do
  wybranego atrybutu (domyślnie `serialNumber`) w formacie, którego oczekuje system kontroli dostępu – do znalezienia
  przez sprawdzenie czytnika i *Porównaj z zapisaną kartą*. Każdy skan jest od razu sprawdzany z kartami już
  przypisanymi w domenie, także zapisanymi w innym formacie; *Cofnij ostatni skan*, przeniesienie karty do innej
  osoby, zastąpienie i pominięcie; ochrona przed odczytem w innych oknach programu; dźwięki; eksport kart jeszcze
  niezapisanych. Potem zwykłe kroki *Podgląd*, *Wykonanie* (z *Ponów nieudane*) i cofnięcie. Numery kart, zdjęcia
  i lista osób są tylko w pamięci. Sprawdzone testami na fałszywym katalogu, na laboratorium Samba i testami
  interfejsu na Windows, które symulują klawisze czytnika; z prawdziwym czytnikiem jeszcze niczego nie wypróbowano.
  Instrukcja: [docs/KARTY.md](docs/KARTY.md), projekt:
  [docs/dev/phase3-card-assignment.md](docs/dev/phase3-card-assignment.md).
- 🟡 **Wyszukiwanie właściciela karty** (1.0.0; *Narzędzia → Znajdź właściciela karty…*, Ctrl+Shift+K,
  paleta „kart”). Zeskanowana karta albo wpisany wydrukowany numer jest szukany jednym wyszukiwaniem osób
  (użytkowników, `inetOrgPerson`, kontaktów) domeny okna: w atrybucie karty z *Przypisz karty* i w najwyżej dwóch
  atrybutach z *Szukaj także w* – np. we własnym `uLLegPracCSN`, który zapisuje inny system, przeszukiwanym bez
  zapisywania go przez Sternika AD – w każdym typowym zapisie (szesnastkowo i dziesiętnie, obie kolejności bajtów,
  separatory, zera wiodące). Odpowiedź pokazuje zdjęcie, nazwisko, nazwę logowania, dział, stan konta i to, jak karta
  jest zapisana; kilku właścicieli, brak właściciela z *Przeszukaj wszystkie zapisane wartości*, *Otwórz właściwości*,
  *Pokaż w drzewie*, *Kopiuj*, *Przypisz nową kartę…* (nowa karta zastępuje zgubioną, przez przejście) i *Użyj tego
  formatu przy przypisywaniu kart*; historia 20 ostatnich wyszukiwań tylko w pamięci. Wystarczy prawo odczytu; gdy okno
  jest otwarte, ochrona okien z kartami obejmuje pozostałe okna programu. Tylko atrybuty tekstowe i cyfrowe (liczbowe i
  binarne, gdy będzie znany atrybut właściciela). Sprawdzone testami na fałszywym katalogu, na laboratorium Samba
  (szybkość zmierzona raz przy 20 000 osób) i testami interfejsu na Windows; z prawdziwym czytnikiem jeszcze niczego nie
  wypróbowano. Instrukcja: [docs/KARTY.md, rozdziały 11–12](docs/KARTY.md#11-wyszukiwanie-właściciela-karty), projekt:
  [docs/dev/phase3-card-lookup.md](docs/dev/phase3-card-lookup.md).
- 🟡 **Kopiowanie konta** (*Kopiuj…* z ADUC; menu kontekstowe listy, menu *Akcja* i paleta poleceń, dla jednego konta
  `user` albo `inetOrgPerson`): nowe konto przejmuje atrybuty oznaczone w schemacie jako kopiowane, opcje konta, ścieżki
  profilu i członkostwa w grupach, nazwy bierze z reguł nazewnictwa, hasło wpisane albo wygenerowane; plan zmian
  z podglądem i *Cofnij*. Sprawdzone testami na fałszywym katalogu; także testami UI na Windows; jeszcze nie na kontrolerze domeny Windows Server. Instrukcja:
  [docs/ZAKLADANIE-KONT.md, rozdział 13](docs/ZAKLADANIE-KONT.md#13-kopiowanie-istniejącego-konta-kopiuj), projekt:
  [docs/dev/p3-copy-user.md](docs/dev/p3-copy-user.md).
- 🟡 **Wklejona lista i koszyk obiektów** (*Narzędzia → Wklej listę…* i *Narzędzia → Koszyk…*, *Dodaj do koszyka* na
  listach i w wynikach wyszukiwania): nazwy logowania, UPN, adresy e-mail, identyfikatory pracownika, nazwy wyświetlane
  lub DN, wklejone albo wczytane z pliku `.txt`, `.csv` lub `.xlsx`, są wyszukiwane w domenie okna; koszyk zbiera
  znalezione obiekty oraz obiekty z różnych OU i przekazuje je do edytora zbiorczego, wyciągania wartości, wiadomości,
  korespondencji albo do schowka. Sprawdzone testami na fałszywym katalogu; jeszcze nie na kontrolerze domeny Windows
  Server. Instrukcja: [docs/PASTE-LIST.md](docs/PASTE-LIST.md), projekt:
  [docs/dev/p3-paste-list.md](docs/dev/p3-paste-list.md).
- 🟡 **Zmiana nazwiska, zmiana sufiksu UPN i kopiowanie członkostw** (*Zmień nazwisko…* na jednym użytkowniku, *Zmień
  sufiks UPN…* na zaznaczeniu, jednostce organizacyjnej lub grupie, *Kopiuj członkostwa…* na jednym użytkowniku lub
  komputerze; menu kontekstowe, menu *Akcja* i paleta poleceń): nowe nazwisko podpowiada nazwę wyświetlaną, nazwę
  obiektu, nazwy logowania i adres – w formacie konta albo według reguł nazw; zmiana sufiksu pokazuje obecną i nową nazwę
  logowania każdego konta i pomija, chroni lub oznacza te, które powinna; *Kopiuj członkostwa* tylko dodaje wybrane konta
  do grup konta źródłowego. Wszystkie przez plan zmian z podglądem i *Cofnij*. Sprawdzone testami na fałszywym katalogu;
  jeszcze nie na kontrolerze domeny Windows Server. Instrukcja: [docs/WIZARDS.md](docs/WIZARDS.md), projekt:
  [docs/dev/p3-wizards.md](docs/dev/p3-wizards.md).
- 🟡 **Synchronizacja członkostwa grupy** (*Synchronizuj członków…* na jednej grupie albo *Narzędzia →
  Synchronizacja członków grupy…*): bezpośredni członkowie porównani z wklejoną listą, plikiem lub zapytaniem;
  dodawanie i – tylko na życzenie – usuwanie jako osobne kroki planu zmian z podglądem i *Cofnij*, przy grupach
  uprzywilejowanych ostrzeżenie i wpisanie nazwy grupy. Sprawdzone testami na fałszywym katalogu; jeszcze nie na
  kontrolerze domeny Windows Server. Instrukcja: [docs/GROUP-SYNC.md](docs/GROUP-SYNC.md), projekt:
  [docs/dev/p3-group-sync.md](docs/dev/p3-group-sync.md).
- 🟡 **Adresy e-mail wielu odbiorców** (*Adresy e-mail…* na zaznaczeniu, jednostce organizacyjnej lub grupie, *Adresy
  e-mail członków…* na jednej grupie; menu kontekstowe, menu *Akcja* i paleta poleceń): dodanie aliasu, ustawienie adresu
  głównego według wzorca, usunięcie aliasów domeny, wyrównanie `mail`, ukrycie na listach adresów i pokazanie, dla wielu
  użytkowników, grup i kontaktów naraz, ze sprawdzeniem unikalności w całym lesie i planem zmian z podglądem i *Cofnij*;
  tylko atrybuty AD, bez serwera Exchange. Sprawdzone testami na fałszywym katalogu; jeszcze nie w domenie Windows Server
  z Exchange. Instrukcja: [docs/E-MAIL.md](docs/E-MAIL.md), projekt:
  [docs/dev/p3-mail-addresses.md](docs/dev/p3-mail-addresses.md).
- 🟡 **Atrybuty Exchange jednego odbiorcy** (karta *Adresy e-mail* użytkowników, kontaktów i grup, gdy ma je schemat):
  alias, adres docelowy (kontakty i użytkownicy; tylko do odczytu dla konta ze skrzynką pocztową), ukrycie na listach
  adresów i `extensionAttribute1–15`, z ostrzeżeniem, gdy odbiorcę obejmuje zasada adresów e-mail. Nowy alias lub adres
  docelowy, który ma już inny obiekt, jest odrzucany na karcie, w edytorze zbiorczym, imporcie CSV i edytorze arkuszowym,
  szukany przez wykaz globalny w lesie z kilkoma domenami. Tylko atrybuty AD. Sprawdzone testami na fałszywym katalogu;
  jeszcze nie w domenie Windows Server z Exchange. Instrukcja:
  [docs/E-MAIL.md, rozdział 7](docs/E-MAIL.md#7-karta-adresy-e-mail-alias-adres-docelowy-i-atrybuty-niestandardowe), projekt:
  [docs/dev/p3-exchange-attributes.md](docs/dev/p3-exchange-attributes.md).
- 🟡 **Edytor arkuszowy** (*Edytuj w arkuszu…* na zaznaczonych użytkownikach, komputerach, grupach i kontaktach; menu
  kontekstowe, menu *Akcja* i paleta poleceń): obiekty jako wiersze, atrybuty tekstowe i logiczne jako kolumny, wklejanie
  bloku z Excela, wypełnianie w dół, cofanie w siatce, oznaczone zmiany i konflikty, a zapis tylko przez plan zmian z
  podglądem i *Cofnij*. Sprawdzone testami na fałszywym katalogu; jeszcze nie na kontrolerze domeny Windows Server.
  Instrukcja: [docs/SHEET.md](docs/SHEET.md), projekt: [docs/dev/p3-sheet-editor.md](docs/dev/p3-sheet-editor.md).
- 🟡 **Nieaktywne konta i komputery** (*Narzędzia → Nieaktywne konta…*, paleta poleceń, menu kontekstowe domeny,
  jednostki organizacyjnej lub kontenera w drzewie albo *Kreator nieaktywnych kont…* na listach nieaktywnych, nigdy nie
  logowanych i wyłączonych w przeglądzie kont): wyszukuje nieaktywne konta użytkowników i komputerów (na życzenie
  sprawdzane na wszystkich kontrolerach domeny), a zaznaczone wyłącza, dopisuje im datowaną notatkę w opisie i przenosi
  do jednostki kwarantanny, przez plan zmian z podglądem, wpisaniem liczby obiektów i *Cofnij*; wbudowane konta,
  kontrolery domeny i zarządzane konta usług nigdy nie trafiają na listę. *Narzędzia → Usuń konta z kwarantanny…* usuwa
  później to, co zostało w kwarantannie dłużej niż wybrana liczba dni (domyślnie 90): nic nie jest z góry zaznaczone,
  konta uprzywilejowane i chronione nigdy nie są usuwane, przed usunięciem konta są czytane ponownie, liczbę obiektów
  trzeba wpisać, obiekty podrzędne wymagają osobnego wyboru, a cofnąć może tylko Kosz usługi Active Directory (gdy jest
  wyłączony, program ostrzega).
  Sprawdzone testami na fałszywym katalogu; jeszcze nie na kontrolerze domeny Windows Server. Instrukcja:
  [docs/WIZARDS.md, rozdział 5](docs/WIZARDS.md#5-nieaktywne-konta-i-komputery), projekt:
  [docs/dev/p3-inactive-wizard.md](docs/dev/p3-inactive-wizard.md) i
  [docs/dev/p3-inactive-delete.md](docs/dev/p3-inactive-delete.md).
- ⬜ Pozostała część fazy (zakres poniżej): pozostałe kreatory, pełna obsługa poczty.

#### Zakres fazy

- 🟡 Import CSV **tworzący** obiekty (użytkownicy, kontakty, grupy, komputery); obsługa cp1250 – w kreatorze F3 (bez
  szablonu pliku do pobrania; *Dodaj wiersz* zaczyna tabelę z typowymi kolumnami).
- 🟡 Szablony nowych obiektów przypisane do OU (np. *Pracownicy/IT*: UPN, mail, grupy startowe, atrybuty działu), polityka
  nazewnictwa z transliteracją polskich znaków i licznikami unikalności (`jan.kowalski2`) – profile nazewnictwa F3,
  także domyślne dla kontenera (okno pojedynczego nowego obiektu ich nie używa).
- 🟡 Przypisywanie kart RFID użytkownikom: skanowanie kart czytnikiem w trybie klawiatury do atrybutu (domyślnie
  `serialNumber`) ze sprawdzaniem duplikatów w domenie – w 0.17.0; wyszukiwanie właściciela zeskanowanej karty –
  w 1.0.0 (zob. *Stan realizacji*).
- 🟡 „Kopiuj użytkownika” (atrybuty kopiowalne wg schematu + członkostwa) – jedno konto naraz (*Kopiuj…*, zob.
  *Stan realizacji*).
- 🟡 Edytor arkuszowy (jak Excel) nad wynikami listy: wklejanie z Excela, wypełnianie w dół, zmiany trafiają do podglądu –
  nad zaznaczonymi obiektami (zob. *Stan realizacji*).
- 🟡 Koszyk obiektów z różnych OU, „wklej listę” (rozpoznawanie po sAMAccountName/UPN/mail/employeeID) – zob.
  *Stan realizacji*.
- 🟡 Zmiana nazwiska (sn, displayName, cn, UPN, mail, główny adres SMTP), zmiana sufiksu UPN wielu kont i kopiowanie
  członkostw A → B – zob. *Stan realizacji*.
- 🟡 Kreatory: nieaktywne konta i komputery (wyłącz → opisz → przenieś → usuń później) – *Nieaktywne konta…* i
  *Usuń konta z kwarantanny…* (zob. *Stan realizacji*).
- **Poczta / Exchange (priorytet):** pełna obsługa `proxyAddresses` (dokładnie jeden główny `SMTP:`, unikalność w całym lesie
  przez GC), `mailNickname`, `targetAddress`, `extensionAttribute1–15`, ukrycie w GAL – 🟡 na karcie *Adresy e-mail*,
  ze sprawdzaniem unikalności nowych wartości; 🟡 operacje zbiorcze na adresach
  (np. dodanie aliasu w nowej domenie dla całego działu) – *Adresy e-mail…*, zob. *Stan realizacji*.
- 🟡 Synchronizacja członkostwa grupy z zapytania lub CSV (różnicowo, nigdy przez nadpisanie `member`) – zob.
  *Stan realizacji*.

</details>

### Faza 4 – Kosz AD, widoki i raporty ⬜ (Kosz AD: 🟡)

**Cel:** przeglądanie i przywracanie usuniętych obiektów, kreator zapytań, przestrzenie robocze dla działów, raporty
na żywo, wyciąganie wartości z całych OU i wiele domen.

<details>
<summary><b>Szczegóły fazy 4</b> – Kosz AD, widoki dla działów, kreator zapytań, raporty, wyciąganie wartości z OU, wiele domen</summary>

- 🟡 **Kosz AD (priorytet) – pierwsza wersja gotowa.** Okno *Kosz Active Directory* (menu Narzędzia, paleta poleceń,
  Ctrl+Shift+R): lista usuniętych obiektów czytana na żywo z `CN=Deleted Objects` (kontrolka Show Deleted, wyniki
  strumieniowane, z możliwością przerwania), filtry po stronie serwera (nazwa, typ obiektu, data usunięcia, kontener,
  z którego usunięto obiekt), kolumny: nazwa, typ, pierwotna lokalizacja (ścieżka kanoniczna – także przez usunięte
  kontenery nadrzędne), czas usunięcia. Przywracanie do pierwotnego lub wskazanego miejsca przez silnik zmian: podgląd
  planu z uwagami i potwierdzeniem, dziennik sesji, historia PowerShell (`Restore-ADObject`), odświeżenie list i drzewa.
  **Całe poddrzewo OU wraca jednym planem w kolejności rodzic → dzieci** (czego nie potrafi ADAC): dzieci trafiają do
  przywróconego rodzica, a wykonanie dziecka czeka na rodzica. Plan wykrywa konflikty nazw w miejscu docelowym (odczyt na
  żywo), obiekty, których kontener pozostaje usunięty, i obiekty już ostatecznie usunięte. Okno pokazuje stan Kosza i czas
  przechowywania usuniętych obiektów (`msDS-deletedObjectLifetime`/`tombstoneLifetime`); gdy Kosz jest wyłączony,
  ostrzega i pozwala odtworzyć obiekt z tombstone (bez większości atrybutów) po dodatkowym potwierdzeniu. Sprawdzone
  testami jednostkowymi, testami UI i na laboratorium Samba (odtworzenie poddrzewa z tombstone).
  Do zrobienia: weryfikacja na Windows Server z włączonym Koszem i z uprawnieniami delegowanymi do `CN=Deleted Objects`,
  przywracanie w partycji Configuration i w partycjach stref
  DNS (strefy i węzły `dnsNode` – zob. [ścieżkę N](#ścieżka-n--dns-i-dhcp-)).
- 🟡 **Widoki dla działów:** ✅ przypinanie OU, zapisane widoki (zapytanie LDAP + kontener + kolumny), gotowe widoki
  wbudowane i eksport/import widoków dla zespołu; ⬜ przestrzenie robocze (np. *Pracownicy*, *Komputery*,
  *Kontrahenci*) łączące widoki z szablonami, osobne dla helpdesku i administratorów.
- 🟡 Kreator zapytań: ✅ kreator filtrów (warunki ↔ LDAP, grupy I/LUB) z zapisanymi filtrami, chipami na listach
  obiektów i eksportem/importem JSON ([ścieżka U4a](#u4--uprawnienia-kont--u4a-u4b-i-u4c-)); 🟡 zapisane zapytania jako
  foldery w drzewie z importem i eksportem plików XML zapisanych zapytań (format XML jest założony, jeszcze nie
  sprawdzony z `dsa.msc`; [docs/SAVED-QUERIES.md](docs/SAVED-QUERIES.md)).
- 🟡 Raporty na żywo: 🟡 bezpieczeństwo – uprawnienia kont ([U4a](#u4--uprawnienia-kont--u4a-u4b-i-u4c-): brak
  preautentykacji Kerberos, delegowanie nieograniczone, adminCount, konta z SPN) i przegląd kont
  ([U2](#u2--przegląd-stanu-kont-): PASSWD_NOTREQD, zablokowane, terminy haseł i kont, nieaktywne); 🟡 systemy operacyjne
  – *Przegląd komputerów* ([ścieżka K](#ścieżka-k--komputery-i-zasady-grupy-gpo--k1k7-), K1); ✅ puste grupy – szybki
  filtr; 🟡 duże grupy i liczności OU (raporty *Duże grupy* i *Liczba obiektów w OU*, [docs/REPORTS.md](docs/REPORTS.md);
  jeszcze nie na kontrolerze domeny Windows Server). Wyniki będące listami obiektów można przekazać do edycji zbiorczej;
  liczności OU trafiają do pliku CSV albo do okna *Wyciągnij wartości*.
- 🟡 **Wyciąganie wartości z całego OU (z podfolderami) – pierwsza wersja gotowa.** Okno *Wyciągnij wartości…* (menu kontekstowe OU, kontenera i
  domeny w drzewie, zapisanego widoku i listy, menu *Akcja*, paleta poleceń) zbiera jedną lub kilka
  wartości z wielu obiektów naraz i podaje je w formacie gotowym do wklejenia albo do pliku – bez pisania poleceń w oknie
  PowerShell (to samo robi `Get-AdmUser -SearchBase … | … | Join-String`) i bez zaznaczania wierszy na liście, jak
  przy „Kopiuj jako…” ([Kopiowanie wartości](#kopiowanie-wartości-)).
  - **Skąd:** OU tylko bezpośrednio albo razem ze wszystkimi podfolderami (poddrzewo), zapisany widok, członkowie grupy
    (także zagnieżdżeni), zaznaczenie na liście.
  - **Jakie obiekty:** użytkownicy, komputery, grupy, kontakty (jeden lub kilka typów); warunki: tylko włączone konta,
    szybkie filtry (np. nieaktywne > N dni) i zapisane filtry z kreatora filtrów.
  - **Co:** dowolny atrybut ze schematu z podpowiedziami najczęstszych (adres e-mail, UPN, login i `DOMENA\login`, nazwa
    wyświetlana, telefony, numer pracownika, dział; dla komputerów nazwa DNS, system operacyjny, ostatnie logowanie) albo
    kilka kolumn naraz; wartości puste i powtórzone są pomijane, a licznik mówi, ile ich było; atrybut wielowartościowy –
    każda wartość osobno albo wszystkie w jednej komórce.
  - **Format z podglądem na żywo:** lista rozdzielana `; ` do pola „Do” w Outlooku i Teams, po jednej w wierszu,
    rozdzielana przecinkami albo własnym separatorem, w paczkach po N (pod limit odbiorców serwera poczty lub czatu),
    tabela do Excela (tabulatory, z nagłówkami albo bez) i CSV (UTF-8, przecinek albo średnik dla Excela w polskich
    ustawieniach, kolumna DN lub `sAMAccountName` jako klucz – gotowy do
    [importu CSV](#import-csv-aktualizacja-istniejących-obiektów) programu i do innych systemów).
  - **Dokąd:** schowek albo plik wskazany przez operatora, z ochroną przed formułami jak w eksporcie listy; później
    także otwarcie wyniku jako listy obiektów, przekazanie do edycji zbiorczej albo użycie jako odbiorców wiadomości
    ([U1](#u1--wiadomości-e-mail-do-użytkowników-smtp-)) i korespondencji
    ([U5](#u5--korespondencja-outlook-i-zapytania-do-właścicieli-skrzynek-)). Ustawienia (zakres, typy, warunki,
    atrybuty, format) zapisuje się jako przepis pod nazwą, np. „Adresy dydaktyków dla Outlooka” – tylko DN, filtr
    i nazwy atrybutów, bez wartości.
  - **Zasady:** odczyt na żywo z kontrolera okna, strumieniowany i z możliwością przerwania, filtr budowany bezpiecznie;
    nic z katalogu nie trafia na dysk poza plikiem, o który prosi operator; wartości poufne (LAPS, klucze BitLocker,
    atrybuty oznaczone w schemacie jako poufne) są niedostępne; dziennik sesji zapisuje tylko liczbę obiektów, nazwy
    atrybutów i format.
  - **Do zrobienia:** otwieranie okna z wyników wyszukiwania, eksport i import przepisów, pliki `.xlsx`, punkty
    „później” powyżej i weryfikacja na kontrolerze domeny Windows Server. Instrukcja:
    [docs/EXTRACT-VALUES.md](docs/EXTRACT-VALUES.md), projekt: [docs/dev/p4-extract-values.md](docs/dev/p4-extract-values.md).
- ✅ Członkostwo bezpośrednie vs pełne (zagnieżdżone) na kartach *Członek grup* i *Członkowie*
  (`LDAP_MATCHING_RULE_IN_CHAIN`); 🟡 raport efektywnego członkostwa wielu użytkowników (okno *Członkostwo wielu
  użytkowników*: macierz i lista ze ścieżkami dla najwyżej 200 użytkowników, [docs/REPORTS.md](docs/REPORTS.md); jeszcze
  nie na kontrolerze domeny Windows Server).
- 🟡 Wiele domen i lasów (✅ wiele domen w osobnych oknach i ✅ porównanie obiektu z obiektem w innym połączeniu –
  atrybuty, członkostwo i członkowie grup – [Wiele połączeń jednocześnie](#połączenie-i-sesja); 🟡 porównanie dwóch
  obiektów jednej domeny i dwóch jednostek organizacyjnych – [docs/COMPARE.md](docs/COMPARE.md), jeszcze nie na
  kontrolerze domeny Windows Server; ⬜ jedno drzewo z kilkoma domenami, wyszukiwanie w katalogu globalnym),
  paleta poleceń z prefiksami.

</details>

### Faza 5 – Helpdesk+ i bezpieczeństwo ⬜

**Cel:** poświadczenia bez hasła w pamięci, ochrona przed usunięciem, karta Zabezpieczenia, stan blokady na wszystkich
DC, historia zmian, LAPS i BitLocker.

<details>
<summary><b>Szczegóły fazy 5</b> – poświadczenia, pola oparte o ACL, blokady na wszystkich DC, historia, LAPS</summary>

- Alternatywne poświadczenia bez trzymania hasła w pamięci (token `LogonUser` NEW_CREDENTIALS + impersonacja, weryfikacja
  WhoAmI), Kerberos-only z opcjonalnym NTLM, obsługa Protected Users, blokada sesji po bezczynności.
- 🟡 Pola oparte o ACL: „Chroń obiekt przed przypadkowym usunięciem”, „Użytkownik nie może zmienić hasła”, „Menedżer
  może aktualizować listę członków” jako pola wyboru we właściwościach i *Opcje uprawnień…* dla wielu obiektów, przez
  plan zmian ([HELPDESK.md, rozdział 5](docs/HELPDESK.md#5-opcje-uprawnień)); ⬜ znaczniki Tier 0.
- 🟡 Karta Zabezpieczenia (podgląd): właściciel, dziedziczenie i każdy wpis dostępu z nazwami, uprawnieniami słowami,
  zakresem, źródłem i oznaczeniami ryzyka, filtry, grupowanie i eksport CSV
  ([HELPDESK.md, rozdział 6](docs/HELPDESK.md#6-karta-zabezpieczenia)); ⬜ edycja uprawnień, dostęp skuteczny,
  inspekcja.
- 🟡 Ostatnie logowanie i stan blokady na **wszystkich** DC (zamiennik LockoutStatus.exe): zbudowane jako przycisk
  *Sprawdź na wszystkich DC* na karcie *Konto*, *Dokładne ostatnie logowanie (wszystkie DC)* w przeglądzie kont
  ([U2](#u2--przegląd-stanu-kont-)), a z licznikiem błędnych haseł i czasem ostatniego błędnego hasła na każdym DC –
  *Próby z błędnym hasłem (wszystkie DC)* na zablokowanych kontach przeglądu i analiza *Skąd blokada konta*
  ([ścieżka E](#ścieżka-e--dzienniki-zdarzeń-czytnik-i-analiza--e1-e2-i-część-e3-), E2).
- 🟡 Karta Historia: kiedy i na którym DC zmieniono każdy atrybut (`msDS-ReplAttributeMetaData`) i członka grupy.
- ✅ Odświeżanie list na żywo przez powiadomienia LDAP o zmianach (osobne połączenie do tego samego DC, odświeżane są
  tylko zmienione obiekty); ⬜ zapasowe odpytywanie USN, gdy DC odmawia powiadomień.
- 🟡 Windows LAPS (odczyt, „wygaś teraz”; odszyfrowywanie zaszyfrowanych haseł ⬜), klucze odzyskiwania BitLocker (TPM ⬜),
  polityki haseł szczegółowych (FGPP) i wynikowa polityka użytkownika.

</details>

### Faza 6 – Delegacja i zarządzanie ⬜

**Cel:** edytor ACL, kreator delegowania i przegląd delegacji, polityki ADMX, dziennik zdarzeń operatora i rzadkie
karty ADUC.

<details>
<summary><b>Szczegóły fazy 6</b> – edytor ACL, delegowanie, szablony ADMX, rzadkie karty ADUC</summary>

- 🟡 Kreator „Deleguj kontrolę” (typowe zadania z ADUC na jednostce organizacyjnej lub domenie) i **przegląd delegacji**
  (niestandardowe ACE per OU, z usuwaniem) z cofaniem: zbudowane, sprawdzone tylko na katalogu testowym i w laboratorium
  Samba oraz testami interfejsu na Windows, jeszcze nie w domenie Windows (instrukcja: [DELEGATION.md](docs/DELEGATION.md), projekt:
  [p6-delegation.md](docs/dev/p6-delegation.md)); ⬜ edytor ACL (dowolne wpisy, dostęp skuteczny, inspekcja).
- Wstępna kontrola uprawnień rozszerzonych (AuthZ) przed operacją.
- Szablony ADMX (progi potwierdzeń, limity eksportu, blokada bezczynności, wymaganie PAW), kanał Dziennika zdarzeń
  operatora (metadane zmian, bez wartości), wsparcie korelacji z audytem DC (5136/5137/5141 – przechodzi do ścieżki E).
- Rzadkie karty ADUC: 🟡 *Telefonowanie*, *Atrybuty systemu UNIX* i *Zasady replikacji haseł* RODC są zbudowane, nie
  widziano ich jeszcze na ekranie (instrukcja: [ADUC-TABS.md](docs/ADUC-TABS.md), projekt:
  [p6-aduc-tabs.md](docs/dev/p6-aduc-tabs.md)); ⬜ Środowisko/Sesje/Zdalne sterowanie (RDS) i COM+ (karty
  *Mapowania nazw* i *Opublikowane certyfikaty* przeszły do
  [ścieżki P](#ścieżka-p--urząd-certyfikacji-ad-cs-i-certyfikaty--p1-)); wzorce operacji (FSMO), konta gMSA/dMSA.

</details>

### Faza 7 – Wdrożenie i dodatki ⬜

**Cel:** podpisany instalator MSI, WDAC/AppLocker, zatwierdzanie „cztery oczy” i członkostwo czasowe (PAM).

<details>
<summary><b>Szczegóły fazy 7</b> – instalator MSI, WDAC/AppLocker, „cztery oczy”, PAM</summary>

- Podpisany instalator MSI (certyfikat podpisywania kodu z firmowego AD CS wystawia sam Sternik AD – zob. [ścieżkę P,
  etap P2b](#ścieżka-p--urząd-certyfikacji-ad-cs-i-certyfikaty--p1-)), reguły WDAC/AppLocker, dystrybucja przez
  Intune/ConfigMgr/GPO.
- Zatwierdzanie „cztery oczy”: operator A eksportuje podpisany plan zmian, operator B weryfikuje go na żywo i wykonuje.
- Członkostwo czasowe (PAM/TTL), polityki i silosy uwierzytelniania (podgląd), logowanie kartą inteligentną.

</details>

### Sternik Watchdog – monitor zmian w AD 🟡

**Cel:** wiedzieć w ciągu minut, co zmieniło się w katalogu, kto i skąd to zrobił – bez czytania dzienników DC i bez
alarmów o rutynie. Osobna usługa – od wersji 0.3.0 wyłącznie na Linuksie (Debian 12/13, systemd;
[WATCHDOG.md](docs/WATCHDOG.md), wdrożenie [WATCHDOG-LINUX.md](docs/WATCHDOG-LINUX.md),
[ADR-0008](docs/adr/0008-watchdog-dane-w-osobnym-folderze.md), [ADR-0009](docs/adr/0009-watchdog-na-linuksie.md),
specyfikacje [dev/watchdog-spec.md](docs/dev/watchdog-spec.md) i
[dev/watchdog-linux-design.md](docs/dev/watchdog-linux-design.md)); Sternik AD ma zakładkę Watchdog.

<details>
<summary><b>Szczegóły ścieżki W</b> – wykrywanie, atrybucja, powiadomienia, usługa, plan pilotażu</summary>

- 🟡 **Wykrywanie:** odpytywanie `uSNChanged` jednego DC z migawką obserwowanych atrybutów (Extended DN, metadane
  replikacji, watermark per DC, uzgodnienie dobowe), nowe/usunięte/przywrócone/przeniesione obiekty, zmiany atrybutów
  stara → nowa wartość, flagi konta, blokady i odblokowania, członkostwo i **dostęp uprzywilejowany przez zagnieżdżenia**,
  zmiany Tier 0 (delegowanie, SPN, KeyCredentialLink, sIDHistory, ACL i SACL obiektów krytycznych, DC, FSMO, PKI,
  schemat, zasady domeny), **BadSuccessor** (dMSA), `ms-DS-MachineAccountQuota`, zmiany własnego konta usługi,
  wygasające konta i hasła, serie (masowe blokady i usunięcia), samokontrola uprawnień konta usługi.
- 🟡 **Treść GPO** (od 0.3.0): odczyt SYSVOL przez SMB 3 z Kerberosem, szablon zabezpieczeń, `Registry.pol`, preferencje
  GPP, skrypty, zasady inspekcji – zmiany jako „ustawienie: było → jest”, przekierowanie folderu GPO, zmiany z pominięciem
  GPMC, hasła GPP (`cpassword`) nigdy nie zapisywane.
- 🟡 **Atrybucja:** dzienniki Security kontrolerów przekazywane przez **Windows Event Forwarding do OpenWEC** (bez agentów
  na DC): 47xx, 5136–5141, 4624 (typ 3 i 10) / 4625 / 4771 / 4776 dla stacji źródłowej i źródeł blokad – „kto i skąd”;
  poziom pewności i kody przyczyn, gdy wykonawcy nie da się ustalić; uzupełnienia wysyłane w tym samym wątku.
- 🟡 **Powiadomienia:** reguły z zakresem, wyjątkami i godzinami pracy (polskie święta), agregacja i limity, e-mail
  (relay, Basic, Exchange Online OAuth2), raport dzienny, Microsoft Teams (Workflows, Adaptive Card 1.4), webhook
  podpisany Standard Webhooks, heartbeat; tryb wdrożenia przez pierwsze 7 dni.
- 🟡 **Usługa** (od 0.3.0): pakiety `admng-watchdog` i `admng-openwec` dla Debiana 12 i 13, jednostki systemd
  z pełnymi ograniczeniami, konto komputera `ADMNG-WD$` z keytabem i zmianą hasła co 30 dni (`admng-watchdog-keytab`),
  LDAP z Kerberosem, podpisem i szyfrowaniem, API HTTPS tylko z Kerberosem i rolami z grup AD, SQLite z retencją
  (historia 3 lata, próg retencji w ustawieniach startowych) i kopiami, sekrety w Data Protection z kluczem
  w poświadczeniu systemd (TPM2) powiązane z miejscem docelowym, testy instalacji pakietów w CI. Usługa Windows
  (gMSA, DPAPI-NG, HTTP.sys) jest dostępna tylko jako wydanie 0.2.0 i zostanie usunięta z kodu.
- 🟡 **Zakładka Watchdog w programie Sternik AD**: zdarzenia z filtrami i szczegółami, reguły z podglądem, kanały
  i testowe wysyłki, raport dzienny, stan usługi (od 0.3.0 także konto usługi, kolektor WEF, treść GPO, host), dziennik
  wysyłek, „Źródła i retencja”, potwierdzanie odcisku certyfikatu przy pierwszym połączeniu.
- ✅ **Środowisko testowe:** testy silnika i usługi na Linuksie, testy integracyjne na laboratorium Samba (scenariusze
  wykrywania z kontem tylko do odczytu, usługa end-to-end z Mailpit i podpisanym webhookiem, konto komputera z keytabem,
  LDAP przez GSSAPI, API z Negotiate i rolami, OpenWEC, SYSVOL), skrypty laboratoryjne (`tools/testlab/watchdog`)
  uruchamiane także w CI, testy instalacji pakietów w kontenerach Debian 12 i 13.

**Zanim usługa przestanie być wersją zapoznawczą:** pilotaż na laboratorium Windows
Server 2025 z Debianem 13 i stacją administratora, potem w domenie testowej z kontrolerami 2025 i 2022 – wspólna lista
kontrolna [PILOTAZ.md](docs/PILOTAZ.md) (Sternik AD, zasady grupy, dzienniki zdarzeń) i lista usługi [WATCHDOG-LINUX.md,
rozdział 7](docs/WATCHDOG-LINUX.md#7-pilotaż--lista-kontrolna) (przekazywanie zdarzeń z prawdziwych DC do OpenWEC
i atrybucja „kto i skąd”, zmiana hasła konta komputera przy wpisie odmowy dla SELF, pierwsza automatyczna zmiana po 30
dniach, podpisywanie LDAP na Windows Server 2025 z GSSAPI, `tokenGroups` po nadaniu praw, prawdziwa treść GPO, zmiana
SACL, kopia i odtworzenie vTPM); sprawdzenie Teams Workflows na żywej dzierżawie; akceptacja zakresu danych i 3-letniej
retencji przez IOD (RODO); po wydaniu 0.3.0 – usunięcie kodu usługi Windows.

**Faza 2 Watchdoga:** Microsoft Graph `sendMail`, certyfikat dla Exchange Online OAuth2 na Linuksie, strumień zdarzeń
(SSE), korelacja z planami zmian Sternika AD (mniej szumu przy edycji zbiorczej), atrybucja zmian przez ADWS, więcej
domen w jednej instancji, wartości czasowe członkostwa (PAM TTL), podpisane pakiety i repozytorium APT.

</details>

### Ścieżka U – Przegląd kont i wiadomości do użytkowników 🟡 (U1a, U1b, U1c, U1d, U2, U4 i U5: 🟡)

**Cel:** helpdesk jednym przebiegiem sprawdza wszystkie konta (zablokowane, wygasające hasła i konta, nieaktywne …)
i od razu powiadamia właściwe osoby e-mailem – jedną osobę z okna właściwości albo setki z zaznaczenia lub z wyniku
przeglądu – z takim samym podglądem, raportem i zabezpieczeniami jak w edycji zbiorczej. Ścieżka równoległa: korzysta
z chipów filtrów (faza 1), silnika szablonów (faza 2) i transportu SMTP Watchdoga ([WATCHDOG.md](docs/WATCHDOG.md#52-smtp)).
U1 i U2 można realizować niezależnie; U3 wymaga szablonów z U1 i usługi Watchdog; U4 (uprawnienia kont) to druga
zakładka okna przeglądu z U2; U5 przenosi do Sternika AD program *Korespondencja WPiA* (korespondencja seryjna przez
klasycznego Outlooka) i dodaje zapytania do właścicieli skrzynek współdzielonych.

<details>
<summary><b>Szczegóły ścieżki U</b> – wiadomości e-mail (SMTP, Watchdog, Outlook), przegląd stanu kont, automatyczne przypomnienia, uprawnienia kont i kreator filtrów, korespondencja przez Outlooka i zapytania do właścicieli skrzynek</summary>

#### U1 – Wiadomości e-mail do użytkowników (SMTP) 🟡

**Stan realizacji – U1a (strona Sternika AD z wysyłką bezpośrednio przez SMTP), U1b (wysyłka przez usługę Watchdog),
U1c (wiadomość sformatowana wklejona z Outlooka z obrazami osadzonymi) i U1d (zwroty grzecznościowe z tytułem i płcią)
gotowe; czeka na pilotaż.** Pola zwrotów działają także we wklejonej treści HTML (wspólny test: wiadomość z Outlooka
z polami `{$salutation}`, `{$honorific}` i `{$byGender:…}` rozciętymi przez Outlooka i z logo – „Szanowny Panie
Profesorze” we wklejonym formatowaniu z logo osadzonym, bezpośrednio przez SMTP i przez Watchdoga). Opis techniczny:
[docs/dev/u1-user-messages.md](docs/dev/u1-user-messages.md), U1c i U1d:
[docs/dev/u1c-u1d-rich-html-and-salutations.md](docs/dev/u1c-u1d-rich-html-and-salutations.md), po stronie usługi:
[WATCHDOG.md, rozdz. 5.8](docs/WATCHDOG.md#58-wiadomości-do-użytkowników-ze-sternika-ad).

- ✅ Okno *Wyślij wiadomość…* z okna właściwości (karta Konto), z menu kontekstowego listy i menu Obiekt, z palety
  poleceń (`object.sendMessage`) i z każdej listy przeglądu kont (U2) – z szablonem pasującym do sprawdzenia i jego
  N dni; odbiorców można dopisać oknem wyboru obiektów albo usunąć. Zawsze jedna wiadomość na konto.
- ✅ Szablony: wersje PL/EN wybierane wg `preferredLanguage` (domyślny język w ustawieniach), tekst i opcjonalny HTML,
  pola edycji zbiorczej oraz `{$passwordExpires:…}`, `{$passwordExpiresInDays}`, `{$accountExpires:…}`,
  `{$accountExpiresInDays}`, `{$lastLogon:…}`, `{$lockedSince:…}`, `{$created:…}` (data utworzenia konta, od U5),
  `{$today:…}`, `{$manager:atrybut}`, `{$input:nazwa}` –
  daty w języku wiadomości i strefie Europe/Warsaw (z `AccountStatus` z U2, FGPP przez
  `msDS-UserPasswordExpiryTimeComputed`). 9 szablonów wbudowanych (hasło wygasa / wygasło, konto wygasa / wygasło,
  zablokowane / odblokowane, musi zmienić hasło, konto zostanie wyłączone, wiadomość dowolna), warunek wysyłki z N,
  tryb adresatów (użytkownik, przełożony, użytkownik + przełożony w DW, użytkownik albo przełożony). Biblioteka
  szablonów w ustawieniach (zapis kopii, usuwanie, eksport i import JSON – sam tekst).
- ✅ Zwroty grzecznościowe z tytułem i płcią (U1d, [opis](docs/dev/u1c-u1d-rich-html-and-salutations.md), część B):
  pola `{$salutation}` („Szanowny Panie Profesorze”, „Szanowna Pani Doktor”, „Szanowny Księże”, „Szanowny Panie”; EN
  „Dear Professor Kowalski”, „Dear Dr Nowak”, „Dear Ms Kowalska”; warianty `noTitle`, `vocative`, `vocativeNoTitle`),
  `{$title}` (`prof. dr hab.`, `{$title:highest}`), `{$titledName}`, `{$honorific:dopełniacz}` (Pan / Pana / Panu …
  w siedmiu przypadkach), `{$byGender:zmienił/zmieniła}`, ich odpowiedniki dla przełożonego (`{$managerSalutation}` …)
  i funkcja `capitalize`. Tytuł z `personalTitle` (atrybut do zmiany w ustawieniach), a gdy go brak – z nazwy
  wyświetlanej („prof. dr hab. Jan Kowalski”, „…, prof. UW”, „…, prof. IChF PAN”); płeć z atrybutu wybranego
  w ustawieniach, ze słowa „Pan” / „Pani” na początku atrybutu tytułu (nie „PAN” – Polska Akademia Nauk), z listy imion
  w ustawieniach, z imienia (polskie reguły z listami wyjątków: Kuba, Barnaba, Beatrycze, Noemi, Jennifer, Ilya …;
  w wiadomościach angielskich reguła „-a” rozstrzyga tylko dla imion polskich – z polską literą albo z wbudowanej
  listy – a dla pozostałych jedynie blokuje sprzeczne nazwisko), z nazwiska (-ska / -ski, także w drugim członie:
  Nowak-Kowalska) i z tytułu tylko dla jednej płci („ks.”); przy nieznanej płci zwrot neutralny z tytułem („Szanowna Pani Profesor /
  Szanowny Panie Profesorze”). Sekcja *Zwroty grzecznościowe* w ustawieniach: tabela
  tytułów (ranga, wołacz dla Pana i Pani, forma EN; *Przywróć domyślne*), lista imion, zwroty neutralne, zachowanie
  przy nieznanej płci i pole *Sprawdź*; w szablonie *Używaj tytułów* i *Gdy płeć nieznana*. Podgląd: kolumna *Zwrot*
  z ≈ (zgadnięte) i ⚠ (zwrot neutralny lub zastępczy), *Pola wyliczone*, filtr *Zgadnięte zwroty* i wybór płci jednej
  wiadomości (osobno dla konta i dla przełożonego) tylko na tę wysyłkę (bez zapisu – żadna wartość z katalogu nie trafia
  do ustawień). Ostrzeżenia tylko dla pól, których szablon używa (nieznana płeć ostrzega także wtedy, gdy zastąpiono ją
  płcią domyślną); w liście *Wstaw pole* `{title}` (stanowisko) i `{$title}` (tytuł naukowy) są opisane; szablony
  wbudowane bez zmian. Testy jednostkowe (tytuły, płeć, zwroty, pola, plan), modelu
  okna i ustawień na fałszywym DC, test UI i zrzut `25-user-messages-salutations.png` (Windows).
- ✅ Potok: plan (świeży odczyt kont i przełożonych z przypiętego DC) → walidacja → podgląd każdej wiadomości (filtr,
  wykluczanie, wiadomość testowa do siebie) → wysyłka w tle (postęp, przerwanie, limit tempa i dobowy limit odbiorców,
  ponawianie błędów 4xx na nowym połączeniu, zatrzymanie przy błędzie uwierzytelnienia lub TLS, potwierdzenie przez
  wpisanie liczby powyżej progu) → raport (kod SMTP i podpowiedź jak w testach kanałów Watchdoga, „Ponów nieudane”,
  eksport CSV na żądanie, wpis w dzienniku sesji bez treści i adresów).
- ✅ Bezpieczeństwo: brak pól z hasłem (atrybuty poufne, wszystko z `password`/`pwd`, pola `{$input:…}` nazwane jak
  hasło), łącza tylko do domen z listy dozwolonych (oraz domeny AD i nadawcy), ograniczony HTML (bez skryptów,
  formularzy, `on…=`, `javascript:`/`data:`), stała stopka „Nigdy nie prosimy o podanie hasła”, bez załączników, wartości
  z AD kodowane w HTML, CR/LF usuwane z tematu i nagłówków, `Auto-Submitted: auto-generated`, UTF-8 i RFC 2047.
- ✅ Wysyłka bezpośrednia (nowy projekt `AdMng.Mail`, MailKit): STARTTLS wymagany (domyślnie) / TLS od początku (465) /
  STARTTLS, jeśli dostępny / bez szyfrowania (dwa ostatnie tylko po potwierdzeniu ostrzeżenia), TLS 1.2+, certyfikat
  zaufany przez system albo przypięty SHA-256 (bez „akceptuj wszystko”), uwierzytelnianie: brak, bieżące konto Windows
  (SASL GSSAPI, a bez niego NTLM), nazwa użytkownika i hasło (hasło tylko w pamięci do końca sesji, nigdy przez
  niezaszyfrowane połączenie). Karta *Wiadomości e-mail* w ustawieniach: nadawca (domyślnie `noreply@<domena AD>`),
  adres odpowiedzi, DW (helpdesk), adres testowy, język, limity, próg, dozwolone domeny, sposób wysyłki, serwer SMTP,
  *Testuj połączenie*, *Wyślij wiadomość testową do mnie*, *Przypnij certyfikat z testu*.
- ✅ Wysyłka przez usługę Sternik Watchdog (U1b): tryb automatyczny wybiera Watchdoga, gdy jest skonfigurowany, a usługa
  ma włączone wiadomości do użytkowników (przełącznik w zakładce Watchdog → Kanały i SMTP, domyślnie wyłączony), w
  przeciwnym razie SMTP. Wysyłać mogą administratorzy i obserwatorzy Watchdoga (`DeniedSids` wygrywa). Każda wiadomość
  to jedno `POST /api/v1/user-messages` – idempotentne po identyfikatorze wiadomości, więc ponowienie po przekroczeniu
  czasu nigdy nie wysyła jej dwa razy. Usługa ponownie sprawdza wiadomość (CR/LF w nagłówkach, bez załączników, limity
  rozmiaru, ograniczony HTML, nadawca i adres odpowiedzi tylko z konfiguracji kanału SMTP lub listy dozwolonych
  nadawców – nadawcą koperty jest zawsze `smtp.from`), pilnuje limitu na godzinę i dobę (wszyscy wywołujący), wysyła
  istniejącym kanałem SMTP (także OAuth2 Exchange Online) przez kolejkę z ponawianiem i dziennikiem wysyłek (bez tematu i
  adresów), a treść usuwa zaraz po wysłaniu. Sternik AD dostaje wynik pierwszej próby (przyjęta / odrzucona z kodem
  SMTP / błąd kanału zatrzymujący przebieg) albo „w kolejce usługi” (liczone jako przyjęta – usługa dokończy wysyłkę).
  Audyt w usłudze: kto, kiedy, liczba odbiorców i skrót SHA-256 adresów – bez treści.
- ✅ Wiadomość sformatowana wklejona z Outlooka z obrazami osadzonymi w treści (U1c,
  [opis](docs/dev/u1c-u1d-rich-html-and-salutations.md), część A): *Wklej sformatowaną treść* (Ctrl+Shift+V) bierze
  „HTML Format” ze schowka (Outlook klasyczny i nowy, Word, Edge/Chrome, Firefox) i zachowuje czcionki, rozmiary,
  kolory, łącza, tabele i listy – style klas Outlooka (`MsoNormal` …) wpisane w atrybuty `style`, komentarze
  warunkowe, elementy `o:`/`v:`/`w:` i właściwości `mso-*` usunięte (poza odstępami akapitu Worda
  `mso-margin-top-alt`/`mso-margin-bottom-alt`, które klasyczny Outlook stosuje), listy Worda zamienione na
  `ul`/`ol`, łącza Safe Links rozwinięte, pola rozcięte przez Outlooka (`{<span>sAMAccountName</span>}`) naprawione;
  ten sam sanitizer
  (AngleSharp, listy dozwolonych znaczników, atrybutów i właściwości CSS, bez ukrytej treści i nakładek) sprawdza HTML
  w programie Sternik AD i w usłudze Watchdog. Łącza do domen spoza listy dozwolonych są w *Wynikach wklejania*
  z akcjami *Zezwól na domenę …* i *Usuń łącze*. Obrazy (`clip_image001.png` Outlooka – tylko z folderu tymczasowego,
  nigdy z udziału sieciowego; `data:` z przeglądarek; *Wklej obraz* ze schowka) są wczytywane raz, sprawdzane (PNG,
  JPEG, GIF po zawartości, do 1 MB i 4096 px, do 10 w wiadomości i 2 MB razem), oczyszczane z metadanych (EXIF z GPS)
  i wysyłane jako obrazy osadzone (`multipart/related`, `Content-ID`, `cid:`), nie jako załączniki; obrazy z internetu
  nigdy nie są pobierane (usuwane z ostrzeżeniem). Szablon z obrazami: obrazy w folderze `message-images` obok ustawień
  (to ustawienia operatora, nie dane katalogu), eksport szablonów w wersji 2 z obrazami (wersja 1 nadal się importuje).
  Podgląd: *Podgląd formatowania* w edytorze i karta *Widok* każdej wiadomości – WebView2 bez skryptów, nawigacji i
  sieci (treść i obrazy tylko z pamięci, folder tymczasowy usuwany przy zamknięciu), a bez środowiska WebView2 albo po
  wyłączeniu w ustawieniach (`UserMessages.RenderedPreview`) – źródło HTML. Watchdog przyjmuje obrazy (możliwość
  `inlineImages` w `GET /api/v1/user-messages/status`, przełącznik `userMessages.allowInlineImages`, limit miejsca
  `userMessages.maxStoredImageMb`, trasa do 6 MiB; obrazy tylko w treści wiadomości w kolejce, usuwane po wysłaniu); gdy
  usługa jest starsza, Sternik AD zatrzymuje wysyłkę i proponuje *Wyślij bezpośrednio przez SMTP* albo *Wyślij bez
  obrazów* – nigdy nie gubi obrazów po cichu. Testy jednostkowe (CF_HTML, CSS, sanitizer z próbkami złośliwymi, import
  próbek z Outlooka, Worda i przeglądarek, obrazy, plan), MIME obu nadawców, Mailpit (dwa obrazy jako części *inline*
  o tych samych bajtach), kontrakt i API usługi, migracja 0007, test laboratoryjny przez usługę, modelu okna, testy UI
  i zrzut `24-user-messages-rich-html.png` (Windows).
- ✅ Wysyłka przez Outlooka (trzeci sposób wysyłki, z etapu U5): *Ustawienia → Wiadomości e-mail → Sposób wysyłki →
  Przez Outlooka* wysyła wiadomości klasycznym Outlookiem na komputerze operatora – z konta wybranego pod nim w *Konto
  Outlooka* (*Pobierz konta z Outlooka*; puste – konto domyślne profilu), opcjonalnie *w imieniu* adresu nadawcy z
  ustawień.
  Szablony, stopka, brak załączników, lista dozwolonych domen, podgląd, raport i „Ponów nieudane” bez zmian; okno
  wysyłki pokazuje *Wysyłka przez Outlooka: …*, a raport kody `outlook.*` z podpowiedzią. Tryb automatyczny nadal wybiera
  Watchdoga albo SMTP, nigdy Outlooka. Wymagania (klasyczny Outlook, ten sam poziom uprawnień co Sternik AD,
  zabezpieczenie Outlooka przed programami): [KORESPONDENCJA.md, rozdz. 10](docs/KORESPONDENCJA.md#10-wiadomości-do-użytkowników-u1-przez-outlooka).
- ⬜ XOAUTH2 (Exchange Online) w wysyłce bezpośredniej – nie pasuje do istniejącego kodu MSAL (poufny klient usługi
  Watchdog); Exchange Online z OAuth2 – przez Watchdoga (U1b, ✅) albo przez Outlooka (U5, ✅).
- ✅ Testy: jednostkowe (pola i daty z polskimi znakami w obu językach i strefie Europe/Warsaw, reguły bezpieczeństwa,
  wstrzykiwanie nagłówków, plan i podgląd, limit tempa, ponawianie, zatrzymanie, raport CSV), modelu okna na fałszywym
  DC z polską firmą przykładową, transportu SMTP na serwerach SMTP w procesie (STARTTLS z przypiętym certyfikatem,
  465, odrzucenia, 535 5.7.139) i na Mailpit (polski temat i treść, odrzucenie, ponowienie 4xx, limit tempa), test UI,
  test dymny i zrzut ekranu `18-user-messages.png`; U1b: kontrakt JSON, punkt końcowy usługi w procesie (role
  administrator / obserwator / brak / odmowa, walidacja, idempotencja, limity, przełącznik, odbiornik SMTP, odrzucenie,
  „w kolejce”), magazyn audytu, klient HTTPS, transport Sternika AD na fałszywym kliencie, test laboratoryjny z Mailpit.
- 🟡 Do weryfikacji na Windows i Exchange: uwierzytelnianie bieżącym kontem Windows (GSSAPI/NTLM) wobec Exchange
  on-premises, wysyłka do ≥ 500 odbiorców z zaznaczenia, test „żadnych danych katalogu na dysku” po wysyłce; U1c:
  wklejanie z prawdziwego schowka Outlooka, Worda i przeglądarek, podgląd WebView2 i jego zastępczy widok źródła, wygląd
  wysłanej wiadomości w Outlooku, Gmailu i telefonach; U1d: zwroty dla prawdziwych danych `personalTitle` i nazw
  wyświetlanych (testy UI i zrzuty `24-…` i `25-…` działają tylko w CI na Windows); wysyłka przez Outlooka – z
  prawdziwym klasycznym Outlookiem (pilotaż U5).
- ⚠ Znane ograniczenia U1c i U1d:
  - *Wstaw pole* dopisuje pole do treści tekstowej; w treści HTML pole (np. `{$salutation}`) wpisuje się w Outlooku
    przed skopiowaniem albo w źródle HTML – pola rozcięte przez Outlooka są naprawiane przy wklejaniu.
  - Obrazy z internetu (`http(s)`) nigdy nie są pobierane – są usuwane z ostrzeżeniem; obraz trzeba wkleić z treścią
    albo *Wklej obraz*. Szablon U1b z takim obrazem pokazuje błąd do czasu jego usunięcia (zasada U1c).
  - Starsza usługa Watchdog (U1b) nie przyjmuje obrazów (Sternik AD proponuje SMTP albo wysyłkę bez obrazów) i nadal
    stosuje dawną, ostrzejszą kontrolę HTML do całej treści, więc może odrzucić wiadomość, którą nowa usługa przyjmie.
  - Na Windows zamiana bitmapy ze schowka na PNG (gdy schowek nie ma formatu PNG) działa jeszcze w wątku interfejsu –
    przy bardzo dużym obrazie okno chwilę nie odpowiada; wpisywanie stylów z arkusza przy wklejaniu nie ma górnego
    limitu czasu (działa w tle, tylko na komputerze operatora).
  - *Zezwól na domenę …* zna wybraną listę domen współdzielonych (Microsoft 365, Google, GitHub, hostingi, skracacze
    adresów) – dla nich proponuje pełną nazwę hosta; pełnej listy sufiksów publicznych (PSL) nie ma.
  - Płeć z imienia to reguły polskie z listami wyjątków: w wiadomościach angielskich reguła „-a” rozstrzyga tylko dla
    imion polskich (polska litera albo lista wbudowana – „Jan” daje „Mr”); inne imiona spoza list dają zwrot
    neutralny z ostrzeżeniem – pewną płeć daje atrybut płci albo lista imion w ustawieniach.
  - Tytuł w atrybucie, którego ostatniej części po przecinku nie rozpoznano, może dać niepełny `{$title}`
    (`prof. dr hab., czł. koresp. PAN` → „prof. dr hab. czł.”); zwrot i płeć są poprawne.

**Zakres (specyfikacja):**

- **Skąd wysłać:**
  - **jeden użytkownik** – przycisk *Wyślij wiadomość…* w oknie właściwości (także w menu kontekstowym i palecie
    poleceń); okno wysyłki otwiera się z danymi tego konta, a przez okno wyboru obiektów można dopisać kolejnych
    odbiorców;
  - **wielu użytkowników** – zaznaczenie na liście, wynik wyszukiwania, szybki filtr, zapisany widok, członkowie grupy
    (także zagnieżdżeni), plik CSV, lista z przeglądu kont (U2) – te same źródła co w edycji zbiorczej.
- **Szablony wiadomości:** temat i treść (tekst oraz HTML w prostym edytorze), wersje PL/EN wybierane wg
  `preferredLanguage` odbiorcy (domyślny język w ustawieniach), biblioteka szablonów z eksportem i importem dla zespołu
  (jak zapisane widoki – sam tekst z polami, bez danych katalogu). Pola z silnika szablonów edycji zbiorczej
  (`{givenName}`, `{sAMAccountName|lower}` …) rozszerzone o wartości wyliczane, z datami w języku wiadomości i w strefie
  Europe/Warsaw: `{$passwordExpires:d MMMM yyyy}`, `{$passwordExpiresInDays}`, `{$accountExpires:dd.MM.yyyy}`,
  `{$lastLogon}`, dane przełożonego (`{$manager:displayName}`) i pola wpisywane przez operatora przy wysyłce
  (`{$input:termin}`). Przykład: *„Dzień dobry {givenName}, hasło do konta {sAMAccountName} wygaśnie
  {$passwordExpires:d MMMM yyyy} (za {$passwordExpiresInDays} dni).”*
- **Szablony wbudowane:** hasło wygasa za N dni (dnia …), hasło wygasło dnia …, konto wygasa / wygasło, konto
  zablokowane / odblokowane, wymagana zmiana hasła przy następnym logowaniu, konto zostanie wyłączone z powodu braku
  aktywności, wiadomość dowolna.
- **Warunek z parametrem:** szablon może mieć warunek wysyłki (np. „hasło wygasa w ciągu N dni”, N podawane przy
  wysyłce). Kto w chwili planu go nie spełnia (np. zmienił hasło po wczytaniu listy), jest pomijany z uwagą w podglądzie.
  Data wygaśnięcia hasła zawsze z `msDS-UserPasswordExpiryTimeComputed` (uwzględnia FGPP); „hasło nigdy nie wygasa”
  i „musi zmienić hasło” rozpoznawane osobno.
- **Adresaci:** `mail` konta (zapasowo główny adres `SMTP:` z `proxyAddresses`), dodatkowo lub zamiast niego przełożony
  (`manager`) – np. dla kont bez skrzynki i kont kontrahentów; DW do helpdesku, adres odpowiedzi. **Zawsze osobna
  wiadomość dla każdego użytkownika** – nigdy wspólna lista adresów w polach Do/DW.
- **Potok jak w edycji zbiorczej:**
  1. **Plan** – świeży odczyt z przypiętego DC, wyrenderowanie każdej wiadomości.
  2. **Walidacja** – brak adresu, konto wyłączone, puste pole w treści, niespełniony warunek, powtórzony odbiorca, zbyt
     długi temat.
  3. **Podgląd** – gotowa wiadomość każdego odbiorcy (przełączanie odbiorców, filtr ostrzeżeń i błędów, wykluczanie
     pojedynczych osób), wiadomość testowa do siebie.
  4. **Wysyłka** – w tle, z postępem i anulowaniem; limit tempa (domyślne limity Exchange Online: 30 wiadomości na
     minutę i 10 000 odbiorców dziennie na skrzynkę), ponawianie błędów przejściowych SMTP (4xx); powyżej progu
     z ustawień potwierdzenie przez wpisanie liczby odbiorców.
  5. **Raport** – status każdego odbiorcy (przyjęta przez serwer / odrzucona z kodem SMTP i podpowiedzią, jak w testach
     kanałów Watchdoga), „ponów nieudane”, eksport CSV na żądanie, wpis w dzienniku sesji (szablon i liczba odbiorców –
     bez treści).
- **Transport:** SMTP z wymaganym STARTTLS, TLS 1.2+ i weryfikacją certyfikatu. Zalecane: **wysyłka przez usługę
  Sternik Watchdog** – ta sama konfiguracja SMTP (przekaźnik, Basic, Exchange Online OAuth2 – Basic SMTP AUTH w Exchange
  Online jest wyłączane), sekrety zaszyfrowane po stronie usługi, kolejka z ponawianiem, dziennik wysyłek i nowa rola
  „Wysyłający” wg grupy AD. Wariant bez usługi: wysyłka bezpośrednio ze Sternika AD przez przekaźnik bez logowania albo
  z logowaniem bieżącym kontem Windows; hasło SMTP, jeśli jest potrzebne, tylko w pamięci na czas sesji (zasada
  „nigdy nie zapisujemy haseł”). Trzecia możliwość (od U5): wysyłka przez klasycznego Outlooka operatora – z jego konta
  i profilu, bez konfiguracji SMTP w programie Sternik AD.
- **Bezpieczeństwo i RODO:** w szablonie nie da się umieścić hasła (nie ma takiego pola – wysyłanie nowego hasła
  e-mailem jest zablokowane); łącza tylko do domen z listy dozwolonych, stała stopka „nigdy nie prosimy o podanie
  hasła”, bez załączników; wartości z AD są kodowane w HTML, a z tematu i nagłówków usuwane są znaki nowej linii
  (ochrona przed wstrzyknięciem nagłówków); nagłówek `Auto-Submitted: auto-generated` (bez pętli autoodpowiedzi);
  polskie znaki w temacie i treści (UTF-8, RFC 2047). Wyrenderowane wiadomości i listy odbiorców istnieją tylko
  w pamięci; na dysku są wyłącznie szablony i ustawienia (zasada „brak danych katalogu na dysku”).

#### U2 – Przegląd stanu kont 🟡

**Stan realizacji (pierwsza wersja gotowa):**

- ✅ Okno *Przegląd kont* (Narzędzia → *Przegląd kont…*, paleta poleceń; jedno okno na aplikację): zakres – cała
  domena, jednostka organizacyjna z poddrzewem, zapisany widok (jego kontener, filtr i chipy), członkowie grupy
  (zagnieżdżeni, `LDAP_MATCHING_RULE_IN_CHAIN`, oraz konta, dla których grupa jest podstawową); N dni dla sprawdzeń i
  wybór sprawdzeń zapamiętywane w ustawieniach; *Sprawdź* (F5) / *Przerwij*. Jedno stronicowane zapytanie o konta
  użytkowników (`sAMAccountType`) z filtrem wstępnym złożonym z filtrów sprawdzeń (chipy fazy 1 tam, gdzie istnieją),
  atrybuty konstruowane (`msDS-User-Account-Control-Computed`, `msDS-UserPasswordExpiryTimeComputed`) tylko odczytywane
  i liczone po stronie klienta, wyniki strumieniowane i oceniane poza wątkiem UI, „stan na godz.”, liczba odczytanych
  kont i kont z uwagami. Wszystkie sprawdzenia z tabeli poniżej jako kafelki z licznikami (pogrupowane obszarami);
  kliknięcie kafelka pokazuje listę z kolumnami właściwymi dla sprawdzenia (sortowanie po kliknięciu nagłówka, daty
  względne „za 5 dni” / „3 dni temu”).
- ✅ Z każdej listy: właściwości (Enter, dwuklik), edycja zbiorcza (zaznaczenie albo cała lista), eksport CSV na żądanie
  (kolumny listy i DN, separator i kodowanie z ustawień programu – domyślnie separator z ustawień regionalnych). Akcje
  sprawdzeń zawsze przez silnik zmian: odblokuj, wymuś zmianę hasła, wyłącz (z progiem potwierdzenia jak w oknie
  głównym), a przez edytor zbiorczy z podglądem: przedłuż ważność (data wygaśnięcia za 90 dni do zmiany), wyłącz flagę
  higieny haseł, usuń z grup (wszystkie grupy zaznaczonych kont), ukryj w GAL (`msExchHideFromAddressLists`, tylko ze
  schematem Exchange). Po zmianach (także z edytora zbiorczego i innych okien) zmienione konta są czytane ponownie i
  oceniane od nowa – listy i liczniki aktualizują się bez ponownego przeglądu.
- ✅ *Dokładne ostatnie logowanie (wszystkie DC)* na listach „Nieaktywne” i „Nigdy nie logowane”: `lastLogon` ze
  wszystkich kontrolerów domeny (lista z partycji konfiguracji), każdy przez własną, krótkotrwałą sesję przypiętą do
  tego DC; konta aktywne mimo wszystko znikają z list, kontroler, z którego nie udało się odczytać, jest wymieniony w
  komunikacie razem z powodem (np. upływ limitu czasu albo odmowa dostępu).
- ✅ *Próby z błędnym hasłem (wszystkie DC)* na liście „Zablokowane teraz”: `badPwdCount` i `badPasswordTime` wybranych kont
  z każdego kontrolera domeny. Liczniki są wypisane przy każdym DC, który ma coś w liczniku, i nigdy nie są sumowane,
  najnowsze błędne hasło ze wszystkich DC jest pokazane z nazwą kontrolera, kontroler, którego nie dało się odczytać, jest
  wymieniony, a gdy nie da się odczytać listy kontrolerów, zapytany zostaje tylko kontroler okna i lista to mówi.
- ✅ Listy „Nieaktywne”, „Nigdy nie logowane” i „Wyłączone” przekazują zaznaczenie (albo całą listę) kreatorowi nieaktywnych
  kont (*Kreator nieaktywnych kont…*), który czyta konta od nowa i ocenia je własnymi regułami
  ([docs/WIZARDS.md, rozdział 5](docs/WIZARDS.md#5-nieaktywne-konta-i-komputery)).
- ✅ Zestawy sprawdzeń zapisywane pod nazwą (np. „Poranny przegląd helpdesku”): sprawdzenia, N dni i zakres (DN w postaci
  przenośnej `{domain}`) – bez danych katalogu.
- ✅ Karta *Konto* okna właściwości – sekcja *Stan konta*: blokada (od kiedy), wygaśnięcie hasła z liczbą dni (z FGPP;
  bez atrybutu konstruowanego szacunek z `maxPwdAge` domeny z adnotacją), wygaśnięcie konta („do końca dnia”),
  ostatnie logowanie (`lastLogonTimestamp`, przybliżone), przycisk *Sprawdź na wszystkich DC* (na których DC konto jest
  zablokowane, dokładne ostatnie logowanie i jego DC).
- ✅ Testy: jednostkowe (stan konta z zegarem testowym i strefą Europe/Warsaw – FGPP, „nigdy nie wygasa”, „musi zmienić”,
  koniec dnia przy zmianie czasu), modeli widoku na fałszywym DC z polską firmą przykładową (wszystkie sprawdzenia,
  zakresy, akcje przez potok, przekazanie do edytora zbiorczego, CSV, zestawy, wszystkie DC, przerwanie, koniec sesji),
  test UI, test dymny, zrzut ekranu `17-account-review.png` i test na laboratorium Samba (filtry wstępne przyjęte przez
  serwer, atrybuty konstruowane w wyszukiwaniu poddrzewa, blokada po 5 błędnych hasłach, wygaśnięcia, flagi,
  przełożony wyłączony, członkostwo zagnieżdżone, lista DC).
- ✅ *Wyślij wiadomość…* z list przeglądu (szablon pasujący do sprawdzenia, z N dni przeglądu) i z karty Konto – okno
  wysyłki z U1.
- 🟡 Do weryfikacji na Windows Server: zgodność z `Get-ADUser` (`LockedOut`, `PasswordExpired`,
  `msDS-UserPasswordExpiryTimeComputed`, `AccountExpirationDate`, `LastLogonDate`) także dla kont objętych FGPP, czas
  przeglądu 10 000 kont, test „żadnych danych katalogu na dysku” po przeglądzie.

**Okno *Przegląd kont*** (menu Narzędzia, paleta poleceń): zakres (domena, OU z poddrzewem, zapisany widok, członkowie
grupy), parametry (N dni dla każdego sprawdzenia, zapamiętywane w ustawieniach) i jeden przycisk *Sprawdź*. Jedno
stronicowane zapytanie z potrzebnymi atrybutami, wyniki strumieniowane, z możliwością przerwania i „stanem na godz.”;
kafelki z licznikami, a kliknięcie kafelka otwiera listę kont z kolumnami właściwymi dla danego sprawdzenia.

| Sprawdzenie | Skąd dane | Co dalej |
|---|---|---|
| Zablokowane teraz | `lockoutTime` + bit 0x10 w `msDS-User-Account-Control-Computed`; na żądanie liczba błędnych haseł i ostatnie błędne hasło na każdym DC (`badPwdCount`, `badPasswordTime`) | odblokuj, wiadomość „konto zablokowane / odblokowane” |
| Hasło wygasło / wygasa w ≤ N dni | `msDS-UserPasswordExpiryTimeComputed` | wiadomość „hasło wygasa dnia …”, wymuszenie zmiany hasła |
| Konto wygasło / wygasa w ≤ N dni | `accountExpires` („koniec dnia”, jak na karcie Konto) | przedłuż (data wygaśnięcia), wiadomość do użytkownika lub przełożonego |
| Wyłączone | UAC 0x2 | kreator nieaktywnych kont (faza 3) |
| Musi zmienić hasło | `pwdLastSet = 0` | wiadomość |
| Nieaktywne > N dni, nigdy nie logowane | `lastLogonTimestamp` (opóźnienie 9–14 dni), na żądanie dokładny `lastLogon` ze wszystkich DC; „nigdy”: brak logowania i `whenCreated` starsze niż N dni | wyłącz, kreator nieaktywnych kont, wiadomość „konto zostanie wyłączone” |
| Higiena haseł | hasło nigdy nie wygasa, hasło niewymagane (PASSWD_NOTREQD), szyfrowanie odwracalne, hasło starsze niż N dni (`pwdLastSet`) | edycja zbiorcza flag, wymuszenie zmiany hasła |
| Gotowość do powiadomień | brak `mail`, brak przełożonego, przełożony wyłączony | uzupełnij atrybuty (edycja zbiorcza) |
| Pozostałości wyłączonych kont | wyłączone, ale nadal w grupach (poza podstawową) lub widoczne w GAL | usuń z grup, ukryj w GAL |
| Konta uprzywilejowane z problemem | `adminCount = 1` lub członkostwo (zagnieżdżone) w grupach chronionych + któreś z powyższych | raport dla bezpieczeństwa |

- Z każdej listy: otwórz właściwości, przekaż do edycji zbiorczej, **przekaż do wysyłki wiadomości z pasującym
  szablonem**, eksport CSV na żądanie; z list nieaktywnych, nigdy nie logowanych i wyłączonych także do kreatora
  nieaktywnych kont. Zestawy sprawdzeń można zapisać pod nazwą (np. „Poranny przegląd helpdesku”).
- **Pojedyncze konto:** na karcie Konto okna właściwości podsumowanie stanu – blokada (także na innych DC), data
  wygaśnięcia hasła i liczba dni do niej, wygaśnięcie konta, ostatnie logowanie – z przyciskiem *Wyślij wiadomość…*.
- Atrybutów konstruowanych nie da się użyć w filtrze, więc przegląd filtruje wstępnie na serwerze, gdzie się da (jak
  chipy z fazy 1, [RESEARCH.md 4.5](docs/RESEARCH.md#45-szybkie-filtry-w-stylu-search-adaccount)), a resztę liczy po stronie
  klienta; wyniki istnieją tylko w pamięci.

#### U3 – Automatyczne przypomnienia (usługa Watchdog)

- Rozszerzenie „Terminów” Watchdoga o wiadomości **do samych użytkowników**: hasło wygasa za 14 / 7 / 3 / 1 dni (progi
  konfigurowalne), konto wygasa (do użytkownika lub przełożonego) – z szablonów U1, w godzinach wysyłki, z przesunięciem
  na poprzedni dzień roboczy, gdy termin wypada w weekend lub święto.
- Każdy próg wysyłany raz (klucz: konto + `pwdLastSet` + próg) – zmiana hasła kończy serię; zakres (OU, grupy)
  i wyjątki (konta serwisowe, konta bez skrzynki); konta, do których nie da się wysłać wiadomości, trafiają do raportu
  dziennego helpdesku.
- Pierwsze 7 dni w trybie na sucho (tylko raport, kto dostałby wiadomość) – jak tryb wdrożenia reguł.
- Uzasadnienie: monit Windows przy logowaniu nie dociera do osób pracujących przez VPN, OWA i na urządzeniach
  mobilnych; przypomnienia zastępują skrypty z przestarzałym `Send-MailMessage` uruchamiane z Harmonogramu zadań.
- Wymaga kolejnego uzupełnienia [ADR-0008](docs/adr/0008-watchdog-dane-w-osobnym-folderze.md): kolejka wysyłek przenosi
  już wiadomości do użytkowników (uzupełnienie U1b), ale przy U3 usługa przechowuje też zapis przypomnień już wysłanych
  (konto, `pwdLastSet`, próg) – z retencją i ograniczonym dostępem.

#### U4 – Uprawnienia kont 🟡 (U4a, U4b i U4c: 🟡)

**Cel:** jedna lista wszystkich kont, które mają jakiekolwiek uprawnienia ponad zwykłego użytkownika domeny – „nawet
minimalnie więcej niż inni” – z poziomem każdego ustalenia (Tier 0 / wysoki / podwyższony / drobny), ścieżką „skąd to
ma” (konto → grupa A → grupa B → Operatorzy kont) i zakresem. Cztery źródła: (1) grupy i „power users”, (2) ryzykowne
ustawienia konta – U4a; (3) delegowania w ACL – U4b; (4) uprawnienia lokalne z GPO – U4c. Opis techniczny:
[docs/dev/u4-privileged-access.md](docs/dev/u4-privileged-access.md).

**Stan realizacji – U4 zaimplementowane w całości: U4a (grupy, ustawienia kont, podobne konta, kreator filtrów), U4b
(delegowania w ACL) i U4c (uprawnienia lokalne z GPO); czeka na pilotaż na Windows Server AD.** Wszystko sprawdzono
testami na fałszywym kontrolerze domeny i na laboratorium Samba 4.19, nie na Windows Server: domyślne ACL Windows,
Exchange, LAPS, czytnik SYSVOL dla Windows i zgodność z `gpresult` potwierdzi dopiero pilotaż (szczegóły przy każdej
części poniżej i w [znanych ograniczeniach](#znane-ograniczenia)).

- ✅ Zakładka *Uprawnienia* w oknie *Przegląd kont*: ten sam zakres co U2 (domena, OU z poddrzewem, zapisany widok,
  członkowie grupy) i nowe pole *Filtr* (zapisany filtr, dla obu zakładek); *Sprawdź* (F5) uruchamia wybraną zakładkę,
  wyniki strumieniowane, *Przerwij*. Jedno stronicowane zapytanie o grupy zabezpieczeń (graf członkostwa w pamięci:
  najkrótsza ścieżka zagnieżdżenia, grupa podstawowa, cykle, *Wszyscy* / *Użytkownicy uwierzytelnieni* zagnieżdżeni
  w grupach; grupy dystrybucyjne pominięte) i jedno o konta (użytkownicy, opcjonalnie komputery i gMSA); wyniki
  tylko w pamięci okna.
- ✅ Źródło 1 – grupy: katalog 40 grup wbudowanych rozpoznawanych po SID/RID (nigdy po zlokalizowanej nazwie): Tier 0
  (Administratorzy, Domain Admins, Enterprise Admins, Schema Admins, kontrolery domeny, Operatorzy kont / serwerów /
  drukowania / kopii zapasowych, Key Admins, DnsAdmins, grupy Exchange z uprawnieniami do domeny), wysoki (Group Policy
  Creator Owners, Cert Publishers, RODC, Organization Management), podwyższony (Użytkownicy pulpitu zdalnego, Remote
  Management Users, Hyper-V Administrators, Replikator …) i drobny (Czytelnicy dziennika zdarzeń, Performance Monitor /
  Log Users, Distributed COM Users, Network Configuration Operators …); poziom każdej grupy można zmienić
  w ustawieniach zakładki. Własne grupy i konta („Oznacz grupy…”, „Oznacz konta…” – poziom i notatka) oraz reguły
  „oznacz jako uprzywilejowane z poziomem X” z zapisanego filtra – dla kont albo dla grup (wtedy ich członkowie,
  także zagnieżdżeni).
- ✅ Źródło 2 – ryzykowne ustawienia konta: konta wbudowane (Administrator, krbtgt), `adminCount = 1` (także osierocony
  – bez grupy chronionej, z akcją *Wyczyść adminCount…*), konto użytkownika z SPN (kerberoasting), delegowanie
  nieograniczone (poza kontrolerami domeny), ograniczone i z przejściem protokołu (Tier 0, gdy cel jest na kontrolerze
  domeny), RBCD ustawione na koncie, `sIDHistory` (wyższy poziom dla SID tej domeny lub grupy uprzywilejowanej), brak
  preautentykacji Kerberos.
- ✅ Odstępstwa od podobnych kont: grupa (bezpośrednia), której nie ma nikt albo mniej niż N % (domyślnie 20 %)
  z co najmniej M (5) kont w tej samej OU, w tym samym dziale lub na tym samym stanowisku – „ma 2 grupy, których nie ma
  nikt inny w Księgowości”; wymiary i progi w ustawieniach, przełącznik *Tylko nietypowe na tle podobnych kont*.
- ✅ Lista kont: poziom konta (najwyższy z ustaleń), źródła, liczba ustaleń, „nietypowe”, lokalizacja; kafelki z liczbą
  kont na każdym poziomie i przełączniki źródeł; panel szczegółów – każde ustalenie z poziomem, ścieżką *Skąd*,
  *Zakresem*, opisem *Co daje*, wartościami (SPN, cele delegowania, SID) i notatką operatora. Akcje przez silnik zmian
  z podglądem: *Usuń z grupy…* (grupa bezpośrednia na ścieżce wybranego ustalenia), *Wyczyść adminCount…*, *Wyłącz
  konto*, właściwości, edycja zbiorcza, *Wyślij wiadomość…*, eksport CSV na żądanie (z kolumną wszystkich ustaleń).
  Lista „Konta uprzywilejowane z problemem” (U2) prowadzi do zakładki („Wszystkie konta uprzywilejowane: N →”).
- ✅ Kreator filtrów (Narzędzia → *Zapisane filtry…*, paleta poleceń, ustawienia zakładki): grupy warunków łączone I /
  LUB; operatory równa się, różne od, zawiera, zaczyna się od, kończy się na, istnieje, nie istnieje, większe / mniejsze
  lub równe, data starsza / nowsza niż N dni, flaga ustawiona / nieustawiona, członek grupy (także pośrednio) / nie jest
  członkiem; atrybuty ze schematu, podgląd LDAP na żywo (zawsze przez `LdapFilter`), problemy wskazane przy warunku,
  *Testuj* (liczba pasujących obiektów), surowy LDAP ze sprawdzeniem składni; warunki na atrybutach konstruowanych
  sprawdzane po stronie klienta. Filtry zapisywane pod nazwą (tylko warunki – jak zapisane widoki, bez danych
  katalogu), eksport/import JSON dla zespołu. Użycie: filtr zakresu przeglądu, chipy zapisanych filtrów na listach
  obiektów obok szybkich filtrów (zachowywane przez *Zapisz jako widok*) i reguły uprawnień.
- ✅ Wiele połączeń jednocześnie: *Przegląd kont* (z zakładką *Uprawnienia*), *Zapisane filtry* i kreator filtrów są
  oknami połączenia – jedno na okno główne, z jego paskiem, kolorem i domeną w tytule; przegląd czyta tylko przez sesję
  swojego okna (jego kontroler domeny i konto – także SYSVOL dla uprawnień lokalnych z GPO), a akcje idą przez silnik
  zmian tego okna. Zapisane filtry i ustawienia zakładki *Uprawnienia* (poziomy grup, oznaczenia, reguły, podobne
  konta) są wspólne dla wszystkich okien: zmiana zapisana w jednym oknie od razu pokazuje się w drugim i nie zostaje
  cofnięta przez jego następny zapis.
- ✅ Testy: jednostkowe (katalog grup, kompilator i ewaluator filtrów z polskimi znakami, porównanie z podobnymi kontami,
  skaner na fałszywym katalogu z polskimi nazwami grup wbudowanych, spójność z poziomami grup Watchdoga), modeli widoku
  (zakładka, akcje przez potok, ustawienia bez wyników przeglądu, filtry, chipy, widoki), test UI, test dymny, zrzut
  ekranu `19-privileged-access.png`, test na laboratorium Samba (zagnieżdżenie do Operatorów kont przez dwie grupy,
  delegowanie, SPN, osierocony `adminCount`, brak preautentykacji, każdy operator kreatora przyjęty przez serwer).
- 🟡 Do weryfikacji na Windows Server: czas dla 10 000 kont bez zamrożeń UI, domena podrzędna (Enterprise / Schema
  Admins z domeny głównej lasu), zgodność z `Get-ADGroupMember -Recursive` i raportami narzędzi audytowych.

**U4b – delegowania w ACL** 🟡 (gotowe, czeka na pilotaż):

- ✅ Źródło *Delegacje w AD*: deskryptory zabezpieczeń (właściciel i DACL, kontrolka SD flags) domeny, wszystkich OU,
  `CN=Users`, `CN=Computers`, `CN=Builtin`, `CN=Policies` i każdego obiektu GPO, AdminSDHolder i obiektów Tier 0
  (kontrolery domeny, Administrator, `krbtgt`, grupy chronione i grupy Tier 0) – kilka zapytań na przebieg, na
  kontrolerze sesji, tylko w pamięci. Użytkownicy, grupy i komputery pojedynczo tylko z opcją *Głębokie skanowanie*
  w ustawieniach zakładki (domyślnie wyłączona, wolniejsza).
- ✅ Pomijane wartości domyślne: ACE z `defaultSecurityDescriptor` klasy w schemacie (*CREATOR OWNER* = właściciel
  obiektu lub konto z `mS-DS-CreatorSID`, które dołączyło komputer w ramach `ms-DS-MachineAccountQuota`), domyślni powiernicy (SYSTEM, Administratorzy, Domain/Enterprise Admins, kontrolery domeny, Key Admins …)
  i to, co AD nadaje przy instalacji (Operatorzy kont i drukowania na `CN=Users`/`CN=Computers`, Group Policy Creator
  Owners na `CN=Policies`); uprawnienie dziedziczone pokazane raz – przy kontenerze, z którego pochodzi, i dodatkowo
  przy obiekcie Tier 0, który je dziedziczy (np. DnsAdmins w `CN=Users`, OU kontrolerów domeny) – tam z poziomem Tier 0.
- ✅ Prawa i poziomy: pełna kontrola, WriteDacl, WriteOwner i właściciel (Tier 0 na domenie, AdminSDHolder, obiekcie
  Tier 0 i GPO dołączonym do domeny lub OU kontrolerów, inaczej wysoki), DCSync (`DS-Replication-Get-Changes-All`,
  Tier 0), reset hasła, zmiana członków grup, wszystkie prawa rozszerzone, zapis wszystkich właściwości, `gPLink`,
  edycja GPO, zapis `msDS-KeyCredentialLink` i RBCD (wysoki), tworzenie i usuwanie obiektów (podwyższony), odczyt hasła
  LAPS (wysoki dla serwerów, inaczej podwyższony); GUID-y typów obiektów rozpoznawane ze schematu i `CN=Extended-Rights`.
  Podmioty wpisane w RBCD konta dostają „może podszywać się pod dowolnego użytkownika wobec tego konta” (Tier 0 wobec
  kontrolera domeny, wysoki wobec serwera).
- ✅ Członkowie grup z ACE dostają ustalenie ze ścieżką przez graf członkostwa (konto → grupa A → grupa B), także
  *Użytkownicy uwierzytelnieni* / *Wszyscy*; tytuł „Uprawnienie w zabezpieczeniach obiektu Firma”, prawa po polsku,
  zakres = obiekt. Parser deskryptorów przeniesiony z Watchdoga do AdMng.Core (Watchdog korzysta z niego dalej).
- ✅ Testy: jednostkowe na prawdziwych binarnych deskryptorach (polskie nazwy, wartości domyślne, dziedziczenie,
  głębokie skanowanie, LAPS, SDDL), modeli widoku zakładki, test UI, test na laboratorium Samba z delegowaniem przez
  `samba-tool dsacl` (reset hasła i członkostwo na OU testu, pełna kontrola użytkownika; zmiany tylko w OU testu).
- 🟡 Do weryfikacji na Windows Server: brak fałszywych ustaleń na świeżej domenie Windows (domyślne ACL różnią się od
  Samby), Exchange, LAPS (legacy i Windows LAPS), czas głębokiego skanowania dla 10 000 kont, właściciel i ACE
  komputerów dołączonych w ramach `ms-DS-MachineAccountQuota`.

**U4c – uprawnienia lokalne z GPO** 🟡 (gotowe, czeka na pilotaż):

- ✅ Źródło *Uprawnienia lokalne z GPO* w zakładce *Uprawnienia*: obiekty GPO z `CN=Policies`, połączenia z `gPLink`
  i `gPOptions` domeny, jednostek organizacyjnych i lokacji (kolejność połączeń, wymuszenie, blokada dziedziczenia,
  połączenia wyłączone, GPO z wyłączoną konfiguracją komputera) oraz konta komputerów – zakresem ustalenia są komputery,
  do których GPO faktycznie dociera (*Komputery w …* – kontener połączenia), z liczbą kontrolerów domeny, serwerów
  i stacji roboczych. Ustawienia z najwyższym pierwszeństwem wygrywają jak w kliencie zasad grupy.
- ✅ Z SYSVOL kontrolera sesji (`\\<DC sesji>\SYSVOL\…\{GUID}`, nigdy ścieżka z `gPCFileSysPath`), tylko w pamięci,
  z limitem rozmiaru: `GptTmpl.inf` – *Grupy z ograniczeniami* (obie formy: *Członkowie* i *Członek grupy*)
  i *Przypisywanie praw użytkownika* – oraz *Preferencje zasad grupy* `Groups.xml` (dodawanie i usuwanie członków,
  „usuń wszystkich”, zastąp/usuń; elementy z określaniem elementów docelowych oznaczone jako warunkowe). Parsery są
  wspólne z usługą Sternik Watchdog (`AdMng.Core.GroupPolicy`).
- ✅ Grupy lokalne po SID: Administratorzy (wysoki na serwerach, podwyższony na stacjach), Operatorzy kopii zapasowych
  (wysoki), Użytkownicy zaawansowani, Użytkownicy pulpitu zdalnego, Remote Management Users (podwyższony) i drobne;
  wrażliwe prawa: `SeDebugPrivilege`, `SeBackupPrivilege`, `SeRestorePrivilege`, `SeTakeOwnershipPrivilege`,
  `SeLoadDriverPrivilege`, `SeImpersonatePrivilege`, `SeTcbPrivilege`, `SeAssignPrimaryTokenPrivilege`,
  `SeEnableDelegationPrivilege`, `SeCreateTokenPrivilege`, `SeManageVolumePrivilege`, `SeRelabelPrivilege` (wysoki),
  `SeTrustedCredManAccessPrivilege` (podwyższony, na kontrolerach domeny wysoki) oraz logowanie lokalne i przez Pulpit
  zdalny na kontrolerach domeny (podwyższony); `SeSecurityPrivilege` pominięte (na kontrolerach mają je serwery
  Exchange). Na kontrolerach domeny – przez *Default Domain Controllers Policy* albo każdy GPO, który do nich
  dociera – obowiązuje poziom grupy wbudowanej z katalogu (Administratorzy, Operatorzy kopii zapasowych: Tier 0),
  a wrażliwe prawa są Tier 0. *Grupy z ograniczeniami*, które wpisują konto do uprzywilejowanej grupy domeny z katalogu
  (np. Domain Admins) w GPO docierającym do kontrolerów domeny, są ustaleniem z poziomem tej grupy i dopiskiem, że GPO
  wymusza to członkostwo (usunięcie z grupy wróci przy odświeżeniu zasad). Nazwy z GPO zamieniane na SID jednym
  wyszukiwaniem LDAP; *Wszyscy* i *Użytkownicy uwierzytelnieni* dotyczą każdego konta. Filtry zabezpieczeń GPO
  (uprawnienie *Zastosuj zasady grupy*, także odmowa) są oceniane dla każdego komputera z jego grupami.
- ✅ Sesja z innymi poświadczeniami niż konto Windows: SYSVOL czytany w osobnej sesji logowania na czas przebiegu
  (`LogonUser` z nowymi poświadczeniami, jak `runas /netonly`; hasło tylko w pamięci, sesja logowania operatora nie
  dostaje poświadczeń sesji, więc nie ma konfliktu z jego połączeniami SMB); gdy to niemożliwe (proste wiązanie z DN,
  odmowa logowania, brak dostępu do udziału, niedostępny kontroler, system inny niż Windows), pasek nad listą mówi
  dlaczego, a pozostałe źródła działają dalej. Tam też: nieczytelne lub nieprawidłowe pliki GPO i nazwy spoza domeny.
- ✅ Testy: parsery (UTF-16 z BOM, `Groups.xml`, wrogi XML), rozwiązywanie połączeń, źródło na fałszywym katalogu
  z SYSVOL w pamięci (polskie nazwy), zakładka (teksty po polsku, przełączniki, komunikaty, CSV), test UI, laboratorium
  Samba (GPO z `samba-tool`, połączenia i blokada dziedziczenia przez LDAP, pliki zapisane `smbclient` i odczyt całości
  przez testową implementację czytnika SYSVOL).
- 🟡 Do weryfikacji na Windows Server: czytnik SYSVOL z poświadczeniami sesji (osobna sesja logowania `LogonUser`
  z nowymi poświadczeniami) i kontem Windows – jeszcze nigdzie nie uruchomiony, bo wymaga Windows (testy obejmują tylko
  rozbiór nazwy logowania i mapowanie błędów); zgodność z `gpresult` / RSoP. Nie są oceniane zapytania filtrów WMI
  i warunki określania elementów docelowych (pokazywane jako „warunkowo”), lokacje komputerów innych niż kontrolery
  domeny, uprawnienie *Odczyt* w filtrach zabezpieczeń ani kolejność rozszerzeń (Grupy z ograniczeniami i preferencje
  oceniane niezależnie).

**U4b i U4c razem** 🟡: oba źródła są zarejestrowane w aplikacji i działają w jednym przebiegu zakładki (przełączniki
*Delegacje w AD* i *Uprawnienia lokalne z GPO*, wspólny pasek komunikatów); jedno konto może mieć ustalenia z obu, każde
z własną ścieżką i zakresem. Parser deskryptorów zabezpieczeń w AdMng.Core służy delegowaniom w ACL, filtrom
zabezpieczeń GPO i usłudze Watchdog. Sprawdzone testem obu źródeł naraz na fałszywym kontrolerze (obie próbki danych),
testem UI (oba źródła w zakładce; uruchamiany na Windows w CI) i testami na laboratorium Samba obu źródeł w jednym przebiegu (każdy tylko we własnej
OU). Szczegóły: [docs/dev/u4-privileged-access.md, 6.3](docs/dev/u4-privileged-access.md#63-u4b-and-u4c-together-as-built).

#### U5 – Korespondencja (Outlook) i zapytania do właścicieli skrzynek 🟡

**Cel:** program *Korespondencja WPiA* (`MailerWPiA.exe`, masowa wysyłka tej samej wiadomości przez klasycznego
Outlooka – osobna wiadomość do każdego, z kopią w *Elementach wysłanych*, z kontem i podpisem operatora) ze wszystkimi
funkcjami w programie Sternik AD, a do tego **odbiorcy prosto z AD** i **zapytania do właścicieli skrzynek**: konto
skrzynki współdzielonej z imieniem i nazwiskiem osoby, której ją przypisano, prowadzi do jej własnego konta, a osoba
dostaje wiadomość z pytaniem, czy skrzynka jest nadal potrzebna.

**Stan realizacji – zaimplementowane, czeka na pilotaż z klasycznym Outlookiem i Exchange.** Instrukcja dla
użytkownika: [docs/KORESPONDENCJA.md](docs/KORESPONDENCJA.md); opis techniczny:
[docs/dev/u5-outlook-correspondence.md](docs/dev/u5-outlook-correspondence.md).

- ✅ Okno *Korespondencja* (okno połączenia): *Narzędzia → Korespondencja (Outlook)…* (`tools.correspondence`),
  *Akcja → Wyślij korespondencję…* (`object.correspondence`, zaznaczeni użytkownicy, kontakty i członkowie grup) i
  *Akcja → Zapytaj właścicieli skrzynek…* (`object.mailboxOwners`), także z menu kontekstowego listy i palety poleceń.
  Zakładki: *Skrzynki*, *1 · Odbiorcy*, *2 · Wiadomość*, *3 · Podgląd*, *4 · Wysyłka*, *5 · Odpowiedzi*.
- ✅ Odbiorcy: najnowszy plik kontaktów z *Pobranych*, pliki CSV/TSV/TXT, Excel (XLSX/XLSM/XLTX – według adresów
  komórek, każdy arkusz z własnym nagłówkiem), Word (DOCX/DOTX/DOCM), OpenDocument (ODT/ODS), RTF i HTML (tabele z
  kolumnami), schowek, tekst wpisany, przeciągnięte pliki; z AD – zaznaczone obiekty, okno wyboru, członkowie grupy
  (zagnieżdżeni). Każda kolumna to pole `{{Kolumna}}`; pola z AD to **wyrażenia wiadomości do użytkowników** (`{givenName}`,
  `{$salutation}`, `{$honorific:biernik}`, `{$lastLogon:d MMMM yyyy}` …) liczone na żywo z kontrolera okna. Lista *Nie
  wysyłać*, filtr, eksport CSV na żądanie.
- ✅ Pola `{{zwrot}}`, `{{nazwa}}`, `{{email}}`, `{{Pole|tekst gdy puste}}`, pola własne, pola daty (kalendarz i format,
  np. „15 listopada 2026r.”), `{{podpis}}` (podpis Outlooka w wybranym miejscu treści), grupowanie po adresie
  (`{{lista}}`, `{{liczba}}`); pola rozcięte formatowaniem Worda są sklejane.
- ✅ Wiadomość: edytor WYSIWYG (pogrubienie, kursywa, podkreślenie, listy, odsyłacze, wklejanie z Worda i Outlooka z
  obrazkami osadzonymi), podpisy Outlooka z obrazkami, załączniki, *Wyślij jako*, *W imieniu*, dostarczenie o wskazanej
  porze, potwierdzenie przeczytania, przyciski głosowania, osobna wiadomość do każdego albo UDW (do 500 adresatów na
  wiadomość), odstęp między wiadomościami, czcionka, rozmiar i interlinia wiadomości, szablony z eksportem i importem,
  ostatni szkic.
- ✅ Podgląd jak u odbiorcy (700 px, 380 px, pełna szerokość), *Podgląd z Outlooka*, *Otwórz w przeglądarce* (z pamięci,
  pod adresem 127.0.0.1, 15 minut), *Zapisz jako .html*, ostrzeżenia (nieznane i puste pola, data z przeszłości,
  `{{podpis}}` bez podpisu, pole wiersza w temacie wiadomości grupowanej, rzeczy psujące się w poczcie, rozmiar).
- ✅ Wysyłka przez Outlooka na osobnym wątku (okno odpowiada): *Test do siebie*, *Utwórz wersje robocze*, *Wyślij* z
  potwierdzeniem (powyżej 20 wiadomości – wpisanie liczby), *Zatrzymaj*, *Ponów nieudane*, zatrzymanie po 5 błędach z
  rzędu, czas do końca, raport na żądanie; wiadomość najpierw zapisana, a przy błędzie zostaje w *Wersjach roboczych*.
  Dziennik „już wysłane” pomija adresy, do których wysłano wcześniej – przechowuje tylko **skróty adresów** (HMAC z
  kluczem użytkownika chronionym DPAPI), czas i temat – przy zapytaniach o skrzynki osobno dla każdej skrzynki; lista
  odbiorców nie jest zapisywana.
- ✅ Zakładka *Skrzynki*: skrzynki współdzielone, sale i sprzęt albo wszystkie skrzynki (`msExchRecipientTypeDetails`,
  także zdalne), a bez schematu Exchange – wszystkie konta w zakresie; imię i nazwisko właściciela z `givenName`/`sn`,
  nazwy wyświetlanej, opisu albo atrybutu (bez tytułów i uwag); dopasowanie w pamięci bez względu na polskie znaki,
  kolejność imienia i nazwiska, tytuły w nazwie wyświetlanej i nazwiska dwuczłonowe, potwierdzone pełnomocnictwem
  (`msExchDelegateListLink`, `publicDelegates`); statusy do przeglądu, ręczny wybór osoby lub adresu, wykluczenie;
  właściciele trafiają do odbiorców z polami skrzynki i właściciela – jedna wiadomość na skrzynkę albo na właściciela z
  listą jego skrzynek – z dwoma wbudowanymi szablonami *Weryfikacja skrzynki pocztowej* (nazwa skrzynki w temacie,
  termin jako pole daty, podpis w treści) i wersją z listą skrzynek.
- ✅ Zakładka *Odpowiedzi*: głosy z *Elementów wysłanych* Outlooka przypisane do skrzynek, podsumowanie i eksport CSV.
- ✅ Wiadomości do użytkowników (U1) mają trzeci sposób wysyłki – *Przez Outlooka* (rozdział U1 wyżej); nowe pole U1
  `{$created:…}`.
- ✅ Testy: jednostkowe (czytniki wszystkich formatów plików z polskimi znakami i stroną kodową 1250, ochrona przed
  bombami zip, pola i ich naprawa, kompozycja z podpisem i obrazkami, zgodność z pocztą, dziennik, dopasowanie
  właścicieli na próbce 14 skrzynek z polskimi nazwiskami), silnik Outlooka na fałszywym modelu obiektowym (kolejność
  kroków, obrazki `cid:`, wersja robocza po błędzie, klasyfikacja błędów, wątek STA, odczyt głosów), modele okna na
  fałszywym DC i fałszywym Outlooku, testy UI, test dymny i zrzuty `26-…`–`28-…` (Windows).
- 🟡 Do weryfikacji w pilotażu: lista kontrolna w
  [KORESPONDENCJA.md, rozdz. 14](docs/KORESPONDENCJA.md#14-lista-kontrolna-pilotażu) – m.in. Microsoft 365 Apps 32- i
  64-bitowy, Exchange Online i w firmie, *W imieniu*, obrazki w Outlooku, w przeglądarce i w Gmailu, przyciski głosowania i
  odczyt głosów, zabezpieczenie Outlooka przed programami, Sternik AD uruchomiony jako administrator, 300 wiadomości z
  odstępem 3 s, prawdziwe wartości `msExchRecipientTypeDetails` w środowisku hybrydowym.

**Kryteria ukończenia**
- Wiadomość do jednego użytkownika z okna właściwości i do ≥ 500 użytkowników z zaznaczenia: podgląd każdej
  wiadomości, raport per odbiorca, „ponów nieudane”; testy automatyczne z Mailpit na laboratorium Samba (polskie znaki
  w temacie i treści, odrzucenia, limit tempa).
- Data wygaśnięcia hasła w wiadomości i stan kont w przeglądzie zgodne z `Get-ADUser` (`LockedOut`, `PasswordExpired`,
  `msDS-UserPasswordExpiryTimeComputed`, `AccountExpirationDate`, `LastLogonDate`) na laboratorium Windows Server, także
  dla kont objętych FGPP.
- Przegląd 10 000 kont w czasie porównywalnym z jednym `Get-ADUser -Filter *` o tych samych atrybutach, bez zamrożeń UI.
- Test „żadnych danych katalogu na dysku” zaliczony także po przeglądzie i wysyłce (wiadomości są tylko na serwerze
  poczty, a przy wysyłce przez usługę – w jej kolejce zgodnie z ADR).
- Przypomnienia automatyczne: każdy próg dokładnie raz, zmiana hasła przerywa serię, święta przesuwają wysyłkę.
- Uprawnienia kont: 10 000 kont bez zamrożeń UI; na laboratorium Windows Server wszystkie konta z grup Tier 0
  (także zagnieżdżone i przez grupę podstawową), z delegowaniem Kerberos i z delegowaniem w ACL (U4b) są na liście
  z poprawnym poziomem i ścieżką; uprawnienia lokalne z GPO (U4c) zgodne z `gpresult /scope computer` komputerów
  w OU z blokadą dziedziczenia i wymuszonymi połączeniami, także dla sesji z innymi poświadczeniami niż konto Windows;
  test „żadnych danych katalogu na dysku” zaliczony po przeglądzie uprawnień.
- Korespondencja (U5): 300 wiadomości przez klasycznego Outlooka z odstępem 3 s bez zamrożeń okna i bez odrzuceń,
  obrazki osadzone widoczne w Outlooku, w przeglądarce i w Gmailu, głosy odczytane na zakładce *Odpowiedzi*; zapytanie
  do właścicieli skrzynek na prawdziwym katalogu z Exchange (także hybrydowym) bez fałszywych dopasowań; test „żadnych
  danych katalogu na dysku” zaliczony po wysyłce (na dysku tylko dziennik skrótów).

</details>

### Ścieżka C – Microsoft 365: Entra ID, Exchange Online, Teams i SharePoint ⬜

**Cel:** sprawdzanie i obsługa kont także w chmurze Microsoft 365 – od Entra ID po Exchange Online, Teams i
SharePoint – z tego samego narzędzia, po zalogowaniu kontem administratora albo kontem z rolą **Czytelnik globalny
(Global Reader)**. Po zalogowaniu Sternik AD **sam sprawdza role zalogowanego konta** i dopasowuje do nich dostępne
funkcje: czego rola nie pozwala zrobić, jest wyszarzone z informacją, jakiej roli potrzeba. W środowisku hybrydowym
łączy obiekt AD z jego odpowiednikiem w Entra ID. Ścieżka równoległa; korzysta z potoku zmian (faza 2), wielu połączeń
naraz (osobne okno na połączenie) i porównania obiektów.

<details>
<summary><b>Szczegóły ścieżki C</b> – logowanie i role, Entra ID, hybryda, Exchange Online, Teams, SharePoint,
raporty, etapy</summary>

#### Logowanie i wykrywanie ról

- Logowanie interaktywne przez Microsoft (MSAL: przeglądarka systemowa lub menedżer kont Windows) z MFA i dostępem
  warunkowym – Sternik AD nigdy nie widzi hasła. Tokeny tylko w pamięci, osobno dla każdego okna połączenia (jak
  połączenia z kilkoma domenami); zasada „nigdy nie zapisujemy haseł” obejmuje tokeny.
- Zaraz po zalogowaniu odczyt ról zalogowanego konta: role katalogowe Entra ID (aktywne i **kwalifikujące się w PIM**,
  także przypisane przez grupy i ograniczone do jednostek administracyjnych), role RBAC Exchange Online, role
  administratora Teams i SharePoint.
- Role → możliwości, na przykład:

  | Rola | Co odblokowuje |
  |---|---|
  | Czytelnik globalny | podgląd wszystkiego i raporty, bez żadnych zmian |
  | Administrator pomocy technicznej / użytkowników | reset hasła i unieważnienie sesji (pomoc techniczna – tylko kont bez ról), edycja użytkowników i członkostwa |
  | Administrator uwierzytelniania | metody MFA, wymuszenie ponownej rejestracji |
  | Administrator licencji | przydział licencji |
  | Administrator Exchange / adresatów | skrzynki, uprawnienia do skrzynek, przekierowania |
  | Administrator Teams | zespoły, właściciele, zasady Teams |
  | Administrator SharePoint | witryny, administratorzy witryn, udostępnianie zewnętrzne |
  | Administrator globalny | wszystko – z widocznym ostrzeżeniem o pracy na najwyższych uprawnieniach |

- Rola kwalifikująca się w PIM: *Aktywuj rolę* (uzasadnienie, czas trwania); po aktywacji możliwości odświeżają się bez
  ponownego logowania. Panel **„Moje uprawnienia”**: role, ich źródło (bezpośrednio, grupa, PIM) i czas wygaśnięcia.

#### Entra ID

- **Użytkownicy:** wyszukiwanie i właściwości, logowanie zablokowane / dozwolone, ostatnie logowanie (interaktywne
  i nieinteraktywne), licencje i plany usług, **metody uwierzytelniania** (czy ma MFA i jakie), urządzenia, grupy (także
  dynamiczne i z przypisanymi rolami), role administratora, użytkownicy ryzykowni (Entra ID P2), goście (zaproszenie,
  ostatnie logowanie).
- **Grupy:** zabezpieczeń, Microsoft 365, dynamiczne (reguła i podgląd członków), właściciele, grupy bez właściciela.
- **Dzienniki:** logowania – kto nie mógł się zalogować i dlaczego (kod błędu, zasada dostępu warunkowego); dziennik
  inspekcji – kto co zmienił.
- **Aplikacje:** rejestracje i jednostki usługi z wygasającymi sekretami i certyfikatami, uprawnienia nadane aplikacjom
  (zgody administratora).
- **Dostęp warunkowy:** podgląd zasad i „co jeśli” dla wybranego użytkownika.

#### Środowisko hybrydowe (AD + Entra ID)

- Obiekt AD ↔ użytkownik Entra ID (`onPremisesImmutableId` / `objectGUID`), stan i czas ostatniej synchronizacji, błędy
  synchronizacji (np. konflikty `proxyAddresses` lub UPN).
- Przejście jednym kliknięciem z okna właściwości AD do konta w chmurze i z powrotem; porównanie atrybutów AD i
  Entra ID tak jak porównanie obiektów między domenami.
- Ostrzeżenie przy próbie zmiany w chmurze atrybutu synchronizowanego z AD – taką zmianę trzeba zrobić w AD.

#### Exchange Online

- **Skrzynki:** typ (użytkownika, współdzielona, zasobu), rozmiar i limit, archiwum, blokada w celu zachowania (hold),
  aliasy, **przekierowania** – także poza firmę i przez reguły skrzynki, urządzenia mobilne.
- **Uprawnienia:** pełny dostęp, wyślij jako, wyślij w imieniu, uprawnienia do folderów (np. kalendarza).
- Listy dystrybucyjne i grupy Microsoft 365 jako adresaci, ukrycie w książce adresowej, śledzenie wiadomości (message
  trace) dla użytkownika.

#### Teams

- Zespoły użytkownika (właściciel, członek, gość), zespoły bez właściciela, goście w zespołach, kanały prywatne i
  współdzielone, zasady Teams przypisane użytkownikowi (spotkania, wiadomości, połączenia).

#### SharePoint i OneDrive

- Witryny: administratorzy i właściciele, udostępnianie zewnętrzne; OneDrive użytkownika: rozmiar, dodatkowi
  administratorzy, łącza udostępniania utworzone przez użytkownika (anonimowe, poza firmę) – np. przy odejściu pracownika.

#### Jak to działa technicznie

- **Microsoft Graph** wszędzie, gdzie wystarcza (Entra ID, grupy, licencje, metody uwierzytelniania, dzienniki, Teams,
  SharePoint); **moduły PowerShell** tam, gdzie Graph nie sięga: `ExchangeOnlineManagement`, `MicrosoftTeams`,
  `PnP.PowerShell` – w osadzonym PowerShell 7 w procesie Sternika AD, z tokenem z tego samego logowania (bez drugiego
  logowania). Każda operacja ma równoważne polecenie PowerShell w historii, jak dziś dla AD. Z tego samego osadzonego
  PowerShell 7 korzysta okno PowerShell ([ścieżka R](#ścieżka-r--okno-powershell--r1-część-r2-)).
- Wyłącznie **uprawnienia delegowane**: Sternik AD działa zawsze w imieniu zalogowanej osoby i nigdy z własnymi
  uprawnieniami aplikacji – nie da więcej, niż pozwalają role tej osoby.
- Domyślnie tylko odczyt; zmiany przez ten sam potok co w AD (plan → walidacja → podgląd → wykonanie → raport) z
  poleceniami PowerShell do skopiowania.
- Dane dzierżawy tylko w pamięci (jak dane katalogu), na dysk wyłącznie jawny eksport; ograniczenia API (throttling) –
  kolejkowanie, ponawianie, postęp w centrum aktywności.

#### Raporty na start

- Administratorzy bez MFA, role przypisane na stałe zamiast w PIM, role nieużywane od N dni.
- Konta i goście bez logowania od N dni, licencje na kontach wyłączonych, niewykorzystane licencje.
- Skrzynki z przekierowaniem poza firmę, skrzynki współdzielone z włączonym logowaniem.
- Zespoły i grupy bez właściciela, aplikacje z sekretami wygasającymi w ciągu N dni.

#### Etapy

- **C1** – logowanie, wykrywanie ról (z PIM), panel „Moje uprawnienia”, Entra ID tylko do odczytu: użytkownicy, grupy,
  licencje, MFA, logowania.
- **C2** – Exchange Online (skrzynki, uprawnienia, przekierowania, śledzenie wiadomości) i powiązanie AD ↔ Entra ID.
- **C3** – Teams oraz SharePoint i OneDrive.
- **C4** – zmiany przez potok dopasowane do ról: reset hasła i unieważnienie sesji, licencje, członkostwo, uprawnienia do
  skrzynek; aktywacja ról w PIM.
- **C5** – raporty oraz (opcjonalnie) alerty usługi Sternik Watchdog z dzienników Entra ID: nowe role, zgody dla
  aplikacji, logowania administratorów z nowych miejsc.

#### Do ustalenia z zespołem

- Rejestracja aplikacji: we własnej dzierżawie (zalecane) czy wielodostępna aplikacja Sternika AD, i kto udziela zgody
  administratora.
- Licencje Entra ID P1/P2 – część funkcji (PIM, użytkownicy ryzykowni, dzienniki logowania) ich wymaga.
- Czy Watchdog ma monitorować także chmurę (C5); chmury narodowe i GCC – poza zakresem na start.

**Kryteria ukończenia**
- Konto z rolą Czytelnik globalny widzi wszystkie dane i nie może niczego zmienić; konto z rolą Administrator pomocy
  technicznej resetuje hasło zwykłego użytkownika, ale nie administratora (jak w Entra ID).
- Po aktywacji roli w PIM nowe funkcje pojawiają się bez ponownego logowania.
- Dane zgodne z centrum administracyjnym Microsoft 365 dla co najmniej 10 kont testowych (licencje, MFA, skrzynki,
  zespoły, witryny).
- Żadnych tokenów ani danych dzierżawy na dysku poza jawnym eksportem.

</details>

### Ścieżka T – Współpraca zespołu ⬜

**Cel:** kilku administratorów pracuje razem z różnych komputerów – widzi te same **przypięte obiekty** i **notatki
do obiektów** („czeka na zgodę kierownika – nie odblokowywać”), bez maili i karteczek. Wymiana idzie **przez usługę
Sternik Watchdog**, która już działa w sieci (Kerberos, role, baza, dostęp tylko z podsieci administratorów) – bez
połączeń stacja–stacja i bez otwierania portów na stacjach; działa też przez VPN. Ścieżka równoległa; korzysta
z zakładki Watchdog (połączenie z usługą), wielu połączeń naraz i panelu szczegółów.

<details>
<summary><b>Szczegóły ścieżki T</b> – panel „Wspólne”, notatki do obiektów, technika, etapy</summary>

#### Panel „Wspólne” (przypięte obiekty zespołu)

- Nowy panel po lewej stronie okna głównego, obok *Widoków* w drzewie: konta, grupy, komputery, kontakty, OU, zapisane
  widoki i zapisane filtry **przypięte dla zespołu** – każde z notatką, autorem i datą; foldery zespołu (np. „Do
  wyjaśnienia”, „Nowi pracownicy”, „Odejścia w tym miesiącu”).
- *Przypnij dla zespołu…* z menu kontekstowego listy, panelu szczegółów, okna właściwości i palety poleceń; kliknięcie
  przypięcia otwiera obiekt (przejście do OU, właściwości).
- *Przekaż do…* – przypięcie z adresatem z zespołu: u adresata wyróżnione jako „dla Ciebie”, z możliwością oznaczenia
  „zrobione”; odpięcie przez autora lub administratora Watchdoga.
- Przy kilku połączeniach naraz okno pokazuje przypięcia swojej domeny (domena widoczna przy każdym przypięciu).

#### Notatki do obiektów

- Komentarz przy koncie, grupie, komputerze lub OU widoczny dla zespołu: w panelu szczegółów, w oknie właściwości
  (sekcja *Notatki zespołu*) i jako znacznik na liście obiektów; autor, data, edycja i usunięcie przez autora, historia
  zmian notatki.
- Notatka **ważna** jest pokazywana przed zmianą obiektu (np. przed odblokowaniem albo resetem hasła) – jako
  ostrzeżenie w podglądzie planu zmian, bez blokowania.
- Notatki i przypięcia innych osób pojawiają się **na żywo** (jak zdarzenia w zakładce Watchdog), bez odświeżania.

#### Jak to działa technicznie

- Nowe API usługi Sternik Watchdog (HTTPS + Kerberos, role z grup AD): czytają i dodają administratorzy i obserwatorzy
  Watchdoga, autor edytuje swoje wpisy, administratorzy moderują; `DeniedSids` wygrywa jak wszędzie.
- Obiekty rozpoznawane po `objectGUID` (z DN do wyświetlenia), więc przeniesienie lub zmiana nazwy obiektu nie gubi
  notatki ani przypięcia; usunięty obiekt – notatka oznaczona jako „obiekt usunięty”.
- Dane współpracy (przypięcia, notatki, autorzy, daty) w bazie usługi – wymaga uzupełnienia ADR-0008/0009 (dane
  zespołu, a nie kopia katalogu; retencja i uprawnienia jak dla zdarzeń). Sternik AD nadal **niczego nie zapisuje
  lokalnie** (zasada 1): bez połączenia z usługą panel „Wspólne” i notatki są niedostępne z wyjaśnieniem.
- Każda zmiana przypięć i notatek trafia do dziennika usługi (kto, co, kiedy) – bez treści w dzienniku diagnostycznym.

#### Etapy

- **T1** – API i magazyn usługi, notatki do obiektów (panel szczegółów, okno właściwości, znacznik na liście),
  przypięcia dla zespołu w panelu „Wspólne”.
- **T2** – *Przekaż do…*, foldery zespołu, notatki ważne w podglądzie planu zmian, odświeżanie na żywo.
- **Później (zgłoszone, niewybrane na teraz):** „kto nad czym pracuje” (obecność i ostrzeżenie o równoczesnej zmianie
  tego samego obiektu) oraz zadania zespołu z przypisaniem i stanem.

#### Do ustalenia z zespołem

- Retencja notatek (np. bezterminowo, dopóki obiekt istnieje, albo N dni po usunięciu obiektu).
- Czy notatki mają być widoczne dla wszystkich obserwatorów Watchdoga, czy tylko dla wybranej grupy.

**Kryteria ukończenia**
- Notatka dodana na jednej stacji pojawia się na drugiej w ciągu kilku sekund, także w drugim oknie innej domeny tylko
  wtedy, gdy dotyczy tej domeny.
- Przeniesienie i zmiana nazwy obiektu nie gubią notatki ani przypięcia.
- Sternik AD bez połączenia z usługą działa jak dziś, a panel „Wspólne” wyjaśnia, czego brakuje; żadnych danych
  współpracy na dysku stacji.

</details>

### Ścieżka K – Komputery i zasady grupy (GPO) 🟡 (K1–K7: 🟡)

**Cel:** pełna praca z komputerami w AD i z zasadami grupy bez GPMC i edytora GPO: inwentarz i raporty komputerów,
cykl życia ich kont, zdalne akcje, a dla GPO – tworzenie i łączenie z OU, edycja ustawień z **najnowszych szablonów
ADMX**, ustawienia zabezpieczeń i raport „co dostanie komputer”. Każda zmiana – w AD i w SYSVOL – przez podgląd planu
zmian, z możliwością cofnięcia. Ścieżka równoległa: K1 (komputery), K2 (GPO w drzewie), K3 (edytor ADMX z magazynem
centralnym), K4 (ustawienia zabezpieczeń), K5 (raport „co dostanie komputer”), K6 (czytelne ustawienia, wygoda edycji,
diagnostyka zasad grupy) i K7 (wyszukiwanie ustawień, kopiowanie ustawień i porządki w GPO) mają pierwszą wersję. Własne
szablony ADMX Sternika AD (progi potwierdzeń, limity eksportu) zostają w fazie 6. Zmiany GPO od razu widzi
Sternik Watchdog (treść GPO „było → jest”).

<details>
<summary><b>Szczegóły ścieżki K</b> – komputery, GPO, edytor ADMX, zabezpieczenia, raport, porządki, etapy</summary>

#### Komputery

- **Inwentarz i raporty:** system i wersja z numerem kompilacji (`operatingSystem`, `operatingSystemVersion`),
  ostatnie logowanie (także dokładne ze wszystkich DC), lokacja i podsieć, kto dołączył komputer
  (`ms-DS-CreatorSID`), właściciel (`managedBy`), opis i lokalizacja, typ (stacja / serwer / kontroler domeny);
  gotowe raporty: Windows 10 i inne systemy po końcu wsparcia, wersje Windows 11 / Server według kompilacji, komputery
  nieaktywne od N dni, serwery bez właściciela, komputery w niewłaściwych OU; eksport CSV na żądanie.
- **Cykl życia kont komputerów:** przygotowanie konta przed dołączeniem (z prawem dołączenia dla wskazanej osoby lub
  grupy), reset konta komputera, przenoszenie, wyłączanie i usuwanie – przez silnik zmian z podglądem. Nieaktywne
  komputery: **tylko raport** (lista z eksportem i przekazaniem do edycji zbiorczej), bez automatycznego wyłączania.
- **Zdalne akcje** przez WinRM (WS-Management, Kerberos) **z poświadczeniami danego okna**: kto jest zalogowany,
  `gpupdate /force`, restart z potwierdzeniem, opóźnieniem i komunikatem dla użytkownika, stan usług; do tego ping,
  pulpit zdalny (mstsc), *Zarządzanie komputerem* i *Podgląd zdarzeń* uruchamiane dla wybranego komputera. Wymaga
  włączonego WinRM na komputerach – instrukcja z GPO w dokumentacji. Hasła okna tylko w pamięci (zasada 2).

#### GPO w drzewie okna głównego

- Węzeł **„Obiekty zasad grupy”** w drzewie domeny (jak w GPMC) i karta **„Zasady grupy”** przy domenie, OU i
  lokacjach: połączone GPO, kolejność, wymuszanie, wyłączenie połączenia, blokowanie dziedziczenia, dziedziczone GPO.
- Nowe GPO, kopia, zmiana nazwy, usunięcie, podłączanie i odłączanie, wyłączanie części komputera / użytkownika,
  filtrowanie zabezpieczeń i filtry WMI, delegowanie edycji GPO, kopia zapasowa i przywracanie (pliki tylko na żądanie
  operatora), porównanie dwóch GPO.

#### Edytor szablonów administracyjnych (ADMX)

- Drzewo zasad komputera i użytkownika z szablonów ADMX/ADML **po polsku i angielsku**, wyszukiwanie, filtry „tylko
  skonfigurowane” i „tylko zmienione”, opis zasady, obsługiwane wersje Windows; *Włączone / Wyłączone /
  Nieskonfigurowane* z opcjami (listy, liczby, teksty); zapis do `Registry.pol` według reguł szablonu (jak edytor
  Microsoftu), nazw rozszerzeń i wersji GPO w AD i w `GPT.INI` jednym planem zmian z PowerShell
  (`Set-GPRegistryValue`) i cofnięciem; wpisy rejestru spoza szablonów widoczne osobno.
- **Najnowsze szablony:** edytor czyta magazyn centralny w SYSVOL (`PolicyDefinitions`; bez niego – szablony tego
  komputera). *Zaktualizuj szablony* wczytuje paczki producentów z pliku – **Windows 11 / Server 2025** (MSI),
  **Microsoft 365 Apps** (EXE), **Microsoft Edge** (CAB/ZIP), **Google Chrome** i **Mozilla Firefox** (ZIP), dowolne
  ADMX z folderem językowym (np. **OneDrive**, **Adobe Acrobat / Reader**, **Zoom**, **FSLogix**, **Citrix
  Workspace**) – a szablony **Edge, Chrome i Firefox pobiera sam** z adresów producentów (HTTPS, suma kontrolna, gdy
  producent ją publikuje). Sprawdza podpis instalatorów, pokazuje różnice (nowe, zmienione i pominięte pliki, liczba
  dodanych i usuniętych zasad, kolizje przestrzeni nazw), robi kopię magazynu do wskazanego folderu i zapisuje przez
  podgląd planu zmian.

#### Ustawienia zabezpieczeń

- Grupy lokalne (Administratorzy, Użytkownicy pulpitu zdalnego …) przez grupy z ograniczeniami i preferencje GPO,
  prawa użytkownika, zasady inspekcji (zaawansowane), usługi systemowe i zapora Windows – edycja `GptTmpl.inf`,
  `Groups.xml`, `audit.csv` i ustawień zapory; wspólne parsery z zakładką *Uprawnienia* (U4c) i z Watchdogiem.

#### Raport „co dostanie komputer”

- Dla wybranego komputera lub OU: które GPO się zastosują, w jakiej kolejności, które ustawienie wygrywa i dlaczego
  (łącza, wymuszanie, blokowanie dziedziczenia, filtrowanie zabezpieczeń, pętla zwrotna); filtry WMI i warunki
  preferencji pokazane jako „zależy od komputera” – modelowanie bez łączenia się z komputerem.

#### Czytelność, wygoda edycji i diagnostyka

- Ustawienia GPO wszędzie w języku GPMC zamiast kluczy z plików; edycja z klawiatury i „Edytuj to ustawienie” prosto
  z widoku ustawień, modelu i diagnostyki; podsumowanie zmian przed zapisem.
- *Diagnostyka zasad grupy*: błędy logiczne (połączenia, zakres, filtrowanie, wersje, SYSVOL, konflikty między GPO) i
  słabe ustawienia zabezpieczeń we wszystkich GPO domeny, z naprawą przez podgląd planu zmian.

#### Wyszukiwanie, kopiowanie ustawień i porządki

- *Wyszukiwarka ustawień GPO*: które GPO domeny ustawiają dane ustawienie, wartość albo konto („minimalna długość
  hasła”, „K:”, `KONTOSO\Serwisanci`), z porównaniem wartości między GPO.
- Kopiowanie wybranych ustawień do innego GPO, usuwanie duplikatu i scalanie dwóch GPO – przez podgląd planu zmian.
- *Porządki w GPO*: puste, niepołączone i wyłączone GPO, GPO z jednym ustawieniem, powtórzone ustawienia, kandydaci do
  scalenia – każda propozycja z działaniem przez plan zmian.

#### Etapy

- 🟡 **K1** – komputery: inwentarz i raporty, cykl życia kont, zdalne akcje przez WinRM. Pierwsza wersja gotowa:
  *Przegląd komputerów* (8 raportów, katalog wersji Windows z datami końca wsparcia, dokładne ostatnie logowanie, lokacja
  z podsieci, CSV), karta *Stan* we właściwościach, przygotowanie konta z prawem dołączenia, *Resetuj konto*, okno
  *Zdalne akcje* (CIM przez WinRM, tylko Kerberos) i narzędzia (ping, mstsc, *Zarządzanie komputerem*, *Podgląd
  zdarzeń*); opis: [KOMPUTERY.md](docs/KOMPUTERY.md). Czeka na pilotaż na Windows Server 2025 i Windows 11.
- 🟡 **K2** – GPO w drzewie: węzeł GPO, karta „Zasady grupy”, tworzenie, łączenie, kolejność, filtrowanie, kopie
  zapasowe. Pierwsza wersja gotowa: węzły *Obiekty zasad grupy*, *Filtry WMI* i *Lokacje*, karty GPO (zakres, szczegóły,
  ustawienia do odczytu, delegowanie, stan AD/SYSVOL) i *Zasady grupy* domeny, OU i lokacji; nowe GPO, kopia, zmiana
  nazwy, usunięcie, łączenie, kolejność, wymuszanie, wyłączanie połączeń, blokowanie dziedziczenia, stan GPO,
  filtrowanie zabezpieczeń (MS16-072), filtry WMI, delegowanie, kopie zapasowe w formacie GPMC (przywracanie, import
  ustawień), porównanie dwóch GPO; każda zmiana AD i SYSVOL przez podgląd planu zmian z różnicami plików, PowerShell i
  cofnięciem. Sprawdzone na fałszywym katalogu i laboratorium Samba; okna WPF i zgodność z GPMC – CI na Windows i
  pilotaż. Opis: [ZASADY-GRUPY.md](docs/ZASADY-GRUPY.md).
- 🟡 **K1 + K2 razem:** oba etapy działają w jednej wersji programu – prawo dołączenia komputera, filtrowanie
  zabezpieczeń i delegowanie GPO zmieniają uprawnienia tą samą akcją planu zmian (z audytem tylko tego, co naprawdę
  zmieniło listę ACL, i cofnięciem). Testy jednostkowe i laboratorium Samba przechodzą na połączonej wersji; okna WPF
  obu etapów sprawdza CI na Windows, resztę – pilotaż. Próba filtru WMI na komputerze (K2 + zdalne akcje K1) – później.
- 🟡 **K3** – edytor ADMX i aktualizacja magazynu centralnego (Windows, Edge, Microsoft 365 Apps, Chrome, Firefox i
  inne). Pierwsza wersja gotowa: karta *Szablony administracyjne* GPO (drzewo kategorii, wyszukiwanie, edycja
  ustawień z opcjami, stan *Niejednoznaczne*, zapis `Registry.pol` z wykrywaniem konfliktu) i okno *Aktualizacja
  szablonów ADMX* (paczki z pliku lub folderu, szablony tego komputera, pobieranie Edge, Chrome i Firefox, zaufanie,
  języki, porównanie, kopia magazynu, zapis transakcją z cofnięciem). Sprawdzone na fałszywym katalogu i syntetycznych
  szablonach; okna WPF – CI na Windows; paczki producentów i zgodność `Registry.pol` z edytorem Microsoftu – pilotaż.
  Opis: [ZASADY-GRUPY.md, rozdziały 7 i 8](docs/ZASADY-GRUPY.md#7-szablony-administracyjne-admx).
- 🟡 **K4** – ustawienia zabezpieczeń. Pierwsza wersja gotowa: karta *Ustawienia zabezpieczeń* GPO z grupami
  lokalnymi (grupy z ograniczeniami i grupy lokalne preferencji obok siebie, z opisem pierwszeństwa), prawami
  użytkownika, zasadami kont i opcjami zabezpieczeń, inspekcją (kategorie podstawowe i podkategorie zaawansowane) i
  usługami; zapis zmienia tylko edytowane wiersze `GptTmpl.inf`, `audit.csv` i `Groups.xml` (reszta pliku, celowanie
  na poziomie elementu i nieznane wpisy zostają), z nazwami rozszerzeń jak GPMC i wykrywaniem konfliktu. Sprawdzone na
  fałszywym katalogu; okno WPF – CI na Windows; zgodność z GPMC i działanie na kliencie – pilotaż. Zapora,
  uprawnienia plików i rejestru oraz pozostałe preferencje – później. Opis:
  [ZASADY-GRUPY.md, rozdział 10](docs/ZASADY-GRUPY.md#10-ustawienia-zabezpieczeń-grupy-lokalne-prawa-zasady-kont-inspekcja-usługi).
- 🟡 **K5** – raport „co dostanie komputer”. Pierwsza wersja gotowa: karta modelu dla komputera, użytkownika albo
  nowych kont w kontenerze (*Co dostanie komputer…*, *Co dostanie użytkownik…*, *Modeluj zasady…*, strona *Stan*
  komputera) z lokacją, założeniem o filtrach WMI i pętlą zwrotną; lista GPO z wynikiem (blokowanie, wymuszanie,
  filtrowanie zabezpieczeń z oceną wpisów ACL w kolejności jak w Windows, MS16-072, części wyłączone, puste GPO),
  ustawienia z wygrywającym GPO i panelem *Dlaczego*, grupy tokenu, eksport do CSV. Sprawdzone na fałszywym katalogu i
  laboratorium Samba (zgodność z `samba-tool gpo list`); okno WPF – CI na Windows; porównanie z GPMC i `gpresult` –
  pilotaż. Opis: [ZASADY-GRUPY.md, rozdział 9](docs/ZASADY-GRUPY.md#9-co-dostanie-komputer-modelowanie-zasad-grupy).
- 🟡 **K6** – czytelność, wygoda edycji i diagnostyka GPO. Pierwsza wersja gotowa: ustawienia wszędzie w języku GPMC
  (zakładka *Ustawienia* pogrupowana jak raport GPMC, z wyszukiwaniem, *Edytuj to ustawienie* i *Raport HTML…*; model K5,
  porównanie GPO, podgląd planu zmian, zakładka Watchdog) – nazwy, wartości z jednostkami i objaśnieniami, konta zamiast
  SID-ów, zasady ADMX zamiast wartości rejestru; wygoda edycji (Ctrl+S, Ctrl+F, *Edytuj to ustawienie* otwiera edytor
  na ustawieniu, *Zmiany ustawień* przed zapisem, wyszukiwanie i filtry w edytorach i na liście GPO, nagłówki bez
  ucinania); karta **Diagnostyka zasad grupy** (szybkie i pełne sprawdzenie wszystkich GPO domeny, 51 reguł w obszarach
  połączenia, zakres, filtrowanie, wersje, folder SYSVOL, ustawienia, konflikty między GPO i bezpieczeństwo – m.in.
  `cpassword`, MS16-072, wrażliwe prawa dla szerokich grup, NTLM/LM, podpisywanie SMB i LDAP na DC – z *Napraw…* przez
  podgląd planu zmian i eksportem); zakładka *Stan* GPO na tym samym silniku. Sprawdzone na fałszywym katalogu; okna
  – CI na Windows; zgodność nazw z raportem GPMC – pilotaż. Opis:
  [ZASADY-GRUPY.md, rozdział 11](docs/ZASADY-GRUPY.md#11-czytelne-ustawienia-wygoda-edycji-i-diagnostyka-k6).
- 🟡 **K7** – wyszukiwanie, kopiowanie ustawień i porządki w GPO. Karta **Wyszukiwarka ustawień GPO** (paleta
  `gpo.searchSettings`, *Wyszukaj ustawienia…* na liście GPO, *Znajdź we wszystkich GPO* na zakładce *Ustawienia*):
  jeden odczyt wszystkich GPO domeny w pamięci okna, szukanie po nazwie, wartości, kluczu technicznym i koncie (nazwa
  albo SID) bez względu na polskie znaki, filtry konfiguracji i obszaru, *Tylko różne wartości*, wyniki pogrupowane
  według ustawienia z oceną *wartości zgodne / różne / nieporównywalne*, eksport CSV i HTML. **Kopiuj do innego GPO…**
  (najwyżej 10 GPO źródłowych, tryby *Zastąp*, *Pomiń*, *Połącz listy*) – jeden plan zmian docelowego GPO z sekcją
  *Zmiany ustawień* i cofnięciem. Karta **Porządki w GPO** (paleta `gpo.cleanup`, *Porządki…*): puste, niepołączone,
  wyłączone GPO, wszystkie połączenia wyłączone, GPO z jednym ustawieniem, zduplikowane ustawienia (tylko gdy drugi GPO
  działa wszędzie tam, gdzie pierwszy), różne wartości, kandydaci do scalenia; działania *Usuń GPO…* (z kontrolą zmian
  od analizy i kopią zapasową), *Odłącz wszędzie…*, *Wyłącz GPO*, *Usuń duplikat z tego GPO*, *Scal z…* (kopiuje
  ustawienia, zastępuje połączenia, wyłącza scalany GPO). Opis:
  [ZASADY-GRUPY.md, rozdział 12](docs/ZASADY-GRUPY.md#12-wyszukiwanie-kopiowanie-ustawień-i-porządki-w-gpo-k7).
  - ⚠ Znane ograniczenia K7:
    - Nie sprawdzono na prawdziwej domenie Windows: testy na fałszywym katalogu z polskimi danymi; okna WPF i zrzuty 34
      i 35 – tylko CI na Windows; zgodność z *Znajdź* GPMC, `gpresult /h` i GPMC po kopiowaniu i scaleniu – pilotaż.
    - Nie są kopiowane ani scalane: wartości ukryte (hasła GPP `cpassword` – MS14-025, community SNMP), skrypty,
      uprawnienia plików i rejestru, opcje inspekcji, komentarze, elementy kolekcji z kierowaniem lub wyłączonych,
      ustawienia przechowywane w katalogu; GPO z takimi ustawieniami nie da się scalić.
    - Brak kopiowania do nowego GPO i między domenami; scalenie nie przesuwa połączenia docelowego GPO na pozycję
      scalanego; połączeń z innych domen lasu nie widać.

#### Pomysły na dalszy rozwój zasad grupy (K8–K11, do wyboru)

Propozycje na kolejne etapy – kolejność i zakres do ustalenia z zespołem.

- ⬜ **K8 – historia i bezpieczne wdrażanie.**
  - **Historia wersji GPO** z migawek treści, które Sternik Watchdog już przechowuje: oś czasu zmian i porównanie z
    dowolną wcześniejszą wersją. *Przywróć to ustawienie* działa przez plan zmian.
  - **Wdrażanie etapowe**: GPO najpierw dla grupy pilotażowej (filtrowanie zabezpieczeń) albo OU testowej, potem dla
    wszystkich. Kreator prowadzi przez kolejne kroki.
  - **Zatwierdzanie zmian GPO przez drugą osobę** (zasada „cztery oczy” z fazy 7).
- ⬜ **K9 – zasady grupy na prawdziwym komputerze.**
  - **Wynik zasad grupy odczytany z komputera** (RSoP przez CIM, jak `gpresult`), zestawiony z modelem K5 i ze
    zdarzeniami *GroupPolicy/Operational* (ścieżka E4). Odpowiada na pytanie, dlaczego ustawienie nie działa.
  - **Zdalne `gpupdate` dla OU albo listy komputerów** z raportem wyników.
  - **Próba filtru WMI na wybranym komputerze**: zapytanie WQL przez zdalne akcje K1.
- ⬜ **K10 – kolejne edytory.**
  - **Zapora Windows**: reguły i profile.
  - **Pozostałe preferencje**: mapowania dysków, drukarki, skróty, rejestr, pliki i foldery, zadania zaplanowane,
    użytkownicy lokalni, zmienne środowiskowe – z edytorem kierowania na poziomie elementu.
  - **Uprawnienia plików i rejestru.**
  - **Ustawienia dzienników zdarzeń**: rozmiar i przechowywanie, powiązane ze ścieżką E.
  - **Skrypty** uruchamiania i logowania, z kopiowaniem plików do SYSVOL.
  - **Komentarze do ustawień szablonów oraz filtry platformy i słów kluczowych.**
- ⬜ **K11 – wzorce i zgodność.**
  - **Porównanie GPO z wzorcem bezpieczeństwa** z kopii zapasowej, którą wskaże operator (np. Microsoft Security
    Baseline albo CIS). Raport zgodności pokazuje każde ustawienie, a *Zastosuj różnice* działa przez plan zmian.
  - **GPO wzorcowe (Starter GPO) i tabele migracji** przy kopiowaniu GPO między domenami (z okna innego połączenia).
  - **Diagnostyka zasad grupy uruchamiana codziennie przez usługę Sternik Watchdog**, z powiadomieniem o nowych uwagach
    krytycznych i wysokich.

**Kryteria ukończenia**
- GPO utworzone i zmienione w programie Sternik AD działa na komputerze testowym (`gpresult /h`) tak samo jak zmienione
  w edytorze GPO Microsoftu; `Registry.pol` i wersje GPO zgodne z GPMC.
- Aktualizacja magazynu centralnego pokazuje różnice przed zapisem i zostawia kopię poprzedniej wersji.
- Zdalne akcje działają na Windows 11 i Server 2025 z kontem okna (także innym niż konto Windows), bez zapisywania
  haseł; inwentarz zgodny z `Get-ADComputer`.

</details>

### Ścieżka E – Dzienniki zdarzeń: czytnik i analiza 🟡 (E1, E2 i część E3: 🟡)

**Cel:** czytać dzienniki zdarzeń kontrolerów domeny, serwerów i stacji oraz pliki `.evtx` **prosto ze Sternika AD** i
dostawać gotowe odpowiedzi zamiast tysięcy wierszy: *kto blokuje to konto i skąd*, *kto przestanie działać po
wyłączeniu NTLMv1, RC4 albo niepodpisanego LDAP*, *dlaczego GPO nie zadziałało na tym komputerze*, *co się dzieje z
replikacją i SYSVOL*. Wyniki są połączone z katalogiem: SID-y jako obiekty AD z przejściem do właściwości, znaczniki
kont uprzywilejowanych (U4), akcje na komputerze źródłowym (K1), poprawki ustawień inspekcji przez edytory GPO (K4, K3).
To **osobna funkcja, niezależna od usługi Sternik Watchdog**: Watchdog to usługa, która stale zbiera wybrane zdarzenia
zabezpieczeń kontrolerów domeny, przechowuje historię i wysyła alerty. Ścieżka E to doraźne dochodzenie w programie:
dowolny kanał, dowolny komputer, historia sięgająca tak daleko, jak sam dziennik, bez instalowania czegokolwiek i bez
zapisywania czegokolwiek na dysku (zasada 1). Gdy Watchdog jest podłączony, czytnik podsuwa jego dłuższą historię.

<details>
<summary><b>Szczegóły ścieżki E</b> – czytnik, analizy, technika, etapy</summary>

#### Czytnik (karta „Dzienniki zdarzeń”)

- **Źródła:** komputery wybrane z AD – wszystkie DC domeny (wyróżnione emulator PDC i DC, na którym zablokowano konto),
  komputery z listy, OU albo raportu K1, jeden komputer z jego strony *Stan* (*Dziennik zdarzeń tego komputera* obok
  dzisiejszego uruchamiania Podglądu zdarzeń) – oraz pliki `.evtx` wskazane przez operatora (kilka naraz; opisy
  zdarzeń z folderu `LocaleMetaData`, gdy plik zapisano z informacjami wyświetlania).
- **Kanały:** każdy dostępny na komputerze – *Zabezpieczenia*, *System*, *Aplikacja*, *Directory Service*, *DFS
  Replication*, *DNS Server*, *GroupPolicy/Operational*, *NTLM/Operational*, kanały usług pulpitu zdalnego,
  *PowerShell*, *Windows Defender*, *Sysmon* (jeśli jest).
- **Kreator zapytania:** przedział czasu (domyślnie ostatnie 24 godziny, granice w UTC), identyfikatory, poziomy,
  dostawcy, inspekcja sukcesów i niepowodzeń, pola (konto, SID, adres IP, stacja). Kreator buduje bezpieczne zapytanie
  XPath (wartości escapowane, jak filtry LDAP – zasada 3); tryb ekspercki przyjmuje własny XPath ze sprawdzeniem
  składni. Filtr wykonuje się na komputerze docelowym, więc przez sieć idą tylko pasujące zdarzenia.
- **Wspólna oś czasu** z wielu komputerów (kolumna *Komputer*), od najnowszych, wczytywana strumieniowo z postępem i
  anulowaniem osobno dla każdego komputera; limit wierszy trzymanych w pamięci, a liczniki i zestawienia liczone w
  locie; *Odśwież – tylko nowe* i opcjonalny podgląd na żywo.
- **Szczegóły zdarzenia:** pola po nazwach z objaśnieniami po polsku – kody stanu logowania (`0xC000006A` – złe
  hasło, `0xC0000234` – konto zablokowane …), kody Kerberos (`0x18`, `0x25` …), typy logowania (2, 3, 10 …), typy
  szyfrowania (RC4, AES), tokeny `%%NNNN`; SID-y i nazwy kont jako obiekty AD z przejściem do właściwości, adres IP
  i nazwa stacji jako komputer z AD; pełny opis zdarzenia tylko dla zaznaczonego wiersza (z zapasowym widokiem pól,
  gdy komputer nie ma opisów w danym języku).
- **Zasięg i dostęp dla każdego komputera:** najstarsze zdarzenie, rozmiar i maksymalny rozmiar dziennika, tryb
  (nadpisywanie, archiwizacja, zatrzymanie), ostrzeżenie *dziennik DC01 sięga tylko 6 godzin wstecz*, a przy odmowie
  dostępu – przyczyna (grupa *Czytelnicy dziennika zdarzeń*, reguła zapory *Zdalne zarządzanie dziennikiem zdarzeń*,
  uprawnienia kanału).
- **Zapisane zapytania** (nazwy, kanały, identyfikatory, XPath, listy komputerów – bez wartości z dzienników) i
  eksport do CSV lub HTML wyłącznie do pliku wskazanego przez operatora, z uwagą, że plik zawiera dane osobowe.

#### Analizy wbudowane

Każda analiza mówi, na jakie pytanie odpowiada, które komputery i kanały czyta i jakich ustawień inspekcji
potrzebuje. Wymagania sprawdza **przed** wyszukiwaniem (efektywne zasady inspekcji DC z modelu K5): zamiast
„nie znaleziono zdarzeń” pokazuje *DC01 nie rejestruje niepowodzeń uwierzytelniania Kerberos* z przyciskiem
poprawki w edytorze ustawień zabezpieczeń GPO (K4) albo szablonów (K3), przez podgląd planu zmian. Wyniki mają układ
diagnostyki zasad grupy (K6): ważność, obszar, szczegóły, zalecenie, *Napraw…* tam, gdzie program ma poprawkę.

1. **Blokada konta – kto i skąd** (zastępuje LockoutStatus i EventCombMT, rozszerza fazę 5): na każdym DC licznik
   złych haseł, czas ostatniego złego hasła i blokady, DC, na którym blokada powstała; zdarzenie blokady 4740 z
   komputerem wywołującym, nieudane próby 4771, 4776 i 4625 z kodami, oś czasu złych haseł. Potem przejście do
   komputera źródłowego przez zdalne akcje K1: usługi, zadania zaplanowane, sesje i zamapowane dyski działające na
   tym koncie. Podpowiedzi, gdy źródłem jest pośrednik (Exchange, ADFS, NPS, Brama usług pulpitu zdalnego).
2. **Nieudane logowania, zgadywanie i rozpylanie haseł:** wiele prób na jedno konto, wiele kont z jednego źródła
   poniżej progu blokady, sprawdzanie istnienia kont (`0xC0000064`, Kerberos `0x6`), udane logowanie po serii
   niepowodzeń; zastrzeżenia dla NAT i VPN.
3. **Kerberos:** kody błędów z objaśnieniem, użycie RC4 i DES (typy szyfrowania w 4768 i 4769 oraz zdarzenia KDC
   dodane w aktualizacjach Microsoftu wycofujących RC4) – lista *kto przestanie działać po wyłączeniu RC4*; konta bez
   wstępnego uwierzytelniania (z odnośnikiem do flag ryzyka U4) i wzorce typowe dla kerberoastingu.
4. **NTLM i NTLMv1:** wersja NTLM w logowaniach 4624, 4776 na DC, zdarzenia *NTLM/Operational* (inspekcja ograniczeń
   NTLM i rozszerzona inspekcja NTLM nowszych Windows) – *kto przestanie działać po zablokowaniu NTLMv1 albo NTLM*;
   brakujące opcje inspekcji NTLM ustawia K4.
5. **Podpisywanie LDAP i powiązanie kanału:** zdarzenia *Directory Service* 2886–2889, 3039–3041, 3074 i 3075 – klienci
   z niepodpisanymi i prostymi powiązaniami. Szczegółowe zdarzenie 2889 wymaga podniesienia poziomu diagnostyki na DC:
   włączenie na określony czas przez K1 z przypomnieniem o przywróceniu.
6. **Gdzie i kiedy logował się użytkownik, kto logował się na komputerze:** logowania 4624 z objaśnionym typem,
   wylogowania, logowania z jawnymi poświadczeniami i administracyjne, sesje pulpitu zdalnego (4778, 4779 i kanały
   usług pulpitu zdalnego), ślady Kerberos na DC prowadzące do stacji. Historia jednego konta i logowania na jednym
   komputerze są zbudowane (etap E2); przeszukiwania wielu komputerów naraz nie ma.
7. **Zmiany kont i grup w dziennikach DC:** zakładanie, włączanie, wyłączanie i usuwanie kont, resety haseł, zmiany
   członkostwa grup globalnych, lokalnych domeny i uniwersalnych, zmiany nazw, zmiany katalogu 5136–5141 i podejrzenie
   DCSync (4662 z prawami replikacji spoza DC) – z oznaczeniem kont i grup uprzywilejowanych (U4, Tier 0). Tyle, ile
   dziennik jeszcze pamięta; dłuższa historia – w Watchdogu. Przejmuje z fazy 6 *wsparcie korelacji z audytem DC*.
8. **Zasady grupy na komputerze – model a rzeczywistość:** *GroupPolicy/Operational* (zastosowane i odfiltrowane GPO
   z przyczyną, wynik i czas każdego rozszerzenia, użyty DC, przepustowość) i błędy z dziennika *System* (1058, 1085,
   1125, 1129 …) zestawione z modelem *co dostanie komputer* (K5); błąd SceCli 1202 z nieistniejącym kontem prowadzi
   do edytora ustawień zabezpieczeń (K4).
9. **Zdrowie kontrolerów domeny:** replikacja (1311, 1925, 2042, 2092, 2095 – wycofanie USN, obiekty zalegające),
   replikacja SYSVOL przez DFSR (4012, 2213, 5002), Netlogon (5719, 5722, 5805, 5807 – klienci spoza podsieci lokacji,
   z odnośnikiem do lokacji i podsieci K1, 5827–5831), serwer DNS (4013, 4015), usługa czasu (emulator PDC bez
   zewnętrznego źródła czasu, rozjazd zegarów).
10. **Integralność inspekcji i ślady trwałości:** wyczyszczone dzienniki (1102, 104), zmiana zasad inspekcji (4719, z
    autorem zmiany GPO z Watchdoga albo 5136), nowe usługi (7045, 4697), zadania zaplanowane (4698–4702), PowerShell
    (4103, 4104 – treść skryptu ukryta do kliknięcia, bo może zawierać hasła), tworzenie procesów z wierszem poleceń
    (4688), Microsoft Defender (wykrycia, wyłączona ochrona w czasie rzeczywistym, wykluczenia), Sysmon, jeśli jest.

#### Jak to działa technicznie

- **Odczyt:** `EventLogSession` (protokół MS-EVEN6 przez RPC) z Kerberosem i poświadczeniami okna (tylko w pamięci,
  zasada 2), po pełnej nazwie DNS, bez przechodzenia na NTLM. Komputer docelowy potrzebuje grupy reguł zapory
  *Zdalne zarządzanie dziennikiem zdarzeń* i członkostwa operatora w grupie *Czytelnicy dziennika zdarzeń* – kanał
  *Zabezpieczenia* jest dla niej domyślnie czytelny, więc nie są potrzebne uprawnienia administratora domeny.
  Członkostwo w grupie lokalnej ustawia K4 (grupy z ograniczeniami albo preferencje). Pliki `.evtx` czyta to samo API.
- **Analizy nie parsują treści komunikatów:** pola zdarzeń są czytane po nazwach z XML, a kody (`%%NNNN`, stany
  logowania, kody i typy szyfrowania Kerberos, typy logowania) – z własnych tabel; analizy znoszą różne wersje
  zdarzeń. Opis zdarzenia w języku systemu jest tylko do wyświetlenia.
- **Wydajność:** każde zapytanie ma przedział czasu, czyta od najnowszych i kończy się, gdy dojdzie do jego początku;
  pobiera tylko potrzebne pola; najwyżej 4 komputery naraz (jak odczyt ze wszystkich DC w przeglądzie kont);
  zestawienia liczone w locie, limit pamięci; anulowanie przerywa odczyt na komputerze docelowym (zasada 6).
- **Kod:** parsery zdarzeń, budowanie XPath i dekodery przeszły w E1 z `AdMng.Watchdog.Core` do `AdMng.Core` (jak
  parsery GPO w K2.0) i obsługują oba programy; czytnik Windows w nowym projekcie używanym tylko przez aplikację (jak
  `AdMng.Remote`); dokument jest per okno połączenia, a wyszukiwania w AD idą przez DC okna (zasada 4).
- **Dane osobowe i zasada 1:** zdarzenia są tylko w pamięci, dopóki są widoczne – bez pamięci podręcznej i indeksu na
  dysku, dziennik diagnostyczny bez treści zdarzeń, zapisane zapytania bez wartości, eksport tylko na żądanie.

#### Etapy

- 🟡 **E1** – czytnik: źródła (DC, komputery, pliki `.evtx`), kanały, kreator zapytań i XPath, wspólna oś czasu,
  szczegóły z objaśnionymi polami i obiektami AD, zasięg i diagnoza dostępu, zapisane zapytania, eksport; przeniesienie
  parserów do `AdMng.Core`. Pierwsza wersja gotowa (odczyt przez RPC; WinRM – później).
- 🟡 **E2** – konta: źródło blokady z przejściem do komputera (K1), nieudane logowania i rozpylanie haseł oraz historia
  logowań i zmiany kont i grup z dzienników DC – pierwsze wersje gotowe. Opis:
  [DZIENNIKI-ZDARZEN.md](docs/DZIENNIKI-ZDARZEN.md) (historia: [rozdział 6](docs/DZIENNIKI-ZDARZEN.md#6-historia-konta-i-grup),
  projekt: [e2-dc-history.md](docs/dev/e2-dc-history.md)). Sprawdzone na fałszywych dziennikach; i w testach interfejsu na Windows. Odczyt z prawdziwych DC i
  porównanie z LockoutStatus i EventCombMT – pilotaż. Także *Logowania na tym komputerze…*: kto się logował na
  komputerze, z jego dzienników *Zabezpieczenia* i pulpitu zdalnego – pierwsza wersja
  ([rozdział 7](docs/DZIENNIKI-ZDARZEN.md#7-logowania-na-komputerze), projekt:
  [e2-computer-logons.md](docs/dev/e2-computer-logons.md)); sprawdzone tylko na fałszywych dziennikach, żaden komputer z
  Windows nie został odczytany.
- 🟡 **E3** – gotowość na utwardzenie: Kerberos i RC4, NTLM i NTLMv1, podpisywanie LDAP i powiązanie kanału – *kto
  przestanie działać* – ze sprawdzeniem wymagań inspekcji i poprawkami przez K4 i K3. Gotowy jest pierwszy etap: dzienniki
  wszystkich DC (4768/4769, 4624/4776, 2886–2889) i konta w AD, poprawki tylko jako tekst, eksport CSV
  ([DZIENNIKI-ZDARZEN.md, rozdział 8](docs/DZIENNIKI-ZDARZEN.md#8-gotowość-na-utwardzenie), projekt:
  [e3-hardening-readiness.md](docs/dev/e3-hardening-readiness.md)); sprawdzone na fałszywych dziennikach, jeszcze nie w
  domenie. Powiązania kanału, NTLM/Operational, zdarzeń KDC, dzienników serwerów członkowskich i stosowania poprawek
  jeszcze nie ma.
- **E4** – zdrowie DC, zasady grupy *model a rzeczywistość*, integralność inspekcji i ślady trwałości.
- **Później (do decyzji):** reguły Sigma (licencja DRL 1.1 pozwala dołączyć wybrane reguły z zachowaniem autora w
  każdym wyniku), własny parser uszkodzonych plików `.evtx`.

#### Do ustalenia z zespołem

- Sposób odczytu: RPC (MS-EVEN6; dodatkowa reguła zapory na komputerach) czy także WinRM, którego już wymagają zdalne
  akcje K1 (zestawienia liczone na komputerze docelowym, mniej danych przez sieć) – albo oba z automatycznym wyborem.
- Domyślny przedział czasu i limit zdarzeń w pamięci.
- Czy wyszukiwanie zdarzeń konkretnej osoby ma wymagać podania powodu (RODO, monitorowanie pracowników – art. 22³
  Kodeksu pracy; do uzgodnienia z IOD) i czy prowadzić ślad takich wyszukiwań bez wartości (wymaga uzupełnienia ADR-0003).
- Czy grupa *Czytelnicy dziennika zdarzeń* na DC ma być osobną grupą domenową traktowaną jak Tier 0 (dzienniki DC
  ujawniają działania administratorów), obserwowaną w Watchdogu.

**Kryteria ukończenia**
- Źródło blokady konta znalezione w niecałą minutę na wszystkich DC domeny testowej, zgodne z LockoutStatus i
  EventCombMT.
- Odczyt dziennika *Zabezpieczenia* zapracowanego DC z 24 godzin nie blokuje okna, można go przerwać w każdej chwili, a
  pamięć nie przekracza limitu.
- Każda analiza przed wyszukiwaniem mówi, czego jej brakuje, i proponuje poprawkę ustawień inspekcji przez plan zmian.
- Żadnych danych z dzienników na dysku stacji; eksport tylko na żądanie. Działa bez Watchdoga.

</details>

### Ścieżka P – Urząd certyfikacji (AD CS) i certyfikaty 🟡 (P1: 🟡)

**Cel:** infrastruktura kluczy publicznych lasu w jednym miejscu, zamiast konsol *Urząd certyfikacji* (`certsrv.msc`),
*Szablony certyfikatów* (`certtmpl.msc`), *PKI przedsiębiorstwa* (`pkiview.msc`), *Edytor ADSI* (`adsiedit.msc`) i
`certutil`. Program pokazuje wszystkie urzędy lasu, szablony z odczytanymi flagami i z tym, **kto naprawdę może się
zarejestrować**, oraz magazyn NTAuth, listy CRL i terminy ważności. Ocenia bezpieczeństwo według katalogu **ESC1–ESC17**
(numeracja Certipy; Locksmith i Microsoft Defender for Identity obejmują część klas) i każdą poprawkę w AD proponuje
jako **plan zmian z podglądem i cofnięciem**. Obsługuje też certyfikaty na kontach i DC (*Opublikowane certyfikaty*,
*Mapowania nazw* z oceną pod kątem silnego mapowania (KB5014754), certyfikaty KDC i LDAPS). **Wystawia certyfikaty** z
szablonów urzędu – zamiast `certreq` i kreatora *Rejestracja certyfikatów* (*Żądaj nowego certyfikatu…*) w przystawce
*Certyfikaty* – dla użytkowników, komputerów, serwerów i DC, z wniosków z dowolnego systemu i w imieniu innych osób,
także dla Sternika AD (podpisywanie kodu) i usługi Watchdog (certyfikat HTTPS z wniosku hosta). Pracuje też z samym
urzędem: wystawione, oczekujące i odwołane certyfikaty, zatwierdzanie i odwoływanie przez DCOM z kontem okna. Osobne,
duże okno **Certyfikaty** zbiera to wszystko w jednym miejscu i wystawia **certyfikaty do podpisu dokumentów dla wielu
osób naraz** – w imieniu każdej z nich, z kluczem tylko w pamięci, w plikach `.pfx` chronionych hasłem każdej osoby –
zamiast skryptów, którymi zespół IT robi to dziś (pliki `.sig` – w późniejszym wydaniu). Ścieżka równoległa; przejmuje
karty *Mapowania nazw* i *Opublikowane certyfikaty* z fazy 6 i znosi część ograniczenia U4b dotyczącą kontenerów PKI w
partycji konfiguracji (lokacje nadal pomijane). Korzysta z silnika uprawnień U4, zapisu uprawnień akcją `ModifySecurity`
(K1/K2), zdalnych akcji (K1) i czytnika dzienników (E). Pierwszą wersję ma etap P1 – przegląd tylko do odczytu z LDAP –
oraz etap P2a + P4a (okno Certyfikaty, certyfikaty do podpisu i praca z urzędem; wydany w 1.1.0, jeszcze nie uruchamiany
na urzędzie przedsiębiorstwa), a etapy P2b i P3 mają pierwsze części (P2b: jeden certyfikat z pliku żądania albo dla
serwera). Pozostałe są zaplanowane.

<details>
<summary><b>Szczegóły ścieżki P</b> – stan realizacji, przegląd PKI, szablony, ESC, certyfikaty kont i DC, okno
Certyfikaty i certyfikaty do podpisu, wystawianie, urząd, etapy</summary>

#### Stan realizacji

- 🟡 **P1 – przegląd AD CS tylko do odczytu (LDAP)**: zaimplementowane, czeka na pilotaż na Windows Server AD z AD CS.
  Węzeł *Usługi kluczy publicznych* w drzewie (*Widok → Usługi kluczy publicznych w drzewie*), menu *Narzędzia → Usługi
  certyfikatów (AD CS)* i polecenia palety `pki.overview`, `pki.templates`, `pki.security`, `pki.readiness`. Cztery
  dokumenty korzystają z jednego odczytu PKI okna (tylko w pamięci, F5 czyta od nowa):
  - **Usługi kluczy publicznych** – urzędy przedsiębiorstwa (certyfikat, ścieżka z certyfikatów w AD, szablony do
    wystawienia, CES, *Otwórz komputer* i *Zdalne akcje…* hosta urzędu), zaufane urzędy i NTAuth z dopasowaniem do
    urzędów, listy CRL, agenci odzyskiwania kluczy, identyfikatory OID z połączonymi grupami; karta *Zdrowie* w stylu
    `pkiview.msc` (progi w ustawieniach, adresy HTTP sprawdzane tylko po *Sprawdź adresy HTTP*) i karta *Certyfikaty
    LDAPS* (samo uzgadnianie TLS z portem 636 i 3269 każdego DC – nazwa, EKU, ważność, łańcuch do urzędu z AD, NTAuth –
    oraz wskaźnik certyfikatu KDC);
  - **Szablony certyfikatów** – kolumny jak w `certtmpl.msc`, flagi jako zdania, okresy, urzędy wystawiające, *kto może
    się zarejestrować* i *kto może zmienić szablon* (ocena jak AccessCheck z odmowami, klasy Tier 0 / szeroka grupa /
    inne, liczby kont z jednego przebiegu), porównanie dwóch szablonów, eksport CSV i HTML;
  - **Przegląd bezpieczeństwa AD CS** – ESC1–5, 9, 13, 14, 15 i 17 (11 kodów ustaleń z odpowiednikami w Certipy i
    Locksmith), poziomy, filtry, warunek, ścieżka ataku, konta i grupy z liczbami, zastrzeżenia (m.in. założenie prawa
    *Rejestruj* na urzędzie do czasu P4b), eksport CSV i HTML; *Napraw…* dla uwag o szablonach (P3, niżej);
  - **Gotowość na silne mapowanie i NTAuth** – słabe `altSecurityIdentities`, szablony uwierzytelniania bez rozszerzenia
    SID, urzędy spoza NTAuth, certyfikaty LDAPS i KDC kontrolerów domeny, eksport CSV;
  - karty *Opublikowane certyfikaty*, *Mapowania nazw* (siła według KB5014754) i *Poświadczenia kluczy* (tylko
    metadane) na użytkownikach, komputerach i kontaktach; materiał klucza (`userPKCS12`, poświadczenia mobilne …) jest
    zamaskowany w Edytorze atrybutów i w kolumnach list; zakładka *Uprawnienia* (U4b) czyta też kontenery PKI;
  - bez połączenia z urzędem; poza sesją LDAP tylko sonda TLS kontrolerów domeny i – na przycisk – sprawdzenie adresów
    HTTP. Sprawdzone testami na fałszywym katalogu z polskimi danymi (celowo podatny szablon dla każdej reguły ESC i
    bezpieczny odpowiednik), sondą TLS na serwerze TLS w procesie i na laboratorium Samba (bez AD CS: puste kontenery
    PKI i LDAPS kontrolera); okna WPF i zrzuty 36–39 – tylko CI na Windows; zgodność z `pkiview.msc`, `certtmpl.msc`,
    Certipy i Locksmith – pilotaż. Opis: [docs/CERTYFIKATY.md](docs/CERTYFIKATY.md), projekt:
    [docs/dev/p-certificate-services.md](docs/dev/p-certificate-services.md).
- 🟡 **P2a + P4a – okno Certyfikaty, certyfikaty do podpisu dla wielu osób (pliki .pfx; .sig później) i praca z
  urzędem**: wydane w 1.1.0, jeszcze nie uruchamiane na urzędzie przedsiębiorstwa. Osobne okno *Certyfikaty* z
  dokumentami P1, certyfikatami w katalogu, w folderze i w bazie urzędu, wystawianie certyfikatów do podpisu w imieniu
  wielu osób naraz z plikami `.pfx` zamiast skryptów oraz baza urzędu z akcjami (zakres: [okno
  Certyfikaty](#okno-certyfikaty-i-certyfikaty-do-podpisu-dla-wielu-osób-p2a--p4a)). Sprawdzone testami na fałszywym
  katalogu i fałszywym urzędzie, zgodnością plików `.pfx` z OpenSSL, klientem urzędu na samodzielnym urzędzie w CI na
  Windows i testami interfejsu na Windows. Instrukcja: [docs/CERTYFIKATY.md](docs/CERTYFIKATY.md), projekt:
  [docs/dev/p-certificate-services.md](docs/dev/p-certificate-services.md).
- 🟡 **P3, pierwsza część – naprawa uwag o szablonach certyfikatów**: *Napraw…* w przeglądzie bezpieczeństwa zapisuje
  flagi albo uprawnienia jednego szablonu przez plan zmian (konta, które mogą się rejestrować przed i po, wpisana nazwa
  szablonu, cofnięcie); zaimplementowana, sprawdzona testami na fałszywym katalogu, czeka na pilotaż na Windows Server
  AD z AD CS. Instrukcja: [CERTYFIKATY.md](docs/CERTYFIKATY.md), projekt:
  [docs/dev/p3-pki-remediation.md](docs/dev/p3-pki-remediation.md).
- 🟡 **P2b, pierwsza część – jeden certyfikat z pliku żądania albo dla serwera**: *Wystaw certyfikat…* w oknie
  *Certyfikaty*; zaimplementowana, sprawdzona testami na fałszywym katalogu i urzędzie (a w CI na Windows także na
  samodzielnym urzędzie i testami interfejsu), jeszcze nie uruchamiana na urzędzie przedsiębiorstwa. Instrukcja:
  [CERTYFIKATY.md](docs/CERTYFIKATY.md#25-jeden-certyfikat-z-pliku-żądania-albo-dla-serwera), projekt:
  [docs/dev/p2b-certificate-issuance.md](docs/dev/p2b-certificate-issuance.md).
- ⬜ **Reszta P2b, reszta P3, P4b, P5** – pozostałe wystawianie certyfikatów, pozostałe naprawy i edycje przez plan zmian, konfiguracja urzędu i widok
  anomalii, powiązania z innymi ścieżkami (zakres poniżej).

#### Przegląd PKI i zdrowie

- Węzeł **„Usługi kluczy publicznych”** w drzewie (jak węzeł GPO), czytany na żywo z
  `CN=Public Key Services,CN=Services,CN=Configuration,…`:
  - **urzędy przedsiębiorstwa** (`pKIEnrollmentService`): host, certyfikat urzędu z łańcuchem i ważnością, *szablony
    certyfikatów do wystawienia* (`certificateTemplates`), adresy usługi rejestracji w sieci Web (CES,
    `msPKI-Enrollment-Servers`);
  - **zaufane urzędy główne i pośrednie** (`CN=Certification Authorities`, `CN=AIA`) i **magazyn NTAuth**
    (`CN=NTAuthCertificates`) z odciskiem, podmiotem, ważnością i dopasowaniem do urzędów przedsiębiorstwa; ostrzeżenie,
    gdy urząd wystawiający certyfikaty logowania nie jest w NTAuth (logowanie kartą i certyfikatem tego wymaga; od
    KB5057784, CVE-2025-26647, także przy mapowaniu przez SKI w `altSecurityIdentities`);
  - **listy CRL** opublikowane w AD (`CN=CDP`, podstawowa i różnicowa): numer, `thisUpdate` / `nextUpdate`, liczba
    odwołanych certyfikatów;
  - **agenci odzyskiwania kluczy** (`CN=KRA`) i **identyfikatory OID** (`CN=OID`): zasady wystawiania powiązane z grupą
    (`msDS-OIDToGroupLink`).
- **Zdrowie w stylu `pkiview.msc`** dla wszystkich urzędów naraz: certyfikat urzędu, lokalizacje AIA i CDP, lista
  różnicowa – stan OK / wygasa / wygasła / niedostępna, próg „wygasa” do ustawienia. Adresy HTTP z certyfikatów (AIA,
  CDP, OCSP) program sprawdza tylko wtedy, gdy operator to wybierze; odpowiedzi trzyma w pamięci.
- Z każdego miejsca przejście do hosta urzędu w zdalnych akcjach (K1) i do jego obiektu komputera.

#### Szablony i uprawnienia do rejestracji

- Lista szablonów z kolumnami: nazwa wyświetlana i nazwa dla urzędu (`cn`), wersja schematu (1–4), wersja szablonu,
  przeznaczenie (EKU i zasady aplikacji), okres ważności i odnowienia, minimalna długość klucza i dostawca, źródło
  podmiotu (*Dostarcz w żądaniu* albo z AD), zatwierdzenie przez menedżera certyfikatów, liczba wymaganych podpisów,
  publikowanie w AD, zastępowane szablony, zasady wystawiania. Dodatkowo: urzędy, które wystawiają dany szablon, i
  szablony niewystawiane przez żaden urząd.
- Flagi `msPKI-Certificate-Name-Flag`, `msPKI-Enrollment-Flag`, `msPKI-Private-Key-Flag` i `flags` pokazane jako
  czytelne zdania po polsku i angielsku, z nazwą techniczną bitu w podpowiedzi; okresy z `pKIExpirationPeriod` /
  `pKIOverlapPeriod` w dniach, tygodniach i latach.
- **Kto może się zarejestrować:** uprawnienia *Rejestruj* i *Autorejestracja* z listy ACL szablonu (także *Pełna
  kontrola* i *Wszystkie prawa rozszerzone*) rozwinięte przez członkostwo w grupach silnikiem U4 – z liczbą kont i
  przejściem do nich. Osobno: kto może **zmienić** szablon (zapis atrybutów, ACL, właściciel).
- Porównanie dwóch szablonów (np. kopii z oryginałem) i eksport listy na żądanie.

#### Bezpieczeństwo ESC z naprawą przez plan zmian

- **Przegląd bezpieczeństwa AD CS** w stylu sprawdzenia gotowości (etap S) i diagnostyki zasad grupy (K6): każde
  ustalenie ma poziom, numer ESC zgodny z Certipy oraz odpowiednik w Locksmith i ocenie Microsoft Defender for Identity,
  gdy istnieje, opis warunku i ścieżki ataku, obiekt, którego dotyczy, konta i grupy z nadmiernymi prawami oraz przycisk
  *Napraw…*.
- **Tylko z LDAP** (od P1): ESC1 (podmiot dostarczany w żądaniu + EKU uwierzytelniania + rejestracja dla szerokich grup
  + brak zatwierdzenia i podpisów), ESC2 (dowolne przeznaczenie albo brak EKU), ESC3 (agent rejestracji i szablony,
  które pozwalają rejestrować w imieniu innych), ESC4 (prawa zapisu i właściciel szablonu), ESC5 (ACL kontenerów PKI,
  NTAuth, OID, usługi rejestracji i obiektu komputera urzędu), ESC9 (`CT_FLAG_NO_SECURITY_EXTENSION`), ESC13 (zasada
  wystawiania powiązana z grupą uprzywilejowaną), ESC14 (słabe `altSecurityIdentities` i prawo ich zapisu), ESC15
  (szablon w wersji 1 z podmiotem z żądania – CVE-2024-49019; w P1 oznaczone jako zależne od poprawki urzędu z listopada
  2024, potwierdzane w P4b z poprawek hosta urzędu), ESC17 (podmiot z żądania przy EKU uwierzytelniania serwera). Do
  czasu odczytu zabezpieczeń urzędu (P4b) wynik zakłada domyślne prawo rejestracji w urzędzie dla *Użytkowników
  uwierzytelnionych* i mówi o tym.
- **Wymagają urzędu albo DC** (od P4b, wcześniej oznaczone „do sprawdzenia na urzędzie”): ESC6 (`EditFlags` z
  `EDITF_ATTRIBUTESUBJECTALTNAME2`), ESC7 (*Zarządzanie urzędem certyfikacji* i *Wystawianie certyfikatów i zarządzanie
  nimi* dla kont spoza Tier 0), ESC11 (`InterfaceFlags` bez `IF_ENFORCEENCRYPTICERTREQUEST`), ESC16 (rozszerzenie SID w
  `DisableExtensionList`), ESC8 (rejestracja przez HTTP bez HTTPS i rozszerzonej ochrony uwierzytelniania – sprawdzenie
  adresów tylko za zgodą operatora), ESC10 (słabe mapowanie na DC: `StrongCertificateBindingEnforcement` tylko na DC bez
  aktualizacji z września 2025, która go ignoruje, oraz bit UPN w `CertificateMappingMethods` Schannel – przez K1 albo z
  GPO, które je ustawia), ponowne sprawdzenie ESC15. ESC12 (klucz urzędu w YubiHSM z hasłem zapisanym w rejestrze
  urzędu; wymaga dostępu do powłoki urzędu) jest poza zakresem programu. Katalog jest otwarty na kolejne numery.
- **Naprawa w AD przez plan zmian** (od P3; pierwsza część – zatwierdzanie, podmiot z AD, rozszerzenie z SID, podpis
  agenta, odbieranie prawa rejestrowania i zmiany szablonu – jest zaimplementowana): wyłączenie *Dostarcz w żądaniu* albo `CT_FLAG_NO_SECURITY_EXTENSION`,
  wymaganie zatwierdzenia przez menedżera certyfikatów albo podpisu upoważnionego, zawężenie EKU, usunięcie wpisu
  *Rejestruj* dla *Użytkowników domeny* (akcja `ModifySecurity`), poprawka właściciela, zdjęcie szablonu z urzędu,
  usunięcie `msDS-OIDToGroupLink`, usunięcie obcego certyfikatu z NTAuth, zamiana słabego mapowania na silne. Każda
  naprawa ma podgląd różnic, ostrzeżenie o skutkach (kto przestanie dostawać certyfikat) i cofnięcie.
- Naprawy po stronie urzędu (ESC6, ESC7, ESC11, ESC16): w P4b program tylko je wykrywa i opisuje poprawkę; czy wykona je
  sam, czy wygeneruje skrypt `certutil` – do decyzji (zob. „Później” i „Do ustalenia z zespołem”).

#### Certyfikaty na kontach i DC

- **Opublikowane certyfikaty** (karta jak w ADUC, z fazy 6) przy użytkowniku, komputerze i kontakcie: `userCertificate`
  i `userSMIMECertificate` z kolumnami *Wystawiony dla*, *Wystawiony przez*, przeznaczenie, ważność, szablon, odcisk;
  dodanie z pliku, usunięcie, *Kopiuj do pliku…* (zapis tylko po kliknięciu); zbiorczo – usunięcie wygasłych
  certyfikatów z zaznaczonych kont przez edycję zbiorczą (faza 2).
- **Mapowania nazw** (karta jak w ADUC, która tworzy tylko formy słabe): `altSecurityIdentities` z oceną siły według
  KB5014754. Formy słabe (`X509:<I>…<S>…`, `X509:<S>…`, `X509:<RFC822>…`) są oznaczone, a nowe mapowanie program buduje
  z wybranego pliku `.cer` tylko w formach silnych (`X509:<I>…<SR>…` z odwróconym numerem seryjnym, `X509:<SKI>…`,
  `X509:<SHA1-PUKEY>…`); nazwy Kerberos osobno. Raport kont ze słabymi mapowaniami i zbiorcza zamiana na silne.
- **Poświadczenia kluczy** (`msDS-KeyCredentialLink` – Windows Hello dla firm, FIDO, *Shadow Credentials*): lista kluczy
  z identyfikatorem urządzenia, źródłem (AD / Entra ID), datą utworzenia i ostatniego użycia; usunięcie nieaktualnego
  klucza przez plan zmian; historia z Watchdoga, gdy jest podłączony.
- **Certyfikaty DC:** dla każdego DC połączenie TLS na porcie 636 (i 3269) bez logowania – certyfikat LDAPS z podmiotem
  i SAN (pełna nazwa DC i domeny), EKU, wystawcą, ważnością i łańcuchem; gotowość KDC do logowania kartą inteligentną i
  Windows Hello (EKU *Uwierzytelnianie KDC*, wystawca w NTAuth). Ustawienia mapowania na DC przez zdalne akcje K1:
  `StrongCertificateBindingEnforcement` (od aktualizacji z września 2025 ignorowane – ważne tylko na DC bez niej, więc
  K1 odczytuje też zainstalowane poprawki) i `CertificateMappingMethods` Schannel.
- **Gotowość na silne mapowanie i NTAuth:** jeden raport z kontami ze słabymi mapowaniami, szablonami uwierzytelniania
  bez rozszerzenia SID, urzędami spoza NTAuth i – przez ścieżkę E – zdarzeniami KDC 39, 40 i 41 (KB5014754) oraz 45 i 21
  (KB5057784, NTAuth) z DC. Odpowiada na pytanie, kto nie zaloguje się certyfikatem.

#### Okno Certyfikaty i certyfikaty do podpisu dla wielu osób (P2a + P4a)

Pierwszy etap po P1, wydany w 1.1.0 – przed V3 (decyzje właściciela z 14 i 15 grudnia 2026). Dziś certyfikaty
do podpisywania dokumentów wewnętrznych wystawia zespół IT skryptami PowerShell: wniosek w imieniu osoby przez agenta
rejestracji, plik `.pfx` i plik `.sig` budowany w Cygwinie przez OpenSSL. Program Sternik AD przejmuje wystawianie i
pliki `.pfx` dla wielu osób naraz, bez Cygwina i OpenSSL, nie zostawia kluczy na komputerze operatora i nie prowadzi w
folderze dzienników z danymi osób. Pliki `.sig` przyjdą w późniejszym wydaniu (niżej). Urząd i jego przygotowanie
(szablony, certyfikaty agentów, ograniczenia, role) są w rękach zespołu, który administruje AD CS (niżej).

- **Okno *Certyfikaty*** – osobne, duże okno przy oknie połączenia, zbudowane w obecnym stylu (części V1 i V2); nowy
  wygląd dostanie w V6 razem z innymi dużymi oknami:
  - cztery dokumenty P1 przechodzą do tego okna – węzeł *Usługi kluczy publicznych* w drzewie, menu *Narzędzia → Usługi
    certyfikatów (AD CS)* i polecenia palety `pki.*` otwierają je na właściwej stronie;
  - strony: *Start* (przegląd i to, co wymaga uwagi), dokumenty P1, *W katalogu*, *W folderze*, *W bazie urzędu*,
    *Wystaw dla wielu osób…* i *Kontrole* (certyfikaty wygasające w ciągu N dni, ważne
    certyfikaty na wyłączonych kontach i podobne);
  - polecenie *Wystaw certyfikaty…* na zaznaczonych użytkownikach, grupach i OU w oknie głównym otwiera kreator z tymi
    osobami.
- **Kreator *Wystaw dla wielu osób…*** – każdy przebieg to plan zmian z podglądem; hasła, folder i istniejące pliki
  program sprawdza, zanim wyśle pierwszy wniosek do urzędu:
  - **osoby:** zaznaczenie z okna głównego, członkowie grupy, konta z OU albo adresy e-mail wpisane lub wklejone –
    program szuka ich po `mail`, UPN i `proxyAddresses` w całym lesie (w katalogu globalnym DC okna), przy kilku
    trafieniach daje wybór, a przy koncie wyłączonym ostrzega;
  - **urząd i szablon:** szablony wystawiane przez urzędy przedsiębiorstwa domeny; ostatni wybór zostaje w ustawieniach.
    Kreator pokazuje wymagania szablonu i jego ustalenia ESC, objaśnia, dlaczego szablon się nie nadaje (np. nie wymaga
    podpisu agenta albo nie pozwala eksportować klucza), i osobno ostrzega przed szablonem do podpisu z podmiotem
    dostarczanym w żądaniu – to nie ESC1, ale każdy z prawem *Rejestruj* może wtedy podpisywać jako ktoś inny;
  - **certyfikat agenta:** certyfikat agenta rejestracji operatora (EKU *Agent żądania certyfikatu*) z magazynu
    *Bieżący użytkownik* albo *Komputer lokalny* lub z karty inteligentnej; program wybiera go sam po adresie e-mail
    operatora, jak skrypty, a gdy to się nie uda – pokazuje listę;
  - **dane i klucz:** podmiot i nazwy pochodzą z konta osoby w AD (wniosek w imieniu – *enroll on behalf of*, EOBO).
    Klucz tworzy program tylko w pamięci (RSA, długość z szablonu; w pierwszej wersji tylko szablony z kluczem RSA),
    zapisuje go zaszyfrowany w plikach i czyści bufory; klucz nie trafia do magazynu certyfikatów Windows operatora
    (skrypty zostawiają tam klucz każdej osoby);
  - **folder i nazwy plików** jak w skryptach: jeden folder główny, który wybiera operator (zapamiętany w ustawieniach,
    np. udział działu IT); w nim podfolder każdej osoby nazwany jej loginem (`sAMAccountName`), a w podfolderze plik
    `.pfx` nazwany pierwszą literą imienia i nazwiskiem bez polskich znaków (np. `jkowalski.pfx`; gdy się nie
    da – login);
  - **właściciel folderu:** istniejący podfolder musi należeć do tej samej osoby – program sprawdza to po certyfikacie w
    pliku `.sig` po starych skryptach, jeśli tam jest, albo po znaczniku `_owner.txt` zapisanym przez te skrypty; przy
    niezgodności (np. ten sam login w innej domenie albo login po osobie, która odeszła) pomija osobę z komunikatem. Sam
    znacznika nie zapisuje – folder z samym `.pfx` operator potwierdza ręcznie;
  - **ponowne wystawienie:** stare pliki `.pfx` dostają, jak dziś, dopisek `.bak_<rrrrMMdd_GGmmss>`; poprzedniego
    certyfikatu przebieg nie odwołuje (nie odczyta go z `.pfx` bez hasła, a plik `.sig` zostaje w użyciu) – odwołuje się
    go na stronie *W bazie urzędu* albo z *Kontroli*;
  - **hasła:** jedno na osobę, losowe jak w skryptach – bez znaków łatwych do pomylenia (i, I, l, L, 1, o, O, 0),
    symbole tylko `! @ # $ %`, z kryptograficznego generatora liczb losowych, domyślnie 12 znaków (ustawienie). Własne
    hasło operator może wpisać tylko przy jednej osobie i musi ono mieć co najmniej 12 znaków. Siatka wyników pokazuje
    hasła zakryte, z przyciskami *Pokaż* i *Kopiuj* (schowek czyszczony po minucie, jak przy zakładaniu wielu kont);
    okno pyta przed zamknięciem, póki któreś hasło nie zostało pokazane ani skopiowane. Bez e-maila, pliku z hasłami i
    wydruku;
  - **kod QR z SMS-em:** po *Pokaż* przy haśle losowym program może pokazać kod QR z gotowym SMS-em
    (`SMSTO:<numer>:<tekst z hasłem>`), który operator skanuje telefonem i wysyła; numer wpisuje za każdym razem
    (program nie czyta go z AD). Kod powstaje w pamięci; ani numer, ani kod nie są nigdzie zapisywane;
  - **plik `.pfx`:** PKCS#12 z certyfikatem, łańcuchem i kluczem, szyfrowany AES-256-CBC z PBKDF2-SHA256; 3DES tylko
    jako wyraźna opcja z ostrzeżeniem, dla starego oprogramowania (Windows Server 2016, stara Java albo macOS);
  - **żądanie oczekujące** (szablon z zatwierdzeniem przez menedżera certyfikatów): wiersz „oczekuje” z identyfikatorem
    żądania; klucz czeka w pamięci, póki połączenie (okno połączenia) jest otwarte – po zatwierdzeniu na stronie *W
    bazie urzędu* program pobiera certyfikat i zapisuje pliki, a zamknięcie okna *Certyfikaty* albo połączenia
    ostrzega i proponuje odrzucenie żądania.
- **Plik `.sig` – w późniejszym wydaniu** (decyzja właściciela z 25 grudnia 2026): to nie podpis dokumentu, tylko
  kontener klucza dla programu do podpisywania, którego używa organizacja (jego nazwa nie jest jeszcze znana). Pierwsze
  wydanie okna *Certyfikaty* wystawia same pliki `.pfx`. Zapisywanie plików `.sig` i ich tworzenie z istniejącego pliku
  `.pfx` program włączy, gdy właściciel przekaże program, który je czyta, i opisze, jak działa. Format (odtworzony ze
  skryptu) i to, że jego wyliczanie klucza jest słabe, opisuje projekt techniczny
  ([docs/dev/p-certificate-services.md](docs/dev/p-certificate-services.md), 3.2). Pliki `.sig` zostawione przez stare
  skrypty program już teraz czyta: certyfikat w nich jest jawny, więc strona *W folderze* i sprawdzenie właściciela
  folderu korzystają z niego, a niczego w nich nie zmienia.
- **Strony z certyfikatami** – wszystko czytane na żywo i trzymane tylko w pamięci:
  - *W katalogu* – certyfikaty opublikowane na kontach w AD (`userCertificate`) ze stanem ważny, wygasa, wygasł albo
    odwołany według list CRL opublikowanych w AD;
  - *W folderze* – podfoldery folderu głównego, czytane za każdym razem od nowa, jak karta przeglądu w skryptach:
    pliki `.sig` po starych skryptach – certyfikat odczytany z jawnej części pliku, sam `.pfx` – stan nieznany, kopie
    `.bak_…` pominięte;
    próg „wygasa” (30 dni) z istniejącego ustawienia *Próg ostrzeżenia o wygasaniu certyfikatów (dni)*;
  - *W bazie urzędu* – wystawione certyfikaty, żądania oczekujące, żądania nieudane i odwołane certyfikaty z filtrami po
    stronie urzędu (szablon, zgłaszający, data wygaśnięcia, data żądania), strumieniowo i z wirtualizacją. Akcje:
    zatwierdzenie i odrzucenie żądania, odwołanie z powodem, cofnięcie wstrzymania (`certificateHold`), publikacja listy
    CRL – każda jako akcja planu zmian z podglądem i audytem. Program pyta urząd o role operatora i włącza tylko akcje,
    do których operator ma prawo (zatwierdzanie, odrzucanie i odwoływanie wymagają roli *Wystawianie certyfikatów i
    zarządzanie nimi*, publikacja CRL – *Zarządzanie urzędem certyfikacji*).
- **Historia z bazy urzędu**, na żywo: kto wystawił certyfikat (agent), dla kogo, kiedy i do kiedy jest ważny – także
  certyfikaty wystawione wcześniej skryptami; kreator pokazuje ją przy każdej osobie przed wystawieniem. Skrypty
  prowadziły w folderze dziennik `_logs\eobo_audit.log` i spis `cert_inventory.json` z danymi osób – program ich nie
  prowadzi (zasada 1). Każde wystawienie trafia do audytu sesji, bez klucza i hasła; raport z przebiegu (bez haseł)
  powstaje tylko wtedy, gdy operator go zapisze.
- **Nigdy na dysku:** klucze (do chwili zapisu w pliku są tylko w pamięci), hasła, numery telefonów i kody QR, historia,
  spis plików i znacznik właściciela folderu. Na dysk trafiają tylko pliki `.pfx` (z kopiami `.bak_…`) w folderze
  wybranym przez operatora – to jego eksport – oraz ustawienia: folder główny, ostatni szablon, odcisk wybranego
  certyfikatu agenta i długość hasła.
- **Poza zakresem:** arkusz z instrukcją dla osoby (decyzja właściciela) oraz podpisywanie dokumentów i sprawdzanie
  podpisów w programie Sternik AD – osoby podpisują w swoim programie do podpisu; *Podpisz plik* i *Sprawdź podpis*
  zostają możliwością na później.
- **Jednorazowe przygotowanie urzędu** – robi je zespół, który administruje AD CS; dokumentacja etapu przeprowadzi przez
  nie krok po kroku:
  - **szablon do podpisu:** kopia (wersja schematu 2 lub nowsza) z kluczem tylko do podpisu (*Podpis cyfrowy* i
    *Niezaprzeczalność*, bez szyfrowania klucza), z podmiotem budowanym z AD, z **możliwością eksportu klucza
    prywatnego** i z wymogiem **jednego podpisu upoważnionego z zasadą aplikacji *Agent żądania certyfikatu***; prawo
    *Rejestruj* dla agentów (czy potrzebują go też osoby, potwierdzi domena testowa); szablon wystawiany przez urząd.
    Z takiego szablonu nikt nie dostanie już certyfikatu bez agenta – ani na własny wniosek, ani przez autorejestrację;
  - **szablon agenta rejestracji** (EKU *Agent żądania certyfikatu*) z prawem *Rejestruj* tylko dla operatorów;
    zalecane zatwierdzenie przez menedżera certyfikatów (certyfikat dostaje jednorazowo kilka osób) – wtedy przegląd
    bezpieczeństwa nie pokazuje stałego ustalenia ESC3;
  - **certyfikaty agenta** dla operatorów – w magazynie użytkownika albo na karcie inteligentnej;
  - **ograniczenia agentów rejestracji** na urzędzie: którzy agenci, z którym szablonem i dla których grup (nie OU) –
    domyślnie urząd nie ma żadnych ograniczeń;
  - **role i dostęp:** *Wystawianie certyfikatów i zarządzanie nimi* dla osób, które zatwierdzają, odrzucają i
    odwołują, *Zarządzanie urzędem certyfikacji* dla publikacji CRL; dostęp DCOM do hosta urzędu (port 135 i dynamiczne
    porty RPC, grupa *Certificate Service DCOM Access*).
- **Domena testowa:** osobna domena testowa Windows według przepisu z
  [WATCHDOG-LINUX.md, rozdział 1](docs/WATCHDOG-LINUX.md#1-domena-testowa--przepis), z urzędem przedsiębiorstwa z
  [punktu 1.7](docs/WATCHDOG-LINUX.md#17-urząd-certyfikacji-w-laboratorium-opcjonalnie), rozszerzona o szablon do
  podpisu z wymaganiami jak wyżej, szablon i certyfikat agenta rejestracji, ograniczenia agentów rejestracji na urzędzie
  i klient Windows 10/11; tam też sprawdzimy program do podpisu, gdy będzie znana jego nazwa. Samba nie ma AD CS.

#### Wystawianie certyfikatów

Zakres P2b: ogólny kreator i pozostałe rodzaje certyfikatów. Certyfikaty do podpisu dla wielu osób opisuje część wyżej
(P2a). Pierwsza część jest gotowa (🟡, jeszcze nie uruchamiana na urzędzie przedsiębiorstwa): strona *Wystaw
certyfikat…* wystawia jeden certyfikat z pliku żądania PKCS#10 z dowolnego systemu albo z nowym kluczem dla serwera WWW
lub komputera w pliku `.pfx`
([CERTYFIKATY.md, rozdział 25](docs/CERTYFIKATY.md#25-jeden-certyfikat-z-pliku-żądania-albo-dla-serwera)).

- **Kreator *Wystaw certyfikat…*** dostępny z węzła urzędu, szablonu, konta użytkownika albo komputera, DC i z palety
  poleceń: wybór urzędu, a potem szablonu spośród tych, które ten urząd wystawia i do których operator ma prawo
  *Rejestruj* (silnik z „Kto może się zarejestrować”; prawo *Rejestruj* operatora w samym urzędzie z ról odczytanych od
  P4a, prawa innych kont w urzędzie – od P4b); pozostałe szablony są widoczne z wyjaśnieniem, dlaczego nie są dostępne
  (brak prawa, szablon niewystawiany przez żaden urząd, rodzaj wniosku, którego program nie obsługuje).
- **Wymagania szablonu objaśnione przed wysłaniem:**
  - skąd pochodzi podmiot: *Dostarcz w żądaniu* – operator wpisuje podmiot i nazwy SAN; podmiot z AD – urząd buduje go
    z konta, które wysyła wniosek, a podmiot z wniosku pomija (certyfikat dla innej osoby wymaga wtedy agenta
    rejestracji);
  - klucz: algorytm i minimalna długość, dostawca (`msPKI-Minimal-Key-Size`, `pKIDefaultCSPs`; dostawcy CNG tylko w
    szablonach zgodnych co najmniej z Windows Server 2008), czy klucz prywatny można eksportować, silna ochrona klucza,
    atestacja TPM (wymagana albo preferowana), ten sam klucz przy odnowieniu;
  - zatwierdzenie przez menedżera certyfikatów (żądanie trafi do *Żądań oczekujących*), liczba podpisów upoważnionych i
    wymagana zasada aplikacji (zwykle *Agent żądania certyfikatu*), okres ważności i odnowienia;
  - ustalenia ESC szablonu (np. ESC1, ESC2, ESC15 dla wersji 1 z podmiotem z żądania) – kreator pokazuje je przy
    szablonie, a nie dopiero w przeglądzie bezpieczeństwa.
- **Rodzaje wniosków:**
  - **dla siebie albo dla tego komputera** – klucz powstaje w magazynie kluczy Windows (CNG: dostawca programowy, karta
    inteligentna albo TPM przez *Microsoft Platform Crypto Provider*), domyślnie nieeksportowalny; wniosek dla komputera
    (magazyn `LocalMachine`) wymaga programu uruchomionego z podniesionymi uprawnieniami. Czy urząd uwierzytelnia wtedy
    komputer, czy operatora (od tego zależy podmiot z AD), trzeba potwierdzić na Windows Server: według Microsoftu
    `certreq -machine` wysyła wniosek w kontekście użytkownika (liczą się jego prawa do szablonu, nie prawa komputera),
    a czy CertEnroll w procesie programu może uwierzytelnić komputer, jeszcze nie wiadomo;
  - **z wniosku PKCS#10 (CSR) z dowolnego systemu** (Linux, urządzenia sieciowe, inne serwery; z pliku albo schowka):
    program pokazuje, co jest we wniosku (podmiot, SAN, algorytm i długość klucza, EKU, inne rozszerzenia i atrybuty),
    sprawdza jego podpis i mówi, które pola wniosku urząd zgodnie z szablonem pominie albo zastąpi; klucz zostaje tam,
    gdzie powstał;
  - **w imieniu innej osoby** przez agenta rejestracji (wniosek z `RequesterName`, podpisany certyfikatem z EKU *Agent
    żądania certyfikatu*): certyfikaty do podpisu z plikami `.pfx` dla wielu osób już w P2a (zob. wyżej), w
    P2b także np. karty inteligentne dla użytkowników (wniosek CMC). Program czyta z urzędu (od P2a + P4a), czy
    ograniczenia agentów rejestracji (według szablonów i grup, nie OU) pozwalają temu agentowi złożyć wniosek z tym
    szablonem dla tej osoby – gdy urząd ich nie poda, podgląd mówi, że ich nie sprawdzono – i ostrzega (ESC3), gdy urząd
    nie ma żadnych ograniczeń;
  - **odnowienie** istniejącego certyfikatu tym samym albo nowym kluczem (zgodnie z flagą szablonu), także z listy
    certyfikatów w magazynie Windows bliskich wygaśnięcia (od P4a – z widoku *Wystawione certyfikaty* z filtrem
    wygasania);
  - **certyfikat z podpisem własnym** do laboratorium i testów (bez urzędu; podgląd mówi, że stacje mu nie ufają).
- **Certyfikaty dla Sternika AD i usługi Watchdog:**
  - **HTTPS usługi Sternik Watchdog na Debianie:** klucz i wniosek tworzy na hoście nowe podpolecenie `admng-watchdog`
    (obok `cert-fingerprint` i `cert-renew-self-signed`; nazwa do ustalenia), Sternik AD wysyła wniosek do urzędu
    (szablon z EKU *Uwierzytelnianie serwera*, SAN z nazwą usługi, np. `admng-wd.contoso.com`) i przekazuje hostowi
    wystawiony certyfikat z łańcuchem; **klucz nigdy nie opuszcza hosta**. Zastępuje to ręczne kroki z `certreq` i
    `certutil` z [WATCHDOG-LINUX.md, 3.8](docs/WATCHDOG-LINUX.md#38-certyfikat-tls-dla-api), także przy odnowieniu (nowa
    para obok działającej, podmiana dopiero po sprawdzeniu, że klucz pasuje do certyfikatu).
  - **Podpisywanie kodu** `AdMng.exe` i instalatora MSI ([faza 7](#faza-7--wdrożenie-i-dodatki-)): szablon (przygotowany
    w `certtmpl.msc`, od P3 kopią szablonu w programie) z EKU *Podpisywanie kodu*, klucz nieeksportowalny – najlepiej na
    tokenie, karcie inteligentnej albo w TPM z atestacją (od czerwca 2023 CA/Browser Forum wymaga dla publicznych
    certyfikatów podpisywania kodu modułu sprzętowego z certyfikatem FIPS 140 poziom 2 albo Common Criteria EAL 4+; TPM
    tylko z takim certyfikatem) – zatwierdzenie przez menedżera certyfikatów, prawo *Rejestruj* tylko dla wąskiej grupy
    i krótki okres ważności. Podpis ze znacznikiem czasu RFC 3161 (`signtool sign /fd sha256 /tr <adres> /td sha256`)
    pozostaje ważny po wygaśnięciu certyfikatu; AD CS nie ma własnego serwera znaczników czasu (TSA), więc program
    proponuje publiczny (który dostaje tylko skrót podpisu, nie plik) albo firmowy.
- **Inne typowe certyfikaty:** serwer WWW z wieloma nazwami SAN (DNS i adresy IP), użytkownicy (S/MIME, logowanie kartą
  inteligentną, szyfrowanie plików), komputery, DC (LDAPS i *Uwierzytelnianie KDC*, z kontrolą nazw jak w punkcie
  „Certyfikaty DC”). Przy certyfikatach do logowania program sprawdza silne mapowanie (KB5014754): rozszerzenie SID
  dodane przez urząd albo SAN `tag:microsoft.com,2022-09-14:sid:<SID>`; czy urząd przy szablonach *Dostarcz w żądaniu*
  dodaje rozszerzenie SID sam, czy przepisuje je z wniosku – do potwierdzenia na Windows Server.
- **Żądania oczekujące:** identyfikator żądania i stan (*oczekuje*, *wystawiono*, *odrzucono*) w centrum aktywności
  okna; po zatwierdzeniu (w `certsrv.msc`, od P4a także w programie) program pobiera certyfikat (jak
  `certreq -retrieve`) i kończy instalację albo zapis. Klucz oczekującego żądania pozostaje w magazynie *Żądania
  rejestracji certyfikatów* systemu Windows (jak przy `certreq`; w P2a klucz czeka tylko w pamięci – zob. wyżej);
  program nie zapisuje własnej listy żądań – po ponownym uruchomieniu odnajduje je w tym magazynie albo po
  identyfikatorze żądania.
- **Odbiór certyfikatu:** instalacja w magazynie Windows (*Bieżący użytkownik* albo *Komputer lokalny*) z łańcuchem albo
  zapis do pliku, który wskaże operator: `.cer` (DER albo Base64), `.p7b` z łańcuchem; `.pfx` z kluczem tylko wtedy, gdy
  klucz jest eksportowalny i operator o to poprosi (AES-256 jak w P2a, 3DES tylko jako wyraźna opcja z ostrzeżeniem) –
  hasło pliku istnieje tylko w pamięci (nigdy w audycie, dzienniku ani `ToString()`), a program ostrzega, że plik z
  kluczem prywatnym trzeba chronić jak dane uwierzytelniające.
- **Każde wystawienie to akcja planu zmian:** podgląd mówi dokładnie, do którego urzędu i o co program wyśle żądanie –
  szablon, podmiot, SAN, klucz (algorytm, długość, dostawca, eksportowalność), EKU i zasady aplikacji – oraz co urząd
  według szablonu doda albo zastąpi (podmiot z AD, rozszerzenie SID, okres ważności), czy żądanie będzie czekać na
  zatwierdzenie i gdzie zostaną zapisane certyfikat i klucz. Po potwierdzeniu wpis w audycie (bez klucza i hasła).
  **Wystawienia nie da się cofnąć** – jedyną drogą odwrotu jest odwołanie certyfikatu w urzędzie (P4a) – i podgląd mówi
  to wprost.

#### Praca z urzędem

Widoki bazy, akcje i role operatora wchodzą do etapu P2a + P4a (strona *W bazie urzędu* okna *Certyfikaty*); widok
anomalii i odczyt konfiguracji urzędu zostają w P4b.

- **Widoki bazy urzędu** (P4a) jak w `certsrv.msc`, ale dla wielu urzędów i z filtrami po stronie urzędu: *Wystawione
  certyfikaty*, *Żądania oczekujące*, *Żądania nieudane*, *Odwołane certyfikaty*. Filtry: szablon, zgłaszający, podmiot,
  okres wygasania, data żądania. Wiersze przychodzą strumieniowo i są wirtualizowane (zasada 6). Z tych widoków pochodzi
  też historia osoby w kreatorze *Wystaw dla wielu osób…*.
- **Widok anomalii** (P4b; jak PSPKIAudit): zgłaszający inny niż podmiot albo SAN, SAN z kontem uprzywilejowanym lub
  nazwą DC, certyfikaty z szablonów z ustaleniami ESC, certyfikaty wystawione dla konta usługi Watchdoga `ADMNG-WD$`
  (dziś ręczne `certutil -view` z [WATCHDOG-LINUX.md, 2.5](docs/WATCHDOG-LINUX.md#25-konto-usługi-admng-wd)).
- **Akcje** (P4a): zatwierdzenie i odrzucenie żądania oczekującego, odwołanie z powodem, cofnięcie wstrzymania
  (`certificateHold`), publikacja listy CRL (podstawowej albo różnicowej). Program pyta urząd o role operatora i włącza
  tylko akcje, do których operator ma prawo.
- **Konfiguracja urzędu do odczytu** (P4b; ograniczenia agentów rejestracji czyta już P4a – dla kreatora):
  `EditFlags`, `InterfaceFlags`, `DisableExtensionList`, filtr inspekcji
  (`AuditFilter`), ograniczenia menedżerów certyfikatów i agentów rejestracji, limit ważności, harmonogram list CRL,
  adresy CDP i AIA, role urzędu z kontami (ESC6, ESC7, ESC11, ESC16), wersja systemu i zainstalowane poprawki hosta
  urzędu (przez K1).

#### Powiązania z innymi ścieżkami

- **W – Watchdog:** obserwowanie atrybutów szablonów, których dziś brakuje (`msPKI-Private-Key-Flag`,
  `msPKI-Certificate-Policy`, wersja schematu, okres ważności), obiektów `CN=OID` z `msDS-OIDToGroupLink`, `CN=KRA`,
  `CN=CDP` / `CN=AIA` i ACL kontenera usług kluczy publicznych; alert, gdy zmiana **czyni szablon podatnym** (ocena ESC
  przy każdej zmianie szablonu), a nie tylko zmienia atrybut; przypomnienia o wygasających certyfikatach urzędów,
  listach CRL i certyfikatach LDAPS; opcjonalnie zdarzenia urzędu (4886, 4887, 4888, 4870, 4882, 4885, 4899, 4900) z
  hostów urzędów przez OpenWEC jako źródło Tier 0 – wymaga uzupełnienia ADR-0008/ADR-0009 (nowe źródło: dziennik
  Security urzędów, zakres pól, retencja, subskrypcja WEF) i WATCHDOG-LINUX.md. Certyfikat HTTPS samej usługi
  wystawia Sternik AD z wniosku hosta (P2b, zob. „Wystawianie certyfikatów”).
- **E – Dzienniki zdarzeń:** analiza *AD CS* na urzędach (żądania z SAN w atrybutach, zmiany szablonów, uprawnień i
  filtra inspekcji, usunięte wiersze bazy) ze sprawdzeniem, czy inspekcja urzędu jest włączona; analiza *logowanie
  certyfikatem* na DC (zdarzenia KDC 39/40/41 i 45/21 oraz pola certyfikatu w 4768) – kto przestanie się logować.
- **K – Komputery i GPO:** czytelny edytor *Klient usług certyfikatów – automatyczna rejestracja* (`AEPolicy`) i
  certyfikatów rozsyłanych przez *Zasady kluczy publicznych* na infrastrukturze `Registry.pol` (K3); reguły diagnostyki
  K6 (np. szablon z autorejestracją, a zasada wyłączona); wiersz w modelu K5; inspekcja *Usługi certyfikacji* przez K4.
- **U – Konta i wiadomości:** powiadomienia o wygasających certyfikatach z `userCertificate` do właścicieli kont przez
  szablony U1 (pole „certyfikat wygasa dnia …”), automatycznie w U3; hosty urzędów i konta z rolami urzędu jako Tier 0 w
  uprawnieniach kont (U4).
- **Etap S – sprawdzenie gotowości:** ostrzeżenie o wygasającym certyfikacie urzędu, liście CRL albo certyfikacie LDAPS
  DC.
- **Faza 7 – wdrożenie:** certyfikat podpisywania kodu z P2b dla `AdMng.exe` i instalatora MSI.
- **R – Okno PowerShell:** obiekty PKI, szablony z odczytanymi flagami i ustalenia ESC dostępne także przez polecenia
  odczytu w oknie PowerShell (R1 jest zbudowane; etap P2a + P4a, wydany w 1.1.0, powstał przed szkieletem strony V3; R1
  nie ma poleceń specyficznych dla PKI, `Get-AdmObject` czyta obiekty PKI jako zwykłe obiekty).

#### Jak to działa technicznie

- **Dwa źródła danych.** Wszystko, co jest w AD (szablony, urzędy, NTAuth, AIA, CDP, KRA, OID, certyfikaty i mapowania
  na kontach), program czyta przez LDAP sesji okna – z jednego DC (zasada 4); partycja konfiguracji jest replikowana w
  całym lesie, więc wystarcza zwykły odczyt. Stan samego urzędu (baza, konfiguracja, role) jest dostępny tylko na hoście
  urzędu: przez MS-CSRA (DCOM/RPC) albo rejestr przez CIM jak w K1. Te wywołania, podobnie jak zdalne akcje K1, czytnik
  E i sprawdzenie TLS na portach 636/3269 każdego DC, idą poza sesję LDAP okna; wszystkie odczyty i zapisy w AD (także
  dopasowanie zgłaszającego czy hosta urzędu do obiektu AD) idą przez DC okna. Kerberos z poświadczeniami okna,
  szyfrowanie pakietów, hasła tylko w pamięci (zasada 2); kod Windows w nowym projekcie używanym tylko przez aplikację
  (jak `AdMng.Remote`). Dekodery flag szablonów, ocena ESC z danych LDAP i budowanie silnych mapowań są w `AdMng.Core`
  (bez typów Windows), wspólne z usługą Sternik Watchdog – jak parsery GPO i deskryptorów zabezpieczeń.
- **Niczego na dysku (zasada 1):** certyfikaty, listy CRL, wiersze bazy urzędu, konfiguracja urzędu i ustalenia ESC są w
  pamięci tylko wtedy, gdy są widoczne. Plik `.cer`, `.crl` albo CSV powstaje tylko na wyraźne żądanie operatora;
  dziennik diagnostyczny bez wartości.
- **Klucze prywatne z AD i urzędu – nigdy:** program nie pokazuje, nie kopiuje i nie zapisuje `userPKCS12`, poświadczeń
  mobilnych (`msPKIAccountCredentials`, `msPKIDPAPIMasterKeys`) ani kluczy zarchiwizowanych w urzędzie (`userPKCS12`
  trafia do `SecretAttributes` obok już obecnych `msPKIAccountCredentials` i `msPKIDPAPIMasterKeys`, więc jest maskowany
  wszędzie, także w edytorze atrybutów, audycie i eksporcie); odzyskiwania kluczy przez agenta odzyskiwania kluczy (KRA)
  nie ma w zakresie. W zbudowanej pierwszej części P2b klucz serwera powstaje tylko w pamięci programu i razem z
  certyfikatem trafia wyłącznie do chronionego hasłem pliku `.pfx` wskazanego przez operatora; klucz z pliku żądania
  zostaje tam, gdzie powstał. W planowanych rodzajach reszty P2b *dla siebie albo dla tego komputera* klucz powstaje tylko
  w magazynie kluczy Windows albo na tokenie. Klucze certyfikatów do podpisu wystawianych dla innych osób (P2a) – tylko w
  pamięci programu, skąd trafiają wyłącznie do plików w folderze operatora.
- **Zmiany w AD przez plan zmian (zasada 5):** flagi i właściwości szablonów, ukierunkowane zmiany ACL akcją
  `ModifySecurity`, wystawianie szablonu na urzędzie (`certificateTemplates`), NTAuth, `msDS-OIDToGroupLink`,
  `userCertificate`, `altSecurityIdentities`, `msDS-KeyCredentialLink` – z podglądem, audytem i cofnięciem (stara
  wartość albo stary deskryptor). Kopia szablonu to dwa nowe obiekty – szablon i obiekt OID z nowym identyfikatorem pod
  korzeniem OID lasu – jak robi to `certtmpl.msc`. DN-y przez `DistinguishedName.Child`, filtry przez `LdapFilter`
  (zasada 3). Urząd widzi zmianę szablonu dopiero po replikacji i odświeżeniu swojej pamięci podręcznej (minuty) –
  podgląd o tym mówi.
- **Certyfikaty do podpisu dla wielu osób (P2a + P4a)** – bez Cygwina, OpenSSL i CertEnroll; poza sesję LDAP okna
  idzie tylko połączenie z hostem urzędu:
  - **wniosek w imieniu osoby (EOBO) buduje .NET:** klucz RSA w pamięci, wniosek PKCS#10 (`CertificateRequest`) z nazwą
    szablonu (rozszerzenie szablonu albo atrybut `CertificateTemplate:<cn>`), opakowany w CMS (`SignedCms`, typ treści
    id-data) podpisany certyfikatem agenta – z tym certyfikatem w strukturze, jawnym czasem podpisu i atrybutem
    `RequesterName` = `DOMENA\sAMAccountName` (BMPString) – i wysłany jako wniosek PKCS#7 (MS-WCCE). Nic nie trafia do
    magazynu *Żądania rejestracji certyfikatów* ani do magazynu kluczy Windows;
  - **`.pfx`** składa `Pkcs12Builder` (PBES2: AES-256-CBC, PBKDF2-HMAC-SHA256 z jawną liczbą iteracji, MAC SHA-256;
    łańcuch z certyfikatów urzędów w AD). Pliki PKCS#12 program czyta tylko przez `Pkcs12Info` albo z
    `EphemeralKeySet`, żeby żaden klucz nie trafił do profilu użytkownika Windows;
  - **`.sig`** czyta własny kod .NET (certyfikat jest w nim jawny); kod, który go zapisuje (AES-256-CBC, klucz i IV z
    hasła jak `EVP_BytesToKey` z SHA-256, bez procesu potomnego i bez hasła w wierszu polecenia), czeka wyłączony na
    późniejsze wydanie;
  - **urząd przez DCOM** na jego hoście: MS-WCCE (wysyłka wniosku, pobranie certyfikatu) i MS-CSRA (`ICertAdminD2`,
    `ICertView`: widoki bazy, akcje, role operatora), Kerberos i szyfrowanie pakietów. Jak przekazać poświadczenia
    okna, rozstrzygnie laboratorium – kandydaci: własny klient `ICertRequestD2`, własny klient MS-ICPR (`ICertPassage`,
    zwykłe RPC) albo `certcli` w wątku z tokenem `LOGON32_LOGON_NEW_CREDENTIALS`; zapasowo konto Windows, gdy jest ono
    kontem okna (strony urzędu mówią, którym kontem pracują). Wywołania COM idą przez późne wiązanie na osobnym wątku
    STA (jak `AdMng.Outlook`); anulowanie działa tylko po stronie klienta, więc wiersz mówi wtedy, że urząd mógł
    certyfikat wystawić;
  - **zasady programu** dostaną przy wdrożeniu dopiski: pliki `.pfx` w folderze operatora to jego eksport, bez
    dzienników, spisów i znaczników (zasada 1); wygenerowane klucze i hasła tylko w pamięci (zasada 2); DCOM do hosta
    urzędu (MS-WCCE, MS-CSRA) jako wymieniona droga poza sesją (zasada 4); wystawienie i akcje urzędu to akcje planu
    zmian – wystawienia nie da się cofnąć (odwrotem jest odwołanie), odwołanie z powodem *wstrzymanie certyfikatu* da
    się cofnąć (zasada 5).
- **Pozostałe wystawianie (P2b)** idzie poza sesję LDAP okna, prosto do hosta urzędu:
  - **DCOM:** MS-WCCE (interfejs `ICertRequestD2`, Kerberos z poświadczeniami okna, szyfrowanie pakietów; port 135 i
    dynamiczne porty RPC) przez klienta `certcli` i CertEnroll systemu Windows. `certcli` (`ICertRequest`) i CertEnroll
    nie przyjmują poświadczeń dla DCOM – wysyłają tożsamość procesu albo wątku. Gdy konto okna jest inne niż konto
    zalogowane w Windows, potrzebny jest własny klient `ICertRequestD2` (`CoCreateInstanceEx` z `COAUTHIDENTITY`,
    `CoSetProxyBlanket`), własny klient MS-ICPR albo wątek z tokenem `LOGON32_LOGON_NEW_CREDENTIALS` (jak
    `runas /netonly`) i maskowaniem COM – wybór po laboratorium etapu P2a + P4a; CertEnroll buduje wtedy tylko wniosek,
    a podgląd mówi, że klucz trafi do magazynu konta Windows, a podmiot z AD – z konta okna.
  - **CEP/CES:** gdy DCOM jest zablokowany, program może użyć usług *Usługa sieci Web zasad rejestracji certyfikatów* i
    *Usługa sieci Web rejestracji certyfikatów* (MS-XCEP, MS-WSTEP przez HTTPS), jeśli są wdrożone (zob. „Do ustalenia z
    zespołem”), ale nigdy *Rejestracji w sieci Web urzędu certyfikacji* (`/certsrv`, HTTP, ESC8). CertEnroll
    uwierzytelnia się do CEP/CES Kerberosem bieżącego konta (poświadczeń okna nie przyjmuje) albo nazwą i hasłem
    (`X509AuthUsername`), które Windows zapisuje w magazynie poświadczeń stacji – to łamie zasadę 2, więc poza domeną
    zostaje tylko uwierzytelnianie certyfikatem klienta (`X509AuthCertificate`).
  - **Wniosek:** urząd i szablon program czyta z AD przez DC okna i z tych danych sam składa wniosek
    (`InitializeFromPrivateKey` bez nazwy szablonu albo .NET, z rozszerzeniem szablonu dodanym przez program); nie używa
    `InitializeFromTemplateName` ani zasad rejestracji CertEnroll (`LDAP:`), które czytają szablony własnym połączeniem
    z AD, poza sesją okna (zasada 4) – do potwierdzenia. Wnioski z kluczem na tej stacji (dla siebie, dla komputera,
    odnowienie, CMC agenta rejestracji przy kartach inteligentnych, atestacja TPM) buduje i instaluje CertEnroll:
    `IX509Enrollment::CreateRequest` zapisuje atrapę certyfikatu w magazynie *Żądania rejestracji certyfikatów*, a
    `InstallResponse` łączy z nią wystawiony certyfikat. .NET (`CertificateRequest`, `LoadSigningRequest`) czyta i
    sprawdza wnioski z innych systemów, buduje podgląd i certyfikaty z podpisem własnym. Nazwa szablonu: rozszerzenie
    szablonu we wniosku albo atrybut `CertificateTemplate:<nazwa>` przy wysyłce (jak `certreq -attrib`) – tylko ten
    drugi sposób działa dla wniosków z innych systemów, bo zmiana wniosku unieważniłaby podpis.
  - **COM i przerywanie:** obiekty COM program wywołuje przez późne wiązanie na osobnym wątku (jak `AdMng.Outlook`), bez
    `COMReference`, żeby rozwiązanie dalej budowało się na Linuksie. Wywołanie DCOM można przerwać tylko po stronie
    klienta (`CoEnableCallCancellation` i `CoCancelCall` albo porzucenie oczekiwania) – urząd i tak może je dokończyć.
    Okno nie czeka więc na jego zakończenie (zasada 6), a po anulowaniu program mówi, że urząd mógł mimo to przyjąć
    wniosek.
  - **Plan zmian i dane:** wystawienie to nowy rodzaj akcji planu zmian (jak akcje urzędu niżej): podgląd,
    potwierdzenie, wpis w audycie, bez cofnięcia. Certyfikaty i klucze to treść operatora (zasada 1): klucz prywatny
    zostaje w magazynie kluczy Windows, na tokenie albo w pliku, który wskaże operator; hasło `.pfx` jest tylko w
    pamięci (zasada 2).
- **Zmiany po stronie urzędu** (zatwierdzenie, odrzucenie, odwołanie, cofnięcie wstrzymania, publikacja CRL – od P4a;
  flagi konfiguracji – jeśli zespół tak zdecyduje) to nowy rodzaj akcji planu zmian, jak zapis SYSVOL w K2: podgląd,
  potwierdzenie i wpis w audycie. **Odwołania nie da się cofnąć** – poza powodem *wstrzymanie certyfikatu* – i podgląd
  mówi to wprost; publikacji CRL też nie. Zmiana flagi urzędu zapamiętuje starą wartość do cofnięcia i wymaga restartu
  usługi certyfikatów – podgląd pokazuje to jako osobny krok.
- **Testy:** Samba nie obsługuje AD CS, więc funkcje LDAP sprawdzają obiekty PKI w `FakeDirectoryBuilder` (urzędy i
  szablony z polskimi nazwami, celowo podatne szablony dla każdego ESC z listy LDAP); operacje na urzędzie – osobna
  domena testowa Windows z urzędem ([WATCHDOG-LINUX.md,
  1.7](docs/WATCHDOG-LINUX.md#17-urząd-certyfikacji-w-laboratorium-opcjonalnie); rozszerzenia dla P2a + P4a – zob.
  „Domena testowa” wyżej), testy pomijane bez zmiennych `ADMNG_TEST_CA_*`; tam też testy wystawiania (szablony testowe z
  zatwierdzeniem przez menedżera, z agentem rejestracji i do podpisywania kodu). Odczyt wniosków PKCS#10 (.NET), wniosek
  w imieniu (EOBO), pliki `.pfx` oraz podgląd wystawienia sprawdzają testy jednostkowe, także na Linuksie; kod plików
  `.sig` (wyłączony) ma test zgodności ze skryptem bajt w bajt na Linuksie w CI z bash i openssl; budowanie wniosków
  przez CertEnroll – testy na Windows.

#### Etapy

- 🟡 **P1** – przegląd tylko do odczytu, tylko LDAP: węzeł „Usługi kluczy publicznych”, urzędy, szablony z flagami i
  rozwiniętymi uprawnieniami do rejestracji, NTAuth, AIA, CDP z listami CRL, KRA, OID; zdrowie w stylu `pkiview.msc`;
  przegląd bezpieczeństwa ESC z LDAP (ESC1–5, 9, 13–15, 17); certyfikaty LDAPS DC; odczyt kart *Opublikowane
  certyfikaty*, *Mapowania nazw* i *Poświadczenia kluczy*; raport gotowości na silne mapowanie i NTAuth. Silnik ACL U4b
  czyta kontenery PKI w partycji konfiguracji (lokacje nadal pomijane). Pierwsza wersja gotowa (zob. *Stan
  realizacji*), czeka na pilotaż na Windows Server AD z AD CS; opis: [CERTYFIKATY.md](docs/CERTYFIKATY.md).
- 🟡 **P2a + P4a – okno Certyfikaty, certyfikaty do podpisu dla wielu osób (pliki .pfx; .sig później) i praca z urzędem**
  – wydane w 1.1.0, jeszcze nie uruchamiane na urzędzie przedsiębiorstwa; przed szkieletem strony V3 ze [ścieżki
  V](#ścieżka-v--odnowa-interfejsu-wygląd-animacje-ikony--v1-v2-) (decyzja właściciela z 15 grudnia 2026; kolejność:
  [CELE.md](docs/CELE.md#cele-najbliższych-wydań-propozycja)): osobne okno *Certyfikaty* z dokumentami P1 i stronami
  *Start*, *W katalogu*, *W folderze*, *W bazie urzędu* i *Kontrole*; kreator *Wystaw dla wielu osób…* (wnioski w
  imieniu przez agenta rejestracji, klucz tylko w pamięci, pliki `.pfx` z hasłem dla każdej osoby, sprawdzenie
  właściciela folderu, kopie `.bak`, kod QR z SMS-em); baza urzędu z filtrami i akcjami (zatwierdzanie, odrzucanie,
  odwołanie, cofnięcie wstrzymania, publikacja CRL) według ról operatora; historia osoby z bazy urzędu. Każde
  wystawienie i każda akcja urzędu to akcja planu zmian z podglądem i audytem. Szczegóły: [okno
  Certyfikaty](#okno-certyfikaty-i-certyfikaty-do-podpisu-dla-wielu-osób-p2a--p4a).
- 🟡 **P2b, pierwsza część** – jeden certyfikat z pliku żądania PKCS#10 z dowolnego systemu albo z nowym kluczem dla
  serwera WWW lub komputera w pliku `.pfx` (zaimplementowana, jeszcze nie uruchamiana na urzędzie przedsiębiorstwa; zob.
  *Stan realizacji*).
- **P2b, reszta** – pozostałe wystawianie certyfikatów (po P2a + P4a): kreator *Wystaw certyfikat…* z wyborem urzędu i
  szablonu oraz objaśnieniem wymagań szablonu; certyfikaty dla siebie i dla komputera z kluczem w magazynie Windows, z
  wniosku PKCS#10 z dowolnego systemu (także certyfikat HTTPS usługi Watchdog z wniosku hosta), w imieniu innych na
  karty inteligentne, odnowienie, certyfikat podpisywania kodu dla Sternika AD, serwery WWW z SAN, DC (LDAPS, KDC),
  certyfikaty z podpisem własnym; żądania oczekujące z kluczem w magazynie Windows i pobieranie wystawionych
  certyfikatów; instalacja w magazynie albo eksport (`.cer`, `.p7b`, `.pfx` tylko z kluczem eksportowalnym). Każde
  wystawienie jako akcja planu zmian z podglądem i audytem.
- **P3** – bezpieczne zmiany w AD przez plan zmian (pierwsza część, *Napraw…* dla uwag o szablonach certyfikatów, jest
  zaimplementowana): naprawy pozostałych ustaleń z P1, edycja właściwości szablonu i
  ukierunkowane zmiany ACL (wpisy *Rejestruj*, *Autorejestracja*, prawa zapisu, właściciel) akcją `ModifySecurity` –
  pełny edytor ACL z fazy 6, kopia szablonu (np. z wersji 1 na nowszą dla ESC15), wystawianie i zdejmowanie szablonów na
  urzędach, NTAuth, `msDS-OIDToGroupLink`, edycja *Opublikowanych certyfikatów*, *Mapowań nazw* (tylko formy silne) i
  usuwanie kluczy z `msDS-KeyCredentialLink`; operacje zbiorcze (wygasłe certyfikaty, słabe mapowania).
- **P4b** – pozostała praca z urzędem: odczyt konfiguracji, ról z kontami i wersji hosta (ESC6, ESC7, ESC11, ESC16,
  ESC8 za zgodą operatora, ESC10 z DC, ponowne sprawdzenie ESC15) i widok anomalii; widoki bazy i akcje są już w
  P2a + P4a.
- **P5** – powiązania: reguły i przypomnienia Watchdoga, analizy w czytniku dzienników (E), autorejestracja i *Zasady
  kluczy publicznych* w GPO (K3, K5, K6), powiadomienia o wygasających certyfikatach (U1, U3), ostrzeżenia w sprawdzeniu
  gotowości (S).
- **Później (do decyzji):** zmiany konfiguracji urzędu z programu (flagi, role, ograniczenia agentów rejestracji),
  gotowość na kryptografię postkwantową (algorytm podpisu urzędów i szablonów, mieszane łańcuchy; wystawianie z kluczami
  ML-DSA – urzędy Windows Server 2025 od aktualizacji KB5087539, obsługa w .NET do potwierdzenia), przegląd podpisów
  SHA-1 i kluczy RSA-1024, *Podpisz plik* i *Sprawdź podpis* w programie Sternik AD (podpis CAdES ze znacznikiem czasu).

#### Do ustalenia z zespołem

- **Rozstrzygnął właściciel (14 i 15 grudnia 2026):** certyfikaty do podpisu dla wielu osób w osobnym oknie
  *Certyfikaty*, z pełną obsługą urzędu od pierwszej wersji, jako etap P2a + P4a przed V3; klucz tworzony w pamięci,
  pliki `.pfx` i `.sig` jak w skryptach (25 grudnia 2026: pliki `.sig` – w późniejszym wydaniu, gdy właściciel przekaże
  program, który je czyta), hasła losowe albo własne od 12 znaków, historia z bazy urzędu, kod QR z
  ręcznie wpisanym numerem, bez arkusza instrukcji dla osoby i na razie bez podpisywania dokumentów w programie; testy w
  osobnej domenie testowej Windows (dotąd otwarte pytanie o urząd Windows do testów).
- Odczyt konfiguracji i ról urzędu (P4b): rejestr przez WinRM/CIM (jak K1) czy MS-CSRA przez DCOM – albo oba z
  automatycznym wyborem; widoki bazy, akcje i role operatora (P4a) idą przez MS-CSRA (DCOM, dynamiczne porty RPC)
  niezależnie od tego wyboru.
- Czy zmiany konfiguracji urzędu (ESC6, ESC7, ESC11, ESC16) robić w programie, czy tylko generować sprawdzony skrypt
  `certutil` do uruchomienia przez administratora urzędu.
- Czy wyszukiwanie certyfikatów konkretnej osoby w bazie urzędu ma wymagać podania powodu (jak w ścieżce E); kto może
  przeglądać bazę, rozstrzyga urząd – program pokazuje to, do czego operator ma prawo.
- Domyślny próg „wygasa” dla certyfikatów urzędów, list CRL i certyfikatów LDAPS (P1: 180 dni dla urzędów, 30 dni dla
  pozostałych certyfikatów, lista CRL – mniej niż 20 % ważności; oba progi do zmiany w ustawieniach).
- Czy program może sam wysyłać zapytania HTTP do adresów AIA, CDP, OCSP i rejestracji w sieci Web (ESC8), czy tylko na
  żądanie operatora (P1: tylko na żądanie – *Sprawdź adresy HTTP*).
- Program, który czyta pliki `.sig` (nazwa, wersja i jak działa) – właściciel go przekaże; od tego zależy włączenie
  plików `.sig` i sprawdzenie w domenie testowej (wymagane EKU, odczyt `.pfx` z AES-256, znacznik wymuszenia zmiany
  hasła).
- Transport do urzędu (MS-WCCE i MS-CSRA przez DCOM: port 135 i dynamiczne porty RPC do urzędu, członkostwo w grupie
  *Certificate Service DCOM Access* na hoście urzędu – polska nazwa grupy do potwierdzenia): dla konta okna innego niż
  konto Windows – własny klient `ICertRequestD2`, własny klient MS-ICPR czy wątek z tokenem
  `LOGON32_LOGON_NEW_CREDENTIALS`; wybór po laboratorium etapu P2a + P4a. Dla P2b także: czy obok DCOM obsługiwać
  CEP/CES przez HTTPS – dla stacji spoza domeny i sieci, w których DCOM jest zablokowany, o ile usługi są wdrożone (poza
  domeną tylko z uwierzytelnianiem certyfikatem klienta, zob. „Jak to działa technicznie”).
- Serwer znaczników czasu (TSA) – później: dla podpisywania kodu (P2b) i ewentualnego *Podpisz plik*.
- Czy eksport `.pfx` w kreatorze *Wystaw certyfikat…* (P2b; tylko klucz eksportowalny, na wyraźne żądanie operatora)
  jest dostępny dla każdego operatora, czy dopiero po włączeniu w ustawieniach; czy klucz certyfikatu podpisywania kodu
  ma być wyłącznie na tokenie albo w TPM (z atestacją) i na którym komputerze podpisujemy wydania.
- Czy kreator *Wystaw certyfikat…* (P2b) ma w ogóle dopuszczać szablony z podmiotem z żądania i EKU uwierzytelniania
  (ESC1), choćby z ostrzeżeniem. W P2a agentami są operatorzy z certyfikatem agenta, a ograniczenia agentów na urzędzie
  ustawia zespół, który administruje AD CS.
- Jak wniosek i certyfikat usługi Watchdog przechodzą między hostem a Sternikiem AD: plikiem (`scp`, jak dziś) czy przez
  API Watchdoga (HTTPS z Kerberosem) – i kto może zlecić wymianę certyfikatu usługi.

**Kryteria ukończenia**
- W domenie testowej z co najmniej dwoma urzędami stan zdrowia zgadza się z `pkiview.msc`, a właściwości i uprawnienia
  każdego szablonu – z `certtmpl.msc`.
- Na celowo podatnych szablonach przegląd znajduje wszystko, co znajdują `certipy find -vulnerable` i Locksmith dla ESC
  z listy LDAP; każda różnica jest wyjaśniona w dokumentacji.
- Każda naprawa w AD wykonana i cofnięta przez plan zmian przywraca identyczne atrybuty i deskryptor zabezpieczeń.
- Widoki bazy zgadzają się z `certsrv.msc` i `certutil -view`; baza ze 100 000 wierszy nie blokuje okna, a odczyt można
  przerwać w każdej chwili. Podgląd odwołania mówi, że nie da się go cofnąć; nowa lista CRL jest widoczna w CDP.
- Silne mapowanie zbudowane z pliku `.cer` ma dokładnie format z KB5014754 (`X509:<I>…<SR>…`, `X509:<SKI>…`,
  `X509:<SHA1-PUKEY>…`), a logowanie tym certyfikatem działa przy pełnym wymuszaniu na DC; mapowanie z karty ADUC
  program rozpoznaje jako słabe.
- Certyfikat HTTPS usługi Watchdog wystawiony z wniosku hosta przechodzi „Sprawdzenie” z [WATCHDOG-LINUX.md,
  3.8](docs/WATCHDOG-LINUX.md#38-certyfikat-tls-dla-api) (łańcuch, SAN, EKU, zgodność klucza z certyfikatem), a klucz
  nie opuścił hosta; certyfikat podpisywania kodu podpisuje `AdMng.exe` (`signtool verify /pa` kończy się powodzeniem,
  podpis ma znacznik czasu), a jego klucza nie da się wyeksportować; certyfikat serwera WWW z kilkoma nazwami SAN ma
  dokładnie te nazwy.
- Żądanie certyfikatu z szablonu wymagającego zatwierdzenia przez menedżera certyfikatów trafia do *Żądań oczekujących*,
  a po zatwierdzeniu program pobiera certyfikat i kończy instalację – także po ponownym uruchomieniu.
- W domenie testowej jeden przebieg kreatora *Wystaw dla wielu osób…* wystawia certyfikaty do podpisu z szablonu z
  wymogiem podpisu agenta osobom z zaznaczenia, z grupy i z listy adresów: każdy plik `.pfx` otwiera się pokazanym
  hasłem (z AES-256 w Windows 10/11, z 3DES także w Windows Server 2016), w magazynach Windows operatora nie zostaje
  żaden nowy klucz ani żądanie, ponowne wystawienie zostawia kopie `.bak_…` (poprzedni certyfikat operator odwołuje w
  programie), a folderu innej osoby program nie rusza.
- Pliki `.sig` (w późniejszym wydaniu): zgodne ze skryptem bajt w bajt – test na Linuksie w CI (bash i openssl): `.sig`
  programu odszyfrowuje się poleceniem `openssl enc -d -aes-256-cbc -md sha256` do tego samego klucza, `.sig` zbudowany
  skryptem z tego samego `.pfx` program czyta, a N w nagłówku się zgadza; w domenie testowej `.sig` otwiera się w
  programie do podpisu, gdy będzie znana jego nazwa.
- Zatwierdzenie, odrzucenie, odwołanie, cofnięcie wstrzymania i publikacja CRL z programu dają w urzędzie ten sam wynik
  co w `certsrv.msc`, a akcje, do których operator nie ma roli, są wyłączone.
- Podgląd wystawienia mówi dokładnie, o co program poprosi (urząd, szablon, podmiot, SAN, klucz, EKU); wystawiony
  certyfikat zgadza się z nim, a każda różnica wynika z szablonu i podgląd ją zapowiedział. Hasła plików `.pfx`
  nie trafiają do audytu, dziennika ani na dysk; numery telefonów i kody QR – też nie.
- Żadnych certyfikatów, list CRL ani wierszy bazy urzędu na dysku stacji poza jawnym eksportem (pliki `.pfx`
  w folderze operatora są takim eksportem – bez dziennika, spisu i znacznika właściciela) i magazynami Windows
  (*Żądania rejestracji certyfikatów* dla oczekujących żądań z kluczem na tej stacji, jak przy `certreq`, oraz magazynem
  certyfikatów, gdy operator wybierze instalację); klucze prywatne z AD i urzędu nigdy nie są odczytywane.

</details>

### Ścieżka N – DNS i DHCP 🟡

**Cel:** DNS i DHCP domeny w jednym miejscu, zamiast konsol *DNS* (`dnsmgmt.msc`) i *DHCP* (`dhcpmgmt.msc`), części
funkcji IPAM (domyślnie opartego na wycofywanej bazie WID, od Windows Server 2012 R2 także na SQL Server), *Edytora
ADSI* (`adsiedit.msc`) dla partycji DNS i poleceń `dnscmd` / `Get-DnsServer*` / `Get-DhcpServer*`. Program czyta na
żywo z AD strefy, rekordy (ze znacznikami czasu), rekordy usunięte przez serwer i warunkowe usługi przesyłania dalej
oraz pokazuje, **kto może tworzyć i zmieniać rekordy**. Pozwala przejść od komputera do jego rekordów, dzierżawy i
rezerwacji, a z samych serwerów DNS i DHCP czyta ustawienia, zakresy, dzierżawy, opcje i stan pracy awaryjnej. Ocenia
bezpieczeństwo i zdrowie (DnsAdmins, DnsUpdateProxy, niezabezpieczone aktualizacje dynamiczne, rekordy lokalizatora
DC, DHCP na DC, poświadczenia DNS serwerów DHCP, ochrona nazw, zakresy bliskie wyczerpania) i każdą poprawkę w AD
proponuje jako **plan zmian z podglądem i cofnięciem**. Ścieżka równoległa; znosi część ograniczenia U4b dotyczącą
stref DNS (N1). Korzysta z silnika uprawnień U4, zapisu uprawnień akcją `ModifySecurity` (K1/K2), zdalnych akcji
przez WinRM/CIM z poświadczeniami okna (K1), lokacji i podsieci (K1), czytnika dzienników (E) i Watchdoga (W).

<details>
<summary><b>Szczegóły ścieżki N</b> – strefy i rekordy, serwer DNS, DHCP, bezpieczeństwo, zmiany, etapy</summary>

#### Strefy i rekordy DNS z AD (LDAP)

- Węzeł **„DNS”** w drzewie (jak węzeł GPO), czytany na żywo przez LDAP: strefy domeny
  (`CN=MicrosoftDNS,DC=DomainDnsZones,…`), strefy lasu (`CN=MicrosoftDNS,DC=ForestDnsZones,…`, m.in. `_msdcs`),
  starsze strefy zgodne z Windows 2000 (`CN=MicrosoftDNS,CN=System,…`) i strefy w niestandardowych partycjach
  aplikacji; strefy podstawowe i skrótowe zintegrowane z AD, strefy wyszukiwania do przodu i strefy wyszukiwania
  wstecznego (dalej: strefy odwrotne), wskazówki dotyczące serwerów głównych (`RootDNSServers`) i **warunkowe usługi
  przesyłania dalej** zapisane w AD (z adresami serwerów).
- **Rekordy** zdekodowane z `dnsRecord` (format MS-DNSP): A, AAAA, CNAME, PTR, MX, SRV, NS, SOA, TXT i pozostałe typy
  z MS-DNSP (m.in. DNAME, DHCID, TLSA, rekordy DNSSEC); typ, którego program nie zna, pokazuje jako bajty. Kolumny:
  nazwa, typ, dane, TTL, **znacznik czasu** (data ostatniego odświeżenia albo *statyczny*), właściciel węzła (przy
  bezpiecznej aktualizacji dynamicznej – konto, które zarejestrowało rekord). Wiersze przychodzą strumieniowo, a lista
  jest wirtualizowana (zasada 6).
- **Rekordy nieaktualne** (dynamiczne, których znacznik czasu jest starszy niż suma interwałów *bez odświeżania* i
  *odświeżania* strefy) z datą, od której oczyszczanie może je usunąć – tylko w strefach z włączonym starzeniem i po
  dacie „można oczyszczać od” strefy; osobno, do przeglądu i ponownego utworzenia, **rekordy usunięte przez serwer
  DNS** (węzeł z `dNSTombstoned` i jednym rekordem typu 0 z czasem usunięcia; danych rekordu w AD już nie ma).
- **Właściwości strefy** z `dnsProperty`: typ, aktualizacje dynamiczne (*brak*, *niezabezpieczone i zabezpieczone*,
  *tylko zabezpieczone*), starzenie z interwałami, serwery oczyszczające, serwery docelowe warunkowych usług
  przesyłania dalej; do tego partycja, ACL i właściciel strefy.
- **Wyszukiwanie we wszystkich strefach** po nazwie, adresie IP i typie rekordu. Nazwę filtruje LDAP; adres i typ
  rekordu są w danych binarnych `dnsRecord`, więc program dekoduje rekordy strumieniowo, z możliwością przerwania.
- **Od komputera do rekordów i z powrotem:** przy komputerze rekordy A/AAAA dla `dNSHostName` i PTR dla ich adresów,
  z zaznaczonymi niezgodnościami (brak PTR, PTR do innej nazwy, kilka adresów, węzeł należący do innego konta); z
  rekordu przejście do obiektu komputera.
- **Lokalizator DC:** dla każdego DC rekordy, które powinien mieć: w strefie domeny SRV `_ldap`, `_kerberos`,
  `_kpasswd` i A/AAAA nazwy domeny; w `_msdcs.<domena>` SRV `_ldap` i `_kerberos` pod `dc` oraz `_ldap._tcp.pdc`
  tylko u emulatora PDC; w `_msdcs.<las>` CNAME `<GUID DSA>` i SRV `_ldap._tcp.<GUID domeny>.domains`, a u GC także
  SRV `_ldap._tcp.gc` i A `gc`; u GC również SRV `_gc._tcp` w strefie domeny głównej lasu. SRV `_ldap`, `_kerberos` i
  `_gc` mają też wersje dla lokacji. Lista jest wyliczona z obiektów DC, lokacji i ról GC, a następnie porównana z
  rekordami w strefach z uwzględnieniem automatycznego pokrycia lokacji (rekordy DC dla lokacji bez DC) i rekordów
  wyłączonych ustawieniem `DnsAvoidRegisterRecords` w GPO (model K5): OK / brak / nadmiarowy (np. rekord DC, którego
  już nie ma) – jak zdrowie w stylu `pkiview.msc` w ścieżce P.
- **Strefy odwrotne a podsieci K1:** podsieci lokacji bez strefy odwrotnej i strefy odwrotne bez żadnej podsieci.

#### Serwer DNS (poza LDAP)

- **Serwery DNS** z rekordów NS stref i z listy DC, a także serwery wskazane przez operatora. Ustawienia każdego z nich:
  usługi przesyłania dalej i wskazówki dotyczące serwerów głównych, rekursja, oczyszczanie (interwał, ostatni
  przebieg), domyślne starzenie nowych stref, **lista zablokowanych zapytań globalnych**, pula gniazd, zasady
  rozpoznawania zapytań i zakresy stref, ograniczanie szybkości odpowiedzi, stan DNSSEC (strefy podpisane, kotwice
  zaufania), `ServerLevelPluginDll`, `OpenACLOnProxyUpdates`, poziom dziennika zdarzeń, statystyki; DNS over HTTPS
  (Windows Server 2025 od aktualizacji KB5094125 z 9 czerwca 2026; szyfruje tylko ruch między klientem a serwerem, nie
  do usług przesyłania dalej; odczyt przez CIM – do potwierdzenia).
- **Strefy spoza AD** (podstawowe i skrótowe oparte na pliku, pomocnicze) z rekordami czytanymi z serwera.
- **Transfery stref i powiadomienia** (do dowolnego serwera, tylko do serwerów z rekordów NS, tylko do serwerów z
  listy, wyłączone): tych ustawień nie ma w AD – każdy serwer trzyma je w swoim rejestrze, więc mogą się różnić, a
  program pokazuje różnice; zmiana zakresu replikacji strefy może je wyzerować na pozostałych serwerach.
- Dostęp przez CIM przez WinRM jak w K1 (dostawca WMI, z którego korzysta moduł `DnsServer`) albo przez MS-DNSP (RPC,
  `\pipe\dnsserver` albo TCP) – zob. „Do ustalenia z zespołem”; z poświadczeniami okna, na początku tylko do odczytu.

#### DHCP

- **Autoryzowane serwery** z AD (LDAP, w `CN=NetServices,CN=Services,CN=Configuration,…`: lista w wielowartościowym
  atrybucie `dhcpServers` obiektu `CN=DhcpRoot` – to ją sprawdza startujący serwer DHCP – i osobne obiekty
  `dHCPClass` serwerów; rozbieżności między nimi też są ustaleniem): nazwa i adres, dopasowanie do obiektu komputera,
  autoryzacje nieaktualne (komputera już nie ma albo nie działa na nim usługa DHCP – takie wpisy zostają na liście,
  np. po wycofanych DC). Format wartości `dhcpServers` opisuje MS-DHCPE (`i<IPv4>$rcn=<obiekt>$f<flagi>$s<nazwa serwera>$`); na Windows Server
  jeszcze niesprawdzony.
- **Serwery DHCP** (CIM w przestrzeni nazw `root/Microsoft/Windows/DHCP`, z której korzysta moduł `DhcpServer`, albo
  MS-DHCPM): zakresy IPv4 i IPv6, superzakresy, zakresy multiemisji, wykluczenia, powiązania, statystyki i
  **wykorzystanie** zakresów, wolne adresy; **dzierżawy** (aktywne, a na żądanie także oferowane, wygasłe i błędne –
  BAD_ADDRESS, czyli odrzucone przez klienta albo z wykrytym konfliktem) z adresem IP, adresem MAC, nazwą, terminem
  wygaśnięcia i stanem; **rezerwacje**; opcje serwera, zakresu, rezerwacji i zasad wraz z definicjami opcji, klasy
  dostawcy i użytkownika; **zasady** z warunkami i zakresami adresów; filtry MAC *Zezwalaj* i *Odmawiaj*; wykrywanie
  konfliktów (0–5 prób, domyślnie 0).
- **Praca awaryjna** (tylko IPv4, od Windows Server 2012, dwa serwery w relacji): tryb (równoważenie obciążenia,
  domyślnie 50%, albo gorąca rezerwa – *hot standby*, domyślnie 5%), MCLT, interwał automatycznego przełączania stanu,
  uwierzytelnianie komunikatów wspólnym kluczem tajnym, stan relacji (NORMAL, COMMUNICATION_INT, PARTNER_DOWN, …) i
  **porównanie konfiguracji zakresów u obu partnerów** – konfiguracja nie synchronizuje się sama.
- **Aktualizacje DNS przez DHCP** na każdym poziomie (serwer, zakres, zasada, rezerwacja): *zawsze*, *nigdy*, *na
  żądanie klienta*, usuwanie rekordów po wygaśnięciu dzierżawy, rekordy dla starszych klientów, PTR, **ochrona nazw**
  (rekordy DHCID; domyślnie wyłączona, wymaga bezpiecznych aktualizacji), sufiks DNS; **poświadczenia DNS** – tylko
  konto i domena (interfejs DHCP nie zwraca hasła), z oceną konta w U4.
- **Dziennik inspekcji:** czy jest włączony (domyślnie tak), ścieżka, maksymalny rozmiar plików i minimalne wolne
  miejsce na dysku, poniżej którego serwer wstrzymuje zapis.
- **Od komputera do dzierżawy i rezerwacji:** po adresach z rekordów A komputera – serwer, zakres, termin wygaśnięcia
  dzierżawy i adres MAC.

#### Bezpieczeństwo i zdrowie

- **Przegląd bezpieczeństwa i zdrowia DNS i DHCP** w stylu sprawdzenia gotowości (etap S), diagnostyki zasad grupy
  (K6) i przeglądu ESC (ścieżka P): każde ustalenie ma poziom, opis warunku i skutku, obiekt, którego dotyczy, konta i
  grupy z nadmiernymi prawami, odpowiednik w BlueTuxedo albo Invoke-DHCPCheckup, gdy istnieje, oraz przycisk
  *Napraw…*, gdy poprawka jest zmianą w AD.
- **Tylko z LDAP** (DNS od N1, DHCP od N4):
  - kto może tworzyć i zmieniać rekordy w każdej strefie (ACL strefy i węzłów rozwinięte przez członkostwo w grupach
    silnikiem U4); domyślne prawo *Tworzenie wszystkich obiektów podrzędnych* dla *Użytkowników uwierzytelnionych*
    program pokazuje jako znane ustawienie fabryczne, a nie jako błąd (zob. „Do ustalenia z zespołem”); ACL i
    właściciel strefy inne niż domyślne;
  - brak rekordów ochronnych dla nazw `*` i `wpad` (BlueTuxedo sprawdza, czy istnieją i mają właściwy typ), strefy z
    niezabezpieczonymi aktualizacjami dynamicznymi, strefy w starszym kontenerze `CN=MicrosoftDNS,CN=System`, puste
    kontenery zakresów stref (BlueTuxedo);
  - członkowie DnsAdmins (Tier 0 w U4 – mogą uruchomić kod na DC) i DnsUpdateProxy (obiekty tworzone przez jej
    członków nie mają zabezpieczeń – przy domyślnym `OpenACLOnProxyUpdates` = 1 serwera DNS – a ich właścicielem
    zostaje pierwsze konto spoza grupy, które je zmieni; Microsoft odradza używanie tej grupy w strefach z samymi
    bezpiecznymi aktualizacjami, jeśli nie zastosuje się dodatkowych zabezpieczeń); członkowie *Administratorów DHCP*
    przy DHCP na DC (na DC to grupa lokalna domeny); rekordy należące do serwerów DHCP i rekordy, które mogą nadpisać
    *Użytkownicy uwierzytelnieni* (jak w Invoke-DHCPCheckup);
  - starzenie wyłączone w strefie z rekordami dynamicznymi, wśród których są nieaktualne (przy wyłączonym starzeniu
    znaczniki czasu się nie odświeżają, więc o nieaktualności świadczy brak obiektu komputera albo komputer
    nieaktywny według K1, a nie wiek znacznika), węzły rekordów usuniętych przez serwer, które wciąż zalegają w
    strefie (BlueTuxedo), brakujące albo nadmiarowe rekordy lokalizatora DC, CNAME i delegacje wskazujące nazwy,
    których nie ma w strefach (nazwy spoza stref program sprawdza zapytaniem DNS tylko za zgodą operatora, jak adresy
    HTTP w ścieżce P), SPN bez rekordu dla nazwy hosta (BlueTuxedo);
  - autoryzacje DHCP bez obiektu komputera albo niezgodne między `dhcpServers` a obiektami `dHCPClass`, serwery DHCP
    na DC.
- **Wymagają serwera DNS albo DHCP** (od N3 i N4, wcześniej oznaczone „do sprawdzenia na serwerze”):
  - DNS: ustawiona wartość `ServerLevelPluginDll`, transfer stref do dowolnego serwera, lista zablokowanych zapytań
    globalnych wyłączona albo bez `wpad` i `isatap`, oczyszczanie wyłączone na wszystkich serwerach przy starzeniu
    włączonym w strefach, rozmiar puli gniazd mniejszy od maksymalnego, `OpenACLOnProxyUpdates` = 1 przy niepustej
    grupie DnsUpdateProxy, usługi przesyłania dalej do publicznych resolwerów (BlueTuxedo), strefy spoza AD, zasady
    rozpoznawania zapytań i zakresy stref (rzadkie i łatwe do przeoczenia – do przeglądu), różne ustawienia tej samej
    strefy na poszczególnych serwerach;
  - DHCP na DC bez poświadczeń DNS (zdarzenie 1056; odpowiednik dla DHCPv6 – do potwierdzenia na Windows Server) –
    usługa rejestruje wtedy rekordy kontem komputera DC i może zmienić każdy rekord w strefach zabezpieczonych;
    poświadczenia DNS konta uprzywilejowanego albo ich brak na serwerze z włączonymi aktualizacjami DNS (BlueTuxedo
    zgłasza brak na każdym serwerze DHCP; poświadczeń nie ma w kopii zapasowej bazy DHCP – po przywróceniu z kopii
    trzeba je ustawić ponownie); ochrona nazw wyłączona na poziomie serwera (domyślne dla nowych zakresów) albo w
    zakresie; serwer DHCP w DnsUpdateProxy; aktualizacje DNS włączone bez potrzeby. Te punkty to zalecenia Akamai po
    badaniu DDSpoof z 2023 r.; Invoke-DHCPCheckup sprawdza poświadczenia DNS, ochronę nazw i DnsUpdateProxy, samego
    włączenia aktualizacji nie;
  - zakresy bliskie wyczerpania (próg do ustawienia), praca awaryjna w stanie innym niż NORMAL, rozbieżność zegarów
    partnerów większa niż minuta, relacja bez wspólnego klucza tajnego, różna konfiguracja zakresów u partnerów,
    wyłączony dziennik inspekcji, rezerwacje, do których nazwy nie pasuje żaden obiekt komputera, serwer w domenie
    bez autoryzacji (zdarzenie 1046) albo bez kontaktu z katalogiem (zdarzenie 1059) – oba z czytnika dzienników
    (ścieżka E).
- **Naprawa w AD przez plan zmian** (DNS od N2, DHCP od N5): utworzenie rekordów ochronnych `*` i `wpad`, włączenie
  *tylko zabezpieczonych* aktualizacji dynamicznych i starzenia w strefie (`dnsProperty`), zawężenie ACL strefy akcją
  `ModifySecurity`, usunięcie członków DnsAdmins i DnsUpdateProxy (zwykła zmiana członkostwa), usunięcie nieaktualnych
  rekordów i rekordów nieistniejących już DC, usunięcie nieaktualnej autoryzacji DHCP. Każda naprawa ma podgląd
  różnic, ostrzeżenie o skutkach (np. kto przestanie sam rejestrować swoją nazwę) i cofnięcie. Brakujących rekordów
  lokalizatora DC program sam nie tworzy – opisuje, jak wymusić ich ponowną rejestrację przez usługę Netlogon na DC.
- Naprawy po stronie serwera (lista zablokowanych zapytań, transfery stref, oczyszczanie, ustawienia DNS serwera DHCP)
  idą przez nowy rodzaj akcji planu (zob. „Zmiany przez plan zmian”); `ServerLevelPluginDll` program tylko wykrywa i
  opisuje poprawkę (wymaga restartu usługi DNS na DC).

#### Zmiany przez plan zmian

- **Rekordy w strefach AD** jako zapisy LDAP przez DC okna: nowy rekord to nowy węzeł `dnsNode` albo nowa wartość
  `dnsRecord`, zmiana – zamiana jednej wartości, usunięcie jednego z kilku rekordów węzła – usunięcie tej wartości.
  Usunięcie ostatniego rekordu przebiega tak jak w serwerze DNS: zamiast usuwać obiekt, program ustawia
  `dNSTombstoned` = `TRUE` i zostawia jeden rekord typu 0 z czasem usunięcia (sam węzeł usuwają później serwery DNS).
  Numery seryjne rekordu (`dwSerial`) i strefy (SOA) program ustawia zgodnie z MS-DNSP (do potwierdzenia na Windows
  Server). Cofnięcie przywraca identyczne bajty `dnsRecord`. DN-y przez `DistinguishedName.Child` (także nazwy
  `_ldap._tcp` i `*`), filtry przez `LdapFilter` (zasada 3). Serwery DNS widzą zmianę dopiero po replikacji i kolejnym
  odczycie katalogu (`DsPollingInterval`) – podgląd o tym mówi.
- **Strefy:** właściwości w `dnsProperty` (aktualizacje dynamiczne, starzenie, interwały), warunkowe usługi przesyłania
  dalej w AD, ACL strefy i węzłów akcją `ModifySecurity` ze starym deskryptorem do cofnięcia.
- **Autoryzacja DHCP w AD** jako zapis LDAP w partycji konfiguracji (domyślnie wymaga członkostwa w Enterprise Admins
  albo uprawnień delegowanych do `CN=NetServices`): dodanie i usunięcie wpisu w `dhcpServers` obiektu `CN=DhcpRoot`
  razem z obiektem `dHCPClass` serwera (czy konsola przy cofnięciu autoryzacji usuwa też obiekt `dHCPClass` – do
  potwierdzenia).
- **Zmiany po stronie serwera** – ustawienia serwera DNS, strefy spoza AD, transfery stref, przeniesienie starszej
  strefy do partycji DNS (podgląd ostrzega, że zmiana zakresu replikacji może wyzerować ustawienia transferów stref na
  pozostałych serwerach); zakresy, wykluczenia, rezerwacje, opcje, zasady, filtry, ustawienia DNS i replikacja pracy
  awaryjnej DHCP – to nowy rodzaj akcji planu zmian wykonywany przez WinRM/CIM (albo RPC), jak zapis SYSVOL w K2:
  podgląd, potwierdzenie i wpis w audycie; stara wartość (poza hasłami) jest przechowywana w pamięci do cofnięcia.
  Serwer DHCP nie ma blokad ani kontroli wersji przy zapisie (MS-DHCPM), więc program odczytuje stan tuż przed zapisem
  i przerywa, jeśli ktoś w międzyczasie go zmienił. **Nie da się cofnąć** usunięcia dzierżawy, replikacji pracy
  awaryjnej (nadpisuje konfigurację partnera) ani zmiany poświadczeń DNS i wspólnego klucza tajnego pracy awaryjnej
  (starych haseł nie da się odczytać, a program ich nie zapisuje) – podgląd mówi to wprost i przed replikacją pokazuje
  różnice u partnera.

#### Powiązania z innymi ścieżkami

- **K – Komputery i GPO:** rekordy DNS, dzierżawa i rezerwacja przy komputerze (K1); lokacje i podsieci K1 a strefy
  odwrotne i zakresy DHCP (podsieć bez zakresu, zakres bez podsieci); usuwanie komputerów (K1, także z raportu
  nieaktywnych komputerów przez edycję zbiorczą) **proponuje** też usunięcie ich rekordów i rezerwacji – jako osobny
  krok planu, nigdy automatycznie; ustawienia klienta DNS z GPO (sufiksy, rejestracja, DNS over HTTPS) tylko jako
  odnośnik do K5 i K6.
- **Faza 4 – Kosz AD:** przywracanie silnikiem Kosza usuniętych stref i węzłów `dnsNode` z partycji DNS – zadanie
  zostaje w „Do zrobienia” fazy 4, N dodaje wejście z węzła „DNS”. Serwer DNS przed usunięciem zmienia nazwę strefy
  na `..Deleted-<strefa>`, więc przywrócenie to obiekt strefy, jego węzły po `lastKnownParent` i zmiana nazwy z
  powrotem (do sprawdzenia na Windows Server). Rekord usunięty przez serwer DNS (`dNSTombstoned`) nie trafia do
  Kosza, a jego dane znikają z `dnsRecord` (zostaje tylko czas usunięcia): plan zmian odtworzy je tylko przy cofnięciu
  własnej zmiany, w innych przypadkach operator wpisuje dane od nowa (węzeł i nazwa zostają).
- **U – Konta i wiadomości:** DnsAdmins (Tier 0), DnsUpdateProxy, *Administratorzy DHCP* (Tier 0, gdy DHCP działa na
  DC), *Użytkownicy DHCP* i konta poświadczeń DNS serwerów DHCP w uprawnieniach kont (U4); prawa w strefach DNS w
  delegowaniach U4b.
- **E – Dzienniki zdarzeń:** kanał *DNS Server* i kanały serwera DHCP (m.in. zmiany stanu pracy awaryjnej w
  `Microsoft-Windows-DHCP Server Events/Admin`, zdarzenia autoryzacji 1046 i 1059 oraz poświadczeń 1056) w czytniku
  i w analizie zdrowia DC (E4, w której planie z serwera DNS są dotąd tylko zdarzenia 4013 i 4015).
- **W – Watchdog:** alerty, gdy powstaje, zmienia się albo znika rekord `*` lub `wpad`, zmienia się ACL strefy albo jej
  `dnsProperty` (np. wyłączenie bezpiecznych aktualizacji), zmienia się członkostwo DnsAdmins (już dziś obserwowane
  jako grupa uprzywilejowana) albo pojawia się nowa autoryzacja DHCP. Wymaga to rozszerzenia zakresu wykrywania o
  partycje DNS, starsze strefy w `CN=MicrosoftDNS,CN=System` i `CN=NetServices` w partycji konfiguracji (dziś są poza
  nim – specyfikacja, pkt 9.1 i 10.11; usunięte węzły `dnsNode` pomija pkt 10.9) i uzupełnienia
  [WATCHDOG-LINUX.md, 2.5](docs/WATCHDOG-LINUX.md#25-konto-usługi-admng-wd); opcjonalna odmowa prawa `CC` (tworzenie
  obiektów podrzędnych) dla `ADMNG-WD$` w strefach zostaje.
- **Etap S – sprawdzenie gotowości:** rekordy lokalizatora DC i to, czy DC sesji ma repliki partycji DNS.

#### Jak to działa technicznie

- **Część LDAP przez DC okna (zasada 4).** Strefy, rekordy, właściwości, ACL i autoryzacje DHCP program czyta i
  zapisuje przez sesję LDAP okna. `DomainDnsZones` i `ForestDnsZones` to partycje aplikacji replikowane tylko na DC,
  które mają ich repliki (`msDS-NC-Replica-Locations` w `CN=Partitions`); gdy DC sesji nie ma repliki którejś z nich,
  program to objaśnia i proponuje *Zmień kontroler domeny…* – sam nie przełącza DC i nie podąża za odwołaniami
  (`ReferralChasing = None`, [RESEARCH.md, 6.3](docs/RESEARCH.md#63-połączenia-i-ich-konfiguracja)).
- **Część serwerowa poza sesją LDAP**, jak zdalne akcje K1 i czytnik E: serwery DNS przez MS-DNSP (`\pipe\dnsserver`
  albo TCP) albo CIM przez WinRM; serwery DHCP przez CIM w `root/Microsoft/Windows/DHCP` (wymaga WinRM na serwerze,
  bez serwerów 2008/R2) albo MS-DHCPM przez `dhcpsapi.dll` (tak działa konsola; wywołania idą z tożsamością wątku, więc
  program musi personifikować konto okna). Kerberos z poświadczeniami okna, szyfrowanie pakietów, hasła tylko w
  pamięci (zasada 2); kod Windows w nowym projekcie używanym tylko przez aplikację (jak `AdMng.Remote`, z którym dzieli
  stos CIM). Do odczytu DHCP wystarczy członkostwo w grupie *Użytkownicy DHCP*, zmiany wymagają grupy *Administratorzy
  DHCP*; czy przy dostępie przez CIM potrzebne są też uprawnienia do WinRM i WMI – do potwierdzenia.
- **Dekodery w `AdMng.Core`:** `dnsRecord` (nagłówek z typem, wersją, rangą, numerem seryjnym, TTL i znacznikiem
  czasu liczonym w godzinach od 1601 r., gdzie 0 oznacza rekord statyczny; dane według typu) i `dnsProperty` – czysty
  kod bez typów Windows, później wspólny z usługą Sternik Watchdog (jak parsery GPO i deskryptorów zabezpieczeń).
  Nieznane typy i właściwości są zachowywane bajt w bajt; nietypowe wartości spotykane w praktyce (właściwość o zerowej
  długości z niektórych serwerów Windows, węzeł bez rekordów i bez `dNSTombstoned`) program toleruje tak jak Samba.
- **Niczego na dysku (zasada 1):** strefy, rekordy, dzierżawy z adresami MAC i nazwami hostów, rezerwacje, statystyki
  i ustalenia są w pamięci tylko wtedy, gdy są widoczne; plik CSV powstaje tylko na wyraźne żądanie operatora;
  dziennik diagnostyczny bez wartości.
- **Hasła – nigdy:** poświadczenia DNS serwera DHCP program pokazuje tylko jako konto i domenę; nowe hasło wpisane przez
  operatora jest tylko w pamięci akcji planu – nigdy w podglądzie, audycie, historii PowerShell ani w `ToString()` (jak
  `PlannedChange.Password`); tak samo wspólny klucz tajny pracy awaryjnej – program mówi tylko, czy jest ustawiony.
- **Testy:** wewnętrzny serwer DNS Samby przechowuje strefy w tym samym formacie LDAP (te same partycje, `dnsNode`,
  `dnsRecord`, `dnsProperty`, usuwanie przez `dNSTombstoned`) i obsługuje MS-DNSP (interfejs `dnsserver`, którego
  używa `samba-tool dns`), więc część LDAP i obsługę stref przez RPC można sprawdzić testami na laboratorium. Samba nie
  obsługuje `OpenACLOnProxyUpdates` (wartość stale 0), więc zachowania DnsUpdateProxy laboratorium nie odtworzy.
  Schemat Samby ma `dHCPClass`, a provisioning tworzy `CN=NetServices,CN=Services`, więc odczyt i zapis autoryzacji
  DHCP w LDAP też sprawdza laboratorium (bez serwera DHCP). `FakeDirectoryBuilder` dostaje przykładowe strefy z
  polskimi nazwami (także IDN, np. `xn--krakw-3ta` = `kraków`), komputery i podsieci K1 oraz celowo słabe ustawienia
  dla każdego ustalenia z LDAP. Serwery DNS i DHCP Windows testujemy w CI na Windows: obie role instalują się bez
  restartu na obrazie `windows-2022` (tak działa CI windows_exporter), rola DNS także na `windows-2025` (testy
  integracyjne DnsServerDsc); grupy DHCP trzeba utworzyć osobno (`Add-DhcpServerSecurityGroup`). Te maszyny nie są w
  domenie (połączenie CIM jest tam lokalne, bez Kerberosa), więc strefy AD i autoryzację DHCP sprawdzamy na
  laboratorium, a Kerberos z kontem okna wobec serwerów Windows – w pilotażu. Testy pomijane bez zmiennych
  `ADMNG_TEST_DNS_*` i `ADMNG_TEST_DHCP_*`.

#### Etapy

- 🟡 **N1** (zbudowane częściowo: strefy, ich rekordy, wyszukiwanie i eksport CSV w *Narzędzia → Strefy DNS…*,
  [DNS.md](docs/DNS.md), oraz przegląd bezpieczeństwa DNS w *Narzędzia → Przegląd bezpieczeństwa DNS…*,
  [DNS.md, rozdział 7](docs/DNS.md#7-przegląd-bezpieczeństwa-dns); węzła „DNS” jeszcze nie ma) – DNS tylko do odczytu, tylko LDAP: węzeł „DNS” ze strefami ze wszystkich partycji, rekordy zdekodowane z
  `dnsRecord`, starzenie, rekordy nieaktualne i usunięte przez serwer, warunkowe usługi przesyłania dalej, właściwości
  stref, wyszukiwanie, rekordy przy komputerze, lokalizator DC, strefy odwrotne a podsieci K1; przegląd
  bezpieczeństwa DNS z LDAP. Silnik ACL U4b czyta strefy DNS (partycje DNS i `CN=MicrosoftDNS,CN=System`).
- 🟡 **N2** (zbudowane częściowo: dodawanie, zmiana i usuwanie rekordów A, AAAA, CNAME, PTR, TXT, MX i SRV stref
  podstawowych na kartach rekordów, zapis przez LDAP, [DNS.md, rozdział 8](docs/DNS.md#8-zmiany-rekordów); nie próbowano
  jeszcze z serwerem DNS Windows) – zmiany DNS w AD przez plan zmian: rekordy (dodanie, zmiana, usunięcie tak jak robi to
  serwer DNS, ponowne utworzenie rekordu usuniętego przez serwer – dane od operatora albo z cofnięcia własnej zmiany),
  właściwości stref, ACL strefy i węzłów akcją `ModifySecurity`, *Napraw…* dla ustaleń z N1, usunięcie rekordów usuwanych
  komputerów proponowane przy usuwaniu w K1 i w edycji zbiorczej.
- **N3** – serwer DNS: odczyt ustawień, stref spoza AD, transferów stref i statystyk, ustalenia po stronie serwera,
  kanał *DNS Server* w analizach E; potem zmiany – ustawienia serwera, strefy spoza AD, transfery, przeniesienie
  starszych stref do partycji DNS.
- 🟡 **N4** (zbudowane częściowo: serwery z autoryzacją z AD, zakresy IPv4 z wykorzystaniem, opcje serwera i zakresu,
  dzierżawy, rezerwacje, wyszukiwanie po nazwie, adresie IP lub MAC, uwagi o zakresach pełnych, prawie pełnych i
  wyłączonych oraz o serwerach, które nie odpowiadają, eksport CSV, tylko odczyt, *Narzędzia → Serwery DHCP…*,
  [DHCP.md](docs/DHCP.md); nie próbowano na serwerze DHCP Windows) – DHCP tylko do odczytu: autoryzacje z LDAP, serwery
  przez CIM albo MS-DHCPM (zakresy, wykorzystanie, dzierżawy, rezerwacje, opcje, zasady, filtry, praca awaryjna,
  ustawienia DNS i inspekcji), dzierżawa i rezerwacja przy komputerze, ustalenia DHCP, kanały serwera DHCP w analizach E.
- **N5** – zmiany DHCP: autoryzacja w AD przez plan zmian, zakresy, wykluczenia, rezerwacje, opcje, zasady, filtry,
  ustawienia DNS (także poświadczenia DNS), replikacja pracy awaryjnej.
- **Później (do decyzji):** przegląd adresów IP jak w IPAM (podsieci K1, zakresy, rekordy i dzierżawy razem), reguły
  Watchdoga dla partycji DNS, zarządzanie DNSSEC i DNS over HTTPS na serwerze. Serwery DNS i DHCP spoza Windows (BIND,
  Kea, Infoblox) są poza zakresem programu.

#### Do ustalenia z zespołem

- Odczyt i zmiany na serwerach: CIM przez WinRM (jak K1; bez serwerów DHCP 2008/R2) czy RPC – MS-DNSP i MS-DHCPM
  (dynamiczne porty RPC, dla DHCP personifikacja konta okna) – albo oba z automatycznym wyborem.
- Rekordy w strefach AD: zapis przez LDAP (domyślnie – plan zmian, cofnięcie i audyt jak dla innych obiektów) czy przez
  MS-DNSP do serwera DNS na DC sesji (numer seryjny i właściciela rekordu ustawia wtedy sam serwer).
- Kto może przeglądać dzierżawy DHCP (adresy MAC i nazwy hostów wskazują urządzenia konkretnych osób) i czy
  wyszukiwanie dzierżaw konkretnej osoby ma wymagać podania powodu (jak w ścieżce E).
- Domyślne prawo *Tworzenie wszystkich obiektów podrzędnych* dla *Użytkowników uwierzytelnionych* w strefach: po
  zawężeniu tego prawa nie każde konto może już rejestrować dowolne nazwy, ale nowe komputery nie mogą wtedy same
  zarejestrować swoich nazw – pozostaje rejestracja przez DHCP w ich imieniu (poświadczenia DNS, ochrona nazw) albo
  prawo dla wybranej grupy; czy program ma to proponować jako naprawę, czy tylko opisywać.
- Starzenie i oczyszczanie proponowane w naprawie (domyślnie w Windows: 7 dni *bez odświeżania* i 7 dni
  *odświeżania*), próg liczby nieaktualnych rekordów w strefie bez starzenia (brak obiektu komputera albo komputer
  nieaktywny według K1) i próg wykorzystania zakresu DHCP.
- Serwery do testów: Windows DNS i DHCP w CI na Windows; w pilotażu domena Windows z DNS zintegrowanym z AD i dwa
  serwery DHCP w relacji pracy awaryjnej (laboratorium Samba nie zapewni serwera DHCP Windows ani pracy awaryjnej).

**Kryteria ukończenia**
- Strefy, rekordy (z TTL i znacznikiem czasu) i właściwości stref testowych zgadzają się z `dnsmgmt.msc` i
  `Get-DnsServerResourceRecord`, a oczekiwane rekordy lokalizatora DC – z `netlogon.dns` na każdym DC.
- W celowo słabo zabezpieczonych strefach i na takich serwerach przegląd znajduje wszystko, co znajdują BlueTuxedo i
  Invoke-DHCPCheckup; każda różnica jest wyjaśniona w dokumentacji.
- Po cofnięciu utworzenia, zmiany i usunięcia rekordu przez plan zmian bajty `dnsRecord` są identyczne z wyjściowymi,
  a deskryptor zabezpieczeń strefy po cofnięciu zmiany ACL – z pierwotnym; po replikacji serwer DNS odpowiada zgodnie
  ze zmianą.
- Dane DHCP zgadzają się z `dhcpmgmt.msc`, `Get-DhcpServerv4Scope` i `Get-DhcpServerv4Lease`, stan pracy awaryjnej – z
  `Get-DhcpServerv4Failover`.
- 100 000 rekordów albo dzierżaw nie blokuje okna, a odczyt można przerwać w każdej chwili.
- Żadnych stref, rekordów, dzierżaw ani adresów MAC na dysku stacji poza jawnym eksportem; hasło poświadczeń DNS nigdy
  nie jest pokazywane ani zapisywane.

</details>

### Ścieżka R – Okno PowerShell 🟡 (R1, część R2: 🟡)

**Cel:** okno PowerShell 7 przy każdym oknie połączenia – do doraźnych zapytań, zrzutów danych z AD (atrybutów, list i
członkostw) i skryptów – bez osobnej konsoli, bez RSAT i bez ponownego logowania. Wbudowane polecenia korzystają z sesji
okna: ten sam DC, te same poświadczenia (tylko w pamięci), filtry LDAP budowane bezpiecznie. Wyniki są obiektami
PowerShell, które można otworzyć w siatce programu; z każdego DN można przejść do obiektu, a do pliku trafiają tylko
wtedy, gdy operator go wskaże. **Odczyty działają od razu, zapisy nigdy nie idą wprost do AD:** polecenia zapisu
(Sternika AD i przetłumaczone polecenia modułu `ActiveDirectory`) dodają operacje do oczekującego planu zmian, który
operator ogląda w podglądzie i wykonuje – z audytem, cofnięciem i historią PowerShell; pozostałe polecenia zapisu RSAT
okno odrzuca. Zainstalowane moduły RSAT `ActiveDirectory` i `GroupPolicy` domyślnie łączą się z DC okna
(`ActiveDirectory` także z poświadczeniami okna). Ścieżka równoległa; **R1 jest zbudowane** (okno i polecenia odczytu), tak jak
**dwie części R2** (zmiany istniejących obiektów oraz nowe obiekty i resety haseł przez oczekujący plan); nikt jeszcze nie
widział ich na ekranie, zob. listę etapów. Reszta R2 i R3 są zaplanowane. Korzysta
z potoku zmian (faza 2), wielu połączeń naraz (osobne okno na połączenie) i eksportu list; osadzony PowerShell dzieli ze
ścieżką C. Decyzje właściciela: [ADR-0010](docs/adr/0010-okno-powershell-osadzony-silnik.md); projekt R1:
[dev/r1-powershell-window.md](docs/dev/r1-powershell-window.md).

<details>
<summary><b>Szczegóły ścieżki R</b> – okno i odczyt, zapis przez plan zmian, moduły RSAT, bezpieczeństwo,
etapy</summary>

#### Okno i polecenia odczytu

- **Okno *PowerShell*** (*Narzędzia → PowerShell…*, **Ctrl+Shift+P** i paleta poleceń) otwierane z okna połączenia i do
  niego należące, jak inne okna sesji; w tytule domena, DC i konto. Własny edytor wiersza w WPF (PSReadLine działa tylko w konsoli):
  uzupełnianie poleceń, parametrów, nazw atrybutów i DN, kolorowanie składni, skrypty wielowierszowe, historia poleceń
  tylko w pamięci okna; długie polecenie nie blokuje okna i można je przerwać (zasada 6).
- **Polecenia Sternika AD** związane z sesją okna, bez `-Server` i `-Credential` (przedrostek `Adm` jest ustalony, zob.
  „Ustalone”): `Get-AdmObject`, `Get-AdmUser`, `Get-AdmGroup`, `Get-AdmComputer`, `Get-AdmGroupMember` (`-Recursive` dla
  członkostwa zagnieżdżonego) i `Search-AdmObject` – z gotowym filtrem LDAP albo z parametrami (`-Name`, `-Attribute`, `-Value`, `-SearchBase`,
  `-Scope`), z których program sam buduje filtr przez `LdapFilter` (zasada 3). Wyniki przychodzą strumieniowo, ze
  stronicowaniem i możliwością przerwania; wartości są zdekodowane według schematu jak w programie (GUID, SID, daty,
  flagi `userAccountControl` jako nazwy), a atrybuty tajne (`SecretAttributes`) – maskowane jak w edytorze atrybutów.
- **Wyniki** to zwykłe obiekty PowerShell – działają na nich `Where-Object`, `Select-Object`, `Group-Object`,
  `Measure-Object` i potok – pokazywane jako tabela albo lista; `Out-AdmGrid` otwiera je w siatce programu (sortowanie,
  filtry, kolumny, kopiowanie), a przy każdym DN jest *Otwórz w programie* (właściwości obiektu; to samo robi
  `Open-AdmObject` dla DN albo `objectGUID`).
- **Eksport** (`Export-AdmList` z ochroną przed formułami jak w eksporcie list; `Export-Csv` i inne polecenia PowerShell
  zapisujące pliki okno odrzuca) tylko do pliku, który wskaże operator – w oknie dialogowym *Zapisz jako* albo jawną
  ścieżką w poleceniu; sam program niczego nie zapisuje.

#### Zapis przez plan zmian

- **Polecenia zapisu nigdy nie zmieniają AD od razu.** `Set-AdmObject`, `New-AdmUser`, `New-AdmGroup`,
  `New-AdmOrganizationalUnit`, `New-AdmContact`, `Remove-AdmObject`, `Move-AdmObject`, `Rename-AdmObject`,
  `Add-AdmGroupMember`, `Remove-AdmGroupMember`, `Enable-AdmAccount`, `Disable-AdmAccount`, `Unlock-AdmAccount` i
  `Set-AdmAccountPassword` dodają operacje do **oczekującego planu zmian** okna i wypisują, co dodały (obiekt, atrybut,
  przed → po).
- **Panel oczekującego planu** obok konsoli: liczba operacji, *Podgląd…* (podgląd różnic, walidacja i potwierdzenia
  takie same jak w edycji zbiorczej – próg liczby obiektów, usuwanie, przenoszenie, resety haseł), *Wykonaj*, *Wyczyść*;
  w konsoli `Show-AdmPlan`, `Clear-AdmPlan` i `Invoke-AdmPlan`, który tylko otwiera podgląd – wykonanie zawsze po
  potwierdzeniu w oknie. Wykonanie przez potok zmian: audyt, raport, „ponów nieudane”, cofnięcie i równoważny skrypt w
  historii PowerShell, jak przy każdej innej zmianie (zasada 5).
- **Z historii do konsoli:** operację z historii równoważnych poleceń PowerShell (faza 1, potok zmian z fazy 2) można
  skopiować do okna jako polecenie `…-Adm…`, np. żeby powtórzyć ją dla innych obiektów; wykonanie znów idzie przez plan.
- **Hasła** w poleceniach zapisu tylko jako `SecureString` albo wygenerowane przez program; nigdy w historii okna,
  podglądzie, audycie ani w `ToString()` (zasada 2). Przed hasłem wpisanym zwykłym tekstem (`-AsPlainText`) program
  ostrzega, bo rejestrowanie bloków skryptów może je zapisać w dzienniku zdarzeń (włączone przez GPO albo przez własny
  `powershell.config.json` użytkownika, albo własne rejestrowanie przez silnik polecenia, które uznaje za podejrzane).
  Wiersza z hasłem zwykłym tekstem
  (`-AsPlainText`, `ConvertTo-SecureString '…'`, parametr z *Password* w nazwie) okno nie dodaje do historii (jak filtr
  historii PSReadLine).
- Polecenia zapisu RSAT – zob. „Moduły RSAT”; polecenia spoza listy tłumaczonych i te, których nie da się przetłumaczyć,
  program odrzuca z wyjaśnieniem i podpowiedzią (odpowiednik `…-Adm…` albo okno programu).

#### Moduły RSAT

- Gdy na stacji są moduły `ActiveDirectory` i `GroupPolicy` (RSAT), okno ładuje je na żądanie i ustawia domyślnie DC
  okna (`$PSDefaultParameterValues` z osobnym kluczem dla każdego polecenia odczytu tych modułów z listy
  `Get-Command -Module`, np. `Get-ADUser:Server`) oraz poświadczenia okna (`<polecenie>:Credential` tylko dla poleceń
  odczytu modułu `ActiveDirectory`, tylko w pamięci); klucz z symbolem wieloznacznym, np. `*-AD*:Credential`, objąłby
  też polecenia innych modułów (np. `Install-ADDSDomainController`) i polecenia Sternika AD. Dysk `AD:` wskazuje DC okna
  (domyślny dysk wyłączony przez `ADPS_LoadDefaultDrive=0`) i służy tylko do odczytu: polecenia dostawcy zapisujące na
  nim (`Set-Item`, `Set-ItemProperty`, `Clear-ItemProperty`, `New-Item`, `Remove-Item`, `Rename-Item`, `Move-Item`,
  `Copy-Item`, `Set-Acl`) okno odrzuca z podpowiedzią (odpowiednik `…-Adm…`). Wartości domyślne operator może nadpisać w
  odczytach – okno pokazuje wtedy, że polecenie trafia do innego serwera niż DC sesji; polecenie zapisu z `-Server`
  innym niż DC okna albo z `-Credential` okno odrzuca, bo plan wykonuje się zawsze na DC i z poświadczeniami okna
  (zasada 4).
- **Odczyty** RSAT działają bez zmian (np. `Get-ADUser -Filter …`, `Get-GPO`, `Get-GPOReport`). Moduł `ActiveDirectory`
  łączy się z *Usługami sieci Web Active Directory* (ADWS, port TCP 9389) na tym samym DC, ale osobnym połączeniem, nie
  sesją LDAP okna; laboratorium Samba nie ma ADWS, więc te polecenia sprawdzamy tylko na Windows Server.
- **Polecenia zapisu RSAT** (np. `Set-ADUser`, `Set-ADObject`, `New-ADUser`, `Remove-ADObject`, `Move-ADObject`,
  `Rename-ADObject`, `Add-ADGroupMember`, `Remove-ADGroupMember`, `Enable-ADAccount`, `Unlock-ADAccount`,
  `Set-ADAccountPassword`; lista do ustalenia) są przechwytywane przez funkcje pośredniczące o tych samych nazwach –
  także gdy wywołano je z nazwą modułu (`ActiveDirectory\Set-ADUser`) – które tłumaczą parametry na operacje planu
  zmian. Okno odrzuca z wyjaśnieniem każde inne polecenie modułów `ActiveDirectory` i `GroupPolicy` spoza listy odczytów
  (`Get-*`, `Search-*`, `Test-*`, `Show-*`) – np. `Set-ADOrganizationalUnit`, `Add-ADPrincipalGroupMembership`,
  `New-GPLink` i polecenia `GroupPolicy` zapisujące SYSVOL – oraz wywołanie, którego nie da się przetłumaczyć wiernie
  (np. `-Instance`, nieznany typ wartości). `-WhatIf` w poleceniach RSAT wypisuje tylko tekst, więc nie nadaje się do
  budowania planu.
- **`GroupPolicy`:** polecenia tego modułu nie mają parametru `-Credential` – działają z tożsamością procesu
  Sternika AD, a nie z poświadczeniami okna, i okno mówi o tym, gdy poświadczenia okna są inne. Microsoft oznacza ten
  moduł jako „Untested with Compatibility Layer” – nie jest natywnie zgodny z PowerShell 7, więc `pwsh` ładuje go przez
  warstwę zgodności (obiekty zserializowane – stąd `Get-GPInheritance` pokazuje w `InheritedGpoLinks` nazwy typów
  zamiast GPO), a natywnie tylko z `Import-Module GroupPolicy -SkipEditionCheck` (niesprawdzone). Przy wyłączonej
  warstwie zgodności R3 musi wybrać jedno z dwóch – do potwierdzenia.
- Starsze systemy bez modułów zgodnych z PowerShell 7: warstwa zgodności Windows PowerShell 5.1 (osobny proces
  `powershell.exe`, obiekty zserializowane, moduły pośredniczące w `%TEMP%`) jest w PowerShell 7 domyślnie włączona;
  Sternik AD wyłącza ją w swoim `powershell.config.json` (`DisableImplicitWinCompat`) i dopuszcza tylko na żądanie
  (`Import-Module -UseWindowsPowerShell`); czy działa z hosta osadzonego – do potwierdzenia.

#### Bezpieczeństwo i dane

- **Niczego na dysku (zasada 1):** wyniki, historia poleceń i zawartość okna są tylko w pamięci i znikają po zamknięciu
  okna. Sternik AD nie zapisuje historii poleceń ani transkrypcji: PSReadLine nie jest ładowany, a plik konfiguracji w
  folderze programu wyłącza transkrypcję i rejestrowanie modułów włączone w pliku `powershell.config.json` użytkownika
  (rejestrowanie bloków skryptów zostawia systemowi Windows i zasadom grupy – zob. „Poza kontrolą programu”).
  Do pliku trafia tylko to, co operator jawnie wyeksportuje (sam silnik zapisuje na Windows tylko dwa pliki testowe swojego
  sprawdzenia AppLockera w `%TEMP%` – żadnych danych z katalogu – i od razu je usuwa); `Start-Transcript` bez `-Path` (domyślnie plik w
  *Dokumentach*) okno odrzuca – transkrypcja tylko do pliku wskazanego jawnie – i nie ma innego polecenia, które zapisuje
  plik (bez `Out-File`, `Export-Csv`, `Set-Content` i przekierowania do pliku). Fragmenty kodu zapisane w ustawieniach
  zawierają tylko kod wpisany przez operatora (jak zapisane widoki: nazwy, DN, filtry) – bez wyników i wartości
  odczytanych z katalogu; fragmentu z hasłem zwykłym tekstem program nie zapisze. Profile (`$PROFILE`) nie są nigdy
  ładowane.
- **Hasła (zasada 2):** poświadczenia okna są tylko w pamięci i nie pojawiają się w historii ani w wynikach. Moduł
  `ActiveDirectory` dostaje je jako `PSCredential` w `$PSDefaultParameterValues`, skąd skrypt w oknie może je pobrać i
  odczytać hasło w każdym trybie języka (`GetNetworkCredential()`) – zob. „Do ustalenia z zespołem”.
- **Jeden DC (zasada 4):** polecenia Sternika AD idą przez sesję LDAP okna; moduły RSAT są domyślnie skierowane na ten
  sam DC.
- **Zapisy przez plan zmian (zasada 5):** jak wyżej. Przechwytywanie poleceń to ochrona przed pomyłką, **nie granica
  bezpieczeństwa**: w każdym trybie języka omija je wywołanie `& (Get-Command -Module ActiveDirectory Set-ADUser)`
  (obiekt polecenia nie przechodzi przez wyszukiwanie nazwy, więc nie widzą go ani funkcja pośrednicząca, ani
  `PreCommandLookupAction`), w FullLanguage także bezpośrednie wywołanie .NET, a operator może i tak uruchomić
  `pwsh.exe`. Jedyną granicą są prawa konta w AD – okno nie daje więcej, niż daje konto; zmiany wykonane z pominięciem
  planu nie mają audytu ani cofnięcia w programie, ale Watchdog widzi je jak każdą zmianę w AD.
- **Poza kontrolą programu:** GPO komputera albo użytkownika może włączyć transkrypcję PowerShell, rejestrowanie bloków
  skryptów (zdarzenie 4104 w dzienniku *PowerShellCore/Operational*) i rejestrowanie modułów (zdarzenie 4103, ten sam
  dziennik). Transkrypcja obejmuje każdy program z silnikiem PowerShell, więc polecenia i wyniki – czyli dane katalogu –
  trafią do pliku wskazanego w GPO; rejestrowanie modułów też może zapisać wyniki w dzienniku zdarzeń. Sternik AD
  nie ustawia rejestrowania bloków skryptów (decyzja po audycie, PS-04): decyduje o nim GPO, potem własny
  `powershell.config.json` użytkownika, a gdy jest włączone, treść każdego polecenia trafia do dziennika, jak w `pwsh.exe`. Gdy
  nie ustawia go żadne z nich, sam PowerShell i tak zapisuje jako ostrzeżenie 4104 polecenia, które jego wbudowane
  sprawdzenie uznaje za podejrzane (lista słów i pewne konstrukcje); które, decyduje silnik, i mogą to być zwykłe wiersze (nazwa
  konta może zawierać słowo z listy), więc każdy wiersz wpisany w oknie traktujemy jak taki, który może trafić do dziennika, a
  sekretu nigdy nie wpisuje się jawnym tekstem. Zdarzenia trafiają do dziennika tylko tam, gdzie zarejestrowano dostawcę zdarzeń
  PowerShell 7 (domyślnie robi to instalator MSI PowerShell 7, albo `RegisterManifest.ps1` uruchomiony jako administrator;
  pakiety zip i MSIX PowerShella 7 go nie rejestrują). Znane różnice wobec zwykłego `pwsh.exe` wymienia
  [POWERSHELL.md, rozdział 8](docs/POWERSHELL.md#8-co-robi-z-oknem-rejestrowanie-z-zasad-grupy).
  PowerShell 7 czyta własne zasady (*PowerShell Core*, `HKLM`/`HKCU\Software\Policies\Microsoft\PowerShellCore`), a zasady Windows
  PowerShell tylko dla zasady, w której włączono *Use Windows PowerShell Policy setting*. Okno odczytuje je przy otwarciu
  według reguł silnika i mówi o tych zasadach wyraźnie – nie próbuje ich obejść. AMSI sprawdza każdy blok skryptu (program antywirusowy widzi
  jego treść). WDAC (App Control) i AppLocker wymuszają tryb ConstrainedLanguage – okno samo przechodzi w ten tryb, a
  polecenia Sternika AD działają w nim dalej. Zasady wykonywania (`ExecutionPolicy`) dotyczą plików `.ps1` i `.psm1`.
- **Inne:** telemetria PowerShell wyłączona; wyłączony też kanał diagnostyczny, przez który inny proces tego samego
  użytkownika albo administrator mógłby podłączyć się do procesu Sternika AD poleceniem `Enter-PSHostProcess`. Systemy
  EDR mogą zgłaszać „silnik PowerShell w procesie innym niż `powershell.exe`” (np. reguła Sigma dla
  `System.Management.Automation.dll`) – stąd podpisany `AdMng.exe` (faza 7, certyfikat z P2b) i informacja dla zespołu
  bezpieczeństwa (SOC).

#### Powiązania z innymi ścieżkami

- **C – Microsoft 365:** ten sam osadzony PowerShell 7 (jedna wersja pakietu, ten sam host); moduły
  `ExchangeOnlineManagement`, `MicrosoftTeams` i `PnP.PowerShell` w oknie mogą korzystać z tokenu logowania z C, a
  zapisy w chmurze idą – jak w C – przez potok zmian (szczegóły razem z C4).
- **Faza 2 – potok zmian:** plan, walidacja, podgląd, wykonanie, raport i cofnięcie; wpisy z historii równoważnych
  poleceń PowerShell (faza 1) można przenieść do okna.
- **Listy i eksport:** `Out-AdmGrid` używa siatki list obiektów (kolumny, kopiowanie, eksport CSV z ochroną przed
  formułami), a wynik można przekazać jako zaznaczenie do edytora zbiorczego.
- **U, K, E, P, N jako źródła danych:** polecenia odczytu dla stanu kont (U2) i uprawnień kont (U4), komputerów i GPO
  (K), zdarzeń z czytnika dzienników (E – z poświadczeniami okna, bez zapisu na dysku), obiektów PKI i ustaleń ESC (P),
  stref i rekordów DNS (N) – w miarę realizacji etapów tych ścieżek, przez te same silniki i z tymi samymi zasadami co
  okna programu.
- **Etap S – sprawdzenie gotowości:** punkt o zasadach transkrypcji i rejestrowania PowerShell z GPO oraz o trybie
  języka na tej stacji.

#### Jak to działa technicznie

- **Osadzony PowerShell 7.6 (LTS, wsparcie do listopada 2028)** z pakietu `Microsoft.PowerShell.SDK` w procesie
  Sternika AD, w nowym projekcie używanym tylko przez aplikację (jak `AdMng.Remote`). PowerShell 7.7 wymaga .NET 11,
  więc przejdziemy na niego dopiero razem z aktualizacją do .NET 11. Własny host (`PSHost`, `PSHostUserInterface`)
  – tekst `-WhatIf` i pytania o potwierdzenie trafiają do okna; osobny obszar działania (runspace) na każde okno
  PowerShell. Pakiet zwiększa program o ok. 19 MB (pojedynczy plik z kompresją) albo o ok. 54 MB (bez kompresji),
  a każda poprawka bezpieczeństwa PowerShell (mniej więcej co miesiąc) oznacza nowe wydanie Sternika AD. Silnik działa
  w pojedynczym pliku `AdMng.exe` (test dymny opublikowanego pliku w CI na Windows go uruchamia), który jest większy
  o ok. 38 MB (bez kompresji); obok niego leżą `powershell.config.json` i plik pomocy.
- **Polecenia Sternika AD** to polecenia cmdlet z zestawu programu dodane do `InitialSessionState` (bez modułu na
  dysku), które wywołują te same usługi co okna programu: `IDirectorySession` okna (zasada 4), `LdapFilter` i
  `DistinguishedName` (zasada 3), mechanizm planowania zmian (`IChangePlanner`) dla zapisów (zasada 5). Wywołania są
  asynchroniczne z `CancellationToken`, a przerwanie polecenia anuluje odczyt (zasada 6). Zapisy budują operacje w
  oczekującym planie okna; wykonanie tylko po potwierdzeniu podglądu w interfejsie.
- **Tłumaczenie poleceń RSAT** (R3): funkcje pośredniczące dla rozpoznanych poleceń zapisu, funkcje odmowy dla
  pozostałych poleceń spoza listy odczytów i zaczep wyszukiwania poleceń (`PreCommandLookupAction`) dla nazw z modułem;
  parametry (`-Identity`, `-Replace`, `-Add`, `-Remove`, `-Clear` i nazwane właściwości jak `-Department`) program
  mapuje przez schemat na operacje planu, a obiekt z potoku (`Get-ADUser … | Set-ADUser …`) rozpoznaje po DN albo
  `objectGUID`.
- **Tryb języka:** przy zasadach WDAC/AppLocker okno samo sprawdza blokadę systemu i przechodzi w ConstrainedLanguage –
  zwykły `Runspace` z `InitialSessionState.CreateDefault()` zostaje w FullLanguage, bo blokadę wymusza dopiero
  `ConsoleHost` albo `RunspacePool`; okno sprawdza publiczne `SystemPolicy.GetSystemLockdownPolicy()` (ustalone; działanie
  do potwierdzenia na maszynie z WDAC). Bez takich zasad okno startuje w ConstrainedLanguage, a tryb zaufany (FullLanguage)
  jest przełącznikiem okna – zob. „Ustalone”.
- **Środowisko silnika** ustawione przed jego pierwszym użyciem: bez telemetrii i kanału diagnostycznego
  (`POWERSHELL_TELEMETRY_OPTOUT`, `POWERSHELL_DIAGNOSTICS_OPTOUT`), automatyczne ładowanie modułów wyłączone, a pamięć
  podręczna analizy modułów skierowana na urządzenie puste (silnik nie zapisuje żadnego własnego pliku – zaobserwowane na
  Linuksie; na Windows test porównuje też foldery PowerShella w profilu użytkownika – ta część przechodzi w CI – a
  sprawdzenie AppLockera przez silnik zapisuje w `%TEMP%` dwa pliki testowe i od razu je usuwa, zob. notatka wykonawcza), plik `powershell.config.json` w folderze silnika (`$PSHOME`; transkrypcja i rejestrowanie modułów wyłączone,
  rejestrowanie bloków skryptów nieustawione; ma pierwszeństwo przed plikiem użytkownika, a ustawienia z GPO przed nim),
  bez PSReadLine, profili, zadań w tle i równoległych runspace'ów.
- **Testy:** polecenia i plan na `FakeDirectorySession` (testy jednostkowe – pakiet działa także na Linuksie) i na
  laboratorium Samba; host i okno w testach UI na Windows; moduły RSAT (ADWS) tylko na Windows Server – w CI na Windows
  z kontrolerem albo w pilotażu; test „żadnych plików” sprawdza, że po pracy w oknie PowerShell nie powstał żaden plik z
  danymi katalogu.

#### Etapy

- 🟡 **R1** – okno i odczyt: okno PowerShell przy oknie połączenia, z własnym edytorem wiersza
  (uzupełnianie, kolorowanie, historia w pamięci), polecenia odczytu Sternika AD w sesji okna (`Get-Adm…`, `Search-Adm…`
  z bezpiecznie budowanymi filtrami), wyniki jako obiekty, `Out-AdmGrid`, *Otwórz w programie* dla DN, eksport tylko do
  pliku wskazanego przez operatora; wykrywanie zasad transkrypcji i rejestrowania z GPO i trybu języka; bez PSReadLine,
  profili, telemetrii i kanału diagnostycznego. **Zbudowane:** silnik, dziesięć poleceń, okno, okno siatki, uwaga o zasadach,
  przełącznik trybu zaufanego; testy automatyczne na Linuksie i Windows oraz opublikowany `AdMng.exe` uruchamiają silnik, ale
  **nikt jeszcze nie widział okna na ekranie** i nic nie uruchomiono na Windows Server AD ani przy prawdziwych zasadach grupy;
  instrukcja: [POWERSHELL.md](docs/POWERSHELL.md); opis powykonawczy: [dev/r1-powershell-window.md](docs/dev/r1-powershell-window.md#12-r1-as-built).
- 🟡 **R2** – zapis przez plan zmian: polecenia zapisu Sternika AD dodające operacje do oczekującego planu, panel
  oczekującego planu z podglądem i wykonaniem przez potok (audyt, cofnięcie, historia PowerShell), kopiowanie poleceń z
  historii potoku do okna. **Zbudowane:** `Set-AdmObject`, włączanie, wyłączanie i odblokowanie kont, członkowie grup,
  przeniesienie, zmiana nazwy, usunięcie, nowi użytkownicy, grupy, jednostki organizacyjne i kontakty, resety haseł (hasło jako
  SecureString albo generowane, wygenerowane w podglądzie po wykonaniu), `Show-AdmPlan`, `Clear-AdmPlan`, `Invoke-AdmPlan`,
  panel i podgląd; **jeszcze nie:** usuwanie pojedynczego obiektu z planu, kopiowanie z historii, użycie nowego obiektu w tym
  samym planie, ochrona nowej jednostki przed usunięciem. Projekt: [dev/r2-powershell-writes.md](docs/dev/r2-powershell-writes.md)
  i [dev/r2b-powershell-create.md](docs/dev/r2b-powershell-create.md).
- **R3** – moduły RSAT: `ActiveDirectory` i `GroupPolicy` domyślnie skierowane na DC okna (`ActiveDirectory` także z
  poświadczeniami okna), dysk `AD:` na DC okna tylko do odczytu, tłumaczenie rozpoznanych poleceń zapisu RSAT na plan
  zmian i odmowa z wyjaśnieniem dla pozostałych; fragmenty kodu zapisywane w ustawieniach (tylko kod wpisany przez
  operatora).
- **Później (do decyzji):** zdalne sesje PowerShell do serwerów (WinRM, jak K1) z poświadczeniami okna; skrypty
  uruchamiane według harmonogramu – raczej poza zakresem (Sternik AD nie jest usługą), a jeśli w ogóle, to jako
  osobna decyzja dotycząca usługi Watchdog.

#### Ustalone

Właściciel rozstrzygnął te sprawy dla R1 (uzasadnienie i alternatywy:
[ADR-0010](docs/adr/0010-okno-powershell-osadzony-silnik.md); notatka wykonawcza:
[docs/dev/r1-powershell-window.md](docs/dev/r1-powershell-window.md)):

- **Silnik i rozmiar pakietu:** osadzony PowerShell 7 z pakietu `Microsoft.PowerShell.SDK` (linia LTS 7.6.x) w nowym
  projekcie `src/AdMng.PowerShell`, używanym tylko przez aplikację i nigdy w pakiecie Watchdoga. Rozmiar (ok. 19–54 MB) i
  wydanie przy każdej jego poprawce bezpieczeństwa są zaakceptowane; alternatywa – `pwsh.exe` poza procesem w terminalu
  (ConPTY), z PSReadLine, ale bez dostępu do sesji i poświadczeń okna i bez obiektów w siatce programu – odrzucona. CI na
  Windows rozstrzygnął: pojedynczy plik `AdMng.exe` uruchamia silnik, więc folder z plikami silnika nie jest publikowany
  (zmierzony przyrost `AdMng.exe` to ok. 38 MB).
- **Jeden runspace na okno,** nigdy niewspółdzielony między oknami połączeń i zwalniany z zakresem okna; własny host kieruje
  tekst, pytania i potwierdzenia do okna. Sesja ma zamkniętą listę poleceń (listę dozwolonych): bez zadań w tle, równoległych
  runspace'ów i sesji zdalnych, bez `Invoke-Expression`, `Start-Process` i poleceń zapisujących pliki poza `Export-AdmList`
  i `Start-Transcript -Path` do ścieżki podanej przez operatora; żadne
  zadanie nie trwa dłużej niż polecenie, które je uruchomiło. Bez profili i PSReadLine, automatyczne ładowanie modułów wyłączone; w R1 bez
  plików `.ps1` (okno je odrzuca niezależnie od polityki wykonywania).
- **Moduły i skrypty z dysku:** `Import-Module` i `using module` tylko dla modułów z listy, która w R1 jest pusta (moduły RSAT
  przychodzą w R3, moduły Microsoft 365 ze ścieżką C).
- **Tryb języka:** domyślnie ConstrainedLanguage (polecenia Sternika AD w nim działają); przełącznik okna *Tryb zaufany
  (FullLanguage)* operator włącza po potwierdzeniu, które mówi, na co pozwala (dowolny kod .NET, zapisy z pominięciem planu
  zmian); tryb widać w tytule okna i w trwałej notatce, dopóki jest włączony, i nie jest zapamiętywany między oknami ani
  sesjami; przy blokadzie systemu (WDAC / AppLocker) okno zostaje w ConstrainedLanguage, a przełącznik jest wyłączony z
  podaniem powodu. Wyłączenie trybu daje oknu nową sesję PowerShell w ConstrainedLanguage, więc nic zdefiniowanego w trybie
  zaufanym (funkcje, aliasy, bloki skryptu, zmienne) nie działa potem w FullLanguage. Tryb zaufany nie dodaje poleceń; jego
  kod .NET sięga do całego procesu Sternika AD, także do sesji okna i jej poświadczeń, a to, co zmieni poza sesją (wątek,
  składowa dodana do typu .NET), zostaje do zamknięcia programu. To ochrona przed pomyłką, nie granica bezpieczeństwa. Hasła w obiekcie `PSCredential` nie chroni żaden
  tryb: `PSCredential` jest typem dozwolonym w ConstrainedLanguage, więc `$cred.GetNetworkCredential().Password` działa
  także tam (R1 nie tworzy żadnego `PSCredential`).
- **Nazwy i skrót:** przedrostek `Adm`; R1 buduje `Get-AdmObject`, `Get-AdmUser`, `Get-AdmGroup`, `Get-AdmComputer`,
  `Get-AdmGroupMember` (`-Recursive`), `Search-AdmObject`, `Get-AdmVersion`, `Out-AdmGrid`, `Open-AdmObject` i
  `Export-AdmList`; nazwy
  poleceń zapisu należą do R2 (reset hasła to `Set-AdmAccountPassword`, jak w RSAT). Skrót okna to **Ctrl+Shift+P** (żaden istniejący skrót go nie
  używa).
- **Edytor wiersza:** własna kontrolka WPF bez nowej zależności; uzupełnianie poleceń, parametrów i zmiennych przez silnik
  oraz uzupełnianie parametrów poleceń Sternika AD (nazwy atrybutów ze schematu sesji w pamięci, DN z tego, co sesja już
  zna – nigdy odczyt katalogu na każdy klawisz); w R1 bez uzupełniania ścieżek i plików; kolorowanie z tokenów parsera;
  Shift+Enter wstawia wiersz, Enter wykonuje kompletne polecenie, Ctrl+C / Zatrzymaj przerywa; historia tylko w pamięci
  okna (strzałki, Ctrl+R); wiersz z hasłem zwykłym tekstem nie jest zapamiętywany.
- **Wyniki:** zwykłe obiekty pokazywane silnikiem formatowania PowerShell jako tekst z klikalnymi DN; błędy, ostrzeżenia i
  komunikaty szczegółowe w kolorach okna; `Out-AdmGrid` wysyła obiekty do siatki list obiektów programu.
- **Zasady:** przy otwarciu okno odczytuje zasady PowerShell z GPO według reguł samego silnika (PowerShell Core, a dla
  zasady, w której własnym kluczu włączono `UseWindowsPowerShellPolicySetting`, Windows PowerShell: transkrypcja,
  rejestrowanie bloków skryptów, rejestrowanie modułów, polityka wykonywania, każda z pierwszej gałęzi rejestru, która ją
  ustawia) i stan blokady systemu, a trwała notatka przed pierwszym poleceniem mówi wprost, co i gdzie zapisują zasady; program nie próbuje
  obejść żadnej zasady.
- **Niczego na dysku:** środowisko silnika jest ustawiane przed jego pierwszym użyciem, a test „żadnych plików” sprawdza,
  że praca w oknie nie zostawia pliku w żadnym folderze, w którym silnik trzyma pliki – na Linuksie wszystkie leżą w
  folderze testu (zaobserwowane); na Windows test porównuje też foldery PowerShella w profilu użytkownika (ta część przechodzi w
  CI), a sprawdzenie AppLockera przez silnik zapisuje w `%TEMP%` dwa pliki testowe i od razu je
  usuwa; w ConstrainedLanguage nie jest znany żaden sposób, w jaki skrypt dosięgnąłby sesji okna albo jej poświadczeń
  (drogi znalezione przez audyt R1 i trzy późniejsze próby obejścia okna są testami, które muszą pozostać odrzucone; w
  trybie zaufanym kod .NET może); w R1 nie ma żadnego polecenia zapisu.

#### Do ustalenia z zespołem

- Które polecenia zapisu RSAT tłumaczyć w R3 (na start `Set-ADUser`, `Set-ADGroup`, `Set-ADComputer`, `Set-ADObject`,
  `New-ADUser`, `New-ADGroup`, `Remove-ADObject`, `Move-ADObject`, `Rename-ADObject`, `Add-ADGroupMember`,
  `Remove-ADGroupMember`, `Enable-ADAccount`, `Disable-ADAccount`, `Unlock-ADAccount`, `Set-ADAccountPassword`), a
  które od razu odrzucać (np. polecenia `GroupPolicy` zapisujące SYSVOL, `Restore-ADObject`).
- Poświadczenia okna dla modułu `ActiveDirectory`: skrypt w oknie może pobrać `PSCredential` z
  `$PSDefaultParameterValues` i odczytać z niego hasło w każdym trybie języka (`GetNetworkCredential()`) – czy przy
  koncie okna innym niż bieżące konto Windows przekazywać je zawsze, czy dopiero po potwierdzeniu operatora przy
  pierwszym poleceniu RSAT.

**Kryteria ukończenia**
- Polecenia odczytu zwracają te same obiekty i wartości co okna programu (porównanie dla 1000 obiektów laboratorium)
  i idą tylko do DC okna; 100 000 wyników nie blokuje okna, a odczyt można przerwać w każdej chwili.
- Wartość z nawiasem, gwiazdką, ukośnikiem odwrotnym albo polskimi znakami (np. `Łukasz (Kraków)*`) w parametrach
  `Search-AdmObject` daje poprawnie escapowany filtr (RFC 4515) – bez dodatkowych wyników.
- Żadne polecenie zapisu – Sternika AD ani RSAT – nie zmienia AD bez podglądu i potwierdzenia; po wykonaniu zmiana jest
  w audycie, raporcie i historii PowerShell i daje się cofnąć; polecenie zapisu RSAT spoza listy tłumaczonych,
  nieprzetłumaczalne wywołanie i zapis na dysku `AD:` są odrzucane z wyjaśnieniem.
- Z modułem RSAT `ActiveDirectory` polecenie `Get-ADUser` bez `-Server` łączy się z DC okna, a `Set-ADUser` dodaje
  operację do planu, zamiast zapisać zmianę.
- Po zamknięciu okna na dysku stacji nie ma historii poleceń, transkrypcji ani wyników (gdy GPO nie włącza transkrypcji,
  rejestrowania bloków skryptów ani rejestrowania modułów, a własny `powershell.config.json` użytkownika nie włącza
  rejestrowania bloków skryptów; ostrzeżenia 4104, które PowerShell sam zapisuje dla poleceń uznanych za podejrzane, są w
  dzienniku zdarzeń tam, gdzie zarejestrowano dostawcę zdarzeń PowerShell 7); przy transkrypcji włączonej przez GPO okno
  ostrzega przed pierwszym poleceniem; hasło nie pojawia się w historii ani w audycie.
- Gdy obowiązuje zasada WDAC, okno pracuje w trybie ConstrainedLanguage, a polecenia Sternika AD działają.

</details>

### Ścieżka V – Odnowa interfejsu (wygląd, animacje, ikony) 🟡 (V1, V2: 🟡)

**Cel:** Sternik AD ma być tak łatwy w obsłudze jak najlepsze współczesne narzędzia Windows i wyglądać współcześnie:
każda strona zbudowana tak samo, każda funkcja do znalezienia po nazwie, wynik każdego działania w jednym miejscu,
spokojne animacje, które objaśniają, co się zmieniło, i własny zestaw kolorowych ikon. Wzorem wskazanym przez
właściciela są *Harden System Security* i *AppControl Manager* (WinUI 3): łatwość obsługi ma się pokrywać mocno, wygląd
częściowo. Ścieżka nie dodaje funkcji i nie zmienia żadnej z sześciu zasad; listy z tysiącami wierszy, praca z
klawiatury i testy nie mogą się pogorszyć. Ścieżka równoległa – proponujemy, żeby jej etapy przeplatały się z R1,
P2a + P4a i N. Notatka projektowa (po angielsku):
[docs/dev/v-interface-renewal.md](docs/dev/v-interface-renewal.md); cele projektu: [CELE.md](docs/CELE.md).

<details>
<summary><b>Szczegóły ścieżki V</b> – co dostaje użytkownik, wygląd i ikony, animacje, technologia, etapy</summary>

#### Co dostaje użytkownik

- **Jeden szkielet strony** na każdej karcie i w każdym oknie narzędzia: nagłówek strony (tytuł, jedno zdanie o tym,
  do czego strona służy, odnośnik do właściwego rozdziału instrukcji), wiersz stanu, karta paska narzędzi, treść.
- **Jeden wiersz stanu**, zawsze w tym samym miejscu, z czterema rodzajami komunikatów – trwa, gotowe, uwaga, błąd.
  Długa operacja pokazuje postęp i anuluje się ją przyciskiem, którym została uruchomiona; zamknięcie okna pyta tylko
  wtedy, gdy coś jeszcze działa.
- **Wyszukiwanie w pasku tytułu** (Ctrl+K): polecenia, strony i widoki, ustawienia i obiekty katalogu w jednym polu;
  cel zostaje otwarty i podświetlony na dwie sekundy.
- **Obszary programu na widoku** (katalog, zasady grupy, certyfikaty, dzienniki zdarzeń, Watchdog, przeglądy,
  wiadomości) i **strona startowa** po połączeniu: połączenie, gotowość środowiska, szybkie akcje, przypięte widoki.
- **Ten sam pasek listy wszędzie:** filtr podczas pisania, „wyświetlane / wszystkie”, kolumny, eksport, menu
  zaznaczenia.
- **Ustawienia jako karty** z ikoną, tytułem i opisem; jeden styl okien dialogowych z bezpiecznym przyciskiem jako
  domyślnym; kilka podpowiedzi przy kontrolkach, każda pokazywana raz.

#### Wygląd i ikony

- Tokeny projektowe w jednym miejscu: powierzchnie i kolory z motywu Fluent (jasny, ciemny, wysoki kontrast), tło Mica
  na Windows 11 22H2 i nowszych oraz jednolite tło gdzie indziej, zwarta gęstość dla narzędzia administratora, jedna
  skala pisma, odstępy i promienie narożników.
- **Nowe ikony narysowane dla tego projektu** (`docs/assets/icons/`): kolorowe obrazki dla rzeczy – rodzajów obiektów
  ze znaczkami stanu (wyłączone, zablokowane), obszarów, stanów – i jednobarwne glify dla akcji; rozmiary od 16 do
  48 px; ustawienie *Ikony: kolorowe / jednobarwne*; wysoki kontrast zawsze używa glifów. Nic nie jest kopiowane ze
  wzoru: jego grafika ma licencję tylko dla tamtego repozytorium.

#### Animacje

- Mały katalog animacji, każda coś znaczy: reakcja na wskazanie i naciśnięcie (83 ms), zamiana treści przycisku akcji
  (150 ms), pojawienie się komunikatu stanu (250 ms), wejście strony (200 ms), podświetlenie „spójrz tutaj” (2 s),
  szkielet ładowania. Zwykła animacja trwa najwyżej około 300 ms.
- Zasady: animacja nigdy nie opóźnia reakcji na klawiaturę i mysz; w wirtualizowanej liście nic nie animuje się poza
  pierwszym ekranem i nic przy odświeżaniu na żywo; animowane są tylko przezroczystość i położenie.
- **Ograniczenie ruchu:** program stosuje się do ustawienia Windows „Efekty animacji” i ma własne ustawienie
  *Animacje: jak w Windows / włączone / wyłączone*; testy UI i zrzuty ekranu działają z wyłączonymi animacjami.

#### Technologia odnowy

- **Decyzja właściciela** (warianty porównuje notatka projektowa): rozwijać aplikację WPF w miejscu
  i zbudować kilka małych kontrolek dla tego, czego brakuje w motywie Fluent dla WPF – wiersz stanu, przycisk akcji,
  nagłówek strony, pasek tytułu, pasek obszarów, podpowiedź przy kontrolce, kartę ustawień. Alternatywa, czyli nowa
  powłoka w WinUI 3 nad istniejącymi modelami widoków, oznaczałaby napisanie od nowa około 66 000 wierszy widoków,
  kodu aplikacji i testów UI, a Windows App SDK jest wydawany na licencji, która nie jest zatwierdzona przez OSI.
- Nowe pojęcia (stan strony, zakres operacji, nagłówek strony, obszary, indeks wyszukiwania, preferencje animacji
  i ikon) są modelami widoków i usługami w `AdMng.Presentation` bez typów WPF, testowanymi na Linuksie; widoki tylko
  je rysują.
- Nazwy elementów (`x:Name`) zostają, więc testy UI dalej znajdują swoje elementy; zrzuty ekranu w README są
  renderowane ponownie z każdym etapem.

#### Etapy odnowy

- **V1** 🟡 – wygląd: tokeny, nowe ikony w drzewie, listach, kartach i szczegółach, powierzchnie kart, reakcja na
  wskazanie, wejście strony, ustawienia ikon, animacji i tła. Bez zmiany struktury. **Zbudowane:** kolorowe ikony
  rzeczy (jednobarwne jako ustawienie i zawsze w trybie wysokiego kontrastu); odstępy, gęstość, promienie i skala
  pisma jako tokeny; okno główne jako karta paska narzędzi i trzy zaokrąglone panele; przyciski z ikoną reagujące
  na wskaźnik, dokument i panel szczegółów wchodzące przy pokazaniu, powiadomienia wsuwane i wysuwane – wszystko
  za ustawieniem *Animacje: zgodnie z systemem Windows / włączone / wyłączone*; ustawienie *Tło: zgodnie
  z motywem / jednolite*. Na kolejne etapy zostają: gęstość kontrolek i wierszy, margines strony, reakcja na
  wskazanie pozostałych przycisków.
- **V2** 🟡 – informacja zwrotna: wiersz stanu, jeden kształt każdego polecenia, przycisk akcji z anulowaniem, plakietki
  stanu, puste stany, szkielet ładowania, postęp na pasku zadań. **Zbudowane** na każdej stronie i w każdym oknie –
  postęp na pasku zadań w 18 z 41 okien, które mają na nim przycisk; okno dialogowe bez przycisku pokazuje swój postęp
  tylko w wierszu stanu. Nic z tego nie było jeszcze oglądane na ekranie.
- **V3** – szkielet strony: nagłówek strony z opisem i odnośnikiem do instrukcji, karta paska narzędzi, standardowy
  pasek listy, zwarta gęstość wszędzie.
- **V4** – powłoka: pasek tytułu z wyszukiwaniem, pasek obszarów (albo panel nawigacji), strona startowa, szczuplejsze
  menu, układ dla wąskich okien.
- **V5** – ustawienia jako karty, jeden styl okien dialogowych, podpowiedzi przy kontrolkach, „Co nowego”. **V5a** 🟡 –
  część ustawień, przesunięta przed V3 i V4: **zbudowana**, w 1.0.0 – jedno okno ustawień z jedenastoma
  kategoriami, kartami, wyszukiwaniem, znacznikami, przywracaniem, eksportem i importem, nowymi ustawieniami i tymi,
  które dotąd były tylko w pliku ([v5-settings.md](docs/dev/v5-settings.md), instrukcja
  [USTAWIENIA.md](docs/USTAWIENIA.md)); jeden styl okien dialogowych, podpowiedzi przy kontrolkach i „Co nowego” zostają
  w V5.
- **V6** – duże okna: arkusz właściwości, edytor zbiorczy, Korespondencja, przegląd kont i pozostałe (także okno
  Certyfikaty).
- **V7** – audyt: wysoki kontrast, czytnik ekranu, strona skrótów klawiszowych, ograniczenie ruchu w sesjach zdalnych,
  budżety wydajności, instrukcje.

#### Decyzje odnowy do ustalenia z zespołem

- **Ustalone (10 listopada 2026):** technologia to WPF w miejscu (bez powłoki w WinUI 3 i bez biblioteki WPF-UI);
  drzewo zostaje główną nawigacją, a obok niego jest pasek obszarów; V1 wchodzi przed R1.
- Nadal otwarte: czy klasyczny pasek menu zostaje widoczny; ikony domyślnie kolorowe czy jednobarwne; zwarta gęstość
  jako domyślna.
- Pełna lista piętnastu pytań jest w rozdziale 9 notatki projektowej.

**Kryteria ukończenia**
- Każde polecenie, każdą stronę i każdą sekcję ustawień da się znaleźć wyszukiwaniem (test przechodzi przez rejestr
  poleceń).
- Każda karta i każde okno narzędzia ma dokładnie jeden wiersz stanu, w tym samym miejscu; każdą operację dłuższą niż
  sekunda da się anulować przyciskiem, którym została uruchomiona.
- Każda strona ma opis i odnośnik do instrukcji w obu językach, a każdy odnośnik działa.
- Żadnego wpisanego na stałe koloru, rozmiaru pisma, promienia narożnika ani czasu animacji poza słownikami motywu.
- Otwarcie kontenera z 10 000 obiektów nie jest wolniejsze niż w 0.15.0; żadna animacja nie działa podczas przewijania
  ani odświeżania listy; przy wyłączonych „Efektach animacji” w Windows nic się nie porusza.
- Wszystkie testy UI i modeli widoków pozostają zielone przy niezmienionych nazwach elementów; wysoki kontrast działa
  w każdym oknie.

</details>

### Etap S – stabilizacja i gotowość do pilotażu 🟡

**Cel:** zanim przybędzie funkcji – wiarygodne testy, sprawdzenie gotowości środowiska w programie, zgłoszenia problemów
bez danych katalogu i jedna lista kontrolna pilotażu na Windows Server AD ([PILOTAZ.md](docs/PILOTAZ.md)).

<details>
<summary><b>Szczegóły etapu S</b> – testy, gotowość środowiska, zgłoś problem, pilotaż</summary>

- **Wiarygodne testy:** testy modeli widoku działają w jednym wątku interfejsu, tak jak w WPF, więc widzą tę samą
  kolejność zdarzeń co program; testy, które czasem nie przechodziły pod obciążeniem, mają usunięte przyczyny (żaden nie
  został pominięty ani powtarzany); limity czasu zastąpiono sprawdzeniem granic logicznych i liniowego wzrostu pracy.
- **Gotowość środowiska** (*Narzędzia → Sprawdź gotowość środowiska…*, także w *Pomocy* i palecie poleceń; karta na
  okno połączenia): *Szybkie* (połączenie, katalog, ten komputer) i *Pełne* (także SYSVOL, dziennik zdarzeń każdego DC,
  wskazany komputer testowy, Watchdog, Outlook). Stan: OK, ostrzeżenie, błąd albo „nie sprawdzono”; objaśnienie,
  podpowiedź i rozdział instrukcji. Nic nie jest zapisywane – prawo zapisu do `Policies` w SYSVOL wynika z listy
  uprawnień folderu. Wyniki tylko w pamięci; eksport HTML/CSV na żądanie (zawiera nazwy hostów – program o tym mówi).
- **Zgłoś problem** (*Pomoc → Zgłoś problem…*): tekst do skopiowania albo zapisania – wersja programu i systemu, sposób
  połączenia (bez nazw serwerów i kont), dostępność Outlooka, WebView2 i Watchdoga, kody wyników sprawdzenia gotowości i
  ostatnie wpisy dziennika diagnostycznego jako szablony komunikatów (bez wartości, tylko w pamięci).
- **Jedna klasyfikacja kodów** NTSTATUS i Kerberos w analizach dzienników zdarzeń i w ich opisach.
- Opis techniczny: [docs/dev/s-pilot-readiness.md](docs/dev/s-pilot-readiness.md).

**Kryteria ukończenia**
- Pełne przebiegi testów pod obciążeniem bez ani jednego przypadkowego błędu.
- Pilotaż według [PILOTAZ.md](docs/PILOTAZ.md) zaczyna się od raportu gotowości, a każde zgłoszenie ma dołączony opis z
  *Zgłoś problem…*.

</details>

### Znane ograniczenia

Stan na grudzień 2026 (wersja 0.16.1). Funkcje z kolejnych faz opisano wyżej; tu są braki i uproszczenia w tym, co już
działa.

- **Nie sprawdzone na Windows Server AD.** Testy integracyjne działają na kontrolerze Samba 4.19; pilotaż, pomiary na
  dużych katalogach, Kerberos z wymuszonym channel binding, Kosz AD z delegowanymi uprawnieniami i test „żadnych danych
  na dysku” są przed nami (fazy 1–2, 4). Dotyczy to też nowych funkcji fazy 1: VLV na OU z dziesiątkami tysięcy
  obiektów (limity serwera, np. `MaxTempTableSize`), lista DC i „dowolny zapisywalny DC w mojej lokacji” w oknie
  „Zmień kontroler domeny” (lokalizator DsGetDcName, lokacje AD) oraz zgodność siatki godzin logowania z ADUC.
- **„Zmień kontroler domeny”** – okna otwarte przed zmianą (np. właściwości) zostają przy poprzednim kontrolerze: nie
  czytają i nie zapisują, tylko informują, że trzeba je otworzyć ponownie. Zmiana przerywa operacje w tle (po
  potwierdzeniu). Gdy lokacja komputera jest nieznana (komputer spoza domeny, lokalizator DsGetDcName nie odpowiada),
  opcja „dowolny zapisywalny DC w mojej lokacji” jest niedostępna, a lista DC pochodzi tylko z katalogu. Kontrolera
  innej domeny nie da się wybrać – to wymaga nowego połączenia.
- **Sternik Watchdog na Linuksie – nie sprawdzony na kontrolerach Windows:** usługa na Linuksie przeszła testy
  instalacji na Debianie 12 i 13 i testy na laboratorium Samba, ale przekazywanie zdarzeń z prawdziwych kontrolerów (WEF
  → OpenWEC), zmiana hasła konta komputera przy wpisie odmowy dla SELF, szyfrowanie sekretów z vTPM (systemd) i treść
  GPO prawdziwej domeny potwierdzi dopiero pilotaż (lista:
  [WATCHDOG-LINUX.md, 7.4](docs/WATCHDOG-LINUX.md#74-co-pilotaż-ma-rozstrzygnąć)). Sternik AD nie ma jeszcze edytora
  retencji zdarzeń i limitu rozmiaru bazy; Exchange Online OAuth2 działa na Linuksie tylko z sekretem klienta;
  powiadomienia o zatrzymaniu usługi przez błąd konfiguracji trafiają tylko do dziennika systemowego. Szczegóły:
  [WATCHDOG.md, rozdział 9](docs/WATCHDOG.md#9-ograniczenia).
- **Kontenery dobrze znane** – domyślny kontener z `wellKnownObjects` dotyczy poleceń „Nowy” bez wskazanego kontenera
  (karta domeny, wyniki wyszukiwania, widoki); jednostki organizacyjne nie mają kontenera domyślnego. Gdy atrybutu nie da
  się odczytać, drzewo nie pokazuje znaczników, a obiekty powstają w bieżącym kontenerze (nazwy nie są zgadywane).
- **Lista wirtualna (VLV)** – kontener przełącza się na nią dopiero po 5000 wczytanych obiektach (wcześniej strumień);
  w tym trybie nie ma „Zaznacz wszystko” ani eksportu listy (do eksportu służy Znajdź albo zapisany widok), kolumn Typ i
  Lokalizacja nie da się sortować, szybki filtr działa po stronie serwera (bez ignorowania polskich znaków), a filtr
  „Zablokowane” wraca do strumienia. Odświeżenie na żywo czyta ponownie widoczne strony. Wyszukiwanie po wpisaniu działa
  po kolumnie sortowania (jak w książce telefonicznej).
- **Pola oparte o ACL** („Chroń obiekt przed przypadkowym usunięciem”, „Użytkownik nie może zmienić hasła”, „Menedżer
  może aktualizować listę członków”) są zbudowane, ale nie sprawdzono ich jeszcze na Windows Server AD; ochrona nie
  obejmuje usunięcia całego poddrzewa (plan o tym ostrzega), a jednostka utworzona w oknie *Nowy obiekt* nie jest
  chroniona automatycznie (`New-AdmOrganizationalUnit` chroni ją domyślnie)
  ([HELPDESK.md](docs/HELPDESK.md#5-opcje-uprawnień)).
- **Karta Zabezpieczenia** – tylko do odczytu: bez edycji, dostępu skutecznego, wpisów inspekcji (SACL) i nazw dla SID z
  zaufanych lasów. Zbudowana, jeszcze nie sprawdzona na Windows Server AD (zgodność wpisów z ADUC, lasy z dwiema
  domenami) i nikt jej jeszcze nie widział na ekranie ([HELPDESK.md](docs/HELPDESK.md#6-karta-zabezpieczenia)).
- **Deleguj kontrolę i przegląd delegacji** – zbudowane, jeszcze niesprawdzone na Windows Server AD (czy zadania zapisują
  to samo co ADUC i delegat może je wykonać, ile wpisów instalatora i Exchange pokaże się jako delegacje) i jeszcze
  niewidziane na ekranie; tylko jednostki organizacyjne i domena, podmiotami są użytkownicy, grupy i komputery domeny,
  bez edytora dowolnych wpisów, dostępu skutecznego i wpisów inspekcji (SACL)
  ([DELEGATION.md](docs/DELEGATION.md#6-ograniczenia-i-pilotaż)).
- **Godziny logowania** są pokazywane w czasie lokalnym komputera operatora z **bieżącym** przesunięciem względem UTC –
  tak jak w ADUC. Kontroler domeny stosuje je w UTC, więc godziny wpisane zimą (UTC+1) latem (UTC+2) wyświetlają się i
  obowiązują o godzinę później (okno podaje użyte przesunięcie). Strefy z niepełną godziną (np. UTC+5:30) są zaokrąglane
  w stronę zera do pełnej godziny. „Wszystkie godziny” zapisujemy jak ADUC (21 bajtów `FF`) – atrybut nie jest czyszczony.
- **Cofanie** działa w edytorze zbiorczym (cała paczka), w kreatorze zakładania wielu kont (wszystko, co założyło okno,
  dopóki jest otwarte) i w podglądzie planu zmian zasad grupy; pojedynczych zmian z kart właściwości i menu nie da się
  jeszcze cofnąć z dziennika sesji – można je odwrócić ręcznie, a dziennik pokazuje stare wartości.
- **Kopiowanie** – identyfikator i numer pracownika nie mają pola na kartach właściwości (jak w ADUC): kopiuje się je
  z panelu szczegółów albo z Edytora atrybutów. „Kopiuj jako…” dla wielu tysięcy obiektów czyta je ponownie z kontrolera
  (paczkami po 100) – przy bardzo dużym zaznaczeniu trwa to chwilę i nie ma wskaźnika postępu (rozłączenie sesji lub
  zmiana DC przerywa odczyt). Ctrl+C na liście obiektów kopiuje wiersze, a nie – jak wcześniej – DN; DN zaznaczonych
  obiektów kopiuje Ctrl+Shift+C. Na liście wirtualnej (VLV) kopiowane są tylko wczytane zaznaczone wiersze (wiersze
  „Ładowanie…” są pomijane, a komunikat mówi, ile ich było), a całego kontenera nie da się zaznaczyć – do tego służy
  Znajdź albo zapisany widok.
- **Historia zmian, LAPS, BitLocker i zasady haseł** – zbudowane, jeszcze nie sprawdzone na Windows Server AD i nikt
  ich jeszcze nie widział na ekranie.
  Zaszyfrowane hasła Windows LAPS nie są odszyfrowywane (program mówi, że są zaszyfrowane); hasła LAPS to atrybuty
  poufne (maskowane w dzienniku). Instrukcja: [HELPDESK.md](docs/HELPDESK.md).
- **Komputery (K1) – zdalne akcje nie sprawdzone na Windows.** CIM przez WinRM (tylko Kerberos, poświadczenia okna),
  restart z komunikatem (`Win32ShutdownTracker`), uruchamianie *Zarządzania komputerem* i *Podglądu zdarzeń* z innym
  kontem (`runas /netonly`) i reguły KB5020276 przy przygotowanych kontach potwierdzi dopiero pilotaż; odświeżanie zasad
  zalogowanych użytkowników jest do tego czasu wyłączone w ustawieniach. Usługi są tylko do odczytu (bez uruchamiania i
  zatrzymywania). Lokacja komputera jest ustalana przez DNS stacji operatora, nie kontrolera domeny. Daty końca wsparcia
  pochodzą z wbudowanego katalogu (data katalogu w oknie, własne daty w ustawieniach). Nieaktywne komputery są tylko
  raportem – nic nie jest wyłączane automatycznie.
- **Zakładanie wielu kont (F3) – nie sprawdzone na Windows Server AD.** Kreator jest sprawdzony testami na fałszywym
  katalogu, na laboratorium Samba (jedna domena w lesie) i testami UI w CI na Windows; las z kilkoma domenami (wykaz
  globalny, kontrola UPN przez Windows), reguły kont komputerów (KB5020276, KB5008102), wyczerpanie puli RID i
  zachowanie przy uprawnieniach delegowanych potwierdzi pilotaż
  ([lista](docs/ZAKLADANIE-KONT.md#12-ograniczenia-i-pilotaż)).
  Jeden kontener na przebieg; bez haseł z arkusza, skrzynek pocztowych, folderów macierzystych i flag konta przy
  tworzeniu, bez konta wzorcowego dla wielu wierszy arkusza (jedno konto kopiuje *Kopiuj…*). Excel kopiuje ukryte kolumny, ale nie wiersze ukryte filtrem, a zer wiodących
  usuniętych przez Excela nie da się wykryć. Cofnięcie obejmuje wszystko, co utworzyło okno, ale działa tylko do jego
  zamknięcia; numer licznika i unikalność nazw są tak aktualne, jak kontroler okna (replikacja).
- **Kopiowanie użytkownika, wyciąganie wartości, *Adresy e-mail…*, atrybuty Exchange karty *Adresy e-mail*, wklejona
  lista i koszyk, operacje z przewodnikiem, synchronizacja członków grupy i DNS – nie sprawdzone na Windows Server AD i
  nikt ich jeszcze nie widział na ekranie.**
  Sprawdzone testami na fałszywym katalogu (odczyt i zmiany rekordów DNS także na laboratorium Samba) i testami UI na Windows. Co potwierdzi dopiero prawdziwa domena:
  [kopiowanie użytkownika](docs/ZAKLADANIE-KONT.md#134-dane-i-ograniczenia),
  [wyciąganie wartości](docs/EXTRACT-VALUES.md#8-ograniczenia-i-pilotaż),
  [adresy e-mail](docs/E-MAIL.md#6-dane-i-ograniczenia),
  [atrybuty Exchange](docs/E-MAIL.md#7-karta-adresy-e-mail-alias-adres-docelowy-i-atrybuty-niestandardowe),
  [wklejona lista i koszyk](docs/PASTE-LIST.md#7-ograniczenia-i-pilotaż),
  [operacje z przewodnikiem](docs/WIZARDS.md#4-dane-uprawnienia-i-ograniczenia),
  [synchronizacja członków grupy](docs/GROUP-SYNC.md#7-ograniczenia-i-pilotaż),
  [DNS](docs/DNS.md#9-czego-ten-etap-nie-obejmuje) (zmiany rekordów: [rozdział 8](docs/DNS.md#8-zmiany-rekordów)).
- **Serwery DHCP (tylko odczyt) – nigdy nie próbowano ich na serwerze DHCP Windows i nikt ich jeszcze nie widział na
  ekranie.** Sprawdzone testami na fałszywym katalogu i udawanym serwerze DHCP (odczyt serwerów z autoryzacją przez LDAP
  także na laboratorium Samba) i testami interfejsu na Windows. Co potwierdzi dopiero
  prawdziwa domena:
  [DHCP](docs/DHCP.md#8-czego-ten-etap-nie-obejmuje).
- **Przypisywanie kart RFID (w 0.17.0) i wyszukiwanie właściciela karty (w 1.0.0) – nie wypróbowane z
  prawdziwym czytnikiem.** Zbudowane i sprawdzone testami na fałszywym katalogu, na laboratorium Samba i testami
  interfejsu na Windows, które symulują klawisze czytnika; wyjście i tempo klawiszy TWN4, numery wydrukowane na
  prawdziwych kartach, `serialNumber` w Windows Server AD, `uLLegPracCSN` właściciela i czas wyszukiwania w dużej
  domenie potwierdzi pilotaż ([lista](docs/KARTY.md#10-ograniczenia-i-pilotaż)). Tylko czytniki w trybie klawiatury
  (emulacja klawiatury) – czytniki PC/SC (CCID) i na porcie COM nie są czytane. Okno z kartami musi być na wierzchu;
  odczytów, które trafią do innych programów, nie da się zatrzymać. Sprawdzanie duplikatów obejmuje jeden atrybut, osoby
  (użytkowników, `inetOrgPerson`, kontakty) i jedną domenę – nie widzi komputerów, innych domen lasu, wartości, których
  konto nie może odczytać, karty zapisanej przed chwilą na innym kontrolerze domeny ani skanów drugiego okna z kartami;
  wartości z samych cyfr mogą pasować w dwóch odczytaniach (szesnastkowo i dziesiętnie), bez możliwości obejścia. Brak
  formatów Wiegand i kodu obiektu (facility code). Tylko atrybuty kart o składni tekstowej i cyfrowej (bez *Liczby
  całkowitej*, *Dużej liczby całkowitej* i *Ciągu oktetów*), jeden atrybut karty dla wszystkich domen. *Znajdź
  właściciela karty* przeszukuje jedną domenę przez jeden kontroler – bez wykazu globalnego i obiektów usuniętych – i
  znajduje tylko wartości, które konto może odczytać; skan w innym oknie jest zatrzymywany, a nie wyszukiwany, a gdy
  okno jest otwarte, zatrzymywane jest też szybkie wpisywanie zakończone klawiszem Enter w innych oknach programu
  (automatyczne wpisanie hasła przez menedżer haseł).
- **Przegląd kont (U2)** – sprawdzenia problemów (blokada, hasła, wygaśnięcia, nieaktywność, higiena haseł,
  gotowość do powiadomień) dotyczą tylko włączonych kont; „Wyłączone” i pozostałości – tylko wyłączonych (bez kont
  krytycznych systemu, np. krbtgt, Gość). „Nigdy nie logowane” używa tego samego N co „Nieaktywne” (`whenCreated`
  starsze niż N dni). „Uprzywilejowane z problemem” = `adminCount = 1` lub członkostwo (zagnieżdżone) w grupach chronionych
  bieżącej domeny (Administratorzy, operatorzy, Domain/Schema/Enterprise Admins, kontrolery domeny, Key Admins…) oraz
  blokada, wygasłe hasło lub konto, „musi zmienić”, nieaktywność, flagi higieny, stare hasło albo – dla wyłączonych –
  pozostałe członkostwa; grupy domeny głównej lasu widziane z domeny podrzędnej nie są rozpoznawane. „Widoczne w GAL”
  = niepusty `showInAddressBook` i `msExchHideFromAddressLists` różne od TRUE. Po zmianach odświeżane są tylko konta
  już widoczne w przeglądzie – konta, które dopiero stały się „problemem”, pojawią się po kolejnym *Sprawdź*. Grupa
  jako zakres obejmuje konta, dla których jest grupą podstawową, ale nie członków przez zagnieżdżoną grupę podstawową.
  Samba nie zapisuje `lastLogon` przy prostym logowaniu LDAP; FGPP i „nigdy nie logowane” sprawdzono tylko testami na
  fałszywym DC (laboratorium wymagałoby PSO poza własną OU i starego `whenCreated`).
- **Uprawnienia kont (U4)** – sprawdzone tylko testami na fałszywym kontrolerze i na laboratorium Samba, nie na Windows
  Server AD: domyślne ACL świeżej domeny Windows różnią się od Samby (możliwe fałszywe ustalenia delegowań), do
  potwierdzenia są też Exchange, LAPS i komputery dołączone w ramach `ms-DS-MachineAccountQuota`, a czytnik SYSVOL dla
  Windows nie był jeszcze uruchomiony. Delegowania w ACL (U4b): odmowy (deny) nie są oceniane, nie są czytane kontenery
  inne niż `CN=Users` / `CN=Computers` (np. `CN=Managed Service Accounts`, `CN=System`), partycja konfiguracji poza
  kontenerami PKI (czytanymi od P1; lokacje nie) ani partycje stref DNS (w planie ścieżki N), właściciele zwykłych
  użytkowników, grup i komputerów nie są pokazywani, edycja GPO jest oceniana po ACL obiektu GPO w AD (nie po
  uprawnieniach plików w SYSVOL), deskryptor, którego nie da się odczytać, jest pomijany bez komunikatu; pojedyncze
  konta i grupy tylko z *Głębokim skanowaniem*. Uprawnienia lokalne z GPO (U4c): filtry WMI i określanie elementów
  docelowych nie są oceniane (ustalenia „warunkowe”), lokacje komputerów członkowskich też nie; lokalne konta i grupy
  samych komputerów są poza zasięgiem (tylko to, co nadają GPO); SYSVOL tylko na Windows. Z domeny podrzędnej nie są
  widoczne Enterprise / Schema Admins domeny głównej lasu.
- **Wiadomości do użytkowników (U1)** – wysyła Sternik AD bezpośrednio przez SMTP, usługa Watchdog (U1b: kolejka,
  sekrety po stronie usługi, OAuth2 Exchange Online) albo – od U5 – klasyczny Outlook operatora; XOAUTH2 w wysyłce
  bezpośredniej nie jest obsługiwany – bez Watchdoga dla Exchange Online zostaje przekaźnik, konto z włączonym SMTP AUTH
  albo Outlook. Przez Watchdoga usługa nie zna listy
  dozwolonych domen łączy Sternika AD (sprawdza ją Sternik AD), a wiadomość „w kolejce usługi” raport pokazuje jako
  przyjętą – ostateczny wynik jest w dzienniku wysyłek Watchdoga. Hasło SMTP trzeba wpisać raz na
  sesję (nie jest zapisywane). Limit tempa i dobowy limit odbiorców liczy tylko ta instancja Sternika AD (w pamięci,
  od uruchomienia) – inne komputery i skrzynka nadawcy w innych programach nie są wliczane. Pola `{$input:…}` mają jedną
  wartość dla wszystkich odbiorców. Treść HTML wkleja się z Outlooka, Worda lub przeglądarki albo edytuje jako źródło
  HTML (bez edytora wizualnego); podgląd renderowany (WebView2) wymaga środowiska WebView2 Runtime – bez niego widać
  źródło HTML. Wiadomości mają stałą stopkę i nie mają załączników (obrazy osadzone w treści nie są załącznikami).
  Uwierzytelnianie bieżącym kontem
  Windows sprawdzono tylko testem negocjacji mechanizmów (bez Exchange).
- **Korespondencja (U5) – nie sprawdzona z prawdziwym Outlookiem.** Silnik Outlooka jest testowany na fałszywym modelu
  obiektowym (CI nie ma Outlooka); połączenie z prawdziwym Outlookiem, zwalnianie obiektów COM, zabezpieczenie Outlooka
  przed programami, *W imieniu*, dostarczenie o wskazanej porze, przyciski głosowania i ich odczyt (filtr daty
  *Elementów wysłanych*), edytor na Windows i wartości `msExchRecipientTypeDetails` w środowisku hybrydowym potwierdzi
  dopiero pilotaż ([lista](docs/KORESPONDENCJA.md#14-lista-kontrolna-pilotażu)). Działa tylko klasyczny Outlook (nie
  „nowy Outlook” ani Outlook w przeglądarce) na tym samym poziomie uprawnień co Sternik AD. Lista odbiorców nie jest
  zapisywana (po przerwaniu wczytuje się plik ponownie, a dziennik „już wysłane” pomija wysłane adresy); dziennik zna
  tylko skróty adresów, jest osobny dla każdego użytkownika Windows i nie przejmuje dziennika `wyslane.csv`
  Korespondencji WPiA. Lista *Nie wysyłać* i załączniki nie są zapamiętywane. W trybie UDW pola kolumn są puste (jedna
  wiadomość dla wszystkich). *Odpowiedzi* czytają tylko *Elementy wysłane* domyślnej skrzynki profilu, a głosy zlicza
  Outlook nadawcy. Zapytanie do właścicieli skrzynek dopasowuje osoby po imieniu i nazwisku zapisanym na koncie
  skrzynki – bez tych danych (albo bez schematu Exchange i pełnomocnictw) wynik wymaga ręcznego przeglądu; *Ostatnie
  logowanie* konta skrzynki nie mówi, czy skrzynka jest używana. Do dziennika „już wysłane” zapisują po kolei tylko okna
  jednego programu; dwa osobno uruchomione programy Sternik AD, które wysyłają w tej samej chwili, czekają na siebie
  tylko przez blokadę pliku dziennika – najwyżej 15 s, potem wysyłka zgłasza błąd zapisu.
- **Wiele połączeń i porównanie obiektów** – okno modalne jednego połączenia (potwierdzenie, *Resetuj hasło*, *Nowy
  obiekt*, ustawienia) na chwilę blokuje wszystkie okna programu (jeden wątek interfejsu); dwa okna tej samej domeny
  nie widzą natychmiast swoich zmian (pomaga odświeżanie na żywo albo F5), jak dwie konsole ADUC. Porównanie jest tylko
  do odczytu (poza kreatorem *Kopiuj członkostwa*, który uruchamia operator) i zestawia dwa obiekty z **różnych** okien
  albo dwa z jednego (*Porównaj…*); brak wartości i brak prawa do jej odczytu wyglądają tak samo
  („brak wartości (lub brak prawa odczytu)”). Członkostwo obejmuje tylko grupy z domeny danej strony – bez grup innych
  domen lasu i bez członkostw przez obce podmioty zabezpieczeń (członkowie-FSP są tylko liczeni); listy grup i członków
  są obcinane do 5000 pozycji na stronę, a członkostwo zagnieżdżone (`LDAP_MATCHING_RULE_IN_CHAIN`) w dużych domenach
  może trwać kilka sekund. Laboratorium ma jedną domenę: dwa konta i dwie niezależne sesje sprawdzono na Sambie, inną
  domenę (DN bez sufiksu domeny, dopasowanie grup po RID w różnych językach) – tylko testami na fałszywych katalogach.
  Okna WPF (oba okna połączeń, okno porównania, zrzuty 20 i 21) sprawdza wyłącznie CI na Windows. *Przegląd kont* i
  *Zapisane filtry* są osobne w każdym oknie połączenia, ale zapisane filtry i ustawienia zakładki *Uprawnienia* są
  wspólne: zmiana w jednym oknie przebudowuje listy ustawień zakładki w pozostałych (ostatni zapis wygrywa, gdy dwa
  okna zmieniają to samo pole jednocześnie).
- **Zasady grupy (K2)** – sprawdzone na fałszywym katalogu i na laboratorium Samba 4.19 (SYSVOL przez `smbclient`);
  zapis SYSVOL na Windows, okna WPF i zrzut 23 sprawdza tylko CI na Windows. Zgodność kopii zapasowych z GPMC w obie
  strony, maski poziomów uprawnień GPMC, format zapytań filtrów WMI i działanie GPO utworzonego w programie Sternik AD
  na kliencie (`gpresult /h`) potwierdzi pilotaż. Zmiany GPO idą na kontroler okna – gdy nie jest nim emulator PDC,
  karty ostrzegają (przełączenie tylko ręczne). Uprawnienia operatora nie są sprawdzane z góry (brak prawa = błąd
  w wynikach podglądu, pliki SYSVOL wracają do stanu sprzed zmiany). Ustawienia zabezpieczeń edytuje karta K4 (bez
  zapory, uprawnień plików i rejestru oraz pozostałych preferencji); brak tabel migracji, kopiowania między domenami,
  GPO wzorcowych, porównania z GPO innego okna i próby filtru WMI na komputerze. Szczegóły:
  [ZASADY-GRUPY.md, rozdział 15](docs/ZASADY-GRUPY.md#15-ograniczenia-i-pilotaż).
- **Wyszukiwanie, kopiowanie ustawień i porządki w GPO (K7)** – sprawdzone na fałszywym katalogu; okna i zrzuty 34 i 35
  tylko w CI na Windows, na prawdziwej domenie Windows – pilotaż. Kopiowanie i scalanie odmawiają ustawień, których
  program nie zapisuje (hasła GPP – MS14-025, skrypty, uprawnienia plików i rejestru, opcje inspekcji, komentarze,
  ustawienia w katalogu); brak kopiowania do nowego GPO i między domenami.
- **Szablony administracyjne (K3)** – sprawdzone na fałszywym katalogu i syntetycznych szablonach; pobieranie szablonów
  Edge, Chrome i Firefox – na odpowiedziach przygotowanych według formatów producentów (bez dostępu do ich serwerów w
  testach), rozpakowywanie MSI, EXE i CAB oraz sprawdzanie podpisu działa tylko w Windows. Zgodność `Registry.pol` z
  plikiem edytora Microsoftu i działanie na kliencie potwierdzi pilotaż. Brak komentarzy do ustawień, filtrów według
  platformy i słów kluczowych oraz starych szablonów ADM.
- **Usługi certyfikatów (P1) – nie sprawdzone na Windows Server AD z AD CS.** Przegląd jest tylko do odczytu i czyta
  wyłącznie LDAP: prawo *Rejestruj* na samym urzędzie jest zakładane (*Użytkownicy uwierzytelnieni*), a konfiguracja
  urzędu (ESC6, ESC7, ESC8, ESC11, ESC16), jego poprawki (ESC15), wymuszanie silnego mapowania na DC (ESC10) i magazyn
  certyfikatów KDC pozostają nieznane do P4b; OCSP – tylko osiągalność; zdarzenia KDC – P5. Z okna domeny podrzędnej
  komputery urzędów z domeny głównej i podmioty innych domen lasu nie są rozpoznawane (liczba kont nieznana). Samba
  nie ma AD CS, więc wszystko poza sondą LDAPS sprawdzono na fałszywym katalogu; okna i zrzuty 36–39 – tylko CI na
  Windows; zgodność z `pkiview.msc`, `certtmpl.msc`, Certipy i Locksmith potwierdzi pilotaż
  ([lista](docs/CERTYFIKATY.md#11-ograniczenia-i-pilotaż)).
- **Dzienniki zdarzeń (E1, E2 i część E3) – nie sprawdzone na Windows Server AD.** Sprawdzone testami na fałszywych
  dziennikach i testami interfejsu na Windows; testy karty gotowości na utwardzenie są napisane, ale jeszcze nie
  uruchomione. Odczyt z prawdziwych komputerów przez RPC i z plików `.evtx`, rejestrowane formaty, od których zależą
  historia i gotowość na utwardzenie (nowsze pola 4768 i 4769, kolejność wartości w 2886–2889), oraz zgodność z
  LockoutStatus, EventCombMT i Podglądem zdarzeń potwierdzi pilotaż. Logowaniami na komputerze nie odczytano jeszcze
  żadnego komputera z Windows; pilotaż musi potwierdzić rejestrowane pola i
  uprawnienia do dziennika pulpitu zdalnego. Odczyt działa tylko przez RPC (WinRM później);
  powiązanie kanału LDAP, NTLM/Operational, zdarzenia KDC, dzienniki serwerów członkowskich i zdrowie DC – w kolejnych
  etapach ([DZIENNIKI-ZDARZEN.md, rozdział 10](docs/DZIENNIKI-ZDARZEN.md#10-ograniczenia-i-pilotaż)).
- **Okno PowerShell (R1 i części R2) – nikt go jeszcze nie oglądał na ekranie.** Silnik, polecenia i okno
  sprawdzają testy automatyczne na Linuksie i Windows, także nowych obiektów i wygenerowanych haseł. Kolorowany tekst, listę uzupełnień, panel oczekującego planu i hasła w podglądzie, czytnik ekranu,
  prawdziwe rejestrowanie z zasad grupy, WDAC/AppLocker i prawdziwy Windows Server AD (ustawianie haseł przez LDAPS i
  podpisywane LDAP, zasady haseł i prawa do tworzenia na DC) sprawdzi pilotaż. Nadal brakuje części R2 oraz modułów RSAT (R3). PowerShell 7.6 powiększa `AdMng.exe` o około 38 MB
  ([POWERSHELL.md, rozdział 13](docs/POWERSHELL.md#13-ograniczenia-i-pilotaż)).
- **Odnowa interfejsu (V1, V2) – sprawdzona testami, nie na oko.** Wiersza stanu, przycisków akcji, plakietek, pustych
  list, animacji, tła Mica, wysokiego kontrastu i postępu na pasku zadań nikt jeszcze nie oglądał na ekranie ani nie
  słuchał z czytnikiem ekranu ([PILOTAZ.md, 3.8](docs/PILOTAZ.md#38-odnowa-interfejsu-v1-v2-v5a)). Zatrzymanie kończy
  obiekt, który trwa, ale nie całą akcję złożoną z kilku obiektów: nowy GPO zatrzymany między częściami zostaje i trzeba
  go cofnąć planem cofnięcia. Wykonanie pozostawione w tle traci okno – a z nim wyniki, *Ponów nieudane* i *Cofnij*;
  zmiany są w dzienniku sesji.
- **Okno ustawień (V5a, w 1.0.0) – sprawdzone testami, nie na oko.** Jedenastu stron, znaczników i
  wyróżnienia znalezionej karty nikt jeszcze nie oglądał w motywie jasnym, ciemnym i wysokiego kontrastu ani przy
  1366 × 768 i skalowaniu 125 %, ani nie słuchał z czytnikiem ekranu
  ([PILOTAZ.md, I9](docs/PILOTAZ.md#38-odnowa-interfejsu-v1-v2-v5a)). Rozdział przewodnika w nagłówku strony jest
  tekstem, nie łączem (przewodniki nie są dołączane do programu); okno zostaje modalne; starsza wersja, która zapisze
  swoje ustawienia, przywraca nowe ustawienia do wartości domyślnych
  ([USTAWIENIA.md, rozdział 16](docs/USTAWIENIA.md#16-ograniczenia-i-pilotaż)).
- **Filtr „Puste grupy”** sprawdza atrybut `member` i pomija domyślne grupy podstawowe domeny (Domain Users, Domain
  Guests, Domain Computers, Domain Controllers, Read-only Domain Controllers – po SID domeny); własna grupa, która jest
  grupą podstawową (`primaryGroupID`) części kont i nie ma innych członków, nadal może być pokazywana jako pusta.

### Pokrycie według typów obiektów

<details>
<summary><b>Tabela: która funkcja w której fazie</b> dla użytkowników, komputerów, grup, kontaktów i OU</summary>

| Funkcja | Użytkownicy | Komputery | Grupy | Kontakty | OU |
|---|---|---|---|---|---|
| Lista, wyszukiwanie, właściwości | F1 | F1 | F1 | F1 | F1 |
| Edycja pól, Edytor atrybutów | F1 | F1 | F1 | F1 | F1 |
| Tworzenie | F1 (formularz), F3 (kreator wielu kont: Excel, CSV, `.xlsx`, profile) | F1, F3 | F1, F3 | F1, F3 | F1 |
| Akcje konta (reset, odblokuj, włącz/wyłącz) | F1 | F1 (włącz/wyłącz), K1 (*Resetuj konto*) | – | – | – |
| Edycja zbiorcza atrybutów | F2 | F2 | F2 | F2 | F2 |
| Członkostwo zbiorczo | F2 | F2 | F2 (zagnieżdżanie) | F2 | – |
| Import CSV (aktualizacja / tworzenie) | F2 / F3 | F2 / F3 | F2 / F3 | F2 / F3 | – |
| Poczta / Exchange | F1 (karta), F3 (pełna) | – | F3 | F1, F3 | – |
| Przypisywanie kart RFID | F3 | – | – | – | – |
| Wyszukiwanie właściciela karty | F3 | – | – | F3 | – |
| Kosz AD | F4 | F4 | F4 | F4 | F4 (poddrzewo) |
| LAPS, BitLocker | – | F5 | – | – | – |
| Delegacja, ACL | F5–F6 | F5–F6 | F5–F6 | F5–F6 | F6 |
| Przegląd stanu kont | U | – | – | – | – |
| Uprawnienia kont | U4 | U4 (na żądanie: komputery i gMSA) | – | – | – |
| Wiadomości e-mail do użytkowników | U | – | U (członkowie jako odbiorcy) | – | – |
| Korespondencja przez Outlooka | U5 | – | U5 (członkowie jako odbiorcy) | U5 | – |
| Zapytania do właścicieli skrzynek | U5 (skrzynki i ich właściciele) | – | – | – | U5 (zakres) |
| Inwentarz, raporty, zdalne akcje | – | K1 | – | – | – |
| Zasady grupy: co dostanie, połączenia, dziedziczenie | K5 (*Co dostanie użytkownik…*) | K5 (*Co dostanie komputer…*) | – | – | K2 (połączenia, blokowanie dziedziczenia), K5 (nowe konta w kontenerze) |
| Certyfikaty na kontach (*Opublikowane certyfikaty*, *Mapowania nazw*, *Poświadczenia kluczy*) | P1 (odczyt), P3 (zmiany) | P1 (odczyt), P3 (zmiany) | – | P1 (*Opublikowane certyfikaty*) | – |
| Certyfikaty do podpisu dla wielu osób (*Wystaw certyfikaty…*) | P2a + P4a | – | P2a + P4a (członkowie) | – | P2a + P4a (konta w OU) |

</details>

### Decyzje do podjęcia z zespołem

<details>
<summary><b>Najważniejsze pytania</b> dla kolejnych faz</summary>

Pełna lista pytań: [RESEARCH.md](docs/RESEARCH.md#11-pytania-otwarte-do-zespołu). Najważniejsze dla kolejnych faz:

1. **Skala i topologia:** liczba domen/lasów i zaufań, liczba obiektów, największe OU i grupa (wpływa na próg listy
   wirtualnej VLV i priorytet wielu domen).
2. **Granica „brak danych lokalnych”:** czy dopuszczalne są: zapisane widoki z DN (zakładamy, że tak), eksporty CSV na
   żądanie (zakładamy, że tak), dziennik zmian ze starymi/nowymi wartościami w pliku lub w Dzienniku zdarzeń (domyślnie
   tylko w pamięci), eksport dziennika cofania.
3. **Konfiguracja bezpieczeństwa domen:** LDAPS na DC, wymuszone podpisywanie/channel binding, ograniczenia NTLM, model
   warstwowy/PAW, Protected Users.
4. **Edycja zbiorcza:** najczęstsze operacje i typowy rozmiar paczki, progi potwierdzeń, potrzeba zatwierdzania przez drugą osobę.
5. **Konwencje nazewnicze:** wzorzec `sAMAccountName`/UPN/mail, sufiksy UPN, zasady dla nazwisk dwuczłonowych i duplikatów,
   różnice między OU.
6. **Źródło danych CSV** (system kadrowy?): format, kodowanie, unikalność `employeeID`.
7. **Exchange:** lokalny, hybrydowy czy tylko Entra/Exchange Online; czy zmiany adresów mają iść przez AD.
8. **Używane rzadkie karty ADUC** (RDS, Dial-in) – decyduje o zakresie fazy 6; certyfikaty – ścieżka P.
9. **Wiadomości do użytkowników (ścieżka U):** wysyłka przez usługę Watchdog (zalecane) czy bezpośrednio ze Sternika AD;
   skrzynka nadawcy (np. współdzielona skrzynka helpdesku) i adres odpowiedzi; kto może wysyłać i do ilu osób naraz;
   treść i stopka szablonów zaakceptowane przez bezpieczeństwo (ochrona przed phishingiem) i IOD (RODO); czy kopie
   zostają w Elementach wysłanych; czy automatyczne przypomnienia mają zastąpić obecne skrypty i z jakimi progami.
10. **Dzienniki zdarzeń (ścieżka E):** odczyt przez RPC (dodatkowa reguła zapory) czy także przez WinRM; domyślny
   przedział czasu i limit zdarzeń w pamięci; czy wyszukiwanie zdarzeń konkretnej osoby wymaga podania powodu (RODO,
   IOD); osobna grupa *Czytelnicy dziennika zdarzeń* na DC traktowana jak Tier 0.
11. **DNS i DHCP (ścieżka N):** odczyt i zmiany na serwerach przez WinRM/CIM czy RPC (MS-DNSP, MS-DHCPM); rekordy w
   strefach AD zapisywane przez LDAP czy przez serwer DNS; kto może przeglądać dzierżawy DHCP (adresy MAC, nazwy
   hostów) i czy wymaga to podania powodu; czy zawężać domyślne prawo tworzenia rekordów w strefach dla
   *Użytkowników uwierzytelnionych*.
12. **Okno PowerShell (ścieżka R):** dla R1 rozstrzygnął właściciel ([ADR-0010](docs/adr/0010-okno-powershell-osadzony-silnik.md):
   osadzony silnik, domyślnie ConstrainedLanguage z przełącznikiem trybu zaufanego, moduły tylko z listy, która w R1 jest
   pusta); dla R3 otwarte: które polecenia zapisu RSAT tłumaczyć na plan zmian, poświadczenia okna dla modułu
   `ActiveDirectory` oraz zasady transkrypcji i rejestrowania PowerShell z GPO na stacjach administratorów (zapisują też
   dane katalogu).

</details>

## 🚀 Pobierz i uruchom

**Wymagania**

- Windows 10 22H2 / Windows 11 / Windows Server 2019+ (stacja w domenie lub z dostępem sieciowym do DC).
- Do uruchomienia wersji self-contained nie jest potrzebny .NET ani RSAT.
- Podgląd renderowany wiadomości korzysta z Microsoft Edge WebView2 Runtime (jest w Windows 11 i aktualnym Windows 10,
  na Windows Server 2019 i 2022 często go nie ma); bez niego okno pokazuje źródło HTML.
- Okno *Korespondencja* (U5) i wysyłka wiadomości do użytkowników przez Outlooka wymagają **klasycznego Outlooka**
  (Microsoft 365 Apps albo Office 2016+) z profilem pocztowym na tym samym komputerze, uruchomionego na tym samym
  poziomie uprawnień co Sternik AD (oba bez *Uruchom jako administrator*) – zob. [KORESPONDENCJA.md](docs/KORESPONDENCJA.md#1-wymagania).
- Przypisywanie kart RFID wymaga czytnika kart w trybie klawiatury (emulacja klawiatury), np. Elatec TWN4 MultiTech –
  zob. [KARTY.md](docs/KARTY.md#2-czytnik); wyszukiwanie właściciela karty działa z takim czytnikiem
  albo z numerem wpisanym ręcznie.
- Do budowania: .NET SDK 10.0.

**Gotowa wersja**

Wydania są w zakładce **Releases** repozytorium: archiwum `AdMng-<wersja>-win-x64.zip` (win-x64, self-contained – bez
instalacji, .NET i RSAT) z `AdMng.exe`, jego bibliotekami natywnymi (WPF `*_cor3.dll`, `WebView2Loader.dll`,
`microsoft.management.infrastructure.native.unmanaged.dll`), dwoma plikami okna PowerShell (`powershell.config.json`,
`AdMng.PowerShell.dll-Help.xml`) oraz plikami `LICENSE` i `NOTICE`; obok sumy SHA-256 i – przy dużych wydaniach – zrzuty
ekranu.
Rozpakuj całe archiwum do jednego folderu i uruchom `AdMng.exe`.

> [!NOTE]
> Plik nie jest jeszcze podpisany (podpis i MSI – faza 7), więc SmartScreen lub AppLocker/WDAC mogą go zablokować.
> Podpisywanie przygotowujemy z SignPath Foundation – zob. [Code signing policy](#-code-signing-policy).

Wersje rozwojowe między wydaniami: każdy przebieg CI publikuje artefakt **AdMng-win-x64** (zakładka **Actions** →
workflow **CI** → najnowszy zielony przebieg → *Artifacts*; przechowywany 14 dni).

**Pierwsze uruchomienie:** okno połączenia podpowiada domenę komputera i listę kontrolerów; wybierz bieżące konto
Windows albo podaj inne poświadczenia (`DOMENA\login` lub UPN) i tryb zabezpieczenia połączenia (domyślnie Kerberos
z podpisywaniem i szyfrowaniem). Profil połączenia można zapisać – bez hasła.

**Druga domena albo inne konto w tym samym czasie:** *Plik → Nowe połączenie w nowym oknie…* (Ctrl+Shift+N; także w
palecie poleceń Ctrl+K i w plakietce połączenia w prawym górnym rogu) otwiera okno połączenia dla nowego okna głównego.
Wybierz profil albo wpisz domenę (np. `fabrikam.test`), konto i hasło – hasło wpisuje się w każdym oknie osobno i nie
jest przekazywane między oknami. W polu **Kolor okna** można wybrać kolor paska i plakietki (domyślnie automatyczny z
nazwy domeny); zapisany profil pamięta go. Każde okno pracuje tylko w swojej domenie: tytuł zaczyna się od domeny i
konta (`fabrikam.test – FABRIKAM\anna.zielinska – …`), okna właściwości, edytor zbiorczy i inne narzędzia otwarte z
okna mają jego pasek i nagłówek, okna dialogowe pokazują „Domena: …”, a potwierdzenia usuwania, przenoszenia, resetu
haseł czy wysyłki wiadomości nazywają domenę w treści. Między oknami przełączasz plakietką połączenia, paletą
(„Przejdź do okna: …”) albo paskiem zadań. *Plik → Zamknij okno* (Alt+F4) rozłącza tylko to okno (pyta o trwające
operacje w jego domenie); program kończy się po zamknięciu ostatniego okna albo przez *Plik → Zakończ program*.
Ustawienia, profile, zapisane widoki i język są wspólne dla wszystkich okien; przypięte i ostatnio otwierane kontenery
każde okno pokazuje tylko ze swojej domeny. Okna dialogowe są modalne dla całego programu (blokują na chwilę także
pozostałe okna). Szczegóły: [docs/dev/multi-window.md](docs/dev/multi-window.md).

**Sternik Watchdog** (od wersji 0.3.0 – serwer Debian 12 lub 13, amd64) jest w tym samym wydaniu jako pakiety
`admng-watchdog_<wersja>-1_amd64.deb` (jeden dla obu wersji Debiana) i `admng-openwec_…-deb12_amd64.deb` /
`admng-openwec_…-deb13_amd64.deb` (odbiornik zdarzeń z kontrolerów, GPL-3.0 – jego źródła są dołączone jako
`admng-openwec-…-source.tar.xz`), a między wydaniami jako artefakty CI **admng-watchdog-deb** i
**admng-openwec-deb12/13**. Usługa wymaga ASP.NET Core Runtime ≥ 10.0.13 z repozytorium packages.microsoft.com.
Instalacja krok po kroku (konto usługi i keytab, uprawnienia, inspekcja, WEF, certyfikat, pilotaż):
[docs/WATCHDOG-LINUX.md](docs/WATCHDOG-LINUX.md). Usługa Windows (archiwum `AdMng-Watchdog-0.2.0-win-x64.zip`) jest
tylko w wydaniu 0.2.0 i nie będzie rozwijana.

Nazwy plików i pakietów używają identyfikatora AdMng: program to `AdMng.exe` w archiwum `AdMng-<wersja>-win-x64.zip`,
a pakiety usługi Sternik Watchdog to `admng-…`.

<details>
<summary><b>Jak powstaje wydanie</b></summary>

Wydanie tworzy workflow `.github/workflows/release.yml`, gdy na gałąź wydań trafi nowy opis
`docs/releases/v<wersja>.md` (pierwsza linia może wskazać commit: `<!-- release-commit: <sha> -->`) albo gdy zostanie
wypchnięty tag `v<wersja>`. Workflow buduje i testuje wskazany commit na Windows (Sternik AD; zrzuty ekranu tylko przy dużym
wydaniu `X.0.0` albo gdy opis zawiera `<!-- screenshots -->`) i na Linuksie (pakiety Debian Watchdoga i OpenWEC z testem instalacji na Debianie 12 i 13), tworzy tag oraz wydanie
z archiwum aplikacji, pakietami, źródłami OpenWEC, zrzutami ekranu (jeśli są) i sumami SHA-256; późniejsza zmiana opisu
aktualizuje tylko opis wydania.

</details>

## 🔧 Budowanie i testy

```powershell
dotnet build AdMng.slnx
dotnet run --project src/AdMng.App
# wersja jednoplikowa:
dotnet publish src/AdMng.App -c Release -r win-x64 --self-contained -p:PublishSingleFile=true -o publish
# szybki test uruchomienia wszystkich okien bez połączenia z AD:
publish\AdMng.exe --smoke-test
```

Testy:

```bash
dotnet test tests/AdMng.Core.Tests
dotnet test tests/AdMng.Presentation.Tests
# wiadomości do użytkowników (U1): MIME i transport SMTP na serwerach w procesie, a z Mailpit także test integracyjny
tools/testlab/watchdog/start-mailpit.sh
ADMNG_TEST_SMTP_HOST=127.0.0.1 ADMNG_TEST_SMTP_PORT=1025 ADMNG_TEST_MAILPIT_API=http://127.0.0.1:8025 dotnet test tests/AdMng.Mail.Tests
# testy integracyjne na laboratorium Samba AD DC – zob. tools/testlab/README.md
```

Rozwiązanie buduje się także na Linuksie (aplikacja WPF jest tam tylko kompilowana); testy jednostkowe i integracyjne
działają na obu systemach.

<details>
<summary><b>Sternik Watchdog</b> – testy, laboratorium i test dymny usługi</summary>

Każdy projekt testów osobnym wywołaniem `dotnet test`:

```bash
dotnet test tests/AdMng.Watchdog.Core.Tests        # silnik: wykrywanie, atrybucja, reguły, powiadomienia, formatery
dotnet test tests/AdMng.Watchdog.Service.Tests     # usługa w procesie: API, SQLite, transporty, hosting
dotnet test tests/AdMng.Watchdog.IntegrationTests  # laboratorium Samba + Mailpit (zob. tools/testlab/watchdog/README.md)
# usługa przeciw laboratorium (Mailpit, odbiornik webhooków, scenariusz zmian):
tools/testlab/watchdog/run-watchdog-lab.sh --reset --background
tools/testlab/watchdog/configure-lab.sh --test
tools/testlab/watchdog/lab-scenario.sh --verify
```

Pakiety Debiana (na Linuksie; wersja z `VersionPrefix`) i test instalacji jak w CI:

```bash
tools/packaging/build-deb.sh --output artifacts/deb                 # admng-watchdog_<wersja>-1_amd64.deb
# admng-openwec – w obrazie rust:slim-trixie (Debian 13) albo rust:slim-bookworm (12):
tools/packaging/build-openwec-deb.sh --release 13 --output artifacts/deb --source-tarball
docker run --rm --cap-add=NET_ADMIN -v "$PWD:/src:ro" debian:13 bash /src/tools/packaging/test-deb-install.sh \
    /src/artifacts/deb/admng-watchdog_<wersja>-1_amd64.deb /src/packaging/admng-watchdog /src/artifacts/deb/admng-openwec_<wersja>~deb13_amd64.deb
```

</details>

<details>
<summary><b>Testy UI</b> – tylko Windows</summary>

```powershell
$env:ADMNG_UI_TESTS = "1"; dotnet test tests/AdMng.App.UiTests
```

</details>

#### Zrzuty ekranu z CI

Zrzuty ekranu (angielski interfejs na przykładowej firmie z testów, PNG + `manifest.json` z opisami) nie powstają już
przy każdym pushu, żeby repozytorium i miejsce na artefakty CI nie rosły. Powstają:

- przy dużych wydaniach (`X.0.0`) i wydaniach, których opis zawiera `<!-- screenshots -->` – dołączone do wydania;
- na żądanie: **Actions** → **CI** → **Run workflow** z zaznaczonym *Render the screenshots* (język interfejsu:
  domyślnie angielski albo polski) – jako artefakt `screenshots` tego przebiegu (przechowywany 7 dni). Z zaznaczonym
  *Also commit the README pictures* przebieg commituje też obrazki tej strony do `docs/assets/screenshots` na tej
  gałęzi, skompresowane bezstratnie.

Lokalnie (Windows): `$env:ADMNG_SCREENSHOTS_DIR = "$PWD\zrzuty"; dotnet test tests/AdMng.App.UiTests --filter "FullyQualifiedName~ScreenshotTests"`.

## 📚 Dokumentacja

| Dokument | O czym |
|---|---|
| 🎯 [Cele](docs/CELE.md) | do czego służy Sternik AD i dla kogo, cele produktu i ich miary, zasady, od których nie ma wyjątków, czym nie jest, gdzie jesteśmy, cele najbliższych wydań i cele po wersji 1.0 (propozycje) |
| 🏗 [Architektura](docs/ARCHITECTURE.md) | warstwy, sesja katalogu, potok zmian, interfejs, bezpieczeństwo, Sternik Watchdog, testy |
| 📐 [Decyzje architektoniczne (ADR)](docs/adr/) | dlaczego WPF .NET 10, S.DS.P, brak lokalnych danych, jeden potok zmian, sesja przypięta do DC … |
| 🔬 [Wyniki analizy](docs/RESEARCH.md) | `dsa.msc`, ADAC, produkty konkurencyjne, techniki LDAP |
| 🛡 [Sternik Watchdog](docs/WATCHDOG.md) | funkcje i konfiguracja usługi monitorującej |
| 🐧 [Sternik Watchdog na Linuksie](docs/WATCHDOG-LINUX.md) | wdrożenie krok po kroku: AD, kontrolery, serwer Debian, pakiety, pilotaż, wycofanie |
| 👥 [Zakładanie wielu kont](docs/ZAKLADANIE-KONT.md) | kreator *Wiele kont…*: wklejanie z Excela, CSV i `.xlsx`, rozpoznawanie kolumn, reguły nazw i licznik (kd201…), UPN i adresy, hasła początkowe, sprawdzenie, plan zmian, wyniki, cofnięcie, prywatność, pilotaż; *Kopiuj…* dla jednego istniejącego konta |
| 📤 [Wyciąganie wartości](docs/EXTRACT-VALUES.md) | okno *Wyciągnij wartości*: źródła, typy obiektów i warunki, kolumny, formaty z podglądem na żywo, kopiowanie i zapis do pliku, przepisy, prywatność, ograniczenia i pilotaż |
| 📊 [Raporty](docs/REPORTS.md) | okna *Duże grupy*, *Liczba obiektów w OU* i *Członkostwo wielu użytkowników*: otwieranie, zakres, użytkownicy z zaznaczenia, koszyka lub wklejonej listy, filtry, liczenie członków zagnieżdżonych, macierz i ścieżki, przejście do edycji zbiorczej i koszyka, eksport CSV, prywatność, ograniczenia i pilotaż |
| ⚖ [Porównywanie obiektów i OU](docs/COMPARE.md) | *Porównaj…* na dwóch obiektach (atrybuty, członkostwo, członkowie, kreator *Kopiuj członkostwa*) i *Porównaj OU…* (dopasowanie, porównywane atrybuty, stany, kopiowanie i eksport CSV, wynik niepełny), prywatność, ograniczenia i pilotaż |
| 🗂 [Zapisane zapytania](docs/SAVED-QUERIES.md) | węzeł *Zapisane zapytania* w drzewie: foldery i zapytania, pliki JSON (widoki), import i eksport XML (formatu XML jeszcze nie sprawdzono z `dsa.msc`), prywatność, ograniczenia i pilotaż |
| 📧 [Adresy e-mail](docs/E-MAIL.md) | okno *Adresy e-mail*: odbiorcy z zaznaczenia, jednostki organizacyjnej albo grupy z uwagami, działania dla wielu naraz, sprawdzenie w całym lesie, plan zmian i cofnięcie, Exchange i Microsoft 365, ograniczenia i pilotaż; atrybuty Exchange na karcie *Adresy e-mail* |
| 🪄 [Operacje z przewodnikiem](docs/WIZARDS.md) | *Zmień nazwisko…* dla jednego użytkownika, *Zmień sufiks UPN…* dla kont z zaznaczenia, jednostki organizacyjnej lub grupy, *Kopiuj członkostwa…* z jednego konta na inne, *Nieaktywne konta…* (wyłączenie, notatka, przeniesienie do kwarantanny) i *Usuń konta z kwarantanny…*: co jest proponowane i pomijane, pola, konta i grupy, podgląd i cofnięcie, uprawnienia, ograniczenia i pilotaż |
| 🧺 [Wklejona lista i koszyk](docs/PASTE-LIST.md) | okno *Wklej listę* i koszyk obiektów: co może zawierać lista, wyszukiwanie, wybór spośród kilku pasujących, koszyk i jego czynności, *Dodaj do koszyka* na listach i w wynikach wyszukiwania, prywatność, ograniczenia i pilotaż |
| 📋 [Edytor arkuszowy](docs/SHEET.md) | okno *Edycja w arkuszu*: wiersze i kolumny, edycja w siatce, wklejanie z Excela, oznaczenia i konflikty, podgląd i cofnięcie, prywatność, ograniczenia i pilotaż |
| 🔁 [Synchronizacja członków grupy](docs/GROUP-SYNC.md) | okno *Synchronizacja członków grupy*: grupa i źródło (lista, kontener albo zapisany widok), porównanie i powody pozostawiania członków, usuwanie i grupy uprzywilejowane, podgląd i cofnięcie, prywatność, ograniczenia i pilotaż |
| 💳 [Przypisywanie kart RFID](docs/KARTY.md) | okno *Przypisywanie kart* (*Przypisz karty…*): ustawienia czytnika TWN4, sprawdzenie czytnika, skanowanie, poprawki, numer wydrukowany na karcie i *Porównaj z zapisaną kartą*, ustawienia, stos kart, klawiatura i ochrona przed odczytem w innym oknie, sprawdzanie duplikatów, bezpieczeństwo, ograniczenia i pilotaż; okno *Wyszukiwanie właściciela karty* (*Znajdź właściciela karty…*): co jest przeszukiwane, odpowiedź i jej akcje, historia, praca przy biurku; atrybuty kart i ich formaty |
| 🖥 [Komputery](docs/KOMPUTERY.md) | przegląd komputerów i raporty, cykl życia kont, zdalne akcje przez WinRM, WinRM zasadą grupy |
| 🗝 [Delegowanie kontroli](docs/DELEGATION.md) | *Deleguj kontrolę* i *przegląd delegacji*: zadania i to, co zapisują, plan, ostrzeżenia i potwierdzenia wpisywane, co jest delegacją, filtry i eksport CSV, usuwanie wpisów z cofaniem, prywatność, ograniczenia i pilotaż |
| 🗃 [Rzadsze karty właściwości](docs/ADUC-TABS.md) | karta *Telefonowanie* użytkowników i komputerów, *Atrybuty systemu UNIX* użytkowników i grup oraz *Zasady replikacji haseł* kontrolera domeny tylko do odczytu: co jest zapisywane, ostrzeżenia, czego karty nie robią, ograniczenia i pilotaż |
| 🧰 [Helpdesk](docs/HELPDESK.md) | historia zmian obiektu, hasła LAPS, klucze odzyskiwania BitLocker i ich wyszukiwanie po identyfikatorze, zasady haseł użytkownika i domeny, opcje uprawnień (ochrona przed usunięciem, zmiana hasła, aktualizacja listy przez menedżera), karta *Zabezpieczenia* tylko do odczytu |
| 📋 [Dzienniki zdarzeń](docs/DZIENNIKI-ZDARZEN.md) | czytnik dzienników zdarzeń DC, serwerów, stacji i plików `.evtx`, skąd blokada konta, nieudane logowania, historia konta i grup, logowania na komputerze, gotowość na utwardzenie (RC4, NTLM, niepodpisany LDAP); wymagania (zapora, grupa, inspekcja) |
| 📜 [Zasady grupy](docs/ZASADY-GRUPY.md) | obiekty zasad grupy w drzewie, karta *Zasady grupy*, operacje na GPO, filtrowanie zabezpieczeń, filtry WMI, delegowanie, kopie zapasowe, porównanie, edytory ustawień, model „co dostanie komputer”, diagnostyka zasad grupy, wyszukiwanie i kopiowanie ustawień, porządki w GPO |
| 🏛 [Usługi certyfikatów](docs/CERTYFIKATY.md) | przegląd PKI lasu tylko do odczytu (etap P1): węzeł *Usługi kluczy publicznych*, urzędy, NTAuth, listy CRL, zdrowie, sprawdzenie adresów HTTP, certyfikaty LDAPS kontrolerów domeny, szablony i prawa do rejestracji, przegląd bezpieczeństwa ESC i różnice względem Certipy i Locksmith, gotowość na silne mapowanie i NTAuth, karty certyfikatów na kontach, maskowanie kluczy, prywatność i sieć, pilotaż |
| 📨 [Korespondencja](docs/KORESPONDENCJA.md) | okno *Korespondencja (Outlook)*: odbiorcy z plików i z AD, pola, wiadomość, podgląd, wysyłka przez Outlooka, dziennik „już wysłane”, zapytania do właścicieli skrzynek, odpowiedzi, rozwiązywanie problemów, pilotaż |
| ⚙ [Ustawienia](docs/USTAWIENIA.md) | okno ustawień: jedenaście kategorii i każde ustawienie z wartością domyślną, wyszukiwanie, znaczniki i zapisywanie, przywracanie wartości domyślnych, eksport i import, co jest zapisywane i gdzie |
| 🌐 [DNS](docs/DNS.md) | strefy i rekordy DNS z AD: lista stref, rekordy strefy, wyszukiwanie we wszystkich strefach, rekordy przedawnione i usunięte, eksport, przegląd bezpieczeństwa DNS (rozdział 7), zmiany rekordów przez plan zmian (rozdział 8), czego ten etap nie obejmuje |
| 🔌 [DHCP](docs/DHCP.md) | serwery DHCP, tylko odczyt: serwery z autoryzacją z AD, czego wymaga odczyt serwera, zakresy i opcje, dzierżawy, rezerwacje i wyszukiwanie po nazwie, adresie IP lub MAC, uwagi, eksport, czego ten etap nie obejmuje |
| ⌨ [Okno PowerShell](docs/POWERSHELL.md) | okno *PowerShell* (etapy R1, R2a i R2b): otwieranie, polecenia odczytu Sternika AD z przykładami, znaki specjalne, wyniki i siatka, eksport, historia tylko w pamięci, ConstrainedLanguage i tryb zaufany, co robi z oknem rejestrowanie z zasad grupy, zmiany i tworzenie obiektów oraz resety haseł przez oczekujący plan, klawiatura, rozwiązywanie problemów, pilotaż |
| ✅ [Pilotaż](docs/PILOTAZ.md) | lista kontrolna pilotażu na Windows Server AD: środowisko, sprawdzenie gotowości, scenariusze z narzędziem Microsoftu do porównania, zgłaszanie problemów, wyniki |
| 🧪 [Laboratorium testowe](tools/testlab/README.pl.md) | Samba AD DC z danymi „polskiej firmy”; [Watchdog w laboratorium](tools/testlab/watchdog/README.pl.md) |
| 🧑‍💻 [Notatki dla deweloperów](CLAUDE.md) | zasady, układ projektów, polecenia, konwencje |

## 📄 Licencja

Sternik AD i Sternik Watchdog są udostępniane na licencji [Apache 2.0](LICENSE) – © 2025–2026 AD_MNG contributors,
zob. też [NOTICE](NOTICE).

Wyjątek: pliki pakietu `admng-openwec` w [`packaging/admng-openwec`](packaging/admng-openwec) są, tak jak sam OpenWEC,
na licencji GPL-3.0 ([szczegóły](packaging/admng-openwec/debian/copyright)). OpenWEC działa jako osobny proces i nie
jest linkowany z usługą Sternik Watchdog, więc licencja GPL nie obejmuje kodu Sternika AD ani usługi Sternik Watchdog.

## 🔏 Code signing policy

Free code signing provided by [SignPath.io](https://about.signpath.io/), certificate by
[SignPath Foundation](https://signpath.org/).

> [!NOTE]
> **Stan:** podpisywanie przez SignPath Foundation jest w przygotowaniu; dotychczasowe wydania nie są podpisane.

Bezpłatne podpisywanie kodu zapewnia SignPath.io, a certyfikat wystawia SignPath Foundation. Podpisywane są wyłącznie
pliki zbudowane w GitHub Actions z kodu źródłowego tego repozytorium, a każde podpisanie wydania ręcznie zatwierdza
osoba z roli *Approvers*.

Role w zespole (team roles):

- Committers and reviewers: [DarienRahl](https://github.com/DarienRahl)
- Approvers: [DarienRahl](https://github.com/DarienRahl)

### Privacy policy

This program will not transfer any information to other networked systems unless specifically requested by the user
or the person installing or operating it.

Program nie przesyła żadnych informacji do innych systemów w sieci, chyba że wyraźnie zażąda tego użytkownik albo osoba,
która go instaluje lub obsługuje. Sternik AD łączy się wyłącznie z kontrolerami domeny i serwerami wskazanymi przez
operatora (LDAP, WinRM, dzienniki zdarzeń, usługa Sternik Watchdog, poczta, urząd certyfikacji przez DCOM). Połączenia z
internetem są tylko dwa i oba na wyraźne polecenie operatora: pobranie szablonów ADMX przeglądarek Edge, Chrome i
Firefox (*Zaktualizuj szablony*) oraz – gdy adresy AIA, CDP lub OCSP w certyfikatach lasu wskazują serwery w internecie
– *Sprawdź adresy HTTP* w przeglądzie PKI (bez poświadczeń). Program nie ma telemetrii ani automatycznych aktualizacji,
a podgląd wiadomości HTML nie pobiera zdalnych obrazów ani innych zasobów. Sternik Watchdog wysyła powiadomienia tylko
do kanałów skonfigurowanych przez administratora usługi.

---

<div align="center">
<sub>Sternik AD · WPF .NET 10 · LDAP na żywo, zero danych katalogu na dysku · <a href="#top">⬆ do góry</a></sub>
</div>
