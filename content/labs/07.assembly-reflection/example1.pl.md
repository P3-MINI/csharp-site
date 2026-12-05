---
title: "Zadanie przykładowe 1"
weight: 10
bookHidden: "true"
---

# Zadanie przykładowe 1: Assembly, Refleksja
## Dynamiczne tworzenie obiektów

{{% hint info %}}
**Czym jest refleksja?**

Refleksja to mechanizm, który pozwala badać i manipulować informacjami o typach - ich polach, właściwościach, metodach, atrybutach itp., a także w wielu przypadkach dynamicznie wywoływać metody i tworzyć instancje w czasie wykonania.

Dzięki refleksji kod może działać "na typach", których nie znał w czasie kompilacji.

**Przykłady operacji wykorzystujących refleksję:**

- Odczytanie listy wszystkich właściwości dla danego typu.
- Odczytanie i zapisanie wartości właściwości/pól.
- Pobranie i wywołanie konstruktora (np. bezparametrowego lub bardziej wyspecjalizowanego).
- Odczytanie atrybutów przypisanych do klasy, właściwości lub metody.
- Wywoływanie generycznych metod.
- Pobranie interfejsów, które implementuje dana klasa.

**Uwagi praktyczne:**

- **Wydajność** — operacje refleksji są zwykle wolniejsze niż bezpośredni kod. Warto przechowywać raz pobrane informacje (`Type`, `PropertyInfo`, `MethodInfo`) w strukturach danych.
- **Bezpieczeństwo** — przy pomocy refleksji można łamać enkapsulację (dostęp do prywatnych członków).

{{% /hint %}}

### Opis zadania

Zaimplementuj klasę `TypeCrafter`, która przy pomocy metody `CraftInstance<>` potrafi dynamicznie zbudować instancję dowolnego typu `T` w czasie wykonania, czytając wartości z konsoli i przypisując je do właściwości obiektu. Twoja implementacja powinna intensywnie korzystać z refleksji (przestrzeń nazw `System.Reflection`).

> [!TIP] 
> **Kod początkowy** 
> {{< filetree dir="labs/lab08/student/TypeCrafter" >}}
>
> **Wyjście:** [TypeCrafter.txt](/labs/lab08/outputs/TypeCrafter.txt)

```csharp
public static class TypeCrafter
{
    public static T CraftInstance<T>()
    {
        throw new NotImplementedException();
    }
}
```

Metoda `CraftInstance<>`:

- Tworzy instancję typu `T`.
- Przechodzi po wszystkich publicznych właściwościach.
- Dla każdej właściwości:
  - Jeśli typ właściwości to `string` — pobiera linię z konsoli i ustawia wartość.
  - Jeżeli typ jest parsowalny (implementuje interfejs `IParsable<>` lub posiada statyczną metodę `TryParse`) - pobiera linię z konsoli, próbuje sparsować tekst wywołując odpowiednią metodę `TryParse` i ustawia wartość. W przypadku nieprawidłowego parsowania zgłasza wyjątek customowy wyjątek `ParseException`.
  - W przeciwnym razie traktuje właściwość jako złożony obiekt i rekurencyjnie wywołuje `CraftInstance<>` dla typu tej właściwości.
  - Zwraca zainicjowany obiekt.

W metodzie `Main` klasy `Program` zaprezentuj wywołanie metody `CraftInstance<>` dla przykładowych typów `Customer` oraz `Invoice`:

```csharp
public sealed class Customer
{
    public Customer() { }

    public Customer(int id, string name, decimal balance)
    {
        Id = id;
        Name = name;
        Balance = balance;
    }

    public int Id { get; set; }

    public string Name { get; set; } = string.Empty;

    public decimal Balance { get; set; }

    public override string ToString()
    {
        return $"Customer {Id}: {Name} (Balance: {Balance:C})";
    }
}

public sealed class Invoice
{
    public Invoice() { }

    public Invoice(
        Guid id,
        string description,
        decimal amount,
        Customer customer)
    {
        Id = id;
        Description = description;
        Amount = amount;
        Customer = customer;
    }

    public Guid Id { get; set; }

    public string Description { get; set; } = string.Empty;

    public decimal Amount { get; set; }

    public Customer Customer { get; set; } = null!;

    public override string ToString()
    {
        return $"Invoice {Id}: '{Description}', Amount: {Amount:C}, Customer: {Customer}";
    }
}
```

{{% hint warning %}}
**Uwagi implementacyjne**

- **Refleksja:**
  - Wykorzystaj m.in. typy `Type`, `PropertyInfo`, `ConstructorInfo` i `MethodInfo`.
- **Parsowanie metodą `TryParse`:**
  - Wykorzystaj wywołanie zgodne z sygnaturą `TryParse(string? s, IFormatProvider? provider, out T result)`.
  - Przy pomocy refleksji szukaj wśród publicznych metod statycznych.
  - Do przygotowania parametru wyjściowego (`out`) wykorzystaj `MakeByRefType()`.
- **Wymóg konstruktorów:**
  - Metoda powinna wymagać publicznego konstruktora bezparametrowego dla typów tworzących obiekt.
  - Jeżeli konstruktor bezparametrowy nie istnieje, rzuć `InvalidOperationException` z czytelnym komunikatem.
- **Błędy parsowania:**
  - W przypadku nieudanego parsowania zgłoś `ParseException` (z opisem wejścia i typu docelowego).
  - Główna aplikacja (metoda `Main`) może przechwycić `ParseException` i poprosić użytkownika o powtórne wypełnienie (np. ponowne wywołanie `CraftInstance<>`).

{{% /hint %}}

{{% hint info %}}
**Materiały pomocnicze:**

- [Microsoft Learn: Reflection](https://learn.microsoft.com/en-us/dotnet/fundamentals/reflection/reflection)
- [Microsoft Learn: The typeof operator](https://learn.microsoft.com/en-us/dotnet/csharp/language-reference/operators/type-testing-and-cast#the-typeof-operator)
- [Microsoft Learn: PropertyInfo Class](https://learn.microsoft.com/en-us/dotnet/api/system.reflection.propertyinfo?view=net-9.0)
- [Microsoft Learn: MethodBase.Invoke Method](https://learn.microsoft.com/en-us/dotnet/api/system.reflection.methodbase.invoke?view=net-9.0)

{{% /hint %}}

### Przykładowe rozwiązanie

> [!TIP] 
> **Rozwiązanie** 
> {{< filetree dir="labs/lab08/solution/TypeCrafter" >}}
>
> **Wyjście:** [TypeCrafter.txt](/labs/lab08/outputs/TypeCrafter.txt)
