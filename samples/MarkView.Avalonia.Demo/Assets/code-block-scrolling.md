# Code blocks: scrolling

In **View options**, try turning on **Scroll long code lines horizontally**, **Short code blocks**, and **Code line numbers**. Leave **Wrap long code lines** off to see horizontal scrolling; turn it on to compare wrapping.

## Short block

```csharp
var answer = 42;
Console.WriteLine(answer);
```

## Long lines in different languages

```csharp
var result = await client.GetAsync(new Uri("https://api.example.test/v2/items?include=metadata&sort=created-descending&limit=250"));
```

```json
{"name":"MarkView.Avalonia","description":"A deliberately long JSON line that shows horizontal scrolling without changing the layout of the surrounding document","settings":{"wrap":false,"scrollCodeBlocksHorizontally":true,"showCodeBlockLineNumbers":true}}
```

```bash
dotnet test tests/MarkView.Avalonia.Tests --filter-class "*CodeBlock*" --logger "console;verbosity=normal"
```

## Long, wide block

```csharp
var records = await repository.ReadAsync(cancellationToken);
foreach (var record in records) { await destination.WriteAsync(record, cancellationToken); } // Keep this line long enough to scroll instead of wrapping.
foreach (var record in records) { await destination.WriteAsync(record, cancellationToken); } // Keep this line long enough to scroll instead of wrapping.
foreach (var record in records) { await destination.WriteAsync(record, cancellationToken); } // Keep this line long enough to scroll instead of wrapping.
foreach (var record in records) { await destination.WriteAsync(record, cancellationToken); } // Keep this line long enough to scroll instead of wrapping.
foreach (var record in records) { await destination.WriteAsync(record, cancellationToken); } // Keep this line long enough to scroll instead of wrapping.
foreach (var record in records) { await destination.WriteAsync(record, cancellationToken); } // Keep this line long enough to scroll instead of wrapping.
foreach (var record in records) { await destination.WriteAsync(record, cancellationToken); } // Keep this line long enough to scroll instead of wrapping.
foreach (var record in records) { await destination.WriteAsync(record, cancellationToken); } // Keep this line long enough to scroll instead of wrapping.
foreach (var record in records) { await destination.WriteAsync(record, cancellationToken); } // Keep this line long enough to scroll instead of wrapping.
foreach (var record in records) { await destination.WriteAsync(record, cancellationToken); } // Keep this line long enough to scroll instead of wrapping.
foreach (var record in records) { await destination.WriteAsync(record, cancellationToken); } // Keep this line long enough to scroll instead of wrapping.
foreach (var record in records) { await destination.WriteAsync(record, cancellationToken); } // Keep this line long enough to scroll instead of wrapping.
foreach (var record in records) { await destination.WriteAsync(record, cancellationToken); } // Keep this line long enough to scroll instead of wrapping.
foreach (var record in records) { await destination.WriteAsync(record, cancellationToken); } // Keep this line long enough to scroll instead of wrapping.
foreach (var record in records) { await destination.WriteAsync(record, cancellationToken); } // Keep this line long enough to scroll instead of wrapping.
foreach (var record in records) { await destination.WriteAsync(record, cancellationToken); } // Keep this line long enough to scroll instead of wrapping.
foreach (var record in records) { await destination.WriteAsync(record, cancellationToken); } // Keep this line long enough to scroll instead of wrapping.
foreach (var record in records) { await destination.WriteAsync(record, cancellationToken); } // Keep this line long enough to scroll instead of wrapping.
foreach (var record in records) { await destination.WriteAsync(record, cancellationToken); } // Keep this line long enough to scroll instead of wrapping.
foreach (var record in records) { await destination.WriteAsync(record, cancellationToken); } // Keep this line long enough to scroll instead of wrapping.
foreach (var record in records) { await destination.WriteAsync(record, cancellationToken); } // Keep this line long enough to scroll instead of wrapping.
foreach (var record in records) { await destination.WriteAsync(record, cancellationToken); } // Keep this line long enough to scroll instead of wrapping.
foreach (var record in records) { await destination.WriteAsync(record, cancellationToken); } // Keep this line long enough to scroll instead of wrapping.
foreach (var record in records) { await destination.WriteAsync(record, cancellationToken); } // Keep this line long enough to scroll instead of wrapping.
foreach (var record in records) { await destination.WriteAsync(record, cancellationToken); } // Keep this line long enough to scroll instead of wrapping.
foreach (var record in records) { await destination.WriteAsync(record, cancellationToken); } // Keep this line long enough to scroll instead of wrapping.
foreach (var record in records) { await destination.WriteAsync(record, cancellationToken); } // Keep this line long enough to scroll instead of wrapping.
foreach (var record in records) { await destination.WriteAsync(record, cancellationToken); } // Keep this line long enough to scroll instead of wrapping.
foreach (var record in records) { await destination.WriteAsync(record, cancellationToken); } // Keep this line long enough to scroll instead of wrapping.
foreach (var record in records) { await destination.WriteAsync(record, cancellationToken); } // Keep this line long enough to scroll instead of wrapping.
foreach (var record in records) { await destination.WriteAsync(record, cancellationToken); } // Keep this line long enough to scroll instead of wrapping.
foreach (var record in records) { await destination.WriteAsync(record, cancellationToken); } // Keep this line long enough to scroll instead of wrapping.
foreach (var record in records) { await destination.WriteAsync(record, cancellationToken); } // Keep this line long enough to scroll instead of wrapping.
foreach (var record in records) { await destination.WriteAsync(record, cancellationToken); } // Keep this line long enough to scroll instead of wrapping.
foreach (var record in records) { await destination.WriteAsync(record, cancellationToken); } // Keep this line long enough to scroll instead of wrapping.
foreach (var record in records) { await destination.WriteAsync(record, cancellationToken); } // Keep this line long enough to scroll instead of wrapping.
foreach (var record in records) { await destination.WriteAsync(record, cancellationToken); } // Keep this line long enough to scroll instead of wrapping.
foreach (var record in records) { await destination.WriteAsync(record, cancellationToken); } // Keep this line long enough to scroll instead of wrapping.
foreach (var record in records) { await destination.WriteAsync(record, cancellationToken); } // Keep this line long enough to scroll instead of wrapping.
foreach (var record in records) { await destination.WriteAsync(record, cancellationToken); } // Keep this line long enough to scroll instead of wrapping.
foreach (var record in records) { await destination.WriteAsync(record, cancellationToken); } // Keep this line long enough to scroll instead of wrapping.
foreach (var record in records) { await destination.WriteAsync(record, cancellationToken); } // Keep this line long enough to scroll instead of wrapping.
foreach (var record in records) { await destination.WriteAsync(record, cancellationToken); } // Keep this line long enough to scroll instead of wrapping.
foreach (var record in records) { await destination.WriteAsync(record, cancellationToken); } // Keep this line long enough to scroll instead of wrapping.
foreach (var record in records) { await destination.WriteAsync(record, cancellationToken); } // Keep this line long enough to scroll instead of wrapping.
foreach (var record in records) { await destination.WriteAsync(record, cancellationToken); } // Keep this line long enough to scroll instead of wrapping.
foreach (var record in records) { await destination.WriteAsync(record, cancellationToken); } // Keep this line long enough to scroll instead of wrapping.
foreach (var record in records) { await destination.WriteAsync(record, cancellationToken); } // Keep this line long enough to scroll instead of wrapping.
foreach (var record in records) { await destination.WriteAsync(record, cancellationToken); } // Keep this line long enough to scroll instead of wrapping.
```
