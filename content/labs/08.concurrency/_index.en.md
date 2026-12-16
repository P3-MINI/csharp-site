---
title: "Concurrency"
weight: 80
---

## Tutorial 8: Concurrency

The scope of this laboratory covers concurrent and parallel programming in .NET: OS threads (`Thread`) and the thread pool (`ThreadPool`), the Task Parallel Library (`Task`, `Task<T>`, `Task.Run`, `Task.WaitAll`, `Task.WhenAll`), asynchronous programming (`async`/`await`, `async void` event handlers, `CancellationToken`), UI thread affinity and progress reporting (`SynchronizationContext`, `IProgress<T>`), data parallelism (`Parallel.For`, `Parallel.ForEach`), and mutual exclusion (`lock`).

Most of the programs we have written so far have executed sequentially on a single main thread—successive instructions ran one after another. This execution model is sufficient for many simple tasks, but in more complex applications it can lead to inefficient use of available hardware resources or an unresponsive user interface.

**Concurrent programming** is an approach to structuring a program so that multiple independent tasks have overlapping lifetimes and can make progress independently of one another. Concurrency does not require tasks to execute at the exact same instant—on a single core, progress can be achieved by interleaving their execution.

Concurrency can be implemented using **multiple threads** or asynchronous operations. When multiple processor cores are available, independent tasks can also execute **in parallel**, meaning their instructions run simultaneously on separate hardware execution units.

## Key Concepts & Language Constructs

### Threads (`Thread` and `ThreadPool`)

`System.Threading.Thread` represents a managed wrapper around an operating system thread. You can create a thread manually by passing a delegate to its constructor, launch it with `Start()`, and block the calling thread until it finishes with `Join()`:

```csharp
var worker = new Thread(() =>
{
    Console.WriteLine($"Running on thread {Environment.CurrentManagedThreadId}");
});
worker.Start();
worker.Join(); // wait for the worker thread to finish
```

For CPU-bound workloads, `Environment.ProcessorCount` returns the number of logical processor cores available to the process—a typical starting point for choosing the degree of parallelism.

Creating and destroying OS threads manually is relatively expensive. In modern .NET, most concurrent work runs on the CLR **`ThreadPool`**, a managed pool of reusable background worker threads that scales automatically with workload.

### Task Parallel Library (TPL)

The Task Parallel Library (TPL) builds higher-level abstractions on top of the thread pool. Its core type is `Task`, which represents an *asynchronous operation*. A `Task` lets you track the state of an operation, wait for its completion, observe exceptions, and—for the generic `Task<T>`—obtain a result of type `T`.

One common way to offload synchronous, computationally expensive (CPU-bound) work onto the thread pool is `Task.Run()`:

```csharp
static int CalculateResults()
{
    int result = 42; // time-consuming calculations
    return result;
}

Task<int> task = Task.Run(CalculateResults);
```

Calling `Task.Run()` schedules the work on a thread pool thread and immediately returns a `Task<int>` representing the running operation, allowing the calling thread to do other work in the meantime.

However, `Task.Run()` is not the only way to obtain `Task` objects. I/O-bound operations (such as HTTP requests or file reads) typically expose native asynchronous methods returning `Task` or `Task<T>` without occupying a thread pool thread while waiting on the OS or network.

When coordinating multiple tasks:
- `Task.WaitAll(tasks)` **blocks** the calling thread until all given tasks finish (useful in synchronous entry points or CPU-bound fan-out methods that return `void`).
- `Task.WhenAll(tasks)` returns a new `Task` (or `Task<T[]>`) that completes when all given tasks finish, allowing you to wait **asynchronously** with `await`.

A common practice when starting tasks that need input data is to pass a **lambda expression** to `Task.Run()`. The lambda **captures** outer variables in a closure so they can be passed to the target method:

```csharp
Task<int> task = Task.Run(() => Compute(localVariable1, localVariable2));
```

> [!WARNING]
> Because lambdas capture variables by reference rather than copying their values, avoid mutating captured variables concurrently from multiple threads (and never capture a `for`-loop variable directly without copying it to a local variable inside the loop body).

### Asynchronous Programming (`async` and `await`)

The `async` and `await` keywords let you write non-blocking asynchronous methods in a readable, sequential style.

Imagine a program that downloads data from an HTTP server. Much of the time is spent waiting for network latency rather than performing CPU calculations. Instead of blocking a thread during that wait, we can `await` the `Task` returned by an asynchronous method (by .NET convention, asynchronous methods use the `Async` suffix):

```csharp
await DownloadDataFromTheInternetAsync();
```

If the awaited task has not yet completed, `await` suspends the enclosing `async` method and releases the thread to do other work. Once the task completes, execution resumes right after the `await`. If the task is a `Task<T>`, `await` also unwraps its result:

```csharp
string data = await DownloadDataFromTheInternetAsync();
```

Multiple independent asynchronous operations can be started first and awaited concurrently using `Task.WhenAll` so their wait times overlap.

Any method that uses `await` must be marked with the `async` modifier. An `async` method typically returns `Task` (no return value) or `Task<T>` (returns a value of type `T`):

```csharp
async Task DownloadAsync()
{
    string data = await DownloadDataFromTheInternetAsync();
    Console.WriteLine($"Downloaded {data.Length} characters.");
}
```

If the method computes and returns a result after awaiting an asynchronous operation:

```csharp
async Task<string> DownloadTrimmedDataAsync()
{
    string data = await DownloadDataFromTheInternetAsync();
    return data.Trim();
}
```

Using `await` is the standard non-blocking way to obtain the resulting `string` once the task completes (blocking alternatives such as `.Result` tie up the calling thread and can cause deadlocks in contexts like GUI applications):

```csharp
static async Task Main(string[] args)
{
    string data = await DownloadTrimmedDataAsync();
    Console.WriteLine(data);
}
```

`async` does not, by itself, start a new thread. It instructs the compiler to generate a state machine so the method can suspend at `await` points and resume later.

> [!IMPORTANT]
> **`async void` Event Handlers**
>
> Avoid `async void` for ordinary methods—callers cannot `await` them, and unhandled exceptions propagate directly to the synchronization context and terminate the process. The sole standard exception is **event handlers** (such as a GUI button click handler `private async void RenderButton_Click(object? sender, RoutedEventArgs e)`), whose signature is fixed to `void`. Always wrap the body of an `async void` handler in `try`/`catch` (and `finally` for UI cleanup).

#### Cooperative Cancellation (`CancellationToken`)

Long-running background or I/O operations should support cooperative cancellation via `CancellationTokenSource` (the sender that triggers cancellation with `Cancel()` or a timeout) and `CancellationToken` (the lightweight struct passed to the operation):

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

Most built-in .NET asynchronous methods accept a `CancellationToken` parameter directly and throw `OperationCanceledException` when canceled.

### Synchronization Context and Progress Reporting (`SynchronizationContext`, `IProgress<T>`)

Desktop UI frameworks such as Avalonia enforce **UI thread affinity**: controls and visual elements may only be read or modified from the single UI thread that owns them. To support this, the framework installs a `SynchronizationContext` on the UI thread. By default, `await` captures `SynchronizationContext.Current` before suspending and posts the continuation back onto the UI thread when the awaited task completes.

To report intermediate updates safely from a background thread to the UI thread, .NET provides the `IProgress<T>` interface and its standard implementation `Progress<T>`:

```csharp
// Created on the UI thread: captures the UI SynchronizationContext
IProgress<int> progress = new Progress<int>(percent =>
{
    RenderProgress.Value = percent; // runs safely on the UI thread
});

await Task.Run(() => DoWork(progress));
```

Because `Progress<T>` captures the current `SynchronizationContext` **at construction time**, always instantiate `new Progress<T>(...)` on the UI thread before starting the background task. Inside the worker, call `progress?.Report(value)` without touching any UI controls directly.

### The `Parallel` Class

A class containing a set of methods that allow CPU-bound operations to be parallelized. They are primarily used to improve performance by making fuller use of the processor's capabilities through the simultaneous execution of multiple smaller parts of a task. Both `Parallel.For` and `Parallel.ForEach` **block the calling thread** until all iterations finish, and iterations execute in a **non-deterministic order**.

**Parallel.For** – used to parallelize traditional index-based `for` loops.

```csharp
int[] data = [1, 2, 3, 4, 5, 6, 7, 8, 9, 10];
int[] results = new int[data.Length];

Parallel.For(0, data.Length, i =>
{
    results[i] = data[i] * data[i];

    // Console.WriteLine is shown only to observe thread IDs;
    // in real CPU-bound loops, avoid I/O or locking inside the loop body.
    Console.WriteLine($"Index {i} processed by thread {Environment.CurrentManagedThreadId}");
});
```

**Parallel.ForEach** – processes the elements of a generic collection (`IEnumerable<T>`, e.g., a list) concurrently across multiple threads.

```csharp
var numbers = Enumerable.Range(1, 10000);

Parallel.ForEach(numbers, number =>
{
    ProcessNumber(number);
});
```

> [!WARNING]
> Do not pass an `async` lambda to `Parallel.For` or `Parallel.ForEach`—it binds to an `async void` delegate, so the loop returns without awaiting the asynchronous operations. For asynchronous workloads, use `Parallel.ForAsync` or `Parallel.ForEachAsync`.

### Thread Synchronization (`lock`)

When multiple threads access shared mutable state concurrently, **race conditions** can occur, leading to corrupted data or non-deterministic behavior. (By contrast, when each thread writes exclusively to its own disjoint region of memory—such as separate rows of an image—no locking is required.)

Let's illustrate this with an example of a program simulating a warehouse that supplies goods to couriers. A courier thread returning to the warehouse checks whether any package is available (`_stock > 0`) and then decrements the warehouse inventory counter (`_stock--`). Without synchronization, a classic **check-then-act** race condition can occur: one courier checks `_stock`, sees `1`, and before it decrements `_stock`, a second courier also reads `1`. Both couriers then decrement the counter, driving the warehouse inventory to `-1`. Note that even a single operation like `_stock--` or `_counter++` is **non-atomic** (it consists of separate read, modify, and write steps) and is therefore not thread-safe on its own.

In C#, mutual exclusion is achieved using the `lock` statement, which ensures that only one thread can execute a **critical section** at a time. Since .NET 9 / C# 13, the recommended approach is to lock on a dedicated private `System.Threading.Lock` instance:

```csharp
private readonly Lock _lock = new();
private int _stock = 10;

public bool TryTakePackage()
{
    lock (_lock)
    {
        // Critical section: only one thread executes this block at a time
        if (_stock <= 0)
            return false;

        _stock--;
        return true;
    }
}
```

> [!NOTE]
> In older .NET versions (before .NET 9), `lock` uses a dedicated `private readonly object _lockObj = new();` backed by `System.Threading.Monitor`. When using `System.Threading.Lock`, keep the field typed as `Lock` rather than `object`; converting it to `object` falls back to `Monitor` (compiler warning `CS9216`).

If one thread enters the protected critical section, any other thread attempting to enter it is blocked until the lock is released.

More details on these topics can be found in the course lectures: [Threads]({{< ref "/lectures/09.concurrency/threads" >}}), [Tasks]({{< ref "/lectures/09.concurrency/tasks" >}}), [Synchronization Context]({{< ref "/lectures/09.concurrency/synchronization-context" >}}), [Asynchronous Programming]({{< ref "/lectures/09.concurrency/asynchronous-programming" >}}), [Asynchronous Sequences]({{< ref "/lectures/09.concurrency/asynchronous-streams" >}}), [Parallel]({{< ref "/lectures/09.concurrency/parallel" >}}), and [Exclusive Locking]({{< ref "/lectures/12.synchronization/exclusive-locking" >}}).

## Starter Code

The starter solution (`student.sln`) contains two projects: `FractalsGenerator` (a console application) and `RayTracer` (a simplified standalone Avalonia desktop GUI application, separate from the console ray tracer built in Workshop 3). In `RayTracer`, the window controls (`RenderButton`, `CancelButton`, `RenderProgress`, `ProgressText`, `RenderImage`) are declared in `Views/MainWindow.axaml`, while their C# event handlers live in `Views/MainWindow.axaml.cs`.

> [!NOTE]
> **Student**
> {{< filetree dir="labs/w08.concurrency/student" >}}

## Task 1: Fractal Generation (Mandelbrot)

### Task Description

The goal of this task is to implement and compare the execution times of different methods for parallelizing the computations performed when generating the [Mandelbrot set](https://en.wikipedia.org/wiki/Mandelbrot_set).

The starter code contains the abstract class `MandelbrotSetGenerator`, which manages the entire process of generating the fractal and saving it to a `.png` file.

The `SingleThreadGenerator` class is a concrete single-threaded implementation of the generator. It uses a simple nested `for` loop to iterate over all pixels of the generated image. It will serve as the baseline for performance measurements.

Implement the following methods for parallelizing the computations:

- `MultiThreadGenerator`: A multithreaded approach that manually creates and manages `Thread` objects (using `Start()` and `Join()`).
- `TasksGenerator`: An approach that uses the `Task` class from the TPL (*Task Parallel Library*) to manage parallel work using the thread pool (`ThreadPool`) and waits for all tasks with `Task.WaitAll`.
- `ParallelGenerator`: An approach that uses the high-level `Parallel` class from the TPL.

`Program.cs` contains the logic for measuring execution time and running each generator in sequence.

The correctly generated fractal should look as follows:

<div style="text-align: center;">
  <img src="{{< relurl "/labs/w08.concurrency/mandelbrotset.png" >}}" width="400px" alt="mandelbrotset.png" />
</div>

> [!WARNING]
> **Implementation Notes**
>
> - **Number of threads:**
>   - In the `MultiThreadGenerator` and `TasksGenerator` implementations, create `N` units of work (threads/tasks), where `N` equals the number of logical processor cores (`Environment.ProcessorCount`). This is a good baseline for CPU-bound tasks.
> - **Dividing the work:**
>   - For fractal generation, the simplest strategy is to divide the image into `N` equal horizontal strips (making sure the last strip covers any remaining rows when `height` is not divisible by `N`).
>   - Copy the row range (`startRow`, `endRow`) into local variables declared inside the `for` loop before capturing them in a lambda expression, to avoid the captured loop variable pitfall.
>   - Because each thread writes to a disjoint set of rows in `image[x, y]`, no `lock` is needed here. Note also that Mandelbrot rows near the center take much longer to compute than top/bottom rows, so dynamic partitioning in `Parallel.For` typically load-balances better than static equal strips.

> [!NOTE]
> **Additional Resources:**
>
> - [Microsoft Learn: Threads and threading](https://learn.microsoft.com/en-us/dotnet/standard/threading/threads-and-threading)
> - [Microsoft Learn: Task Class](https://learn.microsoft.com/en-us/dotnet/api/system.threading.tasks.task?view=net-10.0)
> - [Microsoft Learn: Write a Simple Parallel.For Loop](https://learn.microsoft.com/en-us/dotnet/standard/parallel-programming/how-to-write-a-simple-parallel-for-loop)

### Example Solution

> [!TIP]
> **Solution**
> {{< filetree dir="labs/w08.concurrency/solution/FractalsGenerator" >}}

## Task 2: Responsive GUI with RayTracer (Avalonia)

> [!NOTE]
> **Asynchronous UI Responsiveness**
>
> Desktop frameworks like Avalonia run a single **UI thread** that processes user input, layout, and rendering. If you perform computationally heavy tasks (like ray tracing) synchronously on the UI thread, the entire interface freezes.
>
> To keep the GUI responsive:
> 1. Offload heavy computation to a background thread pool worker using `Task.Run()`.
> 2. Asynchronously wait for completion on the UI thread using `await`, allowing the UI thread to continue processing input and paint events.
> 3. Use `IProgress<T>` (with `new Progress<T>(...)` created on the UI thread so it captures the UI `SynchronizationContext`) to safely report intermediate progress from the background thread back onto the UI thread.
> 4. Pass a `CancellationToken` (backed by a `CancellationTokenSource`) so long-running renders can be canceled cooperatively via a *Cancel* button or when closing the window.

### Task Description

The task is to transform a synchronous ray tracing program into an asynchronous application that does not block the graphical user interface during rendering.

Move the rendering operation to a background task using `Task.Run()`, then use `async` and `await` to asynchronously wait for the calculations to complete. During rendering, progressively accumulate samples, report intermediate frames using `IProgress<RenderFrame>`, and support cooperative cancellation using `CancellationToken`.

1. Run the application in its synchronous version and observe how the graphical user interface behaves during rendering. Pay attention to the window becoming unresponsive and the inability to update interface elements while rendering is in progress.

2. Update `RayTracer` so it renders progressively sample by sample (e.g., `RenderProgressive`) accepting `IProgress<RenderFrame>? progress = null` and `CancellationToken cancellationToken = default`. Check `cancellationToken.ThrowIfCancellationRequested()` inside the rendering loop, convert the averaged pixels into a separate BGRA byte buffer (`byte[width * height * 4]`) on the worker thread (so the UI thread neither reads a buffer still being mutated nor performs per-pixel conversion), and report each snapshot via `RenderFrame`.

3. Modify the rendering button's click event handler (`RenderButton_Click`) to be `async void`, create a `CancellationTokenSource`, disable `RenderButton` and enable `CancelButton` while rendering, and run the rendering work in the background with `await Task.Run(..., token)`. Wrap the handler body in `try`/`catch`/`finally` so `OperationCanceledException` and unexpected errors are displayed cleanly in `ProgressText` (an unhandled exception in an `async void` handler crashes the application), the `CancellationTokenSource` is disposed, and the button states are always restored. Implement `CancelButton_Click` (and override `OnClosed`) to cancel an in-progress render.

4. Create a `Progress<RenderFrame>` instance on the UI thread and use its callback to copy `frame.BgraPixels` into a reused `WriteableBitmap` (calling `RenderImage.InvalidateVisual()` after updating the framebuffer) and update `RenderProgress` and `ProgressText` as each sample completes.

### Example Solution

> [!TIP]
> **Solution**
> {{< filetree dir="labs/w08.concurrency/solution/RayTracer" >}}

## Next Steps and Further Enhancements

Once you have completed both tasks, consider exploring the following extensions to deepen your understanding of concurrency in .NET:

- **Combining parallelism with asynchronous UI:** Parallelize the row loop inside `RayTracer` using `Parallel.For` (passing `new ParallelOptions { CancellationToken = cancellationToken }`). Remember that `new Random()` is not thread-safe—use `Random.Shared` (introduced in Workshop 3) to avoid data races across worker threads.
- **Shared-state synchronization (`lock` / `Interlocked`):** Extend the parallelized `RayTracer` to track statistics across worker threads (such as total traced rays or shadowed hits). First observe the lost-update race condition without synchronization, then fix it with `Interlocked.Add` or a `System.Threading.Lock` (or thread-local accumulators).
- **Rigorous benchmarking and load balancing:** Benchmark `FractalsGenerator` in `Release` mode (`dotnet run -c Release`), isolate `PopulateImage` from PNG saving (`image.Save`), and compare static horizontal strips against interleaved rows (`y += N`) and `Parallel.For`.
- **Concurrent asynchronous I/O:** Combine `Task.WhenAll`, `Task.WhenEach`, `Parallel.ForEachAsync`, and `IAsyncEnumerable<T>` to run multiple network or disk operations concurrently with bounded parallelism and timeouts.

## Example Tasks

Complete an example task from previous years. If you are able to finish it within 90 minutes, you are well-prepared for class.

- [Task 1: Conway's Game of Life (Parallelism, Async UI & Cancellation)]({{< ref "/labs/08.concurrency/example1" >}})
- [Task 2: Flash Sale Simulation (Synchronization Primitives – advanced)]({{< ref "/labs/08.concurrency/example2" >}})