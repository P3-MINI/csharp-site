---
title: "Parallel"
weight: 60
---

# Parallel

Klasa `Parallel` (z przestrzeni nazw `System.Threading.Tasks`) jest jednym z elementów biblioteki TPL (*Task Parallel Library*), która pozwala na pisanie kodu współbieżnego w prosty sposób, abstrahując od zarządzania wątkami.

Klasa `Parallel` zawiera trzy podstawowe metody:

* `Parallel.Invoke` - pozwala na współbieżne wykonanie wielu delegatów typu `Action`
* `Parallel.For` - równoległy odpowiednik pętli `for`
* `Parallel.ForEach` - równoległy odpowiednik pętli `foreach`

1. W przypadku każdej z tych metod praca jest efektywnie partycjonowana na kilka zadań i uruchamiana współbieżnie na puli wątków.
2. Te metody są blokujące aż do momentu wykonania całej pracy.
3. Jeżeli w czasie wykonania jednej z operacji wystąpił wyjątek, to `Parallel` zbierze wszystkie wyjątki i zgłosi je w postaci jednego `AggregateException`.

> [!NOTE]
> Przy korzystaniu z metod `Parallel` należy zawsze pamiętać o bezpieczeństwie wątkowym. Jeśli operacje równoległe modyfikują wspólny stan (np. współdzieloną zmienną, listę, słownik), konieczne jest zapewnienie odpowiedniej synchronizacji dostępu do tego stanu.

## Parallel.Invoke

Metoda `Parallel.Invoke` w najprostszej swojej sygnaturze przyjmuje tablicę delegatów do wykonania.

```csharp
public static void Invoke([NotNull] params Action[] actions);
```

```csharp
public class Program
{
    public static void Main()
    {
        Parallel.Invoke(
            () => Console.WriteLine($"Primes [0, 1M): {CountPrimes(0, 1_000_000)}"),
            () => Console.WriteLine($"Primes [1M, 2M): {CountPrimes(1_000_000, 1_000_000)}"),
            () => Console.WriteLine($"Primes [2M, 3M): {CountPrimes(2_000_000, 1_000_000)}"));
    }

    private static int CountPrimes(int from, int count)
        => Enumerable.Range(from, count).Count(IsPrime);

    private static bool IsPrime(int number)
    {
        if (number < 2) return false;
        int boundary = (int)Math.Sqrt(number);
        for (int i = 2; i <= boundary; i++)
            if (number % i == 0) return false;
        return true;
    }
}
```

## Parallel.For

Metoda `Parallel.For` w najprostszej swojej sygnaturze przyjmuje zakres wykonania i delegat, który będzie wykonany dla każdego indeksu.

```csharp
public static ParallelLoopResult For(
    int fromInclusive, 
    int toExclusive, 
    [NotNull] Action<int> body);
```

```csharp
public class Program
{
    public static void Main()
    {
        int from = 1_000_000, to = 1_000_100;
        Parallel.For(from, to, i =>
        {
            Console.WriteLine($"Is {i} prime: {IsPrime(i)}");
        });
    }
    
    private static bool IsPrime(int number)
    {
        if (number < 2)
            return false;

        for (int i = 2; i <= Math.Sqrt(number); i++)
        {
            if (number % i == 0)
                return false;
        }

        return true;
    }
}
```

> [!NOTE]
> Iteracje nie są wykonywane po kolei, dlatego linie są wypisywane w niedeterministycznej kolejności.

### Przerwanie pętli

Metody `For` i `ForEach` zawierają przeciążenie, które wystawia `ParallelLoopState` w delegacie. Za jego pomocą pętle można przerwać wcześnie.

* `ParallelLoopState.Break()` zapewnia, że zostaną wykonane wszystkie iteracje, które są aktualnie przetwarzane, oraz wszystkie iteracje o niższym indeksie niż ta, dla której wywołano `Break()`. Dalsze iteracje o wyższych indeksach nie będą rozpoczynane.
* `ParallelLoopState.Stop()` sygnalizuje, że pętla powinna zakończyć się jak najszybciej: żadne kolejne iteracje (niezależnie od indeksu) nie będą rozpoczynane. Iteracje, które już trwają, nie są przerywane, ale mogą sprawdzić właściwość `IsStopped` i zakończyć się wcześniej.

```csharp
public static ParallelLoopResult For(
    int fromInclusive, 
    int toExclusive, 
    [NotNull] Action<int, ParallelLoopState> body)
```

Informację o przerwaniu można odczytać ze zwracanego `ParallelLoopResult`.

```csharp
public class Program
{
    public static void Main()
    {
        int from = 1_000_000, to = 1_000_100;
        ParallelLoopResult result = Parallel.For(from, to, (i, loopState) =>
        {
            if (IsPrime(i))
            {
                loopState.Break();
            }
        });

        if (!result.IsCompleted)
        {
            Console.WriteLine($"There is a prime: {result.LowestBreakIteration}");
        }
        else
        {
            Console.WriteLine("There are no primes");
        }
    }
    
    private static bool IsPrime(int number)
    {
        if (number < 2)
            return false;

        for (int i = 2; i <= Math.Sqrt(number); i++)
        {
            if (number % i == 0)
                return false;
        }

        return true;
    }
}
```

## Parallel.ForEach

Metoda `Parallel.ForEach` w najprostszej swojej sygnaturze przyjmuje sekwencję i delegat, który będzie wykonany dla każdego elementu.

```csharp
public static ParallelLoopResult ForEach<TSource>(
    [NotNull] IEnumerable<TSource> source, 
    [NotNull] Action<TSource> body)
```

```csharp
public class Program
{
    public static void Main()
    {
        (int From, int Count)[] ranges =
        [
            (0, 1_000_000),
            (1_000_000, 1_000_000),
            (2_000_000, 1_000_000),
            (3_000_000, 1_000_000)
        ];

        Parallel.ForEach(ranges, range =>
        {
            int primes = CountPrimes(range.From, range.Count);
            Console.WriteLine($"Primes [{range.From}, {range.From + range.Count}): {primes}");
        });
    }

    private static int CountPrimes(int from, int count)
        => Enumerable.Range(from, count).Count(IsPrime);

    private static bool IsPrime(int number)
    {
        if (number < 2) return false;
        int boundary = (int)Math.Sqrt(number);
        for (int i = 2; i <= boundary; i++)
            if (number % i == 0) return false;
        return true;
    }
}
```

## Parallel.ForEachAsync i Parallel.ForAsync

`Parallel.For` i `Parallel.ForEach` blokują wątek wywołujący i są przeznaczone do pracy synchronicznej (obliczeniowej). Do operacji asynchronicznych (np. sieciowego lub dyskowego wejścia-wyjścia) należy unikać blokującego `.Result` wewnątrz `Parallel.ForEach` (oraz tworzenia nowego `HttpClient` dla każdego żądania) i zamiast tego użyć ich asynchronicznych odpowiedników: `Parallel.ForEachAsync` (.NET 6) oraz `Parallel.ForAsync` (.NET 8). Ich ciałem jest asynchroniczny delegat, który przyjmuje element (lub indeks) oraz `CancellationToken` i zwraca `ValueTask`. Metody te zwracają `Task`, który kończy się, gdy zakończą się wszystkie iteracje. Domyślnie współbieżnie wykonuje się co najwyżej `Environment.ProcessorCount` iteracji; można to zmienić za pomocą obiektu `ParallelOptions` (opisanego poniżej):

```csharp
List<(string Url, string Output)> urls =
[
    ("https://pages.mini.pw.edu.pl/~hermant/Tomek.jpg", "hermant.jpg"),
    ("https://pages.mini.pw.edu.pl/~aszklarp/images/me.jpg", "aszklarp.jpg"),
    ("https://pages.mini.pw.edu.pl/~rafalkoj/templates/mini/images/photo.jpg", "rafalkoj.jpg"),
    ("https://pages.mini.pw.edu.pl/~kaczmarskik/krzysztof.jpg", "kaczmarskik.jpg"),
    ("https://cadcam.mini.pw.edu.pl/static/media/kadra8.7b107dbb.jpg", "sobotkap.jpg")
];

using HttpClient httpClient = new HttpClient();

await Parallel.ForEachAsync(urls, async (item, token) =>
{
    byte[] content = await httpClient.GetByteArrayAsync(item.Url, token);
    await File.WriteAllBytesAsync(item.Output, content, token);
    Console.WriteLine($"{item.Output} downloaded successfully.");
});

await Parallel.ForAsync(0, 10, async (i, token) =>
{
    await Task.Delay(1000, token); // e.g., an asynchronous I/O operation
    Console.WriteLine(i);
});
```

> [!WARNING]
> Nie należy przekazywać lambdy `async` do `Parallel.For` ani `Parallel.ForEach`. Zostałaby ona przekształcona w delegat `async void`, przez co pętla zakończyłaby się, nie czekając na zakończenie operacji asynchronicznych.

## ParallelOptions

Do konfiguracji zachowania metod z klasy `Parallel` można użyć obiektu `ParallelOptions`.

Pozwala on na ustawienie takich opcji jak:
* **`MaxDegreeOfParallelism`**: Określa maksymalną liczbę jednocześnie wykonywanych operacji. Jest to przydatne, gdy chcemy ograniczyć obciążenie procesora lub zasobów zewnętrznych. Domyślnie `Parallel` próbuje wykorzystać wszystkie dostępne rdzenie.
* **`CancellationToken`**: Umożliwia kooperacyjne anulowanie operacji równoległych w trakcie ich wykonywania.

```csharp
public class Program
{
    public static void Main()
    {
        using CancellationTokenSource cts = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        ParallelOptions options = new ParallelOptions
        {
            MaxDegreeOfParallelism = 4,
            CancellationToken = cts.Token
        };

        int primes = 0;
        int from = 0, to = 10_000_000;
        try
        {
            Parallel.For(from, to, options, i =>
            {
                if (IsPrime(i)) Interlocked.Increment(ref primes);
            });
            Console.WriteLine($"Found exactly {primes} primes from {from}, to {to}");
        }
        catch (OperationCanceledException)
        {
            Console.WriteLine("Operation cancelled");
            Console.WriteLine($"Found at least {primes} primes from {from}, to {to}");
        }
    }
    
    private static bool IsPrime(int number)
    {
        if (number < 2)
            return false;

        for (int i = 2; i <= Math.Sqrt(number); i++)
        {
            if (number % i == 0)
                return false;
        }

        return true;
    }
}
```
