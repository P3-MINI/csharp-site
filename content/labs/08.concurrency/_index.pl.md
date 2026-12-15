---
title: "Współbieżność"
weight: 80
---

## Współbieżność

Do tej pory wszystkie pisane przez nas programy charakteryzowały się jednowątkowością. Kolejne instrukcje programu były wykonywane sekwencyjnie, jedna po drugiej. Taki sposób wykonywania kodu jest wystarczający w większości prostych przypadków, jednak w bardziej złożonych programach może prowadzić do nieefektywnego wykorzystania dostępnych zasobów.

**Programowanie współbieżne** jest podejściem, które pozwala programowi obsługiwać wiele zadań w tym samym czasie, przeplatając ich wykonywanie. Zadania te nie muszą być wykonywane dokładnie w tej samej chwili, faktyczne jednoczesne wykonywanie zależy między innymi od liczby dostępnych rdzeni procesora. Współbieżność pozwala więc organizować pracę programu tak, aby wiele niezależnych zadań mogło robić postęp niezależnie od siebie.

Współbieżność może być realizowana między innymi za pomocą **wielu wątków**. Jeżeli dostępnych jest kilka rdzeni procesora, poszczególne zadania mogą być dodatkowo wykonywane **równolegle**, czyli faktycznie w tym samym czasie.

## Przydatne funkcje, klasy i słowa kluczowe

### Programowanie Asynchroniczne (`async` i `await`)

Para słów kluczowych wykorzystywanych do tworzenia metod asynchronicznych, które pozwalają wykonywać czasochłonne operacje bez blokowania wątku podczas oczekiwania na ich zakończenie.
Asynchroniczność nie oznacza, że program może wykonywać tylko jedno zadanie naraz. Możemy na przykład rozpocząć kilka operacji asynchronicznych, a następnie oczekiwać na ich zakończenie za pomocą `Task.WhenAll`. Dzięki temu operacje mogą być realizowane współbieżnie.

Wyobraźmy sobie program, który musi pobrać dane z serwera HTTP. Taka operacja może zająć znaczącą ilość czasu, ponieważ konieczne jest nawiązanie połączenia z serwerem oraz oczekiwanie na przesłanie danych. Część tego czasu wynika z opóźnień sieciowych, na które komputer użytkownika nie ma bezpośredniego wpływu.

W takim przypadku możemy wykorzystać słowo kluczowe `await`.

```csharp
await DownloadDataFromTheInternet();
```

`await` powoduje oczekiwanie na zakończenie wskazanego zadania. Jeżeli zadanie nie jest jeszcze zakończone, metoda asynchroniczna zostaje w tym miejscu zawieszona, a wątek może kontynuować pracę, zostać wykorzystany do wykonania innych zadań. Gdy oczekiwane zadanie zostanie zakończone, wykonanie metody zostanie wznowione od miejsca, w którym użyto `await`.

Jeżeli oczekiwane zadanie zwraca wynik, `await` pozwala również pobrać ten wynik.

```csharp
string data = await DownloadDataFromTheInternet();
```

Słowo kluczowe `async` umieszcza się przed deklaracją metody, która wykorzystuje `await`. Metoda oznaczona `async` zwraca zazwyczaj `Task` lub `Task<T>`. `Task` oznacza operację asynchroniczną, która nie zwraca wartości, natomiast `Task<T>` oznacza operację, której wynikiem będzie wartość typu `T`.

```csharp
async Task Download()
{
    string data = await DownloadDataFromTheInternet();
    Console.WriteLine($"Downloaded {data.Length} characters.");
}
```

Metoda nie zwraca bezpośrednio wyniku, ale `Task` reprezentujący wykonywaną operację.

Jeżeli metoda zwraca wynik, definiujemy ją tak:

```csharp
async Task<string> DownloadData()
{
    return await DownloadDataFromTheInternet();
}
```

Sama metoda zwraca obiekt typu `Task<string>`. Dopiero użycie `await` pozwala otrzymać właściwy wynik typu `string`.

```csharp
string data = await DownloadData();
```

`async` samo w sobie nie powoduje uruchomienia nowego wątku. Określa, że metoda może wykonywać operacje asynchroniczne i może zostać zawieszona w miejscach oznaczonych słowem `await`.

### Task Parallel Library (TPL)

Jest to biblioteka zapewniająca mechanizmy tworzenia programów współbieżnych i równoległych. Jednym z najważniejszych jej elementów jest klasa `Task`, która reprezentuje *operację wykonywaną asynchronicznie*. Obiekt `Task` pozwala nam śledzić stan operacji, oczekiwać na jej zakończenie oraz w przypadku `Task<T>` uzyskać zwrócony przez nią wynik.

Istnieje wiele sposobów tworzenia i uruchamiania zadań. Jednym z nich jest metoda `Task.Run()`. Służy ona przede wszystkim do zlecania wykonania synchronicznej, ale kosztownej obliczeniowo operacji.

```csharp
Task<int> task = Task.Run(CalculateResults);
```

Wywołanie `Task.Run()` zwraca obiekt `Task<int>` reprezentujący rozpoczętą operację. Wykonanie operacji odbywa się na wątku z puli wątków, dzięki czemu wątek wywołujący może w tym czasie wykonywać inne zadania.

Na zakończenie operacji możemy zaczekać za pomocą `await`.

```csharp
int result = await task;
```

Jeżeli zadanie nie zostało jeszcze wykonane, to `await` wstrzyma wykonanie metody bez blokowania wątku. Po zakończeniu zadania wykonywanie metody zostanie wznowione.

`Task.Run()` nie jest jednak jedynym sposobem tworzenia obiektów `Task`. W szczególności operacje wejścia/wyjścia, takie jak komunikacja sieciowa lub odczyt plików, mogą same udostępniać asynchroniczne metody zwracające `Task` lub `Task<T>`, bez konieczności przenoszenia ich wykonania do osobnego wątku.

Przykład użycia:

```csharp
static int CalculateResults()
{
    int result = 42; // czasochłonne obliczenia
    return result;
}
```

Jeżeli `CalculateResults()` jest kosztownym obliczeniem:

```csharp
static async Task Main(string[] args)
{
    Task<int> task = Task.Run(CalculateResults);

    // Wykonujemy inne operacje

    // W pewnym momencie możemy pobrać rezultat kalkulacji
    int result = await task;
}
```

`Task.Run` uruchamia obliczenie na wątku z puli wątków, a `await task` pozwala później zaczekać na jego zakończenie i pobrać wynik.

Częstą praktyką przy uruchamianiu zadań (`Task`) jest używanie **funkcji lambda** jako argumentu `Task.Run()`, co pozwala na przekazanie lokalnych zmiennych jako argumentów.

```csharp
Task task = Task.Run(() => CalculateResults(localVariable1, localVariable2));
```

### Klasa `Parallel`

Klasa zawierająca zbiór funkcji pozwalających na zrównoleglanie operacji. Używa się ich głównie w celu poprawienia wydajności — pozwalają na pełniejsze wykorzystanie potencjału procesora poprzez jednoczesne wykonywanie wielu mniejszych części zadania.

**Parallel.For** – służy do zrównoleglania tradycyjnych pętli `for` opartych na indeksach.

```csharp
int[] dane = { 1, 2, 3, 4, 5, 6, 7, 8, 9, 10 };
int[] wyniki = new int[dane.Length];

Parallel.For(0, dane.Length, i =>
{
    wyniki[i] = dane[i] * dane[i];

    Console.WriteLine($"Indeks {i} przetworzony przez wątek {Environment.CurrentManagedThreadId}");
});
```

**Parallel.ForEach** – przetwarza elementy kolekcji (`IEnumerable`, np. listy) w wielu wątkach jednocześnie.

```csharp
var numbers = Enumerable.Range(1, 10000);

Parallel.ForEach(numbers, number =>
{
    ProcessNumber(number);
});
```

### Synchronizacja Wątków (`lock`)

Korzystanie przez różne wątki ze wspólnych zasobów może doprowadzić do poważnych błędów w funkcjonowaniu programu, co rodzi potrzebę stosowania synchronizacji.

Zilustrujmy to na przykładzie programu symulującego magazyn wydający towar kurierom. Wątek kuriera wracającego do magazynu najpierw sprawdza, czy jest tam towar gotowy do odebrania, następnie zwiększa swój własny licznik niesionego towaru i zmniejsza licznik magazynowy. Jeżeli nie zastosowaliśmy żadnych narzędzi do synchronizacji, to może dojść do sytuacji, gdy jeden kurier sprawdzi stan magazynu, znajdując tam jedną paczkę. Następnie, zanim zmniejszy on licznik towaru w magazynie, pojawić się może drugi kurier, który również sprawdzi stan towaru. W takim przypadku obaj z nich mogą wykonać instrukcję odebrania paczek i doprowadzić w ten sposób stan towaru w magazynie do wartości -1.

W języku C# wzajemne wykluczanie (mutual exclusion) jest realizowane za pomocą instrukcji `lock`. Standardowym podejściem jest blokowanie dedykowanego, prywatnego obiektu referencyjnego:

```csharp
private readonly object _lockObj = new();
public void Increment()
{
    lock (_lockObj)
    {
        // sekcja krytyczna: w danym momencie wykonuje ją tylko jeden wątek
        _counter++;
    }
}
```

> [!NOTE]
> W .NET 9 / C# 13 i nowszych można alternatywnie zadeklarować `private readonly System.Threading.Lock _lockObj = new();`, aby korzystać z szybszego, dedykowanego typu blokady.

Jeżeli jeden wątek wejdzie do tak oznaczonego bloku, to każdy inny wątek próbujący uzyskać tę blokadę zostanie zablokowany do momentu jej zwolnienia.

Więcej szczegółów znajdziesz w materiałach z wykładu: [Wątki]({{< ref "/lectures/09.concurrency/threads" >}}), [Zadania]({{< ref "/lectures/09.concurrency/tasks" >}}), [Kontekst synchronizacji]({{< ref "/lectures/09.concurrency/synchronization-context" >}}), [Programowanie asynchroniczne]({{< ref "/lectures/09.concurrency/asynchronous-programming" >}}), [Parallel]({{< ref "/lectures/09.concurrency/parallel" >}}) oraz [Blokowanie wyłączne]({{< ref "/lectures/12.synchronization/exclusive-locking" >}}).

## Kod początkowy

> [!NOTE]
> **Student**
> {{< filetree dir="labs/w08.concurrency/student" >}}

## Zadanie 1: Generowanie Fraktali (Zbiór Mandelbrota)

> [!NOTE]
> **Czym jest programowanie równoległe?**
>
> Programowanie równoległe to paradygmat programowania, wykorzystujący architekturę nowoczesnych, wielordzeniowych procesorów (CPU) w celu wykonywania wielu obliczeń równocześnie.
>
> Zamiast przetwarzać dane sekwencyjnie w jednym wątku, rozdzielamy pracę na wiele wątków, które wykonują swoją pracę w tym samym momencie.

### Opis zadania

Celem zadania jest implementacja oraz porównanie czasu wykonania różnych metod zrównoleglających obliczenia wykonywane podczas generowania [Zbioru Mandelbrota](https://en.wikipedia.org/wiki/Mandelbrot_set).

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

## Zadanie 2: Responsywne GUI w Raytracerze (Avalonia)

> [!NOTE]
> **Responsywność interfejsu użytkownika podczas wykonywania operacji asynchronicznych**
>
> Frameworki desktopowe, takie jak Avalonia, działają w oparciu o pojedynczy **wątek interfejsu użytkownika (UI thread)**, który obsługuje wejście użytkownika, układ elementów oraz renderowanie. Jeśli wykonujesz zadania wymagające dużej mocy obliczeniowej (takie jak raytracing) synchronicznie w wątku UI, cały interfejs zostaje zawieszony.
>
> Aby zachować responsywność GUI:
> 1. Przenieś kosztowne obliczenia do zadania wykonywanego w tle przez pulę wątków, używając `Task.Run()`.
> 2. Asynchronicznie oczekuj na zakończenie obliczeń w wątku UI za pomocą `await`, pozwalając mu w tym czasie nadal obsługiwać zdarzenia wejścia i odświeżania interfejsu.
> 3. Użyj `IProgress<T>` (tworząc `new Progress<T>(...)` w wątku UI, aby przechwycić jego `SynchronizationContext`), aby bezpiecznie przekazywać informacje o postępie pośrednim z wątku działającego w tle z powrotem do wątku UI.

### Opis zadania

Zadanie polega na przekształceniu synchronicznego programu do ray tracingu w aplikację asynchroniczną, która nie blokuje interfejsu graficznego podczas renderowania.

Należy przenieść renderowanie do zadania działającego w tle, wykorzystując `Task.Run()`, a następnie zastosować `async` i `await` do asynchronicznego oczekiwania na zakończenie obliczeń. W trakcie renderowania należy progresywnie akumulować próbki i raportować pośrednie klatki za pomocą `IProgress<RenderFrame>`.

1. Uruchom aplikację w wersji synchronicznej i zaobserwuj, jak interfejs graficzny zachowuje się podczas renderowania. Zwróć uwagę na brak responsywności okna i brak możliwości bieżącej aktualizacji elementów interfejsu.

2. Zaktualizuj klasę `RayTracer` tak, aby renderowała obraz progresywnie, próbka po próbce (np. `RenderProgressive`), i raportowała każdy pośredni etap przez `IProgress<RenderFrame>` z użyciem dostarczonej klasy `RenderFrame` (tworząc dla każdej raportowanej klatki osobną kopię bufora pikseli, aby wątek UI nie odczytywał tablicy modyfikowanej równocześnie przez wątek roboczy).

3. Zmodyfikuj obsługę kliknięcia przycisku renderowania (`RenderButton_Click`) na `async void`, zablokuj przycisk `RenderButton` na czas renderowania i uruchom obliczenia w tle za pomocą `await Task.Run(...)`. Zabezpiecz kod blokiem `try`/`catch`/`finally`, aby ewentualne błędy były wyświetlane w `ProgressText` (nieobsłużony wyjątek w metodzie `async void` powoduje zakończenie działania aplikacji), a przycisk `RenderButton` był zawsze ponownie odblokowywany.

4. Utwórz obiekt `Progress<RenderFrame>` w wątku UI i w jego wywołaniu zwrotnym aktualizuj `RenderImage`, `RenderProgress` oraz `ProgressText` po zakończeniu każdej kolejnej próbki.

### Przykładowe rozwiązanie

> [!TIP]
> **Rozwiązanie**
> {{< filetree dir="labs/w08.concurrency/solution/RayTracer" >}}