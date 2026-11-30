# Audyt G7Bridge (fork Rayekkk/G7InputBridge, commit 5e8b3a1, wersja 1.3.0-rc.2)

**Co robi repo:** G7Bridge to aplikacja z ikoną w zasobniku plus usługa Windows działająca na koncie LocalSystem. Usługa czyta pada GameSir G7 Pro przez odbiornik 2.4 GHz (Microsoft GameInput i natywny kanał producenta GIP, w tym gyro). Następnie wystawia wirtualny „Steam Controller 2026” przez HIDMaestro i usbip-win2, a fizycznego pada ukrywa przed grami za pomocą HidHide.
**Założone obciążenie:** jeden użytkownik, jeden pad, sesje grania trwające godziny.

## Bezpieczeństwo i pochodzenie binarek (wynik: OK)

- **Podpisy dołączonych binarek są ważne.** GameInputRedist.dll i .msi podpisał Microsoft, HidHide_1.5.230_x64.exe podpisał Nefarius, a UsbDk_1.0.22_x64.msi Red Hat. Hash HidHide zgadza się z przypiętym w kodzie, a instalator sprawdza go jeszcze raz przed uruchomieniem.
- **HIDMaestro nie leży w repo.** Skrypt pobiera go z oficjalnego wydania i sprawdza przypięte SHA-256 zarówno archiwum, jak i biblioteki DLL.
- **libusb-1.0.dll jest niepodpisany i nie zweryfikowałem go z wydaniem upstream.** W działającej aplikacji jest martwy (punkt 9), ale trafia do instalatora.
- **Aplikacja nie łączy się z siecią w trakcie działania.** W kodzie produkcyjnym nie ma HttpClient, WebRequest ani socketów.
- **Uprawnienia usługi są wąskie.** Zwykli użytkownicy mogą ją tylko uruchomić i zatrzymać. Folder ProgramData\G7Bridge ma ACL: SYSTEM i Administratorzy mają pełny dostęp, właściciel tylko odczyt. Nie ma potoku IPC ani innego kanału, przez który użytkownik mógłby wydać usłudze polecenie.
- **HidHide jest obsłużony starannie.** Przed każdą zmianą reguł zapisywany jest dziennik `hiding.json`. Po awarii usługa przy starcie przywraca poprzedni stan i nie rusza cudzych reguł. Odmawia działania, gdy lista aplikacji w HidHide jest odwrócona.
- **Po deinstalacji sterowniki zostają.** HidHide i usbip-win2 trzeba usunąć ręcznie, jeśli nie są potrzebne. Autor zrobił to celowo, bo te sterowniki mogą być współdzielone z innymi programami.
- **Autostart włącza się domyślnie** przy pierwszym uruchomieniu (wpis w HKCU\Run). Można go wyłączyć w aplikacji.

## Testy

- Testy C#: **83/83 PASS** (uruchomione lokalnie).
- Testy natywne: **21/21 PASS**. Biblioteka natywna kompiluje się z `/W4 /WX` bez ostrzeżeń.
- **Czego testy nie obejmują:** pętli usługi (ukrywanie i ponowne próby), pętli `BridgeSession`, eksportów `g7_*` ani znaczników czasu ruchu.

## Ustalenia

### Do naprawy

1. **Pad cyklicznie znika i wraca przy trwałym błędzie wirtualnego wyjścia** (`src/G7Bridge.Windows/ControllerService.cs:189-207`)
   - **Co to jest:** gdy nie uda się uruchomić wirtualnego kontrolera Steam, usługa zdejmuje regułę ukrywania i po około 15 s próbuje od nowa.
   - **Problem:** nowa próba idzie ścieżką „pierwszego parowania” i kończy sesję, która dostała telemetrię. Wtedy `ConnectionGate` zeruje licznik błędów, więc limit 3 prób nigdy nie zadziała. Przy trwałym błędzie, np. po zmianie HIDMaestro, pad co około 20 s jest ukrywany, rozłączany i odkrywany, bez końca.
   - **Poprawka:** liczyć błędy wyjścia w pętli usługi i po 3 kolejnych zwolnić pada do czasu jego rozłączenia, tak jak przy `GateAction.Release`.
   - **Jeśli pominiemy:** gra co kilkanaście sekund gubi kontroler, a użytkownik nie wie dlaczego.

2. **Gyro kręci jeszcze do 150 ms po zaniku sygnału** (`src/G7Bridge.Core/InputState.cs:20,31-35`)
   - **Co to jest:** ostatnia próbka gyro uznawana jest za świeżą przez 150 ms. W tym czasie co 1-8 ms jest wysyłana do Steama z nowym znacznikiem czasu.
   - **Problem:** gyro podaje prędkość obrotu, a Steam ją sumuje w czasie. Jeśli łącze radiowe zgubi pakiety w trakcie szybkiego obrotu (500°/s), kamera „dojedzie” jeszcze nawet o około 75°.
   - **Poprawka:** osobny limit świeżości dla ruchu, około 40 ms, albo wysyłanie zerowej prędkości, gdy nie przyszła nowa próbka. Limit 150 ms dla przycisków może zostać.
   - **Jeśli pominiemy:** przy zakłóceniach 2.4 GHz celownik okazjonalnie „ucieka”.

### Warto naprawić

3. **Przyciski i gałki z odczytu Windows nigdy się nie przeterminowują** (`src/G7Bridge.Windows/GameInputTransport.cs:85-91`)
   - **Co to jest:** `GetCurrentReading` zwraca ostatni znany stan co 8 ms, więc odczyt zawsze wygląda na świeży.
   - **Problem:** jeśli łącze radiowe się zawiesi, a Windows nie zgłosi rozłączenia, wciśnięty przycisk lub wychylona gałka zostaje w grze.
   - **Poprawka:** w `Snapshot`, gdy telemetria była, a teraz jest nieświeża, ustawić neutralny stan pada (`pad=default`). Tak samo kod już robi ze spustami.
   - **Jeśli pominiemy:** postać może biec sama, aż do ponownego podłączenia.

4. **Usługa może wisieć jako „Uruchomiona” i nic nie robić** (`src/G7Bridge.Windows/ControllerService.cs:120-122,229`)
   - **Co to jest:** błąd na starcie, np. uszkodzony `service.json` albo nieudane odtworzenie reguł HidHide, jest tylko logowany i wątek roboczy się kończy.
   - **Problem:** Windows dalej widzi usługę jako działającą, więc nie restartuje jej automatycznie.
   - **Poprawka:** jeśli wątek roboczy skończy się bez prośby o zatrzymanie, wywołać `Stop()` albo `Environment.Exit(1)`.
   - **Jeśli pominiemy:** aplikacja pokazuje „usługa nie odpowiada”, dopóki użytkownik jej ręcznie nie wyłączy i włączy.

5. **Znaczniki czasu ruchu są niedokładne** (`GameInputTransport.cs:93`, `BridgeSession.cs:110`, `InputState.cs:50`)
   - **Co to jest:** czas z urządzenia jest odrzucany (`out _`). Steam dostaje czas wysłania, a orientacja liczona jest w pełnych milisekundach. Kilka pakietów odczytanych w tej samej milisekundzie gubi obrót.
   - **Problem:** jitter w gyro i niedoliczony obrót przy paczkach pakietów. Dodatkowo `ElapsedTicks*1_000_000L` przepełnia się po około 10,7 dnia ciągłej sesji.
   - **Poprawka:** przekazywać czas z urządzenia razem z pakietem i używać go w obu miejscach.
   - **Jeśli pominiemy:** gyro jest mniej płynne niż mogłoby być.

6. **Stary błąd fabryki natywnej blokuje gyro po ponownym podłączeniu** (`src/G7Bridge.Native/VendorGip.cpp:326`)
   - **Co to jest:** `OpenVendorChannel` przerywa czekanie, gdy globalny `LastError()` fabryki zawiera błąd.
   - **Problem:** ten błąd zostaje z poprzedniej sesji, np. po wypięciu odbiornika. Nowa sesja od razu kończy się komunikatem „Additional GameSir channel denied” i działa bez gyro.
   - **Poprawka:** zapamiętać stan na wejściu i reagować tylko na błędy, które pojawiły się później, albo czyścić `lastError` na starcie.
   - **Jeśli pominiemy:** czasem po przepięciu gyro nie działa, aż do restartu usługi.

7. **Pusta lista urządzeń w trakcie ponownego wykrywania USB** (`src/G7Bridge.Native/GipDevices.h:13-15`)
   - **Co to jest:** kod najpierw pyta Windows o rozmiar listy urządzeń, a potem o samą listę.
   - **Problem:** przy przełączaniu 100A na 106B lista między tymi wywołaniami się zmienia. Drugie wywołanie zwraca „bufor za mały”, a kod oddaje pustą listę. `g7_open_v2` zgłasza wtedy błędny komunikat „duplikat”.
   - **Poprawka:** powtórzyć parę wywołań kilka razy, dopóki wynik to `CR_BUFFER_SMALL`.
   - **Jeśli pominiemy:** sporadyczne nieudane starty sesji.

8. **Jeden martwy kontroler psuje skanowanie wszystkich** (`src/G7Bridge.Native/VendorGip.cpp:188`)
   - **Co to jest:** sprawdzenie `IsConnected()` to wywołanie WinRT, które po twardym wypięciu może rzucić wyjątek.
   - **Problem:** wyjątek wychodzi z całej pętli, więc martwy kontroler nigdy nie jest usuwany, a każda kolejna próba otwarcia się nie udaje.
   - **Poprawka:** try/catch wokół sprawdzenia każdego kontrolera; wyjątek traktować jako rozłączenie.
   - **Jeśli pominiemy:** po wypięciu odbiornika trzeba restartować usługę.

9. **Martwy kod i zbędne binarki w instalatorze** (`UsbTransport.cs`, `HidTransport.cs`, `BridgeSession.cs:159-225`, `MainForm.cs`, `ControllerProbeForm.cs`, `vendor/libusb-1.0.dll`, `vendor/drivers/UsbDk_1.0.22_x64.msi`, `vendor/sources/libusb-1.0.30.tar.bz2`)
   - **Co to jest:** pozostałości po wcześniejszych badaniach protokołu: ścieżka UsbDk/libusb, odczyt przez HID i okna diagnostyczne. Usługa i aplikacja w zasobniku nigdy ich nie wywołują.
   - **Problem:** około 7 MB zbędnych plików trafia do instalatora, w tym niepodpisany libusb. Do tego dochodzi około 900 linii kodu do utrzymania. `HidTransport` ma też błędną deklarację `HidD_GetAttributes` (brak `MarshalAs(U1)`).
   - **Poprawka:** usunąć te pliki, gałąź UsbDk w `BridgeSession` i linię z libusb w pliku csproj.
   - **Jeśli pominiemy:** większa powierzchnia ataku i więcej kodu do czytania przy każdej zmianie.

10. **Brak testów dla najbardziej ryzykownej logiki** (`ControllerService.Run`, `BridgeSession.Run`)
    - **Co to jest:** testy obejmują tylko dekodowanie (Core) i natywny sink.
    - **Problem:** punkty 1, 3 i 4 siedzą w kodzie bez żadnego testu, więc regresja przejdzie niezauważona.
    - **Poprawka:** jeden test `ConnectionGate` z pętlą usługi wyciągniętą do Core: trwały błąd wyjścia ma doprowadzić do zwolnienia pada.
    - **Jeśli pominiemy:** poprawki punktów 1-4 mogą się później po cichu cofnąć.

### Drobne

11. **Spusty i gyro martwe po zaniku telemetrii w trakcie sesji** (`InputState.cs:26-29`)
    - **Problem:** gdy pad zaśnie i się wybudzi, a odbiornik zostaje podłączony, spusty i gyro nie działają aż do przepięcia.
    - **Poprawka:** ponownie wysłać `BeginSession`, gdy telemetria jest nieświeża dłużej niż około 1 s.

12. **`wcscpy_s` bez sprawdzenia długości** (`G7Input.cpp:175`)
    - **Problem:** identyfikator urządzenia dłuższy niż 60 znaków natychmiast zabija proces (wywołanie fast-fail).
    - **Poprawka:** dodać to samo sprawdzenie długości, które jest w `g7_enumerate`.

13. **Wibracje wygasają po 250 ms** (`SteamOutput.cs:19`)
    - **Problem:** działa to dobrze tylko wtedy, gdy Steam powtarza polecenie wibracji. Długie efekty mogą się urywać. Nie zweryfikowane na sprzęcie.

14. **Podwójna praca w pętli odczytu**
    - **Problem:** każdy pakiet jest parsowany dwa razy (`TryTelemetry`), a `Snapshot` liczony dwa razy na przebieg (`BridgeSession.cs:101,109,137`).
    - **Poprawka:** liczyć raz i użyć wyniku w obu miejscach.

15. **Drobiazgi**
    - `VersionInfoVersion=1.2.0.0` w `G7Bridge.iss` nie zgadza się z wersją 1.3.0.
    - Komunikaty błędów w skryptach budowania są po holendersku.
    - Do `wcscpy_s` i `noexcept` w `g7_vendor_status`: brak try/catch przy alokacji.

Pominąłem 3 mniejsze ustalenia z części natywnej: odpięcie cudzej skrzynki odbiorczej w `~VendorChannel`, błąd „duplikat” zamiast „rozłączone” przy zerze urządzeń i mylący kod wibracji po nieudanym przygotowaniu kanału.

## Status poprawek (gałąź fix/audit-robustness)

- **1:** naprawione. `ConnectionGate.OutputFailed` po 3 błędach wyjścia zwalnia pada, do testu dopisany przypadek.
- **2:** naprawione. Gyro wysyłane jest najwyżej 40 ms po ostatniej próbce, przyciski nadal 150 ms. Dopisany test.
- **3:** naprawione w złagodzonej formie. Pad jest neutralizowany po 500 ms ciszy telemetrii. Autor celowo zostawia gałki z Windows przy krótkich przerwach i ma na to test. Dopisany test zawieszonego łącza. Usługa ponownie wysyła `BeginSession`, gdy telemetria milczy dłużej niż 1 s (to także punkt 11).
- **4:** naprawione. Wątek roboczy zakończony bez żądania zatrzymania kończy proces, a instalator ustawia odzyskiwanie usługi: dwa restarty po 5 s i 30 s.
- **5:** naprawione częściowo, czyli przepełnienie znacznika czasu. **Korekta audytu:** kanał producenta nie ma znacznika czasu z urządzenia. Natywny `g7_read` stempluje telemetrię w chwili odczytu, więc nie ma czego przekazywać dalej. Utrata próbek przy paczkach dotyczy tylko pola orientacji, a nie prędkości gyro, z której korzysta Steam.
- **6, 7, 8:** naprawione w kodzie natywnym.
- **Testy:** C# 86/86, natywne 15/15 i 21/21. Aplikacja buduje się z ostrzeżeniami traktowanymi jak błędy (`TreatWarningsAsErrors`, `/W4 /WX`) bez ostrzeżeń.
- **Nie przetestowane na sprzęcie.**

## Werdykt

Kod jest staranny i bezpieczny w sensie złośliwości: nie ma sieci ani ukrytych akcji, binarki są podpisane, a reguły HidHide są odtwarzalne po awarii. Do grania nadaje się już teraz. Przed codziennym używaniem naprawiłbym najpierw punkty 2 (gyro po zaniku sygnału) i 1 (pętla ukrywania).

**Lean:** około -900 linii, -2 dołączone binarki (libusb, UsbDk) i -1 archiwum źródeł.

## Nie sprawdzone

- Nie uruchamiałem aplikacji, usługi, instalatora ani niczego na sprzęcie.
- Nie czytałem wnętrza HIDMaestro, usbip-win2 i GameInput.
- Nie porównałem libusb-1.0.dll z oficjalnym wydaniem.
- Plików UI (`TrayIcons`, `ControllerDiagram`, `ServiceForm`) nie analizowałem w całości.
- Nie wiem, jak zachowuje się wirtualny kontroler po twardym ubiciu procesu usługi.

---

# Audyt 2: stabilność i przewidywalność (gałąź fix/audit-robustness, commit 428c1de)

Zakres: przegląd poprawek z audytu 1, aplikacja w zasobniku i cykl życia (instalacja, aktualizacja, deinstalacja, wylogowanie, awaria usługi) oraz pozostałe ścieżki działania (przełączanie trybu USB, wyjście do Steama, HIDMaestro). Testy offline: 86/86. Najważniejsze ustalenia sprawdziłem ręcznie w kodzie.

## Krytyczne (do naprawy)

1. **Aplikacja pokazuje „Wyłączone”, a pad nadal jest ukryty** (`ServiceForm.cs:124`)
   - HidHide zapisuje swoje reguły na stałe, więc przetrwają one także restart Windows. Usługa może zginąć, zanim po sobie posprząta: przy awarii kodu natywnego, przy wymuszonym zamknięciu podczas wyłączania Windows albo po trzecim zatrzymaniu bez polecenia. Wtedy reguła i plik `hiding.json` zostają na dysku.
   - Interfejs mówi wtedy „fizyczny kontroler dostępny”, a gry go nie widzą. Regułę zdejmuje dopiero ponowne włączenie mostka.
   - **Poprawka:** w gałęzi Stopped sprawdzić, czy istnieje `hiding.json`, i pokazać ostrzeżenie albo wywołać sprzątanie.

2. **Aplikacja blokuje wylogowanie i wyłączenie Windows** (`ServiceForm.cs:254-262`)
   - `OnClosing` zawsze anuluje zamknięcie, także przy `CloseReason.WindowsShutDown`.
   - Drugie żądanie zamknięcia w trakcie pierwszego zamyka okno przed zatrzymaniem usługi.
   - **Poprawka:** przy zamykaniu Windows wysłać `Stop()` bez czekania. Gdy zamykanie już trwa, ustawić `e.Cancel=true`.

3. **Regresja z mojej poprawki 3: odmowa sygnału podtrzymania w trakcie sesji zostawia pad w neutralu** (`BridgeSession.cs:93-97` i `InputState.cs`)
   - Bez sygnałów podtrzymania telemetria staje. Po 500 ms `linkLost` zeruje cały pad, a ponowienie `BeginSession` wymaga włączonych sygnałów, więc nie nastąpi.
   - **Poprawka:** neutralizować pad tylko wtedy, gdy strumień producenta jest oczekiwany, albo zakończyć sesję po kilku nieudanych ponowieniach.

4. **Brak limitu czasu przy tworzeniu wirtualnego kontrolera** (`ControllerService.cs:204`, `BridgeSession.StopAsync`)
   - Gdy HIDMaestro zawiśnie, pętla usługi przestaje się odzywać, a zatrzymanie trwa aż do limitu SCM.
   - **Poprawka:** `WaitAsync` z limitem czasu.

5. **Błąd wirtualnego wyjścia kończy całą sesję wejścia** (`BridgeSession.cs:116`)
   - `Submit` działa pod blokadą `sync` i bez try/catch, więc wyjątek z HIDMaestro przerywa pętlę odczytu.
   - **Poprawka:** try/catch; przy błędzie `steam=null`. Usługa i tak ponawia wyjście co 15 s.

## Ważne

6. **Wyjście z aplikacji może pominąć zatrzymanie usługi:** wyjątek z `controller.StopAsync()` pomija `svc.Stop()` (`ServiceForm.cs:258-259`).
7. **Uszkodzony `hiding.json`:**
   - plik zapisywany jest bez zamiany atomowej,
   - nieczytelny plik blokuje start usługi, aktualizację i deinstalację (`PhysicalHideLease.cs:91,104`).
8. **Przejściowe błędy liczone jako błędy wyjścia.** Trzy takie błędy zwalniają pada.
   - Przykłady: zablokowany plik konfiguracji Steama, niełapany `JsonException`, chwilowy brak ruchu (`InvalidOperationException`).
   - Pliki: `ControllerService.cs:204-208`, `SteamIdentity.cs:23-29`.
9. **Niespójne PID odbiornika:**
   - Katalog akceptuje 106B, 109B i 109C.
   - Skaner, filtr usługi i kod natywny akceptują tylko 106B.
   - Pliki: `G7DeviceCatalog.cs:10`, `ReceiverPresence.cs:7-8`, `ControllerService.cs:160`.
10. **Drugi użytkownik Windows:**
    - brak dostępu do usługi jest pokazywany jako „Nie zainstalowano”,
    - instalacja z aplikacji odbiera usługę pierwszemu użytkownikowi (`ServiceForm.cs:85`, `ServiceSetup.cs:77`).
11. **Stary błąd zostaje w interfejsie:** `lastProblem` nie jest czyszczony po osiągnięciu stanu Ready (`ServiceForm.cs:112,122`).
12. **Wibracje:** jeden nieudany `SetRumble(0)` wyłącza je do końca sesji, przez co silniki mogą zostać włączone (`BridgeSession.cs:119-121`).
13. **Nexus w trakcie sesji:** uruchomienie GameSir Nexus podczas sesji nie jest wykrywane (`ControllerService.cs:134`).
14. **Ponawianie `BeginSession`:** co sekundę bez końca, bez narastających odstępów i bez logu (`BridgeSession.cs:86-88`, z mojej poprawki).

## Drobne

15. **Niestabilna lokalizacja USB:** daje niekończącą się pętlę co około 7 s (`G7SessionSetup.cs:20`).
16. **Przełącznik w stanie przejściowym:** włącz/wyłącz w trakcie zatrzymywania lub uruchamiania usługi (`ServiceForm.cs:108-109`).
17. **Zapis diagnostyki:** brak obsługi błędu zapisu (`ServiceForm.cs:251`).
18. **Konstruktor `SteamOutput`:** przy błędzie nie zwalnia `controller` (`SteamOutput.cs:33-35`).
19. **Ciche fallbacki:** brak `TRITON_FW_TS` i zmienione klucze profilu HIDMaestro nie dają żadnego ostrzeżenia.
20. **Pozostałe:**
    - mylący komunikat po zwolnieniu pada z powodu błędu wyjścia,
    - `ErrorAfter` może przegapić błąd (lepszy byłby osobny licznik),
    - zatrzymanie w trakcie `StartSteam` liczone jako błąd,
    - autostart czyszczony tylko dla konta wykonującego deinstalację,
    - mieszane języki komunikatów.

## Sprawdzone i poprawne

- **Moje poprawki z audytu 1:**
  - `break` w pętli nie omija sprzątania,
  - `Environment.Exit` uruchamia się dopiero po zdjęciu reguł HidHide,
  - `sc failure` ma poprawną składnię,
  - progi 40 i 500 ms działają poprawnie,
  - ponawianie listy USB jest poprawne.
- **Bezpieczeństwo wątków w `BridgeSession`:** dostęp do wspólnego stanu jest poprawnie chroniony.
- **Kolejność zamykania:** Steam nie widzi dwóch padów naraz.
- **Zasoby interfejsu:** uchwyty ikon i timery są zwalniane, kliknięcia async obsługują wyjątki, a plik statusu jest odczytywany bezpiecznie.

## Nie sprawdzone

- Wnętrze HIDMaestro.
- Zachowanie firmware: przerwy w strumieniu przy żywym łączu i samoczynne wygasanie wibracji.
- Uśpienie i wznowienie komputera na sprzęcie.
- Czas, po jakim Windows ubija usługę przy wyłączaniu.
