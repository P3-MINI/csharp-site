---
title: "Example task 1"
weight: 10
bookHidden: "true"
---

# Example task 1: Assembly, Reflection
## Dynamic Object Creation

{{% hint info %}}
**What is reflection?**

Reflection is a mechanism that allows examining and manipulating information about types - their fields, properties, methods, attributes, etc., and also in many cases dynamically invoking methods and creating instances at runtime.

Thanks to reflection, code can operate "on types" that it didn't know at compile time.

**Examples of operations using reflection:**

- Reading the list of all properties for a given type.
- Reading and writing property/field values.
- Getting and invoking constructors (e.g., parameterless or more specialized).
- Reading attributes assigned to a class, property, or method.
- Invoking generic methods.
- Getting interfaces that a given class implements.

**Practical notes:**

- **Performance** — reflection operations are usually slower than direct code. It's worth storing once-retrieved information (`Type`, `PropertyInfo`, `MethodInfo`) in data structures.
- **Security** — reflection can be used to break encapsulation (access to private members).

{{% /hint %}}

### Task Description

Implement a `TypeCrafter` class that, using the `CraftInstance<>` method, can dynamically build an instance of any type `T` at runtime, reading values from the console and assigning them to object properties. Your implementation should intensively use reflection (namespace `System.Reflection`).

> [!TIP] 
> **Starting code** 
> {{< filetree dir="labs/lab08/student/TypeCrafter" >}}
>
> **Output:** [TypeCrafter.txt](/labs/lab08/outputs/TypeCrafter.txt)

```csharp
public static class TypeCrafter
{
    public static T CraftInstance<T>()
    {
        throw new NotImplementedException();
    }
}
```

The `CraftInstance<>` method:

- Creates an instance of type `T`.
- Iterates through all public properties.
- For each property:
  - If the property type is `string` — reads a line from console and sets the value.
  - If the type is parsable (implements `IParsable<>` interface or has a static `TryParse` method) - reads a line from console, tries to parse the text by calling the appropriate `TryParse` method and sets the value. In case of invalid parsing, throws a custom `ParseException`.
  - Otherwise treats the property as a complex object and recursively calls `CraftInstance<>` for the type of that property.
  - Returns the initialized object.

In the `Main` method of the `Program` class, demonstrate calling the `CraftInstance<>` method for example types `Customer` and `Invoice`:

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
**Implementation Notes**

- **Reflection:**
  - Use types such as `Type`, `PropertyInfo`, `ConstructorInfo`, and `MethodInfo`.
- **Parsing with `TryParse` method:**
  - Use invocation matching signature `TryParse(string? s, IFormatProvider? provider, out T result)`.
  - Use reflection to search among public static methods.
  - To prepare the output parameter (`out`), use `MakeByRefType()`.
- **Constructor requirement:**
  - The method should require a public parameterless constructor for types creating objects.
  - If parameterless constructor doesn't exist, throw `InvalidOperationException` with a readable message.
- **Parsing errors:**
  - In case of unsuccessful parsing, throw `ParseException` (with description of input and target type).
  - The main application (`Main` method) can catch `ParseException` and ask the user to refill (e.g., re-invoke `CraftInstance<>`).

{{% /hint %}}

{{% hint info %}}
**Helpful Materials:**

- [Microsoft Learn: Reflection](https://learn.microsoft.com/en-us/dotnet/fundamentals/reflection/reflection)
- [Microsoft Learn: The typeof operator](https://learn.microsoft.com/en-us/dotnet/csharp/language-reference/operators/type-testing-and-cast#the-typeof-operator)
- [Microsoft Learn: PropertyInfo Class](https://learn.microsoft.com/en-us/dotnet/api/system.reflection.propertyinfo?view=net-9.0)
- [Microsoft Learn: MethodBase.Invoke Method](https://learn.microsoft.com/en-us/dotnet/api/system.reflection.methodbase.invoke?view=net-9.0)

{{% /hint %}}

### Example Solution

> [!TIP] 
> **Solution** 
> {{< filetree dir="labs/lab08/solution/TypeCrafter" >}}
>
> **Output:** [TypeCrafter.txt](/labs/lab08/outputs/TypeCrafter.txt)
