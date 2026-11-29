# G7 InputBridge — instrukcja

**G7 InputBridge zamienia GameSir G7 Pro podłączonego przez odbiornik 2.4 GHz w wirtualny Steam Controller, z gyro i czterema dodatkowymi przyciskami (L4/R4/L5/R5) w Steam Input.**

Program rozwija **Rayekkk**. Powstał jako fork [G7 Bridge autorstwa link007113](https://github.com/link007113/G7Bridge) (licencja MIT). Ma własną nazwę, instalator, usługę i tożsamość, a jego instalator usuwa wcześniej zainstalowany G7 Bridge albo G7 GyroLink.

## Wymagania

- **Windows 11 24H2 lub nowszy, x64.**
- **GameSir G7 Pro z odbiornikiem 2.4 GHz.** Obsługiwane tryby odbiornika: `3537:100A` (XInput) oraz tryby sesji GIP `3537:106B` i `3537:1004` (nowsze odbiorniki). Kabel i Bluetooth nie są obsługiwane.
- Steam z obsługą Steam Controller 2026 i włączonym Steam Input dla gry.
- Uprawnienia administratora tylko **podczas instalacji**.

## Instalacja i gra

1. Uruchom **`G7InputBridge-<wersja>-Setup-x64.exe`**, zatwierdź prośbę o uprawnienia i warunki Microsoft GameInput. Wcześniejszy G7 Bridge zostanie najpierw usunięty (zamknij go wcześniej z menu w zasobniku). Jeśli instalator poprosi, uruchom ponownie Windows.
2. Zamknij GameSir Nexus, podłącz odbiornik i włącz pada.
3. Otwórz **G7 InputBridge**. Gdy wszystko jest gotowe, okno chowa się do zasobnika.
4. W **Steam → Ustawienia → Kontroler** zobaczysz **Steam Controller**. Włącz Steam Input dla gry i przypisz gyro, L4/R4/L5/R5 oraz Share w jej układzie sterowania.

Interfejs jest po **polsku**, angielsku albo holendersku (zgodnie z językiem Windows) i w jasnym lub ciemnym motywie (zgodnie z Windows).

## Funkcje

| Funkcja | Działanie |
| --- | --- |
| Gałki, d-pad, przyciski, spusty | Przekazywane do wirtualnego kontrolera; spusty z fizycznej pozycji (256 kroków) |
| L4/R4, L5/R5, Share | Niezależne wejścia do przypisania w Steam Input |
| Żyroskop i akcelerometr | Przekazywane do Steam Input |
| Bateria | Widoczna w oknie i w zasobniku, ostrzeżenia przy 20 % i 10 % |
| Wibracje | Oba główne silniki, z regulowaną **siłą wibracji** (wył., 25–100 %) |
| **Wstrzymanie** | Oddaje fizycznego pada grom bez zamykania programu — z okna, z menu w zasobniku albo **przytrzymując View + Menu przez 2 s** na padzie. Przydatne w grach spoza Steama; ponowne przytrzymanie wznawia mostek |
| **Ustawienia w padzie** | Polling rate, siła silników wibracji (aktywny profil), czas uśpienia, dioda stacji, budzenie pada po zdjęciu ze stacji, wersja firmware. Zapisywane w padzie tak jak w Nexusie; każda zmiana jest sprawdzana odczytem |
| Kontrola Steama | Okno informuje, gdy Steam nie jest uruchomiony |
| **Okno ustawień** | Uruchamianie z Windows, siła wibracji i test, diagnostyka, O programie |
| **Aktualizacje** | Sprawdza wydania tego repozytorium na GitHubie (przy starcie, najwyżej raz dziennie, można wyłączyć), pobiera instalator, sprawdza jego SHA-256 i go uruchamia |
| Wibracje spustów, haptyka trackpadów | Nieobsługiwane |

## Codzienne użycie

- **Minimalizacja** — mostek działa dalej. **Zamknięcie okna** lub **Zakończ** — mostek się zatrzymuje i oddaje pada.
- **Uruchamiaj z Windows** (domyślnie włączone) — program startuje w zasobniku po zalogowaniu. Wyłącz, jeśli chcesz używać mostka tylko czasami.
- Gdy działa GameSir Nexus, mostek sam się wstrzymuje i oddaje pada.

## Co instaluje instalator

Program trafia do `C:\Program Files\G7 InputBridge`, a ustawienia i diagnostyka do `%PROGRAMDATA%\G7InputBridge`. Usługa `G7InputBridge` działa jako **LocalSystem**; zwykli użytkownicy mogą ją tylko sprawdzać, włączać, wyłączać, wstrzymywać i zmieniać siłę wibracji. Instalator dodaje **HidHide**, środowisko **Microsoft GameInput** (instalowane tylko wtedy, gdy w systemie go nie ma) i wirtualne USB **usbip-win2** (przez HIDMaestro). Gdy mostek działa, przed grami ukrywane są tylko starsze interfejsy XInput/HID odbiornika; po zatrzymaniu mostek zdejmuje swoją regułę. Program nie aktualizuje firmware i nie zmienia przypisań przycisków. Zapisuje w padzie tylko ustawienia z tabeli powyżej i tylko wtedy, gdy je zmienisz. Jedyne połączenie z siecią to sprawdzanie aktualizacji na GitHubie.

**Odinstalowanie:** Ustawienia Windows → Aplikacje → Zainstalowane aplikacje → G7 InputBridge. Wspólne sterowniki HidHide/USB zostają, bo mogą ich używać inne programy.

## Problemy

| Objaw | Co zrobić |
| --- | --- |
| Czekam na G7 Pro | Włącz pada, nie odłączaj odbiornika, zamknij Nexusa. |
| Pad nadal ukryty po awarii | Włącz mostek raz i wyłącz; program o tym ostrzega. |
| Gra spoza Steama nie widzi pada | Wstrzymaj mostek (View + Menu przez 2 s) albo dodaj grę do Steama. |
| Gyro lub tylne przyciski nic nie robią | Włącz Steam Input dla gry i przypisz te wejścia. |
| Instalacja się nie udaje | Zobacz `%PROGRAMDATA%\G7InputBridge\setup-error.txt` i log Inno Setup w `%TEMP%`. |

Przy zgłaszaniu problemu użyj **Zapisz diagnostykę** i przejrzyj plik przed publikacją.

To niezależny projekt społeczności, niezwiązany z GameSir, Valve, Microsoft ani Nefarius.
