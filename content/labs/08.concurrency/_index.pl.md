---
title: "Współbieżność"
weight: 80
---

## Tutorial 8: Współbieżność

Zakres tego laboratorium obejmuje programowanie współbieżne i równoległe w .NET: wątki (`Thread`) i pulę wątków, zadania (`Task.Run`, `Task.WaitAll`), równoległość danych (`Parallel.For`), programowanie asynchroniczne (`async`/`await`), responsywne interfejsy użytkownika (`SynchronizationContext`, `IProgress<T>`), kooperacyjne anulowanie (`CancellationToken`) oraz ochronę współdzielonego stanu (`lock`, `Interlocked`).

Do tej pory wszystkie nasze programy wykonywały się w jednym wątku. Pojedynczy wątek wykorzystuje tylko jeden rdzeń procesora, a w aplikacji z oknem zajęty wątek nie może reagować na działania użytkownika. Pomogą nam dwa pojęcia:

- **Równoległość** – kilka obliczeń wykonuje się dosłownie w tej samej chwili, na różnych rdzeniach. Wykorzystamy ją, aby szybciej liczyć (Zadanie 1).
- **Współbieżność** – kilka operacji jest w toku w tym samym czasie, nawet jeśli jedynie wykonują się na zmianę. Wykorzystamy ją, aby aplikacja okienkowa pozostawała responsywna w trakcie obliczeń (Zadanie 2).

Więcej szczegółów można znaleźć w wykładach: [Wątki]({{< ref "/lectures/09.concurrency/threads" >}}), [Zadania]({{< ref "/lectures/09.concurrency/tasks" >}}), [Programowanie asynchroniczne]({{< ref "/lectures/09.concurrency/asynchronous-programming" >}}), [Kontekst synchronizacji]({{< ref "/lectures/09.concurrency/synchronization-context" >}}), [Asynchroniczne sekwencje]({{< ref "/lectures/09.concurrency/asynchronous-streams" >}}), [Parallel]({{< ref "/lectures/09.concurrency/parallel" >}}) oraz [Blokowanie wyłączne]({{< ref "/lectures/12.synchronization/exclusive-locking" >}}).

### Metody asynchroniczne: `async` i `await`

Wiele operacji spędza większość czasu na **czekaniu** – na plik, na sieć albo na obliczenia w innym wątku. Metody wykonujące takie operacje zwracają `Task` (lub `Task<T>`, gdy zwracają wynik) – obiekt reprezentujący operację, która zakończy się w przyszłości. Zgodnie z konwencją ich nazwy kończą się na `Async`.

Operator `await` czeka na zadanie **bez blokowania wątku**. Jeśli zadanie jeszcze się nie zakończyło, metoda zostaje zawieszona, a wątek może wykonywać inną pracę. Gdy zadanie się zakończy, metoda jest wznawiana zaraz za `await`:

```csharp
async Task<int> CountLinesAsync(string path)
{
    string[] lines = await File.ReadAllLinesAsync(path); // the thread is free while the file is read
    return lines.Length;
}

int count = await CountLinesAsync("data.txt");
```

- Metoda używająca `await` musi być oznaczona jako `async`. Zwykle zwraca `Task` lub `Task<T>` (iterator asynchroniczny zwraca `IAsyncEnumerable<T>`, zob. niżej); `void` jest dozwolone tylko w procedurach obsługi zdarzeń. Słowo `async` nie tworzy żadnego wątku.
- Wyjątek rzucony w metodzie `async` jest zapisywany w jej zadaniu i ponownie rzucany przez `await`.
- `await Task.Delay(milliseconds, token)` czeka, nie blokując wątku – to asynchroniczny odpowiednik `Thread.Sleep`.
- `await Task.WhenAll(first, second)` czeka na kilka zadań naraz, więc ich czasy oczekiwania nakładają się na siebie.

> [!WARNING]
> Nie czekaj na zadania synchronicznie (`.Result`, `.Wait()`) w kodzie, który może użyć `await`. W aplikacji z oknem może to doprowadzić do **zakleszczenia** (ang. *deadlock*): zablokowany wątek UI czeka na zadanie, a zadanie czeka na wątek UI, aby wznowić wykonanie po swoim `await`.

### Asynchroniczne sekwencje: `IAsyncEnumerable<T>`

Zadania poniżej nie korzystają z asynchronicznych sekwencji, ale przykładowe zadanie tak. Gdy wytworzenie każdego elementu sekwencji wymaga czekania, zwracaj `IAsyncEnumerable<T>`. Taki iterator może używać zarówno `await`, jak i `yield return`, a konsument iteruje po nim za pomocą `await foreach`:

```csharp
async IAsyncEnumerable<string> ReadLinesAsync(string path, [EnumeratorCancellation] CancellationToken token = default)
{
    using var reader = new StreamReader(path);
    while (await reader.ReadLineAsync(token) is { } line)
    {
        yield return line;
    }
}

await foreach (string line in ReadLinesAsync("data.txt"))
{
    Console.WriteLine(line);
}
```

Atrybut `[EnumeratorCancellation]` (przestrzeń nazw `System.Runtime.CompilerServices`) pozwala konsumentowi przekazać token za pomocą `ReadLinesAsync(path).WithCancellation(token)`. Tokeny anulowania zostaną omówione w Zadaniu 2.

## Zadanie 1 - Mandelbrot: pomiar wydajności obliczeń równoległych

Wygenerujemy obraz [zbioru Mandelbrota](https://pl.wikipedia.org/wiki/Zbi%C3%B3r_Mandelbrota) na kilka sposobów – w jednym wątku, w wielu wątkach, za pomocą zadań i za pomocą `Parallel.For` – i porównamy ich czasy.

Dla każdego piksela program bierze liczbę zespoloną `c` odpowiadającą jego położeniu i iteruje `z = z² + c`, zaczynając od `z = 0`. Jeśli `|z|` przekroczy `2`, ciąg jest rozbieżny i punkt nie należy do zbioru – im szybciej to nastąpi, tym jaśniejszy piksel. Dla punktów zbioru `|z|` nigdy nie przekracza `2`, więc pętla wykonuje wszystkie `maxIterations` iteracji, a piksel jest czarny. To w tych czarnych pikselach odbywa się niemal całość obliczeń.

```bash
dotnet run -c Release # default: 10000 iterations, 1500x1500 pixels
dotnet run -c Release -- 5000 1000 1000 # maxIterations width height
```

> [!WARNING]
> Wydajność zawsze mierz w konfiguracji **Release** (`dotnet run -c Release` albo przełącz konfigurację w IDE z *Debug* na *Release*). Kompilacje Debug wyłączają większość optymalizacji, więc ich czasy niewiele mówią o rzeczywistej wydajności kodu.

### Etap 1: Wersja bazowa

Pobierz kod startowy poniżej i uruchom go. Projekt zawiera:

- `Bitmap.cs` – małą klasę obrazu: `SetPixel(x, y, r, g, b)` zapisuje piksel, a `Save(path)` zapisuje plik BMP. Każdy piksel ma własne bajty, więc różne wątki mogą jednocześnie zapisywać różne piksele.
- `Generators/MandelbrotSetGenerator.cs` – abstrakcyjną klasę bazową wszystkich generatorów:
  - `TimeSpan Generate(int width, int height, string directory = ".")` tworzy obraz, wywołuje `PopulateImage`, zapisuje obraz jako `{Name}.bmp` i zwraca czas samego `PopulateImage`;
  - `protected abstract void PopulateImage(Bitmap image)` wypełnia wszystkie piksele – **każdy generator implementuje ją inaczej**;
  - `protected void PopulateRow(Bitmap image, int y)` oblicza jeden wiersz. Różne wiersze można obliczać w tym samym czasie.
- `Generators/SingleThreadGenerator.cs` – wersję bazową: pętlę po wszystkich wierszach.
- `MultiThreadGenerator`, `TasksGenerator`, `InterleavedThreadGenerator` i `ParallelGenerator` – generatory, które zaimplementujesz. Na razie ich `PopulateImage` rzuca `NotImplementedException`.
- `Program.cs` – uruchamia wszystkie generatory i wypisuje ich czasy oraz **przyspieszenie** (ang. *speedup*), czyli czas wersji bazowej podzielony przez czas generatora.

```text
Mandelbrot set 1500x1500, 10000 iterations, 24 logical processors

Generator                     Time [ms]  Speedup
------------------------------------------------
SingleThreadGenerator              4400    1.00x
MultiThreadGenerator         not implemented yet
TasksGenerator               not implemented yet
InterleavedThreadGenerator   not implemented yet
ParallelGenerator            not implemented yet
```

Twoje czasy będą inne – zależą od procesora. Program zapisuje plik `SingleThreadGenerator.bmp`:

<div style="text-align: center;">
  <img src="{{< relurl "/labs/w08.concurrency/mandelbrotset.png" >}}" width="400px" alt="Zbiór Mandelbrota" />
</div>

> [!NOTE]
> #### Etap 1
> {{< filetree dir="labs/w08.concurrency/Fractals.01" >}}

### Etap 2: Wątki

`SingleThreadGenerator` wykorzystuje tylko jeden z `Environment.ProcessorCount` procesorów logicznych. Podzielimy obraz na `N` poziomych pasów i obliczymy każdy pas w osobnym wątku.

> [!IMPORTANT]
> #### `Thread`: `Start` i `Join`
>
> Obiekt `Thread` wykonuje delegat w nowym wątku systemu operacyjnego. Wątek startuje po wywołaniu `Start()`; `Join()` blokuje do czasu jego zakończenia:
> ```csharp
> var thread = new Thread(() => Console.WriteLine("Hello from another thread"));
> thread.Start();
> thread.Join();
> ```
> Aby uruchomić `N` wątków równolegle, najpierw uruchom je wszystkie, a dopiero potem poczekaj na nie za pomocą `Join()`. Wywołanie `Join()` zaraz po `Start()` spowodowałoby wykonanie wątków jeden po drugim.

> [!IMPORTANT]
> #### Przechwytywanie zmiennych pętli
>
> Lambda przechwytuje **zmienne**, a nie ich wartości. Pętla `for` ma tylko jedną zmienną licznika, więc wątek uruchomiony w pętli może zobaczyć licznik zmieniony już przez kolejne iteracje:
> ```csharp
> for (var t = 0; t < threadCount; t++)
> {
>     threads[t] = new Thread(() => Work(t)); // BUG: t may already be 1, 2, ... or threadCount
>     threads[t].Start();
> }
> ```
> Zmienna zadeklarowana wewnątrz ciała pętli jest nową zmienną w każdej iteracji, więc skopiuj potrzebne wartości do takich zmiennych: `var startRow = t * rowsPerThread;`. (Zmienna pętli `foreach` również jest nowa w każdej iteracji).

Zaimplementuj `PopulateImage` w `MultiThreadGenerator`:

1. Niech `N = Environment.ProcessorCount` i `rowsPerThread = height / N`.
2. Wątek `t` oblicza wiersze od `startRow = t * rowsPerThread` do `endRow = startRow + rowsPerThread` (bez `endRow`). Ostatni wątek bierze także pozostałe wiersze: jego `endRow` wynosi `height`.
3. Uruchom wszystkie wątki, a potem wywołaj `Join()` na każdym z nich.

Wątki zapisują do różnych wierszy, więc nie potrzebują żadnej synchronizacji.

```text
Generator                     Time [ms]  Speedup
------------------------------------------------
SingleThreadGenerator              4595    1.00x
MultiThreadGenerator               1010    4.55x
...
```

Sprawdź, czy `MultiThreadGenerator.bmp` wygląda tak samo jak `SingleThreadGenerator.bmp`.

> [!NOTE]
> #### Etap 2
> {{< filetree dir="labs/w08.concurrency/Fractals.02" >}}

### Etap 3: Zadania

Tworzenie wątku systemu operacyjnego jest kosztowne – każdy wątek dostaje własny stos, a system musi go utworzyć i potem zwolnić. **Pula wątków** utrzymuje zbiór wątków, które są ponownie wykorzystywane do wykonywania wielu krótkich porcji pracy.

> [!IMPORTANT]
> #### `Task.Run` i `Task.WaitAll`
>
> `Task.Run` umieszcza delegat w kolejce puli wątków i zwraca reprezentujący go `Task`. `Task.WaitAll` blokuje do czasu zakończenia wszystkich podanych zadań:
> ```csharp
> var tasks = new Task[3];
> for (var i = 0; i < tasks.Length; i++)
> {
>     var id = i;
>     tasks[i] = Task.Run(() => Console.WriteLine($"Task {id} on thread {Environment.CurrentManagedThreadId}"));
> }
> Task.WaitAll(tasks);
> ```
> Jeśli zadanie rzuci wyjątek, `Task.WaitAll` rzuci go ponownie, opakowanego w `AggregateException`. Nieobsłużony wyjątek w `Thread` kończy cały proces.

Zaimplementuj `PopulateImage` w `TasksGenerator`: te same pasy co w `MultiThreadGenerator`, ale każdy pas wykonuje się w `Task.Run`, a metoda czeka na nie za pomocą `Task.WaitAll`.

```text
Generator                     Time [ms]  Speedup
------------------------------------------------
SingleThreadGenerator              4743    1.00x
MultiThreadGenerator               1138    4.17x
TasksGenerator                      982    4.83x
...
```

Czasy są podobne: oba generatory tworzą tylko `N` długich porcji pracy, więc koszt utworzenia `N` wątków nie ma znaczenia. Pula wątków opłaca się wtedy, gdy porcji pracy jest wiele, a każda jest krótka.

> [!NOTE]
> #### Etap 3
> {{< filetree dir="labs/w08.concurrency/Fractals.03" >}}

### Etap 4: Równoważenie obciążenia

Używamy wszystkich procesorów logicznych, a mimo to przyspieszenie jest dalekie od `N`. Spójrz na obraz: drogie czarne piksele znajdują się w środkowych wierszach. Wątki z górnymi i dolnymi pasami kończą niemal natychmiast i potem bezczynnie czekają, a wątki ze środkowymi pasami wykonują prawie całą pracę. Całkowity czas to czas **najwolniejszego** wątku.

> [!IMPORTANT]
> #### Podział statyczny i dynamiczny
>
> Podział pracy na równe części z góry (**podział statyczny**, ang. *static partitioning*) działa dobrze tylko wtedy, gdy wszystkie części kosztują tyle samo. W przeciwnym razie są dwa sposoby zaradzenia temu:
> - **Przeplatanie** (ang. *interleaving*) – wątek `t` bierze wiersze `t`, `t + N`, `t + 2N`, ..., więc każdy wątek dostaje mieszankę tanich i drogich wierszy.
> - **Podział dynamiczny** (ang. *dynamic partitioning*) – praca jest dzielona na wiele małych kawałków, a wątek, który skończy swój kawałek, bierze kolejny. Tak właśnie działa `Parallel.For`.

> [!IMPORTANT]
> #### `Parallel.For`
>
> `Parallel.For(from, to, body)` wywołuje `body(i)` dla każdego `i` od `from` (włącznie) do `to` (z wyłączeniem `to`) w kilku wątkach puli i kończy działanie, gdy wszystkie iteracje się zakończą:
> ```csharp
> Parallel.For(0, 100, i => Console.WriteLine($"{i} on thread {Environment.CurrentManagedThreadId}"));
> ```
> Kolejność iteracji jest nieokreślona, więc ciało pętli musi być bezpieczne do równoległego wykonania dla różnych `i`.

Zaimplementuj `PopulateImage` w:

1. `InterleavedThreadGenerator` – `N` wątków jak w `MultiThreadGenerator`, ale wątek `t` oblicza wiersze `y = t, t + N, t + 2N, ...`, dopóki `y < height`.
2. `ParallelGenerator` – pojedyncza pętla `Parallel.For` po wierszach, wywołująca `PopulateRow`.

```text
Generator                     Time [ms]  Speedup
------------------------------------------------
SingleThreadGenerator              4450    1.00x
MultiThreadGenerator               1000    4.45x
TasksGenerator                      987    4.51x
InterleavedThreadGenerator          424   10.50x
ParallelGenerator                   399   11.16x
```

Przy tej samej liczbie wątków przeplatanie jest ponad dwa razy szybsze niż pasy – tylko dlatego, że praca jest rozłożona równomiernie. Przyspieszenie wciąż nie osiąga liczby procesorów logicznych: dwa procesory logiczne jednego rdzenia fizycznego dzielą jego jednostki wykonawcze, a wszystkie wątki dzielą pamięć i pamięci podręczne.

> [!TIP]
> `Parallel.For` to zwykle najlepszy wybór dla niezależnych iteracji obliczeniowych (ang. *CPU-bound*): równoważy obciążenie, ponownie wykorzystuje wątki z puli i dostosowuje się do liczby procesorów. Wątki twórz ręcznie tylko wtedy, gdy potrzebujesz pełnej kontroli nad nimi.

> [!NOTE]
> #### Etap 4
> {{< filetree dir="labs/w08.concurrency/Fractals.04" >}}

## Zadanie 2 - RayTracer: responsywna aplikacja okienkowa

Na warsztacie 3 napisaliśmy program do śledzenia promieni (ang. *ray tracer*), który wypisywał obraz na konsolę. Teraz umieścimy go w oknie aplikacji desktopowej stworzonej w [Avalonii](https://avaloniaui.net/) i sprawimy, że okno będzie responsywne: obraz będzie pojawiał się stopniowo, renderowanie będzie można anulować, a w obliczeniach wezmą udział wszystkie rdzenie.

```bash
dotnet run -c Release
```

Uruchamiaj ją w konfiguracji Release, tak jak w Zadaniu 1 – w konfiguracji Debug pojedyncze renderowanie trwa około dziesięć razy dłużej.

### Etap 1: Okno, które nie odpowiada

Pobierz kod startowy poniżej. Jest to aplikacja Avalonia:

- `Tracing/` – program do śledzenia promieni z warsztatu 3,
- `Views/MainWindow.axaml` – układ okna,
- `Views/MainWindow.axaml.cs` – procedury obsługi zdarzeń,
- `Views/ImageExtensions.cs` – kopiowanie `Image` do bitmapy Avalonii,
- `App.axaml`, `Program.cs` – uruchamianie aplikacji.

Katalog `Tracing` zawiera kod z warsztatu 3 (przestrzeń nazw `RayTracer.Tracing`) z kilkoma dodatkami:

- `Metal` – materiał odbijający jak lustro; jego parametr `Fuzz` (`0`–`1`) rozmywa odbicie.
- `Scenes.Default()` i `Scenes.DefaultCamera()` – scena używana w tym zadaniu i kamera renderująca obraz 640x360 ze `100` próbkami na piksel.
- `Camera.ImageHeight` – wysokość obrazu.
- `RenderUpdate` i `Camera.RenderProgressive` – używane od Etapu 3; na razie `RenderProgressive` rzuca `NotImplementedException`.

Okno zawiera przyciski `RenderButton` i `CancelButton`, pasek postępu `RenderProgress`, tekst `ProgressText` oraz obraz `RenderImage`. W `MainWindow.axaml.cs` są one dostępne jako pola, `RenderButton_Click` i `CancelButton_Click` obsługują kliknięcia, a `ShowImage(Image image)` wyświetla wyrenderowany obraz.

> [!TIP]
> Klasa `RayTracer.Tracing.Image` ma tę samą nazwę co kontrolka Avalonii `Avalonia.Controls.Image`. `MainWindow.axaml.cs` wybiera naszą klasę za pomocą **aliasu using**: `using Image = RayTracer.Tracing.Image;`.

Uruchom aplikację, kliknij **Render** i spróbuj przesunąć okno lub zmienić jego rozmiar w trakcie renderowania. Okno przestaje odpowiadać, dopóki obraz nie będzie gotowy: nie jest odrysowywane i nie reaguje na kliknięcia.

Jak większość frameworków interfejsu użytkownika, Avalonia obsługuje wszystko, co dzieje się w oknie – kliknięcia, klawisze, odrysowywanie – w jednym **wątku UI**, który pobiera zdarzenia z kolejki jedno po drugim. `RenderButton_Click` wykonuje się w tym wątku, więc dopóki renderuje obraz, żadne inne zdarzenie nie jest obsługiwane.

> [!NOTE]
> #### Etap 1
> {{< filetree dir="labs/w08.concurrency/RayTracer.01" >}}

### Etap 2: Renderowanie w tle

Przeniesiemy renderowanie do wątku z puli wątków, aby wątek UI mógł w tym czasie obsługiwać zdarzenia.

> [!IMPORTANT]
> #### Wątek UI i `await`
>
> Kontrolek można używać **wyłącznie** w wątku UI – zmiana `ProgressText.Text` z innego wątku rzuca `InvalidOperationException`. Gdy `await` zawiesza metodę wykonywaną w wątku UI, zapamiętuje `SynchronizationContext` tego wątku, a metoda zostaje później wznowiona ponownie **w wątku UI**:
> ```csharp
> Image image = await Task.Run(() => camera.Render(world)); // Render runs on a pool thread
> ShowImage(image); // back on the UI thread
> ```
> Kod wewnątrz `Task.Run` nie może dotykać żadnych kontrolek.

> [!IMPORTANT]
> #### Procedury obsługi zdarzeń `async void`
>
> Procedura obsługi zdarzenia musi zwracać `void`, więc aby użyć w niej `await`, oznacz ją jako `async void`. Używaj `async void` wyłącznie w procedurach obsługi zdarzeń: nikt nie może poczekać na taką metodę, a wyjątek, który się z niej wydostanie, zwykle powoduje awarię aplikacji. Zawsze obsługuj wyjątki wewnątrz niej.

Zmodyfikuj `RenderButton_Click`:

1. Oznacz metodę jako `async void`.
2. Na początku wyłącz `RenderButton` (`IsEnabled = false`), aby nie dało się uruchomić renderowania dwa razy.
3. Wyrenderuj obraz za pomocą `Image image = await Task.Run(() => camera.Render(world));`.
4. Otocz ciało metody blokiem `try`/`catch`/`finally`: wyświetl komunikat wyjątku w `ProgressText`, a w `finally` ponownie włącz `RenderButton`.

Okno pozostaje teraz responsywne, ale nic nie widać, dopóki cały obraz nie będzie gotowy.

> [!NOTE]
> #### Etap 2
> {{< filetree dir="labs/w08.concurrency/RayTracer.02" >}}

### Etap 3: Renderowanie progresywne

`Camera.Render` oblicza wszystkie `100` próbek pierwszego piksela, potem drugiego piksela i tak dalej. Zamiast tego będziemy renderować w **przebiegach**: każdy przebieg dodaje jedną próbkę do każdego piksela. Po każdym przebiegu możemy wyświetlić średnią z dotychczasowych próbek – zaszumiony obraz pojawi się od razu i z każdym przebiegiem będzie coraz gładszy.

> [!IMPORTANT]
> #### Raportowanie postępu: `IProgress<T>`
>
> Interfejs `IProgress<T>` ma jedną metodę `Report(T value)`. Jego implementacja `Progress<T>` przyjmuje funkcję zwrotną (ang. *callback*) i **zapamiętuje `SynchronizationContext` wątku, w którym została utworzona**. `Report`, wywołana w dowolnym wątku, zleca wykonanie funkcji zwrotnej w tym kontekście i natychmiast kończy działanie:
> ```csharp
> var progress = new Progress<int>(percent => RenderProgress.Value = percent); // created on the UI thread
> await Task.Run(() => DoWork(progress)); // DoWork calls progress.Report(...) on a pool thread
> ```

Cała współpraca obu wątków wygląda tak:

```mermaid
%%{init: {"fontFamily": "ui-monospace, SFMono-Regular, Consolas, liberation mono, Menlo, monospace"}}%%
sequenceDiagram
    participant UI as Wątek UI
    participant Pool as Pula wątków
    UI->>Pool: Task.Run(RenderProgressive)
    Note over UI: wolny - obsługuje kliknięcia i odrysowywanie
    loop w każdym przebiegu
        Pool->>UI: progress.Report(update)
        Note over UI: funkcja zwrotna: ShowImage, pasek postępu
    end
    Pool-->>UI: zadanie zakończone - await wznawia metodę
```

W `Camera.cs`:

1. Zaimplementuj `GetRay(int i, int j)`: przenieś do niej z `Render` obliczanie losowego promienia przechodzącego przez piksel `(i, j)` i wywołaj ją w `Render`.
2. Zaimplementuj `Average(Vector3[,] sum, int samples)`, która zwraca **nowy** `Image`, w którym każdy piksel jest równy `sum[i, j] / samples`.
3. Zaimplementuj `RenderProgressive` (na razie zignoruj `cancellationToken`):
   - Utwórz tablicę `Vector3[,] sum` o rozmiarze obrazu.
   - W każdym przebiegu `sample = 1 ... SamplesPerPixel` dodaj po jednej próbce do każdego piksela: `sum[i, j] += RayColor(GetRay(i, j), MaxDepth, world)`.
   - Po każdym przebiegu wywołaj `progress?.Report(new RenderUpdate(Average(sum, sample), sample, SamplesPerPixel))`.
   - Zwróć `Average(sum, SamplesPerPixel)`.

> [!WARNING]
> Funkcja zwrotna wykonuje się później, w wątku UI, podczas gdy wątek roboczy oblicza już kolejny przebieg. Dlatego każda aktualizacja niesie **nowy** `Image`: gdyby oba wątki korzystały z tej samej tablicy, wątek UI odczytywałby dane, które są w tym czasie modyfikowane.

W `RenderButton_Click`:

1. Na początku renderowania ustaw `RenderProgress.Value` na `0`.
2. Utwórz `Progress<RenderUpdate>`, którego funkcja zwrotna wywołuje `ShowImage(update.Image)`, ustawia `RenderProgress.Value` na procent zakończonych przebiegów i wyświetla w `ProgressText` tekst `Rendering: 7/100 samples per pixel`.
3. Wywołaj `camera.RenderProgressive(world, progress)` zamiast `camera.Render(world)`.
4. Po zakończeniu renderowania ustaw `RenderProgress.Value` na `100` i wyświetl całkowity czas.

> [!NOTE]
> #### Etap 3
> ![Etap 3]({{< relurl "/labs/w08.concurrency/RayTracer.03/image.png" >}})
> {{< filetree dir="labs/w08.concurrency/RayTracer.03" >}}

### Etap 4: Anulowanie

Wątku nie da się bezpiecznie zatrzymać z zewnątrz – mógłby zostać przerwany w trakcie modyfikowania danych. Zamiast tego .NET stosuje **kooperacyjne anulowanie**: prosimy operację o zatrzymanie się, a operacja co jakiś czas sprawdza, czy została o to poproszona.

> [!IMPORTANT]
> #### `CancellationTokenSource` i `CancellationToken`
>
> Kod, który chce anulować operację, ma `CancellationTokenSource` i wywołuje jego metodę `Cancel()`. Operacja otrzymuje jego `Token` – wartość typu `CancellationToken`, która pozwala jedynie sprawdzić, czy zgłoszono żądanie anulowania:
> ```csharp
> using var cts = new CancellationTokenSource();
> Task task = Task.Run(() =>
> {
>     for (int i = 0; i < 1_000_000; i++)
>     {
>         cts.Token.ThrowIfCancellationRequested(); // throws OperationCanceledException after Cancel()
>         DoUnitOfWork(i);
>     }
> }, cts.Token);
>
> cts.Cancel(); // e.g. in a button handler
> ```
> Anulowana operacja rzuca `OperationCanceledException`, a `await` rzuca go ponownie. Większość metod asynchronicznych w .NET przyjmuje `CancellationToken` jako ostatni parametr.

1. W `RenderProgressive` wywołaj `cancellationToken.ThrowIfCancellationRequested()` na początku każdego wiersza.
2. W `MainWindow` dodaj pole `CancellationTokenSource? _cts`.
3. W `RenderButton_Click`:
   - utwórz źródło za pomocą `using var cts = new CancellationTokenSource();` i zapisz je w `_cts`;
   - włącz `CancelButton` na początku renderowania;
   - przekaż `cts.Token` do `RenderProgressive` oraz jako drugi argument `Task.Run`;
   - dodaj `catch (OperationCanceledException)` (przed ogólnym `catch`), który wyświetla tekst `Rendering canceled.`;
   - w `finally` ustaw `_cts` na `null` i wyłącz `CancelButton`.
4. W `CancelButton_Click` wywołaj `_cts?.Cancel()`.
5. Nadpisz `OnClosing(WindowClosingEventArgs e)`: anuluj renderowanie, a potem wywołaj `base.OnClosing(e)`.

Rozpocznij renderowanie i je anuluj – ostatni progresywny obraz pozostaje w oknie.

> [!NOTE]
> #### Etap 4
> {{< filetree dir="labs/w08.concurrency/RayTracer.04" >}}

### Etap 5: Renderowanie równoległe i współdzielony stan

Renderowanie wciąż wykorzystuje jeden rdzeń. Wiersze w przebiegu są niezależne, więc możemy obliczać je równolegle – tak jak w Zadaniu 1.

#### Równoległe przebiegi

W `RenderProgressive` zastąp pętlę po wierszach wywołaniem `Parallel.For(0, _imageHeight, options, j => { ... })`, gdzie:

```csharp
var options = new ParallelOptions { CancellationToken = cancellationToken };
```

Usuń z pętli wywołanie `ThrowIfCancellationRequested` – `Parallel.For` sam sprawdza token i rzuca `OperationCanceledException`, gdy zostanie anulowany.

> [!WARNING]
> Przekazuj token przez `ParallelOptions`. Wyjątki rzucone w ciele pętli równoległej są zbierane w `AggregateException`. Tylko pętla, która zna token, zamienia anulowanie w zwykły `OperationCanceledException`, którego oczekuje nasze `catch`.

Pętlę można bezpiecznie wykonywać równolegle:

- każda iteracja zapisuje tylko do własnego wiersza `sum`;
- scena, materiały i kamera są tylko odczytywane;
- liczby losowe pochodzą z `Random.Shared`, który jest bezpieczny wątkowo. Pojedynczy obiekt `new Random()` używany przez wiele wątków **nie jest** – jego stan wewnętrzny może zostać uszkodzony.

Renderowanie jest teraz kilka razy szybsze.

#### Zliczanie próbek

Policzmy próbki pobrane przez kamerę. W `Camera` dodaj pole `private long _samplesTaken;` i właściwość `public long SamplesTaken => _samplesTaken;`. Zwiększaj licznik po każdej próbce:

```csharp
sum[i, j] += RayColor(GetRay(i, j), MaxDepth, world);
_samplesTaken++;
```

Po zakończeniu renderowania wyświetl liczbę próbek w `ProgressText`, obok oczekiwanej liczby `image.Width * image.Height * camera.SamplesPerPixel`:

```text
Done in 0.9 s. Samples taken: 14,476,918 (expected 23,040,000).
```

W naszym przebiegu brakowało ponad jednej trzeciej próbek, mimo że wszystkie zostały obliczone.

> [!IMPORTANT]
> #### Wyścigi
>
> `_samplesTaken++` to trzy kroki: **odczytaj** wartość, **dodaj** jeden, **zapisz** ją z powrotem. Dwa wątki mogą oba odczytać `100` i oba zapisać `101` – jedno zwiększenie zostaje utracone. Gdy wynik zależy od tego, w jakiej kolejności wykonają się operacje różnych wątków, mamy do czynienia z **wyścigiem** (ang. *race condition*). Wyścigi są trudne do wykrycia: kod zwykle działa, a błąd pojawia się losowo.

> [!IMPORTANT]
> #### `lock` i `Interlocked`
>
> `lock` czyni z bloku kodu **sekcję krytyczną** – w danej chwili może go wykonywać tylko jeden wątek, a pozostałe czekają. Od .NET 9 zalecanym obiektem do blokowania jest `System.Threading.Lock`:
> ```csharp
> private readonly Lock _lock = new();
>
> lock (_lock)
> {
>     _samplesTaken++;
> }
> ```
> Dla prostych operacji na jednej zmiennej klasa `Interlocked` udostępnia operacje **atomowe**: `Interlocked.Increment(ref x)`, `Interlocked.Add(ref x, n)`, `Interlocked.CompareExchange(...)`. Są one znacznie tańsze niż blokada. Odczyt wartości typu `long` nie jest atomowy na platformach 32-bitowych; `Interlocked.Read(ref x)` jest atomowy wszędzie.

1. Dodaj do `Camera` pole `private readonly Lock _lock = new();`, zabezpiecz inkrementację za pomocą `lock (_lock)` i uruchom aplikację:
   ```text
   Done in 7.0 s. Samples taken: 23,040,000 (expected 23,040,000).
   ```
   Liczba jest poprawna, ale na naszym komputerze renderowanie równoległe jest teraz **wolniejsze niż jednowątkowe**: wszystkie wątki rywalizują o tę samą blokadę 23 miliony razy.
2. Synchronizuj jak najrzadziej. Usuń blokadę i inkrementację z wewnętrznej pętli, a po każdym wierszu dodaj od razu cały wiersz: `Interlocked.Add(ref _samplesTaken, _imageWidth)`. We właściwości odczytuj wartość za pomocą `Interlocked.Read(ref _samplesTaken)`.
   ```text
   Done in 1.0 s. Samples taken: 23,040,000 (expected 23,040,000).
   ```

> [!NOTE]
> #### Etap 5
> ![Etap 5]({{< relurl "/labs/w08.concurrency/RayTracer.05/image.png" >}})
> {{< filetree dir="labs/w08.concurrency/RayTracer.05" >}}

## Przykładowe zadania

Wykonaj przykładowe zadanie z poprzedniego roku. Jeżeli jesteś w stanie je wykonać w przeciągu 90 minut, oznacza to, że jesteś dobrze przygotowany do zajęć.

- [Zadanie 1: Gra w życie Conwaya (równoległość, asynchroniczny interfejs użytkownika i anulowanie)]({{< ref "/labs/08.concurrency/example1" >}})
