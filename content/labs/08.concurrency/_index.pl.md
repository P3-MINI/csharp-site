---
title: "Współbieżność"
weight: 80
---

## Tutorial 8: Współbieżność

Zakres tego laboratorium obejmuje programowanie współbieżne i równoległe w .NET: wątki systemowe (`Thread`) i pulę wątków (`ThreadPool`), bibliotekę Task Parallel Library (`Task`, `Task<T>`, `Task.Run`, `Task.WaitAll`, `Task.WhenAll`), programowanie asynchroniczne (`async`/`await`, procedury obsługi zdarzeń `async void`, `CancellationToken`), powinowactwo wątku UI i raportowanie postępu (`SynchronizationContext`, `IProgress<T>`), równoległość danych (`Parallel.For`, `Parallel.ForEach`) oraz wzajemne wykluczanie (`lock`).

Większość programów, które do tej pory pisaliśmy, wykonywała się sekwencyjnie w jednym głównym wątku — kolejne instrukcje były realizowane jedna po drugiej. Taki model wykonania jest wystarczający w wielu prostych przypadkach, jednak w bardziej złożonych aplikacjach może prowadzić do nieefektywnego wykorzystania zasobów sprzętowych lub braku responsywności interfejsu użytkownika.

**Programowanie współbieżne** to sposób organizowania programu tak, aby wiele niezależnych zadań miało nakładające się okresy wykonywania i mogło robić postęp niezależnie od siebie. Współbieżność nie wymaga jednoczesnego wykonywania instrukcji w tej samej chwili — na pojedynczym rdzeniu postęp osiąga się poprzez przeplatanie (interleaving) ich wykonywania.

Współbieżność może być realizowana między innymi za pomocą **wielu wątków** lub operacji asynchronicznych. Jeżeli dostępnych jest wiele rdzeni procesora, niezależne zadania mogą być dodatkowo wykonywane **równolegle**, czyli faktycznie jednocześnie na odrębnych jednostkach wykonawczych procesora.

## Kluczowe pojęcia i konstrukcje języka

### Wątki (`Thread` i `ThreadPool`)

Klasa `System.Threading.Thread` stanowi zarządzaną nakładkę na wątek systemu operacyjnego. Wątek można utworzyć ręcznie, przekazując delegat do konstruktora, uruchomić go metodą `Start()`, a następnie zablokować wątek wywołujący do czasu jego zakończenia metodą `Join()`:

```csharp
var worker = new Thread(() =>
{
    Console.WriteLine($"Running on thread {Environment.CurrentManagedThreadId}");
});
worker.Start();
worker.Join(); // oczekiwanie na zakończenie wątku roboczego
```

W zadaniach obciążających procesor właściwość `Environment.ProcessorCount` zwraca liczbę logicznych rdzeni dostępnych dla procesu — stanowi to typowy punkt wyjścia przy doborze stopnia zrównoleglenia.

Ręczne tworzenie i niszczenie wątków systemowych jest stosunkowo kosztowne. We współczesnym .NET większość pracy współbieżnej wykonuje się w **puli wątków CLR (`ThreadPool`)** — zarządzanej puli wielokrotnie używanych wątków roboczych działających w tle, która automatycznie skaluje się do obciążenia.

### Task Parallel Library (TPL)

Biblioteka Task Parallel Library (TPL) dostarcza wysokopoziomowe abstrakcje zbudowane na puli wątków. Jej podstawowym typem jest `Task`, reprezentujący *operację wykonywaną asynchronicznie*. Obiekt `Task` pozwala śledzić stan operacji, oczekiwać na jej zakończenie, obsługiwać wyjątki oraz — w przypadku generycznego `Task<T>` — pobrać wynik typu `T`.

Jednym z podstawowych sposobów przeniesienia synchronicznych, kosztownych obliczeniowo zadań (CPU-bound) do puli wątków jest metoda `Task.Run()`:

```csharp
static int CalculateResults()
{
    int result = 42; // czasochłonne obliczenia
    return result;
}

Task<int> task = Task.Run(CalculateResults);
```

Wywołanie `Task.Run()` zleca wykonanie operacji na wątku z puli wątków i natychmiast zwraca obiekt `Task<int>` reprezentujący rozpoczęte zadanie, pozwalając wątkowi wywołującemu wykonywać w tym czasie inną pracę.

`Task.Run()` nie jest jednak jedynym sposobem tworzenia obiektów `Task`. Operacje wejścia/wyjścia (np. żądania HTTP lub odczyt plików) udostępniają zazwyczaj własne metody asynchroniczne zwracające `Task` lub `Task<T>`, bez zajmowania wątku z puli na czas oczekiwania na system operacyjny lub sieć.

Przy koordynowaniu wielu zadań:
- `Task.WaitAll(tasks)` **blokuje** wątek wywołujący do czasu zakończenia wszystkich przekazanych zadań (przydatne w synchronicznych metodach `void` zrównoleglających obliczenia CPU).
- `Task.WhenAll(tasks)` zwraca nowe zadanie `Task` (lub `Task<T[]>`), które kończy się po zakończeniu wszystkich przekazanych zadań — można na nie oczekiwać **asynchronicznie** za pomocą `await`.

Częstą praktyką przy uruchamianiu zadań wymagających danych wejściowych jest przekazywanie **wyrażenia lambda** do `Task.Run()`. Wyrażenie lambda **przechwytuje** zmienne z otaczającego zakresu (domknięcie), dzięki czemu można przekazać je jako argumenty wywoływanej metody:

```csharp
Task<int> task = Task.Run(() => Compute(localVariable1, localVariable2));
```

> [!WARNING]
> Ponieważ wyrażenia lambda przechwytują zmienne przez referencję (a nie przez kopię ich wartości), unikaj współbieżnego modyfikowania przechwyconych zmiennych z wielu wątków i nigdy nie przechwytuj bezpośrednio zmiennej sterującej pętli `for` bez uprzedniego skopiowania jej do zmiennej lokalnej wewnątrz pętli.

### Programowanie asynchroniczne (`async` i `await`)

Słowa kluczowe `async` i `await` pozwalają pisać nieblokujące metody asynchroniczne w czytelny, sekwencyjny sposób.

Wyobraźmy sobie program pobierający dane z serwera HTTP. Większość czasu upływa na oczekiwaniu na odpowiedź sieciową, a nie na obliczeniach procesora. Zamiast blokować wątek na czas tego oczekiwania, możemy użyć `await` na obiekcie `Task` zwróconym przez metodę asynchroniczną (zgodnie z konwencją .NET metody asynchroniczne mają przyrostek `Async`):

```csharp
await DownloadDataFromTheInternetAsync();
```

Jeżeli oczekiwane zadanie nie jest jeszcze zakończone, `await` zawiesza bieżącą metodę `async` i zwalnia wątek do wykonywania innych zadań. Po zakończeniu zadania wykonanie zostaje wznowione bezpośrednio po `await`. W przypadku `Task<T>` operator `await` pobiera również wynik:

```csharp
string data = await DownloadDataFromTheInternetAsync();
```

Wiele niezależnych operacji asynchronicznych można uruchomić jednocześnie i oczekiwać na nie współbieżnie za pomocą `Task.WhenAll`, dzięki czemu czasy oczekiwania nakładają się na siebie.

Każda metoda używająca `await` musi być oznaczona modyfikatorem `async`. Metoda `async` zwraca zazwyczaj `Task` (brak wartości zwracanej) lub `Task<T>` (wynik typu `T`):

```csharp
async Task DownloadAsync()
{
    string data = await DownloadDataFromTheInternetAsync();
    Console.WriteLine($"Downloaded {data.Length} characters.");
}
```

Jeżeli metoda oblicza i zwraca wynik po zakończeniu oczekiwanej operacji asynchronicznej:

```csharp
async Task<string> DownloadTrimmedDataAsync()
{
    string data = await DownloadDataFromTheInternetAsync();
    return data.Trim();
}
```

Użycie `await` jest standardowym, nieblokującym sposobem pobrania wynikowego napisu typu `string` po zakończeniu zadania (blokujące alternatywy, takie jak `.Result`, blokują wątek wywołujący i mogą prowadzić do zakleszczeń w środowiskach takich jak aplikacje GUI):

```csharp
static async Task Main(string[] args)
{
    string data = await DownloadTrimmedDataAsync();
    Console.WriteLine(data);
}
```

Słowo kluczowe `async` samo w sobie nie uruchamia nowego wątku — instruuje kompilator, aby wygenerował maszynę stanów umożliwiającą zawieszanie metody w punktach `await` i późniejsze jej wznawianie.

> [!IMPORTANT]
> **Procedury obsługi zdarzeń `async void`**
>
> Unikaj `async void` w zwykłych metodach — wywołujący nie może na nie oczekiwać za pomocą `await`, a nieobsłużone wyjątki trafiają bezpośrednio do kontekstu synchronizacji i kończą działanie procesu. Jedynym standardowym wyjątkiem są **procedury obsługi zdarzeń** (np. kliknięcie przycisku GUI `private async void RenderButton_Click(object? sender, RoutedEventArgs e)`), których sygnatura wymusza typ `void`. Zawsze otaczaj ciało metody `async void` blokiem `try`/`catch` (oraz `finally` do przywrócenia stanu UI).

#### Kooperatywne anulowanie (`CancellationToken`)

Długotrwałe operacje w tle oraz operacje I/O powinny obsługiwać kooperatywne anulowanie za pomocą pary `CancellationTokenSource` (źródło sygnalizujące anulowanie przez `Cancel()` lub limit czasu) i `CancellationToken` (lekka struktura przekazywana do operacji):

```csharp
using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(5));
CancellationToken token = cts.Token;

try
{
    await Task.Run(() =>
    {
        for (int i = 0; i < 1_000_000; i++)
        {
            token.ThrowIfCancellationRequested();
            DoUnitOfWork(i);
        }
    }, token);
}
catch (OperationCanceledException)
{
    Console.WriteLine("Operation canceled.");
}
```

Większość wbudowanych metod asynchronicznych w .NET przyjmuje parametr `CancellationToken` bezpośrednio i rzuca wyjątek `OperationCanceledException` po anulowaniu.

### Kontekst synchronizacji i raportowanie postępu (`SynchronizationContext`, `IProgress<T>`)

Desktopowe frameworki GUI, takie jak Avalonia, wymuszają **powinowactwo wątku UI (UI thread affinity)**: kontrolki i elementy interfejsu mogą być odczytywane i modyfikowane wyłącznie z pojedynczego wątku UI, który je utworzył. W tym celu framework instaluje w wątku UI obiekt `SynchronizationContext`. Domyślnie `await` przechwytuje `SynchronizationContext.Current` przed zawieszeniem metody i po zakończeniu zadania wznawia jej wykonanie z powrotem w wątku UI.

Do bezpiecznego przekazywania pośrednich aktualizacji postępu z wątku roboczego do wątku UI służy interfejs `IProgress<T>` oraz jego standardowa implementacja `Progress<T>`:

```csharp
// Utworzone w wątku UI: przechwytuje SynchronizationContext wątku UI
IProgress<int> progress = new Progress<int>(percent =>
{
    RenderProgress.Value = percent; // wykonuje się bezpiecznie w wątku UI
});

await Task.Run(() => DoWork(progress));
```

Ponieważ `Progress<T>` przechwytuje bieżący `SynchronizationContext` **w momencie konstrukcji**, obiekt `new Progress<T>(...)` należy zawsze tworzyć w wątku UI przed uruchomieniem zadania w tle. Wewnątrz wątku roboczego wywołuj wyłącznie `progress?.Report(value)`, nie odwołując się bezpośrednio do kontrolek UI.

### Klasa `Parallel`

Klasa zawierająca zbiór metod pozwalających na zrównoleglanie operacji obciążających CPU. Używa się ich głównie w celu poprawienia wydajności — pozwalają na pełniejsze wykorzystanie potencjału procesora poprzez jednoczesne wykonywanie wielu mniejszych części zadania. Zarówno `Parallel.For`, jak i `Parallel.ForEach` **blokują wątek wywołujący** do momentu zakończenia wszystkich iteracji, a same iteracje wykonują się w **niedeterministycznej kolejności**.

**Parallel.For** – służy do zrównoleglania tradycyjnych pętli `for` opartych na indeksach.

```csharp
int[] data = [1, 2, 3, 4, 5, 6, 7, 8, 9, 10];
int[] results = new int[data.Length];

Parallel.For(0, data.Length, i =>
{
    results[i] = data[i] * data[i];

    // Console.WriteLine służy tu wyłącznie do obserwacji identyfikatorów wątków;
    // w rzeczywistych pętlach obliczeniowych należy unikać operacji I/O i blokad wewnątrz pętli.
    Console.WriteLine($"Index {i} processed by thread {Environment.CurrentManagedThreadId}");
});
```

**Parallel.ForEach** – przetwarza elementy generycznej kolekcji (`IEnumerable<T>`, np. listy) w wielu wątkach jednocześnie.

```csharp
var numbers = Enumerable.Range(1, 10000);

Parallel.ForEach(numbers, number =>
{
    ProcessNumber(number);
});
```

> [!WARNING]
> Nie przekazuj asynchronicznych lambd (`async`) do `Parallel.For` ani `Parallel.ForEach` — zostaną one potraktowane jako delegat `async void`, przez co pętla zakończy się bez oczekiwania na operacje asynchroniczne. Do pracy asynchronicznej używaj `Parallel.ForAsync` lub `Parallel.ForEachAsync`.

### Synchronizacja wątków (`lock`)

Gdy wiele wątków uzyskuje współbieżny dostęp do współdzielonego, modyfikowalnego stanu, może dochodzić do **wyścigów (race conditions)** prowadzących do uszkodzenia danych lub niedeterministycznego zachowania programu. (Natomiast gdy każdy wątek zapisuje wyłącznie do własnego, rozłącznego obszaru pamięci — np. odrębnych wierszy obrazu — blokowanie nie jest wymagane.)

Zilustrujmy to na przykładzie programu symulującego magazyn wydający towar kurierom. Wątek kuriera wracającego do magazynu najpierw sprawdza, czy w magazynie jest dostępna paczka (`_stock > 0`), a następnie zmniejsza licznik towaru (`_stock--`). Bez synchronizacji może dojść do klasycznego wyścigu typu **check-then-act**: jeden kurier sprawdza `_stock` i widzi wartość `1`, a zanim ją zmniejszy, drugi kurier również odczytuje `1`. Obaj kurierzy zmniejszają następnie licznik, doprowadzając stan magazynu do wartości `-1`. Warto zauważyć, że nawet pojedyncza instrukcja taka jak `_stock--` lub `_counter++` **nie jest operacją atomową** (składa się z osobnego odczytu, modyfikacji i zapisu), więc sama w sobie nie jest bezpieczna wątkowo.

W języku C# wzajemne wykluczanie (mutual exclusion) realizuje się za pomocą instrukcji `lock`, która gwarantuje, że w danym momencie tylko jeden wątek może wykonywać **sekcję krytyczną**. Od wersji .NET 9 / C# 13 zalecanym podejściem jest blokowanie dedykowanego, prywatnego obiektu typu `System.Threading.Lock`:

```csharp
private readonly Lock _lock = new();
private int _stock = 10;

public bool TryTakePackage()
{
    lock (_lock)
    {
        // Sekcja krytyczna: w danym momencie wykonuje ją tylko jeden wątek
        if (_stock <= 0)
            return false;

        _stock--;
        return true;
    }
}
```

> [!NOTE]
> W starszych wersjach .NET (przed .NET 9) instrukcja `lock` wykorzystywała dedykowany obiekt `private readonly object _lockObj = new();` oparty na klasie `System.Threading.Monitor`. Korzystając z `System.Threading.Lock`, należy przechowywać pole jako typ `Lock`, a nie `object` — rzutowanie na `object` powoduje powrót do mechanizmu `Monitor` (ostrzeżenie kompilatora `CS9216`).

Jeżeli jeden wątek wejdzie do chronionej sekcji krytycznej, każdy inny wątek próbujący uzyskać tę blokadę zostanie zablokowany do momentu jej zwolnienia.

Więcej szczegółów znajdziesz w materiałach z wykładu: [Wątki]({{< ref "/lectures/09.concurrency/threads" >}}), [Zadania]({{< ref "/lectures/09.concurrency/tasks" >}}), [Kontekst synchronizacji]({{< ref "/lectures/09.concurrency/synchronization-context" >}}), [Programowanie asynchroniczne]({{< ref "/lectures/09.concurrency/asynchronous-programming" >}}), [Asynchroniczne sekwencje]({{< ref "/lectures/09.concurrency/asynchronous-streams" >}}), [Parallel]({{< ref "/lectures/09.concurrency/parallel" >}}) oraz [Blokowanie wyłączne]({{< ref "/lectures/12.synchronization/exclusive-locking" >}}).

## Kod początkowy

Rozwiązanie początkowe (`student.sln`) zawiera dwa projekty: `FractalsGenerator` (aplikacja konsolowa) oraz `RayTracer` (uproszczona, samodzielna aplikacja desktopowa GUI w Avalonia, niezależna od konsolowego ray tracera z Warsztatu 3). W projekcie `RayTracer` kontrolki okna (`RenderButton`, `CancelButton`, `RenderProgress`, `ProgressText`, `RenderImage`) zdefiniowane są w pliku `Views/MainWindow.axaml`, a ich procedury obsługi zdarzeń w języku C# znajdują się w `Views/MainWindow.axaml.cs`.

> [!NOTE]
> **Student**
> {{< filetree dir="labs/w08.concurrency/student" >}}

## Zadanie 1: Generowanie fraktali (zbiór Mandelbrota)

### Opis zadania

Celem zadania jest implementacja oraz porównanie czasu wykonania różnych metod zrównoleglających obliczenia wykonywane podczas generowania [zbioru Mandelbrota](https://en.wikipedia.org/wiki/Mandelbrot_set).

Kod początkowy zawiera abstrakcyjną klasę `MandelbrotSetGenerator`, która zarządza całym procesem generowania fraktala i zapisywania go do pliku `.png`.

Klasa `SingleThreadGenerator` stanowi konkretną jednowątkową implementację generatora. Używa ona prostej, zagnieżdżonej pętli `for` do iteracji po wszystkich pikselach generowanego obrazka. Posłuży jako linia bazowa do pomiaru wydajności.

Należy zaimplementować następujące metody zrównoleglania obliczeń:

- `MultiThreadGenerator`: Metoda wielowątkowa, która ręcznie tworzy i zarządza obiektami `Thread` (przy użyciu `Start()` oraz `Join()`).
- `TasksGenerator`: Metoda, która używa klasy `Task` z biblioteki TPL (ang. _Task Parallel Library_) do zarządzania pracą równoległą w puli wątków (`ThreadPool`) i oczekuje na zakończenie wszystkich zadań za pomocą `Task.WaitAll`.
- `ParallelGenerator`: Metoda, która używa wysokopoziomowej klasy `Parallel` z biblioteki TPL.

`Program.cs` zawiera logikę mierzenia czasu i uruchamiania każdego generatora po kolei.

Poprawnie wygenerowany fraktal powinien wyglądać następująco:

<div style="text-align: center;">
  <img src="{{< relurl "/labs/w08.concurrency/mandelbrotset.png" >}}" width="400px" alt="mandelbrotset.png" />
</div>

> [!WARNING]
> **Uwagi implementacyjne**
>
> - **Liczba wątków:**
>   - W implementacjach `MultiThreadGenerator` i `TasksGenerator` należy stworzyć `N` jednostek pracy (wątków/zadań), gdzie `N` jest równe liczbie logicznych rdzeni procesora (`Environment.ProcessorCount`). Jest to dobry punkt wyjścia dla zadań obciążających CPU.
> - **Podział pracy:**
>   - W przypadku generowania fraktala najprostszą strategią jest podział obrazu na `N` równych, poziomych pasów (pamiętając, aby ostatni pas objął również pozostałe wiersze, jeśli `height` nie dzieli się przez `N`).
>   - Zakres wierszy (`startRow`, `endRow`) należy zapisać w zmiennych lokalnych zadeklarowanych wewnątrz pętli `for` przed przechwyceniem ich w wyrażeniu lambda, aby uniknąć błędu przechwytywania zmiennej sterującej pętli.
>   - Ponieważ każdy wątek zapisuje do rozłącznego zakresu wierszy w `image[x, y]`, instrukcja `lock` nie jest tu potrzebna. Warto przy tym zwrócić uwagę, że środkowe wiersze zbioru Mandelbrota są znacznie kosztowniejsze obliczeniowo niż skrajne, dlatego dynamiczny podział pracy w `Parallel.For` zazwyczaj lepiej równoważy obciążenie niż statyczne, równe pasy.

> [!NOTE]
> **Materiały pomocnicze:**
>
> - [Microsoft Learn: Threads and threading](https://learn.microsoft.com/en-us/dotnet/standard/threading/threads-and-threading)
> - [Microsoft Learn: Task Class](https://learn.microsoft.com/en-us/dotnet/api/system.threading.tasks.task?view=net-10.0)
> - [Microsoft Learn: Write a Simple Parallel.For Loop](https://learn.microsoft.com/en-us/dotnet/standard/parallel-programming/how-to-write-a-simple-parallel-for-loop)

### Przykładowe rozwiązanie

> [!TIP]
> **Rozwiązanie**
> {{< filetree dir="labs/w08.concurrency/solution/FractalsGenerator" >}}

## Zadanie 2: Responsywne GUI w aplikacji RayTracer (Avalonia)

> [!NOTE]
> **Responsywność interfejsu użytkownika podczas wykonywania operacji asynchronicznych**
>
> Frameworki desktopowe, takie jak Avalonia, działają w oparciu o pojedynczy **wątek interfejsu użytkownika (UI thread)**, który obsługuje wejście użytkownika, układ elementów oraz renderowanie. Jeśli wykonujesz zadania wymagające dużej mocy obliczeniowej (takie jak ray tracing) synchronicznie w wątku UI, cały interfejs zostaje zawieszony.
>
> Aby zachować responsywność GUI:
> 1. Przenieś kosztowne obliczenia do zadania wykonywanego w tle przez pulę wątków, używając `Task.Run()`.
> 2. Asynchronicznie oczekuj na zakończenie obliczeń w wątku UI za pomocą `await`, pozwalając mu w tym czasie nadal obsługiwać zdarzenia wejścia i odświeżania interfejsu.
> 3. Użyj `IProgress<T>` (tworząc `new Progress<T>(...)` w wątku UI, aby przechwycić jego `SynchronizationContext`), aby bezpiecznie przekazywać informacje o postępie pośrednim z wątku działającego w tle z powrotem do wątku UI.
> 4. Przekazuj `CancellationToken` (powiązany z `CancellationTokenSource`), aby długotrwałe renderowanie można było kooperatywnie anulować przyciskiem *Cancel* lub przy zamykaniu okna.

### Opis zadania

Zadanie polega na przekształceniu synchronicznego programu do ray tracingu w aplikację asynchroniczną, która nie blokuje interfejsu graficznego podczas renderowania.

Należy przenieść renderowanie do zadania działającego w tle, wykorzystując `Task.Run()`, a następnie zastosować `async` i `await` do asynchronicznego oczekiwania na zakończenie obliczeń. W trakcie renderowania należy progresywnie akumulować próbki, raportować pośrednie klatki za pomocą `IProgress<RenderFrame>` oraz obsłużyć kooperatywne anulowanie za pomocą `CancellationToken`.

1. Uruchom aplikację w wersji synchronicznej i zaobserwuj, jak interfejs graficzny zachowuje się podczas renderowania. Zwróć uwagę na brak responsywności okna i brak możliwości bieżącej aktualizacji elementów interfejsu.

2. Zaktualizuj klasę `RayTracer` tak, aby renderowała obraz progresywnie, próbka po próbce (np. `RenderProgressive`), przyjmując parametry `IProgress<RenderFrame>? progress = null` oraz `CancellationToken cancellationToken = default`. Sprawdzaj `cancellationToken.ThrowIfCancellationRequested()` wewnątrz pętli renderującej, konwertuj uśrednione piksele do osobnego bufora bajtów BGRA (`byte[width * height * 4]`) w wątku roboczym (aby wątek UI nie odczytywał tablicy modyfikowanej równocześnie ani nie tracił czasu na konwersję pikseli) i raportuj każdy pośredni etap przez `RenderFrame`.

3. Zmodyfikuj obsługę kliknięcia przycisku renderowania (`RenderButton_Click`) na `async void`, utwórz `CancellationTokenSource`, zablokuj przycisk `RenderButton` i odblokuj `CancelButton` na czas renderowania, a obliczenia uruchom w tle za pomocą `await Task.Run(..., token)`. Zabezpiecz kod blokiem `try`/`catch`/`finally`, aby wyjątek `OperationCanceledException` oraz nieoczekiwane błędy były czytelnie wyświetlane w `ProgressText` (nieobsłużony wyjątek w metodzie `async void` powoduje zakończenie działania aplikacji), obiekt `CancellationTokenSource` był zwalniany, a stan przycisków zawsze przywracany. Zaimplementuj `CancelButton_Click` (oraz nadpisz `OnClosed`), aby anulować trwające renderowanie.

4. Utwórz obiekt `Progress<RenderFrame>` w wątku UI i w jego wywołaniu zwrotnym kopiuj `frame.BgraPixels` do ponownie używanej instancji `WriteableBitmap` (wywołując `RenderImage.InvalidateVisual()` po aktualizacji bufora ramki) oraz aktualizuj `RenderProgress` i `ProgressText` po zakończeniu każdej kolejnej próbki.

### Przykładowe rozwiązanie

> [!TIP]
> **Rozwiązanie**
> {{< filetree dir="labs/w08.concurrency/solution/RayTracer" >}}

## Dalsze kroki i możliwe rozszerzenia

Po ukończeniu obu zadań warto rozważyć poniższe rozszerzenia pogłębiające znajomość współbieżności w .NET:

- **Połączenie równoległości z asynchronicznym GUI:** Zrównoleglij pętlę po wierszach w `RayTracer` za pomocą `Parallel.For` (przekazując `new ParallelOptions { CancellationToken = cancellationToken }`). Pamiętaj, że `new Random()` nie jest bezpieczne wątkowo — użyj `Random.Shared` (poznanego w Warsztacie 3), aby uniknąć wyścigów między wątkami roboczymi.
- **Synchronizacja współdzielonego stanu (`lock` / `Interlocked`):** Rozszerz zrównoleglony `RayTracer` o zliczanie statystyk między wątkami roboczymi (np. łącznej liczby śledzonych promieni lub zacienionych pikseli). Najpierw zaobserwuj wyścig (utracone aktualizacje) bez synchronizacji, a następnie napraw go przy użyciu `Interlocked.Add` albo `System.Threading.Lock` (lub lokalnych akumulatorów wątku).
- **Rzetelne pomiary wydajności i równoważenie obciążenia:** Mierz wydajność `FractalsGenerator` w konfiguracji `Release` (`dotnet run -c Release`), odizoluj czas `PopulateImage` od zapisu pliku PNG (`image.Save`) i porównaj statyczne poziome pasy z przeplatanymi wierszami (`y += N`) oraz `Parallel.For`.
- **Współbieżne asynchroniczne I/O:** Połącz `Task.WhenAll`, `Task.WhenEach`, `Parallel.ForEachAsync` oraz `IAsyncEnumerable<T>`, aby wykonywać wiele operacji sieciowych lub plikowych współbieżnie z ograniczonym stopniem równoległości i limitami czasu.

## Przykładowe zadania

Wykonaj przykładowe zadanie z poprzedniego roku. Jeżeli jesteś w stanie je wykonać w ciągu 90 minut, oznacza to, że jesteś dobrze przygotowany do zajęć.

- [Zadanie 1: Gra w życie (Równoległość, asynchroniczne GUI i anulowanie)]({{< ref "/labs/08.concurrency/example1" >}})
- [Zadanie 2: Symulacja wyprzedaży (Mechanizmy synchronizacji – zaawansowane)]({{< ref "/labs/08.concurrency/example2" >}})