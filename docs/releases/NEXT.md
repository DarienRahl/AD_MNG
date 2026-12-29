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

## Co dalej

<!-- TODO: następne kroki z ROADMAP.md (albo usuń ten rozdział) -->

## English summary

Sternik AD {{VERSION}} adds the features below; they are tested against a fake directory, not yet on a Windows domain.

The *E-mail Addresses* tab of users, contacts and now groups has *Exchange* and *Custom attributes* sections (alias,
target address, hiding from address lists, `extensionAttribute1–15`) with rules for the alias and the target address. A
taken alias or target address now stops the change, like a taken e-mail address, on the property sheet, in the batch
editor, CSV import, sheet editor and the PowerShell window's change plan, searched through the global catalog in a
multi-domain forest (the PowerShell commands themselves search their own domain; *Preview* searches the forest). Not yet
run against a domain with Exchange.
