namespace TradeJournal.Core.Import;

/// <summary>Knows every format and picks the one that matches a file's header.</summary>
public sealed class ImporterRegistry
{
    public ImporterRegistry()
        : this([new BinanceFuturesImporter(), new BybitClosedPnlImporter(), new OkxPositionHistoryImporter(), new MexcFuturesImporter(), new BitgetFuturesImporter(), new GenericImporter()])
    {
    }

    public ImporterRegistry(IReadOnlyList<ITradeImporter> importers) => Importers = importers;

    /// <summary>In detection order: exchange formats first, the generic format last.</summary>
    public IReadOnlyList<ITradeImporter> Importers { get; }

    public ITradeImporter? Detect(CsvTable table) => Importers.FirstOrDefault(i => i.CanRead(table));

    public ITradeImporter? Get(string id) => Importers.FirstOrDefault(i => i.Id == id);

    /// <summary>Detects the format and reads the file. Throws when no format matches.</summary>
    public ImportOutcome Read(CsvTable table, string? formatId = null)
    {
        ArgumentNullException.ThrowIfNull(table);
        var importer = (formatId is null ? Detect(table) : Get(formatId))
            ?? throw new FormatException("This file does not match any known export. Columns: " + string.Join(", ", table.Headers));
        return importer.Read(table);
    }
}
