---
title: "Concurrency"
weight: 80
---

## Tutorial 8: Concurrency

The scope of this laboratory covers concurrent and parallel programming in .NET: threads (`Thread`) and the thread pool, tasks (`Task.Run`, `Task.WaitAll`), data parallelism (`Parallel.For`), asynchronous programming (`async`/`await`), responsive user interfaces (`SynchronizationContext`, `IProgress<T>`), cooperative cancellation (`CancellationToken`), and protecting shared state (`lock`, `Interlocked`).

So far, all our programs have run on a single thread. A single thread uses only one processor core, and in an application with a window, a busy thread cannot react to the user. Two notions will help us:

- **Parallelism** – several computations run at literally the same moment, on different cores. We will use it to compute faster (Task 1).
- **Concurrency** – several operations are in progress at the same time, even if they only take turns. We will use it to keep a desktop application responsive while it computes (Task 2).

More details can be found in the lectures: [Threads]({{< ref "/lectures/09.concurrency/threads" >}}), [Tasks]({{< ref "/lectures/09.concurrency/tasks" >}}), [Asynchronous Programming]({{< ref "/lectures/09.concurrency/asynchronous-programming" >}}), [Synchronization Context]({{< ref "/lectures/09.concurrency/synchronization-context" >}}), [Asynchronous Sequences]({{< ref "/lectures/09.concurrency/asynchronous-streams" >}}), [Parallel]({{< ref "/lectures/09.concurrency/parallel" >}}) and [Exclusive Locking]({{< ref "/lectures/12.synchronization/exclusive-locking" >}}).

### Asynchronous Methods: `async` and `await`

Many operations spend most of their time **waiting** – for a file, for the network, or for a computation on another thread. Methods performing them return a `Task` (or a `Task<T>`, when they produce a result): an object representing an operation that completes in the future. By convention, their names end with `Async`.

The `await` operator waits for a task **without blocking the thread**. If the task is not complete yet, the method is suspended and the thread is free to do other work. When the task completes, the method continues after the `await`:

```csharp
async Task<int> CountLinesAsync(string path)
{
    string[] lines = await File.ReadAllLinesAsync(path); // the thread is free while the file is read
    return lines.Length;
}

int count = await CountLinesAsync("data.txt");
```

- A method using `await` must be marked `async`. It usually returns `Task` or `Task<T>` (an asynchronous iterator returns `IAsyncEnumerable<T>`, see below); `void` is allowed only for event handlers. The `async` keyword does not create any thread.
- An exception thrown in an `async` method is stored in its task and rethrown by `await`.
- `await Task.Delay(milliseconds, token)` waits without blocking a thread – the asynchronous counterpart of `Thread.Sleep`.
- `await Task.WhenAll(first, second)` waits for several tasks at once, so their waiting times overlap.

> [!WARNING]
> Do not block on tasks with `.Result` or `.Wait()` in code that can use `await`. In an application with a window, it can cause a **deadlock**: the blocked UI thread waits for the task, and the task waits for the UI thread to continue after its own `await`.

### Asynchronous Streams: `IAsyncEnumerable<T>`

The tasks below do not use asynchronous streams, but the example task does. When producing each element of a sequence requires waiting, return `IAsyncEnumerable<T>`. Such an iterator can use both `await` and `yield return`, and its consumer iterates with `await foreach`:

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

`[EnumeratorCancellation]` (namespace `System.Runtime.CompilerServices`) lets the consumer pass a token with `ReadLinesAsync(path).WithCancellation(token)`. Cancellation tokens are introduced in Task 2.

## Task 1 - Mandelbrot: Benchmarking Parallelism

We will generate an image of the [Mandelbrot set](https://en.wikipedia.org/wiki/Mandelbrot_set) in several ways – on one thread, on many threads, with tasks and with `Parallel.For` – and compare their times.

For every pixel, the program takes the complex number `c` corresponding to its position and iterates `z = z² + c` starting from `z = 0`. Points whose `|z|` exceeds `2` escape: they are drawn lighter the faster they escape. Points of the set never escape – the loop runs all `maxIterations` times for them, and they are drawn black. Almost all the computation happens in these black pixels.

```bash
dotnet run -c Release # default: 10000 iterations, 1500x1500 pixels
dotnet run -c Release -- 5000 1000 1000 # maxIterations width height
```

> [!WARNING]
> Always measure performance in the **Release** configuration (`dotnet run -c Release`, or switch from *Debug* to *Release* in your IDE). Debug builds turn off most optimizations, so their times say little about the real performance of the code.

### Stage 1: The Baseline

Download the starter code below and run it. The project contains:

- `Bitmap.cs` – a small image class: `SetPixel(x, y, r, g, b)` writes a pixel and `Save(path)` writes a BMP file. Each pixel has its own bytes, so different threads may write different pixels at the same time.
- `Generators/MandelbrotSetGenerator.cs` – the abstract base class of all generators:
  - `TimeSpan Generate(int width, int height, string directory = ".")` creates the image, calls `PopulateImage`, saves the image as `{Name}.bmp` and returns the time of `PopulateImage` only;
  - `protected abstract void PopulateImage(Bitmap image)` fills all pixels – **each generator implements it differently**;
  - `protected void PopulateRow(Bitmap image, int y)` computes one row. Different rows can be computed at the same time.
- `Generators/SingleThreadGenerator.cs` – the baseline: a loop over all rows.
- `MultiThreadGenerator`, `TasksGenerator`, `InterleavedThreadGenerator` and `ParallelGenerator` – the generators you will implement. For now, their `PopulateImage` throws `NotImplementedException`.
- `Program.cs` – runs all generators and prints their times and the **speedup** (the time of the baseline divided by the time of the generator).

```text
Mandelbrot set 1500x1500, 10000 iterations, 24 logical processors

Generator                     Time [ms]  Speedup
------------------------------------------------
SingleThreadGenerator              4400    1.00x
MultiThreadGenerator         not implemented yet
TasksGenerator               not implemented yet
InterleavedThreadGenerator   not implemented yet
ParallelGenerator            not implemented yet
```

Your times will differ – they depend on your processor. The program saves `SingleThreadGenerator.bmp`:

<div style="text-align: center;">
  <img src="{{< relurl "/labs/w08.concurrency/mandelbrotset.png" >}}" width="400px" alt="Mandelbrot set" />
</div>

> [!NOTE]
> #### Stage 1
> {{< filetree dir="labs/w08.concurrency/Fractals.01" >}}

### Stage 2: Threads

`SingleThreadGenerator` uses one of the `Environment.ProcessorCount` logical processors. We will split the image into `N` horizontal strips and compute each strip on its own thread.

> [!IMPORTANT]
> #### `Thread`: `Start` and `Join`
>
> A `Thread` runs a delegate on a new operating system thread. The thread starts after `Start()`; `Join()` blocks until it finishes:
> ```csharp
> var thread = new Thread(() => Console.WriteLine("Hello from another thread"));
> thread.Start();
> thread.Join();
> ```
> To run `N` threads in parallel, start all of them first and only then join them. Calling `Join()` right after `Start()` would run the threads one after another.

> [!IMPORTANT]
> #### Capturing loop variables
>
> A lambda captures **variables**, not their values. A `for` loop has a single counter variable, so a thread started in the loop may see the counter already changed by later iterations:
> ```csharp
> for (var t = 0; t < threadCount; t++)
> {
>     threads[t] = new Thread(() => Work(t)); // BUG: t may already be 1, 2, ... or threadCount
>     threads[t].Start();
> }
> ```
> A variable declared inside the loop body is a new variable in every iteration, so copy the values you need to such variables: `var startRow = t * rowsPerThread;`. (The variable of a `foreach` loop is also new in every iteration.)

Implement `PopulateImage` in `MultiThreadGenerator`:

1. Let `N = Environment.ProcessorCount` and `rowsPerThread = height / N`.
2. Thread `t` computes the rows from `startRow = t * rowsPerThread` to `endRow = startRow + rowsPerThread` (exclusive). The last thread also takes the remaining rows: its `endRow` is `height`.
3. Start all threads, then `Join()` all of them.

The threads write to different rows, so they need no synchronization.

```text
Generator                     Time [ms]  Speedup
------------------------------------------------
SingleThreadGenerator              4595    1.00x
MultiThreadGenerator               1010    4.55x
...
```

Check that `MultiThreadGenerator.bmp` looks the same as `SingleThreadGenerator.bmp`.

> [!NOTE]
> #### Stage 2
> {{< filetree dir="labs/w08.concurrency/Fractals.02" >}}

### Stage 3: Tasks

Creating an operating system thread is expensive – each one gets its own stack and must be set up and torn down by the system. The **thread pool** keeps a set of threads that are reused for many short work items.

> [!IMPORTANT]
> #### `Task.Run` and `Task.WaitAll`
>
> `Task.Run` queues a delegate to the thread pool and returns a `Task` representing it. `Task.WaitAll` blocks until all given tasks complete:
> ```csharp
> var tasks = new Task[3];
> for (var i = 0; i < tasks.Length; i++)
> {
>     var id = i;
>     tasks[i] = Task.Run(() => Console.WriteLine($"Task {id} on thread {Environment.CurrentManagedThreadId}"));
> }
> Task.WaitAll(tasks);
> ```
> If a task throws an exception, `Task.WaitAll` rethrows it wrapped in an `AggregateException`. An unhandled exception in a `Thread` terminates the whole process.

Implement `PopulateImage` in `TasksGenerator`: the same strips as in `MultiThreadGenerator`, but each strip runs in `Task.Run`, and the method waits with `Task.WaitAll`.

```text
Generator                     Time [ms]  Speedup
------------------------------------------------
SingleThreadGenerator              4743    1.00x
MultiThreadGenerator               1138    4.17x
TasksGenerator                      982    4.83x
...
```

The times are similar: both generators create only `N` long work items, so the cost of creating `N` threads does not matter. The thread pool pays off when there are many short items.

> [!NOTE]
> #### Stage 3
> {{< filetree dir="labs/w08.concurrency/Fractals.03" >}}

### Stage 4: Load Balancing

We use all logical processors, yet the speedup is far below `N`. Look at the image: the expensive black pixels are all in the middle rows. The threads with the top and bottom strips finish almost immediately and then sit idle, while the threads with the middle strips do nearly all the work. The total time is the time of the **slowest** thread.

> [!IMPORTANT]
> #### Static and dynamic partitioning
>
> Splitting the work into equal parts in advance (**static partitioning**) works well only when all parts cost the same. Otherwise, there are two remedies:
> - **Interleaving** – thread `t` takes rows `t`, `t + N`, `t + 2N`, ..., so every thread gets a mix of cheap and expensive rows.
> - **Dynamic partitioning** – the work is split into many small pieces, and a thread that finishes its piece takes the next one. This is what `Parallel.For` does.

> [!IMPORTANT]
> #### `Parallel.For`
>
> `Parallel.For(from, to, body)` calls `body(i)` for every `i` from `from` (inclusive) to `to` (exclusive) on several thread pool threads, and returns when all iterations are done:
> ```csharp
> Parallel.For(0, 100, i => Console.WriteLine($"{i} on thread {Environment.CurrentManagedThreadId}"));
> ```
> The order of the iterations is unspecified, so the body must be safe to run in parallel for different `i`.

Implement `PopulateImage` in:

1. `InterleavedThreadGenerator` – `N` threads as in `MultiThreadGenerator`, but thread `t` computes the rows `y = t, t + N, t + 2N, ...` while `y < height`.
2. `ParallelGenerator` – a single `Parallel.For` over the rows, calling `PopulateRow`.

```text
Generator                     Time [ms]  Speedup
------------------------------------------------
SingleThreadGenerator              4450    1.00x
MultiThreadGenerator               1000    4.45x
TasksGenerator                      987    4.51x
InterleavedThreadGenerator          424   10.50x
ParallelGenerator                   399   11.16x
```

With the same number of threads, interleaving is more than twice as fast as strips – only because the work is spread evenly. The speedup still does not reach the number of logical processors: two logical processors of one physical core share its execution units, and all threads share the memory and the caches.

> [!TIP]
> `Parallel.For` is usually the best choice for independent CPU-bound iterations: it balances the load, reuses pool threads and adapts to the number of processors. Create threads by hand only when you need full control over them.

> [!NOTE]
> #### Stage 4
> {{< filetree dir="labs/w08.concurrency/Fractals.04" >}}

## Task 2 - RayTracer: a Responsive Desktop Application

In Workshop 3, you wrote a path tracer that printed the image to the console. Now we will put it into a desktop window made with [Avalonia](https://avaloniaui.net/) and make the window responsive: the image will appear progressively, the rendering can be canceled, and all cores will take part in it.

```bash
dotnet run -c Release
```

Run it in the Release configuration, as in Task 1 – in Debug, a single rendering takes about ten times longer.

### Stage 1: The Frozen Window

Download the starter code below. It is an Avalonia application:

- `Tracing/` – the ray tracer from Workshop 3,
- `Views/MainWindow.axaml` – the layout of the window,
- `Views/MainWindow.axaml.cs` – the event handlers,
- `Views/ImageExtensions.cs` – copying an `Image` into an Avalonia bitmap,
- `App.axaml`, `Program.cs` – application startup.

`Tracing` contains the code of Workshop 3 (namespace `RayTracer.Tracing`) with a few additions:

- `Metal` – a mirror-like material; its `Fuzz` (`0`–`1`) blurs the reflection.
- `Scenes.Default()` and `Scenes.DefaultCamera()` – the scene of this tutorial and a camera rendering 640x360 pixels with `100` samples per pixel.
- `Camera.ImageHeight` – the height of the image.
- `RenderUpdate` and `Camera.RenderProgressive` – used from Stage 3 on; for now, `RenderProgressive` throws `NotImplementedException`.

The window has the buttons `RenderButton` and `CancelButton`, the progress bar `RenderProgress`, the text `ProgressText` and the image `RenderImage`. In `MainWindow.axaml.cs`, they are available as fields, `RenderButton_Click` and `CancelButton_Click` handle the clicks, and `ShowImage(Image image)` displays a rendered image.

> [!TIP]
> `RayTracer.Tracing.Image` has the same name as the Avalonia control `Avalonia.Controls.Image`. `MainWindow.axaml.cs` chooses ours with a **using alias**: `using Image = RayTracer.Tracing.Image;`.

Run the application, click **Render**, and try to move or resize the window during the rendering. The window stops responding until the image is ready: it is not redrawn and does not react to clicks.

Avalonia, like most UI frameworks, handles everything that happens in the window – clicks, keys, redrawing – on a single **UI thread**, which takes events from a queue one by one. `RenderButton_Click` runs on this thread, so while it renders, no other event is handled.

> [!NOTE]
> #### Stage 1
> {{< filetree dir="labs/w08.concurrency/RayTracer.01" >}}

### Stage 2: Rendering in the Background

We will move the rendering to a thread pool thread, so the UI thread can handle events in the meantime.

> [!IMPORTANT]
> #### The UI thread and `await`
>
> Controls may be used **only** on the UI thread – changing `ProgressText.Text` from another thread throws an `InvalidOperationException`. When `await` suspends a method running on the UI thread, it remembers the thread's `SynchronizationContext`, and the method later continues **on the UI thread** again:
> ```csharp
> Image image = await Task.Run(() => camera.Render(world)); // Render runs on a pool thread
> ShowImage(image); // back on the UI thread
> ```
> The code inside `Task.Run` must not touch any controls.

> [!IMPORTANT]
> #### `async void` event handlers
>
> An event handler must return `void`, so to use `await` in it, mark it `async void`. Use `async void` only for event handlers: nobody can await such a method, and an exception escaping from it usually crashes the application. Always catch exceptions inside it.

Modify `RenderButton_Click`:

1. Mark it `async void`.
2. Disable `RenderButton` at the beginning (`IsEnabled = false`), so the rendering cannot be started twice.
3. Render with `Image image = await Task.Run(() => camera.Render(world));`.
4. Wrap the body in `try`/`catch`/`finally`: show the message of an exception in `ProgressText`, and enable `RenderButton` again in `finally`.

The window now stays responsive, but nothing is visible until the whole image is ready.

> [!NOTE]
> #### Stage 2
> {{< filetree dir="labs/w08.concurrency/RayTracer.02" >}}

### Stage 3: Progressive Rendering

`Camera.Render` computes all `100` samples of the first pixel, then of the second pixel, and so on. We will render in **passes** instead: each pass adds one sample to every pixel. After each pass, we can show the average of the samples so far – a noisy image appears immediately and becomes smoother with every pass.

> [!IMPORTANT]
> #### Reporting progress: `IProgress<T>`
>
> `IProgress<T>` has a single method, `Report(T value)`. Its implementation `Progress<T>` takes a callback and **remembers the `SynchronizationContext` of the thread that creates it**. `Report`, called on any thread, schedules the callback on that context and returns immediately:
> ```csharp
> var progress = new Progress<int>(percent => RenderProgress.Value = percent); // created on the UI thread
> await Task.Run(() => DoWork(progress)); // DoWork calls progress.Report(...) on a pool thread
> ```

The whole cooperation of the two threads looks like this:

```mermaid
%%{init: {"fontFamily": "ui-monospace, SFMono-Regular, Consolas, liberation mono, Menlo, monospace"}}%%
sequenceDiagram
    participant UI as UI thread
    participant Pool as Thread pool
    UI->>Pool: Task.Run(RenderProgressive)
    Note over UI: free - handles clicks and redraws
    loop every pass
        Pool->>UI: progress.Report(update)
        Note over UI: callback: ShowImage, progress bar
    end
    Pool-->>UI: task completed - await continues
```

In `Camera.cs`:

1. Implement `GetRay(int i, int j)`: move the computation of a random ray through pixel `(i, j)` from `Render` into it, and call it in `Render`.
2. Implement `Average(Vector3[,] sum, int samples)`, returning a **new** `Image` with every pixel equal to `sum[i, j] / samples`.
3. Implement `RenderProgressive` (ignore `cancellationToken` for now):
   - Create `Vector3[,] sum` of the size of the image.
   - For each pass `sample = 1 ... SamplesPerPixel`, add one sample to every pixel: `sum[i, j] += RayColor(GetRay(i, j), MaxDepth, world)`.
   - After each pass, call `progress?.Report(new RenderUpdate(Average(sum, sample), sample, SamplesPerPixel))`.
   - Return `Average(sum, SamplesPerPixel)`.

> [!WARNING]
> The callback runs later, on the UI thread, while the worker already computes the next pass. That is why every update carries a **new** `Image`: if both threads used the same array, the UI thread would read data that is being modified.

In `RenderButton_Click`:

1. At the start of the rendering, set `RenderProgress.Value` to `0`.
2. Create a `Progress<RenderUpdate>` whose callback calls `ShowImage(update.Image)`, sets `RenderProgress.Value` to the percentage of done passes, and sets `ProgressText` to `Rendering: 7/100 samples per pixel`.
3. Call `camera.RenderProgressive(world, progress)` instead of `camera.Render(world)`.
4. After the rendering, set `RenderProgress.Value` to `100` and show the total time.

> [!NOTE]
> #### Stage 3
> ![Stage 3]({{< relurl "/labs/w08.concurrency/RayTracer.03/image.png" >}})
> {{< filetree dir="labs/w08.concurrency/RayTracer.03" >}}

### Stage 4: Cancellation

A thread cannot be safely stopped from the outside – it could be interrupted in the middle of modifying data. .NET uses **cooperative cancellation** instead: we ask the operation to stop, and the operation checks from time to time whether it was asked.

> [!IMPORTANT]
> #### `CancellationTokenSource` and `CancellationToken`
>
> The code that wants to cancel owns a `CancellationTokenSource` and calls its `Cancel()`. The operation receives its `Token` – a `CancellationToken`, which can only check whether cancellation was requested:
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
>
> cts.Cancel(); // e.g. in a button handler
> ```
> A canceled operation throws `OperationCanceledException`, and `await` rethrows it. Most asynchronous .NET methods take a `CancellationToken` as their last parameter.

1. In `RenderProgressive`, call `cancellationToken.ThrowIfCancellationRequested()` at the beginning of every row.
2. In `MainWindow`, add a field `CancellationTokenSource? _cts`.
3. In `RenderButton_Click`:
   - create the source with `using var cts = new CancellationTokenSource();` and store it in `_cts`;
   - enable `CancelButton` when the rendering starts;
   - pass `cts.Token` to `RenderProgressive` and as the second argument of `Task.Run`;
   - add `catch (OperationCanceledException)` (before the general `catch`), showing `Rendering canceled.`;
   - in `finally`, set `_cts` to `null` and disable `CancelButton`.
4. In `CancelButton_Click`, call `_cts?.Cancel()`.
5. Override `OnClosing(WindowClosingEventArgs e)`: cancel the rendering, then call `base.OnClosing(e)`.

Start a rendering and cancel it – the last progressive image stays in the window.

> [!NOTE]
> #### Stage 4
> {{< filetree dir="labs/w08.concurrency/RayTracer.04" >}}

### Stage 5: Parallel Rendering and Shared State

The rendering still uses one core. The rows of a pass are independent, so we can compute them in parallel, as in Task 1.

#### Parallel Passes

In `RenderProgressive`, replace the loop over rows with `Parallel.For(0, _imageHeight, options, j => { ... })`, where:

```csharp
var options = new ParallelOptions { CancellationToken = cancellationToken };
```

Remove `ThrowIfCancellationRequested` from the loop – `Parallel.For` checks the token itself and throws `OperationCanceledException` when it is canceled.

> [!WARNING]
> Pass the token through `ParallelOptions`. Exceptions thrown in the body of a parallel loop are collected into an `AggregateException`. Only a loop that knows the token turns its cancellation into a plain `OperationCanceledException`, which our `catch` expects.

The loop is safe to run in parallel:

- each iteration writes only to its own row of `sum`;
- the scene, the materials and the camera are only read;
- random numbers come from `Random.Shared`, which is thread-safe. A single `new Random()` used by many threads is **not** – its internal state can get corrupted.

The rendering is now several times faster.

#### Counting the Samples

Let's count the samples taken by the camera. In `Camera`, add a field `private long _samplesTaken;` and a property `public long SamplesTaken => _samplesTaken;`. Increment the counter after every sample:

```csharp
sum[i, j] += RayColor(GetRay(i, j), MaxDepth, world);
_samplesTaken++;
```

After the rendering, show the count in `ProgressText`, next to the expected `image.Width * image.Height * camera.SamplesPerPixel`:

```text
Done in 0.9 s. Samples taken: 14,476,918 (expected 23,040,000).
```

In our run, more than a third of the samples are missing, although all of them were computed.

> [!IMPORTANT]
> #### Race conditions
>
> `_samplesTaken++` is three steps: **read** the value, **add** one, **write** it back. Two threads can both read `100` and both write `101` – one increment is lost. When the result depends on the timing of threads, we have a **race condition**. Races are hard to find: the code usually works, and the bug shows up at random.

> [!IMPORTANT]
> #### `lock` and `Interlocked`
>
> `lock` makes a block of code a **critical section** – only one thread at a time can run it, others wait. Since .NET 9, the recommended lock object is `System.Threading.Lock`:
> ```csharp
> private readonly Lock _lock = new();
>
> lock (_lock)
> {
>     _samplesTaken++;
> }
> ```
> For simple operations on one variable, the `Interlocked` class provides **atomic** operations: `Interlocked.Increment(ref x)`, `Interlocked.Add(ref x, n)`, `Interlocked.CompareExchange(...)`. They are much cheaper than a lock. Reading a `long` is not atomic on 32-bit platforms; `Interlocked.Read(ref x)` is atomic everywhere.

1. Add the field `private readonly Lock _lock = new();` to `Camera`, protect the increment with `lock (_lock)` and run the application:
   ```text
   Done in 7.0 s. Samples taken: 23,040,000 (expected 23,040,000).
   ```
   The count is correct, but on our computer the parallel rendering is now **slower than the single-threaded one**: all threads fight for the same lock 23 million times.
2. Synchronize as rarely as possible. Remove the lock and the increment from the inner loop, and after each row add the whole row at once: `Interlocked.Add(ref _samplesTaken, _imageWidth)`. Read the property with `Interlocked.Read(ref _samplesTaken)`.
   ```text
   Done in 1.0 s. Samples taken: 23,040,000 (expected 23,040,000).
   ```

> [!NOTE]
> #### Stage 5
> ![Stage 5]({{< relurl "/labs/w08.concurrency/RayTracer.05/image.png" >}})
> {{< filetree dir="labs/w08.concurrency/RayTracer.05" >}}

## Example Tasks

Complete an example task from previous years. If you are able to finish it within 90 minutes, you are well-prepared for class.

- [Task 1: Conway's Game of Life (Parallelism, Async UI & Cancellation)]({{< ref "/labs/08.concurrency/example1" >}})
