---
title: "Sieć, serializacja"
weight: 90
---

## Tutorial 9: Sieć, serializacja

Zakres tego laboratorium obejmuje komunikację między programami przez sieć: protokół TCP (`TcpListener`, `TcpClient`, `NetworkStream`), dzielenie strumienia bajtów na wiadomości (ramki, ang. *framing*), serializację obiektów do formatu JSON (`System.Text.Json`) i do formatu binarnego (`BinaryWriter`, `BinaryReader`, `BinaryPrimitives`), serwery obsługujące wielu klientów współbieżnie oraz protokół UDP (`UdpClient`, rozgłaszanie – ang. *broadcast*).

Na warsztacie 8 program do śledzenia promieni wykorzystywał wszystkie rdzenie jednego komputera. Dziś pracę wykona wiele procesów naraz: **serwer** podzieli obraz na kafelki i wyśle je przez sieć do **procesów roboczych** (ang. *workers*), które je wyrenderują i odeślą piksele.

Więcej szczegółów można znaleźć w wykładach: [Sieć]({{< ref "/lectures/10.ipc/network" >}}), [TCP]({{< ref "/lectures/10.ipc/tcp" >}}), [UDP]({{< ref "/lectures/10.ipc/udp" >}}) oraz [Serializacja]({{< ref "/lectures/10.ipc/serialization" >}}).

### Adresy, porty i protokoły

Program na innym komputerze jest identyfikowany przez **adres IP** (`127.0.0.1` – *localhost* – oznacza ten sam komputer) oraz **port** – liczbę od `0` do `65535`, która wybiera jeden z programów nasłuchujących na tym komputerze. W .NET taką parę reprezentuje `IPEndPoint`.

- **TCP** – *połączenie* między dwoma programami. Dane docierają niezawodnie i w kolejności, jako ciągły **strumień bajtów**.
- **UDP** – pojedyncze *datagramy*, bez połączenia. Datagram może zostać utracony, zduplikowany lub dotrzeć w innej kolejności, ale można go wysłać do wszystkich komputerów w sieci lokalnej jednocześnie (*rozgłaszanie*, ang. *broadcast*).

Większość usług w Internecie używa HTTP – protokołu zbudowanego na TCP; w .NET jest on dostępny przez `HttpClient`. Dziś zaprojektujemy własny protokół bezpośrednio na TCP.

> [!WARNING]
> Gdy program po raz pierwszy zaczyna nasłuchiwać na połączenia, Windows pyta, czy przepuścić go przez zaporę sieciową. Zezwól na dostęp przynajmniej w sieciach prywatnych.

### TCP w .NET

Serwer czeka na klientów za pomocą `TcpListener`; klient łączy się za pomocą `TcpClient`. Następnie każda ze stron otrzymuje `NetworkStream` – zwykły `Stream` (warsztat 6) połączony z drugą stroną:

```csharp
// Server
var listener = new TcpListener(IPAddress.Any, 5000); // any network interface, port 5000
listener.Start();
using TcpClient client = await listener.AcceptTcpClientAsync(); // waits for a client
NetworkStream stream = client.GetStream();
byte[] buffer = new byte[100];
int read = await stream.ReadAsync(buffer); // 0 = the client closed the connection

// Client
using var client = new TcpClient();
await client.ConnectAsync("127.0.0.1", 5000);
await client.GetStream().WriteAsync("Hello"u8.ToArray());
```

`ReadAsync` zwraca **tyle bajtów, ile do tej pory dotarło**. TCP zachowuje kolejność bajtów, ale nie granice zapisów.

### Serializacja za pomocą `System.Text.Json`

**Serializacja** zamienia obiekt na ciąg bajtów lub tekst, który można zapisać lub wysłać; **deserializacja** odtwarza obiekt. `JsonSerializer` odczytuje i zapisuje publiczne właściwości obiektu:

```csharp
public record Point(float X, float Y);

string json = JsonSerializer.Serialize(new Point(1, 2.5f)); // {"X":1,"Y":2.5}
Point? point = JsonSerializer.Deserialize<Point>(json);
byte[] utf8 = JsonSerializer.SerializeToUtf8Bytes(point); // the same JSON as UTF-8 bytes
```

- `JsonSerializerOptions` konfigurują serializator. Ich tworzenie jest kosztowne, więc utwórz je raz. `new JsonSerializerOptions(JsonSerializerDefaults.Web)` używa nazw w stylu `camelCase` i odczytu bez rozróżniania wielkości liter.
- Atrybuty pozwalają dostroić wynik: `[JsonIgnore]` pomija właściwość, a `[JsonPropertyName("x")]` zmienia jej nazwę.
- Aby utworzyć obiekt, deserializator używa publicznego konstruktora bezparametrowego, a następnie ustawia właściwości, albo jedynego publicznego konstruktora, którego nazwy parametrów odpowiadają właściwościom (tak jak konstruktor główny rekordu). `[JsonConstructor]` wskazuje jeden z kilku konstruktorów.

## Zadanie 1 - RenderFarm: rozproszone renderowanie

Rozwiązanie składa się z pięciu projektów:

- `RenderFarm.Tracing` – program do śledzenia promieni (gotowy),
- `RenderFarm.Protocol` – wiadomości, serializacja i ramki, wspólne dla obu programów,
- `RenderFarm.Server` – dzieli obraz na kafelki, rozdaje je i składa wynik,
- `RenderFarm.Worker` – renderuje otrzymane kafelki,
- `RenderFarm.Tests` – testy jednostkowe protokołu (gotowe).

Komunikacja serwera z procesem roboczym:

```mermaid
%%{init: {"fontFamily": "ui-monospace, SFMono-Regular, Consolas, liberation mono, Menlo, monospace"}}%%
sequenceDiagram
    participant S as Serwer
    participant W as Proces roboczy
    W->>S: Hello (nazwa, rdzenie)
    S->>W: JobMessage (scena, kamera, rozmiar kafelka)
    loop dopóki wszystkie kafelki nie będą gotowe
        S->>W: TileAssignment (kafelek)
        W->>S: piksele kafelka (binarnie)
    end
    S->>W: NoMoreWork
```

### Etap 0: Kod startowy

Pobierz poniższy kod startowy. Wszystkie klasy, nad którymi będziesz pracować, już istnieją; metody do zaimplementowania rzucają `NotImplementedException`. `RenderFarm.Tracing` to program do śledzenia promieni z warsztatu 8 z kilkoma dodatkami:

- `record struct Tile(int X, int Y, int Width, int Height)` – prostokątny fragment obrazu.
- `Camera.Tiles(int size)` – dzieli obraz na kafelki o rozmiarze `size` x `size` pikseli.
- `Camera.RenderTile(IHittable world, Tile tile)` – renderuje kafelek (za pomocą `Parallel.For`) i zwraca jego piksele wiersz po wierszu.
- `Image.SetTile(Tile tile, Vector3[] pixels)` kopiuje kafelek do obrazu, a `Image.SaveBmp(string path)` zapisuje obraz.

Serwer ma trzy polecenia:

```bash
cd RenderFarm.Server
dotnet run -- local # renders the image in this process - the reference result
dotnet run -- json # serializes the scene and reads it back
dotnet run # serves on port 5000 (serve <port> for another port)
```

```text
Rendered 640x360 in 5.1 s, saved local.bmp
```

Każdy program uruchamiaj we własnym terminalu, z katalogu jego projektu. W Riderze lub Visual Studio można uruchomić kilka konfiguracji uruchomieniowych jednocześnie.

> [!NOTE]
> #### Etap 0
> {{< filetree dir="labs/w09.networking/RenderFarm.00" >}}

### Etap 1: Serializacja sceny

Każdy proces roboczy potrzebuje sceny i kamery. Serwer wysyła je jako `RenderJob` (`RenderFarm.Protocol/RenderJob.cs`) zserializowany do JSON-a z opcjami `ProtocolJson.Options`. Polecenie `json` serializuje `RenderJob`, deserializuje go i porównuje wyniki. Uruchom je:

```text
Serialized job: 238 characters (indented copy saved to job.json)
Deserialized scene: 0 objects, camera 640x360, 100 samples per pixel
Round trip FAILED: the JSON differs
```

Scena gubi się po drodze. Otwórz `job.json` – sfery są pustymi obiektami.

> [!IMPORTANT]
> #### Serializacja polimorficzna
>
> `Scene.Objects` to `List<IHittable>`. Serializator zna tylko zadeklarowany typ `IHittable`, który nie ma właściwości, a podczas odczytu nie wiedziałby, czy utworzyć `Sphere`, czy `Plane`. Atrybuty `[JsonPolymorphic]` i `[JsonDerivedType]` na typie bazowym rejestrują typy pochodne i ich nazwy (*dyskryminatory typu*):
> ```csharp
> [JsonPolymorphic(TypeDiscriminatorPropertyName = "$type")]
> [JsonDerivedType(typeof(Circle), "circle")]
> [JsonDerivedType(typeof(Square), "square")]
> public abstract record Shape;
> ```
> Serializator zapisuje dyskryminator jako pierwszą właściwość, `{"$type":"circle","radius":1}`, i na jego podstawie wybiera typ podczas odczytu. Niezarejestrowany typ pochodny powoduje rzucenie `NotSupportedException`.

W `RenderFarm.Tracing`:

1. Oznacz `IHittable` jako typ polimorficzny z dyskryminatorem `"$type"`, rejestrując `Sphere` (`"sphere"`) i `Plane` (`"plane"`).
2. To samo zrób dla `Material`: `Lambertian` (`"lambertian"`), `Metal` (`"metal"`), `EmissiveMaterial` (`"emissive"`).
3. Oznacz `Camera.ImageHeight` atrybutem `[JsonIgnore]` – jest obliczana na podstawie szerokości i proporcji obrazu.
4. Oznacz `Scene.Objects` atrybutem `[JsonObjectCreationHandling(JsonObjectCreationHandling.Populate)]`.

> [!WARNING]
> `Scene.Objects` nie ma akcesora `set`. Domyślnie deserializator nie może przypisać listy do takiej właściwości, więc **po cichu ją pomija** – scena dociera pusta, bez żadnego błędu. `Populate` sprawia, że zamiast tego deserializator dodaje elementy do istniejącej listy.

```text
Serialized job: 1144 characters (indented copy saved to job.json)
Deserialized scene: 7 objects, camera 640x360, 100 samples per pixel
Round trip OK
```

```json
{
  "scene": {
    "objects": [
      {
        "$type": "sphere",
        "center": { "x": 0, "y": 0, "z": 0 },
        "radius": 1000,
        "mat": { "$type": "emissive", "color": { "x": 0.5, "y": 0.7, "z": 1 } }
      },
      ...
```

> [!NOTE]
> #### Etap 1
> {{< filetree dir="labs/w09.networking/RenderFarm.01" >}}

### Etap 2: Ramki

TCP dostarcza strumień bajtów, a nie wiadomości. Dwie wiadomości po 100 bajtów mogą dotrzeć jako jeden odczyt 200 bajtów, jako odczyty 1 i 199 bajtów albo w dowolnych innych kawałkach. Dlatego każdą wiadomość (*ramkę*, ang. *frame*) poprzedzimy nagłówkiem:

| Bajty | Zawartość |
|---|---|
| 0–3 | długość danych (`int`, big-endian) |
| 4 | rodzaj: `1` – wiadomość JSON, `2` – binarny kafelek (`FrameKind`) |
| 5... | dane (ang. *payload*) |

> [!IMPORTANT]
> #### Kolejność bajtów i `BinaryPrimitives`
>
> Procesory różnią się kolejnością, w jakiej przechowują bajty liczby. Procesory *little-endian* (x86, większość ARM) przechowują najpierw najmniej znaczący bajt, a *big-endian* – najbardziej znaczący. Protokoły sieciowe tradycyjnie używają kolejności big-endian. `BinaryPrimitives` (przestrzeń nazw `System.Buffers.Binary`) odczytuje i zapisuje liczby w wybranej kolejności na każdym procesorze:
> ```csharp
> byte[] header = new byte[4];
> BinaryPrimitives.WriteInt32BigEndian(header, 258); // 00 00 01 02
> int length = BinaryPrimitives.ReadInt32BigEndian(header);
> ```

> [!IMPORTANT]
> #### Odczyt dokładnej liczby bajtów
>
> Pojedyncze wywołanie `ReadAsync` może zwrócić mniej bajtów, niż zażądano. Poniższe metody czytają w pętli, dopóki nie zbiorą wystarczającej liczby bajtów:
> - `ReadExactlyAsync(buffer, token)` – dokładnie `buffer.Length` bajtów; `EndOfStreamException`, jeśli strumień skończy się wcześniej.
> - `ReadAtLeastAsync(buffer, minimumBytes, throwOnEndOfStream: false, token)` – zwraca liczbę odczytanych bajtów, która jest mniejsza tylko wtedy, gdy strumień się skończy. Pozwala odróżnić poprawne zamknięcie połączenia (`0` bajtów przed nową ramką) od uszkodzonej ramki.

Zaimplementuj dwie metody `MessageStream` (`RenderFarm.Protocol/MessageStream.cs`):

1. `WriteFrameAsync(kind, payload, token)`:
   - rzuć `InvalidDataException`, jeśli dane są dłuższe niż `MaxPayload`;
   - utwórz **jedną** tablicę o rozmiarze `5 + payload.Length` bajtów z nagłówkiem i danymi (`payload.CopyTo(frame.AsMemory(5))`);
   - zapisz ją jednym wywołaniem `WriteAsync` i wywołaj `FlushAsync`.
2. `ReadFrameAsync(token)`:
   - odczytaj nagłówek za pomocą `ReadAtLeastAsync`. `0` bajtów – zwróć `null` (druga strona zamknęła połączenie); `1`–`4` bajty – rzuć `EndOfStreamException`;
   - rzuć `InvalidDataException`, jeśli długość jest ujemna lub większa niż `MaxPayload` albo jeśli rodzaj nie jest zdefiniowaną wartością `FrameKind` (`Enum.IsDefined`);
   - odczytaj dane za pomocą `ReadExactlyAsync`.

> [!WARNING]
> Wysyłaj ramkę **jednym zapisem**. Przy dwóch zapisach (najpierw nagłówek, potem dane) *algorytm Nagle'a* w TCP wstrzymuje dane, dopóki druga strona nie potwierdzi nagłówka – a potwierdzenia są zwykle opóźniane o 40 ms (Linux) lub 200 ms (Windows). Każda wiadomość trwałaby wtedy dziesiątki milisekund.

`MessageStream` działa z dowolnym `Stream`, więc można go przetestować bez sieci, na `MemoryStream`. Uruchom testy z katalogu z plikiem `RenderFarm.slnx`:

```bash
dotnet test
```

Testy w `MessageStreamTests.cs` powinny teraz przechodzić; pozostałe nadal kończą się błędem.

> [!NOTE]
> #### Etap 2
> {{< filetree dir="labs/w09.networking/RenderFarm.02" >}}

### Etap 3: Wiadomości i binarne kafelki

Wiadomości sterujące są małe i zróżnicowane, więc wysyłamy je jako JSON. Piksele kafelka to duży blok liczb o stałym układzie – idealne zastosowanie formatu binarnego. Kafelek 64x64 zajmuje około 49 KB binarnie i około 180 KB jako JSON, w którym każda liczba typu `float` jest zapisywana jako tekst.

#### Wiadomości

`Messages.cs` zawiera abstrakcyjny rekord `Message` i rekordy pochodne `Hello`, `JobMessage`, `TileAssignment` oraz `NoMoreWork`. Oznacz `Message` jako typ polimorficzny z dyskryminatorem `"$type"`, rejestrując je jako `"hello"`, `"job"`, `"tile"` i `"done"`. Następnie zaimplementuj w `MessageStream`:

1. `SendAsync(message, token)` – zserializuj wiadomość za pomocą `JsonSerializer.SerializeToUtf8Bytes(message, ProtocolJson.Options)` i wyślij ją jako ramkę `FrameKind.Json`.
2. `ReceiveAsync<T>(token)` – odczytaj ramkę i zdeserializuj ją jako `Message`. Rzuć:
   - `EndOfStreamException`, jeśli nie ma ramki (`null`) – połączenie zostało zamknięte w trakcie komunikacji;
   - `InvalidDataException`, jeśli nie jest to ramka JSON albo jeśli wiadomość nie jest typu `T`.

Kod oczekujący konkretnej wiadomości to wtedy jedna linijka: `Hello hello = await stream.ReceiveAsync<Hello>(token);`. Aby odebrać jedną z kilku wiadomości, odbierz `Message` i użyj dopasowania wzorców.

> [!WARNING]
> Dyskryminator jest zapisywany tylko wtedy, gdy obiekt jest serializowany **jako typ bazowy**. `SerializeToUtf8Bytes(new NoMoreWork(), options)` przyjmuje jako parametr generyczny typ `NoMoreWork` i zapisuje `{}`. W `SendAsync` parametr ma typ `Message`, więc wynikiem jest `{"$type":"done"}`.

#### Kafelki

`TileCodec` koduje wyrenderowany kafelek w poniższym formacie. `BinaryWriter` i `BinaryReader` zawsze używają kolejności little-endian, więc format jest taki sam na wszystkich komputerach.

| Bajty | Zawartość |
|---|---|
| 0–15 | `X`, `Y`, `Width`, `Height` (`int`) |
| 16... | `Width * Height` pikseli, wiersz po wierszu: `R`, `G`, `B` (`float`) |

1. `TileCodec.Encode(tile, pixels)` – rzuć `ArgumentException`, jeśli liczba pikseli nie pasuje do kafelka. Zapisz pola za pomocą `BinaryWriter` działającego na `MemoryStream`.
2. `TileCodec.Decode(payload)` – rzuć `InvalidDataException`, jeśli dane są krótsze niż 16 bajtów, jeśli rozmiar kafelka nie jest dodatni albo jeśli długość nie wynosi dokładnie `16 + 12 * Width * Height`. Odczytaj pola za pomocą `BinaryReader`.
3. `MessageStream.SendTileAsync(tile, pixels, token)` – wyślij zakodowany kafelek jako ramkę `FrameKind.Tile`.
4. `MessageStream.ReceiveTileAsync(token)` – odczytaj ramkę (`null` – `EndOfStreamException`; ramka inna niż kafelek – `InvalidDataException`) i ją zdekoduj.

Teraz powinny przechodzić wszystkie testy (18).

> [!NOTE]
> #### Etap 3
> {{< filetree dir="labs/w09.networking/RenderFarm.03" >}}

### Etap 4: Jeden serwer, jeden proces roboczy

Czas połączyć programy. Serwer czeka na jeden proces roboczy i przekazuje mu wszystkie kafelki, jeden po drugim.

> [!IMPORTANT]
> #### Adresy nasłuchiwania
>
> `new TcpListener(IPAddress.Any, port)` przyjmuje połączenia przychodzące przez dowolny interfejs sieciowy – zarówno z innych komputerów, jak i z tego samego komputera. `IPAddress.Loopback` przyjmowałby tylko połączenia lokalne. `client.Client.RemoteEndPoint` podaje adres i port drugiej strony.

Zaimplementuj w serwerze `ServeAsync(port)`:

1. Utwórz `RenderJob` tak jak w poleceniu `json`, `Queue<Tile>` z `job.Camera.Tiles(job.TileSize)` oraz pusty `Image` o rozmiarze kamery.
2. Uruchom `TcpListener` na `IPAddress.Any`, przyjmij jednego klienta i zatrzymaj nasłuchiwanie (`Stop`). Opakuj strumień klienta w `MessageStream`.
3. Odbierz `Hello`, wypisz nazwę i adres procesu roboczego, a następnie wyślij `JobMessage`.
4. Dla każdego kafelka: wyślij `TileAssignment`, odbierz kafelek, sprawdź, czy to ten, o który prosiliśmy (w przeciwnym razie rzuć `InvalidDataException`), skopiuj go do obrazu i wypisz postęp.
5. Wyślij `NoMoreWork` i zapisz obraz do `render.bmp`.

Metoda `Main` procesu roboczego jest gotowa: odczytuje argumenty `[host] [port]` (domyślnie `127.0.0.1` i `5000`), anuluje `CancellationTokenSource` po Ctrl+C i obsługuje błędy sieci. Zaimplementuj `RunAsync(host, port, name, slow, token)`:

1. Połącz `TcpClient` za pomocą `ConnectAsync(host, port, token)` i opakuj jego strumień w `MessageStream`.
2. Wyślij `Hello` z nazwą i `Environment.ProcessorCount`, a następnie odbierz `JobMessage`.
3. W pętli odbieraj `Message`:
   - `TileAssignment` – wyrenderuj kafelek za pomocą `job.Camera.RenderTile(job.Scene, tile)`. Jeśli ustawiono `slow`, odczekaj `await Task.Delay(500, token)`, aby renderowanie trwało wystarczająco długo, żeby je obserwować. Następnie odeślij kafelek;
   - `NoMoreWork` – zakończ pętlę;
   - cokolwiek innego – rzuć `InvalidDataException`.

Uruchom serwer, a potem proces roboczy:

```text
Listening on port 5000, 60 tiles to render. Waiting for a worker...
Worker 'archlinux-116449' (24 cores) connected from 127.0.0.1:34092
[  1/60] tile (0, 0) rendered by archlinux-116449
...
[ 60/60] tile (576, 320) rendered by archlinux-116449
Done in 5.0 s, saved render.bmp
```

```text
Connected to 127.0.0.1:5000 as archlinux-116449
No more work - rendered 60 tiles.
```

> [!NOTE]
> #### Etap 4
> ![Etap 4]({{< relurl "/labs/w09.networking/RenderFarm.04/image.png" >}})
> {{< filetree dir="labs/w09.networking/RenderFarm.04" >}}

### Etap 5: Wiele procesów roboczych

Teraz serwer przez cały czas przyjmuje nowe procesy robocze i obsługuje każdy z nich współbieżnie. Procesy robocze mogą dołączyć w dowolnym momencie i w dowolnym momencie zniknąć (awaria procesu, Ctrl+C, awaria sieci) – kafelek przydzielony takiemu procesowi nie może zostać utracony.

> [!IMPORTANT]
> #### Obsługa wielu połączeń
>
> Pętla przyjmowania połączeń rozpoczyna obsługę klienta i, nie czekając na jej zakończenie, przyjmuje następnego:
> ```csharp
> while (true)
> {
>     TcpClient client = await listener.AcceptTcpClientAsync(token);
>     handlers.Add(HandleClientAsync(client, token)); // started, not awaited
> }
> ```
> Obsługa klienta spędza większość czasu na czekaniu na sieć, więc wiele połączeń potrzebuje tylko kilku wątków. Zadania są przechowywane na liście, aby serwer mógł na nie poczekać przed zakończeniem działania. Do tego czasu nikt nie obserwuje ich wyjątków, więc metoda obsługi klienta musi sama je łapać.

> [!IMPORTANT]
> #### `TaskCompletionSource`
>
> `TaskCompletionSource` tworzy `Task`, który kończymy sami, wywołując `TrySetResult()`. Pozwala zamienić dowolne zdarzenie w coś, na co można poczekać:
> ```csharp
> var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
> // one handler: done.TrySetResult();
> // elsewhere: await done.Task;
> ```
> `RunContinuationsAsynchronously` sprawia, że kod czekający na zadanie kontynuuje działanie w innym wątku, a nie wewnątrz wywołania `TrySetResult`.

`RenderCoordinator` przechowuje stan współdzielony przez obsługę wszystkich procesów roboczych: `ConcurrentQueue<Tile>` oczekujących kafelków, obraz, licznik `_completed`, słownik `TilesPerWorker` oraz `Completion` – zadanie kończone, gdy wszystkie kafelki są gotowe. Zaimplementuj jego metodę `HandleWorkerAsync(client, token)`:

1. Odbierz `Hello` i wyślij `JobMessage`, tak jak w Etapie 4.
2. Dopóki `Completion` nie jest zakończone:
   - pobierz kafelek z kolejki i zapamiętaj go w zmiennej lokalnej `Tile? inFlight`;
   - wyślij go, odbierz wynik, sprawdź go i skopiuj do obrazu. Kafelki nie nachodzą na siebie, więc blokada nie jest potrzebna;
   - ustaw `inFlight = null`, dolicz kafelek w `TilesPerWorker` (`AddOrUpdate`) i w `_completed` (`Interlocked.Increment`), i wypisz postęp. Metoda obsługi, która ukończy ostatni kafelek, wywołuje `_allDone.TrySetResult()`;
   - jeśli kolejka jest pusta, inne procesy robocze wciąż renderują – a kafelek procesu, który uległ awarii, może wrócić do kolejki. Odczekaj `await Task.Delay(100, token)` i spróbuj ponownie.
3. Wyślij `NoMoreWork` i wypisz `Worker '<name>' finished.`.
4. Złap `OperationCanceledException` (serwer kończy działanie) oraz błędy zerwanego połączenia: `IOException`, `SocketException`, `InvalidDataException`, `JsonException` – wypisz `Worker '<name>' failed:` wraz z komunikatem. W bloku `finally`, jeśli `inFlight` nie jest `null`, zwróć go do kolejki i wypisz `Tile (x, y) returned to the queue.`.

> [!WARNING]
> Ustaw `inFlight = null` **zaraz po** zapisaniu kafelka. W przeciwnym razie późniejsza awaria zwróciłaby gotowy kafelek do kolejki i zostałby on wyrenderowany dwukrotnie.

Następnie przepisz `ServeAsync(port)`:

```mermaid
%%{init: {"fontFamily": "ui-monospace, SFMono-Regular, Consolas, liberation mono, Menlo, monospace"}}%%
flowchart LR
    A[pętla przyjmowania połączeń] -- uruchamia --> H1[HandleWorkerAsync]
    A -- uruchamia --> H2[HandleWorkerAsync]
    H1 <--> Q[(RenderCoordinator)]
    H2 <--> Q
    Q -- Completion --> M[ServeAsync]
```

1. Utwórz `CancellationTokenSource cts` anulowany przez Ctrl+C (tak jak w procesie roboczym), `RenderCoordinator` i `TcpListener`.
2. Utwórz drugie źródło tokenów dla pętli przyjmowania połączeń, powiązane z pierwszym: `CancellationTokenSource.CreateLinkedTokenSource(cts.Token)`. Zaimplementuj `AcceptWorkersAsync`: przyjmuje klientów z tokenem tej pętli, dla każdego z nich uruchamia `HandleWorkerAsync` z `cts.Token` i dodaje zadania do listy `workers`. Kończy się po `OperationCanceledException` i zatrzymuje `TcpListener` w bloku `finally`.
3. Uruchom `AcceptWorkersAsync` i poczekaj: `await coordinator.Completion.WaitAsync(cts.Token)`. Po Ctrl+C rzuca to `OperationCanceledException`.
4. Zamknij serwer: anuluj token pętli przyjmowania połączeń, poczekaj na jej zakończenie, a następnie `await Task.WhenAll(workers)`.
5. Zapisz obraz (po Ctrl+C brakujące kafelki pozostają czarne) i wypisz `TilesPerWorker`.

Drugie źródło tokenów kończy przyjmowanie nowych procesów roboczych, gdy obraz jest gotowy, a obsługa już podłączonych nadal kończy się normalnie, wysyłając `NoMoreWork`. Tylko Ctrl+C przerywa obsługę podłączonych procesów.

Uruchom serwer za pomocą `dotnet run`, a potem trzy procesy robocze za pomocą `dotnet run -- --slow`. Po kilku sekundach zatrzymaj jeden z nich za pomocą Ctrl+C:

```text
Listening on port 5000, 60 tiles to render. Waiting for workers...
Worker 'archlinux-118533' (24 cores) connected from 127.0.0.1:52930
Worker 'archlinux-118571' (24 cores) connected from 127.0.0.1:52940
Worker 'archlinux-118607' (24 cores) connected from 127.0.0.1:52954
[  1/60] tile (0, 0) rendered by archlinux-118533
...
Worker 'archlinux-118571' failed: The connection was closed.
Tile (128, 128) returned to the queue.
...
[ 60/60] tile (128, 128) rendered by archlinux-118533
Worker 'archlinux-118533' finished.
All tiles rendered in 17.2 s.
Worker 'archlinux-118607' finished.
Saved render.bmp (60/60 tiles).
  archlinux-118533: 27 tiles
  archlinux-118571: 7 tiles
  archlinux-118607: 26 tiles
```

Wypróbuj też uruchomienie procesu roboczego w trakcie renderowania oraz naciśnięcie Ctrl+C w terminalu serwera.

> [!NOTE]
> #### Etap 5
> {{< filetree dir="labs/w09.networking/RenderFarm.05" >}}

### Etap 6: Wyszukiwanie serwera za pomocą UDP

Na razie procesowi roboczemu na innym komputerze trzeba podać adres serwera. Zamiast tego serwer może sam się ogłaszać: co sekundę rozgłasza datagram UDP `RENDERFARM 5000` do wszystkich komputerów w sieci lokalnej. Proces roboczy uruchomiony bez adresu czeka na ogłoszenie i łączy się z jego nadawcą.

> [!IMPORTANT]
> #### `UdpClient`
>
> UDP wysyła i odbiera całe datagramy – nie ma połączeń ani strumieni. Adres `IPAddress.Broadcast` dostarcza datagram do wszystkich komputerów w sieci lokalnej. Rozgłaszanie trzeba włączyć na gnieździe za pomocą `EnableBroadcast` (`UdpClient` robi to sam tylko przy wysyłaniu na `IPAddress.Broadcast`):
> ```csharp
> // Sender
> using var sender = new UdpClient { EnableBroadcast = true };
> await sender.SendAsync("hello"u8.ToArray(), new IPEndPoint(IPAddress.Broadcast, 5001), token);
>
> // Receiver - listens on port 5001
> using var receiver = new UdpClient(5001);
> UdpReceiveResult result = await receiver.ReceiveAsync(token);
> Console.WriteLine($"{Encoding.UTF8.GetString(result.Buffer)} from {result.RemoteEndPoint}");
> ```
> Utracone ogłoszenie nie stanowi problemu – sekundę później przychodzi kolejne.

Zaimplementuj klasę statyczną `Discovery` (`RenderFarm.Protocol/Discovery.cs`):

1. `AnnounceAsync(tcpPort, token)` – do czasu anulowania co sekundę wysyłaj tekst UTF-8 `RENDERFARM <tcpPort>` na adres `IPAddress.Broadcast` i port `Discovery.Port`. Po `OperationCanceledException` zakończ się po cichu; po `SocketException` wypisz `Discovery disabled:` wraz z komunikatem.
2. `FindServerAsync(timeout, token)` – czekaj na datagram `RENDERFARM <liczba>` (inne ignoruj) i zwróć `new IPEndPoint(result.RemoteEndPoint.Address, tcpPort)`. Po upływie limitu czasu zwróć `null`: użyj powiązanego źródła tokenów z `CancelAfter(timeout)` i łap `OperationCanceledException` tylko `when (!token.IsCancellationRequested)`.

Kilka procesów roboczych na jednym komputerze musi móc nasłuchiwać na tym samym porcie, więc utwórz gniazdo odbierające tak:

```csharp
using var udp = new UdpClient();
udp.Client.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, true);
udp.Client.Bind(new IPEndPoint(IPAddress.Any, Discovery.Port));
```

W serwerze uruchom `AnnounceAsync(port, acceptToken)` obok pętli przyjmowania połączeń i poczekaj na nie po zakończeniu pętli. W metodzie `Main` procesu roboczego ustaw domyślną wartość `host` na `null`. Gdy nie podano hosta, wypisz `Looking for a server...` i wywołaj `FindServerAsync` z 5-sekundowym limitem czasu; jeśli serwer nie zostanie znaleziony, wypisz, jak przekazać adres, i zwróć `1`.

```text
Looking for a server...
Connected to 192.168.0.15:5000 as archlinux-128473
No more work - rendered 30 tiles.
```

Proces roboczy łączy się z adresem sieciowym serwera nawet na tym samym komputerze – ogłoszenie dociera przez interfejs sieciowy.

> [!WARNING]
> Datagramy rozgłoszeniowe są często blokowane: przez publiczne sieci Wi-Fi, przez zapory sieciowe, a w Windowsie przez wirtualne karty sieciowe (VPN, WSL, Hyper-V). Dlatego proces roboczy nadal przyjmuje adres jako argument.

> [!NOTE]
> #### Etap 6
> {{< filetree dir="labs/w09.networking/RenderFarm.06" >}}

## Przykładowe zadania

Wykonaj przykładowe zadanie z poprzedniego roku. Jeżeli jesteś w stanie je wykonać w przeciągu 90 minut, oznacza to, że jesteś dobrze przygotowany do zajęć.

- [Zadanie 1: Quack III Arena (TCP, ramki, wiadomości JSON i binarne)]({{< ref "/labs/09.networking/example1" >}})
- [Zadanie 2: Czat TCP (ramki, polimorficzny JSON, współbieżny serwer)]({{< ref "/labs/09.networking/example2" >}})
- [Zadanie 3: Magazyn klucz-wartość (współbieżny serwer, operacje atomowe, trwałość)]({{< ref "/labs/09.networking/example3" >}})
