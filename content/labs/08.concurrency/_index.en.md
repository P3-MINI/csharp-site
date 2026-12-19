---
title: "Concurrency"
weight: 80
---

## Tutorial 8: Concurrency

The scope of this laboratory covers concurrent and parallel programming in .NET: threads (`Thread`) and the thread pool, tasks (`Task.Run`, `Task.WaitAll`), data parallelism (`Parallel.For`), asynchronous programming (`async`/`await`), responsive user interfaces (`SynchronizationContext`, `IProgress<T>`), cooperative cancellation (`CancellationToken`), and protecting shared state (`lock`, `Interlocked`).

So far, all our programs have executed on a single thread – one instruction after another. Today's computers have many processor cores, and a single thread uses only one of them. A single thread is also a problem in applications with a graphical interface: while the thread is busy computing, nobody handles clicks and redraws the window.

**Concurrency** means that several tasks are in progress at the same time – their lifetimes overlap, even if on a single core they only take turns. **Parallelism** means that several tasks are literally executed at the same moment, on different cores. In this tutorial, we will use parallelism to compute faster (Task 1, about 35 minutes) and concurrency to keep a desktop application responsive while it computes (Task 2, about 55 minutes).

More details can be found in the lectures: [Threads]({{< ref "/lectures/09.concurrency/threads" >}}), [Tasks]({{< ref "/lectures/09.concurrency/tasks" >}}), [Asynchronous Programming]({{< ref "/lectures/09.concurrency/asynchronous-programming" >}}), [Synchronization Context]({{< ref "/lectures/09.concurrency/synchronization-context" >}}), [Asynchronous Sequences]({{< ref "/lectures/09.concurrency/asynchronous-streams" >}}), [Parallel]({{< ref "/lectures/09.concurrency/parallel" >}}) and [Exclusive Locking]({{< ref "/lectures/12.synchronization/exclusive-locking" >}}).

### Asynchronous Methods: `async` and `await`

Many operations spend most of their time **waiting** – for a network response, a file read, or a computation running on another thread. Methods performing such operations return a `Task` (or `Task<T>` when they produce a result) – an object representing an operation that will complete in the future. By convention, their names end with `Async`.

The `await` operator waits for a task **without blocking the thread**. If the task has not completed yet, the method is suspended and the thread returns to other work; when the task completes, the method resumes right after the `await`. For a `Task<T>`, `await` also unwraps the result:

```csharp
async Task<int> CountLinesAsync(string path)
{
    string[] lines = await File.ReadAllLinesAsync(path); // the thread is free while the file is being read
    return lines.Length;
}

int count = await CountLinesAsync("data.txt");
```

A method that uses `await` must be marked with the `async` modifier. The compiler turns it into a state machine that can be suspended and resumed – `async` by itself **does not** create any thread. An `async` method returns `Task` (no result), `Task<T>` (a result of type `T`), or – only for event handlers – `void`. Exceptions thrown inside an `async` method are stored in the returned task and rethrown by `await`.

`await Task.Delay(milliseconds, token)` is the asynchronous counterpart of `Thread.Sleep`: it waits without blocking any thread (when canceled, it throws `TaskCanceledException`, which derives from `OperationCanceledException`).

To wait for several operations, start all of them first and then await them together with `Task.WhenAll`, so their waiting times overlap:

```csharp
Task<int> first = CountLinesAsync("a.txt");
Task<int> second = CountLinesAsync("b.txt");
int[] counts = await Task.WhenAll(first, second);
```

> [!WARNING]
> Do not block on tasks with `.Result` or `.Wait()` in code that can use `await`. Blocking wastes a thread, and in an application with a user interface it can cause a **deadlock**: the blocked UI thread waits for the task, while the task waits for the UI thread to resume after an `await`.

### Asynchronous Streams: `IAsyncEnumerable<T>`

The tasks of this tutorial do not use asynchronous streams, but you will need them in the example task (and in the laboratory).

`IEnumerable<T>` and `yield return` produce a sequence of elements one by one. When producing each element requires waiting (e.g. reading the next line of a file or receiving the next network message), use `IAsyncEnumerable<T>`: an `async` iterator may use both `await` and `yield return`, and the consumer iterates over it with `await foreach`:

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

The `[EnumeratorCancellation]` attribute (namespace `System.Runtime.CompilerServices`) lets the consumer pass a cancellation token with `ReadLinesAsync(path).WithCancellation(token)`. Cancellation tokens are introduced in Task 2, Stage 4.

## Task 1 - Mandelbrot: Benchmarking Parallelism

In this task, you will speed up the generation of an image of the [Mandelbrot set](https://en.wikipedia.org/wiki/Mandelbrot_set) using several techniques for parallelizing CPU-bound work, and measure how much each of them helps. Every technique is implemented as a separate *generator* class, and the program runs all of them one after another and prints a table with their times:

```bash
dotnet run -c Release                      # default: 10000 iterations, 1500x1500 pixels
dotnet run -c Release -- 5000 1000 1000    # maxIterations width height
```

For every pixel, the program maps its position to a complex number `c = a + bi` from the square `[-2, 2] x [-2, 2]` and iterates `z = z² + c`, starting from `z = 0`. If `|z|` exceeds `2`, the sequence escapes to infinity and the point does not belong to the set; the fewer iterations it takes, the lighter the pixel. Points of the set never escape, so for each of them the loop runs all `maxIterations` times – they are painted black, and they are where almost all of the computation happens.

> [!WARNING]
> Always measure performance in the **Release** configuration (`dotnet run -c Release`; in Rider or Visual Studio, switch the configuration from *Debug* to *Release*). Debug builds turn off most compiler optimizations, and their times say little about the real performance of the code.

### Stage 1: The Baseline

Download the starter code (*Stage 1* below), run it and read it. Before we parallelize anything, we need to understand what the program does and how long it takes on a single thread.

The image is stored in a small, ready-made `Bitmap` class (`Bitmap.cs`): `SetPixel(x, y, r, g, b)` writes one pixel and `Save(path)` writes the image to a BMP file, which can be opened in any image viewer. Different pixels occupy different bytes of the internal array, so writing different pixels from different threads is safe.

#### The MandelbrotSetGenerator Class

The abstract class `MandelbrotSetGenerator` (`Generators/MandelbrotSetGenerator.cs`) contains everything that does not depend on the way the work is divided between threads:

1. `int MaxIterations` – the maximum number of iterations for a single pixel.
2. `string Name` – the name of the generator (the name of the class, `GetType().Name`).
3. `TimeSpan Generate(int width, int height, string directory = ".")` – creates the image, calls `PopulateImage`, saves the image as `{Name}.bmp` and returns the time of `PopulateImage`. Only the computation is measured with a `Stopwatch` – saving the BMP file is the same for all generators and would only blur the comparison.
4. `protected abstract void PopulateImage(Bitmap image)` – fills every pixel of the image. **This is the method you will implement in each generator.**
5. `protected void PopulateRow(Bitmap image, int y)` – computes and writes all pixels of the row `y`. Each call writes only to its own row, so calls for different rows can safely run at the same time.

The class `SingleThreadGenerator` (`Generators/SingleThreadGenerator.cs`) implements `PopulateImage` with a simple loop over all rows. It is the **baseline** for all measurements.

#### The Benchmark

`Program.cs` reads the optional arguments, creates the array of generators, runs each of them and prints its time and its **speedup** – the time of the baseline divided by the time of the generator. In the next stages, you will add new generators to this array.

```text
Mandelbrot set 1500x1500, 10000 iterations, 24 logical processors

Generator                     Time [ms]  Speedup
------------------------------------------------
SingleThreadGenerator              4509    1.00x
```

Your times will be different – they depend on your processor. After the run, the project directory contains the file `SingleThreadGenerator.bmp`:

<div style="text-align: center;">
  <img src="{{< relurl "/labs/w08.concurrency/mandelbrotset.png" >}}" width="400px" alt="mandelbrotset.png" />
</div>

> [!TIP]
> `TimeSpan` supports arithmetic: dividing one `TimeSpan` by another (`baseline / elapsed`) gives a `double`. `Stopwatch` measures time with a high-resolution timer – never use `DateTime.Now` to measure short intervals.

> [!NOTE]
> #### Stage 1
> {{< filetree dir="labs/w08.concurrency/Fractals.01" >}}

### Stage 2: Threads

Your computer has several logical processors (`Environment.ProcessorCount`), but `SingleThreadGenerator` uses only one of them. We will split the image into `N` horizontal strips and compute each strip on a separate thread.

> [!IMPORTANT]
> #### `Thread`: `Start` and `Join`
>
> A `Thread` object represents an operating system thread. The constructor takes the code to run (a delegate); the thread starts running it only after `Start()` is called. `Join()` blocks the calling thread until the thread finishes:
> ```csharp
> var thread = new Thread(() => Console.WriteLine("Hello from another thread"));
> thread.Start();  // the new thread runs in parallel with the current one
> thread.Join();   // wait until it finishes
> ```
> To run `N` threads in parallel, first start all of them, and only then join all of them. Calling `Join()` right after `Start()` in the same loop iteration would run the threads one after another.

Create the class `MultiThreadGenerator` (`Generators/MultiThreadGenerator.cs`) deriving from `MandelbrotSetGenerator`, with the primary constructor `MultiThreadGenerator(int maxIterations)`. In `PopulateImage`:

1. Let `N = Environment.ProcessorCount` and `rowsPerThread = height / N`.
2. For every `t` from `0` to `N - 1`, compute the range of rows of the strip: `startRow = t * rowsPerThread`, `endRow = startRow + rowsPerThread`. The last strip must also take the remaining rows when `height` is not divisible by `N` (its `endRow` is `height`).
3. Create a thread that calls `PopulateRow` for every row of its strip, store it in an array and start it.
4. After all threads have been started, wait for every one of them with `Join()`.

The threads write to disjoint rows of the image, so they do not need any synchronization.

> [!IMPORTANT]
> #### Capturing variables in lambdas
>
> A lambda captures **variables**, not their values. If a thread reads a variable after the loop has already changed it, it sees the new value. The classic bug is capturing the loop counter of a `for` loop – there is only one `t` for the whole loop:
> ```csharp
> for (var t = 0; t < threadCount; t++)
> {
>     threads[t] = new Thread(() => Work(t)); // BUG: by the time the thread runs, t may be 1, 2, ... or threadCount
>     threads[t].Start();
> }
> ```
> A variable declared **inside** the loop body is a new variable in every iteration, so each lambda captures its own copy:
> ```csharp
> for (var t = 0; t < threadCount; t++)
> {
>     var startRow = t * rowsPerThread; // a fresh variable in every iteration
>     threads[t] = new Thread(() => Work(startRow));
>     threads[t].Start();
> }
> ```
> The variable of a `foreach` loop is also a fresh variable in every iteration (since C# 5), so the problem concerns `for` loops only.

Add `new MultiThreadGenerator(maxIterations)` to the array of generators in `Program.cs` and run the program:

```text
Mandelbrot set 1500x1500, 10000 iterations, 24 logical processors

Generator                     Time [ms]  Speedup
------------------------------------------------
SingleThreadGenerator              4595    1.00x
MultiThreadGenerator               1010    4.55x
```

Check that `MultiThreadGenerator.bmp` is identical to `SingleThreadGenerator.bmp`. Note the speedup – it is far below the number of logical processors. We will find out why in Stage 4.

> [!NOTE]
> #### Stage 2
> {{< filetree dir="labs/w08.concurrency/Fractals.02" >}}

### Stage 3: Tasks

Creating an operating system thread is expensive: each thread gets its own stack (about 1 MB of reserved memory or more), and the operating system has to set it up and tear it down. For short pieces of work, it is better to reuse threads that already exist – the **thread pool** keeps a set of worker threads that execute queued work items one after another.

> [!IMPORTANT]
> #### `Task.Run` and `Task.WaitAll`
>
> A `Task` represents an operation that will complete in the future. `Task.Run` queues a delegate to the thread pool and immediately returns a `Task` representing its execution. `Task.WaitAll` blocks until all the given tasks have completed:
> ```csharp
> var tasks = new Task[3];
> for (var i = 0; i < tasks.Length; i++)
> {
>     var id = i; // a fresh variable for the lambda, as before
>     tasks[i] = Task.Run(() => Console.WriteLine($"Task {id} on thread {Environment.CurrentManagedThreadId}"));
> }
> Task.WaitAll(tasks);
> ```
> If any task throws an exception, `Task.WaitAll` rethrows it wrapped in an `AggregateException` – unlike an exception in a `Thread`, which terminates the whole process.

Create the class `TasksGenerator` (`Generators/TasksGenerator.cs`) with the primary constructor `TasksGenerator(int maxIterations)`. Divide the image into the same `N = Environment.ProcessorCount` strips as in `MultiThreadGenerator`, but instead of creating threads, start each strip with `Task.Run` and wait for all of them with `Task.WaitAll`.

Add the generator to `Program.cs` and run the program:

```text
Mandelbrot set 1500x1500, 10000 iterations, 24 logical processors

Generator                     Time [ms]  Speedup
------------------------------------------------
SingleThreadGenerator              4743    1.00x
MultiThreadGenerator               1138    4.17x
TasksGenerator                      982    4.83x
```

Both generators divide the work in the same way, so their times are similar. Each of them creates only `N` units of work, which take about a second each – the cost of creating `N` threads is negligible in comparison. The thread pool pays off when there are many short work items.

> [!NOTE]
> #### Stage 3
> {{< filetree dir="labs/w08.concurrency/Fractals.03" >}}

### Stage 4: Load Balancing

The program now runs on all logical processors, but the speedup is still far from `N`. Look at the image again: the black pixels, which take `maxIterations` iterations each, are all in the middle rows of the image. The top and bottom strips contain almost only white pixels, which escape after a few iterations. The threads computing them finish almost immediately and then sit idle, while the few threads that got the middle strips do nearly all the work. The total time is the time of the **slowest** thread.

> [!IMPORTANT]
> #### Static partitioning and load imbalance
>
> Dividing the work into equal parts before starting (**static partitioning**) is efficient only when every part costs the same. When the cost varies – as with the rows of the Mandelbrot set – some workers finish early and wait for the others. There are two remedies:
> - **Interleaving**: give each worker a mix of cheap and expensive items, e.g. thread `t` processes rows `t`, `t + N`, `t + 2N`, ... Every thread then gets rows from the whole image, so all threads do a similar amount of work.
> - **Dynamic partitioning**: split the work into many small pieces and let idle workers take the next piece as soon as they finish the previous one. This is what `Parallel.For` does.

> [!IMPORTANT]
> #### `Parallel.For`
>
> `Parallel.For(from, to, body)` runs `body(i)` for every `i` from `from` (inclusive) to `to` (exclusive), on several thread pool threads in parallel, and returns when all iterations are complete. The calling thread also takes part in the work:
> ```csharp
> Parallel.For(0, 100, i => Console.WriteLine($"{i} on thread {Environment.CurrentManagedThreadId}"));
> ```
> The iterations are divided between the threads dynamically, and their order is unspecified. The body must therefore be safe to run in parallel for different `i` – here, each iteration writes to a different row.

Create two new generators:

1. `ParallelGenerator` (`Generators/ParallelGenerator.cs`) – computes the rows with a single `Parallel.For` over `0..height`, calling `PopulateRow` for each row.
2. `InterleavedThreadGenerator` (`Generators/InterleavedThreadGenerator.cs`) – creates `N = Environment.ProcessorCount` threads like `MultiThreadGenerator`, but thread `t` processes rows `y = t, t + N, t + 2N, ...` while `y < height`.

Add both generators to `Program.cs` and run the program:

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

All five images should be identical. Run the program a few times – the times vary between runs, especially for the fast generators. Then fill in the table with your results (you can also try other sizes and numbers of iterations):

| Generator                    | Time [ms] | Speedup |
|------------------------------|-----------|---------|
| `SingleThreadGenerator`      |           | 1.00x   |
| `MultiThreadGenerator`       |           |         |
| `TasksGenerator`             |           |         |
| `ParallelGenerator`          |           |         |
| `InterleavedThreadGenerator` |           |         |

Answer the following questions:

1. Why is `InterleavedThreadGenerator` several times faster than `MultiThreadGenerator`, even though both use the same number of threads and compute the same pixels?
2. Why do `ParallelGenerator` and `InterleavedThreadGenerator` still not reach a speedup equal to the number of logical processors? (Hint: logical processors are not the same as physical cores, the threads compete for shared resources such as memory and caches, and the total time is still the time of the slowest worker.)
3. Would interleaving still help if all pixels took the same time to compute?

> [!TIP]
> `Parallel.For` is usually the best choice for loops over independent CPU-bound items: it balances the load automatically, reuses thread pool threads and adapts to the number of processors. Write threads by hand only when you need full control over them.

> [!NOTE]
> #### Stage 4
> {{< filetree dir="labs/w08.concurrency/Fractals.04" >}}

## Task 2 - RayTracer: a Responsive Desktop Application

In Workshop 3, you wrote a path tracer that printed the image to the console. Rendering took a while, but nobody minded – the console just waited. In this task, we will put the same ray tracer into a desktop window made with [Avalonia](https://avaloniaui.net/), and turn the frozen application into a responsive one: the image will appear progressively, the rendering can be canceled at any time, and all processor cores will take part in the computation.

```bash
dotnet run      # starts the application window
```

### Stage 1: The Frozen Window

Download the starter code (*Stage 1* below). It is a solution with a single Avalonia application project:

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

The `Tracing` directory contains the final code of Workshop 3 (`Raytracer.05`, in the namespace `RayTracer.Tracing`) with a few additions:

1. `Metal` – a material reflecting rays like a mirror. The `Fuzz` parameter (`0` – a perfect mirror, `1` – very blurry) perturbs the reflected ray by a random vector, which gives the look of brushed metal. It uses the new method `Vector3.Reflect(v, n)`, which reflects the vector `v` across a surface with the unit normal `n`.
2. `Scenes` – `Scenes.Default()` builds the scene shown in this tutorial, and `Scenes.DefaultCamera()` creates a camera rendering a 640x360 image with `100` samples per pixel and at most `10` bounces.
3. `Camera.ImageHeight` – a read-only property with the height of the image.

The window (`MainWindow.axaml`) contains the buttons `RenderButton` and `CancelButton`, the progress bar `RenderProgress`, the text `ProgressText`, and the image control `RenderImage`. Thanks to the `x:Name` attributes, the controls are available as fields in `MainWindow.axaml.cs`, and the `Click` attributes connect the buttons to the methods `RenderButton_Click` and `CancelButton_Click`. The helper method `ShowImage(Image image)` displays a rendered image in the window (it uses `ImageExtensions.CopyTo`, which also applies gamma correction).

> [!TIP]
> The class `RayTracer.Tracing.Image` has the same name as the Avalonia control `Avalonia.Controls.Image`. `MainWindow.axaml.cs` resolves the conflict with a **using alias**: `using Image = RayTracer.Tracing.Image;`.

Run the application and click **Render**. Then try to move, resize or close the window while the image is being rendered.

The window freezes until the rendering ends – it is not even redrawn. Like most user interface frameworks, Avalonia processes everything that happens in the window – clicks, keyboard input, redrawing – on a single **UI thread**, which runs a loop taking events from a queue and handling them one by one. `RenderButton_Click` is called by this loop, so as long as it renders the image, the loop handles no other events.

> [!NOTE]
> #### Stage 1
> {{< filetree dir="labs/w08.concurrency/RayTracer.01" >}}

### Stage 2: Rendering in the Background

The rendering itself has nothing to do with the window, so we will move it to a thread pool thread and let the UI thread handle events in the meantime.

> [!IMPORTANT]
> #### The UI thread and `await`
>
> Controls may be accessed **only** from the UI thread. Changing `ProgressText.Text` from another thread throws an `InvalidOperationException`.
>
> To make this easy, the UI thread has a `SynchronizationContext` – an object that can schedule code to run on the UI thread. When `await` suspends a method running on the UI thread, it captures this context, and the rest of the method resumes **on the UI thread** again. So in an event handler:
> ```csharp
> Image image = await Task.Run(() => camera.Render(world)); // Render runs on a thread pool thread
> ShowImage(image);                                         // back on the UI thread - controls are accessible
> ```
> The code inside `Task.Run` runs on a thread pool thread, so it must not touch any controls.

> [!IMPORTANT]
> #### `async void` event handlers
>
> The signature of an event handler is fixed: it returns `void`. To use `await` in a handler, mark it as `async void`. This is the only place where `async void` should be used – nobody can await such a method, and an exception escaping from it cannot be caught by the caller and usually crashes the application. Therefore, always handle exceptions inside an `async void` handler.

Modify `RenderButton_Click` in `MainWindow.axaml.cs`:

1. Mark the method as `async void`.
2. At the beginning, disable `RenderButton` (`IsEnabled = false`), so the rendering cannot be started twice at the same time.
3. Render the image on the thread pool: `Image image = await Task.Run(() => camera.Render(world));`.
4. Wrap the body in `try`/`catch`/`finally`: in `catch (Exception ex)`, show the message of the exception in `ProgressText`; in `finally`, enable `RenderButton` again.

Run the application. The window can now be moved and resized during the rendering, but we see nothing until the whole image is ready.

> [!NOTE]
> #### Stage 2
> {{< filetree dir="labs/w08.concurrency/RayTracer.02" >}}

### Stage 3: Progressive Rendering

`Camera.Render` computes all `100` samples of the first pixel, then all samples of the second pixel, and so on. We will change the order: in each **pass**, we will add one sample to every pixel. After every pass, we can show the average of the samples collected so far – a noisy image appears after the first pass and becomes smoother with every next one.

> [!IMPORTANT]
> #### Reporting progress: `IProgress<T>`
>
> The interface `IProgress<T>` has a single method `Report(T value)`. Its standard implementation `Progress<T>` takes a callback in its constructor and **captures the `SynchronizationContext` of the thread on which it is created**. `Report`, called on any thread, schedules the callback on that context and returns immediately:
> ```csharp
> // Created on the UI thread - the callback will run on the UI thread
> var progress = new Progress<int>(percent => RenderProgress.Value = percent);
>
> await Task.Run(() => DoWork(progress)); // DoWork calls progress.Report(...) on a thread pool thread
> ```
> The worker does not know anything about the window – it only reports values. Always create `Progress<T>` on the UI thread, before starting the background work.

#### The RenderUpdate Record

In the `Tracing` directory, create a file `RenderUpdate.cs` with a record describing a single update:

```csharp
public record RenderUpdate(Image Image, int Samples, int TotalSamples);
```

`Image` is the image averaged over the samples taken so far, `Samples` is the number of completed passes, and `TotalSamples` is the total number of passes (`SamplesPerPixel`).

#### Progressive Rendering in the Camera

In `Camera.cs`:

1. Extract the computation of a random ray through pixel `(i, j)` from `Render` to a private method `Ray GetRay(int i, int j)`, and use it in `Render`.
2. Add a private method `Image Average(Vector3[,] sum, int samples)`, which creates a new `Image` with every pixel equal to `sum[i, j] / samples`.
3. Add a public method `Image RenderProgressive(IHittable world, IProgress<RenderUpdate>? progress = null)`:
   - Create an array `Vector3[,] sum` of the size of the image.
   - In a loop over passes `sample = 1 ... SamplesPerPixel`, add one sample to every pixel: `sum[i, j] += RayColor(GetRay(i, j), MaxDepth, world)`.
   - After every pass, report the progress: `progress?.Report(new RenderUpdate(Average(sum, sample), sample, SamplesPerPixel))`.
   - Return `Average(sum, SamplesPerPixel)`.

> [!WARNING]
> Report a **new** `Image` object in every update – that is why `Average` creates one. The callback runs later on the UI thread, while the worker already computes the next pass. If both threads used the same array, the UI thread would read data that is being modified at the same time.

#### Showing the Progress

In `RenderButton_Click`:

1. Before starting the rendering, set `RenderProgress.Value` to `0`.
2. Create a `Progress<RenderUpdate>` whose callback shows `update.Image` with `ShowImage`, sets `RenderProgress.Value` to the percentage of completed passes and shows the text `Rendering: 7/100 samples per pixel` in `ProgressText`.
3. Call `camera.RenderProgressive(world, progress)` instead of `camera.Render(world)` inside `Task.Run`.
4. After the rendering, set `RenderProgress.Value` to `100` and show the total time.

> [!NOTE]
> #### Stage 3
> ![Stage 3]({{< relurl "/labs/w08.concurrency/RayTracer.03/image.png" >}})
> {{< filetree dir="labs/w08.concurrency/RayTracer.03" >}}

### Stage 4: Cancellation

Rendering an image with many samples can take a long time, so the user should be able to stop it. A thread cannot be safely stopped from the outside – it could be interrupted in the middle of modifying some data. Instead, .NET uses **cooperative cancellation**: we ask the operation to stop, and the operation checks from time to time whether it has been asked to.

> [!IMPORTANT]
> #### `CancellationTokenSource` and `CancellationToken`
>
> A `CancellationTokenSource` is owned by the code that wants to cancel the operation; its method `Cancel()` requests cancellation. Its property `Token` returns a `CancellationToken` – a lightweight value passed to the operation, which can only check whether cancellation was requested:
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
> By convention, a canceled operation throws `OperationCanceledException`, so `await` on it throws this exception as well. Most asynchronous methods in .NET take a `CancellationToken` as their last parameter. A `CancellationTokenSource` should be disposed when it is no longer needed.

Add cancellation to the application:

1. Add a parameter `CancellationToken cancellationToken = default` to `RenderProgressive`. At the beginning of every row, call `cancellationToken.ThrowIfCancellationRequested()`. Checking once per row is cheap, and the rendering stops at most a row later.
2. In `MainWindow`, add a field `CancellationTokenSource? _cts`.
3. In `RenderButton_Click`:
   - Create a new source with `using var cts = new CancellationTokenSource();` and store it in `_cts`.
   - Enable `CancelButton` when the rendering starts and disable it in `finally`, where you also set `_cts` back to `null`.
   - Pass `cts.Token` both to `RenderProgressive` and as the second argument of `Task.Run`.
   - Before the general `catch`, add `catch (OperationCanceledException)`, which shows `Rendering canceled.` in `ProgressText`.
4. In `CancelButton_Click`, call `_cts?.Cancel()`.
5. Override `OnClosing(WindowClosingEventArgs e)` to cancel the rendering when the window is closed (call `base.OnClosing(e)` at the end).

Run the application, start the rendering and cancel it. The last progressive image stays in the window.

> [!NOTE]
> #### Stage 4
> {{< filetree dir="labs/w08.concurrency/RayTracer.04" >}}

### Stage 5: Parallel Rendering and Shared State

The window is responsive, but the rendering still uses a single core. The rows of the image are independent, so in every pass we can compute them in parallel – just as in Task 1.

#### Parallel Passes

In `RenderProgressive`, replace the loop over rows with `Parallel.For(0, _imageHeight, options, j => { ... })`, where `options` is a `ParallelOptions` object with the cancellation token:

```csharp
var options = new ParallelOptions { CancellationToken = cancellationToken };
```

Remove the call to `ThrowIfCancellationRequested` from the loop – `Parallel.For` checks the token itself before starting new iterations and throws `OperationCanceledException` when it is canceled.

> [!WARNING]
> Always pass the token to `Parallel.For` through `ParallelOptions`. Exceptions thrown inside the body of a parallel loop are collected and rethrown together as an `AggregateException`. Only when the loop knows the token does it turn cancellation into a single `OperationCanceledException` – otherwise our `catch (OperationCanceledException)` would not catch it.

Before you run the code, check that it is safe to run in parallel:

- Each iteration writes only to its own row of `sum`, so no two threads write to the same element.
- The scene, the materials and the camera are only read during the rendering.
- The random numbers come from `Random.Shared` (see `Vector3.RandomInUnitSphere` and `GetRay`), which is safe to use from many threads. An ordinary `new Random()` object is **not** thread-safe – using a single instance from many threads can break its internal state.

Run the application and compare the rendering time with the previous stage.

#### Counting the Samples

Let's add a statistic: the total number of samples taken by the camera. In `Camera`, add a field `private long _samplesTaken;` and a property `public long SamplesTaken => _samplesTaken;`. In the inner loop of `RenderProgressive`, increment the counter after every sample:

```csharp
sum[i, j] += RayColor(GetRay(i, j), MaxDepth, world);
_samplesTaken++;
```

After the rendering, show the number of samples in `ProgressText`, next to the expected number `image.Width * image.Height * camera.SamplesPerPixel`. Run the application:

```text
Done in 1.4 s. Samples taken: 14,476,918 (expected 23,040,000).
```

More than a third of the samples were "lost" – even though every one of them was computed.

> [!IMPORTANT]
> #### Race conditions
>
> `_samplesTaken++` looks like a single operation, but it consists of three steps: **read** the value from memory, **add** one, **write** the result back. When two threads execute it at the same time, both can read the same value (say `100`), both compute `101` and both write `101` – one increment is lost. A situation where the result depends on the timing of threads is called a **race condition**. Races are hard to find: the code works correctly most of the time, and the bug appears randomly, more often on computers with more cores.

There are two ways to fix it:

> [!IMPORTANT]
> #### `lock` and `Interlocked`
>
> The `lock` statement makes a block of code a **critical section** – only one thread at a time can execute it, the others wait. Since .NET 9, a dedicated `System.Threading.Lock` object is the recommended thing to lock on:
> ```csharp
> private readonly Lock _lock = new();
>
> lock (_lock)
> {
>     _samplesTaken++;
> }
> ```
> For simple operations on a single variable, the `Interlocked` class provides **atomic** operations implemented directly by the processor: `Interlocked.Increment(ref x)`, `Interlocked.Add(ref x, n)`, `Interlocked.Exchange`, `Interlocked.CompareExchange`. They are much cheaper than a lock. On 32-bit platforms, even reading a `long` is not atomic – `Interlocked.Read(ref x)` guarantees an atomic read on every platform.

1. *(Optional, if you have time)* Fix the counter with a `lock` and run the application. The number of samples is now correct, but check the time:
   ```text
   Done in 7.0 s. Samples taken: 23,040,000 (expected 23,040,000).
   ```
   The parallel rendering is now **slower than the single-threaded one** from Stage 4. All threads compete for the same lock 23 million times, and most of the time they wait for each other instead of computing.
2. Synchronization is expensive, so do it as rarely as possible. Remove the lock and the increment from the inner loop. Instead, after computing a whole row, add the number of its samples at once: `Interlocked.Add(ref _samplesTaken, _imageWidth)`. In the property, read the value with `Interlocked.Read(ref _samplesTaken)`.

```text
Done in 1.2 s. Samples taken: 23,040,000 (expected 23,040,000).
```

> [!NOTE]
> #### Stage 5
> ![Stage 5]({{< relurl "/labs/w08.concurrency/RayTracer.05/image.png" >}})
> {{< filetree dir="labs/w08.concurrency/RayTracer.05" >}}

### Next Steps and Further Enhancements

- **Thread-local accumulators:** `Parallel.For` has an overload with `localInit` and `localFinally` delegates, which gives every worker thread its own local state (e.g. its own counter) and combines the results only once per thread at the end.
- **Smarter progress:** reporting a full image after every pass costs time. Report at most a few updates per second (e.g. measure the time with a `Stopwatch`), or report only the rows that changed.
- **Tiles instead of rows:** split the image into square tiles and render them in parallel. In Workshop 9, we will send such tiles over the network to other computers.
- **More materials:** add a dielectric (glass) material using Snell's law and Schlick's approximation from [Ray Tracing in One Weekend](https://raytracing.github.io/books/RayTracingInOneWeekend.html).
- **Concurrent asynchronous I/O:** `Task.WhenAll`, `Task.WhenEach` and `Parallel.ForEachAsync` run many I/O operations (e.g. HTTP requests or file reads) concurrently, with a limit on how many run at once.

## Example Tasks

Complete an example task from previous years. If you are able to finish it within 90 minutes, you are well-prepared for class.

- [Task 1: Conway's Game of Life (Parallelism, Async UI & Cancellation)]({{< ref "/labs/08.concurrency/example1" >}})
