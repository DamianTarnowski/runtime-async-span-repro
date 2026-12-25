# .NET 11 i diagnostyka CS4007

[Raport po angielsku](README.md) · [Przewodnik po tabelach (EN)](docs/reading-results.md) · [Windows](results/windows.md) · [Ubuntu](results/linux.md)

W obu raportach dla .NET 11 kompilator odrzucił sześć z dziesięciu konfiguracji z oczekiwanym komunikatem CS4007. W pozostałych czterech kompilacja się powiodła, ale część przykładów zwróciła błędne wartości.

![Windows i Ubuntu x64. W obu tabelach skompilowały się konfiguracje 1, 2, 5 i 7. Pozostałe sześć zostało odrzuconych z CS4007.](docs/builds-pl.svg)

## Jak czytać wyniki

Zestawienie pochodzi z **23 grudnia 2026 r.** Oba raporty powstały z użyciem SDK 11.0.101 i środowiska uruchomieniowego 11.0.1 na x64. Wszystkie dziesięć wierszy danych w tabelach dla Windows i Ubuntu zgadza się komórka po komórce.

- Wiersz oznacza jedną kombinację wersji kompilatora, ustawienia funkcji i konfiguracji kompilacji. Z proporcji czterech do sześciu nie można wyciągać wniosków o częstości problemu w aplikacjach.
- Kreska oznacza, że po odrzuceniu kompilacji nie było wyniku wykonania. Zero jest odnotowaną wartością.
- Liczba w nawiasie w nagłówku kolumny podaje oczekiwany wynik. Wariant kontrolny z tablicą zwracał oczekiwany wynik w każdym wykonanym wierszu.
- Kompilator z wydania dziennego i kompilator dołączony do SDK to różne wersje. Z tych tabel nie wynika, jakie zachowanie mają późniejsze SDK lub inne architektury.

## Materiały uzupełniające

Obserwacje z dodatkowych notatek nie wchodzą do zestawienia. Ten przewodnik opisuje istniejące raporty i nie dodaje nowych pomiarów.

- [Historia zgłoszenia i prace nad poprawką (EN)](README.md)
- [Dodatkowe obserwacje (EN)](results/compiled-code.md)
