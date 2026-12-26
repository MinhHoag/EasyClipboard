namespace EasyClipboard;

public sealed record HistoryEntry(Guid Id, DateTimeOffset ReceivedAt, string Label, bool Applied)
{
    public bool IsImage { get; private init; }

    public override string ToString() => $"{Group}, {When}   {Label}";

    // List group, like File Explorer: Today, Yesterday, Earlier this week, Last week, Earlier this month, ...
    public string Group
    {
        get
        {
            var day = ReceivedAt.LocalDateTime.Date;
            var today = DateTime.Today;
            var week = CalendarView.StartOfWeek(today); // weeks start Monday, like the calendar
            var month = new DateTime(today.Year, today.Month, 1);
            return day > today ? "Later this week" : day == today ? "Today" : day == today.AddDays(-1) ? "Yesterday" : day >= week ? "Earlier this week"
                : day >= week.AddDays(-7) ? "Last week" : day >= month ? "Earlier this month" : day >= month.AddMonths(-1) ? "Last month"
                : day.Year == today.Year ? "Earlier this year" : "Older";
        }
    }

    // Short label under its group, never wider than a time like "12:26 AM", so one narrow column fits every group:
    // the time for Today and Yesterday, the weekday this week and last, then the date, then month and year.
    public string When
    {
        get
        {
            var local = ReceivedAt.LocalDateTime;
            return Group switch
            {
                "Today" or "Yesterday" => local.ToString("t"),
                "Earlier this week" or "Later this week" or "Last week" => local.ToString("ddd"),
                "Older" => local.ToString("MMM yyyy"),
                _ => local.ToString("MMM d")
            };
        }
    }

    internal static HistoryEntry Create(Guid id, DateTimeOffset receivedAt, string? text, bool applied) =>
        new(id, receivedAt, text is null ? "Photo / screenshot" : text[..Math.Min(70, text.Length)].Replace('\r', ' ').Replace('\n', ' '), applied)
        { IsImage = text is null };
}

public sealed class HistoryBank
{
    private readonly object _gate = new();
    private readonly Dictionary<Guid, HistoryEntry> _entries = new();
    private readonly HashSet<string> _unreadable = new(StringComparer.OrdinalIgnoreCase);
    // Older history uses the same encrypted JSON format. Only deserialize the fields
    // needed for the list, skipping the base64 PNG and HTML fields.
    private sealed record StoredSummary(Guid Id, DateTimeOffset ReceivedAt, string? Text, bool Applied);
    public string Root { get; }
    private string Folder => Path.Combine(Root, "history");
    public Preferences Preferences { get; private set; }
    public int UnreadableFiles { get { lock (_gate) return _unreadable.Count; } }
    public bool MaintenanceWarning { get; private set; }

    private sealed record Summary(long Length, long Modified, DateTimeOffset ReceivedAt, string Label, bool Applied, bool IsImage);
    private readonly Dictionary<Guid, Summary> _index = new();
    private string IndexPath => Path.Combine(Root, "history.index");
    internal Task Ready { get; }

    public HistoryBank(string root) : this(root, false) { }
    internal HistoryBank(string root, bool background)
    {
        Root = root;
        LocalFiles.CreatePrivateDirectory(root);
        LocalFiles.CreatePrivateDirectory(Folder);
        var settings = Path.Combine(root, "preferences.json");
        Preferences = File.Exists(settings) ? System.Text.Json.JsonSerializer.Deserialize<Preferences>(File.ReadAllBytes(settings), LocalFiles.Json)! : new();
        Preferences.Validate();
        if (background) Ready = Task.Run(LoadHistory);
        else { LoadHistory(); Ready = Task.CompletedTask; }
    }

    private static bool CacheError(Exception e) => e is IOException or UnauthorizedAccessException
        or System.Security.Cryptography.CryptographicException or System.Text.Json.JsonException;

    private void LoadHistory()
    {
        Dictionary<Guid, Summary>? cache = null;
        try { if (File.Exists(IndexPath)) cache = LocalFiles.LoadSecret<Dictionary<Guid, Summary>>(IndexPath); }
        catch (Exception e) when (CacheError(e)) { } // Disposable cache. The protected clips are authoritative.
        var changed = false;
        foreach (var file in Directory.EnumerateFiles(Folder, "*.dat"))
        {
            try
            {
                var info = new FileInfo(file);
                if (Guid.TryParseExact(Path.GetFileNameWithoutExtension(file), "N", out var id) &&
                    cache is not null && cache.TryGetValue(id, out var hit) && hit is { Label: not null } &&
                    hit.Length == info.Length && hit.Modified == info.LastWriteTimeUtc.Ticks)
                {
                    _entries[id] = HistoryEntry.Create(id, hit.ReceivedAt, hit.IsImage ? null : hit.Label, hit.Applied);
                    _index[id] = hit;
                    continue;
                }
                changed = true;
                var item = LocalFiles.LoadSecret<StoredSummary>(file);
                if (item is null || !string.Equals(PathFor(item.Id), file, StringComparison.OrdinalIgnoreCase))
                    throw new System.Text.Json.JsonException();
                Remember(info, HistoryEntry.Create(item.Id, item.ReceivedAt, item.Text, item.Applied));
            }
            catch (Exception error) when (error is IOException or System.Security.Cryptography.CryptographicException or System.Text.Json.JsonException)
            { _unreadable.Add(file); }
        }
        Prune();
        if (changed || cache?.Count != _entries.Count) SaveIndex();
    }

    private void Remember(FileInfo info, HistoryEntry entry)
    {
        _entries[entry.Id] = entry;
        _index[entry.Id] = new(info.Length, info.LastWriteTimeUtc.Ticks, entry.ReceivedAt, entry.Label, entry.Applied, entry.IsImage);
    }

    private void SaveIndex()
    {
        try
        {
            if (_index.Count == 0) File.Delete(IndexPath);
            else LocalFiles.SaveSecret(IndexPath, _index);
        }
        catch (Exception e) when (CacheError(e)) { MaintenanceWarning = true; }
    }
    private string PathFor(Guid id) => Path.Combine(Folder, $"{id:N}.dat");
    public ClipItem? Find(Guid id)
    {
        lock (_gate) return File.Exists(PathFor(id)) ? LocalFiles.LoadSecret<ClipItem>(PathFor(id)) : null;
    }
    public void Save(ClipItem item)
    {
        lock (_gate)
        {
            var path = PathFor(item.Id);
            LocalFiles.SaveSecret(path, item);
            Remember(new FileInfo(path), HistoryEntry.Create(item.Id, item.ReceivedAt, item.Text, item.Applied));
            if (item.Applied) SaveIndex();
            _unreadable.Remove(path);
        }
    }
    public List<HistoryEntry> ListEntries(bool includePending = false)
    {
        lock (_gate) return _entries.Values.Where(x => includePending || x.Applied).OrderByDescending(x => x.ReceivedAt).ToList();
    }

    public List<HistoryEntry> Search(string query, CancellationToken token = default)
    {
        var entries = ListEntries();
        query = query.Trim();
        if (query.Length == 0) return entries;
        entries.RemoveAll(entry =>
        {
            token.ThrowIfCancellationRequested();
            if (entry.Label.Contains(query, StringComparison.OrdinalIgnoreCase)) return false;
            // Only truncated text needs a second look. Never decode photos for search.
            if (entry.IsImage || entry.Label.Length < 70) return true;
            try
            {
                var text = LocalFiles.LoadSecret<StoredSummary>(PathFor(entry.Id)).Text;
                return text?.Replace('\r', ' ').Replace('\n', ' ').Contains(query, StringComparison.OrdinalIgnoreCase) != true;
            }
            catch (Exception e) when (CacheError(e)) { return true; }
        });
        return entries;
    }

    public List<ClipItem> List(bool includePending = false)
    {
        lock (_gate)
        {
            var list = new List<ClipItem>();
            foreach (var file in Directory.EnumerateFiles(Folder, "*.dat"))
            {
                try
                {
                    var item = LocalFiles.LoadSecret<ClipItem>(file);
                    if (includePending || item.Applied) list.Add(item);
                }
                catch (Exception error) when (error is IOException or System.Security.Cryptography.CryptographicException or System.Text.Json.JsonException)
                { _unreadable.Add(file); }
            }
            return list.OrderByDescending(x => x.ReceivedAt).ToList();
        }
    }
    public void Delete(Guid id) => Delete(id, true);
    private void Delete(Guid id, bool updateIndex)
    {
        lock (_gate)
        {
            var path = PathFor(id);
            File.Delete(path);
            _entries.Remove(id);
            _index.Remove(id);
            if (updateIndex) SaveIndex();
            _unreadable.Remove(path);
        }
    }

    public int ClearDuplicates()
    {
        lock (_gate)
        {
            // The transfer hash includes the request ID. Compare the saved content instead,
            // loading just one payload at a time so a large history stays manageable.
            var seen = new HashSet<(string Type, string? Text, string? Html, string? Png)>();
            var removed = 0;
            foreach (var entry in ListEntries())
            {
                ClipItem? item;
                try { item = Find(entry.Id); }
                catch (Exception error) when (error is IOException or System.Security.Cryptography.CryptographicException or System.Text.Json.JsonException)
                {
                    _unreadable.Add(PathFor(entry.Id));
                    continue;
                }
                if (item is not { Applied: true }) continue;

                var key = (item.ContentType, TextDigest(item.Text), TextDigest(item.Html),
                    item.Png is { } png ? Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(png)) : null);
                if (seen.Add(key)) continue;
                Delete(entry.Id, false);
                removed++;
            }
            if (removed != 0) SaveIndex();
            return removed;
        }
    }

    private static string? TextDigest(string? text) => text is null ? null :
        Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(
            System.Runtime.InteropServices.MemoryMarshal.AsBytes(text.AsSpan())));

    public void Clear()
    {
        lock (_gate)
        {
            File.Delete(IndexPath);
            _index.Clear();
            foreach (var file in Directory.EnumerateFiles(Folder, "*.dat"))
            {
                File.Delete(file);
                if (Guid.TryParseExact(Path.GetFileNameWithoutExtension(file), "N", out var id)) _entries.Remove(id);
                _unreadable.Remove(file);
            }
        }
    }
    public void Configure(Preferences preferences)
    {
        preferences.Validate();
        lock (_gate)
        {
            LocalFiles.Write(Path.Combine(Root, "preferences.json"), System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(preferences, LocalFiles.Json));
            Preferences = preferences;
            Prune();
        }
    }
    public void Prune(Guid? preserve = null)
    {
        lock (_gate)
        {
            var expired = OverLimits(Preferences, preserve);
            foreach (var id in expired) Delete(id, false);
            if (expired.Count > 0) SaveIndex();
            foreach (var temporary in Directory.EnumerateFiles(Folder, "*.tmp")) File.Delete(temporary);
        }
    }

    // How many saved items these limits would delete; lets the limits window warn before saving.
    public int CountOverLimits(Preferences limits)
    {
        lock (_gate) return OverLimits(limits, null).Count;
    }

    // Newest first, so the oldest items are the ones past a limit.
    private List<Guid> OverLimits(Preferences limits, Guid? preserve)
    {
        var count = 0;
        long bytes = 0;
        var over = new List<Guid>();
        var originals = TaildropImport.ManagedImages(Root)
            .ToLookup(image => image.Id, image => image.File);
        foreach (var item in ListEntries(true))
        {
            var file = new FileInfo(PathFor(item.Id));
            if (!file.Exists) { _entries.Remove(item.Id); _index.Remove(item.Id); continue; }
            bytes += file.Length;
            bytes += originals[item.Id].Where(original => original.Exists).Sum(original => original.Length);
            count++;
            if (item.Id != preserve && (item.ReceivedAt < DateTimeOffset.UtcNow.AddDays(-limits.RetentionDays) ||
                count > limits.MaxItems || bytes > limits.MaxMegabytes * 1024L * 1024L)) over.Add(item.Id);
        }
        return over;
    }
    public void TryPrune(Guid? preserve = null)
    {
        try { Prune(preserve); MaintenanceWarning = false; }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { MaintenanceWarning = true; }
    }
}
