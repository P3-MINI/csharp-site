---
title: "Zestawy, refleksja"
weight: 70
---

## Tutorial 7: Zestawy, refleksja

## Refleksja
Refleksja to mechanizm, który pozwala badać i manipulować informacjami o typach - ich polach, właściwościach, metodach, [atrybutach](#atrybuty) itp., a także w wielu przypadkach dynamicznie wywoływać metody i tworzyć instancje w czasie wykonania.

Dzięki refleksji kod może działać "na typach", których nie znał w czasie kompilacji.

### Kiedy używamy refleksji?
* Gdy wchodzimy w interakcję z kodem nieznanym w trakcie kompilacji.
	* Edytory graficzne pozwalające dostosować wartości pól w klasach napisanych przez użytkownika (np. narzędzia takie jak Unity, Unreal Engine, Godot).
	* *Test runner* testów jednostkowych wykrywanych automatycznie (np. xUnit, MSTest, NUnit).
	* Obsługa *wtyczek* rozszerzających oprogramowanie (np. Paint.NET).
* Implementujemy funkcjonalność dla wielu niezwiązanych ze sobą klas.
	* Serializacja i deserializacja danych (np. System.Text.Json)
	* Interfejs do debugowania - okno z wartościami pól wybranego obiektu itp.

### Dlaczego nie używamy refleksji zawsze?
* Wydajność -- operacje refleksji są zwykle wolniejsze niż bezpośredni kod. Warto przechowywać raz pobrane informacje (`Type`, `PropertyInfo`, `MethodInfo`) w strukturach danych.
* Bezpieczeństwo -- przy pomocy refleksji można łamać enkapsulację (dostęp do prywatnych składowych).

### Atrybuty
Atrybuty dziedziczą po klasie System.Attribute i są nazywane w konwencji xxxxxAttribute. Atrybuty mogą być dodawane do różnych elementów kodu z pominięciem końcówki "Attribute". Same w sobie nie mają aktywnej funkcjonalności. Mogą przechowywać dodatkowe dane o elemencie do którego są przypisane, ale nie wykonują samoistnie żadnego kodu. Ich użyteczność pojawia się dopiero w momencie gdy użyta zostaje refleksja. Istnieją także specjalne atrybuty, które konsumuje kompilator (np. ObsoleteAttribute). 
```Csharp
class MyAttribute : Attribute
{
	public int NamedArgument { get; set; }
	public MyAttribute(int unnamedArgument)
	{
	}
}
[My(1, NamedArgument=2)]
class HelloWorld
{
}
```
- [Attribute](https://learn.microsoft.com/en-us/dotnet/api/system.attribute)
- [MemberInfo.GetCustomAttributes](https://learn.microsoft.com/en-us/dotnet/api/system.reflection.memberinfo.getcustomattributes)
- [Assembly.GetCustomAttributes](https://learn.microsoft.com/en-us/dotnet/api/system.reflection.assembly.getcustomattributes)

### Przykłady operacji wykorzystujących refleksję:
- Odczytanie listy wszystkich właściwości dla danego typu.
- Odczytanie i zapisanie wartości właściwości/pól.
- Pobranie i wywołanie konstruktora (np. bezparametrowego lub bardziej wyspecjalizowanego).
- Odczytanie atrybutów przypisanych do klasy, właściwości lub metody.
- Wywoływanie generycznych metod.
- Pobranie interfejsów, które implementuje dana klasa.

## Zestawy
Jednostki kodu są kompilowane w Zestawy (Assembly). Oprócz kodu pośredniego reprezentującego skompilowany program, zawierają również metadane, manifest oraz osadzone zasoby.
- [Assembly](https://learn.microsoft.com/en-us/dotnet/standard/assembly/)
- [Zawartość assembly](https://learn.microsoft.com/en-us/dotnet/standard/assembly/contents)
- [Manifest](https://learn.microsoft.com/en-us/dotnet/standard/assembly/manifest)
- [Zasoby](https://learn.microsoft.com/en-us/dotnet/core/extensions/resources)

## Przykładowe zadania
Wykonaj przykładowe zadanie z poprzedniego roku.
- [Zadanie 1]({{< ref "/labs/07.assembly-reflection/example1" >}}) - Skupione na bardzo podstawowym podejściu do refleksji, konstruowanie obiektów w interakcji z użytkownikiem. 
- [Zadanie 2]({{< ref "/labs/07.assembly-reflection/example2" >}}) - Bardziej ugruntowane w potrzebach projektowych, implementacja silnika do testów jednostkowych. **Bardzo zalecana jest próba implementacji od zera, bez spoglądania w kod początkowy.**
- [Zadanie 3]({{< ref "/labs/07.assembly-reflection/example3" >}}) - Pełnowymiarowe zadanie laboratoryjne z przekroju zagadnień.
