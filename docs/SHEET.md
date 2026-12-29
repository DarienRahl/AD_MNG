[English](en/SHEET.md) · **Polski**

# Edytor arkuszowy w programie Sternik AD (faza 3)

Okno *Edycja w arkuszu* pokazuje zaznaczone obiekty jako wiersze, a wybrane atrybuty jako kolumny, które edytuje się jak
w arkuszu: wpisuje się wartości, wkleja blok z Excela, wypełnia w dół. Katalog zmienia dopiero plan zmian, z podglądem i
*Cofnij*. Projekt techniczny: [docs/dev/p3-sheet-editor.md](dev/p3-sheet-editor.md).

## 1. Jak otworzyć

Po zaznaczeniu na liście użytkowników, komputerów, grup lub kontaktów: menu kontekstowe albo menu *Akcja*, **Edytuj w
arkuszu…**, także paleta poleceń (Ctrl+K). Polecenie nie ma skrótu. Zaznaczone wiersze, które lista dopiero wczytuje, są
pomijane z ostrzeżeniem. Okno odczytuje obiekty z kontrolera domeny okna, z którego je otwarto.

## 2. Wiersze i kolumny

**Wiersze.** Użytkownicy (także `inetOrgPerson`), komputery, grupy i kontakty z zaznaczenia, w kolejności listy.
Zarządzane konta usług liczą się jak komputery. Inne obiekty są pomijane i policzone w wierszu stanu. Arkusz mieści
najwyżej 5000 wierszy: czytane jest pierwszych 5000 nazw z zaznaczenia i okno to mówi. Pierwsza kolumna to nazwa
obiektu: jest przypięta i nie można jej zmienić.

**Kolumny.** Domyślnie *Nazwa wyświetlana*, *Stanowisko*, *Dział*, *Firma*, *Numer telefonu*, *Biuro* i *Opis* – tylko
te, które schemat dopuszcza dla typów obiektów w arkuszu. Kolejną dodaje się, wybierając **Atrybut** i naciskając **Dodaj
kolumnę** (czytany jest tylko ten atrybut); **Usuń kolumnę** usuwa kolumnę bieżącej komórki (przy zmienionych komórkach
najpierw pyta) i czyści historię cofania. Najwyżej 20 kolumn.

Kolumną może być atrybut tekstowy albo logiczny (TRUE/FALSE), który ma jedną wartość (wyjątek: *Opis*, który w schemacie
jest wielowartościowy, a na kontach i grupach ma jedną). Nie ma w arkuszu atrybutów tylko do odczytu, haseł i atrybutów
tajnych lub poufnych (w tym LAPS i BitLocker), ani: `cn`, `name`, `ou`, `dc`, `distinguishedName`, `objectClass`,
`dNSHostName`, `c`, `co`, `legacyExchangeDN`.

**Komórki tylko do odczytu** (szare, z powodem w podpowiedzi): typ obiektu nie ma tego atrybutu, obiekt ma kilka
wartości, nazwa logowania (`sAMAccountName`) komputera, obiektu nie znaleziono przy dodawaniu kolumny.

## 3. Edycja w siatce

Klawisze działają na zaznaczone komórki. Gdy komórka jest edytowana, klawisze działają w polu tekstowym, a nie na
arkuszu. Te same polecenia są na pasku nad siatką i w menu kontekstowym.

| Działanie | Jak |
|---|---|
| Wpisanie wartości | zacząć pisać; Enter albo Tab zatwierdza, Esc odrzuca. Spacje na końcach są przycinane; pusta wartość czyści atrybut. Dla atrybutów logicznych także 1/0 i PRAWDA/FAŁSZ |
| *Wklej* | Ctrl+V |
| *Kopiuj* | Ctrl+C |
| *Wypełnij w dół* | Ctrl+D: w każdej zaznaczonej kolumnie górna zaznaczona komórka wypełnia pozostałe |
| *Wyczyść* | Delete: czyści atrybut |
| *Przywróć* | wraca do wartości odczytanej |
| *Cofnij* i *Ponów* | Ctrl+Z i Ctrl+Y: tylko arkusz (do 100 kroków), nigdy katalog |
| *Odczytaj ponownie* | F5 |

**Wklejanie z Excela.** Wklejany jest tylko tekst, komórki rozdzielone jak w Excelu.

- Jedna skopiowana komórka i kilka zaznaczonych: wartość trafia do wszystkich. Inaczej blok zaczyna się w lewym górnym
  rogu zaznaczenia. Wklejanie nie dodaje wierszy ani kolumn; reszta jest policzona.
- **Puste wklejane komórki niczego nie zmieniają.** Do czyszczenia służy Delete.
- Blok zaczynający się w kolumnie nazwy musi powtarzać nazwy tych wierszy. Gdy choć jedna się różni, **nie wkleja się
  nic** – tak lista posortowana w Excelu nie trafi na niewłaściwe obiekty.
- Pomijane i policzone: komórki tylko do odczytu, błędy Excela (`#N/D!`), wartości za długie.
- Liczby w zapisie wykładniczym (`4,8E+10`) są wklejane i oznaczane *do sprawdzenia*.

**Kopiowanie do Excela** daje prostokąt wokół zaznaczenia z ochroną przed formułami; łamanie wiersza staje się spacją.
Skopiowane i wklejone z powrotem komórki zachowują oryginalne wartości.

## 4. Oznaczenia i konflikty

| Znak | Komórka |
|---|---|
| ołówek | zmieniona (różni się od odczytanej) |
| znak zapytania | zmieniona, do sprawdzenia: wygląda na zapis wykładniczy |
| błąd | wartość nieprawidłowa (długość, składnia, TRUE/FALSE) |
| ostrzeżenie | konflikt: wartość w katalogu zmieniła się po odczycie |

Podpowiedź komórki pokazuje wartość odczytaną albo powód. Wiersz stanu liczy wiersze, zmienione komórki i obiekty, błędne
wartości, konflikty i komórki do sprawdzenia.

**Konflikt** powstaje, gdy po *Odczytaj ponownie* edytowana komórka ma w katalogu inną wartość niż odczytana wcześniej (i
inną niż wpisana). Trzeba wybrać **Zachowaj moją wartość** albo **Przywróć** (bierze wartość z katalogu). Dopóki jest
konflikt, *Dalej* jest nieaktywne. Wpisanie, wklejenie czy wypełnienie nie usuwa oznaczenia – cudzej zmiany nie
nadpisuje się bez pytania. Obiekty usunięte z katalogu znikają z arkusza przy ponownym odczycie i są policzone.

## 5. Zapis: podgląd, wykonanie i cofnięcie

**Dalej** odczytuje zmienione atrybuty jeszcze raz i pokazuje plan zmian: jeden krok na obiekt, tylko ze zmienionymi
komórkami (ustawienie albo wyczyszczenie atrybutu). To jedyna droga zapisu.

- Obiekt, którego wartość w katalogu zmieniła się od odczytu, ma błąd i jest pomijany; wróć i użyj *Odczytaj ponownie*.
- Sprawdzane są: schemat, uprawnienia, atrybuty obowiązkowe oraz unikalność `sAMAccountName`, `userPrincipalName` i
  `mail` w domenie.
- Zmiana w kolumnie `mailNickname` (alias) albo `targetAddress` (adres docelowy) uruchamia też
  [sprawdzenia adresów](E-MAIL.md#71-zajęty-alias-i-adres): zajęty alias albo adres to błąd, a alias, którego Exchange
  nie przyjmie – ostrzeżenie; `mail` jest wtedy sprawdzany jak adres, także względem `proxyAddresses` i w całym lesie.
- Zmiana `mail` nie zmienia `proxyAddresses` – do adresów służy [okno *Adresy e-mail…*](E-MAIL.md).
- Przy wielu obiektach (próg w *Ustawieniach*) trzeba wpisać ich liczbę. Enter nie uruchamia zapisu.

**Wykonaj** zapisuje, a **Cofnij** przywraca poprzednie wartości. **Wstecz** wraca do arkusza: po wykonaniu albo cofnięciu
arkusz odczytuje się ponownie – zapisane komórki są czyste, nieudane zostają zmienione. Zamknięcie okna z niezapisanymi
zmianami wymaga potwierdzenia.

## 6. Prywatność

Wartości, nazwy i DN są tylko w pamięci okna i znikają po jego zamknięciu. Nic nie trafia na dysk, do ustawień ani do
dzienników; wybór kolumn nie jest zapamiętywany. Schowek dostaje dane tylko po *Kopiuj*. Edytor nie pokazuje ani nie czyta
haseł i atrybutów tajnych.

## 7. Ograniczenia i pilotaż

- Edytowane są tylko atrybuty tekstowe i logiczne: bez menedżera i innych wskazań na obiekty (DN), liczb, dat, flag,
  krajów i atrybutów wielowartościowych.
- Arkusz nie otwiera całego kontenera, grupy ani koszyka, nie dodaje i nie usuwa wierszy, nie sortuje, nie filtruje i nie
  dopasowuje wklejanych wierszy po kluczu; nie zapisuje do pliku (do Excela służy *Kopiuj*).
- Sprawdzone testami na fałszywym katalogu; i testami interfejsu na Windows.
  **Jeszcze nie sprawdzone na kontrolerze domeny Windows Server:** uprawnienia i długości wartości po stronie kontrolera,
  reguły `sAMAccountName`, atrybuty Exchange, błąd dla wartości zmienionej w trakcie zapisu, odczyt 5000 wierszy oraz
  wklejanie ze schowka Excela na Windows.
