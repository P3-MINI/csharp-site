---
title: "Współbieżność"
weight: 80
---

## Tutorial 8: Współbieżność

Zakres tego laboratorium obejmuje programowanie współbieżne i równoległe w .NET: wątki (`Thread`) i pulę wątków, zadania (`Task.Run`, `Task.WaitAll`), równoległość danych (`Parallel.For`), programowanie asynchroniczne (`async`/`await`), responsywne interfejsy użytkownika (`SynchronizationContext`, `IProgress<T>`), kooperacyjne anulowanie (`CancellationToken`) oraz ochronę współdzielonego stanu (`lock`, `Interlocked`).

Do tej pory wszystkie nasze programy wykonywały się w jednym wątku – instrukcja po instrukcji. Współczesne komputery mają wiele rdzeni procesora, a pojedynczy wątek wykorzystuje tylko jeden z nich. Pojedynczy wątek jest też problemem w aplikacjach z interfejsem graficznym: dopóki wątek jest zajęty obliczeniami, nikt nie obsługuje kliknięć ani nie odrysowuje okna.

**Współbieżność** oznacza, że kilka zadań jest w toku w tym samym czasie – ich okresy życia nakładają się, nawet jeśli na pojedynczym rdzeniu jedynie wykonują się na zmianę. **Równoległość** oznacza, że kilka zadań jest wykonywanych dosłownie w tej samej chwili, na różnych rdzeniach. W tym tutorialu wykorzystamy równoległość, aby szybciej liczyć (Zadanie 1, około 35 minut), oraz współbieżność, aby aplikacja okienkowa pozostawała responsywna w trakcie obliczeń (Zadanie 2, około 55 minut).

Więcej szczegółów można znaleźć w wykładach: [Wątki]({{< ref "/lectures/09.concurrency/threads" >}}), [Zadania]({{< ref "/lectures/09.concurrency/tasks" >}}), [Programowanie asynchroniczne]({{< ref "/lectures/09.concurrency/asynchronous-programming" >}}), [Kontekst synchronizacji]({{< ref "/lectures/09.concurrency/synchronization-context" >}}), [Asynchroniczne sekwencje]({{< ref "/lectures/09.concurrency/asynchronous-streams" >}}), [Parallel]({{< ref "/lectures/09.concurrency/parallel" >}}) oraz [Blokowanie wyłączne]({{< ref "/lectures/12.synchronization/exclusive-locking" >}}).

### Metody asynchroniczne: `async` i `await`

Wiele operacji spędza większość czasu na **czekaniu** – na odpowiedź z sieci, odczyt pliku albo obliczenia wykonywane w innym wątku. Metody wykonujące takie operacje zwracają `Task` (lub `Task<T>`, gdy zwracają wynik) – obiekt reprezentujący operację, która zakończy się w przyszłości. Zgodnie z konwencją ich nazwy kończą się na `Async`.

Operator `await` czeka na zakończenie zadania **bez blokowania wątku**. Jeśli zadanie jeszcze się nie zakończyło, metoda zostaje zawieszona, a wątek wraca do innej pracy; gdy zadanie się zakończy, wykonanie metody jest wznawiane zaraz za `await`. W przypadku `Task<T>` operator `await` dodatkowo wydobywa wynik:

```csharp
async Task<int> CountLinesAsync(string path)
{
    string[] lines = await File.ReadAllLinesAsync(path); // the thread is free while the file is being read
    return lines.Length;
}

int count = await CountLinesAsync("data.txt");
```

Metoda używająca `await` musi być oznaczona modyfikatorem `async`. Kompilator zamienia ją w maszynę stanów, którą można zawiesić i wznowić – samo `async` **nie tworzy** żadnego wątku. Metoda `async` zwraca `Task` (brak wyniku), `Task<T>` (wynik typu `T`) lub – wyłącznie w przypadku procedur obsługi zdarzeń – `void`. Wyjątki rzucone wewnątrz metody `async` są zapisywane w zwracanym zadaniu i ponownie rzucane przez `await`.

`await Task.Delay(milliseconds, token)` to asynchroniczny odpowiednik `Thread.Sleep`: czeka, nie blokując żadnego wątku (po anulowaniu rzuca `TaskCanceledException`, który dziedziczy po `OperationCanceledException`).

Aby poczekać na kilka operacji, najpierw uruchom je wszystkie, a dopiero potem poczekaj na nie razem za pomocą `Task.WhenAll` – dzięki temu ich czasy oczekiwania nakładają się na siebie:

```csharp
Task<int> first = CountLinesAsync("a.txt");
Task<int> second = CountLinesAsync("b.txt");
int[] counts = await Task.WhenAll(first, second);
```

> [!WARNING]
> Nie blokuj się na zadaniach za pomocą `.Result` lub `.Wait()` w kodzie, który może użyć `await`. Blokowanie marnuje wątek, a w aplikacji z interfejsem użytkownika może doprowadzić do **zakleszczenia** (ang. *deadlock*): zablokowany wątek UI czeka na zadanie, a zadanie czeka na wątek UI, aby wznowić wykonanie po `await`.

### Asynchroniczne sekwencje: `IAsyncEnumerable<T>`

Zadania z tego tutorialu nie korzystają z asynchronicznych sekwencji, ale będą one potrzebne w przykładowym zadaniu (oraz na laboratorium).

`IEnumerable<T>` i `yield return` tworzą sekwencję elementów jeden po drugim. Gdy wytworzenie każdego elementu wymaga czekania (np. odczytu kolejnej linii pliku lub odebrania kolejnej wiadomości z sieci), użyj `IAsyncEnumerable<T>`: iterator `async` może używać zarówno `await`, jak i `yield return`, a konsument iteruje po nim za pomocą `await foreach`:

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

Atrybut `[EnumeratorCancellation]` (przestrzeń nazw `System.Runtime.CompilerServices`) pozwala konsumentowi przekazać token anulowania za pomocą `ReadLinesAsync(path).WithCancellation(token)`. Tokeny anulowania zostaną omówione w Zadaniu 2, w Etapie 4.

## Zadanie 1 - Mandelbrot: pomiary wydajności równoległości

W ramach tego zadania przyspieszysz generowanie obrazu [zbioru Mandelbrota](https://pl.wikipedia.org/wiki/Zbi%C3%B3r_Mandelbrota), korzystając z kilku technik zrównoleglania obliczeń ograniczonych przez procesor (ang. *CPU-bound*), i zmierzysz, jak bardzo każda z nich pomaga. Każda technika jest zaimplementowana jako osobna klasa *generatora*, a program uruchamia je wszystkie po kolei i wypisuje tabelę z ich czasami:

```bash
dotnet run -c Release                      # default: 10000 iterations, 1500x1500 pixels
dotnet run -c Release -- 5000 1000 1000    # maxIterations width height
```

Dla każdego piksela program odwzorowuje jego położenie na liczbę zespoloną `c = a + bi` z kwadratu `[-2, 2] x [-2, 2]` i iteruje `z = z² + c`, zaczynając od `z = 0`. Jeśli `|z|` przekroczy `2`, ciąg ucieka do nieskończoności i punkt nie należy do zbioru; im mniej iteracji to zajmie, tym jaśniejszy piksel. Punkty należące do zbioru nigdy nie uciekają, więc dla każdego z nich pętla wykonuje wszystkie `maxIterations` iteracji – są one malowane na czarno i to w nich odbywa się niemal całość obliczeń.

> [!WARNING]
> Wydajność zawsze mierz w konfiguracji **Release** (`dotnet run -c Release`; w Riderze lub Visual Studio przełącz konfigurację z *Debug* na *Release*). Kompilacje Debug wyłączają większość optymalizacji kompilatora, a ich czasy niewiele mówią o rzeczywistej wydajności kodu.

### Etap 1: Punkt odniesienia

Pobierz kod startowy (*Etap 1* poniżej), uruchom go i przeczytaj. Zanim cokolwiek zrównoleglimy, musimy zrozumieć, co robi program i ile czasu zajmuje mu praca w jednym wątku.

Obraz jest przechowywany w małej, gotowej klasie `Bitmap` (`Bitmap.cs`): `SetPixel(x, y, r, g, b)` zapisuje jeden piksel, a `Save(path)` zapisuje obraz do pliku BMP, który można otworzyć w dowolnej przeglądarce obrazów. Różne piksele zajmują różne bajty wewnętrznej tablicy, więc zapisywanie różnych pikseli z różnych wątków jest bezpieczne.

#### Klasa MandelbrotSetGenerator

Klasa abstrakcyjna `MandelbrotSetGenerator` (`Generators/MandelbrotSetGenerator.cs`) zawiera wszystko, co nie zależy od sposobu podziału pracy między wątki:

1. `int MaxIterations` – maksymalna liczba iteracji dla pojedynczego piksela.
2. `string Name` – nazwa generatora (nazwa klasy, `GetType().Name`).
3. `TimeSpan Generate(int width, int height, string directory = ".")` – tworzy obraz, wywołuje `PopulateImage`, zapisuje obraz jako `{Name}.bmp` i zwraca czas wykonania `PopulateImage`. Za pomocą `Stopwatch` mierzone są tylko obliczenia – zapis pliku BMP jest taki sam dla wszystkich generatorów i jedynie zaciemniałby porównanie.
4. `protected abstract void PopulateImage(Bitmap image)` – wypełnia każdy piksel obrazu. **To tę metodę będziesz implementować w każdym generatorze.**
5. `protected void PopulateRow(Bitmap image, int y)` – oblicza i zapisuje wszystkie piksele wiersza `y`. Każde wywołanie zapisuje tylko do własnego wiersza, więc wywołania dla różnych wierszy mogą bezpiecznie wykonywać się w tym samym czasie.

Klasa `SingleThreadGenerator` (`Generators/SingleThreadGenerator.cs`) implementuje `PopulateImage` za pomocą prostej pętli po wszystkich wierszach. Stanowi ona **punkt odniesienia** dla wszystkich pomiarów.

#### Pomiar wydajności

`Program.cs` wczytuje opcjonalne argumenty, tworzy tablicę generatorów, uruchamia każdy z nich i wypisuje jego czas oraz **przyspieszenie** (ang. *speedup*) – czas punktu odniesienia podzielony przez czas generatora. W kolejnych etapach będziesz dodawać do tej tablicy nowe generatory.

```text
Mandelbrot set 1500x1500, 10000 iterations, 24 logical processors

Generator                     Time [ms]  Speedup
------------------------------------------------
SingleThreadGenerator              4509    1.00x
```

Twoje czasy będą inne – zależą od procesora. Po uruchomieniu w katalogu projektu pojawi się plik `SingleThreadGenerator.bmp`:

<div style="text-align: center;">
  <img src="{{< relurl "/labs/w08.concurrency/mandelbrotset.png" >}}" width="400px" alt="mandelbrotset.png" />
</div>

> [!TIP]
> `TimeSpan` obsługuje działania arytmetyczne: podzielenie jednego `TimeSpan` przez drugi (`baseline / elapsed`) daje wartość typu `double`. `Stopwatch` mierzy czas za pomocą zegara wysokiej rozdzielczości – nigdy nie używaj `DateTime.Now` do mierzenia krótkich odcinków czasu.

> [!NOTE]
> #### Etap 1
> {{< filetree dir="labs/w08.concurrency/Fractals.01" >}}

### Etap 2: Wątki

Twój komputer ma kilka procesorów logicznych (`Environment.ProcessorCount`), ale `SingleThreadGenerator` wykorzystuje tylko jeden z nich. Podzielimy obraz na `N` poziomych pasów i obliczymy każdy pas w osobnym wątku.

> [!IMPORTANT]
> #### `Thread`: `Start` i `Join`
>
> Obiekt `Thread` reprezentuje wątek systemu operacyjnego. Konstruktor przyjmuje kod do wykonania (delegat); wątek zaczyna go wykonywać dopiero po wywołaniu `Start()`. `Join()` blokuje wątek wywołujący do czasu zakończenia wątku:
> ```csharp
> var thread = new Thread(() => Console.WriteLine("Hello from another thread"));
> thread.Start();  // the new thread runs in parallel with the current one
> thread.Join();   // wait until it finishes
> ```
> Aby uruchomić `N` wątków równolegle, najpierw uruchom je wszystkie, a dopiero potem poczekaj na wszystkie za pomocą `Join()`. Wywołanie `Join()` zaraz po `Start()` w tej samej iteracji pętli spowodowałoby wykonanie wątków jeden po drugim.

Utwórz klasę `MultiThreadGenerator` (`Generators/MultiThreadGenerator.cs`) dziedziczącą po `MandelbrotSetGenerator`, z konstruktorem głównym `MultiThreadGenerator(int maxIterations)`. W `PopulateImage`:

1. Niech `N = Environment.ProcessorCount` i `rowsPerThread = height / N`.
2. Dla każdego `t` od `0` do `N - 1` oblicz zakres wierszy pasa: `startRow = t * rowsPerThread`, `endRow = startRow + rowsPerThread`. Ostatni pas musi dodatkowo objąć pozostałe wiersze, gdy `height` nie jest podzielne przez `N` (jego `endRow` wynosi `height`).
3. Utwórz wątek, który wywołuje `PopulateRow` dla każdego wiersza swojego pasa, zapisz go w tablicy i uruchom.
4. Po uruchomieniu wszystkich wątków poczekaj na każdy z nich za pomocą `Join()`.

Wątki zapisują do rozłącznych wierszy obrazu, więc nie potrzebują żadnej synchronizacji.

> [!IMPORTANT]
> #### Przechwytywanie zmiennych w lambdach
>
> Lambda przechwytuje **zmienne**, a nie ich wartości. Jeśli wątek odczyta zmienną, gdy pętla już ją zmieniła, zobaczy nową wartość. Klasycznym błędem jest przechwycenie licznika pętli `for` – dla całej pętli istnieje tylko jedno `t`:
> ```csharp
> for (var t = 0; t < threadCount; t++)
> {
>     threads[t] = new Thread(() => Work(t)); // BUG: by the time the thread runs, t may be 1, 2, ... or threadCount
>     threads[t].Start();
> }
> ```
> Zmienna zadeklarowana **wewnątrz** ciała pętli jest nową zmienną w każdej iteracji, więc każda lambda przechwytuje własną kopię:
> ```csharp
> for (var t = 0; t < threadCount; t++)
> {
>     var startRow = t * rowsPerThread; // a fresh variable in every iteration
>     threads[t] = new Thread(() => Work(startRow));
>     threads[t].Start();
> }
> ```
> Zmienna pętli `foreach` również jest nową zmienną w każdej iteracji (od C# 5), więc problem dotyczy wyłącznie pętli `for`.

Dodaj `new MultiThreadGenerator(maxIterations)` do tablicy generatorów w `Program.cs` i uruchom program:

```text
Mandelbrot set 1500x1500, 10000 iterations, 24 logical processors

Generator                     Time [ms]  Speedup
------------------------------------------------
SingleThreadGenerator              4595    1.00x
MultiThreadGenerator               1010    4.55x
```

Sprawdź, czy `MultiThreadGenerator.bmp` jest identyczny z `SingleThreadGenerator.bmp`. Zwróć uwagę na przyspieszenie – jest dużo mniejsze niż liczba procesorów logicznych. Dlaczego tak jest, dowiemy się w Etapie 4.

> [!NOTE]
> #### Etap 2
> {{< filetree dir="labs/w08.concurrency/Fractals.02" >}}

### Etap 3: Zadania

Tworzenie wątku systemu operacyjnego jest kosztowne: każdy wątek dostaje własny stos (około 1 MB zarezerwowanej pamięci lub więcej), a system operacyjny musi go przygotować i potem zlikwidować. W przypadku krótkich fragmentów pracy lepiej jest ponownie wykorzystywać istniejące wątki – **pula wątków** utrzymuje zbiór wątków roboczych, które wykonują zakolejkowane elementy pracy jeden po drugim.

> [!IMPORTANT]
> #### `Task.Run` i `Task.WaitAll`
>
> `Task` reprezentuje operację, która zakończy się w przyszłości. `Task.Run` umieszcza delegat w kolejce puli wątków i natychmiast zwraca `Task` reprezentujący jego wykonanie. `Task.WaitAll` blokuje do czasu zakończenia wszystkich podanych zadań:
> ```csharp
> var tasks = new Task[3];
> for (var i = 0; i < tasks.Length; i++)
> {
>     var id = i; // a fresh variable for the lambda, as before
>     tasks[i] = Task.Run(() => Console.WriteLine($"Task {id} on thread {Environment.CurrentManagedThreadId}"));
> }
> Task.WaitAll(tasks);
> ```
> Jeśli któreś zadanie rzuci wyjątek, `Task.WaitAll` rzuci go ponownie, opakowanego w `AggregateException` – w przeciwieństwie do wyjątku w `Thread`, który kończy cały proces.

Utwórz klasę `TasksGenerator` (`Generators/TasksGenerator.cs`) z konstruktorem głównym `TasksGenerator(int maxIterations)`. Podziel obraz na te same `N = Environment.ProcessorCount` pasy co w `MultiThreadGenerator`, ale zamiast tworzyć wątki, uruchom każdy pas za pomocą `Task.Run` i poczekaj na wszystkie za pomocą `Task.WaitAll`.

Dodaj generator do `Program.cs` i uruchom program:

```text
Mandelbrot set 1500x1500, 10000 iterations, 24 logical processors

Generator                     Time [ms]  Speedup
------------------------------------------------
SingleThreadGenerator              4743    1.00x
MultiThreadGenerator               1138    4.17x
TasksGenerator                      982    4.83x
```

Oba generatory dzielą pracę w ten sam sposób, więc ich czasy są podobne. Każdy z nich tworzy tylko `N` jednostek pracy, z których każda trwa około sekundy – koszt utworzenia `N` wątków jest w porównaniu z tym pomijalny. Pula wątków opłaca się wtedy, gdy elementów pracy jest wiele, a każdy jest krótki.

> [!NOTE]
> #### Etap 3
> {{< filetree dir="labs/w08.concurrency/Fractals.03" >}}

### Etap 4: Równoważenie obciążenia

Program działa teraz na wszystkich procesorach logicznych, ale przyspieszenie wciąż jest dalekie od `N`. Spójrz jeszcze raz na obraz: czarne piksele, z których każdy wymaga `maxIterations` iteracji, znajdują się w środkowych wierszach obrazu. Górne i dolne pasy zawierają niemal wyłącznie białe piksele, które uciekają po kilku iteracjach. Wątki, które je liczą, kończą pracę niemal natychmiast i potem bezczynnie czekają, podczas gdy kilka wątków, którym przypadły środkowe pasy, wykonuje prawie całą pracę. Całkowity czas to czas **najwolniejszego** wątku.

> [!IMPORTANT]
> #### Podział statyczny i nierównomierne obciążenie
>
> Podział pracy na równe części przed rozpoczęciem obliczeń (**podział statyczny**, ang. *static partitioning*) jest efektywny tylko wtedy, gdy każda część kosztuje tyle samo. Gdy koszt jest różny – tak jak w przypadku wierszy zbioru Mandelbrota – niektórzy wykonawcy kończą wcześniej i czekają na pozostałych. Są dwa sposoby zaradzenia temu:
> - **Przeplatanie** (ang. *interleaving*): przydziel każdemu wykonawcy mieszankę tanich i drogich elementów, np. wątek `t` przetwarza wiersze `t`, `t + N`, `t + 2N`, ... Każdy wątek dostaje wtedy wiersze z całego obrazu, więc wszystkie wątki wykonują podobną ilość pracy.
> - **Podział dynamiczny** (ang. *dynamic partitioning*): podziel pracę na wiele małych kawałków i pozwól bezczynnym wykonawcom brać kolejny kawałek, gdy tylko skończą poprzedni. Tak właśnie działa `Parallel.For`.

> [!IMPORTANT]
> #### `Parallel.For`
>
> `Parallel.For(from, to, body)` wykonuje `body(i)` dla każdego `i` od `from` (włącznie) do `to` (wyłącznie), równolegle w kilku wątkach puli, i kończy działanie, gdy wszystkie iteracje się zakończą. Wątek wywołujący również bierze udział w pracy:
> ```csharp
> Parallel.For(0, 100, i => Console.WriteLine($"{i} on thread {Environment.CurrentManagedThreadId}"));
> ```
> Iteracje są dzielone między wątki dynamicznie, a ich kolejność jest nieokreślona. Ciało pętli musi więc być bezpieczne do równoległego wykonania dla różnych `i` – tutaj każda iteracja zapisuje do innego wiersza.

Utwórz dwa nowe generatory:

1. `ParallelGenerator` (`Generators/ParallelGenerator.cs`) – oblicza wiersze za pomocą pojedynczej pętli `Parallel.For` po `0..height`, wywołując `PopulateRow` dla każdego wiersza.
2. `InterleavedThreadGenerator` (`Generators/InterleavedThreadGenerator.cs`) – tworzy `N = Environment.ProcessorCount` wątków, tak jak `MultiThreadGenerator`, ale wątek `t` przetwarza wiersze `y = t, t + N, t + 2N, ...`, dopóki `y < height`.

Dodaj oba generatory do `Program.cs` i uruchom program:

```text
Mandelbrot set 1500x1500, 10000 iterations, 24 logical processors

Generator                     Time [ms]  Speedup
------------------------------------------------
SingleThreadGenerator              4461    1.00x
MultiThreadGenerator               1009    4.42x
TasksGenerator                     1155    3.86x
ParallelGenerator                   400   11.17x
InterleavedThreadGenerator          347   12.84x
```

Wszystkie pięć obrazów powinno być identycznych. Uruchom program kilka razy – czasy różnią się między uruchomieniami, zwłaszcza dla szybkich generatorów. Następnie uzupełnij tabelę swoimi wynikami (możesz też wypróbować inne rozmiary i liczby iteracji):

| Generator                    | Czas [ms] | Przyspieszenie |
|------------------------------|-----------|----------------|
| `SingleThreadGenerator`      |           | 1.00x          |
| `MultiThreadGenerator`       |           |                |
| `TasksGenerator`             |           |                |
| `ParallelGenerator`          |           |                |
| `InterleavedThreadGenerator` |           |                |

Odpowiedz na następujące pytania:

1. Dlaczego `InterleavedThreadGenerator` jest kilkukrotnie szybszy niż `MultiThreadGenerator`, mimo że oba używają tej samej liczby wątków i obliczają te same piksele?
2. Dlaczego `ParallelGenerator` i `InterleavedThreadGenerator` wciąż nie osiągają przyspieszenia równego liczbie procesorów logicznych? (Podpowiedź: procesory logiczne to nie to samo co rdzenie fizyczne, wątki rywalizują o współdzielone zasoby, takie jak pamięć i pamięci podręczne, a całkowity czas to nadal czas najwolniejszego wykonawcy).
3. Czy przeplatanie nadal by pomagało, gdyby obliczenie każdego piksela zajmowało tyle samo czasu?

> [!TIP]
> `Parallel.For` to zwykle najlepszy wybór dla pętli po niezależnych elementach obliczeń ograniczonych przez procesor: automatycznie równoważy obciążenie, ponownie wykorzystuje wątki z puli i dostosowuje się do liczby procesorów. Wątki twórz ręcznie tylko wtedy, gdy potrzebujesz pełnej kontroli nad nimi.

> [!NOTE]
> #### Etap 4
> {{< filetree dir="labs/w08.concurrency/Fractals.04" >}}

## Zadanie 2 - RayTracer: responsywna aplikacja okienkowa

Na warsztacie 3 napisaliśmy program śledzący ścieżki promieni (ang. *path tracer*), który wypisywał obraz na konsolę. Renderowanie trwało chwilę, ale nikomu to nie przeszkadzało – konsola po prostu czekała. W tym zadaniu umieścimy ten sam program w oknie aplikacji desktopowej stworzonej w [Avalonii](https://avaloniaui.net/) i zamienimy zamrożoną aplikację w responsywną: obraz będzie pojawiał się stopniowo, renderowanie będzie można w każdej chwili anulować, a w obliczeniach wezmą udział wszystkie rdzenie procesora.

```bash
dotnet run      # starts the application window
```

### Etap 1: Zamrożone okno

Pobierz kod startowy (*Etap 1* poniżej). Jest to rozwiązanie z pojedynczym projektem aplikacji Avalonia:

```text
RayTracer/
├── Tracing/          <- the ray tracer from Workshop 3
├── Views/
│   ├── MainWindow.axaml      <- the layout of the window
│   ├── MainWindow.axaml.cs   <- event handlers of the window
│   └── ImageExtensions.cs    <- copying an Image into an Avalonia bitmap
├── App.axaml, App.axaml.cs, Program.cs   <- application startup (no changes needed)
└── RayTracer.csproj
```

Katalog `Tracing` zawiera końcowy kod z warsztatu 3 (`Raytracer.05`, w przestrzeni nazw `RayTracer.Tracing`) z kilkoma dodatkami:

1. `Metal` – materiał odbijający promienie jak lustro. Parametr `Fuzz` (`0` – idealne lustro, `1` – bardzo rozmyte odbicie) zaburza odbity promień losowym wektorem, co daje wygląd szczotkowanego metalu. Materiał korzysta z nowej metody `Vector3.Reflect(v, n)`, która odbija wektor `v` względem powierzchni o jednostkowym wektorze normalnym `n`.
2. `Scenes` – `Scenes.Default()` buduje scenę pokazaną w tym tutorialu, a `Scenes.DefaultCamera()` tworzy kamerę renderującą obraz 640x360 ze `100` próbkami na piksel i co najwyżej `10` odbiciami.
3. `Camera.ImageHeight` – właściwość tylko do odczytu z wysokością obrazu.

Okno (`MainWindow.axaml`) zawiera przyciski `RenderButton` i `CancelButton`, pasek postępu `RenderProgress`, tekst `ProgressText` oraz kontrolkę obrazu `RenderImage`. Dzięki atrybutom `x:Name` kontrolki są dostępne jako pola w `MainWindow.axaml.cs`, a atrybuty `Click` łączą przyciski z metodami `RenderButton_Click` i `CancelButton_Click`. Metoda pomocnicza `ShowImage(Image image)` wyświetla wyrenderowany obraz w oknie (korzysta z `ImageExtensions.CopyTo`, która dodatkowo stosuje korekcję gamma).

> [!TIP]
> Klasa `RayTracer.Tracing.Image` ma tę samą nazwę co kontrolka Avalonii `Avalonia.Controls.Image`. `MainWindow.axaml.cs` rozwiązuje ten konflikt za pomocą **aliasu using**: `using Image = RayTracer.Tracing.Image;`.

Uruchom aplikację i kliknij **Render**. Następnie spróbuj przesunąć okno, zmienić jego rozmiar lub je zamknąć w trakcie renderowania obrazu.

Okno zamarza aż do końca renderowania – nie jest nawet odrysowywane. Jak większość frameworków interfejsu użytkownika, Avalonia przetwarza wszystko, co dzieje się w oknie – kliknięcia, wejście z klawiatury, odrysowywanie – w jednym **wątku UI**, w którym działa pętla pobierająca zdarzenia z kolejki i obsługująca je jedno po drugim. `RenderButton_Click` jest wywoływana przez tę pętlę, więc dopóki renderuje obraz, pętla nie obsługuje żadnych innych zdarzeń.

> [!NOTE]
> #### Etap 1
> {{< filetree dir="labs/w08.concurrency/RayTracer.01" >}}

### Etap 2: Renderowanie w tle

Samo renderowanie nie ma nic wspólnego z oknem, więc przeniesiemy je do wątku z puli wątków, a wątek UI w tym czasie będzie obsługiwał zdarzenia.

> [!IMPORTANT]
> #### Wątek UI i `await`
>
> Do kontrolek można odwoływać się **wyłącznie** z wątku UI. Zmiana `ProgressText.Text` z innego wątku rzuca `InvalidOperationException`.
>
> Aby to ułatwić, wątek UI ma `SynchronizationContext` – obiekt, który potrafi zaplanować wykonanie kodu w wątku UI. Gdy `await` zawiesza metodę wykonywaną w wątku UI, przechwytuje ten kontekst, a reszta metody zostaje wznowiona ponownie **w wątku UI**. Zatem w procedurze obsługi zdarzenia:
> ```csharp
> Image image = await Task.Run(() => camera.Render(world)); // Render runs on a thread pool thread
> ShowImage(image);                                         // back on the UI thread - controls are accessible
> ```
> Kod wewnątrz `Task.Run` wykonuje się w wątku z puli wątków, więc nie może dotykać żadnych kontrolek.

> [!IMPORTANT]
> #### Procedury obsługi zdarzeń `async void`
>
> Sygnatura procedury obsługi zdarzenia jest ustalona: zwraca ona `void`. Aby użyć `await` w procedurze obsługi, oznacz ją jako `async void`. To jedyne miejsce, w którym należy używać `async void` – nikt nie może poczekać na taką metodę, a wyjątek, który się z niej wydostanie, nie może zostać przechwycony przez wywołującego i zwykle powoduje awarię aplikacji. Dlatego zawsze obsługuj wyjątki wewnątrz procedury obsługi `async void`.

Zmodyfikuj `RenderButton_Click` w `MainWindow.axaml.cs`:

1. Oznacz metodę jako `async void`.
2. Na początku wyłącz `RenderButton` (`IsEnabled = false`), aby nie dało się uruchomić renderowania dwa razy jednocześnie.
3. Wyrenderuj obraz w puli wątków: `Image image = await Task.Run(() => camera.Render(world));`.
4. Otocz ciało metody blokiem `try`/`catch`/`finally`: w `catch (Exception ex)` wyświetl komunikat wyjątku w `ProgressText`; w `finally` ponownie włącz `RenderButton`.

Uruchom aplikację. Okno można teraz przesuwać i zmieniać jego rozmiar w trakcie renderowania, ale nic nie widać, dopóki cały obraz nie będzie gotowy.

> [!NOTE]
> #### Etap 2
> {{< filetree dir="labs/w08.concurrency/RayTracer.02" >}}

### Etap 3: Renderowanie progresywne

`Camera.Render` oblicza wszystkie `100` próbek pierwszego piksela, potem wszystkie próbki drugiego piksela i tak dalej. Zmienimy tę kolejność: w każdym **przebiegu** dodamy po jednej próbce do każdego piksela. Po każdym przebiegu możemy wyświetlić średnią z dotychczas zebranych próbek – zaszumiony obraz pojawi się po pierwszym przebiegu i z każdym kolejnym będzie coraz gładszy.

> [!IMPORTANT]
> #### Raportowanie postępu: `IProgress<T>`
>
> Interfejs `IProgress<T>` ma jedną metodę `Report(T value)`. Jego standardowa implementacja `Progress<T>` przyjmuje w konstruktorze funkcję zwrotną (ang. *callback*) i **przechwytuje `SynchronizationContext` wątku, w którym została utworzona**. Metoda `Report`, wywołana w dowolnym wątku, planuje wykonanie funkcji zwrotnej w tym kontekście i natychmiast kończy działanie:
> ```csharp
> // Created on the UI thread - the callback will run on the UI thread
> var progress = new Progress<int>(percent => RenderProgress.Value = percent);
>
> await Task.Run(() => DoWork(progress)); // DoWork calls progress.Report(...) on a thread pool thread
> ```
> Kod wykonujący pracę nie wie nic o oknie – jedynie raportuje wartości. Zawsze twórz `Progress<T>` w wątku UI, przed uruchomieniem pracy w tle.

#### Rekord RenderUpdate

W katalogu `Tracing` utwórz plik `RenderUpdate.cs` z rekordem opisującym pojedynczą aktualizację:

```csharp
public record RenderUpdate(Image Image, int Samples, int TotalSamples);
```

`Image` to obraz uśredniony po dotychczas pobranych próbkach, `Samples` to liczba zakończonych przebiegów, a `TotalSamples` to całkowita liczba przebiegów (`SamplesPerPixel`).

#### Renderowanie progresywne w kamerze

W `Camera.cs`:

1. Wydziel z `Render` obliczanie losowego promienia przechodzącego przez piksel `(i, j)` do prywatnej metody `Ray GetRay(int i, int j)` i użyj jej w `Render`.
2. Dodaj prywatną metodę `Image Average(Vector3[,] sum, int samples)`, która tworzy nowy `Image`, w którym każdy piksel jest równy `sum[i, j] / samples`.
3. Dodaj publiczną metodę `Image RenderProgressive(IHittable world, IProgress<RenderUpdate>? progress = null)`:
   - Utwórz tablicę `Vector3[,] sum` o rozmiarze obrazu.
   - W pętli po przebiegach `sample = 1 ... SamplesPerPixel` dodaj po jednej próbce do każdego piksela: `sum[i, j] += RayColor(GetRay(i, j), MaxDepth, world)`.
   - Po każdym przebiegu zaraportuj postęp: `progress?.Report(new RenderUpdate(Average(sum, sample), sample, SamplesPerPixel))`.
   - Zwróć `Average(sum, SamplesPerPixel)`.

> [!WARNING]
> W każdej aktualizacji raportuj **nowy** obiekt `Image` – dlatego właśnie `Average` go tworzy. Funkcja zwrotna wykonuje się później w wątku UI, podczas gdy wątek roboczy oblicza już kolejny przebieg. Gdyby oba wątki korzystały z tej samej tablicy, wątek UI odczytywałby dane, które są w tym samym czasie modyfikowane.

#### Wyświetlanie postępu

W `RenderButton_Click`:

1. Przed rozpoczęciem renderowania ustaw `RenderProgress.Value` na `0`.
2. Utwórz `Progress<RenderUpdate>`, którego funkcja zwrotna wyświetla `update.Image` za pomocą `ShowImage`, ustawia `RenderProgress.Value` na procent zakończonych przebiegów i wyświetla w `ProgressText` tekst `Rendering: 7/100 samples per pixel`.
3. Wewnątrz `Task.Run` wywołaj `camera.RenderProgressive(world, progress)` zamiast `camera.Render(world)`.
4. Po zakończeniu renderowania ustaw `RenderProgress.Value` na `100` i wyświetl całkowity czas.

> [!NOTE]
> #### Etap 3
> ![Etap 3]({{< relurl "/labs/w08.concurrency/RayTracer.03/image.png" >}})
> {{< filetree dir="labs/w08.concurrency/RayTracer.03" >}}

### Etap 4: Anulowanie

Renderowanie obrazu z wieloma próbkami może trwać długo, więc użytkownik powinien mieć możliwość jego przerwania. Wątku nie da się bezpiecznie zatrzymać z zewnątrz – mógłby zostać przerwany w trakcie modyfikowania jakichś danych. Zamiast tego .NET stosuje **kooperacyjne anulowanie**: prosimy operację o zatrzymanie się, a operacja co jakiś czas sprawdza, czy została o to poproszona.

> [!IMPORTANT]
> #### `CancellationTokenSource` i `CancellationToken`
>
> `CancellationTokenSource` należy do kodu, który chce anulować operację; jego metoda `Cancel()` zgłasza żądanie anulowania. Jego właściwość `Token` zwraca `CancellationToken` – lekką wartość przekazywaną do operacji, która pozwala jedynie sprawdzić, czy zgłoszono żądanie anulowania:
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
> // ... somewhere else, e.g. in a button handler:
> cts.Cancel();
> ```
> Zgodnie z konwencją anulowana operacja rzuca `OperationCanceledException`, więc `await` na niej również rzuca ten wyjątek. Większość metod asynchronicznych w .NET przyjmuje `CancellationToken` jako ostatni parametr. `CancellationTokenSource` należy zwolnić (`Dispose`), gdy nie jest już potrzebny.

Dodaj do aplikacji anulowanie:

1. Dodaj do `RenderProgressive` parametr `CancellationToken cancellationToken = default`. Na początku każdego wiersza wywołaj `cancellationToken.ThrowIfCancellationRequested()`. Sprawdzanie raz na wiersz jest tanie, a renderowanie zatrzyma się najpóźniej jeden wiersz później.
2. W `MainWindow` dodaj pole `CancellationTokenSource? _cts`.
3. W `RenderButton_Click`:
   - Utwórz nowe źródło za pomocą `using var cts = new CancellationTokenSource();` i zapisz je w `_cts`.
   - Włącz `CancelButton` na początku renderowania i wyłącz go w `finally`, gdzie dodatkowo ustaw `_cts` z powrotem na `null`.
   - Przekaż `cts.Token` zarówno do `RenderProgressive`, jak i jako drugi argument `Task.Run`.
   - Przed ogólnym `catch` dodaj `catch (OperationCanceledException)`, który wyświetla w `ProgressText` tekst `Rendering canceled.`.
4. W `CancelButton_Click` wywołaj `_cts?.Cancel()`.
5. Nadpisz `OnClosing(WindowClosingEventArgs e)` tak, aby renderowanie było anulowane przy zamykaniu okna (na końcu wywołaj `base.OnClosing(e)`).

Uruchom aplikację, rozpocznij renderowanie i je anuluj. Ostatni progresywny obraz pozostaje w oknie.

> [!NOTE]
> #### Etap 4
> {{< filetree dir="labs/w08.concurrency/RayTracer.04" >}}

### Etap 5: Renderowanie równoległe i współdzielony stan

Okno jest responsywne, ale renderowanie wciąż wykorzystuje jeden rdzeń. Wiersze obrazu są niezależne, więc w każdym przebiegu możemy obliczać je równolegle – tak jak w Zadaniu 1.

#### Równoległe przebiegi

W `RenderProgressive` zastąp pętlę po wierszach wywołaniem `Parallel.For(0, _imageHeight, options, j => { ... })`, gdzie `options` to obiekt `ParallelOptions` z tokenem anulowania:

```csharp
var options = new ParallelOptions { CancellationToken = cancellationToken };
```

Usuń z pętli wywołanie `ThrowIfCancellationRequested` – `Parallel.For` sam sprawdza token przed rozpoczęciem nowych iteracji i rzuca `OperationCanceledException`, gdy zostanie anulowany.

> [!WARNING]
> Zawsze przekazuj token do `Parallel.For` przez `ParallelOptions`. Wyjątki rzucone wewnątrz ciała pętli równoległej są zbierane i rzucane ponownie razem jako `AggregateException`. Tylko wtedy, gdy pętla zna token, zamienia anulowanie w pojedynczy `OperationCanceledException` – w przeciwnym razie nasze `catch (OperationCanceledException)` by go nie przechwyciło.

Zanim uruchomisz kod, sprawdź, czy można go bezpiecznie wykonywać równolegle:

- Każda iteracja zapisuje tylko do własnego wiersza `sum`, więc żadne dwa wątki nie zapisują do tego samego elementu.
- Scena, materiały i kamera są podczas renderowania tylko odczytywane.
- Liczby losowe pochodzą z `Random.Shared` (zobacz `Vector3.RandomInUnitSphere` i `GetRay`), którego można bezpiecznie używać z wielu wątków. Zwykły obiekt `new Random()` **nie jest** bezpieczny wątkowo – używanie jednej instancji z wielu wątków może zepsuć jej stan wewnętrzny.

Uruchom aplikację i porównaj czas renderowania z poprzednim etapem.

#### Zliczanie próbek

Dodajmy statystykę: całkowitą liczbę próbek pobranych przez kamerę. W `Camera` dodaj pole `private long _samplesTaken;` i właściwość `public long SamplesTaken => _samplesTaken;`. W wewnętrznej pętli `RenderProgressive` zwiększaj licznik po każdej próbce:

```csharp
sum[i, j] += RayColor(GetRay(i, j), MaxDepth, world);
_samplesTaken++;
```

Po zakończeniu renderowania wyświetl w `ProgressText` liczbę próbek obok oczekiwanej liczby `image.Width * image.Height * camera.SamplesPerPixel`. Uruchom aplikację:

```text
Done in 1.4 s. Samples taken: 14,476,918 (expected 23,040,000).
```

Ponad jedna trzecia próbek „zginęła” – mimo że każda z nich została obliczona.

> [!IMPORTANT]
> #### Wyścigi (race conditions)
>
> `_samplesTaken++` wygląda jak pojedyncza operacja, ale składa się z trzech kroków: **odczytaj** wartość z pamięci, **dodaj** jeden, **zapisz** wynik z powrotem. Gdy dwa wątki wykonują ją w tym samym czasie, oba mogą odczytać tę samą wartość (powiedzmy `100`), oba obliczą `101` i oba zapiszą `101` – jedno zwiększenie zostaje utracone. Sytuację, w której wynik zależy od względnego tempa wykonywania wątków, nazywamy **wyścigiem** (ang. *race condition*). Wyścigi są trudne do wykrycia: kod przez większość czasu działa poprawnie, a błąd pojawia się losowo, częściej na komputerach z większą liczbą rdzeni.

Są dwa sposoby, aby to naprawić:

> [!IMPORTANT]
> #### `lock` i `Interlocked`
>
> Instrukcja `lock` czyni z bloku kodu **sekcję krytyczną** – w danej chwili może go wykonywać tylko jeden wątek, a pozostałe czekają. Od .NET 9 zalecanym obiektem do blokowania jest dedykowany obiekt `System.Threading.Lock`:
> ```csharp
> private readonly Lock _lock = new();
>
> lock (_lock)
> {
>     _samplesTaken++;
> }
> ```
> Dla prostych operacji na pojedynczej zmiennej klasa `Interlocked` udostępnia operacje **atomowe** realizowane bezpośrednio przez procesor: `Interlocked.Increment(ref x)`, `Interlocked.Add(ref x, n)`, `Interlocked.Exchange`, `Interlocked.CompareExchange`. Są one znacznie tańsze niż blokada. Na platformach 32-bitowych nawet odczyt wartości typu `long` nie jest atomowy – `Interlocked.Read(ref x)` gwarantuje atomowy odczyt na każdej platformie.

1. *(Opcjonalnie, jeśli masz czas)* Napraw licznik za pomocą `lock` i uruchom aplikację. Liczba próbek jest teraz poprawna, ale sprawdź czas:
   ```text
   Done in 7.0 s. Samples taken: 23,040,000 (expected 23,040,000).
   ```
   Renderowanie równoległe jest teraz **wolniejsze niż jednowątkowe** z Etapu 4. Wszystkie wątki rywalizują o tę samą blokadę 23 miliony razy i przez większość czasu czekają na siebie nawzajem, zamiast liczyć.
2. Synchronizacja jest kosztowna, więc wykonuj ją jak najrzadziej. Usuń blokadę i inkrementację z wewnętrznej pętli. Zamiast tego, po obliczeniu całego wiersza, dodaj od razu liczbę jego próbek: `Interlocked.Add(ref _samplesTaken, _imageWidth)`. We właściwości odczytuj wartość za pomocą `Interlocked.Read(ref _samplesTaken)`.

```text
Done in 1.2 s. Samples taken: 23,040,000 (expected 23,040,000).
```

> [!NOTE]
> #### Etap 5
> ![Etap 5]({{< relurl "/labs/w08.concurrency/RayTracer.05/image.png" >}})
> {{< filetree dir="labs/w08.concurrency/RayTracer.05" >}}

### Kierunki dalszego rozwoju

- **Akumulatory lokalne dla wątków:** `Parallel.For` ma przeciążenie z delegatami `localInit` i `localFinally`, które daje każdemu wątkowi roboczemu własny stan lokalny (np. własny licznik) i łączy wyniki tylko raz na wątek, na końcu.
- **Mądrzejsze raportowanie postępu:** raportowanie pełnego obrazu po każdym przebiegu kosztuje czas. Raportuj co najwyżej kilka aktualizacji na sekundę (np. mierząc czas za pomocą `Stopwatch`) albo raportuj tylko te wiersze, które się zmieniły.
- **Kafelki zamiast wierszy:** podziel obraz na kwadratowe kafelki i renderuj je równolegle. Na warsztacie 9 będziemy wysyłać takie kafelki przez sieć do innych komputerów.
- **Więcej materiałów:** dodaj materiał dielektryczny (szkło), korzystając z prawa Snelliusa i przybliżenia Schlicka z książki [Ray Tracing in One Weekend](https://raytracing.github.io/books/RayTracingInOneWeekend.html).
- **Współbieżne asynchroniczne wejście/wyjście:** `Task.WhenAll`, `Task.WhenEach` i `Parallel.ForEachAsync` wykonują wiele operacji wejścia/wyjścia (np. żądań HTTP lub odczytów plików) współbieżnie, z ograniczeniem liczby operacji wykonywanych jednocześnie.

## Przykładowe zadania

Wykonaj przykładowe zadanie z poprzedniego roku. Jeżeli jesteś w stanie je wykonać w przeciągu 90 minut, oznacza to, że jesteś dobrze przygotowany do zajęć.

- [Zadanie 1: Gra w życie Conwaya (równoległość, asynchroniczny interfejs użytkownika i anulowanie)]({{< ref "/labs/08.concurrency/example1" >}})
