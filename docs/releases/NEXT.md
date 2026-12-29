<!-- DRAFT of the next release notes (docs/dev/releasing.md). Every user-visible change adds its paragraph here while it
     is being developed. `tools/release/release.sh` turns this file into docs/releases/v<version>.md: it drops this
     comment, fills {{VERSION}}, {{PREVIOUS}} and {{DOWNLOADS}}, and refuses to release while a TODO comment or an
     empty section is left. Sections "Nowe: ...", "Inne zmiany" and "Co dalej" may be removed or repeated; the others
     are required. Notes are in Polish with an English summary at the end. -->
W tej wersji: **kto logował się na komputerze** (karta z sesjami z dzienników komputera), **błędne hasła
zablokowanych kont na każdym kontrolerze domeny** i **przekazanie kont do kreatora nieaktywnych kont** w *Przeglądzie
kont*, **kolumna właściciela** w przeglądzie komputerów oraz **ochrona nowej jednostki organizacyjnej przed
przypadkowym usunięciem** w oknie PowerShell, z ostrzeżeniami przy usuwaniu i przenoszeniu chronionych obiektów.

> **Przed pilotażem ({{VERSION}}).** Nowe funkcje przeszły testy jednostkowe i testy modeli widoku na fałszywym katalogu
> i fałszywych dziennikach, a testy interfejsu przechodzą na Windows w CI. Nowych kart i przycisków nikt jeszcze nie
> oglądał na ekranie, a **na domenie Windows Server żadnej z tych funkcji jeszcze nie uruchamiano**.
> Lista kontrolna pilotażu: [PILOTAZ.md](https://github.com/DarienRahl/AD_MNG/blob/v{{VERSION}}/docs/PILOTAZ.md).

## Pobieranie

{{DOWNLOADS}}

## Nowe: kto logował się na komputerze

- **Logowania na tym komputerze…** (*Akcja → Komputer*, menu kontekstowe komputera, *Przegląd komputerów*, paleta
  poleceń) pokazuje w karcie, kto i kiedy logował się na komputerze: przy komputerze, przez pulpit zdalny, z pamięci
  podręcznej poświadczeń i przez *uruchom jako*, z jakiego adresu i czy zapisano wylogowanie.
- Program czyta dzienniki *Zabezpieczenia* i pulpitu zdalnego tego komputera. Mówi, czego nie odczytał i czego komputer nie
  rejestruje; brak wylogowania nie jest przedstawiany jako trwająca sesja (kto korzysta z komputera teraz, pokazują *Zdalne
  akcje*). Eksport do CSV tylko na żądanie, na dysk nie trafia nic więcej.
- Sprawdzone testami na fałszywych dziennikach: **nie odczytano nim żadnego komputera z Windows**. Opis:
  [DZIENNIKI-ZDARZEN.md, rozdział 7](https://github.com/DarienRahl/AD_MNG/blob/v{{VERSION}}/docs/DZIENNIKI-ZDARZEN.md#7-logowania-na-komputerze).

## Inne zmiany

- **Ochrona przed przypadkowym usunięciem.** Polecenie `New-AdmOrganizationalUnit` w oknie PowerShell chroni nową
  jednostkę organizacyjną domyślnie, jak RSAT (`-ProtectedFromAccidentalDeletion $false` to wyłącza). Plan zmian
  ostrzega, gdy usuwany lub przenoszony obiekt, albo obiekt w usuwanej zawartości, jest chroniony.
- **Błędne hasła zablokowanych kont.** W *Przeglądzie kont*, na liście *Zablokowane teraz*, przycisk *Próby z błędnym hasłem
  (wszystkie DC)* czyta te dane z każdego kontrolera domeny. Pokazuje liczniki błędnych haseł przy kontrolerach, które mają
  coś w liczniku, oraz najnowszą próbę ze wszystkich z nazwą kontrolera. Liczników się nie sumuje, a kontroler, którego nie
  dało się odczytać, jest wymieniony.
- **Konta z przeglądu kont do kreatora.** Z list *Nieaktywne*, *Nigdy nie logowane* i *Wyłączone* przycisk *Kreator
  nieaktywnych kont…* przekazuje zaznaczone konta (bez zaznaczenia – całą listę). Kreator czyta je od nowa i ocenia własnymi
  regułami; nic nie jest zaznaczane tylko dlatego, że zostało przekazane.
- **Właściciel w przeglądzie komputerów.** Każda lista ma teraz kolumnę *Właściciel* (`managedBy`).

## Sternik Watchdog {{VERSION}}

- Bez zmian w działaniu usługi i bez migracji bazy.

## Aktualizacja z {{PREVIOUS}}

- **Sternik AD:** rozpakuj archiwum w miejsce poprzedniego; ustawienia w `%APPDATA%\AdMng` zostają bez zmian.
- **Sternik Watchdog:** aktualizacja nie jest potrzebna (bez zmian w działaniu); pakiet {{VERSION}} można zainstalować
  `apt install ./admng-watchdog_{{VERSION}}-1_amd64.deb`.
- **Powrót do {{PREVIOUS}}:** bez ograniczeń (starsza wersja pomija nowe ustawienia).

## Znane ograniczenia

- Logowania na komputerze: nie odczytano żadnego komputera z Windows; tylko logowania przy komputerze, przez pulpit
  zdalny, z pamięci podręcznej i *uruchom jako* (bez sieciowych, usług i zadań wsadowych); jeden komputer naraz.
- Błędne hasła: liczniki są na każdym kontrolerze osobno i się nie replikują; nie sprawdzono, czy konto z
  delegowanymi uprawnieniami je odczyta.
- Ochrona przed usunięciem: okno *Nowy obiekt* nie chroni jeszcze nowej jednostki, a przy usunięciu wprost z listy
  ostrzeżenie pojawia się po potwierdzeniu i nie zatrzymuje operacji. Usunięcie z zawartością bardzo dużej jednostki
  może trwać dłużej niż dotąd (program czyta uprawnienia wszystkich obiektów w środku), bez postępu i przycisku Stop.
- Pozostałe ograniczenia z wersji {{PREVIOUS}} obowiązują nadal.

## Co dalej

- Pilotaż na domenie Windows Server według [PILOTAZ.md](https://github.com/DarienRahl/AD_MNG/blob/v{{VERSION}}/docs/PILOTAZ.md).
- Dalsze etapy z [roadmapy](https://github.com/DarienRahl/AD_MNG/blob/v{{VERSION}}/README.pl.md#-roadmapa): m.in. cofanie
  z dziennika sesji, DNS przy komputerach, publikowanie szablonów certyfikatów i odnowa interfejsu (V3).

## English summary

Sternik AD {{VERSION}} adds the features below; they are tested against a fake directory, not yet on a Windows domain.
`New-AdmOrganizationalUnit` in the PowerShell window now protects a new organizational unit from accidental deletion by
default, and the change plan warns when an object to be deleted or moved is protected.

**Who logged on to a computer:** *Logons on this computer…* lists the sessions of one computer – at the console, over
Remote Desktop, with cached credentials or with run as – with the client address and whether a logoff was logged, from the
computer's own Security and Remote Desktop logs, and says what was not read. No Windows computer was read with it yet.

Daily work: the *Locked out now* list of the account review can read the bad password counts of every domain controller,
listed for each one that has a count, and the newest bad password of them all with its controller; the inactive,
never-logged-on and disabled lists hand their accounts to the inactive accounts wizard, which reads them again and judges
them by its own rules; every list of the computer review has the owner column.

