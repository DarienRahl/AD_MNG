[English](en/DNS.md) · **Polski**

# Strefy i rekordy DNS (tylko do odczytu)

Sternik AD pokazuje strefy i rekordy DNS zapisane w Active Directory, czytane na żywo przez LDAP z kontrolera domeny
okna. **Niczego nie zmienia** – zmiany robisz jak dotąd w konsoli *DNS* (`dnsmgmt.msc`) albo poleceniami `dnscmd` i
`Add-DnsServerResourceRecord…`. Program nie łączy się z serwerem DNS: czyta tylko to, co jest w katalogu.

## 1. Gdzie i co jest potrzebne

- *Narzędzia → Strefy DNS…* albo paleta poleceń (Ctrl+K). Polecenie jest aktywne w połączonym oknie i otwiera jedną
  kartę *Strefy DNS* na okno połączenia (kolejne użycie ją wybiera).
- Konto musi móc czytać partycje i strefy DNS. Czego nie może czytać, program mówi nad listą albo w wierszu stanu.

## 2. Lista stref

Czytane są partycje `DomainDnsZones`, `ForestDnsZones`, własne partycje aplikacji z kontenerem `CN=MicrosoftDNS` i
starszy kontener `CN=System` domeny okna.

- Kolumny: nazwa, rodzaj (wyszukiwanie do przodu, wyszukiwanie wsteczne, warunkowe przesyłanie dalej, strefa skrótowa,
  wskazówki dotyczące serwerów głównych, kotwice zaufania, w trakcie usuwania), partycja, aktualizacje dynamiczne,
  przedawnianie z odstępami, data *Oczyszczanie możliwe po*, serwery oczyszczające, serwery nadrzędne i właściciel
  obiektu strefy.
- Partycja, której kontroler domeny okna nie przechowuje, jest wymieniona nad listą razem z kontrolerami, które ją
  przechowują – aby zobaczyć jej strefy, zmień kontroler domeny okna.
- Pole *Filtruj strefy* (Ctrl+F, Esc) zawęża listę po nazwie, rodzaju, partycji, serwerach nadrzędnych i właścicielu.

## 3. Rekordy strefy

Rekordy strefy otwiera podwójne kliknięcie, Enter, przycisk *Pokaż rekordy* albo menu kontekstowe – każda strefa ma
swoją kartę. Strefa warunkowego przesyłania dalej nie ma rekordów, więc się nie otwiera.

- Kolumny: nazwa (`@` to sama strefa), typ, dane, TTL, sygnatura czasowa (albo *statyczny*), *Można oczyścić od*, stan
  i właściciel nazwy. Nazwy są ułożone jak w pliku strefy: najpierw strefa, potem kolejne etykiety.
- Filtry działają na tym, co już wczytane, i niczego nie czytają: tekst (nazwa, dane, typ, właściciel – Ctrl+F),
  adres IP (pełny adres pokazuje rekordy, które na niego wskazują, także PTR; część adresu – rekordy A i AAAA, które ją
  zawierają), typ, *Tylko przedawnione* i *Tylko usunięte*.

## 4. Wyszukiwanie rekordów we wszystkich strefach

Na karcie *Strefy DNS* podaj część nazwy, pełny adres IP albo typ rekordu (wszystkie podane warunki muszą być
spełnione) i naciśnij Enter lub *Wyszukaj rekordy*. Wyniki otwierają się w osobnej karcie z kolumną *Strefa*; kolejne
wyszukiwanie używa tej samej karty i czyści jej filtry. Strefy warunkowego przesyłania dalej i strefy w trakcie usuwania
nie są przeszukiwane. Gdy strefy nie da się odczytać albo kontroler domeny nie ma którejś partycji DNS, wiersz stanu
mówi, że wyniki mogą być niepełne.

## 5. Rekordy przedawnione i usunięte

- **Przedawniony**: strefa ma włączone przedawnianie, rekord ma sygnaturę czasową, minęły odstępy bez odświeżania i
  odświeżania (domyślnie po 7 dni) oraz data *Oczyszczanie możliwe po* strefy. Przy wyłączonym przedawnianiu nic nie
  jest oznaczone.
- **Usunięty**: serwer DNS usunął nazwę, a w katalogu został tylko czas usunięcia – danych rekordu już nie ma.
- Nazwy bez rekordów do odczytania są liczone w wierszu stanu, ale nie są wyświetlane. Nazwa z więcej niż 1500
  rekordami jest oznaczona *Nie wczytano wszystkich rekordów*.

## 6. Eksport, odświeżanie, zatrzymanie

- *Eksportuj CSV…* zapisuje pokazane wiersze do pliku, który wybierzesz (z ochroną przed formułami w arkuszu). Poza tym
  plikiem nic z DNS nie trafia na dysk.
- F5 i *Odśwież* czytają kartę od nowa. W czasie odczytu przycisk *Odśwież* to *Anuluj*, a wiersz stanu pokazuje, na
  jakim etapie jest odczyt. Po zatrzymaniu zostaje to, co już wczytane, i wiersz stanu to mówi.
- Zmiana języka przepisuje teksty bez ponownego odczytu.

## 7. Czego ten etap nie obejmuje

Zmian w strefach i rekordach, ustawień serwerów DNS, DHCP, przeglądu bezpieczeństwa DNS ani węzła *DNS* w drzewie.
Ustalenia o tym, co program czyta i jak dekoduje rekordy, są w [notatce projektowej](dev/n-dns-dhcp.md).
