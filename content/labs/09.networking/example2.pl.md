---
title: "Przykładowe zadanie 2"
weight: 20
bookHidden: "true"
---

# Zadanie laboratoryjne 2 – Czat TCP

> [!NOTE]
> ## Kod startowy
> {{< filetree dir="labs/w09.networking/Chat/student" >}}

## Czat dla wielu klientów przez TCP

Celem zadania jest uzupełnienie konsolowego czatu: jednego serwera i dowolnej liczby połączonych z nim przez TCP klientów. Każda linia wpisana przez użytkownika trafia do wszystkich uczestników czatu. Serwer musi obsługiwać wielu klientów jednocześnie, a jeden wolny lub zawieszony klient nie może przeszkadzać pozostałym.

Rozwiązanie składa się z czterech projektów:

- `Chat.Common` – wiadomości, ich serializacja do JSON i format ramek. Używany zarówno przez serwer, jak i klienta.
- `Chat.Server` – aplikacja serwera. Użycie: `Chat.Server [port]` (domyślny port `5000`).
- `Chat.Client` – aplikacja klienta. Użycie: `Chat.Client <nickname> [host] [port]` (domyślnie: `localhost`, `5000`).
- `Chat.Tests` – testy jednostkowe do **Etapu 1** i **Etapu 2**. Uruchamia się je poleceniem `dotnet test`.

> Wszystko, co nie jest oznaczone `// TODO`, jest już zaimplementowane, w szczególności `ProtocolException`, `ClientConnection`, `MessageFormatter` oraz pliki `Program.cs` (poza jednym `TODO` w kliencie).
> Twoja "część" zaczyna się w **Etapie 1**.

Uruchom serwer i kilku klientów, każdego w osobnym terminalu:

```bash
dotnet run --project Chat.Server
dotnet run --project Chat.Client -- alice
dotnet run --project Chat.Client -- bob
```

Sesja klienta (z punktu widzenia `alice`) wygląda tak:

```text
* Welcome! Online: alice
* bob joined the chat
[14:02] bob: Hi, anybody here?
Hello bob!
[14:02] alice: Hello bob!
* bob left the chat
```

## Przydatne linki

- [Wykład o TCP]({{< ref "/lectures/10.ipc/tcp" >}}) i [wykład o serializacji]({{< ref "/lectures/10.ipc/serialization" >}})
- [Microsoft Learn: TcpListener](https://learn.microsoft.com/en-us/dotnet/api/system.net.sockets.tcplistener?view=net-10.0)
- [Microsoft Learn: TcpClient](https://learn.microsoft.com/en-us/dotnet/api/system.net.sockets.tcpclient?view=net-10.0)
- [Microsoft Learn: BinaryPrimitives](https://learn.microsoft.com/en-us/dotnet/api/system.buffers.binary.binaryprimitives?view=net-10.0)
- [Microsoft Learn: How to serialize properties of derived classes with System.Text.Json](https://learn.microsoft.com/en-us/dotnet/standard/serialization/system-text-json/polymorphism)
- [Microsoft Learn: ConcurrentDictionary](https://learn.microsoft.com/en-us/dotnet/api/system.collections.concurrent.concurrentdictionary-2?view=net-10.0)

## Protokół

Każda wiadomość jest rekordem dziedziczącym po abstrakcyjnym rekordzie `Message` (plik `Chat.Common/Messages.cs`):

| Rekord | Kierunek | Dyskryminator | Znaczenie |
|---|---|---|---|
| `Join(string Nickname)` | klient → serwer | `join` | Pierwsza wiadomość każdego klienta. |
| `Say(string Text)` | klient → serwer | `say` | Linia wpisana przez użytkownika. |
| `Leave()` | klient → serwer | `leave` | Użytkownik opuszcza czat. |
| `Welcome(IReadOnlyList<string> Online)` | serwer → klient | `welcome` | Dołączenie zaakceptowane; pseudonimy wszystkich obecnych. |
| `UserJoined(string Nickname)` | serwer → klient | `joined` | Dołączył inny użytkownik. |
| `UserLeft(string Nickname)` | serwer → klient | `left` | Inny użytkownik wyszedł. |
| `Broadcast(string From, string Text, DateTimeOffset SentAt)` | serwer → klient | `broadcast` | Wiadomość czatu, wysyłana do wszystkich (także do autora). |
| `Error(string Reason)` | serwer → klient | `error` | Coś poszło nie tak, np. pseudonim jest zajęty. |

Wiadomość jest serializowana do JSON w UTF-8 z nazwami właściwości w stylu camelCase, a właściwość `type` mówi, którym rekordem jest:

```json
{"type":"say","text":"Hello bob!"}
```

TCP jest strumieniem bajtów, więc nie zachowuje granic wiadomości. Dlatego każda wiadomość jest wysyłana jako **ramka**: 4-bajtowy nagłówek z długością danych, a po nim same dane:

```text
[  Length  ] [        Payload        ]
| 4 bytes  | |       N bytes ...     |
|  Int32   | |   UTF-8 JSON message  |
|big-endian|
```

Dane mają długość co najwyżej `MessageStream.MaxMessageSize` (64 KiB).

## Etap 1: Wiadomości i serializacja (2 pkt.)

**Projekt:** `Chat.Common`
**Pliki:** `Messages.cs`, `MessageSerializer.cs`

1. **Wiadomości polimorficzne:** (**1 pkt.**)
   - Oznacz rekord `Message` tak, aby `System.Text.Json` serializował i deserializował go polimorficznie.
   - Właściwość dyskryminatora nazywa się `type`, jej wartości są podane w tabeli powyżej.
2. **`MessageSerializer`:** (**1 pkt.**)
   - `Serialize` zamienia wiadomość na bajty JSON w UTF-8. Użyj dostarczonego `Options`.
   - `Deserialize` zamienia bajty JSON w UTF-8 z powrotem na wiadomość.
   - Każde niepoprawne wejście (błędny JSON, `null`, nieznany lub brakujący `type`) musi skończyć się wyjątkiem `ProtocolException`. Jeśli serializator rzucił wyjątek, przekaż go jako `InnerException`.
   - **Wskazówka:** Serializuj wiadomość przez jej typ statyczny `Message`, w przeciwnym razie dyskryminator nie zostanie zapisany.
   - **Wskazówka:** Przy braku dyskryminatora serializator próbuje utworzyć sam abstrakcyjny `Message`, co rzuca `NotSupportedException`, a nie `JsonException`.

## Etap 2: Ramki (3 pkt.)

**Projekt:** `Chat.Common`
**Plik:** `MessageStream.cs`

`MessageStream` opakowuje dowolny `Stream` (`NetworkStream` w aplikacjach, `MemoryStream` w testach) i wysyła oraz odbiera całe wiadomości.

1. **`WriteAsync`:** (**1 pkt.**)
   - Zserializuj wiadomość. Jeśli dane są dłuższe niż `MaxMessageSize`, rzuć `ProtocolException`, niczego nie zapisując.
   - Zbuduj ramkę (nagłówek + dane) w jednej tablicy przy użyciu `BinaryPrimitives.WriteInt32BigEndian`, zapisz ją do strumienia **jednym** wywołaniem `WriteAsync` (zob. ostrzeżenie o algorytmie Nagle'a w Tutorialu 9) i wywołaj `FlushAsync`.
   - Wiele zadań może wywołać `WriteAsync` na tym samym `MessageStream` jednocześnie (serwer wysyła do klienta wiadomości z metod obsługujących różnych klientów). Zabezpiecz zapis `SemaphoreSlim`, aby ramki nigdy się nie przeplatały. Oczekiwanie na semafor musi respektować `token` (zob. wykład [Blokowanie niewyłączne]({{< ref "/lectures/12.synchronization/non-exclusive-locking" >}})):
     ```csharp
     await _writeLock.WaitAsync(token); // _writeLock = new SemaphoreSlim(1, 1)
     try { /* write the frame */ }
     finally { _writeLock.Release(); }
     ```
2. **`ReadAsync`:** (**2 pkt.**)
   - Wczytaj 4-bajtowy nagłówek. Jeśli strumień kończy się **przed pierwszym bajtem** nagłówka, druga strona poprawnie zamknęła połączenie: zwróć `null`. Jeśli kończy się w środku nagłówka, rzuć `ProtocolException`.
   - Odczytaj długość przy użyciu `BinaryPrimitives.ReadInt32BigEndian`. Długość ujemna lub większa niż `MaxMessageSize` to `ProtocolException` – nigdy nie alokuj bufora o rozmiarze odebranym z sieci bez sprawdzenia go.
   - Wczytaj dokładnie `length` bajtów danych przy użyciu `ReadExactlyAsync`. Jeśli strumień skończy się za wcześnie, rzuć `ProtocolException`.
   - Zdeserializuj i zwróć wiadomość.
   - **Wskazówka:** `ReadExactlyAsync` rzuca `EndOfStreamException` zarówno na początku, jak i w środku bufora. `ReadAtLeastAsync(buffer, minimumBytes, throwOnEndOfStream: false)` zamiast tego zwraca liczbę wczytanych bajtów, co pozwala rozróżnić te dwa przypadki.

### Testowanie

Po tym etapie wszystkie testy w `Chat.Tests` powinny przechodzić:

```bash
dotnet test
```

## Etap 3: Serwer (4 pkt.)

**Projekt:** `Chat.Server`
**Plik:** `ChatServer.cs`

Dołączeni klienci są przechowywani w `_clients`, czyli `ConcurrentDictionary` z pseudonimu na `ClientConnection` (wielkość liter w pseudonimach nie ma znaczenia). Korzysta z niego jednocześnie wiele zadań obsługujących klientów, więc używaj tylko jego atomowych operacji (`TryAdd`, `TryRemove`, iterowanie). Zdarzenia loguj na konsolę dostarczoną metodą `Log`.

1. **`RunAsync`:** (**1 pkt.**)
   - `TcpListener` jest już uruchomiony. Akceptuj klientów w pętli przy użyciu `AcceptTcpClientAsync(token)`.
   - Dla każdego klienta uruchom `HandleClientAsync` **bez czekania na wynik** i przechowuj zwrócone zadanie na liście (co jakiś czas usuwając zakończone).
   - Gdy `token` zostanie anulowany (Ctrl+C, obsłużone już w `Program.cs`), zaloguj `Shutting down...`, poczekaj na zakończenie obsługi wszystkich klientów i zaloguj `Server stopped.`. `RunAsync` musi wtedy zakończyć się normalnie.
2. **`JoinAsync`:** (**1 pkt.**)
   - Wczytaj pierwszą wiadomość. Jeśli klient się rozłączył, zwróć `null`. Jeśli nie jest to `Join`, odpowiedz wiadomością `Error` i zwróć `null`.
   - Usuń białe znaki z początku i końca pseudonimu. Musi on mieć od 1 do `MaxNicknameLength` znaków i nie zawierać białych znaków, w przeciwnym razie odpowiedz `Error` i zwróć `null`.
   - Utwórz `ClientConnection` i zarejestruj go w `_clients`. Jeśli pseudonim jest już zajęty, odpowiedz `Error` i zwróć `null`.
   - Wyślij `Welcome` z posortowanymi pseudonimami wszystkich obecnych i zwróć połączenie.
   - **Wskazówka:** Sprawdzenie `ContainsKey`, a potem wywołanie `TryAdd` to wyścig – dwóch klientów mogłoby jednocześnie przejść sprawdzenie. Samo `TryAdd` jest atomowe.
3. **`HandleClientAsync`:** (**1 pkt.**)
   - Na końcu zwolnij `TcpClient` (dispose). Dołącz klienta przy użyciu `JoinAsync`; jeśli został odrzucony, zakończ.
   - Zaloguj `<nickname> joined from <endpoint>.` i roześlij `UserJoined` do wszystkich poza nowym klientem.
   - Wczytuj wiadomości aż do końca strumienia: dla `Say` zaloguj `<nickname>: <text>` i roześlij `Broadcast` z bieżącym czasem; dla `Leave` zakończ; dla każdej innej odpowiedz `Error`.
   - Metoda **nigdy nie może rzucić wyjątku**: anulowanie (wyłączanie serwera) obsłuż po cichu, a każdy inny wyjątek zaloguj.
   - Na koniec usuń klienta z `_clients`, zaloguj `<nickname> left.` i, o ile serwer nie jest wyłączany, roześlij `UserLeft`.
   - **Wskazówka:** Użyj `TryRemove(KeyValuePair)`, które usuwa wpis tylko wtedy, gdy nadal zawiera dokładnie to połączenie.
4. **`BroadcastAsync` i `SendOrDisconnectAsync`:** (**1 pkt.**)
   - `BroadcastAsync` wysyła wiadomość do każdego klienta w `_clients` (poza `except`) **współbieżnie** przy użyciu `SendOrDisconnectAsync` i czeka na wszystkie wysyłki.
   - `SendOrDisconnectAsync` wysyła wiadomość z limitem czasu `SendTimeout` (połącz `token` z limitem czasu). Jeśli wysyłanie z dowolnego powodu się nie powiedzie, wywołaj `client.Disconnect()` i, jeśli zwróciło `true`, zaloguj `Dropping <nickname>: <error>`. Metoda nigdy nie może rzucić wyjątku.

> [!WARNING]
> Wysyłanie anulowane w połowie może zostawić w strumieniu pół ramki, po czym klient nie jest już w stanie zrozumieć niczego, co wysyła serwer. Dlatego serwer rozłącza takiego klienta zamiast próbować ponownie. Rozłączenie zamyka gniazdo, więc oczekujący odczyt w `HandleClientAsync` tego klienta kończy się błędem, a metoda sprząta jak zwykle.

### Testowanie

Uruchom serwer i połącz dwóch klientów. Dopóki Etap 4 nie jest gotowy, możesz użyć klienta z przykładowego rozwiązania. Log serwera powinien wyglądać tak:

```text
[14:01:55] Listening on 0.0.0.0:5000. Press Ctrl+C to stop.
[14:02:03] alice joined from 127.0.0.1:47672.
[14:02:10] bob joined from 127.0.0.1:47682.
[14:02:12] bob: Hi, anybody here?
[14:02:20] alice: Hello bob!
[14:02:31] bob left.
^C[14:02:40] Shutting down...
[14:02:40] alice left.
[14:02:40] Server stopped.
```

Połączenie drugiej `alice` (lub `ALICE`) musi zakończyć się komunikatem `! The nickname 'ALICE' is already taken.`, a zabicie procesu klienta nie może wpłynąć na pozostałych.

## Etap 4: Klient (3 pkt.)

**Projekt:** `Chat.Client`
**Pliki:** `Program.cs`, `ChatClient.cs`

Klient musi robić dwie rzeczy naraz: czekać na linie wpisywane przez użytkownika i czekać na wiadomości od serwera. Każda z nich to pętla działająca we własnym zadaniu.

1. **Ctrl+C i `RunAsync`:** (**1 pkt.**)
   - W `Program.cs` obsłuż `Console.CancelKeyPress`: anuluj `cts` i zapobiegnij natychmiastowemu zabiciu procesu.
   - W `RunAsync` (połączenie i `Join` są już wykonane) uruchom `ReceiveLoopAsync` i `SendLoopAsync` z tokenem połączonym z `token`.
   - Gdy **którakolwiek** pętla się zakończy (serwer się rozłączył, użytkownik wpisał `/quit` albo naciśnięto Ctrl+C), anuluj drugą i poczekaj na obie.
   - Na koniec spróbuj wysłać `Leave` z limitem czasu jednej sekundy. Zignoruj każdy wyjątek – serwera może już nie być.
2. **`ReceiveLoopAsync`:** (**1 pkt.**)
   - Wczytuj wiadomości i wypisuj każdą z nich przy użyciu `MessageFormatter.Format`.
   - Gdy serwer zamknie połączenie, wypisz `* Disconnected by the server.`.
   - Przy `IOException` lub `ProtocolException` wypisz `* Connection lost: <error>`. Anulowanie kończy pętlę po cichu.
3. **`SendLoopAsync`:** (**1 pkt.**)
   - Wczytuj linie z konsoli. Pomijaj puste linie, pozostałe wysyłaj jako `Say`.
   - Zakończ pętlę, gdy użytkownik wpisze `/quit` lub skończy się standardowe wejście (`ReadLine` zwraca `null`).
   - Anulowanie kończy pętlę po cichu, `IOException` i `ProtocolException` wypisują `! Cannot send: <error>`.

> [!WARNING]
> `Console.ReadLine` blokuje i nie da się go anulować. `Console.In.ReadLineAsync(token)` również nie pomaga – na konsoli działa synchronicznie i blokuje wywołujący wątek. Uruchom `Console.ReadLine` w puli wątków (`Task.Run`) i przestań na nie czekać przy użyciu `WaitAsync(token)`. Zablokowany wątek jest wątkiem tła, więc nie utrzymuje procesu przy życiu.

### Testowanie całości

1. Uruchom serwer i trzech klientów. Każda wiadomość powinna pojawić się u wszystkich trzech klientów.
2. Wpisz `/quit` w jednym kliencie – pozostali powinni wypisać `* <nickname> left the chat`.
3. Zabij jednego klienta (zamknij jego terminal) – serwer powinien zalogować jego wyjście, a pozostali powinni dalej rozmawiać.
4. Naciśnij Ctrl+C w kliencie – powinien natychmiast się zakończyć, a serwer powinien zalogować jego wyjście.
5. Naciśnij Ctrl+C w serwerze – powinien zalogować `Server stopped.`, a wszyscy klienci powinni wypisać `* Disconnected by the server.` i się zakończyć.

> [!TIP]
> ## Przykładowe rozwiązanie
> {{< filetree dir="labs/w09.networking/Chat/solution" >}}
