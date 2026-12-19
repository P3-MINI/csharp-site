---
title: "Przykładowe zadanie 3"
weight: 30
bookHidden: "true"
---

# Zadanie laboratoryjne 3 – TCP, serializacja, współbieżność

> [!NOTE]
> ## Kod startowy
> {{< filetree dir="labs/w09.networking/KeyValueStore/student" >}}

## Magazyn klucz-wartość – sieciowa baza danych JSON

Celem zadania jest dokończenie niewielkiego sieciowego magazynu klucz-wartość, podobnego w duchu do Redisa. Serwer przechowuje słownik, który odwzorowuje klucze tekstowe na dowolne wartości JSON, wielu klientów komunikuje się z nim jednocześnie przez TCP, a dane przetrwają restart serwera dzięki migawkom zapisywanym do pliku JSON.

Rozwiązanie składa się z czterech projektów:

- `KeyValueStore.Common` – protokół wspólny dla klienta i serwera: rekordy żądań i odpowiedzi (`Requests.cs`, `Responses.cs`), wspólne opcje serializatora (`KvJson.Options`) i ramki wiadomości (`MessageFraming.cs`).
- `KeyValueStore.Server` – magazyn (`KvStore.cs`), obsługa żądań (`RequestHandler.cs`), serwer TCP (`KvServer.cs`), trwałość danych (`StorePersistence.cs`) i `Program.cs`.
- `KeyValueStore.Client` – gotowy klient REPL. Nie musisz go modyfikować, ale korzysta on z Twojego kodu w `MessageFraming`.
- `KeyValueStore.Tests` – testy automatyczne, jedna klasa na etap (`Stage1Tests` ... `Stage4Tests`).

> Wszystko poza komentarzami `// TODO` jest już zaimplementowane. Twoja część zaczyna się w **Etapie 1**.

Uruchom serwer i klienta w dwóch terminalach (argumenty są opcjonalne; podano wartości domyślne):

```bash
dotnet run --project KeyValueStore.Server -- 5000 store.json
dotnet run --project KeyValueStore.Client -- localhost 5000
```

Klient rozumie następujące polecenia:

```text
set <key> <json>       store any JSON value, e.g. set user {"name":"Ada","age":36}
get <key>              print the value
del <key>              delete the key
incr <key> [by]        atomically add 'by' (default 1) to an integer value
list                   list all keys
bench <key> <n> [c]    send n increments over c connections (default 8), atomic incr
naive <key> <n> [c]    the same, but with get + set on the client (check-then-act)
help, quit
```

## Przydatne linki

- [Wykład: TCP]({{< ref "/lectures/10.ipc/tcp" >}})
- [Wykład: Serializacja]({{< ref "/lectures/10.ipc/serialization" >}})
- [Microsoft Learn: How to serialize properties of derived classes with System.Text.Json](https://learn.microsoft.com/en-us/dotnet/standard/serialization/system-text-json/polymorphism)
- [Microsoft Learn: BinaryPrimitives Class](https://learn.microsoft.com/en-us/dotnet/api/system.buffers.binary.binaryprimitives?view=net-10.0)
- [Microsoft Learn: Stream.ReadExactlyAsync Method](https://learn.microsoft.com/en-us/dotnet/api/system.io.stream.readexactlyasync?view=net-10.0)
- [Microsoft Learn: Stream.ReadAtLeastAsync Method](https://learn.microsoft.com/en-us/dotnet/api/system.io.stream.readatleastasync?view=net-10.0)
- [Microsoft Learn: TcpListener Class](https://learn.microsoft.com/en-us/dotnet/api/system.net.sockets.tcplistener?view=net-10.0)
- [Microsoft Learn: ConcurrentDictionary.AddOrUpdate Method](https://learn.microsoft.com/en-us/dotnet/api/system.collections.concurrent.concurrentdictionary-2.addorupdate?view=net-10.0)
- [Microsoft Learn: PeriodicTimer Class](https://learn.microsoft.com/en-us/dotnet/api/system.threading.periodictimer?view=net-10.0)
- [Microsoft Learn: File.Move Method](https://learn.microsoft.com/en-us/dotnet/api/system.io.file.move?view=net-10.0)
- [Microsoft Learn: Console.CancelKeyPress Event](https://learn.microsoft.com/en-us/dotnet/api/system.console.cancelkeypress?view=net-10.0)

## Etap 1: Protokół i ramki wiadomości (4 pkt.)

TCP dostarcza strumień bajtów, a nie wiadomości. Obie strony muszą uzgodnić, gdzie kończy się jedna wiadomość, a zaczyna następna. Każda wiadomość jest ramką:

```text
[  Length  ] [        Payload        ]
| 4 bytes  | |       N bytes ...     |
|  Int32   | | UTF-8 JSON (N bytes)  |
| big-end. | |                       |
```

Otwórz projekt `KeyValueStore.Common`.

1. Pliki `Requests.cs` i `Responses.cs`: (**1 pkt.**)
   - Oznacz abstrakcyjne rekordy `Request` i `Response` jako polimorficzne, tak aby `JsonSerializer.Serialize<Request>(new GetRequest("a"))` dawało `{"type":"get","key":"a"}`, a deserializacja tego tekstu jako `Request` tworzyła obiekt `GetRequest`.
   - Właściwość dyskryminatora nazywa się `type`. Użyj następujących wartości dyskryminatora:

     | Żądanie            | `type`        | Odpowiedź          | `type`       |
     |--------------------|---------------|--------------------|--------------|
     | `GetRequest`       | `"get"`       | `OkResponse`       | `"ok"`       |
     | `SetRequest`       | `"set"`       | `ValueResponse`    | `"value"`    |
     | `DeleteRequest`    | `"delete"`    | `NotFoundResponse` | `"notFound"` |
     | `IncrementRequest` | `"increment"` | `CounterResponse`  | `"counter"`  |
     | `ListRequest`      | `"list"`      | `KeysResponse`     | `"keys"`     |
     |                    |               | `ErrorResponse`    | `"error"`    |

2. Metoda `MessageFraming.WriteMessageAsync<T>`: (**1 pkt.**)
   - Zserializuj `message` do bajtów JSON w UTF-8, używając `KvJson.Options`.
   - Jeśli dane są dłuższe niż `MaxMessageSize`, rzuć `InvalidDataException`.
   - Zbuduj ramkę w jednej tablicy: długość danych jako 4-bajtowy `Int32` w kolejności **big-endian** (użyj `BinaryPrimitives`), a po niej same dane. Zapisz ją **jednym** wywołaniem `WriteAsync` (zob. ostrzeżenie o algorytmie Nagle'a w Tutorialu 9), a na końcu wywołaj `FlushAsync`.
   - **Wskazówka:** Zbuduj całą ramkę w jednej tablicy i zapisz ją jednym wywołaniem `WriteAsync`. Dwa małe zapisy pod rząd mogą zostać opóźnione przez TCP (algorytm Nagle'a w połączeniu z opóźnionymi potwierdzeniami) o dziesiątki milisekund na każde żądanie.
3. Metoda `MessageFraming.ReadMessageAsync<T>`: (**2 pkt.**)
   - Wczytaj 4-bajtowy nagłówek. Jeśli strumień skończy się **przed pierwszym bajtem** nagłówka, druga strona poprawnie zamknęła połączenie – zwróć `default` (`null`).
   - Jeśli strumień skończy się w środku nagłówka, rzuć `EndOfStreamException`.
   - Jeśli długość jest ujemna lub większa niż `MaxMessageSize`, rzuć `InvalidDataException` – nigdy nie alokuj bufora o rozmiarze odebranym z sieci bez sprawdzenia go.
   - Wczytaj dokładnie `length` bajtów danych i zdeserializuj je jako `T`, używając `KvJson.Options`.
   - **Wskazówka:** `ReadAtLeastAsync(buffer, minimumBytes, throwOnEndOfStream: false, token)` zwraca liczbę wczytanych bajtów, więc pozwala odróżnić „0 bajtów” od „kilku bajtów”. `ReadExactlyAsync` sam rzuca `EndOfStreamException`.

### Testowanie

Uruchom testy `Stage1Tests`.

## Etap 2: Bezpieczny wątkowo magazyn (3 pkt.)

Serwer obsługuje każdego klienta w osobnym zadaniu, więc z magazynu korzysta jednocześnie wiele wątków.

Otwórz projekt `KeyValueStore.Server`.

1. Klasa `KvStore`: metody `TryGet`, `Set`, `Delete` i `ListKeys`: (**1 pkt.**)
   - Zaimplementuj je na bazie dostarczonego `ConcurrentDictionary<string, JsonElement> _items`.
   - `Set` zapisuje `value.Clone()`, dzięki czemu przechowywany element nie zależy od dokumentu, z którego został sparsowany.
   - `ListKeys` zwraca klucze posortowane za pomocą `StringComparer.Ordinal`.
2. Metoda `KvStore.Increment(string key, long by)`: (**1 pkt.**)
   - Jeśli klucz nie istnieje, zostaje utworzony z wartością `by`. W przeciwnym razie przechowywana wartość musi być liczbą całkowitą (`JsonValueKind.Number` i `TryGetInt64` kończy się sukcesem) i zostaje zastąpiona przez `value + by`. Zwróć nową wartość.
   - Jeśli przechowywana wartość nie jest liczbą całkowitą, rzuć `InvalidOperationException` z komunikatem `Value of '<key>' is not an integer.`
   - Operacja **musi być atomowa**: 1000 współbieżnych wywołań `Increment("n", 1)` musi zawsze kończyć się wartością `n = 1000`.
   - **Wskazówka:** Schemat „sprawdź, potem działaj” (*check-then-act*: `TryGetValue`, a następnie przypisanie) gubi aktualizacje, gdy dwa wątki odczytają tę samą starą wartość. Użyj `ConcurrentDictionary.AddOrUpdate`, który ponawia aktualizację, jeśli w międzyczasie inny wątek zmienił wartość. Do zamiany `long` na `JsonElement` użyj `JsonSerializer.SerializeToElement(number)`.
3. Metoda `RequestHandler.Handle(Request request)`: (**1 pkt.**)
   - Użyj wyrażenia `switch` po typie żądania i zwróć:
     - `GetRequest` → `ValueResponse(key, value)` lub `NotFoundResponse(key)`,
     - `SetRequest` → `OkResponse`,
     - `DeleteRequest` → `OkResponse`, jeśli klucz został usunięty, w przeciwnym razie `NotFoundResponse(key)`,
     - `IncrementRequest` → `CounterResponse(key, newValue)`,
     - `ListRequest` → `KeysResponse(keys)`,
     - każde inne żądanie → `ErrorResponse`.
   - Jeśli magazyn rzuci `InvalidOperationException`, zwróć `ErrorResponse(e.Message)` zamiast przepuszczać wyjątek dalej.

### Testowanie

Uruchom testy `Stage2Tests`.

## Etap 3: Współbieżny serwer TCP (3 pkt.)

Otwórz `KvServer.cs`. Serwer przechowuje zadania podłączonych klientów w `_clients`, aby móc na nie poczekać podczas zamykania.

1. Metoda `RunAsync(CancellationToken token)`: (**1 pkt.**)
   - Utwórz `TcpListener` na `endpoint`, uruchom go i wypisz `Listening on <endpoint>`.
   - W pętli przyjmuj klientów za pomocą `AcceptTcpClientAsync(token)`. Każdemu klientowi nadaj nowy identyfikator (`Interlocked.Increment(ref _nextClientId)`), uruchom `HandleClientAsync` **bez czekania na wynik** i zapisz jego zadanie w `_clients`.
   - Gdy `token` zostanie anulowany, przestań przyjmować klientów (przechwyć `OperationCanceledException`), zatrzymaj `TcpListener` i poczekaj (`await`) na wszystkie zadania wciąż obecne w `_clients`.
2. Metoda `HandleClientAsync(int id, TcpClient client, CancellationToken token)`: (**2 pkt.**)
   - Wypisz `[<id>] Connected: <remote endpoint>` (adres i port klienta). Po zakończeniu zwolnij (`Dispose`) obiekt `client`.
   - W pętli: wczytaj `Request` za pomocą `MessageFraming.ReadMessageAsync<Request>`, przekaż je do `handler.Handle` i odeślij `Response` za pomocą `MessageFraming.WriteMessageAsync<Response>`.
   - Gdy `ReadMessageAsync` zwróci `null`, klient się rozłączył – opuść pętlę i wypisz `[<id>] Disconnected`.
   - Jeśli dane nie są poprawnym żądaniem (`JsonException` lub `NotSupportedException`, gdy brakuje dyskryminatora `type`), odeślij `ErrorResponse` i obsługuj klienta dalej. Cała ramka została wczytana, więc strumień nadal jest zsynchronizowany.
   - `OperationCanceledException` (zamykanie serwera) oraz błędy sieciowe (`IOException`, `InvalidDataException`, `SocketException`) mogą zakończyć wyłącznie obsługę tego klienta i nie mogą wyłożyć serwera. W każdym przypadku wypisz krótki komunikat.
   - W bloku `finally` usuń wpis klienta z `_clients`.

### Testowanie

Uruchom testy `Stage3Tests`. Następnie uruchom serwer i klienta i spróbuj:

```text
> set user {"name":"Ada","age":36,"tags":["math"]}
OK
> get user
{"name":"Ada","age":36,"tags":["math"]}
> incr user
ERROR: Value of 'user' is not an integer.
> incr hits 10
10
> get nope
(not found) nope
> list
hits
user
> bench counter 10000 16
atomic: 10000 increments over 16 connections in 76 ms, counter = 10000
> naive racy 10000 16
naive: 10000 increments over 16 connections in 96 ms, racy = 1058
```

Polecenie `naive` zwiększa licznik za pomocą `get`, po którym następuje `set` wysłany z klienta. Każde wywołanie na serwerze jest bezpieczne wątkowo, ale ich para nie jest atomowa – większość aktualizacji ginie. Dlatego protokół ma osobne żądanie `increment`.

## Etap 4: Trwałość danych i łagodne zamykanie (2 pkt.)

Otwórz `StorePersistence.cs` i `Program.cs` w projekcie serwera.

1. Metody `SaveAsync` i `LoadAsync`: (**1 pkt.**)
   - `SaveAsync` serializuje `store.Snapshot()` z `KvJson.Options` do pliku `path + ".tmp"`, zamyka go, a następnie zastępuje `path` za pomocą `File.Move(tempPath, path, overwrite: true)`. Dzięki temu awaria w trakcie zapisu nigdy nie pozostawia niedokończonej migawki.
   - `LoadAsync` nic nie robi, jeśli plik nie istnieje. W przeciwnym razie deserializuje `Dictionary<string, JsonElement>` i przekazuje go do `store.Load`.
2. Metoda `RunPeriodicSnapshotsAsync` i `Program.cs`: (**1 pkt.**)
   - `RunPeriodicSnapshotsAsync` używa `PeriodicTimer`, aby co `interval` wywoływać `SaveAsync`, i wypisuje `Snapshot saved: <count> keys`. Anulowanie `token` kończy metodę bez wyjątku.
   - W `Program.cs`: w zdarzeniu `Console.CancelKeyPress` ustaw `e.Cancel = true` (proces nie może zostać zabity) i anuluj `cts`. Wczytaj migawkę przed uruchomieniem serwera, uruchom `RunPeriodicSnapshotsAsync` co 10 sekund równolegle z serwerem, a po powrocie z `RunAsync` poczekaj na zadanie migawek i zapisz migawkę końcową.

### Testowanie całości

1. Uruchom testy `Stage4Tests`.
2. Uruchom serwer, zapisz kilka wartości, wykonaj `bench counter 10000`.
3. Naciśnij `Ctrl+C` w terminalu serwera – serwer powinien wypisać:

   ```text
   Shutting down...
   Saved 4 keys. Bye.
   ```

4. Uruchom serwer ponownie – `list` i `get counter` muszą pokazać dane sprzed restartu.

> [!TIP]
> ## Przykładowe rozwiązanie
> {{< filetree dir="labs/w09.networking/KeyValueStore/solution" >}}
