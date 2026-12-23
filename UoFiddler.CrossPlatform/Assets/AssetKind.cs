namespace UoFiddler.CrossPlatform.Assets;

public enum AssetKind
{
    Items,
    Land,
    Gumps,
    Textures,
    Lights
}

public sealed record AssetEntry(int Id, string Name)
{
    public override string ToString() => $"0x{Id:X4}  {Name}";

    public bool Matches(string query) => string.IsNullOrWhiteSpace(query)
        || Name.Contains(query, StringComparison.OrdinalIgnoreCase)
        || Id.ToString(System.Globalization.CultureInfo.InvariantCulture) == query.Trim()
        || $"0x{Id:X4}".Contains(query.Trim(), StringComparison.OrdinalIgnoreCase);
}
