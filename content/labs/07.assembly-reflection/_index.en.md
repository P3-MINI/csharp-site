---
title: "Assembly, reflection"
weight: 70
---

## Tutorial 7: Assembly, reflection

## Reflection
Reflection is a mechanism that encompasses examining and manipulating information about types - their fields, properties, [attributes](#Attributes) etc., as well as dynamically calling methods and creating instances during program execution.

Thanks to reflection code can make use of types it did not know during compilation.

### When do we use reflection?
* When we need to interact with code we didn't know ar compile time.
    * An editor with a GUI that allows adjustment of fields and properties in classes written by the user (e.g. tools like Unity, Unreal Engine, Godot).
    * A runner for automatically detectable unit tests (e.g. xUnit, MSTest, NUnit).
    * Software open to extension by plugins (e.g. Paint.Net)
* When we implement common functionality for multiple unrelated classes.
    * Data serialization and deserialization (e.g. System.Text.Json)
    * Debugging interface - a window with controls visualising fields of a picked object.

### Why not use reflection everywhere?
* Performance -- reflection is slower than simply executing code without the additional layer. It is useful to hold onto type data once extracted (`Type`, `PropertyInfo`, `MethodInfo`).
* Safety -- with reflection encapsulation is very easily broken (access to private members).

### Attributes
Attributes inherit from System.Attribute and have a naming convention of xxxxxAttribute. Attributes can be added to various elements of code omitting the suffix "Attribute". They do not have any active functionality in and of themselves. They can store additional data about the element they are added to, but do not execute any code themselves. Their function becomes more apparent once reflection is used. There exist special attributes consumed by the compiler (e.g. ObsoleteAttribute). 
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

### Examples of operations using reflection:

- Reading the list of all properties for a given type.
- Reading and writing property/field values.
- Getting and invoking constructors (e.g., parameterless or more specialized).
- Reading attributes assigned to a class, property, or method.
- Invoking generic methods.
- Getting interfaces that a given class implements.

## Assembly
Units of code are compiled into Assemblies. In addition to intermediate code of the compiled program they also hold metadata, the manifest and embedded resources.
- [Assembly](https://learn.microsoft.com/en-us/dotnet/standard/assembly/)
- [Zawartość assembly](https://learn.microsoft.com/en-us/dotnet/standard/assembly/contents)
- [Manifest](https://learn.microsoft.com/en-us/dotnet/standard/assembly/manifest)
- [Zasoby](https://learn.microsoft.com/en-us/dotnet/core/extensions/resources)

## Example tasks
Do the example tasks from the last year.
- [Task 1]({{< ref "/labs/07.assembly-reflection/example1" >}}) - Focused on the fundamental approach to reflection, constructing objects through interaction with the user.
- [Task 2]({{< ref "/labs/07.assembly-reflection/example2" >}}) - More grounded in software usefulness, implementation of a unit test engine. **It is very recommended to implement the solution from nothing, without looking at the solution.**
- [Task 3]({{< ref "/labs/07.assembly-reflection/example3" >}}) - Full-scale lab assignment testing knowledge subject.