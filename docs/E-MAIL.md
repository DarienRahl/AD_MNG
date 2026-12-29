[English](en/E-MAIL.md) · **Polski**

# Adresy e-mail wielu odbiorców w programie Sternik AD (faza 3)

Okno **Adresy e-mail** zmienia adresy wielu użytkowników, grup i kontaktów naraz: dodaje alias, ustawia adres główny,
usuwa aliasy domeny, wyrównuje atrybut `mail` i ukrywa odbiorców na listach adresów. Zapisuje tylko atrybuty AD
(`proxyAddresses`, `mail`, `msExchHideFromAddressLists`), bez połączeń z serwerem Exchange i bez zdalnego PowerShella.
Projekt techniczny: [p3-mail-addresses.md](dev/p3-mail-addresses.md). Jedną osobę wygodniej poprawić na karcie *Adresy
e-mail* we właściwościach (rozdział 7).

## 1. Jak otworzyć okno

| Gdzie | Polecenie | Którzy odbiorcy |
| --- | --- | --- |
| Menu kontekstowe listy, *Akcja*, paleta poleceń (Ctrl+K) | **Adresy e-mail…** (`object.mailAddresses`) | zaznaczeni użytkownicy, grupy i kontakty; jeden zaznaczony kontener albo jednostka organizacyjna – razem z podjednostkami; bez zaznaczenia – kontener, który widać na liście |
| Menu kontekstowe kontenera w drzewie | **Adresy e-mail…** | ten kontener razem z podjednostkami |
| Menu kontekstowe listy, *Akcja*, paleta poleceń | **Adresy e-mail członków…** (`object.memberMailAddresses`) | członkowie jednej zaznaczonej grupy, także przez grupy zagnieżdżone |

Komputery i konta usług nie mają tu adresów; w zaznaczeniu są pomijane i policzone. Konta wyłączone są brane pod uwagę
(tak wyglądają skrzynki współdzielone).

Na bardzo dużej liście wiersze, które jeszcze się wczytują, nie wchodzą do zaznaczenia – program o tym powie. Gdy
zaznaczone są tylko takie wiersze, polecenie nie jest dostępne; cały kontener obejmuje **Adresy e-mail…** z jego menu w
drzewie.

## 2. Odbiorcy i uwagi

Po prawej stronie jest lista odbiorców z adresem głównym (`SMTP:`), uwagami, atrybutem `mail`, liczbą aliasów, typem i
informacjami dla Exchange (*Poza listami adresów*, *Zasada adresów e-mail*). Uwagi mówią, gdy odbiorca nie ma żadnego
adresu, nie ma adresu głównego, ma ich kilka albo gdy `mail` różni się od adresu głównego. Liczby z całej listy są w
wierszu stanu u góry. Pole wyboru przy wierszu zostawia odbiorcę poza planem.

Czytanie dużego zakresu można zatrzymać przyciskiem *Zatrzymaj*. Zatrzymane albo nieudane czytanie nie zostawia listy –
z połowy listy niczego się nie planuje – a wiersz stanu proponuje *Odczytaj ponownie* (F5).

## 3. Działania

- **Dodaj alias** – dopisuje `smtp:` w wybranej domenie. Gdy odbiorca ma `mail`, ale nie ma adresu głównego, program
  dopisuje też `SMTP:` z wartości `mail` i mówi o tym w planie.
- **Ustaw adres główny** – nowy adres staje się `SMTP:` i atrybutem `mail`. Dotychczasowy zostaje jako alias, chyba że
  odznaczysz *Zachowaj dotychczasowy adres jako alias*.
- **Usuń aliasy domeny** – usuwa `smtp:` z wybranej domeny. Adres główny i `mail` z tej domeny zostają, z ostrzeżeniem.
- **Ustaw atrybut mail na adres główny** – `mail` przyjmuje wartość adresu `SMTP:`.
- **Ukryj na listach adresów** / **Pokaż na listach adresów** – tylko gdy schemat ma atrybut Exchange
  `msExchHideFromAddressLists`.

**Domena** – wpisana albo wybrana z listy domen użytych w adresach odbiorców, domeny AD i sufiksów UPN lasu, przy każdej
liczba odbiorców z adresem w niej. **Część przed @** – puste pole zostawia obecną (z adresu głównego, a gdy go nie ma, z
`mail`); wzorzec działa jak w edytorze zbiorczym, na przykład
`{givenName|nodiacritics|lower}.{sn|nodiacritics|lower}`. W wyniku wzorca program zamienia polskie litery na łacińskie
(ą → a, ł → l) i usuwa spacje oraz znaki, których adres nie przyjmuje.

Inne wartości `proxyAddresses` (`x500:`, `SIP:` i nieznane) zostają bajt w bajt, na swoim miejscu. Po zmianie jest
dokładnie jeden adres `SMTP:`.

## 4. Sprawdzenie, plan zmian i wykonanie

*Dalej* czyta odbiorców jeszcze raz i sprawdza nowe adresy: poprawność i to, czy nie ma ich już inny obiekt w domenie
albo – gdy las ma kilka domen, a kontroler jest wykazem globalnym – w całym lesie. Pod działaniem widać, jak daleko sięga
sprawdzenie. Odbiorca z błędem zostaje bez zmian, reszta planu się wykonuje. Gdy nie ma czego zmieniać, program zostaje
na pierwszym kroku i mówi to.

Plan zmian pokazuje wiersze zmian, odpowiednik PowerShell i przycisk *Wykonaj* (nie jest domyślny). `proxyAddresses`
zapisywane jest jako cała lista, pod warunkiem że przeczytane wartości są nadal takie same: gdy ktoś w międzyczasie
usunął albo zmienił którąś z nich, obiekt dostaje błąd, a nie nadpisanie. Wartość, którą ktoś w tym czasie dopisał,
zostaje. Po wykonaniu jest *Cofnij*; *Wstecz* wraca do pierwszego kroku, dopóki nic nie zostało zapisane
albo wszystko cofnięto. Każde ponowne wykonanie tego samego działania niczego nie zmienia.

## 5. Exchange i Microsoft 365

- **Zasada adresów e-mail** (email address policy) Exchange może później nadpisać adres główny, aliasy i `mail`. Program
  mówi w planie o objętych nią odbiorcach; sam zasad nie zmienia ani nie wyłącza.
- **Konta synchronizowane** z Microsoft 365 zmieniają się w chmurze dopiero po kolejnej synchronizacji; program tego nie
  widzi.

## 6. Dane i ograniczenia

Nazwy i adresy odbiorców istnieją tylko w pamięci okna i znikają z jego zamknięciem. Na dysk nie trafia adres, domena ani
wzorzec; dziennik diagnostyczny dostaje tylko komunikaty i liczby. Jedyny plik to eksport, o który sam poprosisz w
podglądzie.

Okno nie zmienia UPN, `targetAddress` ani `mailNickname` (te dwa atrybuty zmienia karta *Adresy e-mail* z rozdziału 7
i edytor zbiorczy), nie sprawdza domen
zaakceptowanych w organizacji Exchange ani obiektów usuniętych i nie zakłada skrzynek. Do potwierdzenia w pilotażu na
Windows Server AD z Exchange: wyszukiwanie w całym lesie przez wykaz globalny, znacznik zasady adresów, ukrywanie w
środowisku hybrydowym (Entra Connect może wymagać `mailNickname`) i prawa delegowane do tych atrybutów.

## 7. Karta *Adresy e-mail*: alias, adres docelowy i atrybuty niestandardowe

We właściwościach użytkownika, kontaktu i grupy jest karta *Adresy e-mail*, gdy katalog ma schemat Exchange albo obiekt
ma już `proxyAddresses`. Oprócz atrybutu `mail` i listy `proxyAddresses` pokazuje – o ile schemat ma dany atrybut:

- sekcję **Exchange**: alias (`mailNickname`), adres docelowy (`targetAddress`; grupa go nie ma) i ukrycie na listach
  adresów (`msExchHideFromAddressLists`);
- sekcję **Atrybuty niestandardowe**: `extensionAttribute1–15` (puste pole czyści wartość).

Karta ma takie reguły:

- **Alias.** Zmieniona wartość musi być taka, jaką przyjmuje Exchange: bez spacji i znaku `@`, bez kropki na początku i
  na końcu i bez dwóch kropek obok siebie, bez liter takich jak ą i ł, najwyżej 64 znaki. Dawna wartość, której nikt nie
  ruszał, niczego nie blokuje.
- **Adres docelowy** dotyczy kontaktów i użytkowników poczty. Do adresu bez przedrostka program dopisuje `SMTP:`, a
  `smtp:` zamienia na `SMTP:`; zmieniona wartość musi mieć postać `SMTP:adres`. Dla konta ze skrzynką pocztową
  (atrybut `homeMDB` albo `msExchRemoteRecipientType`) pole jest tylko do odczytu, bo adres docelowy przekierowałby
  pocztę konta.
- **Zasada adresów e-mail.** Przy odbiorcy, którego obejmuje, karta ostrzega, że Exchange może nadpisać adresy i `mail`.

Zapis, jak na innych kartach, idzie przez plan zmian: walidacja, uwagi przy polach, dziennik sesji i cofanie.

### 7.1 Zajęty alias i adres

Gdy plan zapisuje `proxyAddresses`, `mailNickname` albo `targetAddress`, program sprawdza nowe wartości – na karcie, w
edytorze zbiorczym, imporcie CSV, edytorze arkuszowym i w planie zmian okna PowerShell (sama zmiana `mail` działa jak
dotąd):

- alias, który ma już inny obiekt, oraz adres docelowy, który inny obiekt ma w `targetAddress`, `proxyAddresses` albo
  `mail`, blokują zmianę obiektu; tak samo, gdy dostałyby go dwa obiekty jednego planu;
- adresy w `proxyAddresses` są sprawdzane jak w rozdziale 4;
- w lesie z kilkoma domenami program pyta wykaz globalny kontrolera domeny okna, a bez niego szuka tylko w tej domenie
  i to mówi. Alias albo adres docelowy, których schemat nie trzyma w wykazie globalnym, są szukane tylko w tej domenie.
  Polecenia okna PowerShell szukają tylko w tej domenie; *Podgląd* szuka tak, jak opisano tutaj;
- wartość, której nikt nie zmienił (także zmiana samej wielkości liter), niczego nie blokuje;
- poza kartą niepoprawny alias albo adres docelowy w innej postaci niż `SMTP:adres` dają ostrzeżenie, a nie błąd;
  ostrzeżenie dostaje też adres docelowy zapisywany kontu ze skrzynką pocztową.

Sprawdzenie dotyczy chwili planowania, a *Cofnij* przywraca dawne wartości bez niego.

Program nie łączy się z serwerem Exchange i nie tworzy skrzynek, a z atrybutów `msExch*` karta zapisuje tylko
`msExchHideFromAddressLists` (edytory ogólne zapisują to, co wybierze operator). Nie sprawdzono tego w domenie z
Exchange: do potwierdzenia są obecność `mailNickname` i `targetAddress` w wykazie globalnym, wyszukiwanie w innych
domenach lasu, znaczniki skrzynki i zasady adresów oraz prawa delegowane do tych atrybutów.
