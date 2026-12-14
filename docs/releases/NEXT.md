<!-- DRAFT of the next release notes (docs/dev/releasing.md). Every user-visible change adds its paragraph here while it
     is being developed. `tools/release/release.sh` turns this file into docs/releases/v<version>.md: it drops this
     comment, fills {{VERSION}}, {{PREVIOUS}} and {{DOWNLOADS}}, and refuses to release while a TODO comment or an
     empty section is left. Sections "Nowe: ...", "Inne zmiany" and "Co dalej" may be removed or repeated; the others
     are required. Notes are in Polish with an English summary at the end. -->
<!-- TODO: wstęp – jeden akapit: co w tej wersji najważniejsze (pogrubione nazwy funkcji) -->

> **Przed pilotażem ({{VERSION}}).** <!-- TODO: czym zostało sprawdzone i czego nie uruchomiono na prawdziwej domenie Windows Server; po pilotażu nadaj ramce inny tytuł albo ją usuń -->
> Lista kontrolna pilotażu: [PILOTAZ.md](https://github.com/DarienRahl/AD_MNG/blob/v{{VERSION}}/docs/PILOTAZ.md).

## Pobieranie

{{DOWNLOADS}}

## Nowe: <!-- TODO: nazwa funkcji -->

<!-- TODO: **Gdzie:** wejścia w interfejsie, potem lista najważniejszych możliwości i link do instrukcji w docs/ (z tagiem v{{VERSION}}) -->

## Inne zmiany

- **Lista bardzo dużego kontenera (lista wirtualna) na kontrolerach domeny Windows Server.** W kontenerze z tysiącami
  obiektów (np. kilka tysięcy studentów jednego wydziału) wiersze przełączały się między nazwami a „Ładowanie…”, a osoba
  wybrana z podpowiedzi szybkiego wyszukiwania nie była zaznaczana. Kontroler domeny Active Directory podaje pozycję
  i liczbę obiektów listy wirtualnej (VLV) w przybliżeniu, a Sternik AD brał je za dokładne i przy każdej różnicy
  wczytywał listę od nowa. Teraz przybliżone liczby nie powodują ponownego wczytywania: wiersze zostają na miejscu,
  osoba z podpowiedzi jest zaznaczana i pokazywana, a wyszukiwanie po wpisaniu pierwszych liter, filtr listy
  i odświeżanie na żywo działają jak na kontrolerze Samba. Lista kończy się na ostatnim obiekcie także wtedy, gdy
  kontroler poda za dużą albo za małą liczbę obiektów; przy liczbie za dużej (nawet dwukrotnie) klawisz End
  i przeciągnięcie suwaka w dół od razu pokazują ostatni obiekt, bez skracania listy porcja po porcji. Przejście do
  obiektu nie kończy się też bez wyniku, gdy kontroler domeny w międzyczasie zapomniał tę listę (np. po otwarciu kilku
  innych dużych list). Gdy obiektu nie ma na liście, wiersz stanu mówi o tym i podpowiada pole *Filtruj tę listę* albo
  *Odśwież*; gdy odczyt się nie powiódł, pokazuje błąd odczytu.
- **Okno PowerShell: aktualizacja bezpieczeństwa silnika.** Wbudowany PowerShell 7 ma teraz wersję 7.6.11 (było 7.6.10).
  Ta wersja przynosi poprawioną bibliotekę .NET `System.Net.Http.WinHttpHandler` (luka GHSA-8965-ccpx-x224, waga
  umiarkowana). Okno działa tak samo jak wcześniej.
- **Menu *Kopiuj jako* na pasku narzędzi pokazywało prostokąty zamiast tekstu.** Menu otwierane przyciskiem *Kopiuj
  jako* rysowało swoje pozycje czcionką ikon, więc zamiast nazw, np. *Adres e-mail*, widać było same prostokąty. Teraz
  to menu i każde inne menu kontekstowe pokazują tekst tą samą czcionką co okno. Tak samo poprawione są menu, które
  brały czcionkę kodu: menu linku w oknie PowerShell oraz menu wycinania, kopiowania i wklejania w polach, w które
  wpisuje się kod, np. filtr LDAP.

## Sternik Watchdog {{VERSION}}

- Bez zmian w działaniu usługi i bez migracji bazy.

## Aktualizacja z {{PREVIOUS}}

- **Sternik AD:** rozpakuj archiwum w miejsce poprzedniego; ustawienia w `%APPDATA%\AdMng` zostają bez zmian.
- **Sternik Watchdog:** aktualizacja nie jest potrzebna (bez zmian w działaniu); pakiet {{VERSION}} można zainstalować
  `apt install ./admng-watchdog_{{VERSION}}-1_amd64.deb`.
- **Powrót do {{PREVIOUS}}:** bez ograniczeń (starsza wersja pomija nowe ustawienia).

## Znane ograniczenia

<!-- TODO: ograniczenia nowych funkcji i to, czego nie sprawdzono na prawdziwej domenie -->
- Wszystkie ograniczenia z wersji {{PREVIOUS}} obowiązują nadal.
- Listy wirtualnej po tej poprawce nie sprawdzono jeszcze na prawdziwym kontrolerze domeny Windows Server – tylko na
  modelach takiego kontrolera w testach i na kontrolerze Samba. Kontroler, który ustawia porcje wierszy (po 200) tylko
  w przybliżeniu, może na styku dwóch porcji pokazać jeden obiekt dwa razy albo go pominąć. Gdy kontroler zaczyna porcje
  tym wcześniej, im dalej są na liście, ostatnie obiekty nie trafiają do żadnej porcji – Sternik AD doczytuje je wtedy
  osobno (do 200 obiektów). Gdyby było ich więcej albo gdy liczba obiektów podana przez kontroler wypada dokładnie na
  końcu porcji, część z nich nie pojawi się na końcu listy. Taki obiekt mimo to znajdziesz: wybrany z podpowiedzi
  szybkiego wyszukiwania albo znaleziony po wpisaniu pierwszych liter nazwy na liście jest zaznaczany i pokazywany –
  Sternik AD wczytuje wtedy porcję wierszy wokół niego. Na styku tej porcji z sąsiednią może za to inny obiekt pokazać
  się dwa razy albo zniknąć z listy; pole *Filtruj tę listę* zawsze pokazuje wszystkie pasujące obiekty.
- Na liście wirtualnej posortowanej według innej kolumny niż nazwa (np. według opisu) obiekt wybrany z podpowiedzi
  szybkiego wyszukiwania nie zawsze zostanie pokazany: gdy nie ma wartości w tej kolumnie albo ma ją wspólną z bardzo
  wieloma innymi obiektami. Wiersz stanu mówi wtedy, dlaczego, i podpowiada pole *Filtruj tę listę* albo sortowanie
  według nazwy.

## Co dalej

<!-- TODO: następne kroki z ROADMAP.md (albo usuń ten rozdział) -->

## English summary

<!-- TODO: one paragraph in English: "Sternik AD {{VERSION}} adds ...", links to docs/en with the tag v{{VERSION}} -->
