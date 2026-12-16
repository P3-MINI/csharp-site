---
title: "Unie"
---

# Unie (C# 15)

Unia (*type union*) reprezentuje wartość, która może być **jednym z ustalonego, zamkniętego zbioru typów**. W przeciwieństwie do interfejsów czy klas bazowych, które są otwarte i mogą być implementowane lub rozszerzane w dowolnym miejscu, unia jawnie wymienia w swojej deklaracji wszystkie dopuszczalne typy składowe. Typy te nie muszą mieć wspólnej klasy bazowej ani implementować wspólnego interfejsu — mogą być całkowicie niezależnymi klasami, [rekordami]({{< ref "/lectures/05.csharp-features/records" >}}), strukturami lub typami prostymi.

> [!NOTE]
> Unie zostały wprowadzone w **C# 15** (.NET 11).

```csharp
public record class Cat(string Name);
public record class Dog(string Name);
public record class Bird(string Name);

public union Pet(Cat, Dog, Bird);
```

Unia może również łączyć typy proste lub być generyczna, co sprawdza się przy modelowaniu wyników operacji albo danych wejściowych przyjmujących różne formaty:

```csharp
public union IntOrString(int, string);
public union Result<T, TError>(T, TError);
```

## Niejawne konwersje

Każdy typ wchodzący w skład unii jest niejawnie konwertowany na typ unii, więc nie trzeba pisać jawnych rzutowań ani opakowań:

```csharp
Pet pet = new Dog("Rex");
IntOrString size = "25%";
IntOrString count = 42;
```

## Wyczerpujące dopasowanie wzorców

Unie integrują się bezpośrednio z [dopasowaniem wzorców]({{< ref "/lectures/05.csharp-features/patterns" >}}). Podczas dopasowywania wzorca do unii kompilator automatycznie rozpakowuje przechowywaną wartość, dzięki czemu wzorce dopasowujemy bezpośrednio do typów składowych.

Ponieważ zbiór typów jest zamknięty, kompilator weryfikuje **wyczerpywalność** w wyrażeniach `switch`: jeśli obsłużymy wszystkie typy składowe, gałąź domyślna (`_`) nie jest wymagana. Jeżeli później dodamy do unii nowy typ, kompilator zgłosi ostrzeżenie (`CS8509`) w każdym wyrażeniu `switch`, które go nie obsługuje.

```csharp
string Describe(Pet pet) => pet switch
{
    Cat c => $"Cat: {c.Name}",
    Dog d => $"Dog: {d.Name}",
    Bird b => $"Bird: {b.Name}"
};

Console.WriteLine(Describe(new Dog("Rex"))); // Dog: Rex
```

Wartość unii można również sprawdzać za pomocą operatora `is`:

```csharp
Pet pet = new Cat("Whiskers");
if (pet is Cat cat)
{
    Console.WriteLine(cat.Name); // Whiskers
}
```

## Jak to działa pod spodem

W miejsce deklaracji `union` kompilator generuje strukturę (`struct`) oznaczoną atrybutem `System.Runtime.CompilerServices.UnionAttribute`, implementującą interfejs `System.Runtime.CompilerServices.IUnion`. Interfejs ten udostępnia przechowywaną wartość przez właściwość `object? Value`, a dla każdego typu składowego generowany jest konstruktor.

{{% details title="Struktura `Pet` wygenerowana przez kompilator" open=false %}}
```csharp
using System.Runtime.CompilerServices;

[Union]
public struct Pet : IUnion
{
    public Pet(Cat value) => Value = value;
    public Pet(Dog value) => Value = value;
    public Pet(Bird value) => Value = value;

    public object? Value { get; }
}
```
{{% /details %}}

Ponieważ domyślnie wygenerowana unia przechowuje wartość w polu typu `object?`:

* Przechowywanie **typów referencyjnych** (klas, rekordów, łańcuchów `string`) nie powoduje dodatkowych alokacji na stercie.
* Przechowywanie **typów bezpośrednich** (takich jak `int`, `Guid` czy własne struktury) powoduje **pakowanie (*boxing*)** na stercie.

## Własne unie (unikanie pakowania)

W kodzie wrażliwym na wydajność, gdzie pakowanie typów bezpośrednich jest niepożądane, można zdefiniować własną unię ręcznie — oznaczając strukturę `readonly struct` atrybutem `[Union]`, implementując `IUnion` i przechowując poszczególne przypadki w silnie typowanych polach.

Jeśli własna unia udostępnia dodatkowo właściwość `HasValue` oraz typowane metody `TryGetValue`, kompilator korzysta z nich podczas dopasowania wzorców zamiast odczytywać `object? Value`, całkowicie unikając pakowania:

```csharp
using System.Runtime.CompilerServices;

public record Error(string Message);

[Union]
public readonly struct ValueResult<T> : IUnion where T : struct
{
    private readonly T _value;
    private readonly Error? _error;
    private readonly bool _isValue;

    public ValueResult(T value)
    {
        _value = value;
        _error = null;
        _isValue = true;
    }

    public ValueResult(Error error)
    {
        _value = default;
        _error = error;
        _isValue = false;
    }

    public object? Value => _isValue ? _value : _error;
    public bool HasValue => _isValue || _error is not null;

    public bool TryGetValue(out T value)
    {
        value = _value;
        return _isValue;
    }

    public bool TryGetValue(out Error value)
    {
        value = _error!;
        return !_isValue && _error is not null;
    }
}
```

```csharp
ValueResult<int> result = 42;

string message = result switch
{
    int n => $"OK: {n}",
    Error e => $"Error: {e.Message}"
};

Console.WriteLine(message); // OK: 42
```

## Ograniczenia i przypadki brzegowe

* **Rozróżnianie po typie, a nie po etykiecie:** W przeciwieństwie do unii rozłącznych w F# czy Rust, unie w C# rozróżniają przypadki na podstawie *typu*, a nie nazwanych etykiet. Aby rozróżnić dwa przypadki o tej samej reprezentacji (np. dwie wartości `string`), należy opakować je w osobne typy, np. rekordy.
* **Nakładanie się parametrów generycznych:** W unii generycznej, takiej jak `Result<T, TError>`, podstawienie tego samego lub nakładającego się typu w obu parametrach (np. `Result<string, string>`) powoduje niejednoznaczność niejawnych konwersji.
* **Wartość domyślna struktury (`default`):** Ponieważ unie są strukturami, wyrażenie `default(Pet)` tworzy niezainicjalizowaną instancję, której `Value` wynosi `null`. Jeśli taka wartość trafi do wyrażenia `switch` bez gałęzi obsługującej `null`, w czasie wykonania zostanie rzucony wyjątek `SwitchExpressionException`.
