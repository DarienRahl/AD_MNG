<!-- DRAFT of the next release notes (docs/dev/releasing.md). Every user-visible change adds its paragraph here while it
     is being developed. `tools/release/release.sh` turns this file into docs/releases/v<version>.md: it drops this
     comment, fills {{VERSION}}, {{PREVIOUS}} and {{DOWNLOADS}}, and refuses to release while a TODO comment or an
     empty section is left. Sections "Nowe: ...", "Inne zmiany" and "Co dalej" may be removed or repeated; the others
     are required. Notes are in Polish with an English summary at the end. -->
W tej wersji: **atrybuty Exchange odbiorców**, **usuwanie kont po kwarantannie**, **gotowość na utwardzenie** (kto przestanie
działać bez RC4, NTLMv1 i niepodpisanego LDAP), **serwery DHCP** (tylko odczyt), **porównywanie obiektów i jednostek
organizacyjnych**, **delegowanie kontroli z przeglądem delegacji**, **certyfikat z pliku żądania albo dla serwera** oraz
**tworzenie obiektów i reset haseł w oknie PowerShell**. Poprawione są też dwa błędy wcześniejszych wersji: wynik z jednego
kontrolera domeny mógł wyglądać jak wynik z całej domeny (gdy nie dało się odczytać listy kontrolerów), a uzupełnianie
tabulatorem w oknie PowerShell mogło zamienić część specjalnie dobranej nazwy z katalogu w polecenie.

> **Przed pilotażem ({{VERSION}}).** Nowe funkcje przeszły testy jednostkowe i testy modeli widoku na fałszywym katalogu,
> a testy interfejsu przechodzą na Windows w CI. Nowych okien i kart nikt jeszcze nie oglądał na ekranie, a **na domenie
> Windows Server żadnej z nich jeszcze nie uruchamiano** – także z Exchange, serwerem DHCP i urzędem certyfikacji
> przedsiębiorstwa.
> Lista kontrolna pilotażu: [PILOTAZ.md](https://github.com/DarienRahl/AD_MNG/blob/v{{VERSION}}/docs/PILOTAZ.md).

## Pobieranie

{{DOWNLOADS}}

## Nowe: atrybuty Exchange odbiorców

**Gdzie:** właściwości użytkownika, kontaktu lub grupy, karta *Adresy e-mail*; te same sprawdzenia w edycji wielu
obiektów, imporcie CSV, arkuszu i planie zmian okna PowerShell.

- **Karta *Adresy e-mail*** ma w katalogu ze schematem Exchange sekcje *Exchange* (alias `mailNickname`, adres docelowy
  `targetAddress` – kontakty i użytkownicy, nie grupy – oraz ukrywanie na listach adresów) i *Atrybuty niestandardowe*
  (`extensionAttribute1–15`). Mają ją teraz także grupy. Odbiorcę objętego zasadą adresów e-mail program oznacza
  ostrzeżeniem.
- **Reguły:** zmieniony alias musi być taki, jaki przyjmuje Exchange; adres docelowy jest zapisywany jako `SMTP:adres`,
  a dla konta ze skrzynką pocztową jest tylko do odczytu.
- **Zajęty alias lub adres docelowy** blokuje zmianę obiektu, tak jak zajęty adres e-mail: program szuka go w domenie, a
  w lesie z kilkoma domenami przez wykaz globalny kontrolera domeny okna (bez niego – tylko w tej domenie i to mówi). Te
  same sprawdzenia adresów działają teraz przy każdej zmianie `proxyAddresses`, `mailNickname` lub `targetAddress`.
  Polecenia okna PowerShell szukają przy tym tylko w domenie okna, a *Podgląd* planu – tak jak pozostałe miejsca.
  Wszystko idzie przez plan zmian; program nie łączy się z serwerem Exchange i nie tworzy skrzynek.
- **Ograniczenia:** nie sprawdzono tego na domenie z Exchange, a karty nikt jeszcze nie oglądał na ekranie.
- Instrukcja: [E-MAIL.md, rozdział 7](https://github.com/DarienRahl/AD_MNG/blob/v{{VERSION}}/docs/E-MAIL.md#7-karta-adresy-e-mail-alias-adres-docelowy-i-atrybuty-niestandardowe).

## Nowe: usuwanie kont z kwarantanny (*Usuń konta z kwarantanny…*)

**Gdzie:** *Narzędzia → Usuń konta z kwarantanny…* i paleta poleceń (`tools.quarantineDelete`).

- **Lista** wyłączonych kont z wybranej jednostki kwarantanny, których notatka kreatora jest starsza niż podana liczba dni
  (domyślnie 90, od 30 do 3650). Nic nie jest z góry zaznaczone. Kont uprzywilejowanych, chronionych przed usunięciem,
  takich, które od daty notatki logowały się lub miały zmienione hasło, i takich z kontem pod sobą nie da się zaznaczyć
  (powód jest przy wierszu); kont systemowych, kontrolerów domeny i zarządzanych kont usług okno nie pokazuje.
- **Obiekty podrzędne** (na przykład informacje odzyskiwania funkcji BitLocker pod komputerem) są pokazane i usuwane
  tylko po włączeniu *Usuń też obiekty podrzędne* i ręcznym zaznaczeniu wiersza.
- **Przez plan zmian** z podglądem i wpisaniem liczby obiektów; przed planem i jeszcze raz przed wykonaniem konta są
  czytane ponownie, a zmiana zatrzymuje usuwanie. Program nie może cofnąć usunięcia – obiekty przywróci tylko Kosz usługi
  Active Directory; gdy Kosz jest wyłączony, okno ostrzega i pyta jeszcze raz.
- Instrukcja: [WIZARDS.md, rozdział
  5.7](https://github.com/DarienRahl/AD_MNG/blob/v{{VERSION}}/docs/WIZARDS.md#57-usuwanie-po-kwarantannie).
- Sprawdzone testami na fałszywym katalogu i testami interfejsu na Windows, jeszcze nie w domenie Windows.

## Nowe: gotowość na utwardzenie

**Gdzie:** *Narzędzia → Gotowość na utwardzenie…* i paleta poleceń (`events.hardening`). Instrukcja:
[DZIENNIKI-ZDARZEN.md, rozdział 7](https://github.com/DarienRahl/AD_MNG/blob/v{{VERSION}}/docs/DZIENNIKI-ZDARZEN.md#7-gotowość-na-utwardzenie).

- **Kto przestanie działać** po wyłączeniu RC4, NTLMv1 albo niepodpisanego LDAP: karta czyta dzienniki *Zabezpieczenia*
  i *Usługa katalogowa* wszystkich kontrolerów domeny z wybranego przedziału (od razu liczy zdarzenia, więc żadnego nie
  gubi przy dużej liczbie) oraz konta z AD przez kontroler domeny okna.
- **Kerberos:** bilety, klucze sesji, wstępne uwierzytelnianie i odmowy z DES lub RC4 według konta, usługi i adresu;
  konta tylko z DES, bez AES albo z hasłem starszym niż klucze AES. **NTLM:** konta i stacje, NTLMv1 i LM na początku.
  **LDAP:** klienci bez podpisywania i z prostym powiązaniem jawnym tekstem (2889) oraz podsumowania każdego kontrolera.
- **Uczciwie o zasięgu:** przy każdej tabeli widać, czego nie odczytano, co kontrolery zapisują i kiedy pusty wynik
  nie znaczy „nikt”. Propozycje poprawek to tylko tekst – program niczego nie zmienia. Tabele można wyeksportować do CSV.
- **Ograniczenia:** dzienniki serwerów członkowskich i stacji, NTLM/Operational, zdarzenia KDC i powiązanie kanału LDAP
  nie są sprawdzane; nazw pól nowszych zdarzeń 4768 i 4769 oraz kolejności danych 2886–2889 nie potwierdzono na
  domenie Windows.

## Nowe: serwery DHCP (tylko odczyt)

**Gdzie:** *Narzędzia → Serwery DHCP…* (także w palecie poleceń).

- lista serwerów DHCP z autoryzacją w Active Directory, porównana z obiektami komputerów, bez łączenia się z serwerami;
- **Sprawdź serwery** (najwyżej cztery naraz, można zatrzymać) i uwagi: zakres pełny, prawie pełny lub wyłączony, serwer
  nie odpowiada, brak obiektu komputera;
- dla wybranego serwera zakresy IPv4 z wykorzystaniem, opcje serwera i zakresu, dzierżawy i rezerwacje oraz wyszukiwanie
  po nazwie hosta, adresie IP lub MAC we wszystkich zakresach; eksport CSV;
- niczego nie zmienia w AD ani na serwerze; serwery są odczytywane przez CIM i WinRM z kontem okna.

Nie próbowano na serwerze DHCP Windows i nikt jeszcze nie widział tych kart na ekranie. Instrukcja:
[DHCP.md](https://github.com/DarienRahl/AD_MNG/blob/v{{VERSION}}/docs/DHCP.md).

## Nowe: porównywanie dwóch obiektów i dwóch jednostek organizacyjnych

**Gdzie:** *Porównaj…* na dwóch zaznaczonych obiektach (menu *Akcja*, menu kontekstowe listy i wyników *Znajdź*, paleta
poleceń) i *Porównaj OU…* (menu kontekstowe jednostki organizacyjnej w drzewie, paleta poleceń). Instrukcja:
[COMPARE.md](https://github.com/DarienRahl/AD_MNG/blob/v{{VERSION}}/docs/COMPARE.md).

- **Dwa obiekty** tej samej domeny (użytkownicy, inetOrgPerson, grupy, komputery, kontakty; rodzaje mogą się różnić):
  atrybuty obok siebie z wyróżnionymi różnicami, *Członkostwo*, a dla dwóch grup *Członkowie* (dopasowani według nazwy
  wyróżniającej), *Kopiuj* i *Eksportuj CSV…*. Dla dwóch kont można dodać grupy jednego do drugiego istniejącym
  kreatorem *Kopiuj członkostwa* (podgląd i cofnięcie jak zwykle).
- **Dwie jednostki organizacyjne**, na jednym poziomie albo z podrzędnymi: obiekty tylko w jednej, różniące się
  wybranymi atrybutami (opcje kont, członkostwo, opis i podobne) i takie same, z licznikami, *Kopiuj* i eksportem CSV.
  Odczyt można zatrzymać; niepełnego wyniku nie da się skopiować ani wyeksportować.
- **Ograniczenia:** porównanie tylko czyta (poza kreatorem *Kopiuj członkostwa*, który uruchamia operator); sprawdzono
  je na fałszywym katalogu, nie na domenie Windows Server. Nie porównuje drukarek i folderów udostępnionych ani łączy
  zasad grupy.

## Nowe: delegowanie kontroli i przegląd delegacji

**Gdzie:** menu kontekstowe domeny lub jednostki organizacyjnej w drzewie, menu *Akcja* i paleta poleceń (*Deleguj
kontrolę…* i *Przegląd delegacji…*).

- **Deleguj kontrolę** (jak *Delegate Control…* w ADUC): użytkownicy, grupy i komputery z wyboru obiektów i typowe zadania
  (zarządzanie kontami użytkowników lub grupami, resetowanie haseł, odczyt informacji o użytkownikach, członkostwo grup,
  dołączanie komputerów, łącza zasad grupy). Przed zapisem widać dokładne wpisy; zapis idzie przez plan zmian z podglądem,
  kontrolą konfliktu i cofaniem i nie dotyka wpisów odziedziczonych, właściciela ani inspekcji.
- **Przegląd delegacji** czyta na żywo z kontrolera domeny okna wpisy dostępu, które nie są domyślne (bez wpisów
  domyślnych schematu, konfiguracji domeny, wbudowanych podmiotów i ustawień obsługiwanych przez program): podmiot, prawa
  słownie, czego dotyczą i na którym obiekcie są ustawione, z filtrami, grupowaniem i eksportem CSV. Zaznaczone jawne
  wpisy można usunąć – przez plan zmian, z cofaniem. Wpisy na obiektach zasad grupy widać, ale zmienia się je na kartach
  obiektu GPO, które aktualizują też SYSVOL.
- **Potwierdzenia:** dla kontenerów i podmiotów warstwy 0, dla grup, w których są prawie wszyscy, oraz przy usuwaniu
  wpisów na obiektach warstwy 0 i wpisów podmiotów spoza domeny (np. *Everyone*) trzeba wpisać nazwę domeny, także przy
  cofaniu. Instrukcja:
  [DELEGATION.md](https://github.com/DarienRahl/AD_MNG/blob/v{{VERSION}}/docs/DELEGATION.md).
- **Ograniczenia:** tylko jednostki organizacyjne i domena; zadania odpowiadają opublikowanym szablonom ADUC, ale nie
  porównano ich z prawdziwym ADUC. Sprawdzone na katalogu testowym i w laboratorium Samba, nie w domenie Windows Server,
  a okien nikt jeszcze nie oglądał na ekranie.

## Nowe: certyfikat z pliku żądania albo dla serwera

- W oknie *Certyfikaty* jest strona **Wystaw certyfikat…** (także w palecie poleceń i przycisk na stronie *Start*).
  **Z pliku żądania:** otwierasz żądanie PKCS#10 utworzone w dowolnym systemie (IIS, `certreq`, OpenSSL, urządzenie),
  program pokazuje, co w nim jest, i które szablony wybranego urzędu je przyjmą – a przy pozostałych dlaczego nie.
  **Nowy klucz dla serwera WWW albo komputera:** wpisujesz nazwy DNS i adresy IP oraz podmiot, a do wskazanego pliku
  trafia tylko `.pfx` chroniony hasłem. Wysłanie przechodzi przez podgląd planu zmian i dziennik sesji, a wystawiony
  certyfikat zapiszesz z łańcuchem z AD jako `.pem`, `.p7b` albo `.cer` (**Zapisz certyfikat…**, także na stronie
  *W bazie urzędu*).
- Gdy pliku `.pfx` nie udało się zapisać, przed porzuceniem go pyta zamykane okno *Certyfikaty*, a także zamykane okno
  połączenia i *Zakończ program*.
- Szablony, które pozwalają się logować albo nie biorą nazw z żądania, żądania z nazwą UPN albo SID oraz nazwy
  kontrolerów domeny i domeny są odrzucane. Klucz serwera i hasło nie trafiają do dziennika, ustawień ani magazynu
  Windows.

## Nowe: tworzenie obiektów i reset haseł w oknie PowerShell

**Gdzie:** okno PowerShell. Nowe polecenia tylko dopisują do oczekującego planu zmian; nic nie jest zapisywane w AD
przed podglądem i przyciskiem *Wykonaj*.

- `New-AdmUser`, `New-AdmGroup`, `New-AdmOrganizationalUnit`, `New-AdmContact` i `Set-AdmAccountPassword`, z nazwami
  parametrów jak w module ActiveDirectory. Wartości są zapisywane tak, jak je podano; zajęta nazwa jest błędem.
- Hasło tylko jako `SecureString` albo generowane przez plan; tekst nie jest przyjmowany, a hasło nie pojawia się
  w konsoli ani w historii. Instrukcja: [POWERSHELL.md](https://github.com/DarienRahl/AD_MNG/blob/v{{VERSION}}/docs/POWERSHELL.md).
- Wygenerowane hasła można po wykonaniu pokazać, skopiować i wyeksportować (po ostrzeżeniu) tylko na karcie *Hasła* okna
  podglądu; zamknięcie go przed ich zabraniem wymaga potwierdzenia. Haseł wpisanych program nie pokazuje ani nie eksportuje.
- Nowych obiektów planu nie można jeszcze użyć w tym samym planie (np. użytkowników w nowej jednostce organizacyjnej), a nowa
  jednostka nie jest chroniona przed przypadkowym usunięciem.

## Inne zmiany

- **Usuwanie bez Kosza usługi Active Directory.** Gdy Kosz nie jest włączony (albo nie udało się odczytać jego stanu),
  każde potwierdzenie usunięcia i podgląd planu, który usuwa, ostrzegają najpierw, że obiektu nie da się w pełni
  przywrócić: przepadają członkostwa w grupach, większość atrybutów i hasło. Z włączonym Koszem teksty się nie zmieniają.
- **Cofanie zmian uprawnień** przywraca każdy usunięty wpis, także gdy ten sam podmiot ma szerszy wpis, który go
  obejmuje (dotąd taki wpis mógł nie wrócić).
- **Uzupełnianie tabulatorem w oknie PowerShell** cytuje poprawnie nazwy wyróżniające z typograficznymi apostrofami (np.
  ’). Dotąd taki znak w nazwie kontenera z katalogu kończył napis ujęty w apostrofy, a reszta nazwy stawała się częścią
  polecenia.
- **Gdy nie da się odczytać listy kontrolerów domeny,** nieudane logowania, źródło blokady konta, historia z dzienników DC,
  przeglądarka dzienników, sprawdzenie gotowości, dokładne ostatnie logowanie i *Sprawdź na wszystkich DC* mówią to wprost,
  podają, który kontroler domeny sprawdzono, i niczego nie twierdzą o całej domenie – także w plikach CSV i HTML. Do
  wersji {{PREVIOUS}} włącznie wynik z jednego kontrolera wyglądał jak wynik ze wszystkich. Usuwanie kont po kwarantannie
  nie usuwa nic, gdy tuż przed wykonaniem da się zapytać o ostatnie logowanie mniej kontrolerów domeny niż przy
  przygotowaniu planu.

## Sternik Watchdog {{VERSION}}

- Bez zmian w działaniu usługi i bez migracji bazy.

## Aktualizacja z {{PREVIOUS}}

- **Sternik AD:** rozpakuj archiwum w miejsce poprzedniego; ustawienia w `%APPDATA%\AdMng` zostają bez zmian.
- **Sternik Watchdog:** aktualizacja nie jest potrzebna (bez zmian w działaniu); pakiet {{VERSION}} można zainstalować
  `apt install ./admng-watchdog_{{VERSION}}-1_amd64.deb`.
- **Powrót do {{PREVIOUS}}:** bez ograniczeń (starsza wersja pomija nowe ustawienia).

## Znane ograniczenia

- Atrybuty Exchange: nie sprawdzone w domenie z Exchange; polecenia okna PowerShell sprawdzają zajętość adresów tylko
  w domenie okna (*Podgląd* planu – w całym lesie).
- Usuwanie po kwarantannie: obiekty przywróci tylko Kosz usługi Active Directory.
- Gotowość na utwardzenie: tylko kontrolery domeny; nazwy pól nowszych zdarzeń 4768 i 4769 oraz kolejność danych
  zdarzeń 2886–2889 nie są potwierdzone na Windows.
- Serwery DHCP: nie próbowano na serwerze DHCP Windows; tylko IPv4; program nie zmienia ani nie autoryzuje serwerów.
- Delegowanie: tylko jednostki organizacyjne i domena; zadań nie porównano z ADUC w prawdziwej domenie.
- Certyfikaty z żądania i dla serwera: nie sprawdzone z urzędem przedsiębiorstwa.
- PowerShell: nowych obiektów nie można jeszcze użyć w tym samym planie, a nowa jednostka organizacyjna nie jest
  chroniona przed przypadkowym usunięciem.
- Wszystkie ograniczenia z wersji {{PREVIOUS}} obowiązują nadal.

## Co dalej

- Pilotaż na domenie Windows Server według [PILOTAZ.md](https://github.com/DarienRahl/AD_MNG/blob/v{{VERSION}}/docs/PILOTAZ.md).
- Dalsze etapy z [roadmapy](https://github.com/DarienRahl/AD_MNG/blob/v{{VERSION}}/README.pl.md#-roadmapa): m.in. odnowa
  interfejsu (V3), kolejne etapy DNS i DHCP, certyfikatów oraz delegowania.

## English summary

Sternik AD {{VERSION}} adds the features below; they are tested against a fake directory, not yet on a Windows domain.

The *E-mail Addresses* tab of users, contacts and now groups has *Exchange* and *Custom attributes* sections (alias,
target address, hiding from address lists, `extensionAttribute1–15`) with rules for the alias and the target address. A
taken alias or target address now stops the change, like a taken e-mail address, on the property sheet, in the batch
editor, CSV import, sheet editor and the PowerShell window's change plan, searched through the global catalog in a
multi-domain forest (the PowerShell commands themselves search their own domain; *Preview* searches the forest). Not yet
run against a domain with Exchange.

*Tools → Delete quarantined accounts…* deletes the disabled accounts that stayed in the quarantine OU for more than a
chosen number of days (90 by default): nothing is checked beforehand, privileged and protected accounts and accounts used
since the note cannot be checked, child objects need an explicit choice, the count is typed, the accounts are read again
before the delete, and there is no undo but the AD Recycle Bin
([chapter 5.7](https://github.com/DarienRahl/AD_MNG/blob/v{{VERSION}}/docs/en/WIZARDS.md#57-deleting-after-quarantine)).

With the AD Recycle Bin off (or its state unreadable), every delete confirmation and the preview of a plan that deletes
now warn first that the object cannot be restored in full. When the list of domain controllers cannot be read, the event
log tabs, the readiness check and the exact-last-logon and lock-state checks now say so, name the domain controller checked
and claim nothing about the whole domain (up to {{PREVIOUS}} a result from one domain controller looked like one from all).
Deleting accounts after quarantine deletes nothing when, just before it runs, fewer domain controllers can be asked about
the last logon than for the plan. Undoing a permission change now puts back every removed entry, also when a wider entry
of the same principal covers it. Tab completion in the PowerShell window now quotes distinguished names that hold a
typographic apostrophe (for example ’): up to {{PREVIOUS}} such a character in a container's name ended the quoted string
and the rest of the name became part of the command.

*Hardening readiness* (*Tools → Hardening readiness…*,
[EVENT-LOGS.md, chapter 7](https://github.com/DarienRahl/AD_MNG/blob/v{{VERSION}}/docs/en/EVENT-LOGS.md#7-hardening-readiness))
reads the Security and Directory Service logs of every domain controller and the accounts in AD and lists who will stop
working without RC4, NTLMv1 or unsigned LDAP: DES and RC4 tickets, accounts without AES, NTLM and NTLMv1 logons and LDAP
clients that do not sign, with coverage and audit gaps stated, proposed fixes as text and a CSV export. Read only; not yet
run against a Windows domain.

DHCP servers, read only (*Tools → DHCP servers…*): authorised servers from AD, IPv4 scopes with utilisation, options,
leases and reservations over CIM and WinRM, a search by host name, IP or MAC address, findings and CSV export; nothing is
changed. No Windows DHCP server was tried. Guide:
[DHCP.md](https://github.com/DarienRahl/AD_MNG/blob/v{{VERSION}}/docs/en/DHCP.md).

*Compare…* on two selected users, groups, computers or contacts shows attributes, memberships and members side by side,
with copy and CSV export; the existing *Copy memberships* wizard adds one account's groups to the other. *Compare OUs…*
lists the objects only in one of two organizational units and those that differ in chosen attributes, with counts and CSV
export. Read only apart from that wizard; not yet run against a Windows domain.

*Delegate Control…* and *Delegation review…* (context menu of an OU and the domain, *Action*, command palette) grant ADUC's
common tasks to users, groups and computers with the exact entries shown first, and list the access entries that are not
defaults, with filters and CSV export, removing chosen ones (entries on Group Policy objects are changed on the GPO's own
tabs, which also update SYSVOL); both write only through a change plan with preview, conflict
check and undo, and ask for the domain's name for Tier 0 containers and principals (also tried against the Samba lab, not
yet against a Windows domain; [DELEGATION.md](https://github.com/DarienRahl/AD_MNG/blob/v{{VERSION}}/docs/en/DELEGATION.md)).

**One certificate from a request file or for a server.** The *Certificates* window has a new page, *Issue a
certificate…*: open a PKCS#10 request made on any system and see which templates of the CA take it, or make a new key for
a web server or computer and get only a password-protected `.pfx`. Sending goes through the change-plan preview and the
session log; the issued certificate can be saved with its chain. When the `.pfx` could not be written, closing the
*Certificates* window or the connection window asks before giving it up. Templates that could sign in, user identities in a
request and names of domain controllers are refused.

In the PowerShell window, `New-AdmUser`, `New-AdmGroup`, `New-AdmOrganizationalUnit`, `New-AdmContact` and
`Set-AdmAccountPassword` add to the pending change plan and write nothing before the preview and *Execute*. A password is
given only as a `SecureString` or generated by the plan; generated passwords are shown, copied and exported (after a
warning) only on the *Passwords* tab of the preview window. A new object cannot yet be used in the same plan, and a new
organizational unit is not protected from accidental deletion
([POWERSHELL.md](https://github.com/DarienRahl/AD_MNG/blob/v{{VERSION}}/docs/en/POWERSHELL.md)).
