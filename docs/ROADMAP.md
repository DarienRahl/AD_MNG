[English](en/ROADMAP.md) · **Polski**

# Roadmapa Sternika AD

Roadmapa jest na stronie głównej projektu – w sekcji [Roadmapa w README](../README.pl.md#-roadmapa): diagram i przegląd
faz, szczegóły każdej fazy i każdej ścieżki równoległej, znane ograniczenia, pokrycie według typów obiektów i decyzje do
podjęcia z zespołem. Ten plik zostaje tylko po to, żeby dawne odnośniki dalej prowadziły we właściwe miejsce.
Do czego służy projekt i proponowane cele najbliższych wydań: [CELE.md](CELE.md).

| | Sekcja |
|---|---|
| ✅ | [Faza 0 – Fundamenty](../README.pl.md#faza-0--fundamenty-) |
| 🟡 | [Faza 1 – MVP: codzienna praca zamiast ADUC](../README.pl.md#faza-1--mvp-codzienna-praca-zamiast-aduc-) |
| 🟡 | [Faza 2 – Edycja zbiorcza v1 (kluczowa)](../README.pl.md#faza-2--edycja-zbiorcza-v1-kluczowa-) |
| ⬜ (zakładanie wielu kont – kreator z wklejaniem z Excela, CSV i `.xlsx`, regułami nazw, licznikami i profilami dla OU: 🟡 zaimplementowane, czeka na pilotaż na Windows Server AD; przypisywanie kart RFID czytnikiem w trybie klawiatury: 🟡 w 0.17.0, jeszcze nie wypróbowane z prawdziwym czytnikiem; wyszukiwanie właściciela karty: 🟡 w 1.0.0, jeszcze nie wypróbowane z prawdziwym czytnikiem (instrukcja: [KARTY.md](KARTY.md)); kopiowanie konta (*Kopiuj…*): 🟡, jeszcze nie na kontrolerze domeny Windows Server; zmiana nazwiska, zmiana sufiksu UPN i kopiowanie członkostw: 🟡, jeszcze nie na kontrolerze domeny Windows Server (instrukcja: [WIZARDS.md](WIZARDS.md)); nieaktywne konta i komputery – wyłączenie, notatka, przeniesienie do kwarantanny (*Nieaktywne konta…*) i późniejsze usunięcie (*Usuń konta z kwarantanny…*): 🟡, jeszcze nie na kontrolerze domeny Windows Server (instrukcja: [WIZARDS.md, rozdział 5](WIZARDS.md#5-nieaktywne-konta-i-komputery)); wklejona lista i koszyk obiektów: 🟡, jeszcze nie na kontrolerze domeny Windows Server (instrukcja: [PASTE-LIST.md](PASTE-LIST.md)); zmiana adresów wielu odbiorców (*Adresy e-mail…*): 🟡, jeszcze nie w domenie Windows Server z Exchange (instrukcja: [E-MAIL.md](E-MAIL.md)); synchronizacja członków grupy: 🟡, jeszcze nie na kontrolerze domeny Windows Server (instrukcja: [GROUP-SYNC.md](GROUP-SYNC.md)); edytor arkuszowy (*Edytuj w arkuszu…*): 🟡, jeszcze nie na kontrolerze domeny Windows Server (instrukcja: [SHEET.md](SHEET.md)); karta Adresy e-mail: ✅; jej alias, adres docelowy i atrybuty niestandardowe wraz ze sprawdzaniem unikalności: 🟡, jeszcze nie w domenie Windows Server z Exchange (instrukcja: [E-MAIL.md, rozdział 7](E-MAIL.md#7-karta-adresy-e-mail-alias-adres-docelowy-i-atrybuty-niestandardowe))) | [Faza 3 – Edycja zbiorcza v2 i zakładanie kont](../README.pl.md#faza-3--edycja-zbiorcza-v2-i-zakładanie-kont--zakładanie-wielu-kont-) |
| ⬜ (Kosz AD: 🟡; wyciąganie wartości z wielu obiektów: 🟡, jeszcze nie na kontrolerze domeny Windows Server; zapisane zapytania w drzewie z plikami XML: 🟡, jeszcze nie sprawdzone z `dsa.msc` (instrukcja: [SAVED-QUERIES.md](SAVED-QUERIES.md)); członkostwo zagnieżdżone, eksport widoków, wiele domen w osobnych oknach i porównanie obiektów między nimi: ✅; porównanie dwóch obiektów i dwóch OU jednej domeny: 🟡, jeszcze nie na kontrolerze domeny Windows Server) | [Faza 4 – Kosz AD, widoki i raporty](../README.pl.md#faza-4--kosz-ad-widoki-i-raporty--kosz-ad-) |
| ⬜ (odświeżanie list na żywo: ✅; ostatnie logowanie i stan blokady na wszystkich DC: 🟡 – U2, E2; widoki historii zmian, LAPS, BitLocker i zasad haseł, opcje uprawnień oraz karta Zabezpieczenia tylko do odczytu: 🟡) | [Faza 5 – Helpdesk+ i bezpieczeństwo](../README.pl.md#faza-5--helpdesk-i-bezpieczeństwo-) |
| ⬜ (kreator *Deleguj kontrolę* i przegląd delegacji: 🟡, jeszcze nie na kontrolerze domeny Windows Server (instrukcja: [DELEGATION.md](DELEGATION.md)); rzadkie karty Telefonowanie, Atrybuty systemu UNIX i replikacja haseł RODC: 🟡) | [Faza 6 – Delegacja i zarządzanie](../README.pl.md#faza-6--delegacja-i-zarządzanie-) |
| ⬜ | [Faza 7 – Wdrożenie i dodatki](../README.pl.md#faza-7--wdrożenie-i-dodatki-) |
| 🟡 | [Sternik Watchdog – monitor zmian w AD](../README.pl.md#sternik-watchdog--monitor-zmian-w-ad-) |
| 🟡 (U1 – U1a, U1b, U1c, U1d –, U2 i U4 – U4a, U4b, U4c: 🟡 zaimplementowane, czekają na pilotaż na Windows Server AD; U5: 🟡; U3: ⬜) | [Ścieżka U – Przegląd kont i wiadomości do użytkowników](../README.pl.md#ścieżka-u--przegląd-kont-i-wiadomości-do-użytkowników--u1a-u1b-u1c-u1d-u2-u4-i-u5-) |
| 🟡 (zaimplementowane, czekają na pilotaż z klasycznym Outlookiem i Exchange; instrukcja: [KORESPONDENCJA.md](KORESPONDENCJA.md)) | [U5 – Korespondencja (Outlook) i zapytania do właścicieli skrzynek](../README.pl.md#u5--korespondencja-outlook-i-zapytania-do-właścicieli-skrzynek-) |
| ⬜ | [Ścieżka C – Microsoft 365: Entra ID, Exchange Online, Teams i SharePoint](../README.pl.md#ścieżka-c--microsoft-365-entra-id-exchange-online-teams-i-sharepoint-) |
| ⬜ | [Ścieżka T – Współpraca zespołu](../README.pl.md#ścieżka-t--współpraca-zespołu-) |
| 🟡 (K1–K7: 🟡 zaimplementowane, czekają na pilotaż na Windows Server AD; instrukcja: [ZASADY-GRUPY.md](ZASADY-GRUPY.md)) | [Ścieżka K – Komputery i zasady grupy (GPO)](../README.pl.md#ścieżka-k--komputery-i-zasady-grupy-gpo--k1k7-) |
| 🟡 (E1, E2 i pierwszy etap E3 – gotowość na utwardzenie: 🟡 zaimplementowane, czekają na pilotaż na Windows Server AD) | [Ścieżka E – Dzienniki zdarzeń: czytnik i analiza](../README.pl.md#ścieżka-e--dzienniki-zdarzeń-czytnik-i-analiza--e1-e2-i-część-e3-) |
| 🟡 (P1 – przegląd AD CS tylko do odczytu: 🟡 zaimplementowane, czeka na pilotaż na Windows Server AD z AD CS; instrukcja: [CERTYFIKATY.md](CERTYFIKATY.md); P2a + P4a – okno Certyfikaty, certyfikaty do podpisu dla wielu osób (pliki .pfx; .sig później) i praca z urzędem: 🟡 wydane w 1.1.0, jeszcze nie uruchamiane na urzędzie przedsiębiorstwa; P3 – pierwsza część (naprawa uwag o szablonach certyfikatów przez plan zmian): 🟡 zaimplementowana, czeka na pilotaż; P2b – pierwsza część (jeden certyfikat z pliku żądania albo dla serwera): 🟡 zaimplementowana, czeka na pilotaż; reszta P2b i P3, P4b, P5: ⬜) | [Ścieżka P – Urząd certyfikacji (AD CS) i certyfikaty](../README.pl.md#ścieżka-p--urząd-certyfikacji-ad-cs-i-certyfikaty--p1-) |
| 🟡 (pierwsza część N1 – strefy i rekordy DNS oraz przegląd bezpieczeństwa DNS – i pierwsza część N2 – zmiany rekordów w strefach AD przez plan zmian: zbudowane, nikt jeszcze nie widział ich na ekranie, nie próbowano z serwerem DNS Windows; instrukcja: [DNS.md](DNS.md); pierwsza część N4 – DHCP tylko do odczytu (*Narzędzia → Serwery DHCP…*): zbudowana, nikt jeszcze nie widział jej na ekranie, nie próbowano na serwerze DHCP Windows; instrukcja: [DHCP.md](DHCP.md); reszta N1, N2 i N4, N3 i N5: ⬜) | [Ścieżka N – DNS i DHCP](../README.pl.md#ścieżka-n--dns-i-dhcp-) |
| 🟡 (R1 – okno i polecenia odczytu oraz większość R2 – zmiany istniejących obiektów, nowi użytkownicy, grupy, jednostki organizacyjne i kontakty oraz resety haseł przez oczekujący plan: zbudowane, nikt jeszcze nie widział ich na ekranie; instrukcja: [POWERSHELL.md](POWERSHELL.md); reszta R2, R3: ⬜) | [Ścieżka R – Okno PowerShell](../README.pl.md#ścieżka-r--okno-powershell--r1-część-r2-) |
| 🟡 V1, V2 i etap V5a – okno ustawień, w 1.0.0 (notatki projektowe: [v-interface-renewal.md](dev/v-interface-renewal.md), [v5-settings.md](dev/v5-settings.md); instrukcja: [USTAWIENIA.md](USTAWIENIA.md)) | [Ścieżka V – Odnowa interfejsu (wygląd, animacje, ikony)](../README.pl.md#ścieżka-v--odnowa-interfejsu-wygląd-animacje-ikony--v1-v2-) |
| 🟡 (lista kontrolna: [PILOTAZ.md](PILOTAZ.md)) | [Etap S – stabilizacja i gotowość do pilotażu](../README.pl.md#etap-s--stabilizacja-i-gotowość-do-pilotażu-) |

## Znane ograniczenia

Zob. [Znane ograniczenia w README](../README.pl.md#znane-ograniczenia).

## Pokrycie według typów obiektów

Zob. [Pokrycie według typów obiektów w README](../README.pl.md#pokrycie-według-typów-obiektów).

## Decyzje do podjęcia z zespołem

Zob. [Decyzje do podjęcia z zespołem w README](../README.pl.md#decyzje-do-podjęcia-z-zespołem).
