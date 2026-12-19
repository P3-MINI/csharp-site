---
title: "Sieć, serializacja"
weight: 90
---

## Tutorial 9: Sieć, serializacja

Zakres tego laboratorium obejmuje komunikację między programami przez sieć: protokół TCP (`TcpListener`, `TcpClient`, `NetworkStream`), dzielenie strumienia bajtów na wiadomości (*ramkowanie*, ang. *framing*), serializację obiektów do formatu JSON (`System.Text.Json`) i do formatu binarnego (`BinaryWriter`, `BinaryReader`, `BinaryPrimitives`), serwery obsługujące wielu klientów współbieżnie oraz protokół UDP (`UdpClient`, rozgłoszenie – *broadcast*).

Na warsztacie 8 sprawiliśmy, że ray tracer wykorzystuje wszystkie rdzenie jednego komputera. Dziś pójdziemy o krok dalej i wykorzystamy wiele komputerów: **serwer** podzieli obraz na kafelki i wyśle je przez sieć do **workerów** (procesów roboczych), które je wyrenderują i odeślą piksele. W tym celu obie strony muszą uzgodnić, w jaki sposób przesyłane są dane (protokół sieciowy) oraz jak obiekty są zamieniane na bajty i z powrotem (serializacja).

Więcej szczegółów można znaleźć w wykładach: [Sieć]({{< ref "/lectures/10.ipc/network" >}}), [TCP]({{< ref "/lectures/10.ipc/tcp" >}}), [UDP]({{< ref "/lectures/10.ipc/udp" >}}) oraz [Serializacja]({{< ref "/lectures/10.ipc/serialization" >}}).

### Adresy, porty i protokoły

Program na innym komputerze jest identyfikowany przez **adres IP** (np. `192.168.1.20` albo `127.0.0.1` – *localhost* – dla tego samego komputera) oraz **port** – liczbę od `0` do `65535`, która wybiera jeden z programów nasłuchujących na tym komputerze (np. `5000`). W .NET taką parę reprezentuje `IPEndPoint`.

Dwa najpopularniejsze protokoły transportowe to:

- **TCP** – *połączenie* między dwoma programami. Dane docierają niezawodnie, w kolejności i bez duplikatów, jako ciągły **strumień bajtów**. Używany wszędzie tam, gdzie dane nie mogą zostać utracone: strony internetowe, pliki, nasze kafelki.
- **UDP** – pojedyncze *datagramy* wysyłane bez połączenia. Datagram może zostać utracony, zduplikowany lub dotrzeć w innej kolejności, ale nie trzeba nawiązywać połączenia, a datagram można wysłać do wszystkich komputerów w sieci lokalnej jednocześnie (*rozgłoszenie*, ang. *broadcast*). Używany do wykrywania usług, w grach i do transmisji strumieniowej.

> [!WARNING]
> Gdy program po raz pierwszy zaczyna nasłuchiwać na połączenia, Windows pyta, czy przepuścić go przez zaporę sieciową. Aby łączyć się z innych komputerów, zezwól na dostęp przynajmniej w sieciach prywatnych. W sieciach uczelnianych i publicznych sieciach Wi-Fi komputery często w ogóle nie widzą się nawzajem – w takim przypadku uruchom wszystkie programy na jednym komputerze.

### TCP w .NET

Serwer tworzy `TcpListener` dla portu, uruchamia go i czeka na klientów za pomocą `AcceptTcpClientAsync`. Klient tworzy `TcpClient` i łączy się za pomocą `ConnectAsync`. Następnie każda ze stron otrzymuje `NetworkStream` z metody `GetStream()` – zwykły `Stream` (zob. warsztat 6), którego zapisy są wysyłane do drugiej strony, a odczyty zwracają odebrane dane:

```csharp
// Server
var listener = new TcpListener(IPAddress.Any, 5000); // IPAddress.Any - accept connections on all network interfaces
listener.Start();
using TcpClient client = await listener.AcceptTcpClientAsync(); // waits for a client
NetworkStream stream = client.GetStream();
byte[] buffer = new byte[100];
int read = await stream.ReadAsync(buffer);                      // returns 0 when the client closes the connection

// Client
using var client = new TcpClient();
await client.ConnectAsync("127.0.0.1", 5000);
await client.GetStream().WriteAsync("Hello"u8.ToArray());
```

`ReadAsync` zwraca **tyle bajtów, ile do tej pory dotarło** (co najmniej jeden, co najwyżej rozmiar bufora) albo `0`, gdy druga strona zamknęła połączenie. TCP zachowuje kolejność bajtów, ale nie granice zapisów – tym zajmiemy się w Etapie 2.

### Serializacja za pomocą `System.Text.Json`

**Serializacja** zamienia obiekt na ciąg bajtów lub tekst, który można zapisać lub wysłać; **deserializacja** odtwarza obiekt. Klasa `JsonSerializer` odczytuje publiczne właściwości obiektu za pomocą refleksji (warsztat 7):

```csharp
public record Point(float X, float Y);

string json = JsonSerializer.Serialize(new Point(1, 2.5f));  // {"X":1,"Y":2.5}
Point? point = JsonSerializer.Deserialize<Point>(json);
byte[] utf8 = JsonSerializer.SerializeToUtf8Bytes(point);    // the same JSON as UTF-8 bytes
```

Działanie serializatora konfiguruje się za pomocą `JsonSerializerOptions`. Tworzenie opcji jest kosztowne, dlatego utwórz je raz i używaj ich wielokrotnie. `new JsonSerializerOptions(JsonSerializerDefaults.Web)` daje konwencje stosowane w webowych API: nazwy właściwości w stylu `camelCase` i odczyt bez rozróżniania wielkości liter. Atrybuty na typach i właściwościach pozwalają dostroić wynik, np. `[JsonIgnore]` pomija właściwość, a `[JsonPropertyName("x")]` zmienia jej nazwę.

Aby zdeserializować obiekt, `JsonSerializer` musi go utworzyć. Używa do tego publicznego konstruktora bezparametrowego, a następnie ustawia właściwości, albo – gdy klasa nie ma konstruktora bezparametrowego – jej jedynego publicznego konstruktora, którego nazwy parametrów muszą odpowiadać nazwom właściwości (bez rozróżniania wielkości liter), tak jak w konstruktorze głównym rekordu. Gdy konstruktorów jest kilka, atrybut `[JsonConstructor]` wskazuje jeden z nich.

## Zadanie 1 - RenderFarm: rozproszone renderowanie

W tym zadaniu zbudujesz **RenderFarm** – rozproszoną wersję ray tracera z warsztatów 3 i 8. Rozwiązanie składa się z czterech projektów:

```text
RenderFarm/
├── RenderFarm.Tracing/    <- the ray tracer (library, ready)
├── RenderFarm.Protocol/   <- messages, serialization, framing (library, shared by the server and the workers)
├── RenderFarm.Server/     <- splits the image into tiles, hands them out, assembles the result
└── RenderFarm.Worker/     <- renders the tiles it receives
```

Rdzeniem zadania są Etapy 1–5 (około 100 minut); Etap 6 jest opcjonalny. Typowa sesja wygląda następująco:

```text
 Server                                   Worker
   |  <------------ Hello (name, cores) ----  |   JSON
   |  ---- Job (scene, camera, tile size) --> |   JSON
   |  ---- TileAssignment (tile) ----------> |   JSON
   |  <------------ tile pixels ------------  |   binary
   |  ---- TileAssignment (tile) ----------> |
   |  <------------ tile pixels ------------  |
   |                   ...                    |
   |  ---- NoMoreWork ----------------------> |   JSON
```

Wszystkie polecenia w tym tutorialu uruchamiamy z katalogu danego projektu, np. `RenderFarm.Server`. Każdy program działa we własnym terminalu (w Riderze lub Visual Studio można uruchomić kilka konfiguracji uruchomieniowych jednocześnie).

### Etap 0: Kod startowy

Pobierz poniższy kod startowy. Biblioteka `RenderFarm.Tracing` zawiera ray tracer z warsztatu 8 (przestrzeń nazw to teraz `RenderFarm.Tracing`) z kilkoma dodatkami:

1. `public readonly record struct Tile(int X, int Y, int Width, int Height)` – prostokątny fragment obrazu: lewy górny piksel i rozmiar.
2. `Camera.Tiles(int size)` – dzieli obraz na kafelki o rozmiarze `size` x `size` pikseli (kafelki przy prawej i dolnej krawędzi mogą być mniejsze).
3. `Camera.RenderTile(IHittable world, Tile tile)` – renderuje pojedynczy kafelek i zwraca jego piksele wiersz po wierszu (`tile.Width * tile.Height` kolorów), obliczając wiersze równolegle za pomocą `Parallel.For`. `Camera.Render` renderuje teraz cały obraz jako jeden duży kafelek.
4. `Image.SetTile(Tile tile, Vector3[] pixels)` – kopiuje piksele kafelka do obrazu, oraz `Image.SaveBmp(string path)` – zapisuje obraz jako plik BMP.

`RenderFarm.Protocol` jest pusty, a `RenderFarm.Worker` jedynie wypisuje komunikat. Serwer ma jedno polecenie, które renderuje obraz lokalnie – posłuży ono jako punkt odniesienia dla naszych wyników:

```bash
cd RenderFarm.Server
dotnet run -- local
```

```text
Rendered 640x360 in 5.1 s, saved local.bmp
```

> [!NOTE]
> #### Etap 0
> {{< filetree dir="labs/w09.networking/RenderFarm.00" >}}

### Etap 1: Serializacja sceny

Każdy worker potrzebuje sceny i kamery. Zamiast budować tę samą scenę w każdym programie, serwer wyśle ją przez sieć jako JSON – dzięki temu scenę możemy zmieniać w jednym miejscu. Zaczniemy od tego, że typy ray tracera uczynimy serializowalnymi i sprawdzimy, że pełny cykl (obiekt → JSON → obiekt) niczego nie gubi.

> [!IMPORTANT]
> #### Serializacja polimorficzna
>
> `Scene.Objects` to `List<IHittable>` – zawiera sfery i płaszczyzny, ale zadeklarowanym typem elementu jest interfejs. Odczytując JSON z powrotem, serializator nie może wiedzieć, czy utworzyć `Sphere`, czy `Plane`, chyba że JSON to określa. Atrybuty `[JsonPolymorphic]` i `[JsonDerivedType]` umieszczone na typie bazowym (klasie lub interfejsie) rejestrują typy pochodne i ich nazwy (*dyskryminatory typu*):
> ```csharp
> [JsonPolymorphic(TypeDiscriminatorPropertyName = "$type")]
> [JsonDerivedType(typeof(Circle), "circle")]
> [JsonDerivedType(typeof(Square), "square")]
> public abstract record Shape;
> ```
> Serializator dodaje wtedy dyskryminator jako pierwszą właściwość obiektu, `{"$type":"circle","radius":1}`, i na jego podstawie wybiera typ podczas odczytu. Przez typ bazowy można serializować tylko zarejestrowane typy – nieznany typ pochodny powoduje rzucenie `NotSupportedException`.

#### Oznaczanie ray tracera atrybutami

W `RenderFarm.Tracing` (dodaj `using System.Text.Json.Serialization;` tam, gdzie to potrzebne):

1. Oznacz `IHittable` jako typ polimorficzny z właściwością dyskryminatora `"$type"` i zarejestruj `Sphere` jako `"sphere"` oraz `Plane` jako `"plane"`.
2. W ten sam sposób oznacz `Material`, rejestrując `Lambertian` (`"lambertian"`), `Metal` (`"metal"`) i `EmissiveMaterial` (`"emissive"`).
3. Oznacz `Camera.ImageHeight` atrybutem `[JsonIgnore]` – jest ona obliczana na podstawie `ImageWidth` i `AspectRatio`, więc nie ma sensu jej wysyłać.
4. Oznacz `Scene.Objects` atrybutem `[JsonObjectCreationHandling(JsonObjectCreationHandling.Populate)]` (zob. ostrzeżenie poniżej).

Pozostałe typy nie potrzebują atrybutów: `Sphere`, `Plane` i materiały mają konstruktory, których parametry odpowiadają ich właściwościom (`Sphere(Vector3 center, float radius, Material mat)`), `Vector3` ma konstruktor bezparametrowy i właściwości z setterami, a `Camera` ma właściwości z setterami.

> [!WARNING]
> `Scene.Objects` nie ma settera – jest inicjalizowana pustą listą. Domyślnie deserializator nie może przypisać do niej nowej listy, więc **po cichu pomija** obiekty i scena dociera pusta, bez żadnego błędu. `JsonObjectCreationHandling.Populate` każe deserializatorowi dodać elementy do istniejącej listy.

#### Rekord RenderJob

W `RenderFarm.Protocol` utwórz:

1. Plik `RenderJob.cs` z rekordem `public sealed record RenderJob(Scene Scene, Camera Camera, int TileSize);` – wszystko, czego worker potrzebuje, aby wyrenderować dowolny kafelek.
2. Klasę statyczną `ProtocolJson` (`ProtocolJson.cs`) z właściwością `public static JsonSerializerOptions Options { get; }`, zainicjalizowaną wartością `new(JsonSerializerDefaults.Web)`. Wszystkie części protokołu będą używać tych opcji.

#### Polecenie `json`

`Program.cs` serwera rozpoznaje polecenia za pomocą wzorców listowych, tak jak na warsztacie 6. Dodaj polecenie `json`, zaimplementowane przez metodę `int JsonRoundTrip()`:

1. Utwórz zadanie renderowania: `new RenderJob(Scenes.Default(), Scenes.DefaultCamera(), TileSize: 64)`.
2. Zserializuj je do łańcucha znaków z opcjami `ProtocolJson.Options` i wypisz jego długość. Dla wygody czytania zapisz też wersję z wcięciami (`WriteIndented = true`, w kopii opcji: `new JsonSerializerOptions(ProtocolJson.Options) { WriteIndented = true }`) do pliku `job.json`.
3. Zdeserializuj łańcuch z powrotem do `RenderJob` i wypisz liczbę obiektów w scenie oraz rozmiar kamery i liczbę próbek.
4. Ponownie zserializuj kopię i porównaj oba łańcuchy. Jeśli są równe, wypisz `Round trip OK`.

```bash
dotnet run -- json
```

```text
Serialized job: 1144 characters (indented copy saved to job.json)
Deserialized scene: 7 objects, camera 640x360, 100 samples per pixel
Round trip OK
```

Otwórz `job.json` i znajdź dyskryminatory (fragment):

```json
{
  "scene": {
    "objects": [
      {
        "$type": "sphere",
        "center": { "x": 0, "y": 0, "z": 0 },
        "radius": 1000,
        "mat": {
          "$type": "emissive",
          "color": { "x": 0.5, "y": 0.7, "z": 1 }
        }
      },
      ...
```

> [!TIP]
> Serializator zawsze zapisuje `$type` jako pierwszą właściwość i domyślnie wymaga, aby podczas odczytu również była pierwsza. JSON napisany ręcznie lub przez inne programy może mieć właściwości w innej kolejności – `JsonSerializerOptions.AllowOutOfOrderMetadataProperties = true` na to pozwala (kosztem buforowania obiektu).

> [!NOTE]
> #### Etap 1
> {{< filetree dir="labs/w09.networking/RenderFarm.01" >}}

### Etap 2: Ramkowanie

TCP dostarcza strumień bajtów, a nie wiadomości. Jeśli serwer wyśle dwie wiadomości po 100 bajtów, worker może je odebrać jako jeden odczyt 200 bajtów, jako odczyty 1 i 199 bajtów albo w dowolnych innych kawałkach. Protokół musi więc określać, gdzie kończy się każda wiadomość. Użyjemy **prefiksu długości**: każda wiadomość (*ramka*, ang. *frame*) zaczyna się od nagłówka zawierającego długość następujących po nim danych:

```text
| payload length : int32, big-endian | kind : byte | payload : length bytes |
```

Bajt `kind` mówi, co zawiera ładunek (*payload*): wiadomość JSON (`1`) czy binarne piksele kafelka (`2`).

> [!IMPORTANT]
> #### Kolejność bajtów i `BinaryPrimitives`
>
> `int` zajmuje 4 bajty, ale procesory różnią się kolejnością, w jakiej je przechowują. Procesory *little-endian* (x86, większość ARM) przechowują najpierw najmniej znaczący bajt, a *big-endian* – najbardziej znaczący. Protokoły sieciowe tradycyjnie używają kolejności big-endian (*sieciowa kolejność bajtów*, ang. *network byte order*). Klasa statyczna `BinaryPrimitives` (przestrzeń nazw `System.Buffers.Binary`) odczytuje i zapisuje liczby w wybranej kolejności, niezależnie od procesora:
> ```csharp
> byte[] header = new byte[4];
> BinaryPrimitives.WriteInt32BigEndian(header, 258); // 00 00 01 02
> int length = BinaryPrimitives.ReadInt32BigEndian(header);
> ```

> [!IMPORTANT]
> #### Odczyt dokładnej liczby bajtów
>
> `ReadAsync` może zwrócić mniej bajtów, niż zażądano, więc pojedynczy odczyt nie wystarcza, aby pobrać cały nagłówek lub ładunek. `Stream` ma metody, które czytają w pętli, dopóki nie zbiorą wystarczającej liczby bajtów:
> - `await stream.ReadExactlyAsync(buffer, token)` – odczytuje dokładnie `buffer.Length` bajtów; rzuca `EndOfStreamException`, jeśli strumień skończy się wcześniej.
> - `await stream.ReadAtLeastAsync(buffer, minimumBytes, throwOnEndOfStream: false, token)` – odczytuje co najmniej `minimumBytes` bajtów albo mniej, jeśli strumień się skończy; zwraca liczbę odczytanych bajtów. Pozwala odróżnić czyste zakończenie połączenia (0 bajtów przed nową ramką) od połączenia zerwanego w środku ramki.

#### Ramki

W `RenderFarm.Protocol` utwórz plik `Frame.cs` zawierający:

1. Typ wyliczeniowy `public enum FrameKind : byte` z wartościami `Json = 1` i `Tile = 2`.
2. Rekord `public sealed record Frame(FrameKind Kind, byte[] Payload);`.

#### Klasa MessageStream

Utwórz klasę `public sealed class MessageStream(Stream stream) : IAsyncDisposable` (`MessageStream.cs`). Jest ona właścicielem strumienia: `DisposeAsync` zwalnia strumień. Zdefiniuj stałą `public const int MaxPayload = 1024 * 1024;` – limit chroniący nas przed alokacją gigabajtów z powodu uszkodzonego nagłówka. Zaimplementuj:

1. `Task WriteFrameAsync(FrameKind kind, ReadOnlyMemory<byte> payload, CancellationToken token = default)`:
   - Rzuć `InvalidDataException`, jeśli ładunek jest dłuższy niż `MaxPayload`.
   - Utwórz **jedną** tablicę o rozmiarze `5 + payload.Length` bajtów, zapisz długość za pomocą `BinaryPrimitives.WriteInt32BigEndian`, rodzaj ramki do bajtu `4`, a ładunek skopiuj za nagłówek (`payload.CopyTo(frame.AsMemory(5))`).
   - Zapisz tablicę jednym wywołaniem `WriteAsync` i wywołaj `FlushAsync`.
2. `Task<Frame?> ReadFrameAsync(CancellationToken token = default)`:
   - Odczytaj 5-bajtowy nagłówek za pomocą `ReadAtLeastAsync(header, 5, throwOnEndOfStream: false, token)`. Jeśli zwróci `0`, druga strona zamknęła połączenie – zwróć `null`. Jeśli zwróci od `1` do `4`, rzuć `EndOfStreamException`.
   - Odczytaj długość i rodzaj. Rzuć `InvalidDataException`, jeśli długość jest ujemna lub większa niż `MaxPayload` albo jeśli rodzaj nie jest zdefiniowaną wartością `FrameKind` (`Enum.IsDefined`).
   - Odczytaj ładunek za pomocą `ReadExactlyAsync` i zwróć ramkę.

> [!WARNING]
> Zawsze wysyłaj ramkę **jednym zapisem**. Kuszące jest zapisanie najpierw nagłówka, a potem ładunku, ale TCP w większości systemów używa *algorytmu Nagle'a*: mały segment jest wstrzymywany, dopóki wcześniej wysłane dane nie zostaną potwierdzone. Przy dwóch zapisach ładunek czeka, aż nagłówek zostanie potwierdzony – a druga strona opóźnia potwierdzenia nawet o 40 ms (Linux) lub 200 ms (Windows). Protokół typu żądanie–odpowiedź, taki jak nasz, zwalnia wtedy do kilku ramek na sekundę. (Algorytm Nagle'a można też wyłączyć za pomocą `client.NoDelay = true`).

#### Testowanie bez sieci

`MessageStream` działa z dowolnym `Stream`, więc możemy go przetestować bez żadnej sieci – na `MemoryStream`. Pobierz projekt testowy `RenderFarm.Tests` ze snapshotu tego etapu (*Etap 2* poniżej; potrzebujesz tylko katalogu `RenderFarm.Tests`), umieść go obok pozostałych projektów i dodaj do rozwiązania. Poniższe polecenia uruchom z katalogu rozwiązania (tego z plikiem `RenderFarm.slnx`):

```bash
dotnet sln add RenderFarm.Tests/RenderFarm.Tests.csproj
dotnet test
```

Testy zapisują ramki do `MemoryStream`, przewijają go i odczytują ramki z powrotem. Sprawdzają też dokładne bajty nagłówka, czyste zakończenie strumienia, ucięte ramki oraz nieprawidłowe nagłówki (ujemną długość, długość 2 GB, nieznany rodzaj):

```text
Passed!  - Failed:     0, Passed:     9, Skipped:     0, Total:     9
```

> [!NOTE]
> #### Etap 2
> {{< filetree dir="labs/w09.networking/RenderFarm.02" >}}

### Etap 3: Wiadomości i binarne kafelki

Teraz zdefiniujemy wiadomości protokołu. Wiadomości sterujące są małe, a ich struktura jest zróżnicowana, więc będziemy je wysyłać jako JSON. Piksele kafelka to duży blok liczb o stałym układzie – idealny przypadek dla formatu binarnego.

#### Wiadomości

W `RenderFarm.Protocol` utwórz plik `Messages.cs` z abstrakcyjnym rekordem `Message` i rekordami pochodnymi:

```csharp
public sealed record Hello(string WorkerName, int Cores) : Message;   // worker -> server: the first message
public sealed record JobMessage(RenderJob Job) : Message;              // server -> worker: the scene, sent once
public sealed record TileAssignment(Tile Tile) : Message;              // server -> worker: render this tile
public sealed record NoMoreWork : Message;                             // server -> worker: all done, disconnect
```

Oznacz `Message` jako typ polimorficzny z dyskryminatorem `"$type"` i zarejestruj typy pochodne jako `"hello"`, `"job"`, `"tile"` i `"done"`.

#### Wysyłanie i odbieranie wiadomości

Dodaj do `MessageStream` dwie metody:

1. `Task SendAsync(Message message, CancellationToken token = default)` – serializuje wiadomość za pomocą `JsonSerializer.SerializeToUtf8Bytes(message, ProtocolJson.Options)` i wysyła ją jako ramkę `FrameKind.Json`.
2. `Task<T> ReceiveAsync<T>(CancellationToken token = default) where T : Message` – odczytuje ramkę i:
   - rzuca `EndOfStreamException`, jeśli `ReadFrameAsync` zwróci `null` (dla wywołującego zamknięte połączenie w środku rozmowy jest błędem),
   - rzuca `InvalidDataException`, jeśli ramka nie jest ramką JSON,
   - deserializuje ładunek jako `Message` i zwraca go, jeśli jest typu `T` (`message as T`); w przeciwnym razie rzuca `InvalidDataException` z nazwą odebranego typu.

Dzięki `ReceiveAsync<T>` kod oczekujący konkretnej wiadomości jest krótki, np. `Hello hello = await stream.ReceiveAsync<Hello>(token);`, a nieoczekiwana wiadomość zawsze jest błędem. Aby odebrać jedną z kilku wiadomości, użyj `ReceiveAsync<Message>` i sprawdź typ za pomocą dopasowania wzorców.

> [!WARNING]
> Dyskryminator jest zapisywany tylko wtedy, gdy obiekt jest serializowany **jako typ bazowy**. `JsonSerializer.SerializeToUtf8Bytes(new NoMoreWork(), options)` wnioskuje typ generyczny `NoMoreWork` i zapisuje `{}` – druga strona nie jest w stanie stwierdzić, co to jest. W `SendAsync` parametr ma typ `Message`, więc wywnioskowanym typem jest `Message`, a wynikiem `{"$type":"done"}`.

#### Binarny format kafelka

Kafelek o rozmiarze 64x64 piksele ma 4096 kolorów po 3 liczby typu float. W JSON-ie każda liczba jest zapisywana jako tekst (`0.7182615`) otoczony nazwami właściwości. Dane binarne zajmują dokładnie 4 bajty na liczbę. Utwórz klasę statyczną `TileCodec` (`TileCodec.cs`) obsługującą format:

```text
| X | Y | Width | Height : int32 | Width * Height pixels: R, G, B : float32 |
```

1. `byte[] Encode(Tile tile, Vector3[] pixels)` – rzuca `ArgumentException`, jeśli `pixels.Length` jest różne od `tile.Width * tile.Height`. Zapisuje pola za pomocą `BinaryWriter` działającego na `MemoryStream` i zwraca `memory.ToArray()`.
2. `(Tile Tile, Vector3[] Pixels) Decode(byte[] payload)` – odczytuje kafelek za pomocą `BinaryReader` i rzuca `InvalidDataException`, jeśli ładunek jest krótszy niż 16-bajtowy nagłówek, jeśli szerokość lub wysokość nie jest dodatnia albo jeśli długość ładunku nie wynosi dokładnie `16 + 12 * Width * Height`. Następnie odczytuje piksele.

`BinaryWriter` zawsze zapisuje liczby w kolejności little-endian, więc format jest taki sam na wszystkich komputerach, mimo że nie używamy tu `BinaryPrimitives`.

Dodaj do `MessageStream` jeszcze dwie metody:

1. `Task SendTileAsync(Tile tile, Vector3[] pixels, CancellationToken token = default)` – wysyła zakodowany kafelek jako ramkę `FrameKind.Tile`.
2. `Task<(Tile Tile, Vector3[] Pixels)> ReceiveTileAsync(CancellationToken token = default)` – odczytuje ramkę (`null` → `EndOfStreamException`, ramka inna niż kafelek → `InvalidDataException`) i ją dekoduje.

Skopiuj nowe pliki testowe `MessageTests.cs` i `TileCodecTests.cs` ze snapshotu tego etapu do swojego projektu testowego i uruchom `dotnet test` (18 testów).

#### JSON a format binarny

*(Opcjonalnie, jeśli masz czas).* Dodaj do serwera polecenie `sizes`, które renderuje kafelek `new Tile(256, 128, 64, 64)` za pomocą `RenderTile` i wypisuje rozmiar jego pikseli zserializowanych do JSON-a (`SerializeToUtf8Bytes(pixels, ProtocolJson.Options)`) oraz zakodowanych za pomocą `TileCodec.Encode`:

```text
Tile Tile { X = 256, Y = 128, Width = 64, Height = 64 }
  JSON:   177,737 bytes
  binary:  49,168 bytes (3.6x smaller)
```

Rozmiar JSON-a nieznacznie różni się między uruchomieniami – wyrenderowane kolory są losowe.

Poza rozmiarem dane binarne są też znacznie szybsze w tworzeniu i parsowaniu – nie ma konwersji liczb na tekst i z powrotem.

> [!NOTE]
> #### Etap 3
> {{< filetree dir="labs/w09.networking/RenderFarm.03" >}}

### Etap 4: Jeden serwer, jeden worker

Czas połączyć programy. W tym etapie serwer czeka na jednego workera i przekazuje mu wszystkie kafelki, jeden po drugim.

> [!IMPORTANT]
> #### Adresy nasłuchiwania
>
> `new TcpListener(IPAddress.Any, port)` przyjmuje połączenia przychodzące przez dowolny interfejs sieciowy komputera – zarówno z innych komputerów, jak i z tego samego komputera (`127.0.0.1`). `IPAddress.Loopback` przyjmowałby tylko połączenia lokalne. Klient łączy się z konkretnym adresem: `127.0.0.1` dla tego samego komputera albo adresem serwera w sieci lokalnej (`ip addr` w Linuksie, `ipconfig` w Windowsie). `client.Client.RemoteEndPoint` podaje adres i port drugiej strony połączenia.

#### Serwer

Uczyń `Main` asynchroniczną (`static async Task<int> Main(string[] args)`) i dodaj polecenie domyślne: gdy serwer zostanie uruchomiony bez argumentów, obsługuje port `5000`; `serve <port>` wybiera inny port. Zaimplementuj `Task<int> ServeAsync(int port)`:

1. Utwórz zadanie renderowania tak jak w Etapie 1, `Queue<Tile>` z kafelkami kamery (`job.Camera.Tiles(job.TileSize)`) oraz pusty `Image` o rozmiarze kamery.
2. Utwórz i uruchom `TcpListener` na `IPAddress.Any` i danym porcie. Wypisz `Listening on port 5000, 60 tiles to render. Waiting for a worker...`.
3. Przyjmij jednego klienta (`using TcpClient client = await listener.AcceptTcpClientAsync();`) i zatrzymaj listener. Opakuj strumień klienta w `MessageStream` (`await using`).
4. Odbierz `Hello` i wypisz nazwę workera, liczbę jego rdzeni i jego adres.
5. Wyślij `JobMessage`. Następnie dla każdego kafelka z kolejki: wyślij `TileAssignment`, odbierz kafelek za pomocą `ReceiveTileAsync`, sprawdź, czy to ten kafelek, o który prosiliśmy (w przeciwnym razie rzuć `InvalidDataException`), skopiuj go do obrazu za pomocą `SetTile` i wypisz postęp.
6. Wyślij `NoMoreWork`, zapisz obraz do `render.bmp` i wypisz czas.

#### Worker

Worker przyjmuje opcjonalne argumenty `[host] [port]`, domyślnie `127.0.0.1` i `5000`. Jego nazwa to `$"{Environment.MachineName}-{Environment.ProcessId}"` – unikalna nawet dla kilku workerów na jednym komputerze. W `Program.cs` projektu `RenderFarm.Worker`:

1. W `Main` utwórz `CancellationTokenSource` anulowany przez Ctrl+C:
   ```csharp
   Console.CancelKeyPress += (_, e) =>
   {
       e.Cancel = true; // do not kill the process, let it finish cleanly
       cts.Cancel();
   };
   ```
   Wywołaj `RunAsync` i obsłuż jej wyjątki: `OperationCanceledException` → wypisz `Canceled.`; `SocketException` (np. brak serwera pod danym adresem), `IOException` (w tym `EndOfStreamException` – serwer zamknął połączenie) i `InvalidDataException` → wypisz `Connection lost:` wraz z komunikatem i zwróć `1`.
2. W `Task RunAsync(string host, int port, string name, CancellationToken token)`:
   - Utwórz `TcpClient`, połącz go za pomocą `ConnectAsync(host, port, token)` i opakuj jego strumień w `MessageStream`.
   - Wyślij `Hello` z nazwą i `Environment.ProcessorCount`, a następnie odbierz `JobMessage`.
   - W pętli odbieraj `Message`. Dla `NoMoreWork` zakończ pętlę; dla `TileAssignment` wyrenderuj kafelek za pomocą `job.Camera.RenderTile(job.Scene, tile)` i odeślij go za pomocą `SendTileAsync`; dla każdej innej wiadomości rzuć `InvalidDataException`.
   - Wypisz liczbę wyrenderowanych kafelków.

Uruchom serwer w jednym terminalu, a workera w drugim:

```bash
cd RenderFarm.Server              cd RenderFarm.Worker
dotnet run                        dotnet run
```

```text
Listening on port 5000, 60 tiles to render. Waiting for a worker...
Worker 'archlinux-116449' (24 cores) connected from 127.0.0.1:34092
[  1/60] tile (0, 0) rendered by archlinux-116449
[  2/60] tile (64, 0) rendered by archlinux-116449
...
[ 60/60] tile (576, 320) rendered by archlinux-116449
Done in 5.0 s, saved render.bmp
```

```text
Connected to 127.0.0.1:5000 as archlinux-116449
No more work - rendered 60 tiles.
```

Jeśli pracujesz w parze, uruchom workera na drugim komputerze: `dotnet run -- 192.168.1.20` (z adresem serwera).

> [!NOTE]
> #### Etap 4
> ![Etap 4]({{< relurl "/labs/w09.networking/RenderFarm.04/image.png" >}})
> {{< filetree dir="labs/w09.networking/RenderFarm.04" >}}

### Etap 5: Wielu workerów

Cały sens farmy renderującej polega na tym, że wielu workerów renderuje jednocześnie. Serwer będzie przyjmował workerów na bieżąco i obsługiwał każdego z nich współbieżnie – jedna metoda `async` na workera, wszystkie współdzielące jedną kolejkę kafelków. Workerzy mogą dołączać w dowolnym momencie i w dowolnym momencie mogą też zniknąć (awaria, Ctrl+C, awaria sieci) – kafelek przydzielony takiemu workerowi nie może zostać utracony.

> [!IMPORTANT]
> #### Obsługa wielu połączeń
>
> Pętla przyjmująca połączenia nie czeka na zakończenie obsługi klienta – rozpoczyna obsługę i od razu czeka na następnego klienta:
> ```csharp
> while (true)
> {
>     TcpClient client = await listener.AcceptTcpClientAsync(token);
>     handlers.Add(HandleClientAsync(client, token)); // started, not awaited
> }
> ```
> Każda procedura obsługi spędza większość czasu na czekaniu na sieć, więc setki połączeń potrzebują tylko kilku wątków. Zadania są przechowywane na liście, aby serwer mógł poczekać na nie wszystkie przed zakończeniem działania. Procedura obsługi, na którą nikt nie czeka, musi sama łapać swoje wyjątki – w przeciwnym razie nikt by ich nie zauważył.

> [!IMPORTANT]
> #### `TaskCompletionSource`
>
> `TaskCompletionSource` tworzy `Task`, który jest kończony ręcznie, przez wywołanie `SetResult()` lub `TrySetResult()`. Pozwala zamienić dowolne zdarzenie w coś, na co można poczekać za pomocą `await`:
> ```csharp
> var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
> // somewhere:   done.TrySetResult();
> // elsewhere:   await done.Task;
> ```
> `RunContinuationsAsynchronously` zapobiega temu, by kod czekający na zadanie wykonał się synchronicznie wewnątrz wywołania `TrySetResult`, w wątku, który zakończył zadanie.

#### Klasa RenderCoordinator

W `RenderFarm.Server` utwórz klasę `RenderCoordinator` (`RenderCoordinator.cs`) przechowującą stan jednego zadania renderowania, współdzielony przez wszystkich workerów:

1. Konstruktor `RenderCoordinator(RenderJob job)`, który wypełnia `ConcurrentQueue<Tile>` oczekujących kafelków kafelkami kamery i tworzy `Image`.
2. Właściwości `Image Image`, `int TotalTiles`, `int CompletedTiles` (odczytywana za pomocą `Volatile.Read`) oraz `ConcurrentDictionary<string, int> TilesPerWorker`.
3. Prywatny licznik `int _completed` i `TaskCompletionSource _allDone`. Właściwość `Task Completion => _allDone.Task;` kończy się, gdy wszystkie kafelki są gotowe.
4. Metodę `Task HandleWorkerAsync(TcpClient client, CancellationToken token)`, która komunikuje się z jednym workerem:
   - Odbierz `Hello` i wyślij `JobMessage`, tak jak w Etapie 4.
   - Wykonuj pętlę, dopóki `Completion` nie jest zakończone. Pobierz kafelek z kolejki (`TryDequeue`) i zapamiętaj go w zmiennej lokalnej `Tile? inFlight`. Wyślij przydział, odbierz wynik, sprawdź go i skopiuj do obrazu. Kafelki nie nachodzą na siebie, więc ich zapis z wielu procedur obsługi nie wymaga blokady. Ustaw `inFlight = null`, dolicz kafelek workerowi (`AddOrUpdate`) i zwiększ licznik za pomocą `Interlocked.Increment`. Procedura obsługi, która ukończy ostatni kafelek, wywołuje `_allDone.TrySetResult()`.
   - Jeśli kolejka jest pusta, ale `Completion` nie jest zakończone, inni workerzy wciąż renderują ostatnie kafelki – a jeśli któryś z nich zawiedzie, jego kafelek wróci do kolejki. Odczekaj chwilę (`await Task.Delay(100, token)`) i spróbuj ponownie.
   - Po pętli wyślij `NoMoreWork`.
   - Złap `OperationCanceledException` (serwer kończy działanie) oraz wyjątki workera, który zawiódł: `IOException` (w tym `EndOfStreamException`), `SocketException`, `InvalidDataException` i `JsonException`, i wypisz komunikat. W bloku `finally`, jeśli `inFlight` nie jest `null`, zwróć kafelek do kolejki.
   - Zwolnij klienta i strumień (`using`, `await using`).

> [!WARNING]
> Ustaw `inFlight = null` **zaraz po** zapisaniu kafelka w obrazie, zanim cokolwiek innego może się nie powieść. W przeciwnym razie wyjątek w późniejszym kroku (np. przy wysyłaniu następnej wiadomości) zwróciłby do kolejki kafelek, który jest już gotowy, i zostałby on wyrenderowany dwukrotnie. Gdy proces workera zostanie zabity, serwer zazwyczaj widzi czyste zakończenie strumienia – `ReceiveTileAsync` rzuca `EndOfStreamException` – a nie `SocketException`. Oba przypadki trzeba obsłużyć tak samo.

#### Obsługa wielu workerów

Przepisz `ServeAsync`:

1. Utwórz `CancellationTokenSource cts` anulowany przez Ctrl+C (tak jak w workerze).
2. Utwórz zadanie renderowania, `RenderCoordinator` i listener.
3. Utwórz drugie źródło tokenów dla pętli przyjmującej połączenia, powiązane z pierwszym: `using var acceptCts = CancellationTokenSource.CreateLinkedTokenSource(cts.Token);`. Uruchom pętlę przyjmującą `AcceptWorkersAsync(listener, coordinator, workers, cts.Token, acceptCts.Token)`, nie czekając na nią. Pętla przyjmuje klientów z tokenem `acceptCts.Token` i dla każdego z nich uruchamia `coordinator.HandleWorkerAsync(client, cts.Token)`, dodając zadanie do listy `workers`. Kończy się po `OperationCanceledException` i zatrzymuje listener w bloku `finally`.
4. Poczekaj, aż obraz będzie gotowy albo zostanie naciśnięte Ctrl+C: `await coordinator.Completion.WaitAsync(cts.Token)`. Złap `OperationCanceledException` i wypisz `Canceled.`.
5. Zakończ działanie w odpowiedniej kolejności: anuluj `acceptCts` (koniec przyjmowania nowych workerów), poczekaj na pętlę przyjmującą, a następnie na wszystkie procedury obsługi za pomocą `Task.WhenAll(workers)`. Lista jest modyfikowana tylko przez pętlę przyjmującą, więc po jej zakończeniu można ją bezpiecznie odczytać bez blokady.
6. Zapisz obraz (po Ctrl+C brakujące kafelki pozostają czarne) i wypisz liczbę kafelków wyrenderowanych przez każdego workera.

Dlaczego dwa źródła tokenów? Gdy obraz jest gotowy, przestajemy przyjmować nowych workerów, ale podłączone procedury obsługi muszą jeszcze normalnie zakończyć pracę i wysłać `NoMoreWork`. Tylko Ctrl+C anuluje procedury obsługi.

#### Wypróbowanie

Dodaj do workera opcję `--slow`: po wyrenderowaniu każdego kafelka czekaj `await Task.Delay(500, token)`. Na szybkim komputerze cały obraz renderuje się w kilka sekund, co nie wystarcza na eksperymenty. Argumenty zaczynające się od `--` są opcjami; pozostałe to host i port.

Uruchom serwer i trzech workerów za pomocą `dotnet run -- --slow`. Po kilku sekundach zatrzymaj jednego z workerów za pomocą Ctrl+C albo zamknij jego terminal:

```text
Listening on port 5000, 60 tiles to render. Waiting for workers...
Worker 'archlinux-118533' (24 cores) connected from 127.0.0.1:52930
Worker 'archlinux-118571' (24 cores) connected from 127.0.0.1:52940
Worker 'archlinux-118607' (24 cores) connected from 127.0.0.1:52954
[  1/60] tile (0, 0) rendered by archlinux-118533
...
[ 21/60] tile (0, 128) rendered by archlinux-118607
Worker 'archlinux-118571' failed: The connection was closed.
Tile (128, 128) returned to the queue.
[ 22/60] tile (64, 128) rendered by archlinux-118533
...
[ 59/60] tile (576, 320) rendered by archlinux-118607
[ 60/60] tile (128, 128) rendered by archlinux-118533
Worker 'archlinux-118533' finished.
All tiles rendered in 17.2 s.
Worker 'archlinux-118607' finished.
Saved render.bmp (60/60 tiles).
  archlinux-118533: 27 tiles
  archlinux-118571: 7 tiles
  archlinux-118607: 26 tiles
```

Kafelek zatrzymanego workera wrócił do kolejki i został wyrenderowany na samym końcu przez innego workera.

Wypróbuj też: uruchomienie workera w trakcie renderowania, zatrzymanie wszystkich workerów i uruchomienie nowego oraz naciśnięcie Ctrl+C w terminalu serwera.

> [!NOTE]
> #### Etap 5
> {{< filetree dir="labs/w09.networking/RenderFarm.05" >}}

### Etap 6 (opcjonalny): Wyszukiwanie serwera za pomocą UDP

Aby podłączyć workera na innym komputerze, musimy poznać adres serwera i go wpisać. Zamiast tego serwer może sam się ogłaszać: co sekundę będzie wysyłał datagram UDP `RENDERFARM 5000` do **wszystkich** komputerów w sieci lokalnej (*rozgłoszenie*, ang. *broadcast*). Worker uruchomiony bez adresu nasłuchuje takiego ogłoszenia i łączy się z jego nadawcą.

> [!IMPORTANT]
> #### `UdpClient`
>
> Gniazdo UDP wysyła i odbiera całe datagramy – nie ma połączeń ani strumieni. Adres `IPAddress.Broadcast` (`255.255.255.255`) dostarcza datagram do wszystkich komputerów w sieci lokalnej, na co trzeba jawnie zezwolić za pomocą `EnableBroadcast`:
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
> Utracone ogłoszenie nie stanowi problemu – sekundę później przychodzi kolejne. To typowe zastosowanie UDP.

W `RenderFarm.Protocol` utwórz klasę statyczną `Discovery` (`Discovery.cs`) ze stałą `public const int Port = 5001;` i dwiema metodami:

1. `Task AnnounceAsync(int tcpPort, CancellationToken token)` – tworzy `UdpClient` z `EnableBroadcast = true` i do czasu anulowania co sekundę wysyła tekst UTF-8 `RENDERFARM <tcpPort>` na adres `IPAddress.Broadcast` i port `Port`. Po `OperationCanceledException` kończy się po cichu, a po `SocketException` (np. na komputerze bez sieci) wypisuje `Discovery disabled:` wraz z komunikatem.
2. `Task<IPEndPoint?> FindServerAsync(TimeSpan timeout, CancellationToken token)` – nasłuchuje na porcie `Port`, dopóki nie odbierze datagramu zaczynającego się od `RENDERFARM ` i liczby, po czym zwraca `new IPEndPoint(result.RemoteEndPoint.Address, tcpPort)`. Inne datagramy ignoruje. Po upływie limitu czasu zwraca `null` – użyj źródła tokenów powiązanego z `token` z wywołaniem `CancelAfter(timeout)` i łap `OperationCanceledException` tylko wtedy, gdy sam `token` nie został anulowany (`catch (...) when (!token.IsCancellationRequested)`).

Kilku workerów na jednym komputerze musi móc nasłuchiwać na tym samym porcie UDP. Zamiast `new UdpClient(Port)` utwórz niepowiązany `UdpClient`, zezwól na ponowne użycie adresu i dopiero wtedy go powiąż:

```csharp
using var udp = new UdpClient();
udp.Client.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, true);
udp.Client.Bind(new IPEndPoint(IPAddress.Any, Port));
```

W serwerze uruchom `Discovery.AnnounceAsync(port, acceptCts.Token)` obok pętli przyjmującej i poczekaj na nie po zakończeniu pętli. W workerze, gdy nie podano hosta, wypisz `Looking for a server...` i wywołaj `FindServerAsync` z 5-sekundowym limitem czasu. Jeśli serwer nie zostanie znaleziony, wypisz, jak przekazać adres, i zwróć `1`.

```text
Looking for a server...
Connected to 192.168.1.20:5000 as archlinux-117615
No more work - rendered 31 tiles.
```

Zauważ, że worker łączy się z adresem sieciowym serwera, nawet gdy oba programy działają na tym samym komputerze – ogłoszenie dociera przez interfejs sieciowy.

> [!WARNING]
> Rozgłoszenia często nie działają: sieci uczelniane i publiczne sieci Wi-Fi zwykle je blokują, zapory sieciowe odrzucają przychodzące datagramy UDP, a w Windowsie rozgłoszenie może wyjść przez inną kartę sieciową (VPN, WSL, Hyper-V) niż ta, której się spodziewasz. Dlatego worker nadal przyjmuje adres jako argument.

> [!NOTE]
> #### Etap 6
> {{< filetree dir="labs/w09.networking/RenderFarm.06" >}}

### Kierunki dalszego rozwoju

- **Kanały:** zamiast odpytywać kolejkę za pomocą `Task.Delay`, użyj `System.Threading.Channels.Channel<T>` – bezpiecznej wątkowo asynchronicznej kolejki, w której czytelnicy mogą czekać (`await`) na następny element.
- **Szybsi workerzy dostają więcej:** przydzielaj workerom z wieloma rdzeniami po kilka kafelków naraz albo pozwól każdemu workerowi renderować kilka kafelków równolegle (z limitem równym liczbie jego rdzeni).
- **Limity czasu:** worker, który zawiesi się bez rozłączenia, na zawsze blokuje swój kafelek, a klient, który połączy się, ale nigdy nie wyśle `Hello`, nie pozwala serwerowi zakończyć działania. Anuluj `ReceiveTileAsync` i `ReceiveAsync<Hello>` po upływie limitu czasu (`CancellationTokenSource.CancelAfter`) i traktuj to jako awarię.
- **Progresywny podgląd:** wysyłaj każdy kafelek kilka razy z rosnącą liczbą próbek, tak jak w renderowaniu progresywnym z warsztatu 8.
- **Serializacja generowana przez kompilator:** `[JsonSerializable]` i `JsonSerializerContext` generują kod serializacji w czasie kompilacji zamiast używać refleksji – jest to szybsze i zgodne z przycinaniem (*trimming*) oraz Native AOT.
- **HTTP:** wiele usług komunikuje się za pomocą HTTP i JSON-a zamiast własnego protokołu opartego na TCP. `HttpClient` z metodami `GetFromJsonAsync` i `PostAsJsonAsync` łączy wszystko, co poznaliśmy dzisiaj, w kilku linijkach.

## Przykładowe zadania

Wykonaj przykładowe zadanie z poprzedniego roku. Jeżeli jesteś w stanie je wykonać w przeciągu 90 minut, oznacza to, że jesteś dobrze przygotowany do zajęć.

- [Zadanie 1: Quack III Arena (TCP, ramkowanie, wiadomości JSON i binarne)]({{< ref "/labs/09.networking/example1" >}})
- [Zadanie 2: Czat TCP (ramkowanie, polimorficzny JSON, współbieżny serwer)]({{< ref "/labs/09.networking/example2" >}})
- [Zadanie 3: Magazyn klucz-wartość (współbieżny serwer, operacje atomowe, trwałość)]({{< ref "/labs/09.networking/example3" >}})
