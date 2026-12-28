[English](en/PASTE-LIST.md) · **Polski**

# Wklejona lista i koszyk obiektów w programie Sternik AD (faza 3)

Okno *Wklej listę* przyjmuje listę osób i obiektów – nazwy logowania, UPN, adresy e-mail, identyfikatory pracowników,
nazwy wyświetlane albo DN – wyszukuje je w domenie i pozwala zebrać to, co znalezione, w *koszyku*. Koszyk zbiera też
obiekty z list i z wyników wyszukiwania, z różnych jednostek organizacyjnych, i przekazuje je do dalszej pracy zbiorczej.
Samo niczego w katalogu nie zmienia. Projekt techniczny: [docs/dev/p3-paste-list.md](dev/p3-paste-list.md).

## 1. Jak otworzyć

- *Narzędzia → Wklej listę…* oraz *Narzędzia → Koszyk…*; także w palecie poleceń (Ctrl+K);
- **Dodaj do koszyka**: z zaznaczenia na liście albo w wynikach okna *Znajdź* (rozdział 4).

Jedno okno *Wklej listę* i jedno okno koszyka przypadają na okno połączenia; ponowne wywołanie pokazuje otwarte.

## 2. Lista

Listę można wpisać w polu **Lista**, wkleić przyciskiem **Wklej** (zakres skopiowany z Excela zachowuje kolumny) albo
wczytać przyciskiem **Wczytaj plik…** z pliku `.txt`, `.csv` lub `.xlsx` do 50 MiB (najwyżej 10 000 wpisów). Wpisy w
wierszu rozdziela też średnik; powtórzone są łączone.

Dla tabeli (co najmniej dwie kolumny i dwa wiersze) wybiera się **kolumnę z wpisami** albo wszystkie komórki, a
*Pierwszy wiersz to nagłówek* jest wykrywany i można go zmienić. Kolumny z nagłówkiem hasła nie są nigdy odczytywane.
Pod polem okno mówi, co pominięto (limity, ukryte wiersze, inne arkusze, wartości błędu Excela) i których atrybutów nie
przeszukuje, bo są w tym lesie poufne.

## 3. Wyszukiwanie

**Lista zawiera** mówi, czym są wpisy (domyślnie *Automatycznie*, według postaci każdego z nich), a **Szukaj** wybiera
typy obiektów: użytkownicy, komputery, grupy, kontakty. **Znajdź** czyta z kontrolera domeny tego okna; *Anuluj* w
przycisku albo *Zatrzymaj* w wierszu stanu zatrzymuje, a gotowe wiersze zostają. Zmiana listy, kolumny lub opcji usuwa
wyniki.

Każdy wiersz ma stan: **Znaleziony**, **Kilka pasujących** (pokazane są dopasowania z polami wyboru – żadne nie jest
zaznaczone, wybiera osoba obsługująca), **Nie znaleziono**, **Nieprawidłowy**, **Inna domena** albo **Niesprawdzony**.
**Dodaj do koszyka** bierze znalezione i zaznaczone obiekty (każdy raz); **Kopiuj nieznalezione** kopiuje wpisy, których
nie znaleziono.

## 4. Dodaj do koszyka z list i wyników

Zaznacz użytkowników, komputery, grupy lub kontakty na liście w oknie głównym (także w widoku zapisanym i w wynikach
wyszukiwania pokazanych na liście) albo w wynikach okna *Znajdź* i wybierz **Dodaj do koszyka**:

- w oknie głównym: menu kontekstowe zaznaczenia, menu *Akcja* albo paleta poleceń (Ctrl+K);
- w oknie *Znajdź*: menu kontekstowe wyników.

Polecenie działa, gdy w zaznaczeniu jest co najmniej jeden obiekt tych rodzajów; w oknie głównym wyszarzona pozycja menu
mówi, co zaznaczyć. Program czyta zaznaczone obiekty jeszcze raz z kontrolera domeny i dodaje je w kolejności listy;
niczego w katalogu nie zmienia. Komunikat (w oknie *Znajdź* wiersz stanu) podaje liczby:

| Komunikat | Co liczy |
|---|---|
| *Dodano do koszyka* | obiekty, które weszły do koszyka |
| *Już w koszyku* | były w koszyku wcześniej; ich dane są teraz aktualne |
| *Nie dodano, to nie są użytkownicy, komputery, grupy ani kontakty* | np. jednostki organizacyjne w zaznaczeniu |
| *Obiekty, których już nie ma* | usunięte lub niedostępne od wczytania listy |
| *Nie dodano wierszy, które jeszcze się wczytują* | wiersze „Ładowanie…” bardzo dużego kontenera: przewiń do nich i dodaj ponownie |
| *Limit obiektów w koszyku* | ile nie zmieściło się w koszyku (najwyżej 10 000) |

Pozycje równe zeru są pomijane.

## 5. Koszyk

Koszyk przyjmuje użytkowników, komputery, grupy i kontakty (najwyżej 10 000), bez powtórzeń, w kolejności dodawania.
Obiekty innych rodzajów (np. jednostki organizacyjne) są pomijane z licznikiem. Zmiany zrobione w oknie widać w koszyku:
usunięty obiekt z niego wypada, przeniesiony lub o zmienionej nazwie dostaje nowy DN. Koszyk zostaje po *Zmień kontroler
domeny…*, a czyści go rozłączenie lub inne połączenie.

W oknie koszyka:

| Czynność | Obiekty |
|---|---|
| *Edycja zbiorcza...* – edytor zbiorczy z planem zmian | wszystkie |
| *Wyciągnij wartości...* – okno z [instrukcji](EXTRACT-VALUES.md) | wszystkie |
| *Adresy e-mail…* – okno z [instrukcji](E-MAIL.md) | użytkownicy, grupy i kontakty |
| *Wyślij wiadomość...* | użytkownicy |
| *Korespondencja (Outlook)…* | użytkownicy i kontakty |
| *Kopiuj jako* (nazwa, nazwa logowania, UPN, e-mail, DN albo tabela z nagłówkami) | wszystkie |

Przed każdą czynnością obiekty są czytane ponownie: aktualne DN i dane, a te, których już nie ma, wypadają z koszyka.
Wiersz stanu mówi, ile przekazano, ile pominięto i ile usunięto. **Usuń** (klawisz Delete) zdejmuje zaznaczone, **Wyczyść**
pyta przed opróżnieniem koszyka. Zmiany w katalogu robią dopiero otwarte okna, przez swój plan zmian z podglądem.

## 6. Prywatność

Lista, wyniki i koszyk istnieją tylko w pamięci okien. Nic nie trafia na dysk ani do dzienników, a wczytany plik jest
czytany, nie kopiowany. Program nie czyta żadnych haseł. Schowek dostaje dane tylko po wyraźnym *Kopiuj*.

## 7. Ograniczenia i pilotaż

- Tylko domena okna: bez katalogu globalnego i bez innych domen lasu.
- Bez dopasowania przybliżonego (inicjały, zamienione imię i nazwisko, brak polskich znaków).
- Sprawdzone testami na fałszywym katalogu, jeszcze nie na kontrolerze domeny Windows Server; testy interfejsu na
  Windows są napisane, ale jeszcze ich nie uruchomiono. Do sprawdzenia w pilotażu: czas dla tysięcy wpisów (zwłaszcza dla atrybutu bez indeksu), które teksty AD uznaje
  za równe, konto delegowane (nieczytelne atrybuty dają *Nie znaleziono*) i to, co Excel i pole *Do* w Outlooku naprawdę
  kładą na schowek.
