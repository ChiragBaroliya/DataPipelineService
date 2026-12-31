using DataPipeline.SampleData;

if (args.Length is < 2 or > 3
    || !int.TryParse(args[1], out var rows) || rows < 0
    || !double.TryParse(args.ElementAtOrDefault(2) ?? "0", out var badPercent) || badPercent is < 0 or > 100)
{
    Console.Error.WriteLine("Usage: SampleData <output.csv> <rows> [bad-row percentage]");
    return 1;
}

var path = Path.GetFullPath(args[0]);
Directory.CreateDirectory(Path.GetDirectoryName(path)!);

int badRows;
await using (var writer = new StreamWriter(path))
    badRows = await SampleCsv.WriteAsync(writer, rows, badPercent);

Console.WriteLine($"Wrote {rows} rows ({badRows} bad) to {path}");
return 0;
