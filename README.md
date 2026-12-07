# GreenCharge: backend

API dla kierowcy samochodu elektrycznego. Pokazuje, jak "zielony" będzie miks energetyczny Wielkiej Brytanii w najbliższych dniach, wyszukuje najczystszy moment na ładowanie i obsługuje rezerwacje ładowarek.

- Frontend: [green-charge-frontend](https://github.com/DawidWy/green-charge-frontend)
- Wdrożona aplikacja: https://greenchargeweb25484.z36.web.core.windows.net/
- Wdrożone API (dokumentacja Scalar): (https://green-charge-api.bluesand-39edb408.polandcentral.azurecontainerapps.io/docs)

## Stack

| Obszar | Technologia |
|---|---|
| Runtime | .NET 10, ASP.NET Core Minimal API |
| Baza danych | PostgreSQL 17 (produkcyjnie [Neon](https://neon.tech)), EF Core 10 + Npgsql |
| Zewnętrzne API | [Carbon Intensity API](https://carbonintensity.github.io/api-definitions/) przez `HttpClient` z `Microsoft.Extensions.Http.Resilience` (Polly) |
| Dokumentacja API | OpenAPI (generowane przy buildzie do [openapi/v1.json](openapi/v1.json)) + [Scalar](https://scalar.com) pod `/docs` |
| Testy | xUnit, Shouldly, `FakeTimeProvider`, `WebApplicationFactory`, Testcontainers (PostgreSQL) |
| Wdrożenie | Docker, Azure Container Apps + Azure Container Registry, GitHub Actions |

## Uruchomienie lokalnie

Wymagania: .NET SDK 10 i Docker.

```bash
# 1. Baza danych (PostgreSQL 17 na localhost:5432, użytkownik/hasło/baza: greencharge)
docker compose up -d

# 2. API na http://localhost:5080 (profil "http")
dotnet run --project src/GreenCharge.Api --launch-profile http
```

W środowisku `Development` aplikacja przy starcie sama stosuje migracje EF Core i dodaje przykładowe ładowarki. Dokumentacja z konsolą do wywoływania endpointów jest pod http://localhost:5080/docs, a adres `/` na nią przekierowuje.

Testy:

```bash
dotnet test GreenCharge.slnx
```

Testy integracyjne uruchamiają własny kontener PostgreSQL (Testcontainers), więc wystarczy działający Docker. Baza z `docker compose` nie jest do nich potrzebna.

### Konfiguracja

| Klucz (zmienna środowiskowa) | Opis | Domyślnie |
|---|---|---|
| `ConnectionStrings__GreenCharge` | Connection string w formacie Npgsql `Host=...;Database=...;Username=...;Password=...` (nie URI `postgresql://`) | lokalna baza z `docker-compose.yml` (tylko Development) |
| `Cors__AllowedOrigins__0`, `__1`, … | Adresy frontendu, które mogą wołać API | `http://localhost:5173`, `http://localhost:4173` (Development) |
| `CarbonIntensity__FreshFor` | Jak długo dane z Carbon Intensity są serwowane z cache | `00:15:00` |
| `CarbonIntensity__StaleFallbackFor` | Jak stare dane z cache mogą być zwrócone, gdy API nie działa | `02:00:00` |
| `CarbonIntensity__AttemptTimeout` | Timeout pojedynczej próby wywołania API | `00:00:10` |

## API

| Metoda | Ścieżka | Opis |
|---|---|---|
| GET | `/api/energy-mix` | Średni udział każdego paliwa i czystej energii dla dziś, jutra i pojutrza (dni brytyjskie), z oznaczeniem najczystszego dnia i informacją, czy dane są kompletne |
| GET | `/api/energy-mix/intervals` | Wszystkie półgodzinne interwały prognozy (do wykresów na frontendzie) |
| GET | `/api/charging-window?hours=1..6[&chargerId=]` | Najczystsze okno ładowania: początek, koniec, średni udział czystej energii. Z `chargerId` pomija terminy zajęte na tej ładowarce |
| GET | `/api/chargers` | Lista ładowarek |
| GET | `/api/chargers/{id}` | Jedna ładowarka |
| GET | `/api/chargers/{id}/reservations?from=&to=` | Zajęte terminy ładowarki (do kalendarza); `isMine` oznacza własne rezerwacje |
| POST | `/api/reservations` | Utworzenie rezerwacji `{ chargerId, start, durationHours }` |
| GET | `/api/reservations/mine` | Moje aktywne, jeszcze niezakończone rezerwacje |
| GET | `/api/reservations/mine/export.ics` | Eksport moich rezerwacji do kalendarza (iCalendar) |
| GET | `/api/reservations/mine/export.csv` | Eksport moich rezerwacji do CSV |
| DELETE | `/api/reservations/{id}` | Anulowanie rezerwacji |
| GET | `/health` | Health check |

Endpointy rezerwacji wymagają nagłówka `X-Client-Id` (UUID). Błędy wracają jako [ProblemDetails](https://www.rfc-editor.org/rfc/rfc9457) z polem `code`, np. `RESERVATION_CONFLICT`, `START_IN_PAST` albo `CARBON_API_UNAVAILABLE`. Pełna lista kodów jest w [ErrorCodes.cs](src/GreenCharge.Domain/ErrorCodes.cs), a cały kontrakt w [openapi/v1.json](openapi/v1.json).

## Struktura

```
src/
  GreenCharge.Domain/          # czysta logika: miks, okno ładowania, reguły rezerwacji, czas UK (bez zależności)
  GreenCharge.Infrastructure/  # klient Carbon Intensity + cache, EF Core / PostgreSQL, ReservationService
  GreenCharge.Api/             # endpointy, kontrakty, mapowanie błędów na ProblemDetails, eksport ICS/CSV
tests/
  GreenCharge.Domain.Tests/          # testy jednostkowe domeny + test architektury
  GreenCharge.Api.IntegrationTests/  # testy HTTP na prawdziwym PostgreSQL i atrapie Carbon Intensity API
  Fixtures/generation-3days.json     # prawdziwa odpowiedź Carbon Intensity API (5.12.2026)
db/init.sql                    # idempotentny skrypt SQL wygenerowany z migracji (używany przy wdrożeniu)
openapi/v1.json                # kontrakt API, z którego frontend generuje typy
```

Zależności idą w jednym kierunku: `Api → Infrastructure → Domain`. Domena nie zna EF Core ani HTTP, czego pilnuje [ArchitectureTests.cs](tests/GreenCharge.Domain.Tests/ArchitectureTests.cs), więc obliczenia testuje się szybko, bez bazy i sieci.

## Najważniejsze decyzje

### Wybór technologii

.NET z Minimal API daje silne typowanie, wbudowane DI, ProblemDetails, OpenAPI i `TimeProvider`, dzięki któremu logikę zależną od czasu łatwo przetestować. Przy kilkunastu endpointach kontrolery dodałyby tylko kod.

PostgreSQL pozwala zapisać regułę „terminy jednej ładowarki nie mogą się nakładać” jako ograniczenie bazy (`EXCLUDE USING gist`). Hostuję go na Neonie, który ma darmowy plan.

Kontrakt `openapi/v1.json` generuje się przy każdym buildzie i trafia do repozytorium. Frontend tworzy z niego typy TypeScript (`npm run gen:api`), więc zmiana API, która psuje frontend, wychodzi już przy kompilacji.

### Miks energetyczny i czas

„Dziś”, „jutro” i „pojutrze” to doby brytyjskie (Europe/London). Latem doba zaczyna się o 23:00 UTC poprzedniego dnia, a dni zmiany czasu mają 46 lub 50 interwałów zamiast 48. Przeliczenia są w [UkTime.cs](src/GreenCharge.Domain/Time/UkTime.cs).

Interwał należy do dnia, w którym się zaczyna. Carbon Intensity API dokleja na początku interwał kończący się na żądanym `from` (23:30-00:00 poprzedniego dnia), więc klient go odrzuca.

Prognoza zwykle kończy się po południu pojutrza. Każdy dzień zwraca `intervalCount`, `expectedIntervalCount` i `isComplete`, dzięki czemu frontend może napisać „dane niepełne, 34 z 48 półgodzin”. Średnia liczy się z dostępnych interwałów. Dzień bez danych ma same zera i nie może zostać najczystszym.

Udział czystej energii to suma średnich udziałów biomass, nuclear, hydro, wind i solar ([FuelType.cs](src/GreenCharge.Domain/Energy/FuelType.cs)).

### Okno ładowania

Okno jest szukane od jutra 00:00 do końca pojutrza (czas UK), w granicach dostępnej prognozy, i może przechodzić przez północ. [ChargingWindowFinder.cs](src/GreenCharge.Domain/Energy/ChargingWindowFinder.cs) przesuwa okno o długości `hours × 2` interwałów w czasie O(N). Okno nie obejmuje luk w danych i nie wychodzi poza ostatni interwał. Przy remisie wygrywa wcześniejsze okno, z tolerancją na błędy zaokrągleń.

Gdy prognoza nie ma odpowiednio długiego ciągłego fragmentu, API zwraca 404 `CHARGING_WINDOW_NOT_FOUND`.

### Awarie Carbon Intensity API

Odpowiedź jest trzymana w cache przez 15 minut. Prognoza nie zmienia się częściej, a wszystkie endpointy korzystają z tych samych danych. Po północy UK cache odświeża się od razu. Klient HTTP ma retry z backoffem, timeout pojedynczej próby i circuit breaker.

Kiedy API nie odpowiada, backend zwraca dane z cache nie starsze niż 2 godziny z flagą `isStale: true`, a frontend wyświetla ostrzeżenie. Bez danych w cache odpowiedzią jest 503 `CARBON_API_UNAVAILABLE`. Ten sam kod dostaje błędny JSON z API, żeby klient nie widział 500. Nieznane paliwa (gdyby API dodało nowe) są pomijane.

### Rezerwacje

Zadanie nie wymaga kont, więc nie ma logowania. Przeglądarka generuje UUID i wysyła go w nagłówku `X-Client-Id`. Backend używa go do listy „moje rezerwacje” i do sprawdzenia, czy rezerwację anuluje jej właściciel. To tylko rozdziela użytkowników i nie chroni przed kimś, kto zna cudzy identyfikator. Endpoint zajętości ładowarki nie zwraca identyfikatorów cudzych rezerwacji, a próba anulowania cudzej kończy się 404, więc nie da się sprawdzić, czy dany id istnieje. Żeby przejść na prawdziwe konta, wystarczy wymienić jeden filtr ([ClientIdFilter.cs](src/GreenCharge.Api/Clients/ClientIdFilter.cs)).

Rezerwacja nie może zaczynać się w przeszłości, zaczyna się o pełnej godzinie albo o wpół do (ta sama siatka co interwały prognozy) i trwa od 1 do 6 pełnych godzin. Walidacja zwraca wszystkie złamane reguły naraz, żeby formularz pokazał je razem. Zakresy są półotwarte `[start, end)`, więc rezerwacje 10:00-12:00 i 12:00-14:00 ze sobą nie kolidują.

Za brak nakładania się odpowiada baza: ograniczenie `EXCLUDE USING gist (charger_id WITH =, tstzrange(start_utc, end_utc) WITH &&) WHERE status = 'Active'` działa też przy równoległych żądaniach. Tworzenie rezerwacji na jednej ładowarce dodatkowo serializuje `pg_advisory_xact_lock`, dzięki czemu równoległe żądania dostają 409 z opisem konfliktu zamiast deadlocka. Jeden z testów wysyła 10 równoległych żądań na ten sam termin i sprawdza, że powstaje dokładnie jedna rezerwacja.

Odpowiedź 409 zawiera kolidujące terminy i `nextFreeStart`, czyli najbliższy wolny start o tej samej długości. Frontend pokazuje go jako przycisk „Zarezerwuj od …”.

Anulowanie ustawia `status = Cancelled` i `cancelled_at_utc`. Wiersz zostaje w bazie, a zwolniony termin można od razu zarezerwować ponownie. Anulować można tylko rezerwację, która się jeszcze nie zaczęła (inaczej 409 `RESERVATION_ALREADY_STARTED`). Ponowne anulowanie zwraca 204.

Czasy są zapisywane w UTC (`timestamptz`). Ograniczenia `CHECK` w bazie pilnują długości, pełnych godzin i wyrównania startu, więc błędnej rezerwacji nie wstawi też ręczny `INSERT`.

### Baza danych i wdrożenie

Schemat powstaje z migracji EF Core. Lokalnie i w testach aplikacja stosuje je sama. Na produkcji pipeline uruchamia przed wdrożeniem nowej wersji skrypt [db/init.sql](db/init.sql), wygenerowany przez `dotnet ef migrations script --idempotent`. Skrypt łączy się z Neonem bezpośrednio, bo DDL nie powinien iść przez PgBouncer, i można go uruchamiać przy każdym wdrożeniu. Zawiera też dane startowe: 5 ładowarek w różnych lokalizacjach, o mocy od 11 do 150 kW, ze złączami Type 2 i CCS.

Npgsql w komunikacie o błędnym connection stringu wypisuje cały connection string, razem z hasłem. Dlatego [ConnectionStringValidator.cs](src/GreenCharge.Infrastructure/Persistence/ConnectionStringValidator.cs) sprawdza go przy starcie i zatrzymuje aplikację z komunikatem bez hasła.

[deploy.yml](.github/workflows/deploy.yml) po pushu na `main` uruchamia testy, migruje bazę Neon, buduje obraz i wysyła go do ACR, tworzy nową rewizję w Azure Container Apps i na końcu sprawdza `/health`. GitHub loguje się do Azure przez OIDC, więc w repozytorium nie ma sekretów Azure, a connection string jest w Key Vault. Obraz runtime to wersja chiseled (bez powłoki, użytkownik bez roota). Aplikacja skaluje się od 0 do 2 instancji.

## Testy

Testy prowadzone są przede wszystkim tam, gdzie błąd kosztowałby najwięcej albo trudno go zauważyć ręcznie.

1. Obliczenia domenowe. Są to szybkie testy jednostkowe bez I/O:
   - średnie dzienne, udział czystej energii, najczystszy dzień, niepełne dni, interwał z poprzedniego dnia, dni zmiany czasu (46/50 interwałów);
   - okno ładowania: liczba interwałów na godzinę, przejście przez północ, granice zakresu, luki w danych, remisy, pomijanie zajętych terminów ładowarki;
   - reguły rezerwacji: przeszłość, wyrównanie do półgodziny, od 1 do 6 h, sąsiednie i nakładające się zakresy, wyznaczanie `nextFreeStart`;
   - czas UK: lato i zima, doby 23- i 25-godzinne.

   Część z nich liczy na prawdziwej, niepełnej odpowiedzi API zapisanej w [tests/Fixtures/generation-3days.json](tests/Fixtures/generation-3days.json).
2. Klient Carbon Intensity API z atrapą `HttpMessageHandler`: zakresy dat w URL, odrzucanie doklejonego interwału, błędy HTTP, błędny JSON, brak sieci, 15-minutowy cache, dane zapasowe do 2 h i odświeżenie po północy.
3. Testy HTTP na prawdziwym PostgreSQL (Testcontainers): scenariusz „rezerwacja, konflikt 409, anulowanie, ponowna rezerwacja”, kody błędów, izolacja klientów, eksport ICS i CSV, 10 równoległych rezerwacji tego samego terminu oraz bezpośredni test ograniczenia `EXCLUDE`. Te zachowania zależą od transakcji, blokad i ograniczeń bazy, których baza w pamięci nie ma.

Czasem w testach steruje `FakeTimeProvider`, więc wynik nie zależy od daty uruchomienia. CI ([ci.yml](.github/workflows/ci.yml)) buduje projekt i uruchamia wszystkie testy przy każdym pushu i PR. Ostrzeżenia kompilatora są traktowane jak błędy.

## Dodatki

- Eksport rezerwacji do kalendarza (`.ics`) i do CSV. Plik CSV ma BOM, żeby Excel poprawnie odczytał polskie znaki.
- Okno ładowania dla konkretnej ładowarki (`chargerId`), czyli najczystszy termin, który da się od razu zarezerwować.
- `nextFreeStart` w odpowiedzi 409 z najbliższym wolnym terminem.
- Endpoint z interwałami półgodzinnymi, z którego frontend rysuje wykres udziału czystej energii.
- Cache, retry i circuit breaker dla zewnętrznego API oraz dane zapasowe z flagą `isStale`.
- Brak podwójnych rezerwacji zagwarantowany przez bazę i sprawdzony równoległymi żądaniami.
- Błędy z kodem, który frontend tłumaczy na polski i angielski.
- Interaktywna dokumentacja API (Scalar) i kontrakt OpenAPI generowany przy buildzie.
- CI/CD z migracją bazy, testem `/health` po wdrożeniu i usuwaniem starych obrazów z rejestru.
